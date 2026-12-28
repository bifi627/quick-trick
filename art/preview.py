"""Pictures of the props: one line-up per kind, and one from the game's camera. Also saves the line-up as props.blend."""
import math
import os
import random

import bpy
from mathutils import Vector


def render(props, out):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    link = scene.collection.objects.link

    def plain(name, colour, roughness=1.0):
        m = bpy.data.materials.new(name)
        shader = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        shader.inputs["Base Color"].default_value = (*colour, 1)
        shader.inputs["Roughness"].default_value = roughness
        return m

    def put(name, at, scale=(1, 1, 1), turn=(0, 0, 0)):
        o = props[name].copy()
        o.location, o.scale, o.rotation_euler = at, scale, turn
        link(o)
        return o

    def rail(x, y, length, air):
        """As TrackView does it: 0.2 m above the snow at the front, 0.7 m higher per second of air at the end."""
        rise = 0.7 * air
        put("rail_nose", (x, y, 0))
        put("rail_beam", (x, y, 0.2 - 0.12), (1, math.hypot(length, rise), 1), (math.atan2(rise, length), 0, 0))
        for i in range(int(length // 2.4) + 1):
            s = 0.4 + i * 2.4
            put("rail_post", (x, y + s, -0.03), (1, 1, 0.2 + rise * s / length - 0.12 + 0.05))

    def shape(name, points, faces, material):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(points, [], faces)
        mesh.materials.append(material)
        o = bpy.data.objects.new(name, mesh)
        link(o)
        return o

    snow = plain("Snow ground", (0.88, 0.94, 1.0))
    shape("Ground", [(-200, -60, 0), (1200, -60, 0), (1200, 300, 0), (-200, 300, 0)], [(0, 1, 2, 3)], snow)

    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy, sun.data.angle, sun.data.color = 2.6, 0.02, (1, 0.95, 0.86)
    sun.rotation_euler = (math.radians(42), math.radians(-18), math.radians(-35))
    link(sun)
    scene.world = bpy.data.worlds.new("Sky")
    sky = next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND")
    sky.inputs[0].default_value, sky.inputs[1].default_value = (0.42, 0.68, 1, 1), 0.45

    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    link(camera)
    scene.camera = camera

    def shoot(name, at, look, lens_fov, size):
        camera.location = at
        camera.rotation_euler = (Vector(look) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        camera.data.sensor_fit, camera.data.angle = "VERTICAL", math.radians(lens_fov)
        scene.render.resolution_x, scene.render.resolution_y = size
        scene.render.filepath = os.path.join(out, name + ".png")
        bpy.ops.render.render(write_still=True)

    # Line-ups, far enough apart not to see each other.
    for i, name in enumerate(("ramp_small", "ramp_medium", "ramp_large")):
        put(name, (i * 2.6 - 2.6, 1.5, 0))
    for i, name in enumerate(("rock_a", "rock_b", "rock_c")):
        put(name, (40 + i * 1.1 - 1.1, 0, 0))
    for i, name in enumerate(("tree_b", "tree_a", "tree_c")):
        put(name, (80 + i * 2.2 - 2.2, 0, 0))
    rail(120, 0, 9, 0.9)
    put("coin", (160, 0, 0.8))
    put("coin", (161, 0, 0.8), turn=(0, 0, 0.7))
    for i in range(3):
        put("barrier", (162.5 + i, 0, 0), (-1 if i % 2 else 1, 1, 1))
    put("finish_gate", (200, 0, 0))
    shoot("ramps", (-4.6, -6.6, 4.2), (0.1, 0.1, 0.35), 34, (1200, 700))
    shoot("ramps_back", (5.5, 6.5, 2.6), (0, 0.4, 0.5), 34, (1200, 700))
    shoot("rocks", (39.6, -4.6, 2.1), (40, 0, 0.2), 24, (1200, 700))
    shoot("trees", (77.5, -11, 4.2), (80, 0, 2.15), 30, (1200, 900))
    shoot("rail", (117.2, -3.6, 2.5), (120.1, 3.0, 0.15), 38, (1200, 700))
    shoot("coin_barrier", (160.5, -6, 3), (162.4, 0, 0.6), 34, (1200, 700))
    shoot("finish_gate", (197, -15, 6), (200, 0, 2.4), 34, (1200, 800))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, "props.blend"))

    # The game's camera: 6 m up, 8 m behind, 17 degrees down, field of view 70 (Game.unity), 1080 x 2340 phone. Objects as the rules place them.
    X = 1000
    put("ramp_medium", (X - 0.4, 14, 0))
    put("ramp_small", (X + 2.4, 27, 0))
    put("ramp_large", (X - 1.9, 27, 0))
    rail(X + 1.4, 38, 16, 0.7)
    for name, x, y, a in (("rock_a", 2.3, 9, 0), ("rock_b", -2.6, 19, 1), ("rock_c", 0.2, 33, 0), ("tree_a", -2.9, 8, 0), ("tree_b", 0.9, 21, 2),
                          ("tree_c", -1.6, 44, 1), ("tree_a", -3.2, 46, 0), ("tree_b", 3.1, 60, 0), ("rock_a", -.6, 58, 2)):
        put(name, (X + x, y, 0), turn=(0, 0, a))
    rng = random.Random(4)
    for i in range(70):
        side = rng.choice((-1, 1))
        k = rng.uniform(0.9, 1.5)
        put(rng.choice(("tree_a", "tree_b", "tree_c")), (X + side * rng.uniform(5.4, 22), rng.uniform(1, 110), 0), (k, k, k), (0, 0, rng.uniform(0, 6)))
    figure = plain("Stand-in", (0.75, 0.06, 0.1))
    for size, z in (((0.4, 0.3, 1.1), 0.62), ((0.26, 0.26, 0.28), 1.35), ((0.28, 1.5, 0.05), 0.04)):
        a, b, c = (s / 2 for s in size)
        shape("Stand-in", [(X + x * a, y * b, z + h * c) for x in (-1, 1) for y in (-1, 1) for h in (-1, 1)],
              [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], figure)
    PITCH = math.radians(17)
    shoot("game_view", (X, -8, 6), (X, -8 + math.cos(PITCH), 6 - math.sin(PITCH)), 70, (720, 1560))
