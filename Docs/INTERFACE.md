# Overshoot interface rules

Menus have to make sense at a glance and never feel generic. These rules apply to every screen.

## The test for every screen
1. It answers one question the player actually has. Write that question in a comment at the top of the Razor file.
2. The most likely action is the biggest target and is where the eye lands first.
3. Remove any word, box or number, and ask who misses it. If nobody does, it stays out.
4. A friend who has never played can use it without reading a sentence.

## Do not ship
- Cards inside cards, a border round everything, or boxes that only group a heading with its own content.
- A subtitle or description under a label that already explains itself. Taglines, slogans, welcome text, tips of the day.
- Spaced-out capital labels above headings, decorative bars, dots, pills, glows, gradients, blur or shadows.
- Status text about things that are fine ("Autosave enabled", "Connected"). Only say what changed or what is wrong.
- The same fact twice on one screen, or two ways to do the same thing side by side.
- Buttons that are visible but can never work here. Hide what does not apply; mute only what will work in a moment.
- Invented words. Use: world, part, boost strip, jump pad, launch pad, run, start, friend, library, speaker, overhead.
- "Are you sure?" for anything Undo covers. Confirm only deleting a world, and name the world.
- Icons without a word, except play, pause, skip and close.
- Centre-aligned lists, all-caps sentences, exclamation marks, "Oops", emoji.

## Always
- Verbs on buttons, and they say what happens: `Host for friends`, `Leave and save`, `Delete Harbour run`.
- One amber action per screen. Everything else is ivory text on marine with a hover edge.
- Left-aligned text, one shared left edge per screen, 8 px grid, Roboto 16 / 20 / 28, wordmark 64 on the title only.
- Lists are plain rows with a hairline. The whole row is the click target. Extra row actions appear on hover or on the selected row.
- Escape always goes back exactly one level. Opening something again puts you where you were.
- Real pictures: the actual part renders and the actual world cards.
- Fits 1280x720 without scrolling, except long lists.

## Screen map
| Screen | The question | What is on it |
| --- | --- | --- |
| Title | What do we play? | Continue <world> (amber, picture and when it was played), New world, My worlds (hidden if none), Join a friend, Settings, Quit |
| New world | Which place? | Four large pictures with names. Picking one shows two buttons: Host for friends (amber), Play solo |
| My worlds | Which save? | Rows: picture, name, when. The selected row shows Host for friends, Play solo, Rename, Copy, Delete |
| Pause | What did I stop for? | Resume (amber), Invite friends / Open to friends, Controls, Settings, Leave and save. Who is here, as names. Nothing about autosave unless a save failed |
| Controls | Which key? | Three short groups: Move, Build, Overhead and buggy. Key then two or three words |
| Parts (Tab) | Which part? | Part pictures in groups with names, hotbar below. Name and one useful fact on hover (`Climbs 75 over 150`), nothing else |
| On foot | How fast, what is in my hand? | Dot, hotbar, speed, one hint line while it matters. The hint goes away once the player has done that thing three times |
| Overhead (F) | What are we building? | Parts along the bottom, tools beside them, friends at the top left, `Back to my rider` (amber) |
| Boombox (E) | What is playing? | As in the approved mockup |
