using System;
using System.Collections.Generic;
using System.Linq;
using RTSmartContinue;

/// <summary>
/// The rules, played on small scripted conversations. A conversation is written as lists of
/// answers: "hub: q1>hub q2>hub bye>END". Markers on an answer: "!" in front = something is
/// attached to the answer itself; "~" at the end = something is attached to the reply;
/// ">?" = the outcome cannot be read (skill check); "*" after the name = shown only once.
/// </summary>
internal static class Program
{
    private static int s_Failed;

    private sealed class Answer
    {
        public string Name, To;
        public bool Harm, HarmAhead, Once;
    }

    private sealed class Talk : IWorld<Answer>
    {
        private readonly Dictionary<string, List<Answer>> m_Lists = new Dictionary<string, List<Answer>>();
        private readonly Dictionary<string, Answer> m_Answers = new Dictionary<string, Answer>();
        private readonly HashSet<Answer> m_Used = new HashSet<Answer>();
        private readonly HashSet<Answer> m_Skipped = new HashSet<Answer>();
        private readonly List<HashSet<Answer>> m_Stack = new List<HashSet<Answer>>();
        private readonly string m_Start;
        private string m_At;
        public bool WayOutWhenDone = true;
        public Result<Answer> Last;

        public Talk(string script)
        {
            foreach (string part in script.Split(';'))
            {
                string[] halves = part.Split(':');
                string list = halves[0].Trim();
                m_Start = m_Start ?? list;
                m_Lists[list] = new List<Answer>();
                foreach (string word in halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string w = word;
                    var a = new Answer();
                    if (w.StartsWith("!")) { a.Harm = true; w = w.Substring(1); }
                    if (w.EndsWith("~")) { a.HarmAhead = true; w = w.Substring(0, w.Length - 1); }
                    string[] sides = w.Split('>');
                    a.Name = sides[0];
                    if (a.Name.EndsWith("*")) { a.Once = true; a.Name = a.Name.Substring(0, a.Name.Length - 1); }
                    a.To = sides[1];
                    m_Lists[list].Add(a);
                    m_Answers[a.Name] = a;
                }
            }
            Open();
        }

        /// <summary>Starts the conversation again, as on a later visit: what was said stays said.</summary>
        public Talk Open()
        {
            m_Stack.Clear();
            m_Skipped.Clear();
            m_At = m_Start;
            Rules<Answer>.Enter(m_Stack, Shown(m_At));
            return this;
        }

        private List<Answer> Shown(string list) => m_Lists[list].Where(a => !(a.Once && m_Used.Contains(a))).ToList();

        public string Id(Answer a) => a.Name;
        public bool Used(Answer a) => m_Used.Contains(a);
        public bool IsSystem(Answer a) => false;
        public string OwnHarm(Answer a) => a.Harm ? "attached" : null;

        public Look<Answer> Ahead(Answer a)
        {
            var look = new Look<Answer> { Harm = a.HarmAhead ? "attached to the reply" : null };
            if (a.To == "?") { look.Unknown = true; look.Harm = "skill check"; }
            else if (a.To != "END")
            {
                look.Next = Shown(a.To);
                if (look.Next.Count == 0) { look.Next = null; }
            }
            return look;
        }

        /// <summary>The line the take key would say, or "-".</summary>
        public string Space()
        {
            if (m_At == null) { return "(over)"; }
            Last = new Rules<Answer>(this).Evaluate(Shown(m_At), m_Stack, m_Skipped, WayOutWhenDone);
            return Last.HasCandidate ? Last.Candidate.Name : "-";
        }

        public string Rule() { Space(); return Last.Rule ?? "-"; }

        /// <summary>Says a line, by the take key or by number.</summary>
        public Talk Say(string name)
        {
            Answer a = m_Answers[name];
            if (m_At == null || !Shown(m_At).Contains(a)) { throw new InvalidOperationException(name + " is not on screen"); }
            m_Used.Add(a);
            m_At = a.To == "END" || a.To == "?" || Shown(a.To).Count == 0 ? null : a.To;
            if (m_At != null) { Rules<Answer>.Enter(m_Stack, Shown(m_At)); }
            return this;
        }

        public Talk Skip() { string c = Space(); m_Skipped.Add(m_Answers[c]); return this; }

        /// <summary>Presses the take key until nothing is offered; returns what was said.</summary>
        public string Walk(int max = 50)
        {
            var said = new List<string>();
            for (int i = 0; i < max; i++)
            {
                string c = Space();
                if (c == "-" || c == "(over)") { said.Add(c); break; }
                said.Add(c);
                Say(c);
            }
            return string.Join(" ", said);
        }

        public string MoreInside()
        {
            Space();
            return string.Join(" ", Last.Lines.Where(l => l.MoreInside).Select(l => l.Answer.Name));
        }
    }

    private static void Equal(string what, string expected, string actual)
    {
        if (expected == actual) { return; }
        s_Failed++;
        Console.WriteLine("FAILED: " + what + "\n   expected: " + expected + "\n   actual:   " + actual);
    }

    private const string Hub = "hub: q1>hub q2>hub bye>END";
    private const string Sub = "hub: ship>sub q>hub bye>END; sub: s1>sub s2>sub back>hub";

    private static int Main()
    {
        // Rule 1 and rule 2 on the simplest conversation.
        Equal("asides in order, then the last line standing ends the talk", "q1 q2 bye (over)", new Talk(Hub).Walk());
        var t = new Talk(Hub);
        Equal("first candidate rule", "next harmless line (aside)", t.Rule());
        t.Say("q1").Say("q2");
        Equal("last line rule", "last line standing (ends)", t.Rule());

        // Consequences are never offered, on the answer or on its reply.
        Equal("a decision blocks the ending", "q1 -", new Talk("hub: q1>hub !deal>hub bye>END").Walk());
        Equal("after the decision is made by number, the ending is the last line", "bye (over)",
            new Talk("hub: q1>hub !deal>hub bye>END").Say("q1").Say("deal").Walk());
        Equal("harm on the reply counts too", "q2 -", new Talk("hub: q1>hub~ q2>hub bye>END").Walk());
        Equal("a lone unused line with consequences is not offered", "-", new Talk("hub: q1>hub !deal>END").Say("q1").Walk());
        Equal("a skill check is never offered and counts as unused", "q1 -", new Talk("hub: q1>hub roll>? bye>END").Walk());
        Equal("several endings: none is offered", "q1 -", new Talk("hub: q1>hub bye>END leave>END").Walk());
        Equal("two harmless ways onward: a real choice", "-", new Talk("hub: left>a right>b; a: x>END; b: y>END").Walk());
        Equal("one unused line that moves on is taken", "go x (over)", new Talk("hub: go>a; a: x>END").Walk());

        // Sub-topics.
        Equal("walks into the sub-topic, through it, back up, and on", "ship s1 s2 back q bye (over)", new Talk(Sub).Walk());
        t = new Talk(Sub).Say("ship");
        Equal("inside, the way back is not rule 1 material", "s1", t.Space());
        t.Say("s1");
        Equal("still not the way back while a line is unused", "s2", t.Space());

        // The half-explored sub-menu.
        t = new Talk(Sub).Say("ship").Say("s1").Say("back");
        Equal("visited entry with something behind it is marked", "ship", t.MoreInside());
        Equal("and is offered again", "ship", t.Space());
        Equal("re-entering finishes it and comes back out", "ship s2 back q bye (over)", t.Walk());
        t = new Talk(Sub).Say("ship").Say("s1").Say("s2").Say("back");
        Equal("a finished sub-topic carries no mark", "", t.MoreInside());
        Equal("and is not offered again", "q", t.Space());
        t = new Talk(Sub).Say("ship").Say("back");
        Equal("an unused way back alone is not 'something left'... but s1 and s2 are", "ship", t.MoreInside());

        // A decision postponed inside a sub-topic keeps pointing there.
        const string Postponed = "hub: ship>sub bye>END; sub: s1>sub !decide>sub back>hub";
        t = new Talk(Postponed);
        Equal("goes in, asks, then stops at the decision", "ship s1 -", t.Walk());
        t.Say("back");
        Equal("back at the top it points at the sub-topic again", "ship", t.Space());
        Equal("with the mark", "ship", t.MoreInside());
        t.Say("ship");
        Equal("inside, only the decision is left: nothing offered", "-", t.Space());
        t.Say("decide").Say("back");
        Equal("once decided, the top level moves on", "bye (over)", t.Walk());

        // Skip.
        t = new Talk(Hub);
        t.Skip();
        Equal("skip moves to the next candidate", "q2", t.Space());
        t.Skip();
        Equal("skipped lines still count as unused, so no ending is offered", "-", t.Space());
        t.Say("q1");
        Equal("a skipped line can be said by number", "-", t.Space());
        Equal("skips are forgotten on the next visit", "q2", new Talk(Hub).Skip().Say("q1").Open().Space());

        // Everything said: the way out.
        t = new Talk(Sub);
        t.Walk();
        t.Open();
        Equal("a fully explored conversation offers its one way out", "bye", t.Space());
        Equal("under its own rule", "nothing left here (ends)", t.Rule());
        t.WayOutWhenDone = false;
        Equal("unless that is switched off", "-", t.Space());
        t = new Talk(Sub).Say("ship").Say("s1").Say("s2").Say("back").Say("ship");
        Equal("inside a finished sub-topic the way back up is offered", "back", t.Space());
        t = new Talk("hub: q1>hub bye>END leave>END").Say("q1").Say("bye").Open().Say("leave").Open();
        Equal("two ways out, everything said: none offered", "-", t.Space());
        t = new Talk("hub: q1>hub !fight>END").Say("q1").Say("fight").Open();
        Equal("a way out with consequences is never offered", "-", t.Space());

        // Nested sub-topics and the notion of "up".
        const string Nested = "hub: a>one bye>END; one: b>two o1>one up1>hub; two: t1>two up2>one";
        Equal("two levels down and back", "a b t1 up2 o1 up1 bye (over)", new Talk(Nested).Walk());
        t = new Talk(Nested).Say("a").Say("b").Say("up2").Say("up1");
        Equal("something two levels down keeps the top entry marked", "a", t.MoreInside());
        Equal("and the walk finds it", "a b t1 up2 o1 up1 bye (over)", t.Walk());

        // Lines that are shown once shrink the list; it is still the same list.
        Equal("show-once asides", "q1 q2 bye (over)", new Talk("hub: q1*>hub q2*>hub bye>END").Walk());
        Equal("a list of two that shrinks to one", "q1 bye (over)", new Talk("hub: q1*>hub bye>END").Walk());

        // A conversation that only loops must not hang or offer a loop as progress.
        t = new Talk("hub: a>one; one: b>hub");
        Equal("a pure loop ends when nothing is unused", "a b -", t.Walk());
        t = new Talk("hub: a>one b>hub; one: c>two; two: d>one e>hub");
        Equal("two different ways up from the bottom are a real choice", "a c -", t.Walk());

        // Alternative reactions behind a question: every line leads back up, so it is a "pick one"
        // and the take key stays out of it. The ones not picked are not "something left".
        const string Reactions = "hub: why>react bye>END; react: thanks>hub scold>hub";
        t = new Talk(Reactions);
        Equal("asks the question, then leaves the reaction to the player", "why -", t.Walk());
        t.Say("thanks");
        Equal("the reaction not chosen does not mark the question", "", t.MoreInside());
        Equal("and the walk moves on", "bye (over)", t.Walk());

        Console.WriteLine(s_Failed == 0 ? "All passed." : s_Failed + " FAILED.");
        return s_Failed == 0 ? 0 : 1;
    }
}
