# Sound list

What the game needs, for whoever is doing the sound design. Start with the first table: those are the placeholders in the game now.

**The feel:** a playful outdoor test yard built from chunky painted steel. Solid, warm and a bit bouncy. Nothing harsh, sci-fi or
realistic-military. These play over people's own music and get heard hundreds of times an hour, so keep them short and easy on the ears.

## 1. Replace first

Two placeholder clips currently cover all of these.

| File | When it plays | Length | Versions |
| --- | --- | --- | --- |
| `part_place` | A part snaps into place. The most heard sound in the game. Firm, satisfying clunk | 0.2 to 0.4 s | 4 |
| `boost_strip` | Running or driving over a speed strip. Quick forward zip that still sounds good three in a row | 0.3 to 0.5 s | 3 |
| `jump_pad` | Straight up. Springy, rising | 0.4 to 0.7 s | 2 |
| `launch_pad` | Thrown forward. Heavier than the jump pad, like a catapult letting go | 0.5 to 0.8 s | 2 |
| `buggy_land` | The buggy comes down on its suspension | 0.3 to 0.6 s | 3 |

## 2. Moving

| File | When it plays | Length | Versions |
| --- | --- | --- | --- |
| `step_metal`, `step_grass`, `step_stone` | Footsteps on parts, ground and paving | 0.1 to 0.25 s | 5 each |
| `jump` | Leaving the ground. Soft, mostly cloth and boot | 0.1 to 0.3 s | 3 |
| `land_soft`, `land_hard` | Small hop, big drop. The hard one should make people laugh | 0.2 to 0.6 s | 3 each |
| `slide_loop` | Sliding on the ground | 2 to 4 s loop | 1 |
| `surf_loop` | Riding a steel bank. Smooth hiss, the game speeds it up as you go faster | 2 to 4 s loop | 1 |
| `wind_loop` | Air rushing past at high speed. Starts silent and builds | 4 to 8 s loop | 1 |
| `rebound` | Bouncing off a wall plate. Rubbery thump | 0.3 to 0.5 s | 2 |
| `restart` | Going back to the start of a run. Tiny and quick, heard constantly | 0.2 to 0.3 s | 1 |

## 3. Buggy

| File | When it plays | Length | Versions |
| --- | --- | --- | --- |
| `buggy_idle_loop` | Sitting still. Small, characterful motor | 2 to 4 s loop | 1 |
| `buggy_drive_loop` | Driving. Steady revs, the game changes the pitch | 2 to 4 s loop | 1 |
| `buggy_roll_loop` | Tyres on the ground | 2 to 4 s loop | 1 |
| `buggy_skid_loop` | Sliding sideways | 1 to 3 s loop | 1 |
| `buggy_enter`, `buggy_exit` | Getting in and out | 0.3 to 0.6 s | 1 each |
| `buggy_bump` | Hitting something | 0.2 to 0.5 s | 3 |

## 4. Building

| File | When it plays | Length | Versions |
| --- | --- | --- | --- |
| `part_place_big` | Placing a whole line or area at once | 0.4 to 0.7 s | 2 |
| `part_remove` | Taking a part away. The place sound's lighter opposite | 0.2 to 0.4 s | 3 |
| `part_turn` | Rotating the part in your hand. Small ratchet click | under 0.1 s | 2 |
| `part_blocked` | It does not fit there. Dull and gentle, never a buzzer | 0.1 to 0.2 s | 1 |
| `ground_edit` | Raising, lowering or flattening ground. Earth and gravel | 0.3 to 0.5 s | 3 |

## 5. Nice to have

| File | When it plays | Length |
| --- | --- | --- |
| `ambience_coast_loop` | The Yard, Breakwater and Spillway. Distant sea, a little breeze | 30 to 60 s loop |
| `ambience_clouds_loop` | Cloudworks. High, open wind | 30 to 60 s loop |
| `boombox_button` | Play, pause and skip on the boombox. Chunky tape-deck click | under 0.15 s |

The menus stay silent on purpose, so nothing is needed for them.

## Format

- WAV, 48 kHz, 16 or 24 bit. **Mono** for everything except the two ambiences, which can be stereo.
- No echo or reverb baked in: the game adds distance and space.
- Start instantly with no silence at the front. Loops must join without a click.
- Peak around -3 dB, with versions of the same sound at matching loudness.
- Name versions `part_place_1.wav`, `part_place_2.wav` and so on. Put them in `Assets/sounds/overshoot/`.
- Only send work you made yourself or have the right to share: this repository is public.
