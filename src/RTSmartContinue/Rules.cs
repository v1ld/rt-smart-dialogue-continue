using System;
using System.Collections.Generic;
using System.Linq;

namespace RTSmartContinue
{
    /// <summary>What picking an answer leads to, read ahead without picking it.</summary>
    public sealed class Look<T>
    {
        /// <summary>The next choices; null when the conversation ends or the outcome is not readable.</summary>
        public List<T> Next;
        /// <summary>The outcome could not be read (skill check, book event, scripted sequence).</summary>
        public bool Unknown;
        /// <summary>Null if nothing is attached to the replies on the way.</summary>
        public string Harm;
    }

    /// <summary>What the rules need to know about the conversation. The mod answers from the game; tests from a script.</summary>
    public interface IWorld<T>
    {
        string Id(T answer);
        /// <summary>Picked at some point, in this conversation or an earlier one.</summary>
        bool Used(T answer);
        /// <summary>Plain Continue and End lines.</summary>
        bool IsSystem(T answer);
        /// <summary>What is attached to the answer itself; null if nothing.</summary>
        string OwnHarm(T answer);
        Look<T> Ahead(T answer);
    }

    public sealed class Line<T>
    {
        public T Answer;
        public bool Used;
        /// <summary>Never picked, or picked with something unused left behind it.</summary>
        public bool Unused;
        public bool MoreInside;
        /// <summary>Null if harmless.</summary>
        public string Harm;
        /// <summary>aside, subtopic, up, onward, ends, unknown.</summary>
        public string Kind;
        public bool Skipped;
    }

    public sealed class Result<T>
    {
        public readonly List<Line<T>> Lines = new List<Line<T>>();
        public bool HasCandidate;
        public T Candidate;
        public string Rule;
    }

    /// <summary>
    /// The rules, free of game code.
    /// Rule 1: the topmost unused harmless line that comes back to these choices or opens a
    /// sub-topic that does. Rule 2: if exactly one unused line of any kind is left and it is
    /// harmless, that line, wherever it leads. Rule 3 (optional): if nothing unused is left at all and
    /// there is exactly one way back up or out, and it is harmless, that line. Otherwise nothing.
    /// "Up" is a list seen earlier in this conversation: a line leading there is a way back, never
    /// rule 1 material and never "something left".
    /// </summary>
    public sealed class Rules<T>
    {
        private const int MaxDepth = 24;

        private readonly IWorld<T> m_World;
        private readonly Dictionary<T, Look<T>> m_Looks = new Dictionary<T, Look<T>>();

        public Rules(IWorld<T> world)
        {
            m_World = world;
        }

        /// <summary>The same list, allowing for lines that come and go.</summary>
        public static bool Same(ICollection<T> a, HashSet<T> b)
        {
            if (a == null || b == null || a.Count == 0 || b.Count == 0)
            {
                return false;
            }
            int common = a.Count(b.Contains);
            return common > 0 && common * 2 >= Math.Max(a.Count, b.Count);
        }

        /// <param name="shown">The answers on screen, top to bottom.</param>
        /// <param name="stack">The lists seen in this conversation, outermost first; the last is the one on screen.</param>
        /// <param name="skipped">Lines the player declined in this conversation.</param>
        /// <param name="wayOutWhenDone">Rule 3 on or off.</param>
        public Result<T> Evaluate(IList<T> shown, List<HashSet<T>> stack, HashSet<T> skipped, bool wayOutWhenDone = true)
        {
            m_Looks.Clear();
            var result = new Result<T>();
            var current = new HashSet<T>(shown);
            foreach (T answer in shown)
            {
                var line = new Line<T> { Answer = answer, Used = m_World.Used(answer), Skipped = skipped.Contains(answer) };
                bool remaining = line.Used && !m_World.IsSystem(answer) && Remaining(answer, stack, null, new HashSet<string>(), 0);
                line.MoreInside = remaining;
                line.Unused = !line.Used || remaining;
                Look<T> look = Ahead(answer);
                line.Harm = m_World.IsSystem(answer) ? "system line" : m_World.OwnHarm(answer) ?? look.Harm;
                line.Kind = Kind(look, current, stack);
                result.Lines.Add(line);
            }

            foreach (Line<T> line in result.Lines)
            {
                if (line.Unused && !line.Skipped && line.Harm == null && (line.Kind == "aside" || line.Kind == "subtopic"))
                {
                    return Pick(result, line, "next harmless line");
                }
            }
            List<Line<T>> unused = result.Lines.Where(l => l.Unused).ToList();
            if (unused.Count == 1 && unused[0].Harm == null && !unused[0].Skipped && unused[0].Kind != "unknown")
            {
                return Pick(result, unused[0], "last line standing");
            }
            if (unused.Count == 0 && wayOutWhenDone)
            {
                // Everything here has been said: offer the way back up or out, if there is exactly one.
                List<Line<T>> ways = result.Lines.Where(l => l.Kind == "up" || l.Kind == "ends" || l.Kind == "onward").ToList();
                if (ways.Count == 1 && ways[0].Harm == null && !ways[0].Skipped)
                {
                    return Pick(result, ways[0], "nothing left here");
                }
            }
            return result;
        }

        private static Result<T> Pick(Result<T> result, Line<T> line, string rule)
        {
            result.HasCandidate = true;
            result.Candidate = line.Answer;
            result.Rule = rule + " (" + line.Kind + ")";
            return result;
        }

        private Look<T> Ahead(T answer)
        {
            if (!m_Looks.TryGetValue(answer, out Look<T> look))
            {
                try
                {
                    look = m_World.Ahead(answer) ?? new Look<T> { Unknown = true, Harm = "unreadable" };
                }
                catch (Exception e)
                {
                    look = new Look<T> { Unknown = true, Harm = "unreadable (" + e.GetType().Name + ")" };
                }
                if (look.Unknown)
                {
                    look.Next = null;
                    look.Harm = look.Harm ?? "unreadable";
                }
                m_Looks[answer] = look;
            }
            return look;
        }

        private string Key(List<T> list)
        {
            return string.Join(",", list.Select(m_World.Id).OrderBy(id => id, StringComparer.Ordinal));
        }

        private string Kind(Look<T> look, HashSet<T> current, List<HashSet<T>> stack)
        {
            if (look.Unknown)
            {
                return "unknown";
            }
            if (look.Next == null)
            {
                return "ends";
            }
            if (Same(look.Next, current))
            {
                return "aside";
            }
            for (int i = 0; i < stack.Count - 1; i++) // the last entry is the current list
            {
                if (Same(look.Next, stack[i]))
                {
                    return "up";
                }
            }
            return LeadsBack(look.Next, current, new HashSet<string>(), 0) ? "subtopic" : "onward";
        }

        private static bool IsUp(List<T> next, List<HashSet<T>> stack, List<HashSet<T>> below)
        {
            return stack.Any(list => Same(next, list)) || (below != null && below.Any(list => Same(next, list)));
        }

        /// <summary>Is anything unused behind this answer, not counting harmless ways back up or out?</summary>
        private bool Remaining(T answer, List<HashSet<T>> stack, List<HashSet<T>> below, HashSet<string> visited, int depth)
        {
            List<T> next = Ahead(answer).Next;
            if (next == null || depth > MaxDepth || IsUp(next, stack, below) || !visited.Add(Key(next)))
            {
                return false;
            }
            var nextSet = new HashSet<T>(next);
            var deeper = below == null ? new List<HashSet<T>>() : new List<HashSet<T>>(below);
            deeper.Add(nextSet);
            foreach (T inner in next)
            {
                if (m_World.IsSystem(inner))
                {
                    continue;
                }
                Look<T> look = Ahead(inner);
                bool wayOut = !look.Unknown && (look.Next == null || IsUp(look.Next, stack, below));
                if (!m_World.Used(inner))
                {
                    // A harmless way back up or out is not "something left"; anything else is.
                    if (!wayOut || look.Harm != null || m_World.OwnHarm(inner) != null)
                    {
                        return true;
                    }
                }
                else if (!wayOut && !look.Unknown && !Same(look.Next, nextSet) && Remaining(inner, stack, deeper, visited, depth + 1))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Can these choices lead back to the current ones?</summary>
        private bool LeadsBack(List<T> from, HashSet<T> current, HashSet<string> visited, int depth)
        {
            if (from == null)
            {
                return false;
            }
            if (Same(from, current))
            {
                return true;
            }
            if (depth > MaxDepth || !visited.Add(Key(from)))
            {
                return false;
            }
            return from.Any(answer => !m_World.IsSystem(answer) && LeadsBack(Ahead(answer).Next, current, visited, depth + 1));
        }

        /// <summary>Keeps the stack of lists: coming back to an earlier list drops everything below it.</summary>
        public static void Enter(List<HashSet<T>> stack, IList<T> shown)
        {
            for (int i = 0; i < stack.Count; i++)
            {
                if (Same(shown, stack[i]))
                {
                    stack.RemoveRange(i, stack.Count - i);
                    break;
                }
            }
            stack.Add(new HashSet<T>(shown));
        }
    }
}
