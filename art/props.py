"""Builds the low-poly props: meshes, checks, FBX files and one .blend to look at. Run it through art/build.sh.

Blender axes: X is across the slope, Y is down the track, Z is up. One unit is one metre.
Sizes come from Game.Core/GameConfig.cs with slopeHalfWidth 4 (Game.unity): the rules decide them, the look follows.
"""
import datetime
import functools
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index("--") + 1]
SLOPE = 4.0
RAMP_LENGTH = 3.0
RAMP_RISE = 0.7
BINDING = 0.24  # metres from the middle of the board to each foot; SkeletonRider has the same number
SWEET = 0.25  # share of a ramp's width that gives full air; the arrows mark exactly that

# One colour per name. All props share one material with one small texture: a cell per colour.
PALETTE = {
    "snow": "#f7fbff", "snow_shade": "#dbe9f8",
    "pine": "#1f7a5c", "pine_light": "#2b9169", "pine_dark": "#165a48", "bark": "#74503a",
    "rock": "#56617a", "rock_light": "#727e97", "stone_dark": "#5f6d86",
    "wood": "#a8754a", "wood_dark": "#7d5436", "white": "#ffffff",
    "teal": "#19b5b0", "orange": "#ff8126", "red": "#ea3b52",
    "violet": "#6a4be0", "yellow": "#ffc62e", "metal": "#4b5670",
    "gold_dark": "#e08e12", "black": "#232a3a", "rock_dark": "#3b445a",
}
NAMES = list(PALETTE)
CELLS = 8


def rgb(name):
    return [int(PALETTE[name][i:i + 2], 16) / 255 for i in (1, 3, 5)]


def save_image(name, size, colour):
    image = bpy.data.images.new(name, size, size)
    image.pixels = [c for y in range(size) for x in range(size) for c in (*colour(x, y), 1)]
    image.filepath_raw = os.path.join(OUT, name + ".png")
    image.file_format = "PNG"
    image.save()
    image.pack()
    image.filepath_raw = "/" + name + ".png"  # the exporter writes this path into each FBX file; the real one differs per checkout
    return image


def palette_material():
    size = CELLS * 8
    cell = lambda x, y: y // 8 * CELLS + x // 8
    image = save_image("palette", size, lambda x, y: rgb(NAMES[cell(x, y)]) if cell(x, y) < len(NAMES) else [1, 1, 1])
    material = bpy.data.materials.new("Palette")
    nodes, links = material.node_tree.nodes, material.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = 0.9
    texture = nodes.new("ShaderNodeTexImage")
    texture.image, texture.interpolation = image, "Closest"
    links.new(texture.outputs["Color"], shader.inputs["Base Color"])
    return material


class Model:
    """Collects closed shapes; every face has a palette colour."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.colour = self.bm.faces.layers.int.new("colour")

    def shape(self, points, faces):
        """faces: (indices, colour name)"""
        verts = [self.bm.verts.new(p) for p in points]
        for indices, colour in faces:
            self.bm.faces.new([verts[i] for i in indices])[self.colour] = NAMES.index(colour)

    def beam(self, a, b, width, height, colour, up=(0, 0, 1)):
        a, b = Vector(a), Vector(b)
        side = (b - a).cross(Vector(up)).normalized() * width / 2
        top = side.cross(b - a).normalized() * height / 2
        ring = [-side - top, side - top, side + top, -side + top]
        self.shape([a + r for r in ring] + [b + r for r in ring], [
            ((0, 1, 2, 3), colour), ((7, 6, 5, 4), colour),
            *(((i, i + 4, (i + 1) % 4 + 4, (i + 1) % 4), colour) for i in range(4))])

    def hull(self, points, colour_of, cap=None):
        """The convex shape around the points. colour_of(normal) names a face's colour. cap raises the upward faces as snow."""
        verts = [self.bm.verts.new(p) for p in points]
        made = bmesh.ops.convex_hull(self.bm, input=verts)
        bmesh.ops.delete(self.bm, geom=[v for v in verts if not v.link_faces], context="VERTS")
        faces = list({f for v in verts if v.is_valid for f in v.link_faces})
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        for f in faces:
            f[self.colour] = NAMES.index(colour_of(f.normal))
        if cap:
            top = [f for f in faces if f.normal.z > 0.55]
            for scale, up in ((1.02, 0.55), (0.86, 0.33), (0.5, 0.12)):  # round, as snow lies
                grown = bmesh.ops.extrude_face_region(self.bm, geom=top)["geom"]
                bmesh.ops.delete(self.bm, geom=top, context="FACES")
                raised = sorted((v for v in grown if isinstance(v, bmesh.types.BMVert)), key=lambda v: tuple(v.co))  # or the sum differs a little each time
                top = [f for f in grown if isinstance(f, bmesh.types.BMFace)]
                middle = sum((v.co for v in raised), Vector()) / len(raised)
                for v in raised:
                    v.co = middle + (v.co - middle) * scale + Vector((0, 0, cap * up))
                    for f in v.link_faces:
                        f[self.colour] = NAMES.index("snow")

    def finish(self, material, size, budget, below=0.0, smooth=None):
        """size: what the rules expect, None where the look is free. below: metres it may reach into the snow.
        smooth: blend the light across edges flatter than this many degrees; without it every face but the snow is a hard facet."""
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        uv = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            i = f[self.colour]
            for loop in f.loops:
                loop[uv].uv = ((i % CELLS + 0.5) / CELLS, (i // CELLS + 0.5) / CELLS)
        mesh = bpy.data.meshes.new(self.name)
        # The hull comes out in another order each run; sorted, an unchanged model is an unchanged file.
        for items, key in ((bm.verts, lambda v: tuple(v.co)), (bm.faces, lambda f: tuple(f.calc_center_median())),
                           (bm.edges, lambda e: tuple(sorted(tuple(v.co) for v in e.verts)))):
            place = {item: i for i, item in enumerate(sorted(items, key=key))}
            items.sort(key=place.get)
        bm.normal_update()
        problems = []
        if any(not e.is_manifold for e in bm.edges):
            problems.append("has holes or loose edges")
        if any(f.calc_area() < 1e-6 for f in bm.faces):
            problems.append("has faces without area")
        if bm.calc_volume(signed=True) <= 0:
            problems.append("is inside out")
        limit = math.radians(smooth or 0)
        snow = {NAMES.index("snow"), NAMES.index("snow_shade")}
        soft = lambda e: e.calc_face_angle() < 1.45 and all(f[self.colour] in snow for f in e.link_faces)
        sharp = [not soft(e) and not (smooth and e.calc_face_angle() <= limit) for e in bm.edges]  # after the sorting, which moves the edges
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(material)
        if not all(sharp):
            mesh.shade_smooth()
            mesh.attributes.new("sharp_edge", "BOOLEAN", "EDGE").data.foreach_set("value", sharp)
        obj = bpy.data.objects.new(self.name, mesh)
        mesh.calc_loop_triangles()
        tris = len(mesh.loop_triangles)
        low = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
        high = [max(v.co[i] for v in mesh.vertices) for i in range(3)]
        got = [high[i] - low[i] for i in range(3)]
        got[2] = high[2]
        for axis, want, is_ in zip("XYZ", size, got):
            if want is not None and abs(want - is_) > 0.01:
                problems.append(f"{axis} is {is_:.3f}, the rules say {want:.3f}")
        if tris > budget:
            problems.append(f"{tris} triangles, budget {budget}")
        if not -below - 0.001 <= low[2] <= 0.001:
            problems.append(f"lowest point is at {low[2]:.3f}")
        print(f"PROP {self.name:12} {tris:4} tris  {got[0]:.2f} x {got[1]:.2f} x {got[2]:.2f} m  {'; '.join(problems) or 'ok'}")
        assert not problems, f"{self.name}: {problems}"
        return obj


def ramp(material, name, air, half, colour):
    """Origin: on the snow under the lip, where the rules launch the rider. The top is straight, as in GameConfig.RampTop."""
    m = Model(name)
    w, h, c = half * SLOPE, RAMP_RISE * air, half * SLOPE * SWEET
    top = lambda x, s: (x, s - RAMP_LENGTH, s / RAMP_LENGTH * h)
    lip, point = RAMP_LENGTH - 0.14, 0.17
    marks = [0.35, 0.65, 1.05, 1.35, 1.75, 2.05, 2.35, 2.6]
    points, index = [], {}

    def at(x, s, drop=0.0):
        key = (round(x, 5), round(s, 5), drop)
        if key not in index:
            index[key] = len(points)
            x0, y0, z0 = top(x, s)
            points.append((x0, y0, z0 - drop))
        return index[key]

    faces = []
    for sign in (-1, 1):
        edges = [0.0] + marks + [lip]
        tip = lambda s: s if s in (0.0, lip) else s + point
        for i in range(len(edges) - 1):
            a, b = edges[i], edges[i + 1]
            faces.append(((at(sign * c, a), at(0, tip(a)), at(0, tip(b)), at(sign * c, b)), "white" if i % 2 else colour))
        faces.append(([at(sign * w, 0), *(at(sign * c, s) for s in edges), at(sign * w, lip)], colour))
        faces.append(((at(sign * c, lip), at(0, lip), at(0, RAMP_LENGTH), at(sign * c, RAMP_LENGTH)), "yellow"))
        faces.append(((at(sign * w, lip), at(sign * c, lip), at(sign * c, RAMP_LENGTH), at(sign * w, RAMP_LENGTH)), "yellow"))
    xs = [-w, -c, 0, c, w]
    rim = [(x, 0) for x in xs] + [(w, lip)] + [(x, RAMP_LENGTH) for x in reversed(xs)] + [(-w, lip)]
    for a, b in zip(rim, rim[1:] + rim[:1]):
        faces.append(((at(*a), at(*b), at(*b, 0.1), at(*a, 0.1)), "white" if a[0] == b[0] else "yellow"))
    faces.append(([at(*p, 0.1) for p in rim], "wood_dark"))
    m.shape(points, faces)

    inner = w - 0.07
    under = lambda s: s / RAMP_LENGTH * h - 0.08
    front = 0.12 / h * RAMP_LENGTH
    side = [(front, -0.04), (2.92, -0.04), (2.92, under(2.92)), (front, under(front))]
    m.shape([(x, s - RAMP_LENGTH, z) for x in (-inner, inner) for s, z in side],
            [((0, 1, 2, 3), "wood"), ((7, 6, 5, 4), "wood"),
             *(((i, i + 4, (i + 1) % 4 + 4, (i + 1) % 4), "wood_dark") for i in range(4))])
    for sign in (-1, 1):
        for s in (1.3, 2.1, 2.84):
            m.beam((sign * inner, s - 3, -0.03), (sign * inner, s - 3, under(s)), 0.06, 0.12, "wood_dark", up=(0, 1, 0))
        rng = random.Random(name + str(sign))
        for y, r in ((-1.5, 0.3), (-0.45, 0.26)):  # snow blown against the sides, low enough to stay under the deck
            r = min(r, (y - r + RAMP_LENGTH) / RAMP_LENGTH * h - 0.1)
            m.hull([(sign * (w - 0.1) + 0.2 * math.cos(a) * rng.uniform(.8, 1), y + 0.5 * math.sin(a), -0.05) for a in [i * math.tau / 7 for i in range(7)]]
                   + [(sign * (w - 0.12) + dx, y + dy, r * rng.uniform(.5, .8)) for dx, dy in ((0.02, -.2), (-.02, .16), (.05, .02))],
                   lambda n: "snow" if n.z > 0.5 else "snow_shade")
    return m.finish(material, (None, None, h), 420, below=0.11)


def rock(material, name, seed, stones, height=0.75):
    """Origin: middle, on the snow. stones: (x, y, radius, height), scaled together to the rules' width. Higher than wide and dark, to stand out from the snow."""
    rng = random.Random(seed)
    m = Model(name)
    for x, y, r, tall in stones:
        points = []
        for level, count, reach in ((-0.05, 9, 0.92), (0.2, 10, 1.0), (0.48, 10, 0.98), (0.75, 9, 0.78), (0.92, 6, 0.52), (1.0, 3, 0.25)):
            turn = rng.uniform(0, math.tau)
            for i in range(count):
                a, k = turn + (i + rng.uniform(-.28, .28)) * math.tau / count, reach * rng.uniform(.88, 1.04)
                points.append((x + r * k * math.cos(a), y + r * k * math.sin(a), tall * (level + (rng.uniform(-.035, .035) if level > 0 else 0))))
        m.hull(points, lambda n: "rock_light" if n.z > .3 else "rock_dark" if n.x + n.y > .5 or n.z < -.1 else "rock", cap=0.1)
    width = 2 * 0.085 * SLOPE
    xs, zs = [v.co.x for v in m.bm.verts], [v.co.z for v in m.bm.verts]
    k, middle = width / (max(xs) - min(xs)), (max(xs) + min(xs)) / 2
    for v in m.bm.verts:
        v.co = Vector(((v.co.x - middle) * k, v.co.y * k, v.co.z * height / max(zs)))
    return m.finish(material, (width, None, height), 420, below=0.06)


def tree(material, name, seed, height, layers, radius):
    """Origin: middle of the trunk, on the snow. The trunk is as wide as what the rules count as a hit, and stays in sight: the branches start above it."""
    rng = random.Random(seed)
    m = Model(name)
    # n points around, in so many teeth; rings between the snow's edge and the tips; belly below 1 rounds the layers out
    n, teeth, rings, belly = 32, 8, 2, 0.75
    trunk, sides = 0.06 * SLOPE, 12
    base = 1.3
    ring = lambda r, z: [(r * math.cos(i * math.tau / sides), r * math.sin(i * math.tau / sides), z) for i in range(sides)]
    foot = base + 0.4
    m.shape(ring(trunk, -0.05) + ring(trunk * .7, foot), [
        (range(sides), "bark"), (range(2 * sides - 1, sides - 1, -1), "bark"),
        *(((i, (i + 1) % sides, (i + 1) % sides + sides, i + sides), "bark") for i in range(sides))])
    step = (height - base) / (layers + 0.55)
    tooth = [0.5 + 0.5 * math.cos(math.tau * i * teeth / n) for i in range(n)]  # 1 at a tip, 0 between two
    for layer in range(layers):
        share = layer / layers
        r, low = radius * (1 - share * 0.72), base + step * layer
        apex = Vector((rng.uniform(-.03, .03), rng.uniform(-.03, .03), height if layer == layers - 1 else low + step * 1.6))
        turn = rng.uniform(0, 1)
        outer = []
        for i in range(n):
            a = (i + turn) * math.tau / n
            k = r * (0.78 + tooth[i] * (rng.uniform(.94, 1.04) - 0.78))
            outer.append(Vector((k * math.cos(a), k * math.sin(a), low - (0.12 * tooth[i] - 0.05) * height / 4)))

        def on(i, t):
            p = apex.lerp(outer[i], t)
            out = t ** belly
            return Vector((apex.x + (outer[i].x - apex.x) * out, apex.y + (outer[i].y - apex.y) * out, p.z))

        reach = 0.72 if layer == layers - 1 else 0.6
        edge = [reach + 0.24 * tooth[i] - 0.12 for i in range(n)]
        points = [apex]
        for k in range(rings + 1):
            points += [on(i, edge[i] + (1 - edge[i]) * k / (rings + 1)) for i in range(n)]
        points += outer + [Vector((0, 0, low + step * 0.25))]
        # The snow lies thick on it: over its edge, then round and up to the top.
        thick, lip = 0.085 * r ** 0.5, len(points)
        away = lambda i, k: Vector((outer[i].x - apex.x, outer[i].y - apex.y, 0)).normalized() * k
        points += [on(i, edge[i] * 1.05) + away(i, thick * 0.8) + Vector((0, 0, thick * 0.35)) for i in range(n)]
        points += [on(i, edge[i] * 0.8) + away(i, thick * 0.75) + Vector((0, 0, thick)) for i in range(n)]
        points[0] = apex + Vector((0, 0, thick * (0.6 if layer < layers - 1 else 0)))
        at = lambda k, i: 1 + k * n + i % n
        faces = []
        for i in range(n):
            a, b = lip + i, lip + (i + 1) % n
            faces += [((at(0, i), at(0, i + 1), b, a), "snow"), ((a, b, b + n, a + n), "snow"), ((a + n, b + n, 0), "snow")]
            for k in range(rings + 1):
                faces.append(((at(k, i), at(k + 1, i), at(k + 1, i + 1), at(k, i + 1)), "pine_light" if k == rings else "pine"))
            faces.append(((at(rings + 1, i), len(points) - 1, at(rings + 1, i + 1)), "pine_dark"))
        m.shape(points, faces)
    return m.finish(material, (None, None, height), 1700, below=0.06, smooth=50)


RAIL_WIDTH, RAIL_THICK = 2 * 0.07 * SLOPE, 0.12


def rail_beam(material):
    """One metre long, origin at its front end with the top at 0.12. Stretched along Y in the game, so nothing on it runs across."""
    m, h, e = Model("rail_beam"), RAIL_WIDTH / 2, 0.07
    xs = [-h, -h + e, h - e, h]
    points = [(x, y, z) for y in (0, 1) for z in (0, RAIL_THICK) for x in xs]
    p = lambda y, z, x: y * 8 + z * 4 + x
    faces = [((p(0, 1, i), p(0, 1, i + 1), p(1, 1, i + 1), p(1, 1, i)), "violet" if i == 1 else "yellow") for i in range(3)]
    faces += [((p(0, 0, i), p(1, 0, i), p(1, 0, i + 1), p(0, 0, i + 1)), "metal") for i in range(3)]
    faces += [((p(0, 0, i), p(0, 0, i + 1), p(0, 1, i + 1), p(0, 1, i)), "metal") for i in range(3)]
    faces += [((p(1, 0, i + 1), p(1, 0, i), p(1, 1, i), p(1, 1, i + 1)), "metal") for i in range(3)]
    faces += [((p(0, 0, i), p(1, 0, i), p(1, 1, i), p(0, 1, i)), "yellow") for i in (0, 3)]
    m.shape(points, faces)
    return m.finish(material, (RAIL_WIDTH, 1, RAIL_THICK), 40)


def rail_post(material):
    """One metre tall, stretched in height in the game."""
    m = Model("rail_post")
    for sign in (-1, 1):
        m.beam((sign * 0.17, 0, 0), (sign * 0.17, 0, 1), 0.08, 0.08, "metal", up=(0, 1, 0))
    return m.finish(material, (None, None, 1), 40)


def rail_nose(material):
    """The way up onto the front end, 0.2 m above the snow. Origin at the rail's front end; it reaches 0.5 m before it."""
    m, h = Model("rail_nose"), RAIL_WIDTH / 2
    m.shape([(x, y, z) for x in (-h, h) for y, z in ((-0.5, -0.03), (-0.25, -0.03), (0, -0.03), (0, 0.2), (-0.25, 0.085))], [
        ((0, 1, 2, 3, 4), "yellow"), ((9, 8, 7, 6, 5), "yellow"), ((0, 4, 9, 5), "violet"), ((4, 3, 8, 9), "yellow"),
        ((0, 5, 6, 1), "metal"), ((1, 6, 7, 2), "metal"), ((2, 7, 8, 3), "metal")])
    return m.finish(material, (RAIL_WIDTH, 0.5, 0.2), 20, below=0.03)


def coin(material):
    """Origin: its middle. The face looks up the track, toward the rider."""
    m, sides, r = Model("coin"), 16, 0.085 * SLOPE
    # From the middle of one face over the rim to the middle of the other: (radius, y, colour of the ring that ends here)
    front = [(0.62, -0.03, "gold_dark"), (0.78, -0.075, "gold_dark"), (0.94, -0.075, "yellow")]
    rings = front + [(1.0, -0.045, "yellow"), (1.0, 0.045, "gold_dark")] + [(k, -y, None) for k, y, _ in reversed(front)]
    colours = [c for _, _, c in rings[1:5]] + ["yellow", "yellow", "gold_dark"]
    ring = lambda k, y: [(r * k * math.sin(i * math.tau / sides), y, r * k * math.cos(i * math.tau / sides)) for i in range(sides)]
    at = lambda k, i: k * sides + i % sides
    m.shape([p for k, y, _ in rings for p in ring(k, y)],
            [((at(k, i), at(k, i + 1), at(k + 1, i + 1), at(k + 1, i)), colours[k]) for k in range(len(rings) - 1) for i in range(sides)]
            + [(range(sides), "gold_dark"), (range(at(len(rings) - 1, 0), at(len(rings) - 1, 0) + sides), "gold_dark")])
    s = r * 0.36  # a diamond on both faces
    m.shape([(0, 0, s * 1.25), (s, 0, 0), (0, 0, -s * 1.25), (-s, 0, 0), (0, -0.085, 0), (0, 0.085, 0)],
            [((i, (i + 1) % 4, tip), "yellow") for i in range(4) for tip in (4, 5)])
    return m.finish(material, (2 * r, None, r), 300, below=r)


def bit(material):
    """What flies when something is hit or snow is thrown up: a lump of 20 sides, one metre across. The game makes it small and gives it its colour. Origin: its middle."""
    m, g = Model("bit"), (1 + math.sqrt(5)) / 2
    corners = [(-1, g, 0), (1, g, 0), (-1, -g, 0), (1, -g, 0), (0, -1, g), (0, 1, g), (0, -1, -g), (0, 1, -g), (g, 0, -1), (g, 0, 1), (-g, 0, -1), (-g, 0, 1)]
    r = 0.5 / math.hypot(1, g)
    m.shape([(x * r, y * r, z * r) for x, y, z in corners],
            [(side, "white") for side in [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
                                          (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]])
    return m.finish(material, (None, None, None), 20, below=0.5)


def barrier(material):
    """One metre of it; the game puts as many side by side as the rules' width needs, each stretched a little. Origin: middle, on the snow."""
    m, low, high, y = Model("barrier"), 0.28, 1.0, 0.07
    lean = 0.25  # the stripes: red, white, red and so on in the next piece
    cut = lambda x, z: (x - lean / 2 + lean * (z - low) / (high - low))
    xs = lambda z: [-0.5, cut(-0.25, z), cut(0.25, z), 0.5]
    points = [(x, side, z) for side in (-y, y) for z in (low, high) for x in xs(z)]
    p = lambda side, z, x: side * 8 + z * 4 + x
    stripe = ("white", "red", "white")
    faces = [((p(s, 0, i), p(s, 0, i + 1), p(s, 1, i + 1), p(s, 1, i)), stripe[i]) for s in (0, 1) for i in range(3)]
    faces += [((p(0, z, i), p(0, z, i + 1), p(1, z, i + 1), p(1, z, i)), stripe[i]) for z in (0, 1) for i in range(3)]
    faces += [((p(0, 0, x), p(1, 0, x), p(1, 1, x), p(0, 1, x)), "white") for x in (0, 3)]
    m.shape(points, faces)
    m.beam((0, y + 0.05, -0.05), (0, y + 0.05, 0.85), 0.12, 0.1, "wood_dark", up=(0, 1, 0))
    m.beam((0, -0.2, 0.04), (0, 0.2, 0.04), 0.14, 0.12, "wood_dark")
    return m.finish(material, (1, 0.4, 1), 80, below=0.05)


def finish_gate(material):
    """Origin: middle of the finish line, on the snow. The posts stand just outside the slope."""
    m, square, top, post = Model("finish_gate"), 0.5, 5.0, 0.3

    def chequer(corner, u, v, back, columns, rows):
        """A thin board: squares on the front from the corner along u and v, plain on the other sides."""
        corner, u, v, back = Vector(corner), Vector(u), Vector(v), Vector(back)
        points = [corner + u * i + v * j for j in range(rows + 1) for i in range(columns + 1)]
        at = lambda i, j: j * (columns + 1) + i
        faces = [((at(i, j), at(i + 1, j), at(i + 1, j + 1), at(i, j + 1)), "black" if (i + j) % 2 else "white") for j in range(rows) for i in range(columns)]
        n = len(points)
        points += [corner + u * i + v * j + back for i, j in ((0, 0), (columns, 0), (columns, rows), (0, rows))]
        rims = [[at(i, 0) for i in range(columns + 1)], [at(columns, j) for j in range(rows + 1)],
                [at(i, rows) for i in range(columns, -1, -1)], [at(0, j) for j in range(rows, -1, -1)]]
        faces += [([*rim, n + (k + 1) % 4, n + k], "white") for k, rim in enumerate(rims)]
        m.shape(points, faces + [((n, n + 1, n + 2, n + 3), "white")])

    wide = int(2 * SLOPE / square)
    chequer((-SLOPE, -1, 0.03), (square, 0, 0), (0, square, 0), (0, 0, -0.06), wide, 4)
    chequer((-SLOPE, -0.06, top - 1), (square, 0, 0), (0, 0, square), (0, 0.12, 0), wide, 2)
    for z in (top - 1.07, top + 0.07):
        m.beam((-SLOPE, 0, z), (SLOPE, 0, z), 0.2, 0.14, "orange")
    for sign in (-1, 1):
        x = sign * (SLOPE + post / 2)
        for low, high, colour in ((-0.1, 1.3, "orange"), (1.3, 2.6, "white"), (2.6, top + 0.3, "orange")):
            m.beam((x, 0, low), (x, 0, high), post, post, colour, up=(0, 1, 0))
        pile = x + sign * 0.28  # it stays off the slope too
        m.hull([(pile + 0.42 * math.cos(a), 0.5 * math.sin(a), -0.05) for a in [i * math.tau / 8 for i in range(8)]]
               + [(pile + 0.24 * math.cos(a), 0.26 * math.sin(a), 0.3) for a in [i * math.tau / 5 for i in range(5)]],
               lambda n: "snow" if n.z > 0.5 else "snow_shade")
    return m.finish(material, (None, 2, top + 0.3), 500, below=0.1)


def pole(material):
    """Marks the edge, stuck in the snow bank. Origin: on the snow."""
    m, sides, r = Model("pole"), 8, 0.05
    levels = [(-0.3, "orange"), (1.0, "white"), (1.15, "orange"), (1.4, None)]
    points = [(r * math.cos(i * math.tau / sides), r * math.sin(i * math.tau / sides), z) for z, _ in levels for i in range(sides)]
    faces = [((k * sides + i, k * sides + (i + 1) % sides, (k + 1) * sides + (i + 1) % sides, (k + 1) * sides + i), levels[k][1])
             for k in range(len(levels) - 1) for i in range(sides)]
    m.shape(points, faces + [(range(sides - 1, -1, -1), "orange"), (range(3 * sides, 4 * sides), "orange")])
    return m.finish(material, (None, None, 1.4), 64, below=0.3, smooth=50)


def snowboard(material):
    """Reaches as far as TrackView.BoardNose to both sides, where the game lays it on a ramp. Both ends are bent up. Origin: under its middle, on the snow.
    The two bindings are where the feet go."""
    m, half, steps = Model("snowboard"), 0.75, 10
    # From tail to nose: how far along, half the width, how high the end is bent up.
    rows = []
    for i in range(-steps, steps + 1):
        y = half * math.sin(i / steps * math.pi / 2)  # closer together at the ends, where it is round
        end = max(0, (abs(y) - 0.5) / 0.25)
        rows.append((y, (0.15 + 0.03 * min(1, abs(y) / 0.5) ** 2) * math.sqrt(max(0.06, 1 - end ** 2.5)), 0.1 * end ** 2))
    points = [(side * w, y, lift + z) for y, w, lift in rows for side, z in ((-1, 0), (1, 0), (1, 0.05), (-1, 0.05))]
    faces = [((0, 1, 2, 3), "yellow"), (tuple(range(len(points) - 4, len(points))), "yellow")]
    for k in range(len(rows) - 1):
        a, b = 4 * k, 4 * k + 4
        middle = abs(rows[k][0] + rows[k + 1][0]) / 2
        top = "orange" if middle > 0.5 else "violet"
        faces += [((a, a + 1, b + 1, b), "yellow"), ((a + 1, a + 2, b + 2, b + 1), "yellow"),
                  ((a + 2, a + 3, b + 3, b + 2), top), ((a + 3, a, b, b + 3), "yellow")]
    m.shape(points, faces)
    for y in (-BINDING, BINDING):
        m.beam((-0.13, y, 0.06), (0.13, y, 0.06), 0.15, 0.03, "black")
        m.beam((-0.13, y, 0.12), (-0.09, y, 0.12), 0.15, 0.12, "black")  # behind the heel
    return m.finish(material, (None, 1.5, None), 250, smooth=40)


def build_all():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    material = palette_material()
    return {o.name: o for o in [
        ramp(material, "ramp_small", 0.9, 0.20, "teal"),
        ramp(material, "ramp_medium", 1.4, 0.19, "orange"),
        ramp(material, "ramp_large", 2.4, 0.15, "red"),
        rock(material, "rock_a", 3, [(0, 0, .5, .8)]),
        rock(material, "rock_b", 11, [(-.14, 0, .42, .85), (.36, -.1, .26, .42)]),
        rock(material, "rock_c", 5, [(.12, 0, .42, .62), (-.3, .1, .3, .9)]),
        tree(material, "tree_a", 1, 4.3, 4, 0.85),
        tree(material, "tree_b", 2, 3.8, 3, 0.9),
        tree(material, "tree_c", 3, 4.7, 4, 0.75),
        rail_beam(material), rail_post(material), rail_nose(material),
        coin(material), bit(material), barrier(material), finish_gate(material),
        pole(material), snowboard(material),
    ]}


def steady_files():
    """The exporter writes the time into each file; a fixed one keeps an unchanged model an unchanged file for git."""
    from io_scene_fbx import export_fbx_bin
    export_fbx_bin.fbx_header_elements = functools.partial(export_fbx_bin.fbx_header_elements, time=datetime.datetime(2026, 1, 1))


def export(obj):
    """Unity reads Y as up and Z as down the track. With these settings a model comes in at scale 1 and without a rotation,
    but facing back: Unity takes a file's front for -Z. So it is turned around for the export."""
    around = Matrix.Diagonal((-1, -1, 1, 1))
    obj.data.transform(around)
    bpy.context.scene.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, obj.name + ".fbx"), use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, bake_anim=False, add_leaf_bones=False)
    bpy.context.scene.collection.objects.unlink(obj)
    obj.data.transform(around)


if __name__ == "__main__":
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    os.makedirs(OUT, exist_ok=True)
    props = build_all()
    steady_files()
    for prop in props.values():
        export(prop)
    import preview
    preview.render(props, OUT)
