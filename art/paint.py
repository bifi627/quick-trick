"""Paints clothes and the snowboard: folds, lighter edges, darker creases, wood grain. All of it is baked into pictures, cloth.png and cloth2.png, in which every piece has its own cell.

The colours still come from the palette, with a few of them lighter: black cloth would hide its own shape.
"""
import itertools
import math
import os

import bpy
import numpy as np

import props
from props import NAMES, PALETTE

LIGHTER = {"black": "#3a4468", "metal": "#5d6f9c", "orange": "#ff8a2b", "violet": "#7a59ee"}
SIZE = 2048
# Where a piece is in the picture: left, bottom, size. In the first picture, the cell of 512 at (1536, 0) is free.
CELLS = {
    "jacket_shell": (0, 0, 1024), "jacket_puffer": (0, 1024, 1024),
    "trousers_cargo": (1024, 1536, 512), "trousers_stripe": (1536, 1536, 512), "boots_dial": (1024, 1024, 512),
    "hat_helmet": (1536, 1024, 512), "hat_beanie": (1024, 512, 512), "snowboard": (1536, 512, 512),
    "gloves_orange": (1024, 256, 256), "gloves_yellow": (1280, 256, 256), "goggles_wide": (1024, 0, 256), "hair_ponytail": (1280, 0, 256),
    # The second picture, cloth2.png. Free in it: 256 at (256, 1536), 512 x 256 at (0, 1792); 256 at (1536, 768) and (1792, 768).
    "jacket_guard": (0, 0, 1024), "hat_hood_guard": (1024, 0, 512), "trousers_guard": (1536, 0, 512), "boots_guard": (1024, 512, 512),
    "gloves_guard": (1536, 512, 256), "goggles_guard": (1792, 512, 256), "snowboard_guard": (0, 1024, 512),
    "jacket_short_sunset": (1024, 1024, 1024), "trousers_short_flowers": (512, 1024, 512), "goggles_sunglasses": (0, 1536, 256),
    "snowboard_surf": (512, 1536, 512),
}
SMOOTH = ("hat_helmet", "goggles", "boots", "hair")  # no folds on these


def linear(name):
    code = LIGHTER.get(name, PALETTE[name])
    return [((int(code[i:i + 2], 16) / 255 + 0.055) / 1.055) ** 2.4 for i in (1, 3, 5)]


def paint(tree, look, image, flat=None):
    """The picture as shader nodes. look: "cloth", "smooth", "wood" or "gloss" (smooth, for a board), or "folds": only the folds of cloth, over the picture flat."""
    nodes, links, thin = tree.nodes, tree.links, look in ("wood", "gloss")
    nodes.clear()

    def node(kind, inputs=(), **settings):
        made = nodes.new("ShaderNode" + kind)
        for key, value in settings.items():
            setattr(made, key, value)
        for slot, value in dict(inputs).items():
            if hasattr(value, "node"):
                links.new(value, made.inputs[slot])
            else:
                made.inputs[slot].default_value = value
        return made

    def calc(op, a, b=0.0, clamp=False):
        return node("Math", {0: a, 1: b}, operation=op, use_clamp=clamp).outputs[0]

    def mix(kind, share, a, b):
        full = lambda c: (*c, 1) if isinstance(c, (tuple, list)) else c
        return node("Mix", {0: share, 6: full(a), 7: full(b)}, data_type="RGBA", blend_type=kind).outputs[2]

    def steps(value, *stops):
        made = node("ValToRGB", {0: value})
        while len(made.color_ramp.elements) < len(stops):
            made.color_ramp.elements.new(0.5)
        for element, (at, grey) in zip(made.color_ramp.elements, stops):
            element.position, element.color = at, (grey, grey, grey, 1)
        return made.outputs[0]

    dot = lambda a, b: node("VectorMath", {0: a, 1: b}, operation="DOT_PRODUCT").outputs["Value"]
    where = node("TexCoord").outputs["Object"]

    def noise(scale, detail, stretch, distortion=0.0):
        return node("TexNoise", {"Vector": node("VectorMath", {0: where, 1: stretch}, operation="MULTIPLY").outputs[0],
                                 "Scale": scale, "Detail": detail, "Distortion": distortion}).outputs[0]

    colour = node("TexImage", image=flat).outputs["Color"] if flat else node("Attribute", attribute_name="paint").outputs["Color"]
    normal = node("NewGeometry").outputs["Normal"]
    open_ = node("AmbientOcclusion", {"Distance": 0.12 if thin else 0.22}, samples=16, only_local=True).outputs["AO"]
    round_ = node("Bevel", {"Radius": 0.012 if thin else 0.022}, samples=8).outputs[0]
    edge = calc("MULTIPLY", calc("MULTIPLY", calc("SUBTRACT", 1.0, dot(round_, normal)), 5.0, True), steps(open_, (0.45, 0), (0.8, 1)))

    if look == "wood":
        grain = noise(2.7, 3, (5, 0.35, 5), 0.6)  # along the board
        line = steps(calc("FRACT", calc("MULTIPLY", grain, 9.0)), (0, 1), (0.1, 0), (0.22, 0), (0.3, 1))
        colour = mix("MIX", calc("MULTIPLY", calc("SUBTRACT", 1.0, line), 0.34), colour, mix("MULTIPLY", 1.0, colour, (0.42, 0.32, 0.36)))
        colour = mix("OVERLAY", 0.35, colour, mix("MIX", grain, (0.25, 0.25, 0.25), (0.85, 0.85, 0.85)))
        colour = mix("MIX", calc("MULTIPLY", edge, 0.4), colour, (1, 0.93, 0.8))
    else:
        if look in ("cloth", "folds"):  # as if the light came from above and the left, whatever the pose
            bump = node("Bump", {"Distance": 0.05, "Strength": 1.0, "Height": noise(2.1, 1.0, (1, 1, 1.8), 0.9)}).outputs[0]
            fold = calc("MULTIPLY", dot(node("VectorMath", {0: bump, 1: normal}, operation="SUBTRACT").outputs[0], (-0.45, -0.35, 0.8)), 2.1)
            colour = mix("MIX", calc("MULTIPLY", fold, 1.6, True), colour, mix("SCREEN", 0.75, colour, colour))
            colour = mix("MIX", calc("MULTIPLY", fold, -1.8, True), colour, mix("MULTIPLY", 1.0, colour, (0.42, 0.36, 0.55)))
        colour = mix("OVERLAY", 0.05 if look in ("smooth", "gloss") else 0.16, colour, mix("MIX", noise(16, 3, (1, 1, 0.5)), (0.2, 0.2, 0.2), (0.8, 0.8, 0.8)))
        if look != "folds":
            colour = mix("MIX", calc("MULTIPLY", edge, 0.6), colour, mix("SCREEN", 1.0, colour, mix("MIX", 0.5, colour, (0.35, 0.33, 0.3))))
    if look != "folds":
        colour = mix("MULTIPLY", 1.0, colour, mix("MIX", steps(open_, (0.25, 0), (0.95, 1)), (0.36, 0.32, 0.55), (1, 1, 1)))
    links.new(node("Emission", {0: colour}).outputs[0], node("OutputMaterial").inputs[0])
    nodes.active = node("TexImage", image=image)  # the bake writes here


def cycles():
    scene = bpy.context.scene
    scene.render.engine, scene.cycles.device, scene.cycles.samples, scene.cycles.seed = "CYCLES", "CPU", 12, 0
    scene.cycles.use_adaptive_sampling = False
    return scene


def crease(body, flat):
    """The picture of a body with folds painted over all of it, from the bottom row up. The body keeps its places in the picture."""
    scene, size = cycles(), flat.size[0]
    image, paper = bpy.data.images.new("folds", size, size), bpy.data.materials.new("folds")
    paint(paper.node_tree, "folds", image, flat)
    data = body.data
    data.materials.clear()
    data.materials.append(paper)
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.bake(type="EMIT", margin=128, margin_type="EXTEND")
    pixels = np.empty(4 * size * size, np.float32)
    image.pixels.foreach_get(pixels)
    bpy.data.materials.remove(paper)
    bpy.data.images.remove(image)
    return pixels.reshape(size, size, 4)


def check_cells(names):
    """Stops if two of the pieces that share a picture have cells that overlap."""
    for a, b in itertools.combinations(names, 2):
        (x, y, size), (left, bottom, wide) = CELLS[a], CELLS[b]
        assert x >= left + wide or left >= x + size or y >= bottom + wide or bottom >= y + size, f"the cells of {a} and {b} overlap"


def bake(pieces, material):
    """Unwraps the pieces into their cells, paints the picture with the material's name and gives them the material."""
    scene = cycles()
    whole = np.ones((SIZE, SIZE, 4), np.float32)
    for piece in pieces:
        x, y, size = CELLS[piece.name]
        data = piece.data
        of_face = [linear(NAMES[one.value]) for one in data.attributes["colour"].data]
        corners = data.color_attributes.new("paint", "FLOAT_COLOR", "CORNER").data
        for face, colour in zip(data.polygons, of_face):
            for i in face.loop_indices:
                corners[i].color = (*colour, 1)
        image = bpy.data.images.new(piece.name, 2 * size, 2 * size)  # twice as fine and then halved, or the edge between two colours has teeth
        paper = bpy.data.materials.new(piece.name)
        look = "gloss" if piece.name == "snowboard_surf" else "wood" if piece.name.startswith("snowboard") else "smooth" if piece.name.startswith(SMOOTH) else "cloth"
        paint(paper.node_tree, look, image)
        data.materials.clear()
        data.materials.append(paper)

        scene.collection.objects.link(piece)
        bpy.ops.object.select_all(action="DESELECT")
        piece.select_set(True)
        bpy.context.view_layer.objects.active = piece
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=4 / size, margin_method="FRACTION")
        bpy.ops.object.mode_set(mode="OBJECT")
        points = np.empty(3 * len(data.vertices), np.float32)
        data.vertices.foreach_get("co", points)
        if "_short_" in piece.name:  # sleeves and legs are painted a little away from the rest: where they meet, it would be dark, and that shows on light cloth once they move
            aside = {group.index: 1 if group.name.startswith("Left") else -1 for group in piece.vertex_groups if group.name.endswith(("Arm", "UpLeg"))}
            for v in data.vertices:
                v.co.x += sum(aside.get(g.group, 0) for g in v.groups if g.weight > 0.95)
        bpy.ops.object.bake(type="EMIT", margin=128, margin_type="EXTEND")  # no gap stays black, or it would shine through at the seams from a distance
        scene.collection.objects.unlink(piece)
        data.vertices.foreach_set("co", points)

        pixels = np.empty(16 * size * size, np.float32)
        image.pixels.foreach_get(pixels)
        whole[y:y + size, x:x + size] = pixels.reshape(size, 2, size, 2, 4).mean((1, 3))
        for corner in data.uv_layers.active.data:
            corner.uv = ((x + corner.uv.x * size) / SIZE, (y + corner.uv.y * size) / SIZE)
        for name in ("paint", "colour"):
            data.attributes.remove(data.attributes[name])
        data.materials.clear()
        data.materials.append(material)
        bpy.data.materials.remove(paper)
        bpy.data.images.remove(image)
        print(f"PAINTED {piece.name}")
    picture = bpy.data.images.new(material.name.lower(), SIZE, SIZE)
    picture.pixels.foreach_set(whole.ravel())
    picture.filepath_raw, picture.file_format = os.path.join(props.OUT, "riders", material.name.lower() + ".png"), "PNG"
    picture.save()
