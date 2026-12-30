"""Generates the game's low-poly models as OBJ files. Plain Python + numpy, no Blender needed.

Units are inches (1 s&box unit), Z up, +X forward. Run:  python build_models.py [output folder]
"""
import math
import os
import sys

import numpy as np

# Muted, worn colours (linear-ish RGB). Shared by the OBJ materials and the Blender script.
MATERIALS = {
    "steel": (0.30, 0.31, 0.32),
    "steel_dark": (0.13, 0.135, 0.14),
    "paint": (0.46, 0.32, 0.10),
    "rust": (0.30, 0.15, 0.08),
    "rubber": (0.045, 0.045, 0.05),
    "wood": (0.27, 0.18, 0.11),
    "lamp": (1.00, 0.78, 0.45),
    "screen": (0.20, 0.55, 0.42),
}


def rotation(rx=0, ry=0, rz=0):
    x, y, z = (math.radians(a) for a in (rx, ry, rz))
    mx = np.array([[1, 0, 0], [0, math.cos(x), -math.sin(x)], [0, math.sin(x), math.cos(x)]])
    my = np.array([[math.cos(y), 0, math.sin(y)], [0, 1, 0], [-math.sin(y), 0, math.cos(y)]])
    mz = np.array([[math.cos(z), -math.sin(z), 0], [math.sin(z), math.cos(z), 0], [0, 0, 1]])
    return mz @ my @ mx


class Model:
    def __init__(self, name):
        self.name = name
        self.verts = []
        self.faces = []  # (material, [vertex indices])

    def part(self, points, faces, mat):
        """Adds a closed convex part, turning every face outward."""
        points = np.asarray(points, float)
        middle = points.mean(axis=0)
        base = len(self.verts)
        self.verts.extend(points)
        for face in faces:
            p = points[face]
            normal = np.cross(p[1] - p[0], p[2] - p[0])
            if np.dot(normal, p.mean(axis=0) - middle) < 0:
                face = face[::-1]
            self.faces.append((mat, [base + i for i in face]))

    def box(self, centre, size, mat, rot=(0, 0, 0), chamfer=None):
        """Box with chamfered edges, so it catches light like a real object."""
        half = np.asarray(size, float) / 2
        c = min(half) * 0.25 if chamfer is None else chamfer
        c = min(c, min(half) * 0.9)
        signs = [(x, y, z) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        points, index = [], {}
        for s in signs:
            for axis in range(3):
                p = [s[k] * (half[k] if k == axis else half[k] - c) for k in range(3)]
                index[s, axis] = len(points)
                points.append(p)

        def corner(values):
            return tuple(values[k] for k in range(3))

        faces = []
        for a in range(3):
            b, d = [k for k in range(3) if k != a]
            for sa in (-1, 1):
                faces.append([index[corner({a: sa, b: sb, d: sd}), a]
                              for sb, sd in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
            for sb in (-1, 1):  # edges running along axis a
                for sd in (-1, 1):
                    lo, hi = corner({a: -1, b: sb, d: sd}), corner({a: 1, b: sb, d: sd})
                    faces.append([index[lo, b], index[hi, b], index[hi, d], index[lo, d]])
        for s in signs:
            faces.append([index[s, 0], index[s, 1], index[s, 2]])

        points = np.array(points) @ rotation(*rot).T + np.asarray(centre, float)
        self.part(points, faces, mat)

    def tube(self, start, end, r0, mat, r1=None, sides=8):
        """Cylinder or cone between two points."""
        start, end = np.asarray(start, float), np.asarray(end, float)
        r1 = r0 if r1 is None else r1
        axis = (end - start) / np.linalg.norm(end - start)
        helper = np.array([0, 0, 1.0]) if abs(axis[2]) < 0.9 else np.array([1.0, 0, 0])
        u = np.cross(axis, helper)
        u /= np.linalg.norm(u)
        v = np.cross(axis, u)
        ring = [math.tau * (i + 0.5) / sides for i in range(sides)]
        points = [start + (u * math.cos(a) + v * math.sin(a)) * r0 for a in ring]
        points += [end + (u * math.cos(a) + v * math.sin(a)) * max(r1, 0.05) for a in ring]
        faces = [[i, (i + 1) % sides, sides + (i + 1) % sides, sides + i] for i in range(sides)]
        faces += [list(range(sides)), list(range(sides, sides * 2))]
        self.part(points, faces, mat)

    def hexa(self, bottom, top, mat):
        """Eight-corner block from two rings of four points."""
        faces = [[0, 1, 2, 3], [4, 5, 6, 7]] + [[i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i] for i in range(4)]
        self.part(list(bottom) + list(top), faces, mat)

    def triangles(self):
        return sum(len(f) - 2 for _, f in self.faces)

    def save(self, folder):
        path = os.path.join(folder, self.name + ".obj")
        with open(path, "w", newline="\n") as out:
            out.write(f"mtllib factory.mtl\no {self.name}\n")
            for v in self.verts:
                out.write("v %.4f %.4f %.4f\n" % tuple(v))
            current = None
            for mat, face in sorted(self.faces, key=lambda f: f[0]):
                if mat != current:
                    out.write(f"usemtl {mat}\n")
                    current = mat
                out.write("f " + " ".join(str(i + 1) for i in face) + "\n")


# --- The models -------------------------------------------------------------------------------

def pickaxe():
    m = Model("pickaxe")  # origin at the grip, handle along Z
    m.tube((0, 0, -6), (0, 0, 27), 0.85, "wood", 0.7, 6)
    m.tube((0, 0, -6), (0, 0, 2), 1.05, "rubber", 1.0, 6)
    m.box((0, 0, 25), (3.6, 2.4, 3.2), "steel_dark")
    for side in (-1, 1):  # head sweeps down towards both tips
        a, b, c = (side * 1.5, 0, 25.2), (side * 7, 0, 24.2), (side * 13, 0, 20.8)
        m.tube(a, b, 1.35, "steel", 1.1, 4)
        m.tube(b, c, 1.1, "steel", 0.1, 4)
    return m


def conveyor():
    m = Model("conveyor_segment")  # origin at the start, on the belt surface; 100 long
    m.box((50, 0, -1), (100, 46, 2), "rubber", chamfer=0.4)
    for x in range(5, 100, 15):
        m.tube((x, -23.5, -4), (x, 23.5, -4), 2, "steel", sides=6)
    for side in (-1, 1):
        m.box((50, side * 25.5, -1.5), (100, 3, 15), "paint", chamfer=0.7)
        m.box((50, side * 27.4, -5), (100, 1, 3), "steel_dark", chamfer=0.2)
        for x in (10, 50, 90):
            m.tube((x, side * 27, 2), (x, side * 28.2, 2), 1.2, "steel", sides=6)
    m.box((50, 0, -8), (4, 48, 3), "steel_dark")
    return m


def conveyor_leg():
    m = Model("conveyor_leg")  # origin on the floor; top sits 30 up, under a belt
    for side in (-1, 1):
        m.box((0, side * 22, 11), (4, 4, 20), "steel_dark")
        m.box((0, side * 22, 1), (12, 8, 2), "steel")
    m.box((0, 0, 19.5), (4, 48, 3), "steel_dark")
    m.box((0, 0, 9), (2, 45, 2), "rust", rot=(16, 0, 0))
    return m


def miner_body():
    m = Model("auto_miner_body")  # origin on the floor; drill mounts at (46, 0, 34)
    for side in (-1, 1):  # crawler tracks
        y = side * 23
        m.hexa([(-30, y - 6, 0), (30, y - 6, 0), (30, y + 6, 0), (-30, y + 6, 0)],
               [(-37, y - 6, 9), (37, y - 6, 9), (37, y + 6, 9), (-37, y + 6, 9)], "rubber")
        m.hexa([(-37, y - 6, 9), (37, y - 6, 9), (37, y + 6, 9), (-37, y + 6, 9)],
               [(-31, y - 6, 17), (31, y - 6, 17), (31, y + 6, 17), (-31, y + 6, 17)], "rubber")
        for x in (-24, -8, 8, 24):
            m.tube((x, y + side * 5, 8), (x, y + side * 7.2, 8), 5, "steel", sides=8)
    m.box((0, 0, 14), (60, 34, 8), "steel_dark")
    m.box((-10, 0, 34), (42, 38, 32), "paint", chamfer=3)
    m.hexa([(11, -17, 20), (26, -13, 24), (26, 13, 24), (11, 17, 20)],
           [(11, -17, 48), (26, -13, 44), (26, 13, 44), (11, 17, 48)], "paint")
    m.tube((24, 0, 34), (38, 0, 34), 11, "steel_dark", sides=10)
    m.tube((38, 0, 34), (46, 0, 34), 8, "steel", sides=10)
    for side in (-1, 1):  # hydraulic rams and side vents
        m.tube((8, side * 20, 42), (30, side * 12, 36), 2.2, "steel_dark", sides=6)
        m.tube((26, side * 13.5, 37), (40, side * 8, 34), 1.2, "steel", sides=6)
        for z in (28, 33, 38):
            m.box((-14, side * 19.2, z), (20, 1.4, 2.2), "steel_dark", chamfer=0.3)
    m.tube((-24, -11, 48), (-24, -11, 66), 2.6, "rust", sides=8)
    m.tube((-24, -11, 66), (-28, -11, 70), 2.6, "rust", sides=8)
    m.box((-6, 8, 52), (16, 12, 5), "steel_dark")
    m.tube((4, 13, 49), (4, 13, 55), 2, "lamp", sides=6)
    m.hexa([(-46, -9, 14), (-30, -9, 20), (-30, 9, 20), (-46, 9, 14)],  # ore chute, out the back
           [(-46, -9, 17), (-30, -9, 32), (-30, 9, 32), (-46, 9, 17)], "steel")
    return m


def miner_drill():
    m = Model("auto_miner_drill")  # origin at the mount; spins around X
    m.tube((0, 0, 0), (6, 0, 0), 9, "steel_dark", sides=10)
    m.tube((6, 0, 0), (34, 0, 0), 10.5, "steel", 0.6, 10)
    for i in range(26):  # cutting teeth in a spiral
        t = i / 25
        a = t * math.tau * 3.2
        r = 10.5 * (1 - t * 0.9)
        d = np.array([0, math.cos(a), math.sin(a)])
        p = np.array([7 + t * 24, 0, 0]) + d * r * 0.85
        m.tube(p, p + d * (3.6 - t * 1.8) + np.array([2.2, 0, 0]), 1.7 - t * 0.8, "rust", 0.2, 4)
    return m


def lift_frame():
    m = Model("export_lift_frame")  # origin on the floor, in the middle; 120 square, 230 tall
    for x in (-56, 56):
        for y in (-56, 56):
            m.box((x, y, 110), (8, 8, 220), "steel_dark", chamfer=1.2)
            m.box((x, y, 2), (18, 18, 4), "steel")
    for z in (120, 216):
        for side in (-1, 1):
            m.box((0, side * 56, z), (106, 6, 6), "paint")
            m.box((side * 56, 0, z), (6, 106, 6), "paint")
    tilt = math.degrees(math.atan2(90, 106))
    length = math.hypot(90, 106) - 8
    for side in (-1, 1):  # bracing on two sides; the other two stay open for belts
        m.box((0, side * 56, 168), (length, 2.5, 4), "rust", rot=(0, tilt, 0))
        m.box((0, side * 56, 168), (length, 2.5, 4), "rust", rot=(0, -tilt, 0))
    m.box((0, 0, 223), (14, 116, 8), "steel_dark")
    m.tube((0, -10, 236), (0, 10, 236), 13, "steel", sides=12)
    m.tube((0, -13, 236), (0, 13, 236), 4, "steel_dark", sides=8)
    for side in (-1, 1):
        m.hexa([(-9, side * 12 - 1.5, 226), (9, side * 12 - 1.5, 226), (9, side * 12 + 1.5, 226), (-9, side * 12 + 1.5, 226)],
               [(-4, side * 12 - 1.5, 241), (4, side * 12 - 1.5, 241), (4, side * 12 + 1.5, 241), (-4, side * 12 + 1.5, 241)], "paint")
    m.box((64, 44, 52), (8, 16, 22), "paint")
    m.tube((68, 44, 56), (70, 44, 56), 3, "lamp", sides=8)
    return m


def lift_platform():
    m = Model("export_lift_platform")  # origin under the platform; moves up and down
    m.box((0, 0, 3), (98, 98, 6), "steel", chamfer=1)
    for side in (-1, 1):
        m.box((0, side * 47, 20), (98, 3, 30), "steel_dark", chamfer=0.6)
        m.box((0, side * 47, 36), (100, 5, 4), "paint", chamfer=0.8)
        for x in (-46, 46):
            m.tube((x, side * 45, 36), (0, 0, 108), 0.7, "rubber", sides=4)
    m.tube((0, 0, 104), (0, 0, 112), 3.5, "steel_dark", sides=8)
    for y in range(-36, 37, 12):
        m.box((0, y, 6.4), (90, 2, 1), "steel_dark", chamfer=0.2)
    return m


def shop_terminal():
    m = Model("shop_terminal")  # origin on the floor; screen faces +X
    m.box((0, 0, 3), (30, 38, 6), "steel_dark")
    m.box((-3, 0, 24), (20, 32, 38), "paint", chamfer=2)
    m.hexa([(-13, -17, 42), (15, -17, 38), (15, 17, 38), (-13, 17, 42)],
           [(-13, -17, 49), (15, -17, 41), (15, 17, 41), (-13, 17, 49)], "steel_dark")
    for row in range(3):
        for col in range(6):
            x = 2 + row * 4
            m.box((x, -9 + col * 3.6, 45.2 - row * 1.15), (2.6, 2.6, 1.2), "steel", rot=(0, 16, 0), chamfer=0.3)
    m.box((-9, 0, 60), (8, 34, 26), "steel_dark", rot=(0, -10, 0), chamfer=1.6)
    m.box((-4.7, 0, 60.8), (1, 28, 19), "screen", rot=(0, -10, 0), chamfer=0.3)
    m.box((-9, 0, 76), (14, 38, 3), "paint", rot=(0, 8, 0))
    m.tube((-11, 13, 76), (-11, 13, 98), 0.5, "steel", sides=4)
    m.box((8, 0, 22), (2, 20, 14), "steel_dark", chamfer=0.4)
    for z in (18, 22, 26):
        m.box((9.2, 0, z), (1, 16, 1.4), "steel", chamfer=0.2)
    return m


def hopper():
    m = Model("hopper")  # origin on the floor; 80 square mouth, 90 tall, drops through the middle
    def ring(half, z):
        return [np.array(p, float) for p in ((-half, -half, z), (half, -half, z), (half, half, z), (-half, half, z))]
    low, mid, top = ring(11, 34), ring(38, 66), ring(38, 86)
    def walls(a, b, mat):  # four separate slabs, so the middle stays open
        for i in range(4):
            j = (i + 1) % 4
            out = (a[i] + a[j]) * [1, 1, 0]
            out = out / np.linalg.norm(out) * 2
            m.hexa([a[i], a[j], a[j] + out, a[i] + out], [b[i], b[j], b[j] + out, b[i] + out], mat)
    walls(low, mid, "steel")
    walls(mid, top, "paint")
    walls(ring(11, 26), low, "steel_dark")
    for side in (-1, 1):
        m.box((0, side * 40, 87), (86, 6, 4), "steel_dark")
        m.box((side * 40, 0, 87), (6, 86, 4), "steel_dark")
        for other in (-1, 1):
            m.box((side * 40, other * 40, 43), (6, 6, 86), "steel_dark", chamfer=1)
            m.box((side * 40, other * 40, 1.5), (13, 13, 3), "steel")
        m.box((0, side * 40, 22), (76, 2.5, 4), "rust")
    return m


def work_lamp():
    m = Model("work_lamp")  # origin on the floor; shines towards +X
    for i in range(3):
        a = math.tau * i / 3 + math.pi
        foot = (math.cos(a) * 17, math.sin(a) * 17, 0.5)
        m.tube(foot, (0, 0, 40), 1.1, "steel_dark", sides=5)
    m.tube((0, 0, 34), (0, 0, 66), 1.3, "steel", sides=6)
    m.box((0, 0, 67), (3, 34, 3), "steel_dark")
    for side in (-1, 1):
        m.box((1, side * 10, 74), (7, 16, 12), "paint", rot=(0, 12, 0), chamfer=1.2)
        m.box((4.7, side * 10, 73.2), (1.2, 13, 9), "lamp", rot=(0, 12, 0), chamfer=0.3)
    return m


def cave_support():
    m = Model("cave_support")  # origin on the floor; spans Y, 180 wide, 170 tall
    for side in (-1, 1):
        m.box((0, side * 84, 78), (12, 12, 156), "wood", rot=(side * 2.5, 0, 0), chamfer=1.8)
        m.box((0, side * 60, 134), (8, 8, 56), "wood", rot=(side * 45, 0, 0), chamfer=1.2)
        m.box((0, side * 82, 150), (14, 15, 5), "rust", chamfer=0.8)
    m.box((0, 0, 162), (14, 196, 14), "wood", chamfer=2)
    m.box((0, 0, 171), (30, 170, 3), "wood", rot=(0, 3, 0), chamfer=0.6)
    return m


ALL = (pickaxe, conveyor, conveyor_leg, miner_body, miner_drill, lift_frame, lift_platform,
       shop_terminal, hopper, work_lamp, cave_support)


def main():
    folder = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "obj")
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, "factory.mtl"), "w", newline="\n") as out:
        for name, colour in MATERIALS.items():
            out.write("newmtl %s\nKd %.3f %.3f %.3f\n\n" % (name, *colour))
    for build in ALL:
        model = build()
        model.save(folder)
        size = np.ptp(np.array(model.verts), axis=0).round(1)
        print(f"{model.name:22} {model.triangles():5} tris  size {size}")


if __name__ == "__main__":
    main()
