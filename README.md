# Overshoot

A movement sandbox for up to four friends, made in [s&box](https://sbox.game). Snap a line together, carry speed down a bank,
hit a jump, miss the roof, try again.

**Early work in progress.** Everything is in, but driving, the overhead build mode and playing together have barely been tested.

## Get it running

1. Install **s&box** from Steam and start it once.
2. Clone this repository.
3. Open `overshoot.sbproj` in the s&box editor. The first open compiles the models and takes a little longer.
4. Press play.

## Controls

| Key | Does |
| --- | --- |
| W A S D, Shift, Ctrl, Space | Move, sprint, crouch and slide, jump (hold to chain hops) |
| 1 to 9 | Take a part from the hotbar |
| Tab | All parts. Drag one onto the hotbar |
| Left click, drag, right click | Place, place a line, put away |
| R | Rotate |
| B | Select parts to move. Shift adds more |
| C, X, Z | Duplicate, remove, undo |
| G, T | Set the start of your run, go back to it |
| E | Drive a buggy, use a boombox |
| F | Build from overhead and back. WASD moves, wheel zooms, middle mouse turns, Space drops you in at the mouse |
| Esc | Menu |

## Working on it

Make a branch, push it and open a pull request, so two people never overwrite each other.

- `Docs/ENGINEERING.md`: how the game fits together
- `Docs/INTERFACE.md`: rules for menus
- `Docs/Movement-Sandbox-Art.md`: colours, sizes and style
- `Docs/SOUNDS.md`: the sounds we need
- `Tools/check.sh <name>` compiles the code, `Tools/logic.sh <name>` runs the offline checks (Git Bash on Windows; the checks also need the .NET 10 SDK)

Music stays on your own computer. Never commit any.
