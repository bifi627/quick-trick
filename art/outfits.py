"""Builds the riders: two bodies and their clothes, one FBX file each, and the snowboards. art/paint.py paints them. Run it through art/build.sh.

The bodies are Kenney's (art/kenney, CC0). They share one skeleton and nearly the same measurements, so a piece of clothing fits both.
A file's name starts with its slot: jacket_shell goes into "jacket", and hides the part of the body that has that name (Outfit.cs).

Units and axes are those of the Kenney bodies: about 3.1 units tall (the game shows them at 0.55), the face looks to -Y, the left arm goes to +X.
A surface is a function (u, v) -> point. Clothes are lofted along surfaces, and details (pockets, zips, bands) are patches that lie on them.
"""
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # Blender does not look beside the script
import props
from paint import bake, check_cells, crease
from props import NAMES, OUT, Model, steady_files

SHOULDER, ELBOW, WRIST = Vector((0.251, -0.03, 2.315)), Vector((0.764, -0.02, 2.27)), Vector((1.125, -0.055, 2.225))
SPINE = [("Hips", 1.52), ("Spine", 1.83), ("Chest", 2.06), ("UpperChest", 2.28)]
FRONT, LEFT, BACK = 0.0, math.pi / 2, math.pi


def ramp(keys, t):
    """Smooth curve through (position, value) keys; a value may be a tuple."""
    for (a, x), (b, y) in zip(keys, keys[1:]):
        if t <= b:
            break
    k = max(0, min(1, (t - a) / (b - a)))
    k = k * k * (3 - 2 * k)
    return tuple(p + (q - p) * k for p, q in zip(x, y)) if isinstance(x, tuple) else x + (y - x) * k


class Clothes(Model):
    def __init__(self, name):
        super().__init__(name)
        self.weights = self.bm.verts.layers.deform.verify()
        self.bones = []

    def add(self, points, faces, weigh):
        """Like shape(), with weigh(point) -> {bone: weight}."""
        before = len(self.bm.verts)
        self.shape(points, faces)
        self.bm.verts.ensure_lookup_table()
        for v in self.bm.verts[before:]:
            for bone, w in weigh(v.co).items():
                if w > 0.001:
                    if bone not in self.bones:
                        self.bones.append(bone)
                    v[self.weights][self.bones.index(bone)] = w

    def loft(self, rings, colour, weigh, loop=False):
        """A closed tube through the rings. colour(row, i) names a face's colour. loop joins the last ring to the first instead of closing both ends."""
        n = len(rings[0])
        at = lambda r, i: (r % len(rings)) * n + i % n
        faces = [((at(r, i), at(r, i + 1), at(r + 1, i + 1), at(r + 1, i)), colour(r, i)) for r in range(len(rings) - (0 if loop else 1)) for i in range(n)]
        if not loop:
            faces += [(range(n), colour(0, 0)), (range(at(len(rings) - 1, 0), at(len(rings) - 1, 0) + n), colour(len(rings) - 2, 0))]
        self.add([p for ring in rings for p in ring], faces, weigh)

    def patch(self, surface, us, vs, lift, colour, weigh, inset=0.012, deep=0.03):
        """A raised piece on a surface(u, v, lift) with a bevelled edge. us and vs are the grid lines."""
        nu, nv = len(us), len(vs)
        shrink = lambda s, i: s[i] + (inset if i == 0 else -inset if i == len(s) - 1 else 0) * (1 if s[-1] > s[0] else -1)
        top = [surface(shrink(us, i), shrink(vs, j), lift) for j in range(nv) for i in range(nu)]
        rim = [(i, 0) for i in range(nu)] + [(nu - 1, j) for j in range(1, nv)] + [(i, nv - 1) for i in range(nu - 2, -1, -1)] + [(0, j) for j in range(nv - 2, 0, -1)]
        n, k = nu * nv, len(rim)
        points = top + [surface(us[i], vs[j], lift * 0.55) for i, j in rim] + [surface(us[i], vs[j], -deep) for i, j in rim]
        colour_of = colour if callable(colour) else lambda i, j: colour
        faces = [((j * nu + i, j * nu + i + 1, (j + 1) * nu + i + 1, (j + 1) * nu + i), colour_of(i, j)) for j in range(nv - 1) for i in range(nu - 1)]
        for a in range(k):
            b = (a + 1) % k
            i, j = min(rim[a][0], nu - 2), min(rim[a][1], nv - 2)
            faces.append(((rim[a][1] * nu + rim[a][0], rim[b][1] * nu + rim[b][0], n + b, n + a), colour_of(i, j)))
            faces.append(((n + a, n + b, n + k + b, n + k + a), colour_of(i, j)))
        # The bottom is inside the cloth; a grid of its own keeps the piece closed.
        inner = {}
        for q, key in enumerate(rim):
            inner[key] = n + k + q
        for j in range(1, nv - 1):
            for i in range(1, nu - 1):
                inner[(i, j)] = len(points)
                points.append(surface(us[i], vs[j], -deep))
        faces += [((inner[(i, j)], inner[(i, j + 1)], inner[(i + 1, j + 1)], inner[(i + 1, j)]), colour_of(i, j)) for j in range(nv - 1) for i in range(nu - 1)]
        self.add(points, faces, weigh)

    def finish(self, material, budget, smooth=38):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        problems = []
        if any(not e.is_manifold for e in bm.edges):
            problems.append("has holes or loose edges")
        if any(f.calc_area() < 1e-7 for f in bm.faces):
            problems.append("has faces without area")
        mesh = bpy.data.meshes.new(self.name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(material)
        mesh.shade_smooth()
        mesh.set_sharp_from_angle(angle=math.radians(smooth))
        obj = bpy.data.objects.new(self.name, mesh)
        for bone in self.bones:
            obj.vertex_groups.new(name=bone)
        mesh.calc_loop_triangles()
        tris = len(mesh.loop_triangles)
        if tris > budget:
            problems.append(f"{tris} triangles, budget {budget}")
        print(f"CLOTHES {self.name:14} {tris:4} tris  {'; '.join(problems) or 'ok'}")
        assert not problems, f"{self.name}: {problems}"
        return obj


def torso_weights(p):
    names, z = [n for n, _ in SPINE], p.z
    out = {}
    if z <= SPINE[0][1]:
        out["Hips"] = 1.0
    elif z >= SPINE[-1][1]:
        out["UpperChest"] = 1.0
    else:
        for (a, low), (b, high) in zip(SPINE, SPINE[1:]):
            if low <= z <= high:
                k = (z - low) / (high - low)
                out = {a: 1 - k, b: k}
                break
    leg = max(0, min(1, (1.55 - z) / 0.25)) * 0.9  # the hem gives way to the thighs
    if leg:
        left = max(0, min(1, 0.5 + p.x / 0.3))
        out = {"Hips": 1 - leg, "LeftUpLeg": leg * left, "RightUpLeg": leg * (1 - left)}
    return out


def sleeve_weights(side):
    name = "Left" if side > 0 else "Right"

    def weigh(p):
        k = max(0, min(1, (abs(p.x) - ELBOW.x) / 0.26 + 0.5))
        return {name + "Arm": 1 - k, name + "ForeArm": k}
    return weigh


def torso(profile, square=2.5, centre=-0.07):
    """profile: (height, (half width, how far to the front, how far to the back)). u is the angle from the front to the left, v the height."""
    def at(u, z, lift=0.0):
        half, front, back = ramp(profile, z)
        s, c = math.sin(u), math.cos(u)
        k = 2 / square
        depth, middle = (front + back) / 2, (back - front) / 2 + centre
        n = Vector((s / half, -c / depth, 0)).normalized()
        return Vector((math.copysign(abs(s) ** k, s) * half, middle - math.copysign(abs(c) ** k, c) * depth, z)) + n * lift
    return at


def sleeve(profile, side):
    """profile: (way along the arm, radius); 0 is the shoulder, 1 the elbow, 2 the wrist. u is the angle, 0 is up, a quarter turn is the front."""
    def at(u, t, lift=0.0):
        a, b, k = (SHOULDER, ELBOW, t) if t < 1 else (ELBOW, WRIST, t - 1)
        m, r = a.lerp(b, k), ramp(profile, t) + lift
        return Vector((side * m.x, m.y - math.sin(u) * r, m.z + math.cos(u) * r))
    return at


def ring(surface, n, v, dip=None, turn=0.0):
    us = [(i + turn) * math.tau / n for i in range(n)]
    return [surface(u, v + (dip(u) if dip else 0)) for u in us]


def shoulder_cap(radius, side, n):
    """The round end of a sleeve, inside the torso: a ball around the joint, so the arm can turn without a gap."""
    return [[Vector((side * (SHOULDER.x - radius * math.sin(b)), SHOULDER.y - math.sin(a) * radius * math.cos(b), SHOULDER.z + math.cos(a) * radius * math.cos(b)))
             for a in [i * math.tau / n for i in range(n)]] for b in (1.2, 0.8, 0.4)]


def collar(m, low, front, back, radius, thick, colour, lining, n=16):
    """Stands around the neck, open inside, lower at the chin."""
    def lip(a, r, z):
        return Vector((r * math.sin(a), -0.045 - r * 1.1 * math.cos(a), z))
    angles = [i * math.tau / n for i in range(n)]
    top = lambda a: front + (back - front) * (0.5 - 0.5 * math.cos(a)) ** 0.8
    rings = [[lip(a, radius + 0.05, low) for a in angles],
             [lip(a, radius + 0.02, top(a) - 0.03) for a in angles],
             [lip(a, radius, top(a)) for a in angles],
             [lip(a, radius - thick, top(a) - 0.01) for a in angles],
             [lip(a, radius - thick, low) for a in angles]]
    m.loft(rings, lambda r, i: colour if r < 2 else lining, lambda p: {"UpperChest": 1}, loop=True)


def hood(m, colour, lining, size, drop, trim=None, n=18):
    """Lies open on the back: a thick roll around the neck that grows into a pouch at the back."""
    rings, trims = [], []
    around = 9
    for i in range(n):
        a = i * math.tau / n
        k = max(0, min(1, (0.55 - math.cos(a)) / 1.55))  # 0 at the zip, 1 at the back
        k = k * k * (3 - 2 * k)
        r = 0.2 + 0.09 * k
        middle = Vector((r * 1.05 * math.sin(a), -0.05 - r * 1.05 * math.cos(a), 2.475 + 0.02 * k - drop * 0.45 * k))
        out = Vector((math.sin(a), -math.cos(a), 0))
        wide, tall = 0.05 + (size - 0.05) * k, 0.05 + drop * 0.62 * k
        section = []
        for j in range(around):
            b = j * math.tau / around
            x, z = math.cos(b), math.sin(b)
            sag = 1 + 0.25 * k * (-z if z < 0 else 0)
            section.append(middle + out * wide * x + Vector((0, 0, tall * z * sag)))
        rings.append(section)
        trims.append((a, middle + Vector((0, 0, tall * 0.95)) + out * wide * 0.35, k))
    # The lining shows on the inner upper side.
    m.loft(rings, lambda r, i: lining if 2 <= i <= 3 else colour, lambda p: {"UpperChest": 1}, loop=True)
    if trim:
        count, sides = 22, 5
        fur = []
        for q in range(count):
            f = q * n / count
            i, t = int(f), f - int(f)
            c = trims[i % n][1].lerp(trims[(i + 1) % n][1], t)
            a = q * math.tau / count
            out = Vector((math.sin(a), -math.cos(a), 0))
            r = 0.085 if q % 2 else 0.06
            fur.append([c + out * r * math.cos(b) + Vector((0, 0, r * math.sin(b))) for b in [(j + (q % 2) / 2) * math.tau / sides for j in range(sides)]])
        m.loft(fur, lambda r, i: trim, lambda p: {"UpperChest": 1}, loop=True)


def spread(a, b, n):
    return [a + (b - a) * i / n for i in range(n + 1)]


def shell_jacket(material, main="orange", dark="black", stripe="white", accent="teal", flap="orange"):
    """A roomy snowboard jacket: long, square, with big pockets, a covered zip and a stripe across the chest and the sleeves."""
    m, n = Clothes("jacket_shell"), 20
    body = torso([(1.27, (0.385, 0.32, 0.28)), (1.46, (0.385, 0.325, 0.285)), (1.8, (0.355, 0.32, 0.285)), (2.1, (0.36, 0.31, 0.3)),
                  (2.32, (0.355, 0.27, 0.29)), (2.44, (0.28, 0.2, 0.25)), (2.52, (0.17, 0.12, 0.18))], 2.8)
    v = lambda u: (-0.15 if math.cos(u) > 0 else -0.2) * (1 - abs(math.sin(u)) ** (2 / 2.8))  # the stripes run to a point in the middle, front and back
    rows = [(1.27, 0), (1.3, 0), (1.36, 0), (1.38, 0), (1.58, 0), (1.8, 0), (2.03, 1), (2.07, 1), (2.17, 1), (2.21, 1), (2.33, 0.3), (2.43, 0), (2.52, 0)]
    colours = [dark, dark, main, main, main, main, accent, stripe, accent, dark, dark, dark]
    rings = [ring(body, n, z, (lambda u, k=k: k * v(u)) if k else None) for z, k in rows]
    rings[0] = [Vector((p.x * 0.94, (p.y + 0.07) * 0.94 - 0.07, p.z + 0.01)) for p in rings[0]]
    m.loft(rings, lambda r, i: colours[r], torso_weights)

    # Covered zip with studs.
    zs = [1.285, 1.4, 1.52, 1.68, 1.84, 2.0, 2.14, 2.28, 2.4]
    m.patch(body, [-0.17, 0, 0.17], zs, 0.022, flap, torso_weights, inset=0.02)
    for z in (1.34, 1.64, 1.94, 2.24):
        m.patch(body, [-0.05, 0.05], [z - 0.022, z + 0.022], 0.036, dark, torso_weights, inset=0.01, deep=0.0)
    for s in (-1, 1):
        # Big pocket with a flap, and a pocket on the chest.
        m.patch(body, spread(s * 0.4, s * 1.05, 3), [1.41, 1.53, 1.65], 0.045, main, torso_weights, inset=0.025)
        m.patch(body, spread(s * 0.36, s * 1.09, 3), [1.62, 1.72], 0.066, dark, torso_weights, inset=0.02)
        m.patch(body, [s * 0.68, s * 0.77], [1.595, 1.645], 0.08, accent, torso_weights, inset=0.008)
    m.patch(body, [0.36, 0.6, 0.84], [1.86, 1.885], 0.02, dark, torso_weights, inset=0.006)
    m.patch(body, [0.78, 0.84], [1.79, 1.87], 0.03, accent, torso_weights, inset=0.006)
    # A label on the back.
    m.patch(body, spread(BACK - 0.28, BACK + 0.28, 2), [1.66, 1.76], 0.014, dark, torso_weights)
    m.patch(body, spread(BACK - 0.2, BACK + 0.2, 2), [1.69, 1.73], 0.022, accent, torso_weights)

    for side in (-1, 1):
        k = 12
        arm = sleeve([(0, 0.205), (0.5, 0.19), (1, 0.185), (1.5, 0.18), (1.82, 0.16), (2.06, 0.14)], side)
        weigh = sleeve_weights(side)
        ts = [0, 0.2, 0.5, 0.56, 0.74, 0.8, 0.92, 1.08, 1.3, 1.55, 1.76, 1.8, 2.04]
        cs = [dark, dark, accent, stripe, accent, main, main, main, main, main, dark, dark]
        rings = shoulder_cap(0.205, side, k) + [ring(arm, k, t) for t in ts]
        m.loft(rings, lambda r, i: ([dark] * 3 + cs)[r], weigh)
        m.loft([ring(sleeve([(0, 0.168), (3, 0.168)], side), k, t) for t in (1.8, 1.93)], lambda r, i: dark, weigh)
        m.patch(arm, [-0.5, 0, 0.5], [1.82, 1.92], 0.03, accent, weigh, inset=0.012)
        m.patch(sleeve([(0, 0.186), (3, 0.186)], side), [-0.5, 0, 0.5], [0.95, 1.2, 1.45], 0.014, dark, weigh, inset=0.05)
    collar(m, 2.38, 2.53, 2.64, 0.195, 0.035, dark, accent)
    hood(m, main, dark, 0.135, 0.3)
    return m.finish(material, 3200)


def puffer_jacket(material, main="red", light="white", band="teal", dark="black", lining="yellow"):
    """A short quilted jacket: fat baffles, narrow at the waist, with a light chest and a fluffy hood."""
    m, n = Clothes("jacket_puffer"), 20
    keys = [(1.34, (0.375, 0.28, 0.27)), (1.46, (0.375, 0.3, 0.285)), (1.74, (0.285, 0.275, 0.235)), (2.05, (0.325, 0.305, 0.25)),
            (2.3, (0.335, 0.265, 0.26)), (2.44, (0.27, 0.19, 0.23)), (2.52, (0.17, 0.12, 0.18))]
    body = torso(keys, 2.4)
    puff, seam = 0.055, 0.034  # how far the quilts and the seams between them stand off: close together, or it looks like a stack of tyres
    seams = [1.44, 1.63, 1.81, 1.99, 2.17, 2.34, 2.47]
    quilts = [main, main, band, light, light, main]
    rings, colours = [ring(body, n, 1.33), ring(lambda u, z: body(u, z, 0.02), n, 1.35), ring(lambda u, z: body(u, z, 0.02), n, 1.42)], [dark, dark, dark]
    for q, (a, b) in enumerate(zip(seams, seams[1:])):
        fat = puff if b < 2.4 else 0.02
        rings.append(ring(lambda u, z: body(u, z, seam), n, a))
        for t in (0.2, 0.8):
            rings.append(ring(lambda u, z: body(u, z, fat), n, a + (b - a) * t))
        colours += [quilts[q]] * 3
    rings.append(ring(body, n, 2.51))
    m.loft(rings, lambda r, i: colours[r], torso_weights)

    m.patch(body, [-0.085, 0, 0.085], spread(1.35, 2.42, 10), puff + 0.02, dark, torso_weights, inset=0.012)
    m.patch(body, [-0.05, 0.05], [2.24, 2.33], puff + 0.035, lining, torso_weights, inset=0.01)
    for s in (-1, 1):  # slanted pockets with a bright edge
        slant = lambda u, z, lift, s=s: body(u + s * (z - 1.68) * -0.9, z, lift)
        m.patch(slant, [s * 0.72, s * 0.84], [1.53, 1.68, 1.83], puff + 0.014, dark, torso_weights, inset=0.012)

    for side in (-1, 1):
        k = 12
        arm = sleeve([(0, 0.18), (0.6, 0.165), (1, 0.16), (1.6, 0.15), (2.06, 0.125)], side)
        weigh = sleeve_weights(side)
        seams = [0.0, 0.42, 0.76, 1.1, 1.47, 1.84]
        quilts = [main, light, band, main, main]
        rings, colours = shoulder_cap(0.18, side, k), [main] * 3
        for q, (a, b) in enumerate(zip(seams, seams[1:])):
            rings.append(ring(lambda u, z: arm(u, z, seam), k, a))
            for t in (0.2, 0.8):
                rings.append(ring(lambda u, z: arm(u, z, puff), k, a + (b - a) * t))
            colours += [quilts[q]] * 3
        rings += [ring(lambda u, z: arm(u, z, seam), k, 1.84), ring(lambda u, z: arm(u, z, 0.018), k, 1.87), ring(lambda u, z: arm(u, z, 0.018), k, 2.0), ring(arm, k, 2.03)]
        colours += [dark] * 3
        m.loft(rings, lambda r, i: colours[r], weigh)
    collar(m, 2.38, 2.52, 2.62, 0.19, 0.035, dark, lining)
    hood(m, main, lining, 0.12, 0.26, trim=light)
    return m.finish(material, 3200, smooth=62)


HIP = Vector((0.145, -0.069, 1.45))
KNEE_Z, HEAD_Y = 0.927, -0.08


def lifted(base):
    """A surface(u, v, lift) from a plain one: the lift goes along the normal, measured from the neighbours."""
    def at(u, v, lift=0.0):
        p = base(u, v)
        if not lift:
            return p
        d = 0.01
        n = (base(u + d, v) - base(u - d, v)).cross(base(u, v + d) - base(u, v - d))
        return p + n.normalized() * lift
    return at


def leg(profile, side):
    """profile: (height, (middle x, middle y, half width, half depth)). u is the angle from the front to the outside."""
    def at(u, z, lift=0.0):
        x, y, a, b = ramp(profile, z)
        return Vector((side * (x + math.sin(u) * (a + lift)), y - math.cos(u) * (b + lift), z))
    return at


def leg_weights(side):
    name = "Left" if side > 0 else "Right"

    def weigh(p):
        k = max(0, min(1, (KNEE_Z - p.z) / 0.26 + 0.5))
        return {name + "UpLeg": 1 - k, name + "Leg": k}
    return weigh


def only(bone):
    return lambda p: {bone: 1.0}


def trousers(material, name, main, panel, accent, stripe=None, cargo=False):
    """Wide winter trousers with knee panels and a cuff that falls over the boot. The upper edge stays inside every jacket."""
    m, n = Clothes(name), 14
    waist = torso([(1.24, (0.2, 0.15, 0.15)), (1.34, (0.325, 0.245, 0.225)), (1.5, (0.33, 0.255, 0.235)), (1.66, (0.27, 0.235, 0.215)), (1.7, (0.26, 0.225, 0.205))], 2.4)
    rows = [1.24, 1.34, 1.5, 1.64, 1.7]
    m.loft([ring(waist, 18, z) for z in rows], lambda r, i: panel if r == 3 else main, torso_weights)
    for side in (-1, 1):
        weigh = leg_weights(side)
        cloth = leg([(0.36, (0.29, 0.085, 0.165, 0.175)), (0.41, (0.288, 0.082, 0.18, 0.19)), (0.5, (0.282, 0.068, 0.184, 0.192)), (0.7, (0.262, 0.0, 0.158, 0.168)),
                     (0.93, (0.235, -0.04, 0.166, 0.18)), (1.15, (0.2, -0.06, 0.172, 0.19)), (1.32, (0.172, -0.069, 0.172, 0.185))], side)
        cap = [[Vector((side * (HIP.x + math.sin(a) * 0.17 * math.cos(b)), HIP.y - math.cos(a) * 0.18 * math.cos(b), HIP.z + 0.175 * math.sin(b)))
                for a in [i * math.tau / n for i in range(n)]] for b in (0.0, 0.5, 1.0)]
        zs = [0.36, 0.4, 0.44, 0.5, 0.6, 0.7, 0.78, 0.86, 0.93, 1.0, 1.08, 1.2, 1.32]
        m.loft([ring(cloth, n, z) for z in zs] + cap, lambda r, i: panel if r < 2 else main, weigh)
        out = LEFT
        # Knee panel in two pieces, so that it bends along the seam.
        m.patch(cloth, spread(-0.75, 0.75, 3), [0.94, 1.03, 1.12], 0.018, panel, weigh, inset=0.05)
        m.patch(cloth, spread(-0.75, 0.75, 3), [0.68, 0.76, 0.84, 0.92], 0.018, panel, weigh, inset=0.05)
        if stripe:
            m.patch(cloth, [out - 0.2, out, out + 0.2], [0.46, 0.57, 0.7, 0.8, 0.9, 1.0, 1.15, 1.31], 0.012, lambda i, j: stripe if i else accent, weigh, inset=0.02)
        if cargo:
            m.patch(cloth, spread(out - 0.65, out + 0.55, 3), [1.0, 1.1, 1.2], 0.045, main, weigh, inset=0.04)
            m.patch(cloth, spread(out - 0.7, out + 0.6, 3), [1.17, 1.26], 0.064, panel, weigh, inset=0.035)
            m.patch(cloth, [out - 0.12, out + 0.02], [1.145, 1.2], 0.08, accent, weigh, inset=0.015)
        m.patch(cloth, [out - 0.12, out + 0.12], [0.375, 0.45, 0.54], 0.026, accent, weigh, inset=0.03)
    return m.finish(material, 1700)


def boots(material, name, main, dark, accent, sole="white"):
    """Snowboard boots: thick sole, rubber toe and heel, laces and a dial."""
    m, n = Clothes(name), 16
    for side in (-1, 1):
        side_name = "Left" if side > 0 else "Right"
        turn = 0.12

        def weigh(p):
            k = max(0, min(1, (p.z - 0.22) / 0.13))
            return {side_name + "Foot": 1 - k, side_name + "Leg": k}

        def placed(profile, square):
            flat = torso(profile, square, 0.0)

            def at(u, z, lift=0.0):
                p = flat(u, z, lift)  # turned outward a little and put where the foot is
                return Vector((side * (0.335 + p.x * math.cos(turn) - p.y * math.sin(turn)), p.y * math.cos(turn) + p.x * math.sin(turn), z))
            return at
        base = placed([(0.0, (0.135, 0.33, 0.215)), (0.03, (0.15, 0.36, 0.235)), (0.075, (0.15, 0.365, 0.235))], 2.6)
        m.loft([ring(base, n, z) for z in (0.0, 0.025, 0.05, 0.078)], lambda r, i: dark if r == 0 else sole, weigh)
        upper = placed([(0.07, (0.14, 0.345, 0.225)), (0.14, (0.145, 0.335, 0.225)), (0.21, (0.145, 0.29, 0.225)), (0.29, (0.14, 0.16, 0.225)), (0.35, (0.135, 0.085, 0.215)), (0.45, (0.11, 0.02, 0.18))], 2.3)
        zs = [0.07, 0.105, 0.15, 0.185, 0.22, 0.26, 0.3, 0.35, 0.45]
        m.loft([ring(upper, n, z) for z in zs],
               lambda r, i: dark if r == 0 or (r < 2 and i in (0, 1, n - 1, n - 2)) or (r < 4 and i in (n // 2, n // 2 - 1)) else main, weigh)
        m.patch(upper, spread(-0.42, 0.42, 2), [0.175, 0.21, 0.25, 0.3, 0.35, 0.4], 0.014, dark, weigh, inset=0.012)  # tongue
        for z in (0.195, 0.228, 0.262):
            m.patch(upper, spread(-0.62, 0.62, 2), [z, z + 0.017], 0.03, accent, weigh, inset=0.004, deep=0.01)
        m.patch(upper, spread(-1.0, 1.0, 4), [0.3, 0.355], 0.03, dark, weigh, inset=0.01)  # strap
        m.patch(upper, [-0.22, 0.22], [0.293, 0.362], 0.05, accent, weigh, inset=0.012)  # dial
        m.patch(upper, spread(LEFT + 0.05, LEFT + 0.75, 2), [0.13, 0.17], 0.012, accent, weigh, inset=0.012)
        m.patch(upper, spread(-LEFT - 0.75, -LEFT - 0.05, 2), [0.13, 0.17], 0.012, accent, weigh, inset=0.012)
    return m.finish(material, 2000)


def tube(points, radii, sides, flat=1.0):
    """Rings around a path; flat makes them lower than wide."""
    rings = []
    points = [Vector(p) for p in points]
    for i, (p, r) in enumerate(zip(points, radii)):
        along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        a = along.cross(Vector((0, 0, 1)) if abs(along.z) < 0.9 else Vector((0, 1, 0))).normalized()
        b = a.cross(along).normalized()
        rings.append([p + a * r * math.cos(t) + b * r * flat * math.sin(t) for t in [j * math.tau / sides for j in range(sides)]])
    return rings


def gloves(material, name, main, palm, accent):
    """Mittens with a grip on the palm, a pad on the back and a strap at the wrist."""
    m, n = Clothes(name), 12
    for side in (-1, 1):
        weigh = only(("Left" if side > 0 else "Right") + "Hand")
        keys = [(1.06, (-0.058, 2.235, 0.105, 0.1)), (1.13, (-0.06, 2.235, 0.115, 0.105)), (1.2, (-0.07, 2.226, 0.13, 0.115)), (1.33, (-0.08, 2.2, 0.16, 0.135)),
                (1.45, (-0.085, 2.165, 0.16, 0.13)), (1.56, (-0.09, 2.125, 0.125, 0.1)), (1.62, (-0.09, 2.105, 0.065, 0.05))]

        def hand(u, x, lift=0.0):  # u from the back of the hand to the thumb's side
            y, z, a, b = ramp(keys, x)
            return Vector((side * x, y - math.sin(u) * (a + lift), z + math.cos(u) * (b + lift)))
        xs = [1.06, 1.13, 1.17, 1.2, 1.27, 1.35, 1.44, 1.53, 1.59, 1.62]
        m.loft([ring(hand, n, x) for x in xs], lambda r, i: palm if r < 2 or 4 <= i <= 7 else main, weigh)
        thumb = [(1.17, -0.13, 2.222), (1.2, -0.19, 2.205), (1.245, -0.26, 2.18), (1.3, -0.325, 2.15), (1.335, -0.355, 2.13)]
        m.loft(tube([(side * x, y, z) for x, y, z in thumb], [0.065, 0.078, 0.076, 0.062, 0.03], 8), lambda r, i: main, weigh)
        m.patch(hand, spread(-0.75, 0.75, 2), [1.3, 1.37, 1.44], 0.018, palm, weigh, inset=0.014)
        m.patch(hand, spread(-1.3, 1.3, 4), [1.165, 1.215], 0.02, accent, weigh, inset=0.01)
    return m.finish(material, 1100)


def dome(rim, top, wide, long, level=2.86, tuck=0.12):
    """Around the head: v from 0 at the rim to 1 at the top. rim(u) is the height of the lower edge."""
    def at(u, v):
        low = rim(u)
        z = low + (top - low) * math.sin(v * math.pi / 2)
        k = math.sqrt(max(0.0, 1 - ((z - level) / (top - level)) ** 2)) if z > level else 1 - tuck * ((level - z) / 0.2) ** 2
        return Vector((math.sin(u) * wide * k, HEAD_Y - math.cos(u) * long * k, z))
    return lifted(at)


def shell_rings(surface, n, vs, thick):
    """An open bowl with a wall: up inside, around the rim, up outside. Closed at the top on both sides."""
    return [ring(lambda u, v: surface(u, v, -thick), n, v) for v in (0.75, 0.4, 0.0)] + [ring(surface, n, v) for v in vs]


def around(u):
    """0 at the front, pi at the back, the same on both sides."""
    return abs((u + math.pi) % math.tau - math.pi)


def helmet(material, main="white", dark="black", accent="orange"):
    """A snowboard helmet: brim, vents, a stripe over the top, ear pads and the clip that holds the goggles' strap."""
    m, n, on_head = Clothes("hat_helmet"), 24, only("Head")
    rim = lambda u: 2.905 - 0.24 * ramp([(0.85, 0.0), (1.25, 1.0), (2.2, 0.92), (math.pi, 0.95)], around(u))
    shell = dome(rim, 3.165, 0.262, 0.302)
    vs = [0.0, 0.06, 0.2, 0.4, 0.6, 0.78, 0.92]
    m.loft(shell_rings(shell, n, vs, 0.035), lambda r, i: dark if r < 3 else main, on_head)
    m.patch(shell, spread(-0.85, 0.85, 6), [0.0, 0.12, 0.24], 0.022, dark, on_head, inset=0.02, deep=0.02)  # brim
    for s in (-1, 1):
        for a, low, high in ((0.42, 0.42, 0.72), (0.95, 0.5, 0.74), (2.2, 0.55, 0.76), (2.75, 0.48, 0.74)):
            m.patch(shell, [s * (a - 0.13), s * (a + 0.13)], [low, (low + high) / 2, high], 0.012, dark, on_head, inset=0.03)
        m.patch(shell, spread(s * 1.3, s * 1.95, 2), [0.02, 0.17, 0.34], 0.024, dark, on_head, inset=0.03)  # ear pad
        m.patch(shell, spread(s * 1.46, s * 1.8, 2), [0.1, 0.26], 0.038, accent, on_head, inset=0.03)
    m.patch(shell, [-0.13, 0.13], [0.3, 0.45, 0.6, 0.72], 0.016, accent, on_head, inset=0.02)
    m.patch(shell, [BACK - 0.2, BACK + 0.2], [0.2, 0.36, 0.5, 0.62, 0.74], 0.016, accent, on_head, inset=0.02)
    m.patch(shell, spread(BACK - 0.24, BACK + 0.24, 2), [0.04, 0.17], 0.03, dark, on_head, inset=0.02)  # clip
    return m.finish(material, 1500, smooth=45)


def beanie(material, main="teal", light="white", accent="yellow"):
    """Knitted: ribs all around, a turned-up edge, one light band and a big bobble."""
    m, n, on_head = Clothes("hat_beanie"), 32, only("Head")
    rim = lambda u: 2.895 - 0.09 * ramp([(0.7, 0.0), (1.5, 0.75), (math.pi, 1.0)], around(u))
    knit = dome(rim, 3.215, 0.238, 0.278, 2.9)
    ribbed = lambda depth, base=0.0: (lambda u, v: knit(u, v, base + (depth if round(u / math.tau * n) % 2 else 0)))
    vs = [0.0, 0.3, 0.42, 0.54, 0.66, 0.8, 0.93]
    rings = [ring(lambda u, v: knit(u, v, -0.02), n, v) for v in (0.7, 0.0)] + [ring(ribbed(0.02 * (1 - v)), n, v) for v in vs]
    m.loft(rings, lambda r, i: light if r == 4 else main, on_head)
    fold = [(0.0, 0.004), (0.0, 0.036), (0.13, 0.05), (0.27, 0.036), (0.27, 0.0)]
    m.loft([ring(ribbed(0.02 if 0 < k < 4 else 0, lift), n, v) for k, (v, lift) in enumerate(fold)], lambda r, i: main, on_head, loop=True)
    m.patch(knit, spread(0.5, 0.95, 2), [0.06, 0.21], 0.078, accent, on_head, inset=0.018)  # label
    middle, r = Vector((0, HEAD_Y, 3.25)), 0.088
    bobble = []
    for k in range(1, 6):
        b = k * math.pi / 6
        bobble.append([middle + Vector((math.sin(b) * math.cos(a), math.sin(b) * math.sin(a), -math.cos(b))) * r * (1.12 if (i + k) % 2 else 0.9)
                       for i, a in enumerate([(i + k / 2) * math.tau / 10 for i in range(10)])])
    m.loft(bobble, lambda r, i: light, on_head)
    return m.finish(material, 1500, smooth=25)


def goggles(material, name="goggles_wide", lens="yellow", glint="white", frame="black", strap="violet"):
    """A wide lens in a frame that follows the face, with room for the nose, and a strap around the head."""
    m, on_head = Clothes(name), only("Head")
    middle = 2.805

    def face(u, v):
        end = max(0.0, 1 - (abs(u) / 1.12) ** 4)
        up, down = 0.088 * (0.55 + 0.45 * end), 0.088 * (0.55 + 0.45 * end) - 0.034 * max(0.0, 1 - abs(u) / 0.3)
        return Vector((math.sin(u) * 0.217, HEAD_Y - math.cos(u) * 0.252, middle + v * (up if v > 0 else down)))
    face = lifted(face)
    m.patch(face, [-1.08, -0.9, -0.6, -0.3, -0.12, 0.12, 0.3, 0.6, 0.9, 1.08], [-1, 0, 1], 0.045, frame, on_head, inset=0.05, deep=0.03)
    m.patch(face, [-0.93, -0.7, -0.45, -0.25, 0.0, 0.25, 0.45, 0.7, 0.93], [-0.74, 0, 0.74], 0.062, lambda i, j: glint if i == 5 else lens, on_head, inset=0.05, deep=0.0)
    n, rings = 22, []
    for i in range(n):
        u = i * math.tau / n
        for_u = lambda rad, z: Vector((math.sin(u) * (0.222 + rad), HEAD_Y - math.cos(u) * (0.262 + rad), z))
        rings.append([for_u(0, middle - 0.036), for_u(0.018, middle - 0.036), for_u(0.022, middle), for_u(0.018, middle + 0.036), for_u(0, middle + 0.036)])
    m.loft(rings, lambda r, i: strap if i in (1, 2) else frame, on_head, loop=True)
    for s in (-1, 1):
        m.patch(face, [s * 1.0, s * 1.14, s * 1.28], [-0.62, 0.62], 0.04, frame, on_head, inset=0.03)
    return m.finish(material, 700)


def ponytail(material, name="hair_ponytail", hair="bark", tie="yellow"):
    """Only the tail, which falls over the hood of a jacket. The hair on the head is painted, in the same brown (skins)."""
    m, on_head = Clothes(name), only("Head")
    path = [(0, 0.1, 2.655), (0, 0.19, 2.675), (0, 0.24, 2.685), (0, 0.32, 2.675), (0.005, 0.4, 2.61), (0.01, 0.445, 2.5), (0.005, 0.455, 2.38), (-0.005, 0.44, 2.27), (-0.02, 0.41, 2.18)]
    m.loft(tube(path, [0.04, 0.045, 0.06, 0.088, 0.1, 0.098, 0.082, 0.052, 0.012], 9), lambda r, i: hair, on_head)
    m.loft(tube([(0, 0.195, 2.676), (0, 0.215, 2.682), (0, 0.24, 2.685)], [0.062, 0.07, 0.066], 9), lambda r, i: tie, on_head)
    return m.finish(material, 700, smooth=30)


def triangle(m, place, weigh, lift, colour="white", width=0.3):
    """The guard's sign: the outline of a triangle, raised. place(x, y, lift) is the point on the cloth, x and y from -1 to 1."""
    corners = [Vector((math.sin(a), math.cos(a))) for a in (0, math.tau / 3, 2 * math.tau / 3)]
    path = [corners[k].lerp(corners[(k + 1) % 3], t / 4) for k in range(3) for t in range(4)]  # in short parts, so that it can follow a round surface
    m.loft([[place(*(p * size), high) for size, high in ((1, lift), (1 - 2 * width / 1.5, lift), (1 - 2 * width / 1.5, -0.012), (1, -0.012))] for p in path],
           lambda r, i: colour, weigh, loop=True)


def guard_jacket(material, main="pink", seam="pink_dark", dark="black", light="white"):
    """The upper half of a one-piece snow suit: zip up to the chin, chest pockets and a wide belt that hides where the trousers begin."""
    m, n = Clothes("jacket_guard"), 20
    body = torso([(1.3, (0.352, 0.275, 0.255)), (1.46, (0.366, 0.292, 0.268)), (1.62, (0.318, 0.272, 0.235)), (1.68, (0.322, 0.278, 0.24)), (1.8, (0.36, 0.318, 0.285)),
                  (2.1, (0.358, 0.312, 0.3)), (2.32, (0.352, 0.27, 0.288)), (2.44, (0.278, 0.2, 0.25)), (2.52, (0.17, 0.12, 0.18))], 2.6)
    rows = [1.3, 1.33, 1.46, 1.58, 1.68, 1.74, 1.82, 1.95, 2.1, 2.24, 2.34, 2.43, 2.52]
    m.loft([ring(body, n, z) for z in rows], lambda r, i: main, torso_weights)
    belt = [(1.585, -0.01), (1.585, 0.046), (1.7, 0.046), (1.7, -0.01)]
    m.loft([ring(lambda u, z: body(u, z, lift), n, z) for z, lift in belt], lambda r, i: dark, torso_weights, loop=True)
    m.patch(body, [-0.3, 0, 0.3], [1.572, 1.713], 0.07, light, torso_weights, inset=0.02, deep=0.0)  # buckle
    m.patch(body, [-0.17, 0, 0.17], [1.61, 1.675], 0.08, dark, torso_weights, inset=0.015, deep=0.0)
    m.patch(body, [-0.13, 0, 0.13], [1.31, 1.42, 1.58], 0.018, main, torso_weights, inset=0.02)
    m.patch(body, [-0.13, 0, 0.13], spread(1.7, 2.42, 6), 0.018, main, torso_weights, inset=0.02)
    m.patch(body, [-0.04, 0.04], [1.31, 1.42, 1.58], 0.03, dark, torso_weights, inset=0.006)
    m.patch(body, [-0.04, 0.04], spread(1.7, 2.42, 6), 0.03, dark, torso_weights, inset=0.006)
    m.patch(body, [-0.055, 0.055], [2.22, 2.32], 0.045, light, torso_weights, inset=0.012)
    for s in (-1, 1):
        m.patch(body, spread(s * 0.3, s * 0.92, 3), [1.9, 2.0, 2.1], 0.036, main, torso_weights, inset=0.025)
        m.patch(body, spread(s * 0.27, s * 0.95, 3), [2.07, 2.15], 0.054, seam, torso_weights, inset=0.02)
        m.patch(body, [s * 0.56, s * 0.66], [2.055, 2.1], 0.068, dark, torso_weights, inset=0.008)
        m.patch(body, spread(s * 1.15, s * 1.75, 2), [1.52, 1.62, 1.72], 0.1, dark, torso_weights, inset=0.03)  # a pouch on the belt
        m.patch(body, spread(s * 1.12, s * 1.78, 2), [1.68, 1.745], 0.115, "rock", torso_weights, inset=0.02)
    m.patch(body, spread(BACK - 1.0, BACK + 1.0, 6), [2.27, 2.295], 0.014, seam, torso_weights, inset=0.006)
    triangle(m, lambda x, y, lift: body(BACK - x * 0.62, 1.96 + y * 0.18, lift), torso_weights, 0.016)  # large on the back, which the game's camera sees

    for side in (-1, 1):
        k = 12
        arm = sleeve([(0, 0.195), (0.5, 0.178), (1, 0.172), (1.5, 0.172), (1.8, 0.165), (1.86, 0.135), (2.06, 0.13)], side)
        weigh = sleeve_weights(side)
        ts = [0, 0.25, 0.32, 0.36, 0.6, 0.8, 0.92, 1.08, 1.3, 1.55, 1.78, 1.85, 1.95, 2.04]
        rings = shoulder_cap(0.195, side, k) + [ring(arm, k, t) for t in ts]
        m.loft(rings, lambda r, i: dark if r >= 14 or r < 4 else seam if r == 5 else main, weigh)  # dark at the shoulder: the paint is shaded there, and an arm that hangs down shows it
        m.patch(arm, [math.pi - 0.75, math.pi, math.pi + 0.75], [0.78, 1.0, 1.22], 0.016, seam, weigh, inset=0.05)  # elbow
    collar(m, 2.38, 2.53, 2.56, 0.17, 0.03, main, dark)
    return m.finish(material, 3200)


def guard_hood(material, main="pink", seam="pink_dark", lining="black"):
    """A padded hood, worn up. It leaves an oval open for the mask and runs to a blunt point at the back."""
    m, on_head = Clothes("hat_hood_guard"), only("Head")
    rim = lambda u: 2.99 - 0.57 * min(1.0, (around(u) / 1.12) ** 3)  # round above, straight down at the cheeks
    round_head = dome(rim, 3.2, 0.29, 0.325, 2.88, 0.02)

    def base(u, v):
        p, back = round_head(u, v), max(0.0, -math.cos(u))
        return p + Vector((0, 0.07, 0.015)) * back * math.sin(max(0.0, min(1.0, v)) * math.pi) ** 2
    shell = lifted(base)
    half = [0.0, 0.25, 0.45, 0.62, 0.77, 0.9, 1.01, 1.12, 1.35, 1.65, 2.0, 2.35, 2.75]
    us = half + [math.pi] + [math.tau - u for u in half[:0:-1]]
    bowl = [(0.75, -0.03), (0.4, -0.03), (0.0, -0.03)] + [(v, 0.0) for v in (0.0, 0.08, 0.22, 0.4, 0.58, 0.75, 0.92)]
    m.loft([[shell(u, v, lift) for u in us] for v, lift in bowl], lambda r, i: lining if r < 2 else main, on_head)
    edge = [-u for u in half[8:0:-1]] + half[:9]
    m.loft(tube([shell(u, 0.02, 0.0) for u in edge], [0.02] + [0.036] * 15 + [0.02], 8), lambda r, i: seam, on_head)  # padded rim
    m.patch(shell, [BACK - 0.07, BACK + 0.07], [0.02, 0.2, 0.35, 0.5, 0.65, 0.8, 0.92], 0.009, seam, on_head, inset=0.012)
    return m.finish(material, 1500, smooth=50)


def guard_mask_shape(u, v):
    """The front of the mask: v from -1 at the chin to 1 at the forehead. Bulges forward like a fencer's, and leans back at the top, so that it fits under a hat."""
    k = 1 - 0.2 * v * v if v > 0 else 1 - 0.13 * abs(v) ** 2.5 - 0.05 * v * v
    return Vector((math.sin(u) * 0.24 * k, HEAD_Y - math.cos(u) * 0.3 * k - 0.02 * (1 - v * v) * max(0.0, 1 - abs(u) / 0.5), 2.765 + v * (0.215 if v > 0 else 0.255)))


def guard_mask(material, main="black", frame="rock_dark"):
    """Covers the whole face."""
    m, on_head, face = Clothes("goggles_guard"), only("Head"), lifted(guard_mask_shape)
    us, vs = [-1.25, -0.95, -0.62, -0.3, 0, 0.3, 0.62, 0.95, 1.25], [-1, -0.75, -0.4, 0, 0.4, 0.75, 1]
    m.patch(face, us, vs[::2], 0.012, frame, on_head, inset=0.04)
    m.patch(face, [u * 0.86 for u in us], [v * 0.86 for v in vs], 0.026, main, on_head, inset=0.04)
    triangle(m, lambda x, y, lift: face(x * 0.46, y * 0.46, 0.026 + lift), on_head, 0.012)
    return m.finish(material, 700, smooth=50)


def tshirt(material, main="yellow", trim="orange", dark="black", lining="gold_dark"):
    """A loose T-shirt with a sunset and a palm on the back, which the game's camera sees. Its sleeves are open, and the bare arms come out of them."""
    m, n = Clothes("jacket_short_sunset"), 20
    body = torso([(1.33, (0.35, 0.282, 0.255)), (1.46, (0.345, 0.285, 0.252)), (1.75, (0.305, 0.272, 0.228)), (2.05, (0.308, 0.272, 0.255)),
                  (2.3, (0.32, 0.245, 0.262)), (2.42, (0.265, 0.18, 0.225)), (2.49, (0.165, 0.122, 0.17)), (2.54, (0.115, 0.09, 0.145))], 2.4)
    m.loft([ring(lambda u, z: body(u, z, -0.03), n, 1.42)] + [ring(lambda u, z: body(u, z, -0.02), n, 1.335)] + [ring(body, n, z) for z in (1.33, 1.37, 1.5, 1.65, 1.8, 1.95, 2.1, 2.22, 2.32, 2.41, 2.475)]
           + [ring(lambda u, z: body(u, z, lift), n, z, lambda u: -0.02 * math.cos(u)) for z, lift in ((2.475, 0.014), (2.52, 0.014), (2.525, 0.0))],
           lambda r, i: lining if r == 0 else trim if r < 3 or r > 11 else main, torso_weights)
    m.patch(body, spread(0.35, 0.95, 3), [2.0, 2.09, 2.17], 0.014, main, torso_weights, inset=0.012)  # pocket
    m.patch(body, spread(0.33, 0.97, 3), [2.15, 2.19], 0.02, trim, torso_weights, inset=0.008)

    place = lambda x, y, lift: body(BACK - x * 0.82, 1.93 + y * 0.24, lift)
    sun = lambda u, v, lift: place(u * math.sqrt(1 - v * v), v, lift)
    for low, high, colour in ((0.42, 0.97, "orange"), (0.05, 0.35, "orange_dark"), (-0.27, -0.03, "red_light"), (-0.52, -0.34, "red"), (-0.72, -0.59, "pink")):
        m.patch(sun, spread(-1, 1, 8), [low, (low + high) / 2, high], 0.01, colour, torso_weights, inset=0.006)
    m.patch(lambda u, v, lift: place(0.3 + u * (0.075 - 0.03 * v) - 0.28 * v * v, v * 1.15 - 0.85, lift), [-1, 1], spread(0, 1, 5), 0.02, dark, torso_weights, inset=0.004)  # trunk
    for along, up, droop in ((-0.75, 0.05, 0.5), (-0.62, 0.42, 0.45), (-0.25, 0.6, 0.32), (0.3, 0.6, 0.36), (0.62, 0.36, 0.45), (0.72, 0.0, 0.5)):
        size = math.hypot(along, up)

        def leaf(u, v, lift):
            wide = v * (0.012 + 0.1 * math.sin(math.pi * u ** 0.8))
            return place(0.02 + along * u - up / size * wide, 0.3 + up * u - droop * u * u + along / size * wide, lift)
        m.patch(leaf, spread(0, 1, 5), [-1, 1], 0.022, dark, torso_weights, inset=0.004)

    for side in (-1, 1):
        k = 12
        arm = sleeve([(0, 0.17), (0.35, 0.165), (0.72, 0.178)], side)
        weigh = sleeve_weights(side)
        inside = [ring(lambda u, t: arm(u, t, -0.025), k, t) for t in (0.71, 0.5)]
        m.loft(shoulder_cap(0.17, side, k) + [ring(arm, k, t) for t in (0, 0.2, 0.45, 0.62, 0.72)] + inside, lambda r, i: main if r < 6 else trim if r < 8 else lining, weigh)
    return m.finish(material, 3200)


def flower(m, place, weigh, petals="white", heart="yellow", n=20):
    """A hibiscus printed on cloth: five petals and a heart. place(x, y, lift) as for the triangle."""
    def round_(size, lift, count, wave=0.0):
        points = []
        for i in range(count):
            a = i * math.tau / count
            r = size * (1 - wave * (1 - abs(math.cos(2.5 * a)) ** 0.4))
            points.append(place(math.sin(a) * r, math.cos(a) * r, lift))
        return points
    m.loft([round_(1, -0.012, n, 0.55), round_(0.97, 0.012, n, 0.55), round_(0.25, 0.012, n)], lambda r, i: petals, weigh)
    m.loft([round_(0.27, 0.0, 8), round_(0.25, 0.022, 8), round_(0.13, 0.026, 8)], lambda r, i: heart, weigh)


def board_shorts(material, main="teal", trim="white", dark="teal_dark"):
    """Wide board shorts that end above the knee, with flowers. Like the trousers, their upper edge stays inside every jacket."""
    m, n = Clothes("trousers_short_flowers"), 16
    waist = torso([(1.24, (0.2, 0.15, 0.15)), (1.34, (0.325, 0.245, 0.225)), (1.5, (0.33, 0.255, 0.235)), (1.66, (0.27, 0.235, 0.215)), (1.7, (0.26, 0.225, 0.205))], 2.4)
    m.loft([ring(waist, 18, z) for z in (1.24, 1.34, 1.5, 1.62, 1.7)], lambda r, i: trim if r == 3 else main, torso_weights)
    for s in (-1, 1):
        m.patch(waist, [s * 0.05, s * 0.1], [1.47, 1.55, 1.66], 0.02, "yellow", torso_weights, inset=0.005)  # drawstring
    for side in (-1, 1):
        weigh = only(("Left" if side > 0 else "Right") + "UpLeg")
        cloth = leg([(0.97, (0.236, -0.05, 0.185, 0.198)), (1.15, (0.205, -0.06, 0.18, 0.195)), (1.32, (0.172, -0.069, 0.172, 0.185))], side)
        cap = [[Vector((side * (HIP.x + math.sin(a) * 0.17 * math.cos(b)), HIP.y - math.cos(a) * 0.18 * math.cos(b), HIP.z + 0.175 * math.sin(b)))
                for a in [i * math.tau / n for i in range(n)]] for b in (0.0, 0.5, 1.0)]
        inside = [ring(lambda u, z: cloth(u, z, -0.025), n, z) for z in (1.07, 0.975)]
        m.loft(inside + [ring(cloth, n, z) for z in (0.97, 1.005, 1.08, 1.2, 1.32)] + cap, lambda r, i: dark if r == 0 else trim if r < 3 else main, weigh)
        m.patch(cloth, [LEFT - 0.17, LEFT + 0.17], [1.01, 1.1, 1.2, 1.31], 0.01, "yellow", weigh, inset=0.012)
        for u, z, size in ((-0.05, 1.17, 0.085), (0.78, 1.08, 0.05), (2.35, 1.13, 0.085), (3.2, 1.22, 0.055)) if side > 0 else ((0.2, 1.1, 0.06), (0.75, 1.22, 0.08), (2.7, 1.12, 0.08)):
            flower(m, lambda x, y, lift: cloth(u + x * size / 0.185, z + y * size, lift), weigh)
    return m.finish(material, 2200)


def surfboard(material):
    """The snowboard of the summer skin, in the shape of a surfboard: a pointed nose, a swallow tail and three fins, which run in the snow.
    Without bindings. As long as props.snowboard, at its back foot as wide, and as thick as that one is with its bindings: the game puts the feet and the grabbing hand there."""
    m, half, free = Clothes("snowboard_surf"), 0.75, lambda p: {}
    bend = lambda y: 0.11 * max(0, (y - 0.35) / 0.4) ** 2 + 0.07 * max(0, (-y - 0.4) / 0.35) ** 2
    thick = lambda y: 0.075 - 0.03 * max(0, (abs(y) - 0.34) / 0.41)
    wide = lambda y: 0.185 * ((1 - (y / half) ** 2.6) ** 0.75 if y > 0 else 1 - 0.6 * (-y / half) ** 2.2)
    ys = [-0.75, -0.7, -0.62, -0.54, -0.52, -0.4, -0.26, -0.1, 0.06, 0.22, 0.34, 0.42, 0.44, 0.52, 0.54, 0.61, 0.63, 0.69, 0.725, 0.744]
    # The colours change where the rows are; each one is from there on, towards the nose. The first is of the deck, the second of the underside.
    bands = [(-0.75, "red_light", "teal"), (-0.62, "orange", "teal"), (-0.54, "white", "white"), (-0.52, "teal", "yellow"), (0.34, "yellow", "yellow"),
             (0.42, "white", "white"), (0.44, "orange", "orange"), (0.52, "white", "white"), (0.54, "red_light", "red_light"), (0.61, "white", "white"), (0.63, "pink", "pink")]
    rings = []
    for y in ys:
        w, z, t = wide(y), bend(y), thick(y)
        s = min(0.011, 0.4 * w)  # half the line down the middle
        ahead = 0.07 if y == ys[0] else 0 if y == ys[-1] else min(0.035, 0.6 * (half - y))  # the middle runs ahead: the bands are arrows, and the tail is notched
        rings.append([Vector((x, y + (ahead if abs(x) == s else 0), z + up)) for x, up in (
            (-0.8 * w, 0.004), (-s, 0), (s, 0), (0.8 * w, 0.004), (w, 0.5 * t), (0.88 * w, t - 0.003), (s, t), (-s, t), (-0.88 * w, t - 0.003), (-w, 0.5 * t))])

    def colour(row, i):
        _, deck, under = [band for band in bands if band[0] <= ys[row] + 1e-6][-1]
        return "white" if i in (3, 4, 6, 8, 9) else under if i < 3 else deck
    m.loft(rings, colour, free)
    m.bm.verts.ensure_lookup_table()
    tail = m.bm.verts[:10]
    m.bm.faces.remove(m.bm.faces.get(tail))  # one flat face would fill the notch
    for corners in ((1, 2, 6, 7), (0, 1, 7, 8, 9), (2, 3, 4, 5, 6)):
        m.bm.faces.new([tail[i] for i in corners])[m.colour] = NAMES.index("white")
    deck = lambda x0, y0, size: lambda x, y, lift: Vector((x0 + x * size, y0 + y * size, bend(y0 + y * size) + thick(y0 + y * size) - 0.002 + lift * 0.35))
    under = lambda x0, y0, size: lambda x, y, lift: Vector((x0 + x * size, y0 + y * size, bend(y0 + y * size) + 0.001 - lift * 0.35))
    for place in (deck(0, 0, 0.1), deck(0.08, -0.41, 0.05), under(0, 0.12, 0.12), under(-0.068, -0.1, 0.065), under(0.045, -0.26, 0.08)):
        flower(m, place, free)
    for x, y, long, deep in ((0, -0.6, 0.085, 0.066), (-0.08, -0.47, 0.07, 0.046), (0.08, -0.47, 0.07, 0.046)):
        outline = [(0.5, 0.012), (0.1, -0.6), (-0.45, -1), (-0.6, -0.95), (-0.35, -0.4), (-0.4, 0.012)]  # swept back
        m.loft([[Vector((x + side * 0.005, y + a * long, bend(y) + (b * deep if b < 0 else 0.012))) for a, b in outline] for side in (-1, 1)], lambda r, i: "orange", free)
    return Model.finish(m, material, (None, 1.5, None), 1400, below=0.045, smooth=40)


def sunglasses(material, frame="red", lens="black", glint="white"):
    """Two rounded lenses, a bridge and the arms that run back to the ears."""
    m, on_head = Clothes("goggles_sunglasses"), only("Head")
    face = lifted(lambda u, z: Vector((math.sin(u) * 0.207, HEAD_Y - math.cos(u) * 0.252, z)))
    for s in (-1, 1):
        def eye(x, y, lift, size=1.0):
            wide, high = x * math.sqrt(1 - 0.42 * y * y), y * math.sqrt(1 - 0.42 * x * x)  # a square with round corners
            return face(s * (0.45 + 0.35 * size * wide), 2.81 + 0.068 * size * high + 0.008 * wide, lift)
        grid = [-1, -0.62, 0, 0.62, 1]
        m.patch(eye, grid, grid, 0.03, frame, on_head, inset=0.1, deep=0.0)
        m.patch(lambda x, y, lift: eye(x, y, lift, 0.78), grid, grid, 0.038, lens, on_head, inset=0.1, deep=0.0)
        m.patch(lambda x, y, lift: face(0.45 * s - 0.1 + x * 0.05 + y * 0.03, 2.83 + y * 0.02, lift), [-1, 1], [-1, 1], 0.041, glint, on_head, inset=0.01, deep=0.0)
        m.patch(face, [s * u for u in (0.72, 1.1, 1.48, 1.85)], [2.822, 2.85], 0.016, frame, on_head, inset=0.004, deep=0.004)
    m.patch(face, [-0.16, 0, 0.16], [2.815, 2.845], 0.03, frame, on_head, inset=0.006, deep=0.0)
    return m.finish(material, 700, smooth=50)


def second_pieces(m):
    """Painted into the second picture."""
    return [
        guard_jacket(m), guard_hood(m), guard_mask(m),
        trousers(m, "trousers_guard", "pink", "pink_dark", "black", cargo=True),
        boots(m, "boots_guard", "black", "rock", "pink", sole="rock"), gloves(m, "gloves_guard", "black", "rock", "pink"),
        tshirt(m), board_shorts(m), sunglasses(m),
    ]


def pieces(m):
    return [
        shell_jacket(m), puffer_jacket(m),
        trousers(m, "trousers_cargo", "black", "metal", "orange", cargo=True),
        trousers(m, "trousers_stripe", "metal", "stone_dark", "teal", stripe="white"),
        boots(m, "boots_dial", "violet", "black", "teal"),
        gloves(m, "gloves_orange", "teal", "black", "orange"), gloves(m, "gloves_yellow", "teal", "black", "yellow"),
        helmet(m), beanie(m), goggles(m), ponytail(m),
    ]


KENNEY = os.path.join(os.path.dirname(os.path.abspath(__file__)), "kenney")


# The underwear, and the skin around it in the tones of Kenney's hands. Not from the palette, whose picture it is not in.
WEAR = {"cloth": "#c3cee0", "shade": "#a9b7cf", "trim": "#3a4468", "skin": "#f59574", "skin_under": "#f58c6a", "skin_line": "#dd7452"}


# The rows of the legs in Kenney's picture, and where they lie in ours: the shorts get more room, for a clean edge, and the bare legs less.
LEG_ROWS = (764, 787, 899, 999, 1024), (764, 787, 983, 1013, 1024)


def shorts(data):
    """Rounds Kenney's hips between the legs, where they have hard corners and the light made a bump. Also moves the legs to their new rows in the picture. Returns the normals."""
    if data.has_custom_normals:
        data.attributes.remove(data.attributes["custom_normal"])
    bm = bmesh.new()
    bm.from_mesh(data)
    near = lambda v, side, low, high: abs(v.co.x) < side and low < v.co.z < high
    for v in bm.verts:
        if near(v, 0.1, 1.3, 1.45):
            v.co.y += (1 - abs(v.co.x) / 0.1) * (-0.04 if v.co.y < -0.15 else 0.02 if v.co.y > 0.02 else 0)
    bmesh.ops.subdivide_edges(bm, edges=[e for e in bm.edges if all(near(v, 0.22, 1.05, 1.56) for v in e.verts)], cuts=2, use_grid_fill=True)
    for _ in range(6):
        bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if near(v, 0.17, 1.22, 1.5)], factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    for face in bm.faces:
        face.smooth = True
    bm.to_mesh(data)
    bm.free()
    normals = [Vector(n.vector) for n in data.corner_normals]
    for corner in data.uv_layers.active.data:
        x, y = corner.uv.x * 1024, 1024 - corner.uv.y * 1024
        if x > 611 and y > 764:
            corner.uv.y = 1 - np.interp(y, *LEG_ROWS) / 1024
    return normals


def skins(bodies):
    """The painted bodies. Heads and hands are Kenney's, without piercings, gloves and the woman's green strand. The rest is underwear, a sleeveless top and shorts, and bare arms, legs and feet, so that T-shirts and shorts can go over it."""
    def load(file):
        image = bpy.data.images.load(os.path.join(KENNEY, file + ".png"))
        pixels = np.empty(len(image.pixels), "f")
        image.pixels.foreach_get(pixels)
        return image, pixels.reshape(image.size[1], image.size[0], 4)[::-1]  # rows from the top, as in a paint program

    images = {"man": load("skater-masculine"), "woman": load("skater-feminine")}
    man, woman = images["man"][1], images["woman"][1]
    y, x = np.mgrid[0:1024, 0:1024] + 0.5

    ring = (x > 266) & (x < 277) & (y > 192) & (y < 203)  # in the man's eyebrow, whose edge goes on under it
    brow = np.clip(x - 267 - 1.5 * (199.5 - y), 0, 1)[..., None]
    man[ring] = (man[212, 262] * (1 - brow) + man[205, 272] * brow)[ring]
    woman[274:290, 314:330] = woman[281, 305]  # under her lip
    strand = (y < 480) & (x < 639) & (woman[..., 1] > woman[..., 0])
    woman[strand] = woman[20, 300]
    skin, black = woman[212, 262].copy(), woman[20, 300].copy()  # her hair gets the brown of the ponytail; eye and mouth stay black
    eye, mouth = (x > 262) & (x < 301) & (y > 209) & (y < 242), (x > 302) & (x < 340) & (y > 254) & (y < 274)
    hair = np.clip((skin[0] - woman[..., 0]) / (skin[0] - black[0]), 0, 1) * ((y < 480) & (x < 639) & ~eye & ~mouth)
    woman[..., :3] += hair[..., None] * (np.array(props.rgb("bark")) - black[:3])
    hands = ((x > 824) & (y > 134) & (y < 524)) | ((x > 639) & (y > 524) & (y < 764))
    man[hands] = woman[hands]

    fabric = np.zeros((1024, 1024, 1), "f")

    def wear(where, name, light=1.0):
        colour = np.ones((1024, 1024, 4), "f")
        colour[..., :3] = [int(WEAR[name][i:i + 2], 16) / 255 for i in (1, 3, 5)] * np.broadcast_to(light, (1024, 1024))[..., None]
        share = np.asarray(where, "f")[..., None]
        for pixels in (man, woman):
            pixels[:] = pixels * (1 - share) + colour * share
        fabric[:] = fabric * (1 - share) + share * (not name.startswith("skin"))

    between = lambda value, low, high: (value > low) & (value < high)
    oval = lambda x, y, wide, high: np.clip((1 - np.hypot(x / wide, y / high)) * high + 0.5, 0, 1)  # with a soft edge
    # The top: back, collar and front lie below each other, the arms left and right of the collar.
    top, side, front = (x < 639) & (y > 490), np.abs(x - 320), y - 745
    wear(top, "cloth", 1 - 0.1 * np.clip(np.abs(front) / 260, 0, 1) ** 2)
    wear(oval(x - 320, y - 748, 50, 38), "trim")
    wear(between(x, 311, 329) & between(front, 30, 118), "shade")
    for button in (54, 78, 102):
        wear(oval(x - 320, front - button, 4.5, 4.5), "trim")
    arms, hole = top & (np.abs(front) < 86), 63 + 16 * (front / 85) ** 2
    wear(arms * np.clip(side - hole + 5.5, 0, 1), "trim")
    wear(arms * np.clip(side - hole + 0.5, 0, 1), "skin")
    wear(arms * np.clip(side - hole + 0.5, 0, 1) * np.clip((np.abs(front) - 40) / 45, 0, 1), "skin_under")
    # The shorts, from the waist down, then the legs and the feet. In Kenney's rows, see LEG_ROWS.
    legs, feet, row = (x > 611) & (y > 764), between(x, 639, 824) & (y < 524), np.interp(y, *reversed(LEG_ROWS))
    left = np.where(x < 727, 1454 - x, np.where(x > 917, 1834 - x, x))  # the right leg lies mirrored on both sides of the left one
    waist = np.interp(left, [807, 818, 826, 838], [787, 802, 802, 787])  # the mesh begins lower at the sides
    height = np.interp(left, [742, 765, 780, 803, 822, 840, 861, 882, 902], [1.11, 1.13, 1.17, 1.21, 1.27, 1.25, 1.19, 1.14, 1.11])  # of the leg's points in row 874
    hem = 874 + (height - 1.17) * 107  # so that the edge is level
    wear(legs, "cloth")
    wear(legs * np.clip((waist + 14 - row) * 1.75 + 0.5, 0, 1), "trim")
    wear(legs * np.clip((row - hem + 5) * 1.75 + 0.5, 0, 1), "trim")
    wear(legs * np.clip((row - hem) * 1.75 + 0.5, 0, 1), "skin")
    wear(feet, "skin")
    wear((x > 639) & (y < 134), "skin_under")  # the soles
    for foot in (0, 175):
        for toe in (711, 719, 728, 738):
            wear(between(x, toe - 0.8, toe + 0.8) & between(y - foot, 270, 300), "skin_line")

    for name, (image, pixels) in images.items():
        image.pixels.foreach_set(pixels[::-1].ravel())
        folds = crease(bodies[name], image)[::-1]
        share = fabric * 0.85
        pixels[:] = pixels * (1 - share) + folds * share
        image.pixels.foreach_set(pixels[::-1].ravel())
        image.filepath_raw = os.path.join(OUT, "riders", f"skin_{name}.png")
        image.save()


# Two slots have a second part, for what a T-shirt and shorts leave bare: a piece whose name goes on with "short" hides only the first.
BARE = {"jacket": ("jacket_arms", lambda face: all(abs(p.x) > 0.42 for p in face)), "trousers": ("trousers_legs", lambda face: any(p.z < 1.09 for p in face))}
SLOTS = {"head": ("Head", "Neck"), "boots": ("Foot", "Toes"), "trousers": ("UpLeg", "Leg", "Hips"), "gloves": ("Hand",),
         "jacket": ("Shoulder", "Arm", "ForeArm", "Spine", "Chest", "UpperChest")}


def slot_of(bone):
    bone = bone.replace("Left", "").replace("Right", "")
    return next(slot for slot, starts in SLOTS.items() if bone.startswith(starts))


def body(name, mesh, normals, material):
    """Cuts one of Kenney's bodies into a mesh per slot, so that clothes can hide what they cover."""
    data, groups, parts = mesh.data, [g.name for g in mesh.vertex_groups], []
    data.materials.clear()
    data.materials.append(material)

    def slot(face):
        weight = {}
        for v in face.vertices:
            for g in data.vertices[v].groups:
                weight[groups[g.group]] = weight.get(groups[g.group], 0) + g.weight
        found = slot_of(max(weight, key=weight.get))
        bare, is_bare = BARE.get(found, (found, all))
        return bare if is_bare([data.vertices[v].co for v in face.vertices]) else found
    slots = [slot(f) for f in data.polygons]
    for want in [*SLOTS, *(name for name, _ in BARE.values())]:
        part = mesh.copy()
        part.data = data.copy()
        part.name = part.data.name = want
        bm = bmesh.new()
        bm.from_mesh(part.data)
        kept = {f: [normals[l.index] for l in f.loops] for f in bm.faces}
        shins = set()
        if want == "boots":  # the feet go up under the trousers, or there would be a gap when the boots are off
            shins = {f for f, s in zip(bm.faces, slots) if s == "trousers_legs" and all(v.co.z < 0.5 for v in f.verts)}
        bmesh.ops.delete(bm, geom=[f for f, s in zip(bm.faces, slots) if s != want and f not in shins], context="FACES")
        if shins:  # a little thinner than the legs, which may be drawn too
            for v, inward in [(v, -v.normal) for v in bm.verts if v.co.z > 0.25]:
                v.co += inward * 0.012
        bm.to_mesh(part.data)
        kept = [n for f in bm.faces for n in kept[f]]
        bm.free()
        part.data.normals_split_custom_set(kept)  # those of the whole body, or the cuts would show as edges
        parts.append(part)
    print(f"BODY    {name:14} {', '.join(f'{p.name} {len(p.data.polygons)}' for p in parts)}")
    return parts


def kenney(file):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(KENNEY, file + ".fbx"))
    new = [o for o in bpy.data.objects if o not in before]
    skeleton, mesh = (next(o for o in new if o.type == kind) for kind in ("ARMATURE", "MESH"))
    place = mesh.matrix_world.copy()
    mesh.parent = None
    mesh.modifiers.clear()
    mesh.data.transform(place)
    mesh.matrix_basis.identity()
    return skeleton, mesh


def export(name, skeleton, parts):
    bpy.ops.object.select_all(action="DESELECT")
    skeleton.select_set(True)
    for part in parts:
        if not part.users_collection:
            bpy.context.scene.collection.objects.link(part)
        part.parent = skeleton
        part.modifiers.new("Armature", "ARMATURE").object = skeleton
        part.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "riders", name + ".fbx"), use_selection=True, object_types={"MESH", "ARMATURE"},
                             apply_scale_options="FBX_SCALE_ALL", bake_anim=False, add_leaf_bones=False)
    for part in parts:
        bpy.data.objects.remove(part)


if __name__ == "__main__":
    WANTED = sys.argv[sys.argv.index("--") + 2:]  # names of pieces and boards, or "body" for both bodies: only these are made, for a draft. Their picture lacks all the others
    os.makedirs(os.path.join(OUT, "riders"), exist_ok=True)
    steady_files()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    skeleton, man = kenney("character-large")
    other, woman = kenney("character-feminine")
    bpy.data.objects.remove(other)
    skeleton.name = "Skeleton"
    bpy.context.view_layer.objects.active = skeleton
    skeleton.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    for bone in skeleton.pose.bones:
        bone.matrix_basis.identity()  # the file has a pose in it, and SkeletonRider starts from the shape the clothes are made for
    bodies = {"man": man, "woman": woman}
    normals = {name: shorts(mesh.data) for name, mesh in bodies.items()}
    if not WANTED or "body" in WANTED:
        skins(bodies)
    for name, mesh in bodies.items() if not WANTED or "body" in WANTED else ():
        export("body_" + name, skeleton, body(name, mesh, normals[name], bpy.data.materials.new("Skin")))
        bpy.data.materials.remove(bpy.data.materials["Skin"])
    cloth, second = bpy.data.materials.new("Cloth"), bpy.data.materials.new("Cloth2")
    first = pieces(cloth) + [props.snowboard(cloth)]
    more = second_pieces(second) + [props.snowboard(second, "snowboard_guard", "pink", "black", "white", "pink", sign="white"), surfboard(second)]
    unknown = set(WANTED) - {"body"} - {made.name for made in first + more}
    assert not unknown, f"no such piece: {unknown}"
    for made, material in ((first, cloth), (more, second)):
        check_cells([one.name for one in made])  # all of them, also for a draft of one
        made = [one for one in made if not WANTED or one.name in WANTED]
        if made:
            bake(made, material)
        for one in made:
            if one.name.startswith("snowboard"):
                props.export(one)
            else:
                export(one.name, skeleton, [one])
