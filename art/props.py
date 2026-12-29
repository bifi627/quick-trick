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
from mathutils.geometry import delaunay_2d_cdt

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
    "teal_dark": "#14a19d", "teal_light": "#3cc7bf", "orange_dark": "#ee6f18", "orange_light": "#ff9a4a", "red_dark": "#d42c45", "red_light": "#f45a68",
    "raw": "#b9814f", "raw_dark": "#a8713f", "raw_light": "#c99360", "log": "#8a5a38", "log_dark": "#64402a", "sawn": "#e0b480", "cream": "#fff1d6", "nail": "#39322f",
    "pink": "#ee2e78", "pink_dark": "#bf1f62",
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

    def plank(self, outline, paint, thick, colour, side, place):
        """A flat board. outline: its corners (u, v), counterclockwise. paint: (corners, colour) on its front, later ones over earlier ones, cut off at its edges.
        place(u, v, drop) is the point in the model, drop metres behind the front. The paint is part of the front, not a layer over it, so nothing can flicker."""
        corners, areas = [], []
        for area in [outline] + [p for p, _ in paint]:
            if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(area, area[1:] + area[:1])) < 0:
                area = area[::-1]
            areas.append(range(len(corners), len(corners) + len(area)))
            corners += [Vector(p) for p in area]
        flat, _, parts, _, _, inside = delaunay_2d_cdt(corners, [], areas, 1, 1e-3)
        colours = [colour] + [c for _, c in paint]
        parts = [(list(part), colours[max(of)]) for part, of in zip(parts, inside) if 0 in of]
        edges = [e for part, _ in parts for e in zip(part, part[1:] + part[:1])]
        after = dict(e for e in edges if e[::-1] not in set(edges))  # the rim, corner by corner
        rim = [next(iter(after))]
        while after[rim[-1]] != rim[0]:
            rim.append(after[rim[-1]])
        used = sorted({i for part, _ in parts for i in part})
        top, back = {i: k for k, i in enumerate(used)}, {i: len(used) + k for k, i in enumerate(rim)}
        self.shape([place(*flat[i], 0) for i in used] + [place(*flat[i], thick) for i in rim],
                   [([top[i] for i in part], c) for part, c in parts] + [([back[i] for i in reversed(rim)], side)]
                   + [((top[b], top[a], back[a], back[b]), side) for a, b in after.items()])

    def log(self, a, b, r, sides=9):
        """A trunk with its bark, sawn off at both ends."""
        a, b = Vector(a), Vector(b)
        along = (b - a).normalized()
        across = along.cross(Vector((0, 1, 0))).normalized()
        up = along.cross(across)
        ring = [(across * math.cos(i * math.tau / sides) + up * math.sin(i * math.tau / sides)) * r for i in range(sides)]
        self.shape([a + p for p in ring] + [b + p for p in ring], [(range(sides - 1, -1, -1), "sawn"), (range(sides, 2 * sides), "sawn"),
            *(((i, (i + 1) % sides, (i + 1) % sides + sides, i + sides), "log" if i % 2 else "log_dark") for i in range(sides))])

    def lump(self, x, y, z, wide, long, high, seed):
        """Snow that lies on something: at most so far to both sides, along the track and up from z."""
        rng = random.Random(seed)
        ring = lambda n, k: [(x + wide * k * math.cos(a) * rng.uniform(.85, 1), y + long * k * math.sin(a) * rng.uniform(.85, 1)) for a in [i * math.tau / n for i in range(n)]]
        self.hull([(*p, z) for p in ring(9, 1)] + [(*p, z + high * rng.uniform(.75, 1)) for p in ring(6, 0.6)], lambda n: "snow" if n.z > 0.4 else "snow_shade")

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


def square(x, y, half):
    return [(x - half, y - half), (x + half, y - half), (x + half, y + half), (x - half, y + half)]


def ramp(material, name, air, half, colour):
    """Planks on a wooden frame, painted afterwards. Origin: on the snow under the lip, where the rules launch the rider.
    No plank is higher than the straight top the board rides on (GameConfig.RampTop); the last one reaches it."""
    m, rng = Model(name), random.Random(name)
    w, h, c = half * SLOPE, RAMP_RISE * air, half * SLOPE * SWEET
    paints = (colour, colour + "_dark", colour + "_light")
    marks = [(0.35, 0.65), (1.05, 1.35), (1.75, 2.05), (2.35, 2.6)]
    arrows = [([(0, a + 0.17), (sign * c, a), (sign * c, b), (0, b + 0.17)], "white") for a, b in marks for sign in (-1, 1)]
    cuts = [0.0]
    last = RAMP_LENGTH - 0.17  # the yellow plank starts behind the tip of the last arrow
    while last - cuts[-1] > 0.6:
        cuts.append(cuts[-1] + rng.uniform(0.24, 0.36))
    cuts += [(cuts[-1] + last) / 2, last, RAMP_LENGTH]
    for a, b in zip(cuts, cuts[1:]):
        lip = b == RAMP_LENGTH
        a, b = a + rng.uniform(0.01, 0.022), b if lip else b - rng.uniform(0.01, 0.022)
        low = 0 if lip else rng.uniform(0, 0.022)
        skew = 0 if lip else rng.uniform(-0.02, 0.02)
        left, right = -w - rng.uniform(-0.04, 0.04), w + rng.uniform(-0.04, 0.04)
        edge = lambda x: skew * x / w  # how far the plank is turned out of line there
        raw = rng.choice(("raw", "raw_dark", "raw_light"))
        bare = lambda: rng.uniform(0.02, 0.08)  # the brush did not reach the ends
        l, r = left + bare(), right - bare()
        paint = [([(l, a - 1), (r, a - 1), (r, b + 1), (l, b + 1)], "yellow" if lip else rng.choice(paints))]
        for _ in range(0 if lip else rng.choice((1, 2, 2))):  # paint that has come off, never at the arrows: they show the sweet spot
            wide = rng.uniform(0.1, 0.24)
            x = rng.choice((-1, 1)) * rng.uniform(c + 0.03 + wide / 2, w - 0.02 - wide / 2)
            start, inward = rng.choice(((a, 1), (b, -1)))
            start += edge(x) - inward * 0.02
            paint.append(([(x - wide / 2, start), (x + wide / 2, start), (x + wide * .3, start + inward * 0.07), (x - wide * .15, start + inward * rng.uniform(.08, .12))], raw))
        nails = [(square(x, (a + b) / 2, 0.02), "nail") for x in (left + 0.09, right - 0.09)]
        m.plank([(left, a + edge(left)), (right, a + edge(right)), (right, b + edge(right)), (left, b + edge(left))],
                paint + ([] if lip else arrows) + nails, 0.075, raw, "wood_dark",
                lambda x, s, drop: (x, s - RAMP_LENGTH, s / RAMP_LENGTH * h - low - drop))

    inner = w - 0.09
    under = lambda s: s / RAMP_LENGTH * h - 0.09
    for sign in (-1, 1):
        x, out = sign * inner, sign * (inner + 0.06)
        m.beam((x, 0.2 - RAMP_LENGTH, under(0.2) - 0.02), (x, -0.05, under(2.95) - 0.05), 0.09, 0.1, "wood_dark")
        for s in (1.5, 2.86):
            m.log((x, s - RAMP_LENGTH, -0.05), (x, s - RAMP_LENGTH, under(s)), 0.07, 7)
        m.beam((out, 1.45 - RAMP_LENGTH, under(1.5) * 0.5), (out, -0.05, under(1.5) * 0.5), 0.035, 0.11, "raw_light")
        if h > 0.9:
            m.beam((out, 1.5 - RAMP_LENGTH, 0.06), (out, 2.86 - RAMP_LENGTH, under(2.86) - 0.12), 0.035, 0.12, "raw")
        for i, (y, long, high) in enumerate(((-1.9, 0.5, 0.16), (-0.55, 0.45, 0.2))):  # snow blown against the legs, low enough to stay under the deck
            m.lump(sign * (w - 0.12), y, -0.04, 0.2, long, min(high, h * 0.25), f"{name}{sign}{i}")
    m.beam((-inner, -0.16, 0.12), (inner, -0.16, 0.12), 0.06, 0.12, "raw_dark")
    return m.finish(material, (None, None, h), 1300, below=0.12)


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
RAIL_FLAT = math.asin(0.45)  # where the log is sawn off, as an angle above its middle
RAIL_DEPTH = RAIL_WIDTH / 2 * (1 + math.sin(RAIL_FLAT))


def half_log(m, front, back, strip):
    """A log along the track, sawn flat on top, with a strip along it. front and back: (y, height of the flat top)."""
    r, turn = RAIL_WIDTH / 2, RAIL_FLAT
    angles = [math.pi - turn, *(math.pi * (1 + k / 4) for k in range(5)), math.tau + turn]
    ring = [(r * math.cos(a), r * math.sin(a) - r * math.sin(turn)) for a in angles]
    edge = r * math.cos(turn) * 0.62
    ring += [(edge, 0), (-edge, 0)]
    n = len(ring)
    colours = ["log", "log_dark"] * 3 + ["sawn", strip, "sawn"]
    m.shape([(x, y, top + z) for y, top in (front, back) for x, z in ring],
            [(range(n), "sawn"), (range(2 * n - 1, n - 1, -1), "sawn"), *(((i, (i + 1) % n, (i + 1) % n + n, i + n), colours[i]) for i in range(n))])


def rail_beam(material):
    """One metre long, origin at its front end with the top at 0.12. Stretched along Y in the game, so nothing on it runs across."""
    m = Model("rail_beam")
    half_log(m, (0, RAIL_THICK), (1, RAIL_THICK), "violet")
    return m.finish(material, (RAIL_WIDTH, 1, RAIL_THICK), 40, below=RAIL_DEPTH - RAIL_THICK)


def rail_post(material):
    """A pair of posts that hold the log between them. One metre tall, stretched in height in the game."""
    m, x = Model("rail_post"), RAIL_WIDTH / 2 + 0.01  # close to the log: the rules let the board pass right beside it
    for sign in (-1, 1):
        m.log((sign * x, 0, 0), (sign * x, 0, 1), 0.05, 7)
    m.beam((-x - 0.06, -0.06, 0.5), (x + 0.06, -0.06, 0.5), 0.05, 0.11, "raw_dark")
    return m.finish(material, (None, None, 1), 64)


def rail_nose(material):
    """The way up onto the front end, 0.2 m above the snow. Origin at the rail's front end; it reaches 0.5 m before it."""
    m = Model("rail_nose")
    half_log(m, (-0.5, -0.03), (0, 0.2), "sawn")
    return m.finish(material, (RAIL_WIDTH, 0.5, 0.2), 40, below=RAIL_DEPTH + 0.03)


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
    """One metre of it; the game puts as many side by side as the rules' width needs, each stretched a little and every other one mirrored,
    so the slanted boards meet. Origin: middle, on the snow."""
    m, rng, front = Model("barrier"), random.Random(3), -0.17
    for low, high, tilt, red in ((0.24, 0.53, 0.012, "red_dark"), (0.63, 0.91, -0.014, "red")):
        lean = 0.05
        chip = lambda x, wide, up: ([(x - wide / 2, low - 0.03), (x + wide / 2, low - 0.03), (x + wide * .3, low + up * .7), (x - wide * .2, low + up)], "raw")
        m.plank([(-0.5, low + tilt), (0.5, low - tilt), (0.5, high - tilt), (-0.5, high + tilt)],
                [([(-0.25 - lean, low - 1e-3 - 0.05), (0.25 - lean, low - 0.05), (0.25 + lean, high + 0.05), (-0.25 + lean, high + 0.05)], red),
                 chip(rng.uniform(-0.4, -0.2), 0.26, 0.07), chip(rng.uniform(0.2, 0.36), 0.18, 0.05), (square(0, (low + high) / 2, 0.026), "nail")],
                0.06, "cream", "wood_dark", lambda x, z, drop: (x, front + drop, z))
    m.log((0, front + 0.15, -0.05), (0.015, front + 0.15, 0.935), 0.09, 8)
    m.beam((0, -0.2, 0.02), (0, 0.2, 0.02), 0.14, 0.12, "log_dark")  # the foot: TrackView counts on 0.2 m to the front
    m.lump(0.015, front + 0.15, 0.911, 0.12, 0.12, 0.09, "cap")
    m.lump(0.27, front + 0.03, 0.88, 0.2, 0.055, 0.07, "board")
    m.lump(0, 0, -0.03, 0.32, 0.19, 0.16, "foot")
    return m.finish(material, (1, 0.4, 1), 260, below=0.06)


def finish_gate(material):
    """Origin: middle of the finish line, on the snow. The posts stand just outside the slope."""
    m, square_, post, beam = Model("finish_gate"), 0.5, 0.17, 5.0

    def chequer(x, v, columns, first):
        return [([(x + i * square_, v), (x + (i + 1) * square_, v), (x + (i + 1) * square_, v + square_), (x + i * square_, v + square_)], "black")
                for i in range(columns) if (i + first) % 2]

    m.plank([(-SLOPE, -1), (SLOPE, -1), (SLOPE, 1), (-SLOPE, 1)], [s for row in range(4) for s in chequer(-SLOPE, -1 + row * square_, int(2 * SLOPE / square_), row)],
            0.06, "white", "white", lambda x, y, drop: (x, y, 0.03 - drop))
    for row, (low, slant) in enumerate(((3.72, 0.015), (4.26, -0.02))):
        ends = [(-3.32, low + slant), (3.36, low - slant), (3.32, low + square_ - slant), (-3.35, low + square_ + slant)]
        m.plank(ends, chequer(-3.25, low, 13, row) + [(square(x, low + square_ / 2, 0.035), "nail") for x in (-2.55, 2.55)],
                0.08, "cream", "wood_dark", lambda x, z, drop: (x, drop - 0.16, z))
    for sign in (-1, 1):
        x = sign * (SLOPE + post + 0.01)
        m.log((x, 0, -0.08), (x, 0, 5.2), post)
        m.lump(x, 0, 5.165, 0.2, 0.2, 0.14, f"top{sign}")
        m.lump(x + sign * 0.3, 0, -0.04, 0.42, 0.5, 0.32, f"foot{sign}")  # it stays off the slope too
        m.beam((sign * 2.55, -0.04, 3.85), (sign * 2.55, -0.04, beam), 0.09, 0.06, "log_dark", up=(0, 1, 0))
    m.log((-SLOPE - 0.7, -0.05, beam - 0.02), (SLOPE + 0.7, -0.05, beam + 0.02), 0.13)
    m.lump(-1.6, -0.05, beam + 0.09, 1.9, 0.12, 0.1, "beam1")
    m.lump(2.4, -0.05, beam + 0.1, 1.2, 0.12, 0.09, "beam2")
    return m.finish(material, (None, 2, 5.3), 900, below=0.1)


def pole(material):
    """A stake with a painted tip and snow on it; marks the edge, stuck in the snow bank. Origin: on the snow."""
    m, sides = Model("pole"), 6
    levels = [(-0.3, 0.055, "raw"), (1.02, 0.055, "orange"), (1.34, 0.055, "snow"), (1.4, 0.035, None)]
    points = [(r * math.cos(i * math.tau / sides), r * math.sin(i * math.tau / sides), z) for z, r, _ in levels for i in range(sides)]
    faces = [((k * sides + i, k * sides + (i + 1) % sides, (k + 1) * sides + (i + 1) % sides, (k + 1) * sides + i), levels[k][2])
             for k in range(len(levels) - 1) for i in range(sides)]
    m.shape(points, faces + [(range(sides - 1, -1, -1), "raw"), (range(3 * sides, 4 * sides), "snow")])
    return m.finish(material, (None, None, 1.4), 64, below=0.3)


def snowboard(material, name="snowboard", edge="yellow", ends="orange", band="violet", middle="violet", sign=None):
    """Reaches as far as TrackView.BoardNose to both sides, where the game lays it on a ramp. Both ends are bent up. Origin: under its middle, on the snow.
    The two bindings are where the feet go. art/outfits.py builds it, because it is painted with the clothes.
    band is the stripe between the middle and the ends. sign is the colour of a triangle on both ends and under the board; it points to the nose."""
    m, half, steps = Model(name), 0.75, 10
    # From tail to nose: how far along, half the width, how high the end is bent up.
    rows = []
    for i in range(-steps, steps + 1):
        y = half * math.sin(i / steps * math.pi / 2)  # closer together at the ends, where it is round
        end = max(0, (abs(y) - 0.5) / 0.25)
        rows.append((y, (0.15 + 0.03 * min(1, abs(y) / 0.5) ** 2) * math.sqrt(max(0.06, 1 - end ** 2.5)), 0.1 * end ** 2))
    points = [(side * w, y, lift + z) for y, w, lift in rows for side, z in ((-1, 0), (1, 0), (1, 0.05), (-1, 0.05))]
    faces = [((0, 1, 2, 3), edge), (tuple(range(len(points) - 4, len(points))), edge)]
    for k in range(len(rows) - 1):
        a, b = 4 * k, 4 * k + 4
        far = abs(rows[k][0] + rows[k + 1][0]) / 2
        top = ends if far > 0.5 else band if far > 0.45 else middle
        faces += [((a, a + 1, b + 1, b), edge), ((a + 1, a + 2, b + 2, b + 1), edge),
                  ((a + 2, a + 3, b + 3, b + 2), top), ((a + 3, a, b, b + 3), edge)]
    m.shape(points, faces)
    corners = [Vector((math.sin(i * math.tau / 3), math.cos(i * math.tau / 3))) for i in range(3)]
    path = [corners[i // 2].lerp(corners[(i // 2 + 1) % 3], i % 2 / 2) for i in range(6)]  # with a point in each side's middle, so that it follows the bend
    for y, size, low, high in ((-0.635, 0.088, 0.045, 0.056), (0.6, 0.088, 0.045, 0.056), (0, 0.145, -0.005, 0.005)) if sign else ():
        flat = [p * size * k + Vector((0, y)) for k in (1, 0.58) for p in path]
        bend = lambda y: 0.1 * max(0, (abs(y) - 0.5) / 0.25) ** 2
        m.shape([(p.x, p.y, bend(p.y) + z) for z in (low, high) for p in flat],
                [((s + i, s + (i + 1) % 6, t + (i + 1) % 6, t + i), sign) for s, t in ((0, 6), (6, 18), (18, 12), (12, 0)) for i in range(6)])
    for y in (-BINDING, BINDING):
        m.beam((-0.13, y, 0.06), (0.13, y, 0.06), 0.15, 0.03, "black")
        m.beam((-0.13, y, 0.12), (-0.09, y, 0.12), 0.15, 0.12, "black")  # behind the heel
    return m.finish(material, (None, 1.5, None), 400 if sign else 250, below=0.005 if sign else 0, smooth=40)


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
        pole(material),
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
