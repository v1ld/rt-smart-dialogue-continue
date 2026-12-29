# Smart Dialogue Continue

A Unity Mod Manager mod for Warhammer 40,000: Rogue Trader. Walk through
conversations with Space: a small gold mark, `»`, sits on one of the answers,
Space selects that answer, and the up and down keys move the mark.

It is meant for keyboard play, and is especially useful with keyboard and mouse
controls mapped onto a controller, where steering a pointer to each answer is slow.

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
  itself, and no line can be selected in the first second after a list appears.

## Settings

In the Unity Mod Manager window (Ctrl+F10):

- **How Space works.** One press (default): the mark is always visible. Two
  presses: the mark is hidden until Space or a move key is pressed once.
- **Where the mark starts.** Purely positional (default): the first line not
  selected yet; nothing about the lines is given away. Content-aware: the next
  line without consequences, or no line. This shows you which lines matter
  before you choose, so leave it off if you would rather not know.
- **Marks.** The look of both marks, and whether "more inside" is shown.
- **Keys.** Select, skip and the move keys can be rebound.
- **Troubleshooting.** Detailed logging to the Unity Mod Manager log.

## Build

    dotnet build -c Release src/RTSmartContinue -p:RTRefs=/path/to/reference/dlls
    dotnet run --project tests/RulesTests

The reference directory holds the game's managed DLLs and `UnityModManager.dll`;
they are not part of this repository and must not be redistributed.
 `DESIGN.md` explains why the
mod works the way it does.

## Licence

MIT; see `LICENSE`.
