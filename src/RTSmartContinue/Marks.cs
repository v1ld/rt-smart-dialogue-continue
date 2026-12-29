using System.Collections.Generic;
using Kingmaker.Code.UI.MVVM.View.Dialog.Dialog;
using Kingmaker.DialogSystem.Blueprints;
using UnityEngine;
using UnityEngine.UI;

namespace RTSmartContinue
{
    /// <summary>
    /// Adds the two marks to the answer lines the game has drawn: one on the line the take key
    /// would say, one on visited lines that still have something behind them. Only text is added;
    /// the game's own colours and layout are left alone.
    /// </summary>
    internal static class Marks
    {
        internal static readonly string[] StyleNames = { "»  (a double arrow)", ">  (a single arrow)", "[Space]  (the name of the key)" };

        private const string Colour = "#FFD75E";

        private sealed class Entry
        {
            public DialogAnswerBaseView View;
            public string Original;
            public string Applied;
        }

        private static readonly List<Entry> s_Entries = new List<Entry>();

        /// <summary>Called whenever the game fills an answer line.</summary>
        internal static void Register(DialogAnswerBaseView view)
        {
            foreach (Entry entry in s_Entries)
            {
                if (ReferenceEquals(entry.View, view))
                {
                    entry.Original = null;
                    entry.Applied = null;
                    return;
                }
            }
            s_Entries.Add(new Entry { View = view });
        }

        internal static DialogAnswerBaseView ViewFor(BlueprintAnswer answer)
        {
            foreach (Entry entry in s_Entries)
            {
                if (entry.View != null && entry.View.gameObject.activeInHierarchy && ReferenceEquals(entry.View.Blueprint, answer))
                {
                    return entry.View;
                }
            }
            return null;
        }

        private static string TakeMark(Settings settings)
        {
            string mark = settings.MarkStyle == 1 ? ">" : settings.MarkStyle == 2 ? "[" + settings.TakeKey + "]" : "»";
            return "<color=" + Colour + ">" + mark + "</color> ";
        }

        internal static readonly string[] MoreNames = { "(...)", "[...]", "[+]" };

        private static string MoreMark(Settings settings)
        {
            return " <color=" + Colour + ">" + MoreNames[settings.MoreStyle] + "</color>";
        }

        /// <summary>
        /// The game writes a line as number, then the text inside an indent tag. The mark goes at the
        /// start of the text, after that tag, so the number keeps its place.
        /// </summary>
        internal static string WithTakeMark(string line, string mark)
        {
            int tag = line.IndexOf("<indent", System.StringComparison.OrdinalIgnoreCase);
            int end = tag < 0 ? -1 : line.IndexOf('>', tag);
            return end < 0 ? mark + line : line.Substring(0, end + 1) + mark + line.Substring(end + 1);
        }

        /// <summary>Brings every drawn line to the wanted state. Cheap enough to call each frame.</summary>
        /// <returns>False if the line that should carry the take mark is not on screen.</returns>
        internal static bool Apply(BlueprintAnswer takeMark, HashSet<BlueprintAnswer> moreInside, Settings settings)
        {
            bool found = takeMark == null;
            for (int i = s_Entries.Count - 1; i >= 0; i--)
            {
                Entry entry = s_Entries[i];
                if (entry.View == null)
                {
                    s_Entries.RemoveAt(i);
                    continue;
                }
                if (!entry.View.gameObject.activeInHierarchy || entry.View.Text == null)
                {
                    continue;
                }
                var answer = entry.View.Blueprint as BlueprintAnswer;
                string current = entry.View.Text.text;
                if (entry.Original == null || current != entry.Applied)
                {
                    entry.Original = current; // the game wrote the line (again)
                }
                string wanted = entry.Original;
                if (answer != null)
                {
                    if (ReferenceEquals(answer, takeMark))
                    {
                        wanted = WithTakeMark(wanted, TakeMark(settings));
                        found = true;
                    }
                    if (moreInside != null && moreInside.Contains(answer))
                    {
                        wanted += MoreMark(settings);
                    }
                }
                if (current != wanted)
                {
                    entry.View.Text.text = wanted;
                    LayoutRebuilder.MarkLayoutForRebuild(entry.View.transform as RectTransform);
                }
                entry.Applied = wanted;
            }
            return found;
        }

        internal static void Clear(Settings settings)
        {
            Apply(null, null, settings);
        }
    }
}
