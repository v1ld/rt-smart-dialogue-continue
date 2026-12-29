using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers.Dialog;
using Kingmaker.DialogSystem;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.ElementsSystem.ContextData;
using Kingmaker.UnitLogic.Alignments;
using Kingmaker.Utility.StatefulRandom;

namespace RTSmartContinue
{
    /// <summary>
    /// Answers the rules' questions from the running game: what is attached to an answer, and what
    /// picking it would lead to, read ahead with the game's own preview mode so nothing changes.
    /// </summary>
    internal sealed class GameWorld : IWorld<BlueprintAnswer>
    {
        private static readonly FieldInfo s_Sequences = AccessTools.Field(typeof(DialogController), "m_Sequences");
        private const int MaxLinesAhead = 120;

        private readonly bool m_OfferBracketed;

        internal GameWorld(bool offerBracketed)
        {
            m_OfferBracketed = offerBracketed;
        }

        internal static Result<BlueprintAnswer> Evaluate(List<BlueprintAnswer> shown, List<HashSet<BlueprintAnswer>> stack,
            HashSet<BlueprintAnswer> skipped, bool offerBracketed, bool wayOutWhenDone)
        {
            using (ContextData<DialogController.AnswerTreePreview>.Request())
            using (ContextData<DisableStatefulRandomContext>.Request())
            {
                return new Rules<BlueprintAnswer>(new GameWorld(offerBracketed)).Evaluate(shown, stack, skipped, wayOutWhenDone);
            }
        }

        public string Id(BlueprintAnswer answer) => answer.AssetGuid;

        public bool Used(BlueprintAnswer answer) => Game.Instance.Player.Dialog.SelectedAnswersContains(answer);

        public bool IsSystem(BlueprintAnswer answer) => answer.IsSystem();

        public Look<BlueprintAnswer> Ahead(BlueprintAnswer answer)
        {
            var look = new Look<BlueprintAnswer>();
            Follow(answer, look);
            return look;
        }

        /// <summary>What is attached to the answer itself.</summary>
        public string OwnHarm(BlueprintAnswer a)
        {
            if (a.IsSystem())
            {
                return "system line";
            }
            if (!a.CanSelect())
            {
                return "cannot be selected";
            }
            if (a.SoulMarkShift != null && a.SoulMarkShift.Direction != SoulMarkDirection.None)
            {
                return "conviction shift";
            }
            if (a.SoulMarkRequirement != null && a.SoulMarkRequirement.Direction != SoulMarkDirection.None)
            {
                return "conviction requirement";
            }
            if (a.HasShowCheck || (a.FakeChecks != null && a.FakeChecks.Length > 0))
            {
                return "skill check";
            }
            if (a.SelectConditions != null && a.SelectConditions.HasConditions)
            {
                return "select condition";
            }
            CharacterSelection.Type who = a.CharacterSelection?.SelectionType ?? CharacterSelection.Type.Clear;
            if (who != CharacterSelection.Type.Clear && who != CharacterSelection.Type.Keep)
            {
                return "character pick";
            }
            if (a.GetRewards().Any() || a.GetRequirements().Any())
            {
                return "reward or cost";
            }
            string action = Actions.Consequence(a.OnSelect);
            if (action != null)
            {
                return "action: " + action;
            }
            if (Ids.AskedAboutElsewhere(a.AssetGuid))
            {
                return "asked about elsewhere";
            }
            if (Ids.HidesAnother(a.AssetGuid))
            {
                return "either-or (hides another answer)";
            }
            string text = a.DisplayText;
            if (string.IsNullOrWhiteSpace(text))
            {
                return "no text";
            }
            if (!m_OfferBracketed && text.TrimStart().StartsWith("["))
            {
                return "bracketed line (setting)";
            }
            return null;
        }

        private sealed class LocalSequence
        {
            public BlueprintCueSequence Blueprint;
            public int NextIndex;
        }

        /// <summary>Plays forward from an answer, as the game would, without changing anything.</summary>
        private static void Follow(BlueprintAnswer answer, Look<BlueprintAnswer> outcome)
        {
            var sequences = new Stack<LocalSequence>();
            BlueprintCueBase cue = answer.IsExit() ? null : answer.NextCue?.Select();
            for (int guard = 0; ; guard++)
            {
                if (guard > MaxLinesAhead)
                {
                    Unknown(outcome, "too long to read ahead");
                    return;
                }
                if (cue == null)
                {
                    // Like the game: continue a running sequence, or stop.
                    while (cue == null && sequences.Count > 0)
                    {
                        LocalSequence top = sequences.Peek();
                        cue = NextInSequence(top);
                        if (cue != null)
                        {
                            break;
                        }
                        sequences.Pop();
                        BlueprintSequenceExit exit = top.Blueprint.Exit;
                        if (exit == null)
                        {
                            continue;
                        }
                        cue = exit.Continue?.Select();
                        if (cue == null)
                        {
                            List<BlueprintAnswer> afterExit = Resolve(exit.Answers.Dereference());
                            if (afterExit.Count > 0)
                            {
                                outcome.Next = afterExit;
                                return;
                            }
                        }
                    }
                    if (cue == null)
                    {
                        if (GameHasRunningSequence())
                        {
                            Unknown(outcome, "continues a scripted sequence");
                        }
                        return; // the conversation ends
                    }
                }

                if (cue is BlueprintCue basic)
                {
                    string harm = Actions.Consequence(basic.OnShow) ?? Actions.Consequence(basic.OnStop);
                    if (harm != null)
                    {
                        harm = "action: " + harm;
                    }
                    else if (basic.SoulMarkShift != null && basic.SoulMarkShift.Direction != SoulMarkDirection.None)
                    {
                        harm = "conviction shift on a reply";
                    }
                    else if (basic.GetRewards().Any())
                    {
                        harm = "reward on a reply";
                    }
                    else if (Ids.AskedAboutElsewhere(basic.AssetGuid))
                    {
                        harm = "reply asked about elsewhere";
                    }
                    if (harm != null && outcome.Harm == null)
                    {
                        outcome.Harm = harm;
                    }
                    BlueprintCueBase next = basic.Continue?.Select();
                    if (next != null)
                    {
                        cue = next;
                        continue;
                    }
                    List<BlueprintAnswer> answers = Resolve(basic.Answers.Dereference());
                    if (answers.Count > 0)
                    {
                        outcome.Next = answers;
                        return;
                    }
                    cue = null;
                    continue;
                }
                if (cue is BlueprintCueSequence sequence)
                {
                    if (Ids.AskedAboutElsewhere(sequence.AssetGuid) && outcome.Harm == null)
                    {
                        outcome.Harm = "reply asked about elsewhere";
                    }
                    sequences.Push(new LocalSequence { Blueprint = sequence });
                    cue = null;
                    continue;
                }
                if (cue is BlueprintCheck)
                {
                    Unknown(outcome, "skill check");
                    return;
                }
                Unknown(outcome, cue is BlueprintBookPage ? "book event" : "unknown kind of line");
                return;
            }
        }

        private static void Unknown(Look<BlueprintAnswer> outcome, string why)
        {
            outcome.Unknown = true;
            outcome.Next = null;
            if (outcome.Harm == null)
            {
                outcome.Harm = why;
            }
        }

        private static BlueprintCueBase NextInSequence(LocalSequence sequence)
        {
            var cues = sequence.Blueprint.Cues;
            while (sequence.NextIndex < cues.Count)
            {
                BlueprintCueBase cue = cues[sequence.NextIndex++].Get();
                if (cue != null && cue.CanShow())
                {
                    return cue;
                }
            }
            return null;
        }

        /// <summary>The answers the game would show for these entries: the first usable list, else the loose answers.</summary>
        private static List<BlueprintAnswer> Resolve(IEnumerable<BlueprintAnswerBase> entries)
        {
            List<BlueprintAnswerBase> all = entries.Where(e => e != null).ToList();
            foreach (BlueprintAnswerBase entry in all)
            {
                if (entry is BlueprintAnswersList list && list.CanSelect())
                {
                    return Resolve(list.Answers.Dereference());
                }
            }
            var shown = new List<BlueprintAnswer>();
            foreach (BlueprintAnswerBase entry in all)
            {
                if (entry is BlueprintAnswer answer && answer.CanShow())
                {
                    shown.Add(answer);
                }
            }
            return shown;
        }

        private static bool GameHasRunningSequence()
        {
            try
            {
                var running = s_Sequences?.GetValue(Game.Instance.DialogController) as ICollection;
                // If it cannot be read, assume one is running: the line is then not offered.
                return running == null || running.Count > 0;
            }
            catch
            {
                return true;
            }
        }
    }
}
