# Design notes

Why the mod works the way it does. Each entry is a settled decision and its reason, or an idea
that was rejected and why. The code says what happens; this file says why. Keep it short: change
an entry in place when a decision changes, and do not use it as a changelog.

## The cursor

- **One mark, and it is a cursor.** Space selects the line under the `»`, whatever that line is.
  Up and down move it over every selectable line and wrap around. Only one line is ever marked,
  so the screen stays the game's own.
- **Space, not a new key.** Space already continues plain dialogue, so the same thumb keeps the
  conversation going. A lone Continue or End line carries the cursor at once in both modes, so
  those screens do not look different from the rest. The game's own binding does the work there;
  the mod only confirms the line itself when the select key has been rebound.
- **One press by default.** The cursor is always visible and Space always means "select this
  line", so the key behaves the same way every time. With the purely positional start the
  cursor carries no information, so there is nothing to gain from hiding it.
- **Two-press is an option:** the cursor stays hidden until the first press. For players who
  want the screen untouched until they ask. Its known cost: what Space does depends on whether
  the cursor is showing, and a player who has not noticed that it already is (for example after
  an accidental move key) selects when they meant to look. Seen once in play and left as is.
- **One guard for both modes.** No line can be selected in the first second after a list
  appears, because Space is pressed on autopilot to continue dialogue. Showing or moving the
  cursor is never held back.
- **A shown cursor never times out.** It stays until the choices change.
- **Skipping is its own key (Backspace).** Rejected: a modifier on Space, because a slipped
  modifier selects the very line being skipped. Rejected: Esc, because the game uses it.
  Rejected: letting cursor movement count as a skip, because one gesture with two meanings is
  confusing. A skip lasts for the current conversation only, nothing is stored, and selecting
  the line by its number un-skips it.
- **Move keys follow the game's camera up/down bindings by default.** The camera does not
  translate during dialogue (checked in game), so those keys are free there and the player has
  nothing to configure.
- **The cursor's line is always scrolled into view,** including when a list first appears.
  Space must never select a line the player cannot see.
- **The cursor goes at the start of the text, after the number.** The game writes a line as a
  dimmed number followed by the text inside an indent tag; a mark placed before the number
  pushes the number into the text. The left edge is also where the eye scans a list.

## Where the cursor starts

- **Purely positional is the default:** the first line not selected yet. It gives nothing away
  about the lines.
- **Content-aware is an option:** the cursor starts on the next line that is safe to take
  (rules below) or on no line at all. This is convenient for walking through harmless talk, but
  the cursor's position then tells the player which lines have consequences. Measured on the
  game's data: of the answers that are not harmless, 57% carry no visible sign of it (no
  conviction label, skill check or bracket), so this leak is real and not a technicality.
- **Observed in play: content-aware start becomes an oracle.** With two-press, one press of
  Space answers "is the next line safe?" at no cost, and the player starts asking without
  meaning to. With one-press the answer is on screen all the time. The leak cannot be designed
  away inside content-aware mode; it is what the mode is.
- **Rejected: colouring the cursor by consequence.** Same leak, shown on every line. Living
  with one's own choices is part of the game.

## Content-aware rules

- **Harmless** means nothing is attached to the answer or to the replies it leads to: no
  conviction change or requirement, skill check, condition, character choice or state-changing
  action. This comes from reading the game's data, not from the wording of the line.
- **Rule 1:** the topmost unused harmless line that returns to the same choices, or opens a
  sub-topic that does.
- **Rule 2, last line standing:** if exactly one unused line of any kind is left and it is
  harmless, offer it wherever it leads. A consequential last line is never offered.
- **Rule 3, way out when done:** if nothing unused is left and exactly one line leads back up
  or out, and it is harmless, offer it. Without this, Space goes dead in a finished sub-menu
  and on return visits. It is a setting.
- **Fail closed.** Anything unreadable or not covered by a rule is simply not offered. Space is
  a shortcut, not a solver.
- **Rejected: treating questions as safe.** About 5% of lines ending in a question mark carry a
  consequence, and such a rule would drop 40% of the harmless lines.
- **Bracketed [action] lines are offered by default,** with a setting to exclude them. Many are
  harmless by the data ("[Examine the pit]"), some are not in spirit ("[Kiss her]"), and the
  two-press default lets the player decide.
- **Either-or answers are never offered.** Taking one hides another, so the player must choose.
- **Alternative reactions get no candidate.** When every line on screen leads back up, the
  lines are different ways to react, and the player must show intent by picking one.
- **Space may enter a visited sub-topic even if only consequential lines are left inside,** and
  then offers nothing there. "Unused" has one definition (below) and the rules do not second
  guess it.
- **Cutscenes are judged by their contents,** not excluded wholesale; nearly all are readable.
- **A precomputed id list ships with the mod** for answers that are checked from outside their
  own conversation or by its finish actions. The mod cannot find those cheaply at run time.

## The "more inside" mark

- **One definition of unused:** a line is unused while anything unused, consequential or not,
  remains behind it. The walk follows the whole conversation graph.
- **Why the mark exists.** The game looks only one step ahead for unread lines behind an
  answer, and greys an answer once it has been picked in the current conversation. A sub-menu
  entry therefore has three states: not visited; visited and exhausted; visited with something
  left. The game does not show the third state reliably: such an entry can look like any unread
  line, or grey like a finished one. The `(...)` mark is put on exactly those entries, so its
  presence says "visited, not finished" whatever colour the game chose.
- **The mod does not take over the game's colouring.** It only adds the mark. The mod's walk
  finds at least everything the game's own look-ahead finds, so a visited entry the game draws
  as unread never lacks the mark.
- **The mark sits at the end of the line.** Two marks at the start would crowd the cursor's
  column, and this mark is only looked for when deciding where to go next.

## Scope

- **No friction in the common case to prevent the rare one.** The game has saves, and players
  roll back after a slip. So there is one fixed guard and no situation-dependent ones: in both modes
  no line can be selected in the first second after a list appears. Showing or moving the
  cursor is never held back. In ordinary play the first press comes several seconds after the
  list (median about seven in one logged session), so the guard is not felt; it only stops a
  stray press and limits rapid presses to one line a second.
- **No autopick.** The mod never selects a line without a key press.
- **Book events and anything else outside ordinary conversations are left alone.**
- **Game data never goes in the repository.** The id list is derived, not copied text.
