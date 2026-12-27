"""Builds the snow: the banks and the field beside the track, the heap at the foot of what stands on it, and the pictures of small bumps for the light.
Run it through art/build.sh. Axes as in props.py.

Everything here is a height above the ground, and nearly all heights are round lumps that melt into each other.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import props

LENGTH = 100.0  # metres of the banks and the field; the end fits the start
BANK_WIDTH = 3.0


def lumps(xs, ys, items, period_y, period_x=None, melt=5.0, roundness=0.7, foot=None):
    """items: (x, y, radius across, radius along, height). melt: the lower, the softer the creases between them.
    foot: runs out softly in this share of the lump. A steep one is ragged, because the mesh is coarser than its edge."""
    total = np.zeros((len(ys), len(xs)))
    for x, y, rx, ry, h in items:
        dy = (ys - y + period_y / 2) % period_y - period_y / 2
        dx = xs - x if period_x is None else (xs - x + period_x / 2) % period_x - period_x / 2
        iy, ix = np.nonzero(abs(dy) < ry)[0], np.nonzero(abs(dx) < rx)[0]
        if len(iy) and len(ix):
            q = (dx[ix][None, :] / rx) ** 2 + (dy[iy][:, None] / ry) ** 2
            inside = np.clip(1 - q, 0, None)
            total[np.ix_(iy, ix)] += (h * inside ** roundness * (smooth(inside / foot) if foot else 1)) ** melt
    return total ** (1 / melt)


def smooth(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def bank_items():
    """Many round lumps, piled up: knee to hip high. None reaches over the track's edge."""
    rng, items = np.random.default_rng(11), []
    for count, (small, large), outer, (flat, steep) in ((100, (0.6, 1.05), 1.8, (0.65, 0.95)), (260, (0.25, 0.5), 2.2, (0.7, 1.1))):
        for _ in range(count):
            r = rng.uniform(small, large)
            items.append((rng.uniform(r + 0.02, outer), rng.uniform(0, LENGTH), r, r, r * rng.uniform(flat, steep)))
    return items


def hills(xs, ys):
    """Rises towards the forest, in soft waves."""
    rng = np.random.default_rng(5)
    h = 4.0 * smooth((xs - BANK_WIDTH) / 55)[None, :] * np.ones((len(ys), 1))
    for waves, metres, size in ((1, 60, 1.0), (2, 38, 0.8), (3, 23, 0.5), (5, 15, 0.28)):
        a, b = rng.uniform(0, math.tau, 2)
        h += size * smooth((xs - 4) / 22)[None, :] * np.sin(ys / LENGTH * math.tau * waves + a)[:, None] * np.sin(xs / metres * math.tau + b)[None, :]
    drifts = [(rng.uniform(10, 40), rng.uniform(0, LENGTH), *rng.uniform(2.5, 5.5, 2), rng.uniform(0.3, 0.9)) for _ in range(70)]
    return h + lumps(xs, ys, drifts, LENGTH, melt=3, roundness=1.4)


BANK = bank_items()


def beside(xs, ys):
    """x: metres from the edge of the track, where the snow comes out from under it."""
    return lumps(xs, ys, BANK, LENGTH, foot=0.6) + hills(xs, ys) + 0.03 * (smooth(xs / 0.35) - 1)[None, :]


def surface(name, xs, ys, height):
    """The light's direction and the dark of the creases come from a finer look at the heights than the mesh has."""
    h, d = height(xs, ys), 0.1
    normal = np.stack([(height(xs - d, ys) - height(xs + d, ys)) / (2 * d), (height(xs, ys - d) - height(xs, ys + d)) / (2 * d), np.ones_like(h)], -1)
    higher = np.zeros_like(h)  # how much the snow around is
    for a in np.arange(8) * math.pi / 4:
        for r in (0.25, 0.6):
            higher += np.clip((height(xs + r * math.cos(a), ys + r * math.sin(a)) - h) / r, 0, 1.2) / 16
    n = len(xs)
    points = [(x, y, float(h[j, i])) for j, y in enumerate(ys) for i, x in enumerate(xs)]
    faces = []
    for j in range(len(ys) - 1):
        for i in range(n - 1):
            a, b, c, e = j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i
            # Split along the diagonal that climbs less, or a steep side gets ribs.
            level = abs(h[j, i] - h[j + 1, i + 1]) < abs(h[j, i + 1] - h[j + 1, i])
            faces += [(a, b, c), (a, c, e)] if level else [(a, b, e), (b, c, e)]
    print(f"SNOW {name:12} {len(faces):5} tris, {h.min():.2f} to {h.max():.2f} m high")
    return snow_mesh(name, points, faces, normal.reshape(-1, 3), np.clip(1 - 1.5 * higher, 0, 1).reshape(-1))


def snow_mesh(name, points, faces, normals, open_):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(points, [], faces)
    mesh.materials.append(bpy.data.materials.get("Snow") or bpy.data.materials.new("Snow"))
    mesh.shade_smooth()
    mesh.normals_split_custom_set_from_vertices((normals / np.linalg.norm(normals, axis=-1, keepdims=True)).tolist())
    corner = np.zeros(len(mesh.loops), int)
    mesh.loops.foreach_get("vertex_index", corner)
    o = open_[corner]  # the export lightens these as it does colours; the strength was picked by eye with that
    mesh.color_attributes.new("Open", "BYTE_COLOR", "CORNER").data.foreach_set("color", np.stack([o, o, o, np.ones_like(o)], -1).reshape(-1))
    return bpy.data.objects.new(name, mesh)


def heap():
    """Snow at the foot of a rock or a trunk: one metre in radius and height, the game scales it. Runs out flat."""
    rng, sides = np.random.default_rng(3), 16
    wide = rng.uniform(0.85, 1.15, sides)
    wide = (np.roll(wide, 1) + 2 * wide + np.roll(wide, -1)) / 4
    profile = lambda r: smooth(1 - r) - 0.05 * r
    rings, turn = (0.3, 0.5, 0.7, 0.85, 1.0), np.arange(sides) * math.tau / sides
    points, normals = [(0, 0, 1)], [(0, 0, 1)]
    for r in rings:
        steep = (profile(r - 0.02) - profile(r + 0.02)) / 0.04
        for i in range(sides):
            points.append((wide[i] * r * math.cos(turn[i]), wide[i] * r * math.sin(turn[i]), float(profile(r))))
            normals.append((steep * math.cos(turn[i]), steep * math.sin(turn[i]), 1))
    at = lambda k, i: 1 + k * sides + i % sides
    faces = [(0, at(0, i), at(0, i + 1)) for i in range(sides)]
    faces += [(at(k, i), at(k + 1, i), at(k + 1, i + 1), at(k, i + 1)) for k in range(len(rings) - 1) for i in range(sides)]
    return snow_mesh("snow_heap", points, faces, np.array(normals, float), np.ones(len(points)))


def save_picture(name, red, green, blue, alpha):
    height, width = red.shape
    image = bpy.data.images.new(name, width, height, alpha=True)
    image.colorspace_settings.name, image.alpha_mode = "Non-Color", "CHANNEL_PACKED"
    image.pixels.foreach_set(np.clip(np.stack([red, green, blue, alpha], -1), 0, 1).astype(np.float32).reshape(-1))
    image.filepath_raw, image.file_format = os.path.join(props.OUT, name + ".png"), "PNG"
    image.save()


def relief(wide=8.0, long=16.0, pixels=64):
    """Flat waves across the track, a few centimetres high, as a picture that repeats: red and green the slope across and along (-1 to 1),
    blue how open to the sky. The waves are what shows the speed."""
    rng = np.random.default_rng(22)
    xs, ys = np.arange(int(wide * pixels)) / pixels, np.arange(int(long * pixels)) / pixels
    waves = [(rng.uniform(0, wide), rng.uniform(0, long), rng.uniform(1.5, 3.2), rng.uniform(0.35, 0.6), rng.uniform(0.03, 0.06)) for _ in range(130)]
    h = lumps(xs, ys, waves, long, wide, melt=4, roundness=1.0)
    f = np.hypot(np.fft.fftfreq(len(ys), 1 / pixels)[:, None], np.fft.rfftfreq(len(xs), 1 / pixels)[None, :])  # waves per metre
    grain = np.fft.irfft2(np.fft.rfft2(rng.standard_normal(h.shape)) * np.exp(-((f - 7) / 4) ** 2), h.shape)
    F = np.fft.rfft2(h + 0.0007 * grain / grain.std())
    h, wider = (np.fft.irfft2(F * np.exp(-(f / limit) ** 2), h.shape) for limit in (14, 0.9))
    slope = lambda axis: (np.roll(h, -1, axis) - np.roll(h, 1, axis)) * pixels / 2
    save_picture("snow_relief", 0.5 + slope(1) / 2, 0.5 + slope(0) / 2, 0.8 + (h - wider) * 10, np.ones_like(h))


def mark(pixels=64):
    """What is pressed into the snow, seen from above. Left half: the board's track. Right half: a dent. Both have a raised edge.
    Red and green the slope (-1.5 to 1.5), blue how open to the sky, alpha the strength."""
    def depth(p):  # metres, at this distance from the middle; 1 is the outer edge
        p = abs(p)
        wall = smooth((p - 0.42) / 0.22)
        return -0.055 * (1 - wall) + 0.035 * wall * (1 - smooth((p - 0.7) / 0.3))

    steep = lambda p, half: (depth(p + 0.02) - depth(p - 0.02)) / 0.04 / half
    y, x = (np.mgrid[0:pixels, 0:pixels] + 0.5) / (pixels / 2) - 1
    angle = np.arctan2(y, x)
    uneven = np.hypot(x, y) * (1.12 + 0.07 * np.sin(3 * angle) + 0.05 * np.sin(7 * angle + 1))
    track, dent = steep(x, 0.25), steep(uneven, 0.5)
    halves = [(track, 0 * x, x), (dent * np.cos(angle), dent * np.sin(angle), uneven)]
    save_picture("snow_mark", *(np.concatenate(both, 1) for both in zip(*(
        (0.5 + across / 3, 0.5 + along / 3, 0.86 + 8 * depth(p), (1 - abs(p)) / 0.2) for across, along, p in halves))))


bpy.ops.wm.read_factory_settings(use_empty=True)
props.steady_files()
bank_xs = np.linspace(0, BANK_WIDTH, 17)
field_xs = np.concatenate([np.arange(BANK_WIDTH, 12, 1.0), np.arange(12, 40, 2.0), np.arange(40, 81, 8.0), [200]])
assert np.allclose(beside(field_xs, np.array([0.0])), beside(field_xs, np.array([LENGTH]))), "the end does not fit the start"
assert beside(np.array([0.0]), np.linspace(0, LENGTH, 401)).max() <= 0, "the bank reaches over the track"
assert lumps(np.array([BANK_WIDTH]), np.linspace(0, LENGTH, 401), BANK, LENGTH).max() < 0.01, "the bank does not end where the field begins"
props.export(surface("snow_bank", bank_xs, np.linspace(0, LENGTH, 401), beside))
props.export(surface("snow_field", field_xs, np.linspace(0, LENGTH, 81), beside))
props.export(heap())
relief()
mark()
