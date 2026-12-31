"""Palette icons, rendered from the game's own meshes.

Parts need <folder>/<name>.json, a triangle list that nothing in the repo exports at the moment. The ground
tools (raise, lower, flatten, restore) and the select tool need no input.

blender -b --factory-startup --python art_source/kit_icons.py -- <folder> [names]

boombox.png is a render of the imported model and is not touched here.
"""
from pathlib import Path
import json
import math
import sys

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path[:0] = [str(HERE)]
from thumbnails import build, shoot, studio

COLOURS = {
    (53, 69, 77): "steel_dark", (151, 174, 180): "steel", (120, 140, 147): "plate", (126, 146, 153): "plate",
    (64, 129, 116): "paint", (79, 144, 131): "paint_high", (43, 56, 63): "rubber", (30, 44, 51): "rubber",
    (227, 159, 65): "brass", (255, 183, 53): "amber", (180, 108, 0): "amber_low", (245, 222, 179): "ivory",
    (117, 255, 209): "mint", (55, 170, 147): "teal", (89, 227, 181): "mint_fold", (227, 155, 25): "amber_fold",
}
# Turn about Z, camera azimuth, camera pitch. The way a part points always reads left to right.
PARTS = {
    "block": (0, -49, 23), "half_block": (0, -49, 23), "deck": (12, -49, 31), "wedge": (72, -49, 23), "long_ramp": (70, -49, 23),
    "small_bank": (94, -49, 23), "surf_bank": (112, -49, 23), "surf_ramp": (112, -49, 23), "reset_zone": (12, -49, 31),
    "boost_strip": (58, -49, 40), "jump_pad": (-5, -49, 41), "launch_pad": (58, -49, 40), "rebound": (0, -27, 12),
    "small_deck": (12, -49, 31), "wall": (100, -49, 20), "pillar": (12, -49, 18), "beam": (70, -49, 26),
    "kicker": (74, -49, 23), "quarter_pipe": (78, -49, 23), "corner_ramp": (82, -49, 30),
    "boost_strip_any_way": (58, -49, 48), "launch_pad_any_way": (32, -49, 44),
    "start_flag": (140, -49, 14), "checkpoint_flag": (140, -49, 14), "finish_flag": (140, -49, 14),
}
CAMERA = (-49, 24)


def part(folder, name):
    faces = []
    for r in json.loads((folder / f"{name}.json").read_text()):
        faces.append((COLOURS[tuple(r[9:12])], [r[0:3], r[3:6], r[6:9]]))
    if name == "rebound":
        # Stand it up as it hangs on a wall, facing the camera's side.
        faces = [(m, [(p[2], p[1], -p[0] + 50) for p in f]) for m, f in faces]
    return faces


# ---- Ground tools ----

def prism(faces, ring, depth, side, front, at):
    """Extrude a flat outline drawn facing the camera. at maps (right, up, towards) to the scene."""
    faces.append((front, [at(x, y, depth) for x, y in ring]))
    faces.append((side, [at(x, y, -depth) for x, y in reversed(ring)]))
    for i, (x, y) in enumerate(ring):
        u, v = ring[(i + 1) % len(ring)]
        faces.append((side, [at(x, y, -depth), at(u, v, -depth), at(u, v, depth), at(x, y, depth)]))


def turf(heights, dug=False):
    """A 5 x 5 faceted tile with a cut soil edge."""
    n, step, base = 4, 25, -26
    faces = []
    P = lambda i, j: ((i - n/2)*step, (j - n/2)*step, heights(i, j))
    for i in range(n):
        for j in range(n):
            a, b, c, d = P(i, j), P(i+1, j), P(i+1, j+1), P(i, j+1)
            pair = [(a, b, c), (a, c, d)] if (i + j) % 2 else [(a, b, d), (b, c, d)]
            for k, tri in enumerate(pair):
                lift = max(p[2] for p in tri) - min(p[2] for p in tri)
                tone = "turf_dry" if lift > 9 else ("turf", "turf_dark")[(i*3 + j*5 + k) % 3 == 0]
                if dug and lift > 9:
                    tone = "soil" if k else "soil_dark"
                elif dug and max(p[2] for p in tri) < -9:
                    tone = "soil"
                faces.append((tone, list(tri)))
    for k in range(n):
        for a, b in ((P(k, 0), P(k+1, 0)), (P(n, k), P(n, k+1)), (P(k+1, n), P(k, n)), (P(0, k+1), P(0, k))):
            mid = lambda p: (p[0], p[1], p[2] - 9)
            low = lambda p: (p[0], p[1], base)
            faces.append(("soil", [mid(a), mid(b), b, a]))
            faces.append(("soil_dark", [low(a), low(b), mid(b), mid(a)]))
    s = n/2*step
    faces.append(("soil_dark", [(-s, s, base), (s, s, base), (s, -s, base), (-s, -s, base)]))
    return faces


def tool(name):
    a = math.radians(CAMERA[0])
    right, near = (-math.sin(a), math.cos(a)), (math.cos(a), math.sin(a))

    def at(z, forward=0):
        return lambda x, y, d: (right[0]*x + near[0]*(d + forward), right[1]*x + near[1]*(d + forward), y + z)

    # Only the middle 3 x 3 corners move, so the tile keeps a level rim.
    inner = lambda i, j: max(abs(i - 2), abs(j - 2)) < 2
    centre = lambda i, j: i == 2 and j == 2

    def pieces(faces, ring, where, depth=6):
        # The arrow is drawn as head and shaft because both are convex.
        for r in ring:
            prism(faces, r, depth, "amber_low", "amber", where)

    up = [[(-13, 0), (13, 0), (13, 27), (-13, 27)], [(-34, 26), (34, 26), (0, 64)]]
    down = [[(x, 64 - y) for x, y in reversed(r)] for r in up]
    if name == "select":
        faces = []
        x, y, z = 34, 30, 48
        faces += [("paint_high", [(-x, -y, z), (x, -y, z), (x, y, z), (-x, y, z)]), ("paint", [(x, -y, 0), (x, y, 0), (x, y, z), (x, -y, z)]),
                  ("paint", [(-x, -y, 0), (x, -y, 0), (x, -y, z), (-x, -y, z)])]
        # The tail is thinner than the head, so the two never fight over the same face.
        pieces(faces, [[(8, 26), (22, -8), (34, -3), (20, 31)]], at(-6, 58), 4)
        pieces(faces, [[(0, 66), (0, 6), (44, 24)]], at(-6, 58), 6)
    elif name == "raise":
        faces = turf(lambda i, j: 36 if centre(i, j) else 19 if inner(i, j) else 0)
        pieces(faces, up, at(41), 8)
    elif name == "lower":
        faces = turf(lambda i, j: -22 if inner(i, j) else 0, True)
        pieces(faces, down, at(0), 8)
    elif name == "flatten":
        faces = turf(lambda i, j: 0)
        bar = [[(-26, 9), (26, 9), (26, 23), (-26, 23)], [(26, -3), (54, 16), (26, 35)], [(-26, 35), (-54, 16), (-26, -3)]]
        pieces(faces, bar, at(14))
    else:
        faces = turf(lambda i, j: (7, 0, 11, 3)[(i*2 + j*3) % 4] if inner(i, j) else 0)
        ring, r0, r1, steps, first, sweep = [], 21, 37, 14, 62, 280
        for k in range(steps):
            t0, t1 = (math.radians(first + sweep*q/steps) for q in (k, k + 1))
            ring.append([(r*math.cos(t), r*math.sin(t) + 40) for r, t in ((r0, t0), (r1, t0), (r1, t1), (r0, t1))])
        pieces(faces, ring, at(14))
        # Anticlockwise, back to where it was.
        t = math.radians(first + sweep)
        out_, on = (math.cos(t), math.sin(t)), (-math.sin(t), math.cos(t))
        tip = [(out_[0]*r + on[0]*f, out_[1]*r + on[1]*f + 40) for r, f in ((8, -1), (50, -1), (29, 31))]
        pieces(faces, [tip], at(14), 6.6)
    return faces


TOOLS = ("select", "raise", "lower", "flatten", "restore")

if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    folder, names = Path(args[0]), args[1:] or [*PARTS, *TOOLS]
    scene = studio()
    for name in names:
        out = HERE.parent / "assets" / "ui" / "kit" / f"{name}.png"
        if name in TOOLS:
            shoot(scene, build(scene, name, tool(name)), out, CAMERA[0], CAMERA[1])
            continue
        turn, azimuth, pitch = PARTS[name]
        shoot(scene, build(scene, name, part(folder, name), turn), out, azimuth, pitch)
