using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints.Root;
using Kingmaker.Code.UI.MVVM.View.Dialog.Dialog;
using Kingmaker.Controllers.Dialog;
using Kingmaker.DialogSystem.Blueprints;
using UnityEngine;
using UnityModManagerNet;

namespace RTSmartContinue
{
    /// <summary>Watches the conversation on screen, keeps the marks right and answers the two keys.</summary>
    internal static class Controller
    {
        // The lists of choices seen in this conversation, outermost first; the last is on screen.
        private static readonly List<HashSet<BlueprintAnswer>> s_Stack = new List<HashSet<BlueprintAnswer>>();
        private static readonly HashSet<BlueprintAnswer> s_Skipped = new HashSet<BlueprintAnswer>();
        private static readonly HashSet<BlueprintAnswer> s_MoreInside = new HashSet<BlueprintAnswer>();

        private static BlueprintDialog s_Dialog;
        private static BlueprintCue s_Cue;
        private static int s_Tick = -1;
        private static string s_ListKey;

        private static Result<BlueprintAnswer> s_Result;
        private static bool s_Armed;      // two-press mode: the mark is showing
        private static bool s_Taken;      // a line was taken; wait for the next choices
        private static float s_ShownAt;
        private static bool s_MarkMissing; // already reported for these choices
        private static float s_MissingSince = -1f;
        private static BlueprintAnswer s_Scrolled; // the line the list was last scrolled to
        private static BlueprintAnswer s_Cursor; // the line the take key would say; null = none

        internal static void Reset()
        {
            s_Stack.Clear();
            s_Skipped.Clear();
            s_MoreInside.Clear();
            s_Dialog = null;
            s_Cue = null;
            s_Tick = -1;
            s_ListKey = null;
            s_Result = null;
            s_Armed = false;
            s_Taken = false;
            s_Cursor = null;
        }

        internal static void Update(Settings settings)
        {
            DialogController dialog = Game.Instance?.DialogController;
            if (dialog == null || dialog.Dialog == null)
            {
                if (s_Dialog != null)
                {
                    Marks.Clear(settings);
                    Reset();
                }
                return;
            }
            if (dialog.CurrentCue == null)
            {
                return; // between two lines
            }
            if (dialog.Dialog.Type != DialogType.Common || Multiplayer())
            {
                Idle(settings);
                return;
            }
            if (!ReferenceEquals(dialog.Dialog, s_Dialog))
            {
                Reset();
                s_Dialog = dialog.Dialog;
                Main.Detail("Conversation: " + s_Dialog.name);
            }

            List<BlueprintAnswer> shown = dialog.Answers.Where(a => a != null).ToList();
            if (shown.Count == 0 || shown.Any(a => a.IsSystem()) || dialog.CuePlayScheduled || dialog.DialogStopScheduled)
            {
                // Plain Continue and End stay the game's business; a lone one only gets the mark,
                // since the game's own key says it.
                Idle(settings);
                bool lone = settings.MarkLoneContinue && shown.Count == 1 && shown[0].IsSystem()
                    && !dialog.CuePlayScheduled && !dialog.DialogStopScheduled;
                Marks.Apply(lone ? shown[0] : null, null, settings);
                if (lone && settings.TakeKey != KeyCode.Space && Input.GetKeyDown(settings.TakeKey) && !ModifierHeld()
                    && !(UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened))
                {
                    // The game listens for its own key; a rebound take key has to do it here.
                    Marks.ViewFor(shown[0])?.Confirm();
                }
                return;
            }

            string key = string.Join(",", shown.Select(a => a.AssetGuid));
            if (!ReferenceEquals(dialog.CurrentCue, s_Cue) || dialog.CurrentCueUpdateTick != s_Tick || key != s_ListKey)
            {
                s_Cue = dialog.CurrentCue;
                s_Tick = dialog.CurrentCueUpdateTick;
                s_ListKey = key;
                s_Armed = false;
                s_Taken = false;
                s_ShownAt = Time.unscaledTime;
                // Saying a skipped line by number takes the skip back.
                int before = s_Skipped.Count;
                s_Skipped.RemoveWhere(a => dialog.LocalSelectedAnswers.Contains(a));
                if (s_Skipped.Count != before)
                {
                    Main.Detail("A skipped line was said by number; it is no longer skipped.");
                }
                s_MarkMissing = false;
                s_Scrolled = null;
                Enter(shown);
                Evaluate(shown, settings, "Choices");
                s_Cursor = Start(settings);
                Main.Detail("Cursor starts on: " + (s_Cursor == null ? "no line" : Short(s_Cursor)));
                s_Scrolled = null;
            }
            if (s_Cursor != null && !shown.Contains(s_Cursor))
            {
                s_Cursor = null;
            }
            if (s_Result == null)
            {
                return;
            }

            bool markVisible = s_Cursor != null && !s_Taken && (settings.MarkAlwaysVisible || s_Armed);
            bool drawn = Marks.Apply(markVisible ? s_Cursor : null, settings.ShowMoreInsideMark ? s_MoreInside : null, settings);
            if (drawn)
            {
                s_MissingSince = -1f;
                BlueprintAnswer showing = markVisible ? s_Cursor : null;
                // The take key must never select a line that is out of view. On a fresh list the game
                // places its own text first, so wait a moment before moving anything.
                if (!ReferenceEquals(showing, s_Scrolled) && Time.unscaledTime - s_ShownAt > 0.3f)
                {
                    s_Scrolled = showing;
                    ScrollTo(showing);
                }
            }
            else if (s_MissingSince < 0f)
            {
                s_MissingSince = Time.unscaledTime; // the game may still be drawing the lines
            }
            else if (!s_MarkMissing && Time.unscaledTime - s_MissingSince > 1f)
            {
                s_MarkMissing = true;
                Main.Log("The mark could not be drawn: its line is not on screen. " + Short(s_Cursor));
            }

            if (s_Taken || UnityModManager.UI.Instance != null && UnityModManager.UI.Instance.Opened || ModifierHeld())
            {
                return;
            }
            KeyCode up1, up2, down1, down2;
            MoveKeys(settings, out up1, out up2, out down1, out down2);
            int move = Down(down1) || Down(down2) ? 1 : Down(up1) || Down(up2) ? -1 : 0;
            if (Input.GetKeyDown(settings.TakeKey))
            {
                if (s_Cursor == null)
                {
                    Main.Detail("Take key: the cursor is on no line.");
                }
                else if (!settings.MarkAlwaysVisible && !s_Armed)
                {
                    s_Armed = true;
                    Main.Detail("Cursor shown on: " + Short(s_Cursor));
                }
                else if (Time.unscaledTime - s_ShownAt < settings.GuardSeconds)
                {
                    Main.Detail("Take key ignored: inside the guard delay.");
                }
                else
                {
                    DialogAnswerBaseView view = Marks.ViewFor(s_Cursor);
                    if (view == null)
                    {
                        Main.Log("The marked line is not on screen; nothing taken.");
                    }
                    else
                    {
                        Main.Log("Taken: " + Short(s_Cursor));
                        s_Taken = true;
                        s_Armed = false;
                        view.Confirm();
                    }
                }
            }
            else if (move != 0)
            {
                // Moving is the player's own choice of line: every line that can be said is reachable.
                List<BlueprintAnswer> can = shown.Where(a => a.CanSelect()).ToList();
                if (can.Count == 0)
                {
                    return;
                }
                if (!markVisible && s_Cursor != null)
                {
                    // Hidden so far: the first press only shows where the cursor is.
                }
                else
                {
                    int at = s_Cursor == null ? -1 : can.IndexOf(s_Cursor);
                    int next = at < 0 ? (move > 0 ? 0 : can.Count - 1) : (at + move + can.Count) % can.Count;
                    s_Cursor = can[next];
                }
                s_Armed = true;
                s_MarkMissing = false;
                Main.Detail("Cursor moved to: " + Short(s_Cursor));
            }
            else if (Input.GetKeyDown(settings.SkipKey))
            {
                if (!markVisible)
                {
                    Main.Detail("Skip key ignored: no cursor is showing.");
                    return;
                }
                Main.Log("Skipped for this conversation: " + Short(s_Cursor));
                s_Skipped.Add(s_Cursor);
                s_MarkMissing = false;
                Evaluate(shown, settings, "After skip");
                s_Cursor = Start(settings);
                if (s_Cursor == null)
                {
                    s_Armed = false;
                }
            }
        }

        /// <summary>A long list scrolls on a small screen: bring the cursor's line into view.</summary>
        private static void ScrollTo(BlueprintAnswer answer)
        {
            try
            {
                DialogAnswerBaseView view = answer == null ? null : Marks.ViewFor(answer);
                var scroll = view == null ? null : view.GetComponentInParent<Kingmaker.UI.Common.ScrollRectExtended>();
                if (scroll != null)
                {
                    scroll.EnsureVisibleVertical(view.transform as RectTransform, 8f, smoothly: true, needPinch: false);
                }
            }
            catch (Exception e)
            {
                Main.Detail("Could not scroll to the cursor: " + e.Message);
            }
        }

        private static bool Down(KeyCode key) => key != KeyCode.None && Input.GetKeyDown(key);

        /// <summary>
        /// The keys that move the cursor: the game's own camera up and down keys (both bindings of
        /// each) if the player wants that and they can be read, otherwise the mod's own.
        /// </summary>
        internal static void MoveKeys(Settings settings, out KeyCode up1, out KeyCode up2, out KeyCode down1, out KeyCode down2)
        {
            up1 = settings.UpKey; up2 = settings.UpKeyAlt; down1 = settings.DownKey; down2 = settings.DownKeyAlt;
            if (!settings.UseGameMoveKeys)
            {
                return;
            }
            try
            {
                var general = Kingmaker.Settings.SettingsRoot.Controls.Keybindings.General;
                var up = general.CameraUp.GetValue();
                var down = general.CameraDown.GetValue();
                if ((up.Binding1.Key != KeyCode.None || up.Binding2.Key != KeyCode.None)
                    && (down.Binding1.Key != KeyCode.None || down.Binding2.Key != KeyCode.None))
                {
                    up1 = up.Binding1.Key; up2 = up.Binding2.Key; down1 = down.Binding1.Key; down2 = down.Binding2.Key;
                }
            }
            catch
            {
                // not readable in this game version: the mod's own keys stay
            }
        }

        /// <summary>
        /// Where the cursor starts when choices appear. Content-aware: the line the rules pick, which
        /// is never a consequential one. Otherwise purely by position: the first line not yet said.
        /// </summary>
        private static BlueprintAnswer Start(Settings settings)
        {
            if (s_Result == null)
            {
                return null;
            }
            if (settings.ContentAwareStart)
            {
                return s_Result.HasCandidate ? s_Result.Candidate : null;
            }
            foreach (Line<BlueprintAnswer> line in s_Result.Lines)
            {
                if (line.Unused && !line.Skipped && line.Answer.CanSelect())
                {
                    return line.Answer;
                }
            }
            return null;
        }

        private static void Idle(Settings settings)
        {
            if (s_Result != null)
            {
                s_Result = null;
                s_ListKey = null;
                s_Cue = null;
                s_Armed = false;
                s_MoreInside.Clear();
                Marks.Clear(settings);
            }
        }

        /// <summary>Keeps the stack of lists: coming back to an earlier list drops everything below it.</summary>
        private static void Enter(List<BlueprintAnswer> shown)
        {
            Rules<BlueprintAnswer>.Enter(s_Stack, shown);
        }

        private static void Evaluate(List<BlueprintAnswer> shown, Settings settings, string what)
        {
            try
            {
                s_Result = GameWorld.Evaluate(shown, s_Stack, s_Skipped, settings.OfferBracketedLines, settings.OfferWayOutWhenDone);
            }
            catch (Exception e)
            {
                Main.LogException("Could not read these choices; nothing is offered", e);
                s_Result = new Result<BlueprintAnswer>();
            }
            s_MoreInside.Clear();
            foreach (Line<BlueprintAnswer> line in s_Result.Lines)
            {
                if (line.MoreInside)
                {
                    s_MoreInside.Add(line.Answer);
                }
            }
            if (settings.LogDetails)
            {
                var text = new StringBuilder();
                text.Append(what).Append(" (depth ").Append(s_Stack.Count).Append("):");
                int number = 1;
                foreach (Line<BlueprintAnswer> line in s_Result.Lines)
                {
                    text.Append("\n    ").Append(number++).Append(s_Result.HasCandidate && ReferenceEquals(line.Answer, s_Result.Candidate) ? " * " : "   ");
                    text.Append(line.Used ? (line.MoreInside ? "[used, more inside] " : "[used] ") : "[new] ");
                    text.Append(line.Kind).Append(", ").Append(line.Harm == null ? "harmless" : "not harmless: " + line.Harm);
                    if (line.Skipped)
                    {
                        text.Append(", skipped");
                    }
                    text.Append("  ").Append(Short(line.Answer));
                }
                text.Append("\n    => ").Append(!s_Result.HasCandidate ? "no candidate" : s_Result.Rule);
                Main.Log(text.ToString());
            }
        }

        private static string Short(BlueprintAnswer answer)
        {
            string text = answer.DisplayText ?? "";
            text = text.Replace("\n", " ");
            return (text.Length > 70 ? text.Substring(0, 70) + "..." : text) + "  {" + answer.name + "}";
        }

        private static bool ModifierHeld()
        {
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
                || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)
                || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        }

        // Co-op conversations use voting; the mod stays out. Read by reflection to avoid a hard
        // dependency on the network classes.
        private static PropertyInfo s_NetState;
        private static object s_NetGame;
        private static bool s_NetLooked;

        private static bool Multiplayer()
        {
            try
            {
                if (!s_NetLooked)
                {
                    s_NetLooked = true;
                    Type manager = AccessTools.TypeByName("Kingmaker.Networking.PhotonManager");
                    s_NetGame = manager == null ? null : AccessTools.Field(manager, "NetGame")?.GetValue(null);
                    s_NetState = s_NetGame == null ? null : AccessTools.Property(s_NetGame.GetType(), "CurrentState");
                }
                return s_NetState != null && s_NetState.GetValue(s_NetGame, null)?.ToString() == "Playing";
            }
            catch
            {
                return false;
            }
        }
    }
}
