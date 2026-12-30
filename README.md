# Smart Dialogue Continue

A Unity Mod Manager mod for Warhammer 40,000: Rogue Trader. Walk through
conversations with Space: a small gold mark, `»`, sits on one of the answers,
Space selects that answer, and the up and down keys move the mark.

It is meant for keyboard play, and is especially useful with keyboard and mouse
controls mapped onto a controller, where steering a pointer to each answer is slow.

Download: <https://www.nexusmods.com/warhammer40kroguetrader/mods/941>

Written against game version 1.7.2 and tested there with keyboard and mouse.

## What it does

- **Space selects the marked line.** The mark starts on the first line you have
  not selected yet, so repeated presses work through a list from the top.
- **The up and down keys move the mark** over every line, wrapping at the ends.
  By default these are the game's camera forward and back keys, which do nothing
  else during a conversation.
- **Backspace skips the marked line** for the rest of the conversation. Picking
  it by number brings it back.
- **A "more inside" mark, `(...)`,** appears on a topic opened before that still
  has something unselected behind it.
- The marked line is always scrolled into view.
- Number keys and the mouse work as before. The mod never selects a line by
  itself. By default no line can be selected in the first second after a list
  appears.

## Settings

In the Unity Mod Manager window (Ctrl+F10):

- **How Space works.** One press (default): the mark is always visible. Two
  presses: the mark is hidden until Space or a move key is pressed once. The delay
  before a line can be selected is set here too: 1 second, from 0 to 3.
- **Where the mark starts.** Purely positional (default): the first line not
  selected yet; nothing about the lines is given away. Content-aware: the next
  line without consequences, or no line. This shows you which lines matter
  before you choose, so leave it off if you would rather not know.
- **Marks.** The look of both marks, and whether "more inside" is shown.
- **Keys.** Select, skip and the move keys can be rebound.
- **Troubleshooting.** Detailed logging to the Unity Mod Manager log.

## Install

The game comes with Unity Mod Manager built in; no other mod is needed.

Download the mod from
[Nexus Mods](https://www.nexusmods.com/warhammer40kroguetrader/mods/941),
or build it as described below.
Copy the `RTSmartContinue` folder, with `RTSmartContinue.dll` and `Info.json`, to
`<LocalLow>/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/RTSmartContinue/`,
then start the game.

`<LocalLow>` is `%USERPROFILE%\AppData\LocalLow` on Windows. On Linux and the
Steam Deck it is inside the game's Proton prefix:
`steamapps/compatdata/2186680/pfx/drive_c/users/steamuser/AppData/LocalLow`.

The mod stores nothing in your saves. To remove it, delete the folder.

## Compatibility and limits

- Keyboard and mouse mode only. The game's gamepad mode has a different dialogue
  screen, and the mod does nothing there.
- Book events and other special screens are left alone.
- The content-aware start relies on a list made from the game's data for version
  1.7.2. Conversations added by a later update may not be judged correctly. The
  purely positional start does not use the list.
- Not tested in co-op.

## Building from source

### Prerequisites

- The .NET 8 SDK or newer. No NuGet packages are used.
- Your own copy of the game, for the reference DLLs.

### Reference DLLs

The mod compiles against the game's own DLLs. They are copyrighted, are not
included in this repository and must not be redistributed.

1. Make an empty folder for them.
2. Copy into it the DLLs listed below from the game's `WH40KRT_Data/Managed`
   folder.
3. Copy `UnityModManager.dll` into it as well. It is in
   `<LocalLow>/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/`.

<details>
<summary>DLLs from <code>WH40KRT_Data/Managed</code> (52)</summary>

```
0Harmony.dll
Assembly-CSharp-firstpass.dll
Code.dll
ContextData.dll
Core.Async.dll
DOTween.dll
Kingmaker.Blueprints.Attributes.dll
Kingmaker.Blueprints.Base.dll
Kingmaker.Controllers.Enums.dll
Kingmaker.Controllers.Interfaces.dll
Kingmaker.ElementsSystem.Interfaces.dll
Kingmaker.EntitySystem.Stats.Base.dll
Kingmaker.Enums.dll
Kingmaker.GameInfo.dll
Kingmaker.PubSubSystem.Core.Interfaces.dll
Kingmaker.Settings.Interfaces.dll
Kingmaker.UI.InputSystems.Enums.dll
Kingmaker.Utility.Enums.dll
Kingmaker.Utility.FlagCountable.dll
Kingmaker.Utility.Random.dll
LocalizationShared.dll
Newtonsoft.Json.dll
Owlcat.Runtime.Core.dll
Owlcat.Runtime.UI.dll
Owlcat.Runtime.UniRx.dll
PFlog.dll
Rewired_Core.dll
RogueTrader.GameCore.dll
RogueTrader.SharedTypes.dll
StatefulRandom.dll
System.Core.dll
System.Runtime.dll
System.Xml.dll
System.dll
UberLogger.dll
UniRx.dll
Unity.TextMeshPro.dll
UnityEngine.AnimationModule.dll
UnityEngine.CoreModule.dll
UnityEngine.IMGUIModule.dll
UnityEngine.InputLegacyModule.dll
UnityEngine.JSONSerializeModule.dll
UnityEngine.PhysicsModule.dll
UnityEngine.SharedInternalsModule.dll
UnityEngine.TextRenderingModule.dll
UnityEngine.UI.dll
UnityEngine.UIModule.dll
UnityEngine.dll
Utility.DotNetExtensions.dll
Utility.UnityExtensions.dll
mscorlib.dll
netstandard.dll
```

</details>

### Build

    dotnet build -c Release src/RTSmartContinue -p:RTRefs=<folder with the reference DLLs>

Give the full path of the folder. Instead of `-p:RTRefs` you can set the
`RT_REFS` environment variable. The result is `dist/RTSmartContinue/` with
`RTSmartContinue.dll` and `Info.json`, ready to install.

### Tests

The content-aware rules have tests. They need the .NET 8 runtime but no game files:

    dotnet run --project tests/RulesTests

### Source layout

| Folder | Contents |
|---|---|
| `src/RTSmartContinue/` | the mod: C# sources, project file, `Info.json` |
| `tests/RulesTests/` | tests of the content-aware rules |
| `tools/` | Python scripts that analyse the game's dialogue data and generate `checked-ids.txt`; not needed to build |

Files of the mod:

| File | Role |
|---|---|
| Main.cs | Unity Mod Manager entry point and the settings window |
| Settings.cs | saved settings and their limits |
| Controller.cs | the cursor: where it starts, the keys, skipping, scrolling it into view |
| Marks.cs | draws the cursor and the "more inside" mark into the answer lines |
| Patches.cs | the one Harmony patch, on the view that shows an answer |
| Rules.cs | the content-aware rules, free of game types |
| GameWorld.cs | answers the rules' questions from the game: what a line leads to, what is attached to it |
| Actions.cs | tells staging (camera, animation) from actions with consequences, also inside cutscenes |
| Ids.cs, checked-ids.txt | identifiers of answers the game checks from elsewhere, or that exclude one another |

[DESIGN.md](DESIGN.md) explains why the mod works the way it does.

### Notes for modders

- Written against game version 1.7.2. The mod patches one private method,
  `DialogAnswerBaseView.SetAnswer`, to know which answer each line on screen
  shows. Everything else reads public state each frame.
- A line is selected through the game's own answer view, exactly as a click or
  a number key would, so the conversation cannot get into a state the game does
  not know.
- The cursor is text added to the answer line, after the game's own indent tag.
  The game's colours and layout are left alone.
- `Rules.cs` is plain C# with no game types, which is why it can be tested on
  its own. Looking ahead into what an answer leads to runs under the game's own
  preview context, so nothing is marked as seen by looking.
- `checked-ids.txt` was generated from the game's data for version 1.7.2. It
  only matters for the content-aware cursor start. After a game update that adds
  conversations it may be incomplete; the purely positional start does not use it.

## Licence

MIT; see [LICENSE](LICENSE). The game and its DLLs belong to their owners and are
not covered by it.
