using UnityEngine;
using UnityModManagerNet;

namespace RTSmartContinue
{
    /// <summary>Saved by UMM as Settings.xml in the mod's folder.</summary>
    public class Settings : UnityModManager.ModSettings
    {
        /// <summary>False (default): the first press shows the mark, the second takes the line.</summary>
        public bool MarkAlwaysVisible = true;

        /// <summary>Only for the always-visible mode: seconds after the choices appear before Space works.</summary>
        public float GuardSeconds = 1f;

        public bool OfferBracketedLines = true;
        public bool ShowMoreInsideMark = true;

        /// <summary>A lone Continue or End line carries the take mark at once, in either mode.</summary>
        public bool MarkLoneContinue = true;

        /// <summary>When every line on screen has been said, offer the single harmless way back up or out.</summary>
        public bool OfferWayOutWhenDone = true;

        public KeyCode TakeKey = KeyCode.Space;
        public KeyCode SkipKey = KeyCode.Backspace;
        /// <summary>True (default): the cursor moves with the game's own camera up and down keys.</summary>
        public bool UseGameMoveKeys = true;

        public KeyCode UpKey = KeyCode.UpArrow;
        public KeyCode UpKeyAlt = KeyCode.W;
        public KeyCode DownKey = KeyCode.DownArrow;
        public KeyCode DownKeyAlt = KeyCode.S;

        /// <summary>
        /// False (default): the cursor starts on the first line not yet said, whatever it does.
        /// True: it starts on the next line that has no consequences, or on no line.
        /// </summary>
        public bool ContentAwareStart = false;

        /// <summary>Which look the take mark has.</summary>
        public int MarkStyle = 0;

        /// <summary>Which look the more-inside mark has.</summary>
        public int MoreStyle = 0;

        public bool LogDetails = true;

        public override void Save(UnityModManager.ModEntry modEntry)
        {
            Save(this, modEntry);
        }

        public void Clamp()
        {
            GuardSeconds = Mathf.Clamp(GuardSeconds, 0f, 3f);
            MarkStyle = Mathf.Clamp(MarkStyle, 0, Marks.StyleNames.Length - 1);
            MoreStyle = Mathf.Clamp(MoreStyle, 0, Marks.MoreNames.Length - 1);
        }
    }
}
