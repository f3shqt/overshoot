"""Shared shop-floor fittings and dimensional checks. Inches, +X travel, +Z up."""
import math
import numpy as np
from build_models import Model
from crew import tab

SIDES = (-1, 1)


class Unit(Model):
    """Record the bounds of each solid so a new detail can't block a working gap."""

    def __init__(self, name):
        super().__init__(name)
        self.parts = []

    def part(self, points, faces, mat):
        points = np.asarray(points, float)
        assert np.isfinite(points).all()
        self.parts.append((points.min(axis=0), points.max(axis=0), mat))
        super().part(points, faces, mat)

    def clear(self, low, high):
        for a, b, mat in self.parts:
            if (np.minimum(b, high) - np.maximum(a, low) > .00001).all():
                raise ValueError(f"{self.name} blocks a working gap with {mat} {a} .. {b}")
        return self

    def fit(self, x, y, z, centered=False):
        bottom = -z/2 if centered else 0
        return self.bounds((-x/2, -y/2, bottom), (x/2, y/2, bottom+z))

    def bounds(self, low, high):
        actual = np.min(self.verts, axis=0), np.max(self.verts, axis=0)
        if not np.allclose(actual, (low, high), atol=.00005, rtol=0):
            raise ValueError(f"{self.name} bounds {actual} instead of {low} .. {high}")
        return self


def drum(m, mat, a, b, r, top=None, n=8):
    """Faceted cylinder or taper, sized across flats for axis-aligned rollers."""
    c = math.cos(math.pi/n)
    m.tube(a, b, r/c, mat, (top if top is not None else r)/c, sides=n)


def stack(m, mat, x, y, z0, z1, r, top=None, n=8):
    drum(m, mat, (x,y,z0), (x,y,z1), r, top, n)


def hub(m, mat, x, y0, y1, z, r, top=None, n=8):
    drum(m, mat, (x,y0,z), (x,y1,z), r, top, n)


def face(m, mat, x0, x1, y, z, r, top=None, n=8):
    drum(m, mat, (x0,y,z), (x1,y,z), r, top, n)


def prism(m, mat, axis, lo, hi, points, open_edge=None):
    """Extrude a convex outline, drawn on the two remaining axes in XYZ order."""
    verts = []
    for depth in (lo, hi):
        for a, b in points:
            v = [a,b]
            v.insert(axis, depth)
            verts.append(v)
    n = len(points)
    faces = [list(range(n)), list(range(n, 2*n))]
    for i in range(n):
        if i == open_edge:
            continue
        j = (i+1) % n
        faces.append([i, j, j+n, i+n])
    m.part(verts, faces, mat)


def rim(m, mat, axis, center, width, outer, inner, n=12, phase=.5):
    """Open wheel rim, sectors share their boundaries without duplicate end faces."""
    p = []
    for k in range(n):
        angle = math.tau*(k+phase)/n
        for r, d in ((outer,-1), (inner,-1), (inner,1), (outer,1)):
            a = r / math.cos(math.pi/n)
            v = [a*math.cos(angle), a*math.sin(angle)]
            v.insert(axis, width*d/2)
            p.append(np.array(v)+center)
    for k in range(n):
        sectors = p[4*k:4*k+4] + p[4*((k+1)%n):4*((k+1)%n)+4]
        m.part(sectors, [[i,(i+1)%4,4+(i+1)%4,4+i] for i in range(4)], mat)


def chevron(m, mat, axis, depth, x, z, size=1):
    """Bright double strokes on the side or top of moving equipment, pointing +X."""
    for sign in SIDES:
        points = [(x+size*a,z+sign*b*size) for a,b in ((-3.6,0),(.2,0),(-3.5,5),(-7.3,5))]
        prism(m, mat, axis, depth-.16, depth+.16, points, open_edge=0)


def badge(m, x, y, z, size=1):
    """Three cut bars from the Night Shift sign, on a side-facing plaque."""
    s = 1 if y >= 0 else -1
    tab(m, "rubber", (x,y,z), (14*size,.55,7*size))
    for i in range(3):
        tab(m, "lamp" if i == 0 else "ivory", (x+(i-1)*3.6*size, y+s*.3,z),
            (2.03*size,.23,4.85*size), pitch=21)


def gauge(m, x, y, z, scale=1):
    s = 1 if y >= 0 else -1
    for mat, start, end, r in (("steel_dark",-.6,1.15,5.7), ("brass",.89,1.73,5.1),
                                ("ivory",1.6,1.9,4.2)):
        hub(m, mat, x, y+s*start, y+s*end, z, r*scale, n=12)
    tab(m, "rubber", (x+.72*scale,y+2*s,z+.55*scale), (.8*scale,.25,4.58*scale), pitch=41)
    hub(m, "steel_dark", x, y+s*1.88, y+s*2.26, z, .87*scale)


def foot(m, x, y, length, width, height):
    m.box((x,y,height*.42), (length,width,height*.84), "steel_dark", chamfer=.84)
    tab(m, "rubber", (x,y,height*.87), (length-1.4,width-1.3,height*.26))
