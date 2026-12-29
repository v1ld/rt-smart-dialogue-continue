using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityModManagerNet;

namespace RTSmartContinue
{
    public static class Main
    {
        private static UnityModManager.ModEntry s_Entry;
        private static Harmony s_Harmony;
        private static string s_Problem;
        private static string s_Waiting; // which key the settings window is waiting to rebind

        internal static Settings Settings { get; private set; } = new Settings();
        internal static bool Enabled { get; private set; }

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            s_Entry = modEntry;
            Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);
            Settings.Clamp();
            modEntry.OnToggle = OnToggle;
            modEntry.OnGUI = OnGUI;
            modEntry.OnUpdate = (entry, dt) => OnUpdate();
            modEntry.OnSaveGUI = entry => Settings.Save(entry);
            modEntry.OnUnload = entry =>
            {
                Stop();
                return true;
            };
            return true;
        }

        private static bool OnToggle(UnityModManager.ModEntry entry, bool enable)
        {
            if (enable)
            {
                Start();
            }
            else
            {
                Stop();
            }
            return true;
        }

        private static void Start()
        {
            if (Enabled)
            {
                return;
            }
            s_Problem = null;
            try
            {
                Ids.Load();
                s_Harmony = new Harmony(s_Entry.Info.Id);
                Patches.Install(s_Harmony);
                Controller.Reset();
                Enabled = true;
                Log("Started. " + Ids.Count + " identifiers from game data " + Ids.DataVersion
                    + (Actions.CanReadCutscenes ? "." : ". Cutscenes cannot be read in this game version: lines that play one are not offered."));
            }
            catch (Exception e)
            {
                s_Problem = "Does not fit this game version; the mod does nothing. See the log.";
                LogException(s_Problem, e);
                Stop();
            }
        }

        private static void Stop()
        {
            if (Enabled)
            {
                try
                {
                    Marks.Clear(Settings);
                }
                catch
                {
                    // the views may already be gone
                }
            }
            Enabled = false;
            s_Harmony?.UnpatchAll(s_Harmony.Id);
            s_Harmony = null;
            Controller.Reset();
        }

        private static void OnUpdate()
        {
            if (!Enabled)
            {
                return;
            }
            try
            {
                Controller.Update(Settings);
            }
            catch (Exception e)
            {
                LogException("Stopped after an error; conversations work as without the mod", e);
                s_Problem = "Stopped after an error. See the log.";
                Stop();
            }
        }

        private static void OnGUI(UnityModManager.ModEntry entry)
        {
            if (s_Problem != null)
            {
                GUILayout.Label(s_Problem);
            }
            GUILayout.Label("A cursor for conversations. " + Settings.TakeKey + " selects the line the gold cursor is on, "
                + "the up and down keys move it over every line, and " + Settings.SkipKey
                + " skips the line it is on for the rest of the conversation. Numbers and the mouse work as always.");

            Heading("How " + Settings.TakeKey + " works");
            bool twoPress = !Settings.MarkAlwaysVisible;
            if (GUILayout.Toggle(!twoPress, " One press (default): the cursor is always visible and a single press selects its line.") && twoPress)
            {
                Settings.MarkAlwaysVisible = true;
            }
            if (GUILayout.Toggle(twoPress, " Two presses: the cursor stays hidden until the first press, and the second press selects the line it is on.") && !twoPress)
            {
                Settings.MarkAlwaysVisible = false;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label(" In both: ignore selection for " + Settings.GuardSeconds.ToString("0.0")
                + " seconds after the choices appear, to prevent stray presses.", GUILayout.ExpandWidth(false));
            GUILayout.Space(12f);
            Settings.GuardSeconds = Mathf.Round(GUILayout.HorizontalSlider(Settings.GuardSeconds, 0f, 3f, GUILayout.Width(200)) * 10f) / 10f;
            GUILayout.EndHorizontal();

            Heading("Where the cursor starts");
            if (GUILayout.Toggle(!Settings.ContentAwareStart, " Purely positional (default): on the first line you have not selected yet.") && Settings.ContentAwareStart)
            {
                Settings.ContentAwareStart = false;
            }
            if (!Settings.ContentAwareStart)
            {
                GUILayout.Label("      Nothing about whether a line has consequences is given away.");
            }
            if (GUILayout.Toggle(Settings.ContentAwareStart, " Content-aware: on the next unselected line that has no consequences, or on no line if there is none.") && !Settings.ContentAwareStart)
            {
                Settings.ContentAwareStart = true;
            }
            if (Settings.ContentAwareStart)
            {
                GUILayout.Label("      " + Settings.TakeKey + " alone then never selects a line that changes anything; you move the cursor there yourself. "
                    + "This gives away that a line the cursor passes over has consequences.");
                GUILayout.BeginHorizontal();
                GUILayout.Space(20);
                GUILayout.BeginVertical();
                Settings.OfferBracketedLines = !GUILayout.Toggle(!Settings.OfferBracketedLines, " Do not start on lines that begin with a bracketed action, like [Examine the body]");
                Settings.OfferWayOutWhenDone = GUILayout.Toggle(Settings.OfferWayOutWhenDone, " When every line on screen has already been selected, start on the one way back or out");
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }

            Heading("Marks");
            GUILayout.Label("The cursor:");
            GUILayout.BeginHorizontal();
            GUILayout.Space(20);
            Settings.MarkStyle = GUILayout.SelectionGrid(Settings.MarkStyle, Marks.StyleNames.Select(n => " " + n).ToArray(), 1, "toggle", GUILayout.Width(400));
            GUILayout.EndHorizontal();
            Settings.MarkLoneContinue = GUILayout.Toggle(Settings.MarkLoneContinue, " Always show the cursor on a lone Continue or End line, since one press selects it");
            Settings.ShowMoreInsideMark = GUILayout.Toggle(Settings.ShowMoreInsideMark, " Mark visited lines that still have something unselected behind them, at the end of the line:");
            if (Settings.ShowMoreInsideMark)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(20);
                Settings.MoreStyle = GUILayout.SelectionGrid(Settings.MoreStyle, Marks.MoreNames.Select(n => " " + n).ToArray(), 1, "toggle", GUILayout.Width(400));
                GUILayout.EndHorizontal();
            }

            Heading("Keys");
            KeyRow("Select the line under the cursor", ref Settings.TakeKey, "take");
            KeyRow("Skip the line under the cursor", ref Settings.SkipKey, "skip");
            KeyCode up1, up2, down1, down2;
            Controller.MoveKeys(Settings, out up1, out up2, out down1, out down2);
            Settings.UseGameMoveKeys = GUILayout.Toggle(Settings.UseGameMoveKeys, " Move the cursor with the game's own camera up and down keys"
                + (Settings.UseGameMoveKeys ? ": " + Names(up1, up2) + " and " + Names(down1, down2) : ""));
            if (!Settings.UseGameMoveKeys)
            {
                KeyRow("Cursor up", ref Settings.UpKey, "up");
                KeyRow("Cursor up, second key", ref Settings.UpKeyAlt, "up2");
                KeyRow("Cursor down", ref Settings.DownKey, "down");
                KeyRow("Cursor down, second key", ref Settings.DownKeyAlt, "down2");
            }
            GUILayout.Label("While a key is being changed, Escape cancels and Delete clears it.");

            Heading("Troubleshooting");
            Settings.LogDetails = GUILayout.Toggle(Settings.LogDetails, " Log every list of choices and why each line was or was not offered");
        }

        private static string Names(KeyCode a, KeyCode b)
        {
            return a == KeyCode.None ? b.ToString() : b == KeyCode.None || b == a ? a.ToString() : a + " or " + b;
        }

        private static void Heading(string text)
        {
            GUILayout.Space(10);
            GUILayout.Label("<b>" + text + "</b>");
        }

        private static void KeyRow(string label, ref KeyCode key, string id)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label + ": " + key, GUILayout.Width(520));
            if (s_Waiting == id)
            {
                GUILayout.Label("press a key...", GUILayout.Width(120));
                Event e = Event.current;
                if (e != null && e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
                {
                    if (e.keyCode != KeyCode.Escape)
                    {
                        key = e.keyCode == KeyCode.Delete ? KeyCode.None : e.keyCode;
                    }
                    s_Waiting = null;
                    e.Use();
                }
            }
            else if (GUILayout.Button("Change", GUILayout.Width(120)))
            {
                s_Waiting = id;
            }
            GUILayout.EndHorizontal();
        }

        internal static void Log(string message) => s_Entry?.Logger.Log(message);

        internal static void Detail(string message)
        {
            if (Settings.LogDetails)
            {
                Log(message);
            }
        }

        internal static void LogException(string message, Exception e) => s_Entry?.Logger.Error(message + ": " + e);
    }
}
