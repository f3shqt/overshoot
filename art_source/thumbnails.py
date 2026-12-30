"""The icon studio: one camera, four lamps and the kit's palette. Used by kit_icons.py inside Blender."""
import math
import bpy
from mathutils import Vector
import numpy as np
from palette import PALETTE

# Paint that only exists as vertex colours in the game: linear RGB, metalness, glow.
PAINTS = {
    "plate": ((.185, .261, .292), .31, 0),
    "paint_high": ((.118, .258, .216), .21, 0),
    "mint": ((.178, 1.0, .638), 0, .34),
    "mint_fold": ((.1, .767, .462), 0, .25),
    "amber_fold": ((.768, .328, .0097), 0, .2),
    "teal": ((.038, .402, .292), 0, .1),
    "amber": ((1.0, .474, .036), 0, .3),
    "amber_low": ((.456, .150, .010), 0, 0),
    "turf": ((.215, .456, .150), 0, 0),
    "turf_dark": ((.105, .285, .120), 0, 0),
    "turf_dry": ((.420, .500, .140), 0, 0),
    "soil": ((.560, .270, .085), 0, 0),
    "soil_dark": ((.290, .130, .050), 0, 0),
}
materials = {}


def material(name):
    if name in materials:
        return materials[name]
    rgb, metal, glow = PAINTS.get(name) or (*PALETTE[name], 1.4 if name == "lamp" else 0)
    m = bpy.data.materials.new("studio_" + name)
    if not m.node_tree:
        m.use_nodes = True
    bs = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    matte = name == "rubber" or name.startswith(("turf", "soil"))
    bs.inputs["Base Color"].default_value = (*rgb, 1)
    bs.inputs["Roughness"].default_value = .79 if matte else .54
    bs.inputs["Specular IOR Level"].default_value = .16 if matte else .4
    bs.inputs["Metallic"].default_value = metal
    if glow:
        bs.inputs["Emission Color"].default_value = (*rgb, 1)
        bs.inputs["Emission Strength"].default_value = glow
    materials[name] = m
    return m


def studio():
    scene = bpy.data.scenes.new("Icon studio")
    bpy.context.window.scene = scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 144
    scene.cycles.max_bounces = 4
    scene.cycles.use_denoising = False
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = .006
    scene.render.resolution_x, scene.render.resolution_y = 192, 144
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "Khronos PBR Neutral"
    scene.view_settings.exposure = -.2
    world = bpy.data.worlds.new("Cool studio")
    if not world.node_tree:
        world.use_nodes = True
    background = world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (.61, .76, .91, 1)
    background.inputs["Strength"].default_value = .37
    scene.world = world

    def add(name, data):
        o = bpy.data.objects.new(name, data)
        scene.collection.objects.link(o)
        return o

    cam = add("Orthographic", bpy.data.cameras.new("Camera"))
    cam.data.type = "ORTHO"
    scene.camera = cam

    def area(name, loc, size, energy, color):
        data = bpy.data.lights.new(name, "AREA")
        data.energy, data.color, data.shape, data.size = energy, color, "DISK", size
        obj = add(name, data)
        obj.location = loc
        obj.rotation_euler = (Vector((0, 0, .8)) - obj.location).to_track_quat("-Z", "Y").to_euler()

    area("Key", (2, -4, 6), 3.5, 380, (1, .89, .76))
    area("Skylight", (-3, -1, 3.8), 3, 158, (.62, .80, 1))
    area("Edge", (-1.5, 3.8, 4.5), 2.8, 355, (.83, .95, 1))
    area("Front", (4, 1, 1), 2.8, 105, (1, .97, .89))
    return scene


def build(scene, name, faces, turn=0, size=1.9):
    """faces: (material, [points]). Turned about Z and scaled to one size, so every part gets the same light."""
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    points = np.array([p for _, f in faces for p in f], float)
    points = np.stack([points[:, 0]*c - points[:, 1]*s, points[:, 0]*s + points[:, 1]*c, points[:, 2]], 1)
    points *= size / np.linalg.norm(points.max(0) - points.min(0))
    rings, at = [], 0
    for _, f in faces:
        rings.append(range(at, at + len(f)))
        at += len(f)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points.tolist(), [], [list(r) for r in rings])
    slots = sorted({m for m, _ in faces})
    for m in slots:
        mesh.materials.append(material(m))
    for poly, (m, _) in zip(mesh.polygons, faces):
        poly.material_index = slots.index(m)
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    return obj


def view(azimuth, pitch):
    a, p = math.radians(azimuth), math.radians(pitch)
    return Vector((math.cos(a)*math.cos(p), math.sin(a)*math.cos(p), math.sin(p)))


def shoot(scene, obj, file, azimuth=-49, pitch=23):
    scene.cycles.seed = 0
    direction = view(azimuth, pitch)
    q = (-direction).to_track_quat("-Z", "Y")
    points = np.array([tuple(q.inverted() @ v.co) for v in obj.data.vertices])
    low, high = points.min(0), points.max(0)
    cam = scene.camera
    cam.location = q @ Vector((low + high) / 2) + direction * 12
    cam.rotation_euler = q.to_euler()
    cam.data.ortho_scale = max(high[0] - low[0], (high[1] - low[1]) * 4/3) / .87
    scene.render.filepath = str(file)
    if "FINISHED" not in bpy.ops.render.render(write_still=True):
        raise RuntimeError(f"Icon render failed for {file}")
    obj.hide_render = True
