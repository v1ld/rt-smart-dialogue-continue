using System.Reflection;
using HarmonyLib;
using Kingmaker.Code.UI.MVVM.View.Dialog.Dialog;

namespace RTSmartContinue
{
    internal static class Patches
    {
        /// <summary>Throws if the game no longer has the method, so the mod can say so.</summary>
        internal static void Install(Harmony harmony)
        {
            MethodInfo setAnswer = AccessTools.Method(typeof(DialogAnswerBaseView), "SetAnswer");
            if (setAnswer == null)
            {
                throw new System.MissingMethodException("DialogAnswerBaseView.SetAnswer");
            }
            harmony.Patch(setAnswer, postfix: new HarmonyMethod(typeof(Patches), nameof(AfterSetAnswer)));
        }

        private static void AfterSetAnswer(DialogAnswerBaseView __instance)
        {
            if (Main.Enabled)
            {
                Marks.Register(__instance);
            }
        }
    }
}
