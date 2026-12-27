"""Builds what is far away: a ring of mountains in two rows, and the clouds. Run it through art/build.sh. Axes as in props.py.

Both go along with the rider, so they never come closer. The camera sees about 18 degrees to each side and 18 degrees up; the ring is closed
because the art test can look around. Colours are numbers for Far.shader: red 1 is snow and 0 rock, green is how much haze, blue 1 is a cloud.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import props

UP = lambda degrees, away: away * math.tan(math.radians(degrees))


def mesh_of(name, points, faces, colours, smooth):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.materials.append(bpy.data.materials.get("Far") or bpy.data.materials.new("Far"))
    (mesh.shade_smooth if smooth else mesh.shade_flat)()
    each = np.repeat(np.array(colours, float), [len(f) for f in faces], axis=0)
    mesh.color_attributes.new("Kind", "FLOAT_COLOR", "CORNER").data.foreach_set("color", np.c_[each, np.ones(len(each))].reshape(-1))
    print(f"FAR {name:12} {len(faces):5} faces")
    return bpy.data.objects.new(name, mesh)


def row(rng, away, low, high, wide, haze, points, faces, colours):
    """One row of peaks around the middle, 60 m deep. low and high: how many degrees up the peaks reach. wide: degrees from one to the next.
    Only its front is ever seen, so it is much steeper towards the rider than to the sides."""
    count = round(360 / wide)
    peaks = []  # degrees around, height, and the ridges that run down from the top: how many, how turned
    for i in range(count):
        at = (i + rng.uniform(-0.25, 0.25)) * wide
        top = UP(rng.uniform(low, high), away)
        peaks.append((at, top, wide * rng.uniform(0.95, 1.25), rng.integers(4, 7), rng.uniform(0, math.tau)))
        side = at + rng.choice((-1, 1)) * rng.uniform(0.35, 0.5) * wide  # a shoulder beside it, so that it is not a tent
        peaks.append((side, top * rng.uniform(0.55, 0.75), wide * rng.uniform(0.7, 0.9), rng.integers(4, 7), rng.uniform(0, math.tau)))

    def height(turn, front):  # front: 0 at the ridge, 1 at the foot
        best = 0
        for at, top, foot, ridges, turned in peaks:
            across = ((turn - at + 180) % 360 - 180) / foot
            d = math.hypot(across, front)
            if d < 1.5:
                best = max(best, top * (1 - d * (1 + 0.22 * math.cos(ridges * math.atan2(across, front) + turned))))
        return best

    around, fronts = count * 15, (-0.2, 0, 0.12, 0.25, 0.38, 0.52, 0.66, 0.82, 1.0, 1.3)
    first, step = len(points), 360 / around
    for j, front in enumerate(fronts):
        for i in range(around):
            turn = (i + (j % 2) / 2 + rng.uniform(-0.3, 0.3)) * step
            f = front + (rng.uniform(-0.05, 0.05) if 0 < front < 1 else 0)
            r, a = away - 50 * f, math.radians(turn)
            points.append((r * math.sin(a), r * math.cos(a), height(turn, f) * rng.uniform(0.94, 1.06) if front < 1.3 else -5.0))
    for j in range(len(fronts) - 1):
        for i in range(around):
            a, b = first + j * around + i, first + j * around + (i + 1) % around
            c, d = a + around, b + around
            faces += [(a, c, b), (b, c, d)] if j % 2 == 0 else [(a, c, d), (a, d, b)]
    for f in faces[len(colours):]:
        p, q, s = (np.array(points[k]) for k in f)
        n = np.cross(q - p, s - p)
        n /= np.linalg.norm(n) + 1e-9
        x, y, _ = (p + q + s) / 3
        side = abs(n[0] * y - n[1] * x) / math.hypot(x, y)  # a face that looks sideways is a steep flank: bare rock
        colours.append((0.0 if side + rng.uniform(-0.12, 0.12) > 0.55 else 1.0, haze, 0.0))


def mountains():
    rng = np.random.default_rng(4)
    points, faces, colours = [], [], []
    row(rng, 330, 11.5, 16, 10, 0.2, points, faces, colours)
    row(rng, 265, 7, 11, 13, 0.02, points, faces, colours)
    return mesh_of("mountains", points, faces, colours, False)


def clouds():
    """Heaps of balls with a flat underside, around the whole sky."""
    rng = np.random.default_rng(9)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2, radius=1)
    ball = bpy.context.object
    vs, fs = np.array([v.co for v in ball.data.vertices]), [tuple(p.vertices) for p in ball.data.polygons]
    bpy.data.objects.remove(ball)
    points, faces, away = [], [], 370
    for i in range(16):
        turn = (i + rng.uniform(-0.3, 0.3)) * math.tau / 16
        base, wide = UP(rng.uniform(13, 21), away), rng.uniform(22, 40)
        across, along = np.array([math.cos(turn), -math.sin(turn)]), np.array([math.sin(turn), math.cos(turn)])
        for k in range(7):
            t = (k / 6 - 0.5) * 2
            r = wide * (0.42 - 0.22 * t * t) * rng.uniform(0.8, 1.2)
            middle = np.array([*(along * (away + rng.uniform(-4, 4)) + across * t * wide), base + r * 0.35])
            ps = vs * r * (1, 1, 0.85) + middle
            ps[:, 2] = np.where(ps[:, 2] < base, base + (ps[:, 2] - base) * 0.15, ps[:, 2])
            first = len(points)
            points += [tuple(p) for p in ps]
            faces += [tuple(first + v for v in f) for f in fs]
    return mesh_of("clouds", points, faces, [(1.0, 0.0, 1.0)] * len(faces), True)


bpy.ops.wm.read_factory_settings(use_empty=True)
props.steady_files()
props.export(mountains())
props.export(clouds())
