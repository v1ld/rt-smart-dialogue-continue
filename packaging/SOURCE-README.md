# Smart Dialogue Continue: source

Source code of Smart Dialogue Continue, a Unity Mod Manager mod for Warhammer
40,000: Rogue Trader. It puts a cursor on the answers of a conversation: Space
selects the line under it, and the up and down keys move it. This archive is the
source of version @VERSION@; the ready-to-use mod is the other download.

## Layout

    src/RTSmartContinue/   the mod: C# sources, project file, Info.json
    tests/RulesTests/      tests of the content-aware rules; they need no game files
    reference-dlls.txt     the game DLLs the mod was compiled against
    LICENSE                MIT

| File | Role |
|---|---|
| Main.cs | Unity Mod Manager entry point and the settings window |
| Settings.cs | saved settings and their limits |
| Controller.cs | the cursor: where it starts, the keys, skipping, scrolling it into view |
| Marks.cs | draws the cursor and the "more inside" mark into the answer lines |
| Patches.cs | the one Harmony hook, on the view that shows an answer |
| Rules.cs | the content-aware rules, free of game types |
| GameWorld.cs | answers the rules' questions from the game: what a line leads to, what is attached to it |
| Actions.cs | tells staging (camera, animation) from actions with consequences, also inside cutscenes |
| Ids.cs, checked-ids.txt | identifiers of answers the game checks from elsewhere, or that exclude one another |

## Build

You need the .NET 8 SDK (or newer) and your own copy of the game. No NuGet
packages are used. The mod compiles against the game's own DLLs, which are not
included here and must not be redistributed.

1. Make an empty directory for the reference DLLs.
2. Copy into it the DLLs from the game's `WH40KRT_Data/Managed` directory that
   are listed in `reference-dlls.txt`.
3. Copy `UnityModManager.dll` into it as well. It is in
   `<LocalLow>/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/`.
4. Build:

       dotnet build -c Release src/RTSmartContinue -p:RTRefs=/path/to/that/directory

   Instead of `-p:RTRefs` you can set the `RT_REFS` environment variable.

The result is `dist/RTSmartContinue/` with `RTSmartContinue.dll` and `Info.json`.

The tests of the rules run without the game:

    dotnet run --project tests/RulesTests

`<LocalLow>` is `%USERPROFILE%\AppData\LocalLow` on Windows. On Linux and the
Steam Deck it is inside the game's Proton prefix:
`steamapps/compatdata/2186680/pfx/drive_c/users/steamuser/AppData/LocalLow`.

## Install

Copy `dist/RTSmartContinue/` to
`<LocalLow>/Owlcat Games/Warhammer 40000 Rogue Trader/UnityModManager/RTSmartContinue/`.

## Notes for modders

- Written against game version 1.7.2. The mod hooks one private method,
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

MIT; see `LICENSE`. The game and its DLLs belong to their owners and are not
covered by it.
