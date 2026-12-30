# Overshoot engineering notes

Read this first, then `Docs/INTERFACE.md` for the menus and `Docs/Movement-Sandbox-Art.md` for the art
(exact colours and sizes; images in `Docs/references/`).

## Rules
- Never run `ProjectBuild.exe` without `--project`: it rebuilds the engine's own addons. Use `Tools/check.sh`.
- Never read, copy or commit anyone's music. Tests use synthetic audio only.
- Shared contracts live in `Code/Core`. Agree on a change there before making it.

## Checking
- `Tools/check.sh <yourname>` compiles a private copy with the real s&box compiler in about 10 s. Look for `Error |`
  lines. "local.overshoot.editor Failed / package.toolbase" is expected. Errors in someone else's files are usually a half
  finished edit: ignore them unless they stay. Whitelist and Razor errors show up here too.
- `Tools/logic.sh <yourname> [filter]` runs the offline checks in `Checks/` in a second or two. Add your own `Checks/<Area>Checks.cs`
  (static class, `public static void Run( Check c )`), and list any extra Code file it needs in `Checks/include.txt`
  (append only). Files used there may not touch the live scene. Put real logic in such pure classes so it can be tested.
- Engine API docs: XML next to the DLLs in the s&box install's `bin/managed` (Sandbox.Engine.xml, Sandbox.System.xml ...).
- Work fast: scripts should finish in about a minute. Do not run several heavy jobs at once.

## Shape of the game
- `Course` (Code/Core) is the whole shared state: `Piece` records, `Ground` edits, hidden scenery, a revision. It is plain data.
  Every edit is a `Change`. Clients and the host call `Session.Current.Submit( change )`. The host runs `Course.Check`, numbers it and
  broadcasts. Every machine calls `Course.Apply` in the same order, which raises `Course.Applied`. Undo is `Change.Inverse()`.
- New parts in a request use negative IDs. A move is Removed + Added with the same positive ID.
- Everything visible is built locally from the records (`NetworkMode.Never`). Networked objects are only: `Rider` (one per player, owner
  moves it), `Link` + `RadioLink` (host object) and one `Buggy` per buggy part.
- Rider object components, all added by Session before NetworkSpawn: PlayerController, Rider, RiderMove, RiderRadio. Tag `player`.
- `Session.Control` is true when the player has keyboard and mouse. Read game input only while it is true (panels handle their own).
  `Rider` already sets UseInputControls / UseLookControls every frame and finds `AimObject` / `AimPiece` for E interactions.
- HUD shows one contextual line: Buggy.Hint, else Radio.Hint, else Builder.Hint. A few words, `E  Drive   ·   T  Restart` style.
- Input actions are in `ProjectSettings/Input.config`: Forward.. Jump Run Duck Attack1 Attack2 Use(E) Slot1-9 SlotPrev/Next Rotate(R) Palette(Tab)
  BuildTool(B) Duplicate(C) Delete(X) Undo(Z) Restart(T) SetStart(G) CameraMode(Q) Menu Chat Voice.
- Save root `overshoot/worlds`, music `overshoot/music`, both in FileSystem.Data.

## Units and geometry
Inches, +X forward, +Y left, +Z up. Building grid 50. Ground cell 100. Piece origin is the base centre, ramps climb along +X.
`Rotation.FromPitch(-a)` tilts +X upward. Imported models need no extra rotation.

## Engine facts already established (from IL)
- Stock PlayerController + MoveModeWalk is Source-style. Defaults: GroundAngle 45.57, StepUp/Down 18, Friction 4, StopSpeed 100, GroundAcceleration 10,
  AirAcceleration 10, AirSpeedCap 30, EnableAirStrafing and BunnyHopping true, JumpMomentumRetention 1, MaxVelocity 3500 per axis, RunSpeed 320, WalkSpeed 110,
  JumpSpeed 268.3, gravity 800, BodyRadius 16, height 72, DuckedHeight 36, AirFriction 0. ThirdPerson defaults TRUE (set false), ToggleCameraModeButton "" .
- Surfing works natively and is seam-safe ONLY on static convex hull shapes steeper than GroundAngle. So every ramp and bank uses
  `ModelBuilder.AddCollisionHull` with a static ModelCollider, never a collision mesh. Terrain uses AddCollisionMesh.
- On the ground it uses horizontal velocity only: no downhill gain, vertical is zeroed each grounded step, StickToGround is 18 units, so running off a ramp does
  not launch. `Jump( Vector3 )` launches explicitly and prevents grounding for .2 s. `PreventGrounding( seconds )` is public.
- `PlayerController.IEvents` has OnLanded( distance, impactVelocity ), OnJumped, PreInput. `IScenePhysicsEvents` has Pre/PostPhysicsStep.
- `[Rpc.Host( NetFlags.OwnerOnly )]`, `[Rpc.Broadcast( NetFlags.HostOnly )]`, `[Rpc.Owner( NetFlags.HostOnly )]`, `Rpc.Caller`, `Rpc.FilterInclude( connection )`,
  `[Sync( SyncFlags.FromHost )]`, `NetworkSpawn( owner )`, `Network.AssignOwnership`, `DropOwnership`, `SetOrphanedMode`, `SetOwnerTransfer`.
- ICameraModifier (CameraOrder 10) runs after the controller's camera.

## Style
C# with tabs, `Method( spaced )` parentheses, short plain comments that say why. Player-facing text is short, sentence case, no filler.
UI: import `Ui/Theme.scss` tokens and mixins (`action`, `primary`), Roboto, sizes 16/20/28, 4px radius, 8px grid. Keep the centre clear.
Vertex-coloured meshes use `Facets` with `Facets.Matte`. Paint: marine 408174, frame 35454D, rubber 1E2C33, steel 97AEB4, mint 75FFD1, amber FFB735, ivory from Kit.

## Renders never use the graphics card

The game may be open while previews render. Every Blender script sets `cycles.device = 'CPU'`, never EEVEE or Workbench, and
headless browsers run with `--disable-gpu`. Run one render at a time.
