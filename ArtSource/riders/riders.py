"""Pictures of the playable characters, from the meshes and poses that export.sh writes.

    export.sh riders.json
    blender -b --factory-startup -P riders.py -- riders.json icons   <Assets/ui/riders>
    blender -b --factory-startup -P riders.py -- riders.json preview <Docs/previews/riders.png>
    blender -b --factory-startup -P riders.py -- riders.json look    <file.png> <view> <pose> [pose ...]

The processor renders everything. Never select or list a graphics card here.
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
sys.path[:0] = [str(HERE.parent)]
from palette import PALETTE

SOURCE, MODE, OUT, *REST = sys.argv[sys.argv.index("--") + 1:]
DATA = json.loads(Path(SOURCE).read_text())
MODELS = HERE.parents[1] / "Assets/models/factory"
CREW = {"Body": ("crew_body", "hat_beacon"), "LeftArm": ("crew_arm_l",), "RightArm": ("crew_arm_r",),
        "LeftLeg": ("crew_leg_l",), "RightLeg": ("crew_leg_r",)}
CAR = Matrix.Identity(4)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def linear(c):
    c = c / 255
    return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4


def matte(name, rgb=None):
    """Flat paint. A face seen from behind glows magenta, so a wrong winding shows at once."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    new, link = t.nodes.new, t.links.new
    out, paint, mix = new("ShaderNodeOutputMaterial"), new("ShaderNodeBsdfDiffuse"), new("ShaderNodeMixShader")
    if rgb:
        paint.inputs[0].default_value = (*rgb, 1)
    else:
        col = new("ShaderNodeVertexColor")
        col.layer_name = "Col"
        link(col.outputs[0], paint.inputs[0])
    back, side = new("ShaderNodeEmission"), new("ShaderNodeNewGeometry")
    back.inputs[0].default_value = (1, 0, 1, 1)
    link(side.outputs["Backfacing"], mix.inputs[0])
    link(paint.outputs[0], mix.inputs[1])
    link(back.outputs[0], mix.inputs[2])
    link(mix.outputs[0], out.inputs[0])
    return m


PAINT = matte("paint")


def mesh(name, tris):
    me = bpy.data.meshes.new(name)
    points = [p for t in tris for p in t[:3]]
    me.from_pydata(points, [], [(i, i + 1, i + 2) for i in range(0, len(points), 3)])
    colour = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    colour.data.foreach_set("color", [c for t in tris for _ in range(3) for c in (*map(linear, t[3]), 1)])
    me.materials.append(PAINT)
    return me


def imported(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(MODELS / f"{name}.fbx"))
    found = []
    for o in [o for o in bpy.data.objects if o not in before]:
        if o.type == "MESH":
            o.data.transform(o.matrix_world)
            for i, m in enumerate(o.data.materials):
                key = m.name.split(".")[0]
                o.data.materials[i] = bpy.data.materials.get("crew " + key) or matte("crew " + key, PALETTE[key][0])
            found.append(o.data)
        bpy.data.objects.remove(o)
    return found


MESHES = {}
for r in DATA["riders"]:
    MESHES[r["key"]] = {k: [mesh(k, v)] for k, v in r["parts"].items()}
    MESHES[r["key"]]["Patch"] = [mesh("Patch", r["slot"])]
for part, names in CREW.items():
    MESHES["crew"][part] = [m for n in names for m in imported(n)]
BUGGY = mesh("Buggy", DATA["buggy"])


def add(name, data, matrix=Matrix.Identity(4)):
    o = bpy.data.objects.new(name, data)
    o.matrix_world = matrix
    scene.collection.objects.link(o)
    return o


def rider(key, pose, at=(0, 0, 0), yaw=0, car=True):
    base = Matrix.Translation(at) @ Matrix.Rotation(math.radians(yaw), 4, "Z")
    made = []
    for part, (x, y, z, o) in next(r for r in DATA["riders"] if r["key"] == key)["poses"][pose]:
        local = Matrix(((x[0], y[0], z[0], o[0]), (x[1], y[1], z[1], o[1]), (x[2], y[2], z[2], o[2]), (0, 0, 0, 1)))
        for data in MESHES[key].get(part, ()):
            made.append(add(part, data, base @ local))
    if car and pose in ("driver", "passenger"):
        made.append(add("Buggy", BUGGY, base))
    return made


def studio(width, height, samples, ground=True, clear=False):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.threads_mode, scene.render.threads = "FIXED", 6
    scene.cycles.samples, scene.cycles.max_bounces, scene.cycles.use_denoising = samples, 2, False
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = width, height, 100
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = clear
    scene.render.image_settings.color_mode = "RGBA" if clear else "RGB"
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.use_nodes = True
    sky = scene.world.node_tree.nodes["Background"]
    sky.inputs[0].default_value, sky.inputs[1].default_value = (.55, .68, .75, 1), .78
    sun = add("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.color, sun.data.angle = 3, (1, .95, .86), .05
    sun.rotation_euler = Vector((-.62, .38, -.72)).to_track_quat("-Z", "Y").to_euler()
    if ground:
        floor = bpy.data.meshes.new("Floor")
        s = 4000
        floor.from_pydata([(-s, -s, 0), (s, -s, 0), (s, s, 0), (-s, s, 0)], [], [(0, 1, 2, 3)])
        floor.materials.append(matte("floor", (.36, .50, .52)))
        add("Floor", floor)


def shoot(path, target, azimuth, pitch, size, ortho=True):
    """size is the height of the picture in inches, or the distance when ortho is off."""
    cam = scene.camera or add("Camera", bpy.data.cameras.new("Camera"))
    scene.camera = cam
    a, p = math.radians(azimuth), math.radians(pitch)
    away = Vector((math.cos(a) * math.cos(p), math.sin(a) * math.cos(p), math.sin(p)))
    cam.data.clip_end = 20000
    if ortho:
        cam.data.type, cam.data.sensor_fit = "ORTHO", "VERTICAL"
        cam.data.ortho_scale = size
    else:
        cam.data.type, cam.data.sensor_fit, cam.data.angle = "PERSP", "VERTICAL", math.radians(50)
    cam.location = Vector(target) + away * (900 if ortho else size)
    cam.rotation_euler = (-away).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    print("DONE", path)


def strip(rows, path, azimuth, pitch, step, gap, width, height, tall, samples=20):
    """Rows of characters across the picture. A row is a list of (key, pose, degrees turned)."""
    studio(width, height, samples)
    a = math.radians(azimuth)
    right = Vector((-math.sin(a), math.cos(a), 0))
    for i, row in enumerate(rows):
        # Rows further down the picture stand nearer to the camera.
        toward = Vector((math.cos(a), math.sin(a), 0)) * gap * i
        for k, (key, pose, yaw) in enumerate(row):
            lift = 16 if pose in ("rise", "fall") else 0
            rider(key, pose, right * step * (k - (len(row) - 1) / 2) + toward + Vector((0, 0, lift)), yaw)
    middle = Vector((math.cos(a), math.sin(a), 0)) * gap * (len(rows) - 1) / 2
    shoot(path, middle + Vector((0, 0, 42)), azimuth, pitch, tall)


KEYS = [r["key"] for r in DATA["riders"]]
VIEWS = {"front": 28, "side": -90, "back": 152, "face": 0, "top": 28}

if MODE == "look":
    view, *poses = REST
    seated = any(p in ("driver", "passenger") for p in poses)
    step, tall = (100, 100) if seated else (66, 104)
    rows = [[(k, p, 0) for k in KEYS] for p in poses]
    pitch = 14
    gap = tall / math.sin(math.radians(pitch))
    width = 1700
    size = tall * len(rows)
    strip(rows, OUT, VIEWS[view], pitch, step, gap, width, round(width * size / (step * 5)), size, 16)
