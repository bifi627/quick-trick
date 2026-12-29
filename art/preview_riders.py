"""Pictures of the dressed riders, from the files that art/outfits.py made: front, back, side, and in a crouch, where clothes poke through each other first. And their boards, from both sides.
blender --background --factory-startup --python art/preview_riders.py -- art/out [look ...]
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

OUT, *WANTED = sys.argv[sys.argv.index("--") + 1:]
OUT = os.path.abspath(OUT)
LOOKS = {
    "man": ("man", "jacket_shell trousers_cargo boots_dial gloves_orange hat_helmet goggles_wide", "snowboard"),
    "woman": ("woman", "jacket_puffer trousers_stripe boots_dial gloves_yellow hat_beanie goggles_wide hair_ponytail", "snowboard"),
    "guard_man": ("man", "jacket_guard trousers_guard boots_guard gloves_guard hat_hood_guard goggles_guard", "snowboard_guard"),
    "guard_woman": ("woman", "jacket_guard trousers_guard boots_guard gloves_guard hat_hood_guard goggles_guard", "snowboard_guard"),
    "summer_man": ("man", "jacket_short_sunset trousers_short_flowers goggles_sunglasses", "snowboard_surf"),
    "summer_woman": ("woman", "jacket_short_sunset trousers_short_flowers goggles_sunglasses hair_ponytail", "snowboard_surf"),
    "under_man": ("man", "", "snowboard"),
    "under_woman": ("woman", "hair_ponytail", "snowboard"),
}
# Bone, axis in the world, degrees, in this order. Only roughly the game's poses: SkeletonRider has the real ones.
X, Y = Vector((1, 0, 0)), Vector((0, 1, 0))
STAND = [("LeftArm", Y, 62), ("RightArm", Y, -62), ("LeftForeArm", X, -18), ("RightForeArm", X, -18), ("LeftUpLeg", Y, -4), ("RightUpLeg", Y, 4)]
CROUCH = [("LeftUpLeg", X, -75), ("RightUpLeg", X, -75), ("LeftLeg", X, 105), ("RightLeg", X, 105), ("LeftFoot", X, -30), ("RightFoot", X, -30),
          ("Spine", X, 18), ("Chest", X, 18), ("Head", X, -25), ("LeftArm", Y, 55), ("RightArm", Y, -20), ("LeftForeArm", X, -50)]


def load(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, "riders", name + ".fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    return next(o for o in new if o.type == "ARMATURE"), [o for o in new if o.type == "MESH"]


def material(picture):
    if picture in bpy.data.materials:
        return bpy.data.materials[picture]
    made = bpy.data.materials.new(picture)
    nodes, links = made.node_tree.nodes, made.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = bpy.data.images.load(os.path.join(OUT, "riders", picture + ".png"))
    links.new(texture.outputs[0], shader.inputs["Base Color"])
    links.new(texture.outputs[0], shader.inputs["Emission Color"])  # as the material Cloth does it in Unity
    shader.inputs["Emission Strength"].default_value, shader.inputs["Roughness"].default_value = 0.25, 1
    return made


def board(name, place):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"))
    made = next(o for o in bpy.data.objects if o not in before)
    made.data.materials.clear()
    made.data.materials.append(material("cloth2" if name != "snowboard" else "cloth"))
    made.matrix_world = place @ Matrix.Rotation(math.pi, 4, "Z") @ made.matrix_world  # props.export turned it around
    return made


def dress(look, x, pose):
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from paint import CELLS
    who, names, _ = LOOKS[look]
    skeleton, parts = load("body_" + who)
    for part in parts:
        part.data.materials.clear()
        part.data.materials.append(material("skin_" + who))
    for part in parts:  # as Outfit.cs does it: a short piece leaves the second part of its slot bare
        slot, _, bare = part.name.split(".")[0].partition("_")
        part.hide_render = any(name.split("_")[0] == slot and not (bare and name.split("_")[1] == "short") for name in names.split())
    for name in names.split():
        own, (piece,) = load(name)
        second = list(CELLS).index(name) >= list(CELLS).index("jacket_guard")
        piece.data.materials.clear()
        piece.data.materials.append(material("cloth2" if second else "cloth"))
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

looks = WANTED or list(LOOKS)[:4]  # more do not fit into the picture
for row, pose in (("stand", STAND), ("crouch", CROUCH)):
    riders = [dress(look, i * 2.1, pose) for i, look in enumerate(looks)]
    middle = Vector(((len(looks) - 1) * 1.05, 0, 1.6))
    for view, turn in (("front", -25), ("back", 155), ("side", 80)):
        around = Matrix.Rotation(math.radians(turn), 3, "Z")
        for rider in riders:
            rider.rotation_mode = "QUATERNION"
        camera.location = middle + around @ Vector((0, -10.5 - 2.4 * (len(looks) - 2), 1.6))
        camera.rotation_euler = (middle - camera.location).to_track_quat("-Z", "Y").to_euler()
        camera.data.angle = math.radians(30)
        sun.rotation_euler = (math.radians(45), 0, math.radians(turn - 30))
        if view == "side":  # one behind the other would hide all but the first
            for i, rider in enumerate(riders):
                rider.location.y, rider.location.x = i * 2.1, 0
            camera.location = Vector((11 + 2.4 * (len(looks) - 2), (len(looks) - 1) * 1.05, 2.6))
            camera.rotation_euler = (Vector((0, (len(looks) - 1) * 1.05, 1.6)) - camera.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(OUT, f"riders_{row}_{view}.png")
        bpy.ops.render.render(write_still=True)
    for o in [o for o in bpy.data.objects if o.type in ("MESH", "ARMATURE")]:
        bpy.data.objects.remove(o)

# The boards alone, from above and from below, and the riders on theirs.
names = list(dict.fromkeys(LOOKS[look][2] for look in looks))
for i, name in enumerate(names):
    for k, turn in enumerate((0, math.pi)):
        board(name, Matrix.Translation(((2 * i + k) * 0.5, 0, 0)) @ Matrix.Rotation(turn, 4, "Y"))
middle = Vector(((2 * len(names) - 1) * 0.25, 0, 0))
camera.location, camera.data.angle = middle + Vector((0, -1.6, 3.2)), math.radians(34)
camera.rotation_euler = (middle - camera.location).to_track_quat("-Z", "Y").to_euler()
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
middle = Vector(((len(looks) - 1) * 1.6, 0, 1.3))
for view, at in (("front", (-3, -9, 4)), ("back", (3, 9, 5))):
    camera.location = middle + Vector(at) * (0.75 + 0.25 * len(looks))
    camera.data.angle = math.radians(32)
    camera.rotation_euler = (middle - camera.location).to_track_quat("-Z", "Y").to_euler()
    sun.rotation_euler = (math.radians(45), 0, math.radians(-50 if view == "front" else 130))
    scene.render.filepath = os.path.join(OUT, f"riders_onboard_{view}.png")
    bpy.ops.render.render(write_still=True)
