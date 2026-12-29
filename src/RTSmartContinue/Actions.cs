using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;

namespace RTSmartContinue
{
    /// <summary>
    /// Decides whether a list of game actions only stages the scene (sound, camera, animation) or
    /// changes the game. Anything not known to be staging counts as changing the game.
    /// </summary>
    internal static class Actions
    {
        // Actions that only affect presentation.
        private static readonly HashSet<string> s_Staging = new HashSet<string>
        {
            "PlayAnimationOneShot", "Play2DSound", "Play3DSound", "UnitLookAt", "SetMusicSoundState",
            "SetSoundState", "CameraToPosition", "SpawnFx", "ControllableActionAnimatorSetState",
            "SetCutsceneAuraVisual", "StopCutscene",
        };

        // Cutscene commands that only affect presentation.
        private static readonly HashSet<string> s_StagingCommands = new HashSet<string>
        {
            "CommandDelay", "CommandUnitPlayCutsceneAnimation", "CommandMoveUnit", "CommandControlCamera",
            "CommandBarkUnit", "CommandUnitLookAt", "CommandFadeout", "CommandBarkEntity",
            "CommandAddFogOfWarRevealer", "CommandActivateGate", "CommandCameraFollow", "CommandPlayTimeline",
            "CommandMoveCamera", "CommandCameraShake", "CommandFadeoutAdvanced",
            "CommandUnitAnimationCoverBlocker", "CommandMoveByPath", "CommandStopUnit",
            "CommandInstantiatePrefab", "CommandMarkHiddenSpan", "CommandMarkUntargetableSpan",
            "CommandMarkUnitControlled", "CommandMarkOnPlatform", "CommandMarkPartyHiddenSpan",
            "CommandMarkPartyOnPlatform", "CommandMarkOnElevatorSpan", "CommandMarkPartyOnElevatorSpan",
            "CommandSaveFogOfWar", "CommandIgnoreCombat",
        };

        private static readonly FieldInfo s_CutsceneField = AccessTools.Field(typeof(PlayCutscene), "m_Cutscene");

        // Blueprints do not change while the game runs, so results are kept for the session.
        private static readonly Dictionary<object, string> s_Cache = new Dictionary<object, string>();

        /// <summary>True if this game version has what the cutscene reading relies on.</summary>
        internal static bool CanReadCutscenes => s_CutsceneField != null;

        /// <summary>Null if the actions only stage the scene, otherwise the first thing that does more.</summary>
        internal static string Consequence(ActionList list)
        {
            if (list == null || list.Actions == null || list.Actions.Length == 0)
            {
                return null;
            }
            if (s_Cache.TryGetValue(list, out string known))
            {
                return known;
            }
            s_Cache[list] = "action (loop)"; // guards against a list that reaches itself
            string result = null;
            try
            {
                foreach (GameAction action in list.Actions)
                {
                    result = Consequence(action);
                    if (result != null)
                    {
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                result = "action (unreadable: " + e.GetType().Name + ")";
            }
            s_Cache[list] = result;
            return result;
        }

        private static string Consequence(GameAction action)
        {
            if (action == null)
            {
                return null;
            }
            string name = action.GetType().Name;
            if (s_Staging.Contains(name))
            {
                return null;
            }
            if (action is Conditional conditional)
            {
                // Which branch runs is not known in advance: both must be harmless.
                return Consequence(conditional.IfTrue) ?? Consequence(conditional.IfFalse);
            }
            if (action is RunActionHolder holder)
            {
                ActionsHolder target = holder.Holder?.Get();
                return target == null ? "action holder (missing)" : Consequence(target.Actions);
            }
            if (action is PlayCutscene play)
            {
                if (s_CutsceneField == null)
                {
                    return "cutscene (unreadable)";
                }
                var reference = s_CutsceneField.GetValue(play) as Kingmaker.Blueprints.CutsceneReference;
                Cutscene cutscene = reference?.Get();
                return cutscene == null ? "cutscene (missing)" : Consequence(cutscene);
            }
            return name;
        }

        private static string Consequence(Cutscene cutscene)
        {
            if (s_Cache.TryGetValue(cutscene, out string known))
            {
                return known;
            }
            s_Cache[cutscene] = "cutscene (loop)";
            string result = Consequence(cutscene.OnStopped) ?? Consequence(cutscene.OnFinished);
            var seen = new HashSet<Gate>();
            var open = new Stack<Gate>();
            open.Push(cutscene);
            int budget = 4000;
            while (result == null && open.Count > 0)
            {
                Gate gate = open.Pop();
                if (gate == null || !seen.Add(gate))
                {
                    continue;
                }
                foreach (Track track in gate.Tracks)
                {
                    foreach (CommandBase command in track.Commands)
                    {
                        if (command == null)
                        {
                            continue;
                        }
                        if (--budget < 0)
                        {
                            result = "cutscene (too large to read)";
                            break;
                        }
                        string name = command.GetType().Name;
                        if (command is CommandAction run)
                        {
                            result = Consequence(run.Action);
                        }
                        else if (!s_StagingCommands.Contains(name))
                        {
                            result = "cutscene: " + name;
                        }
                        if (result != null)
                        {
                            break;
                        }
                    }
                    if (result != null)
                    {
                        break;
                    }
                    Gate end = track.EndGate;
                    if (end != null)
                    {
                        open.Push(end);
                    }
                }
            }
            s_Cache[cutscene] = result;
            return result;
        }
    }
}
