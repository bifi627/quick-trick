"""Pictures of the dressed riders: front, back, side, and in a crouch, where clothes poke through each other first. And their boards, from both sides.
Run it through art/build.sh. The names are those in art/skins.json. A model comes from the drafts if there is one, else from the Unity project.
"""
import glob
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

OUT, *WANTED = sys.argv[sys.argv.index("--") + 1:]
OUT = os.path.abspath(OUT)
HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, "skins.json"), encoding="utf8") as file:
    LOOKS = {one["name"]: (one["body"], one["pieces"], one.get("board", "snowboard")) for group in json.load(file).values() for one in group}
# Bone, axis in the world, degrees, in this order. Only roughly the game's poses: SkeletonRider has the real ones.
X, Y = Vector((1, 0, 0)), Vector((0, 1, 0))
STAND = [("LeftArm", Y, 62), ("RightArm", Y, -62), ("LeftForeArm", X, -18), ("RightForeArm", X, -18), ("LeftUpLeg", Y, -4), ("RightUpLeg", Y, 4)]
CROUCH = [("LeftUpLeg", X, -75), ("RightUpLeg", X, -75), ("LeftLeg", X, 105), ("RightLeg", X, 105), ("LeftFoot", X, -30), ("RightFoot", X, -30),
          ("Spine", X, 18), ("Chest", X, 18), ("Head", X, -25), ("LeftArm", Y, 55), ("RightArm", Y, -20), ("LeftForeArm", X, -50)]


def load(name):
    """The objects of a model, with its picture on them: the file knows the name of its material, and the picture has the same one."""
    folders = [os.path.join(HERE, "out", "draft"), os.path.join(HERE, "..", "Unity", "Assets", "_Game", "Models")]
    path = next(iter(sum((glob.glob(os.path.join(one, "**", name + ".fbx"), recursive=True) for one in folders), [])), None)
    assert path, f"no model {name}: neither a draft nor in the Unity project"
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    meshes = [o for o in new if o.type == "MESH"]
    for one in meshes:
        picture = "skin_" + name[5:] if name.startswith("body_") else one.data.materials[0].name.split(".")[0].lower()
        one.data.materials.clear()
        one.data.materials.append(material(glob.glob(os.path.join(os.path.dirname(path), "**", picture + ".png"), recursive=True)[0]))  # a board's is one folder below
    return next((o for o in new if o.type == "ARMATURE"), None), meshes


def material(picture):
    made = bpy.data.materials.get(picture[-60:])  # Blender's names are short
    if made:
        return made
    made = bpy.data.materials.new(picture[-60:])
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = bpy.data.images.load(picture)
    links.new(texture.outputs[0], shader.inputs["Base Color"])
    links.new(texture.outputs[0], shader.inputs["Emission Color"])  # as the material Cloth does it in Unity
    shader.inputs["Emission Strength"].default_value, shader.inputs["Roughness"].default_value = 0.25, 1
    return made


def board(name, place):
    _, (made,) = load(name)
    made.matrix_world = place @ Matrix.Rotation(math.pi, 4, "Z") @ made.matrix_world  # props.export turned it around
    return made


def dress(look, x, pose):
    who, names, _ = LOOKS[look]
    skeleton, parts = load("body_" + who)
    for part in parts:  # as Outfit.cs does it: a short piece leaves the second part of its slot bare
        slot, _, bare = part.name.split(".")[0].partition("_")
        part.hide_render = any(name.split("_")[0] == slot and not (bare and name.split("_")[1] == "short") for name in names.split())
    for name in names.split():
        if name.startswith("hair_") and "hat_hood_" in names:
            continue  # the ponytail is inside the raised hood
        own, (piece,) = load(name)
        piece.modifiers[0].object = skeleton
        place = piece.matrix_world.copy()
        piece.parent = skeleton
        piece.matrix_world = place
        bpy.data.objects.remove(own)
    for bone, axis, degrees in pose:
        bpy.context.view_layer.update()
        one = skeleton.pose.bones[bone]
        to = skeleton.matrix_world
        head = to @ one.head
        turn = Matrix.Translation(head) @ Matrix.Rotation(math.radians(degrees), 4, axis) @ Matrix.Translation(-head)
        one.matrix = to.inverted() @ turn @ to @ one.matrix
    skeleton.location.x += x
    return skeleton


def show(low, high, way, angle):
    """Turns the camera to look along way at the box between two corners, just far enough to have all of it in the picture."""
    camera.data.angle = math.radians(angle)
    camera.rotation_euler = Vector(way).to_track_quat("-Z", "Y").to_euler()
    bpy.context.view_layer.update()
    corners = [c for x in (low[0], high[0]) for y in (low[1], high[1]) for z in (low[2], high[2]) for c in (x, y, z)]
    camera.location, _ = camera.camera_fit_coords(bpy.context.evaluated_depsgraph_get(), corners)


bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine, scene.view_settings.view_transform = "BLENDER_EEVEE", "Standard"
scene.world = bpy.data.worlds.new("Sky")
sky = next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND")
sky.inputs[0].default_value, sky.inputs[1].default_value = (0.62, 0.8, 1, 1), 0.6
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
sun.data.energy, sun.data.angle = 2.6, 0.05
scene.collection.objects.link(sun)
camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(camera)
scene.camera = camera
scene.render.resolution_x, scene.render.resolution_y = 1500, 1100

looks = WANTED or list(LOOKS)[:4]
assert len(looks) < 5, "more than four do not fit into the picture"
assert set(looks) <= set(LOOKS), f"not in skins.json: {set(looks) - set(LOOKS)}"
for row, pose in (("stand", STAND), ("crouch", CROUCH)):
    riders = [dress(look, i * 2.1, pose) for i, look in enumerate(looks)]
    for view, turn in (("front", -25), ("back", 155), ("side", 80)):
        around = Matrix.Rotation(math.radians(turn), 3, "Z")
        for rider in riders:
            rider.rotation_mode = "QUATERNION"
        wide = (len(looks) - 1) * 2.1
        show((-1.15, -0.7, 0), (wide + 1.15, 0.7, 3.4), around @ Vector((0, 1, -0.15)), 30)
        sun.rotation_euler = (math.radians(45), 0, math.radians(turn - 30))
        if view == "side":  # one behind the other would hide all but the first
            for i, rider in enumerate(riders):
                rider.location.y, rider.location.x = i * 2.1, 0
            show((-0.7, -0.9, 0), (0.7, wide + 0.9, 3.4), (-1, 0, -0.1), 30)
        scene.render.filepath = os.path.join(OUT, f"riders_{row}_{view}.png")
        bpy.ops.render.render(write_still=True)
    if pose is STAND:  # the head and the feet of each, large
        size = scene.render.resolution_x, scene.render.resolution_y
        scene.render.resolution_x = scene.render.resolution_y = 800
        sun.rotation_euler = (math.radians(45), 0, math.radians(-55))
        for i, (look, rider) in enumerate(zip(looks, riders)):
            rider.location.x, rider.location.y = i * 2.1, 0
            for part, low, high, way in (("head", (-0.35, -0.4, 2.4), (0.35, 0.4, 3.4), (0.4, 1, -0.15)), ("feet", (-0.6, -0.4, 0), (0.6, 0.4, 0.5), (0.4, 1, -0.7))):
                show((low[0] + i * 2.1, *low[1:]), (high[0] + i * 2.1, *high[1:]), way, 30)
                scene.render.filepath = os.path.join(OUT, f"{look} {part}.png")
                bpy.ops.render.render(write_still=True)
        scene.render.resolution_x, scene.render.resolution_y = size
    for o in [o for o in bpy.data.objects if o.type in ("MESH", "ARMATURE")]:
        bpy.data.objects.remove(o)

# The boards alone, from above and from below, and the riders on theirs.
names = list(dict.fromkeys(LOOKS[look][2] for look in looks))
for i, name in enumerate(names):
    for k, turn in enumerate((0, math.pi)):
        board(name, Matrix.Translation(((2 * i + k) * 0.5, 0, 0)) @ Matrix.Rotation(turn, 4, "Y"))
show((-0.2, -0.8, 0), ((2 * len(names) - 1) * 0.5 + 0.2, 0.8, 0.1), (0, 1.6, -3.2), 34)
sun.rotation_euler = (math.radians(35), math.radians(-20), 0)
scene.render.filepath = os.path.join(OUT, "riders_boards.png")
bpy.ops.render.render(write_still=True)
for o in [o for o in bpy.data.objects if o.type == "MESH"]:
    bpy.data.objects.remove(o)

BIG = 1 / 0.55  # the game shows the riders at 0.55
for i, look in enumerate(looks):
    rider = dress(look, i * 3.2, STAND)
    rider.location.z += 0.075 * BIG  # the soles stand on the bindings
    board(LOOKS[look][2], Matrix.Translation((i * 3.2, 0, 0)) @ Matrix.Rotation(-math.pi / 2, 4, "Z") @ Matrix.Scale(BIG, 4))
for view, way in (("front", (3, 9, -4)), ("back", (-3, -9, -5))):
    show((-1.4, -0.7, 0), ((len(looks) - 1) * 3.2 + 1.4, 0.7, 3.5), way, 32)
    sun.rotation_euler = (math.radians(45), 0, math.radians(-50 if view == "front" else 130))
    scene.render.filepath = os.path.join(OUT, f"riders_onboard_{view}.png")
    bpy.ops.render.render(write_still=True)
