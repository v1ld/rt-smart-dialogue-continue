using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace RTSmartContinue
{
    /// <summary>
    /// Identifiers the mod cannot work out while the game runs, generated from the game data:
    /// answers and lines that something elsewhere asks about, and answers that hide another one.
    /// </summary>
    internal static class Ids
    {
        private static readonly HashSet<string> s_Checked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> s_Hides = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static string DataVersion { get; private set; } = "?";
        internal static int Count => s_Checked.Count + s_Hides.Count;

        internal static void Load()
        {
            s_Checked.Clear();
            s_Hides.Clear();
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("checked-ids.txt"))
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("#"))
                    {
                        int at = line.IndexOf("version:", StringComparison.Ordinal);
                        if (at >= 0)
                        {
                            string rest = line.Substring(at + 8).Trim();
                            int dot = rest.IndexOf(". ", StringComparison.Ordinal);
                            DataVersion = dot > 0 ? rest.Substring(0, dot) : rest;
                        }
                        continue;
                    }
                    if (line.Length < 3)
                    {
                        continue;
                    }
                    (line[0] == 'h' ? s_Hides : s_Checked).Add(line.Substring(2).Trim());
                }
            }
        }

        internal static bool AskedAboutElsewhere(string guid) => guid != null && s_Checked.Contains(guid);
        internal static bool HidesAnother(string guid) => guid != null && s_Hides.Contains(guid);
    }
}
