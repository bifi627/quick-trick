"""Makes the game's icon: the rider of the game in the air, one hand on the board. Run it with Python, it starts Blender itself:
    python art/icon.py
Needs Blender 5.3 and Chrome or another Chromium browser; set BLENDER or BROWSER if they are somewhere else.

Blender poses the game's own models (Unity/Assets/_Game/Models) and takes the picture. The browser draws the mountains behind it and the dark
line around it, and saves every size. Clothes that change in the game change here with the next run.

Android gets two layers of 108 units and cuts them to the phone's own shape, which shows at most the middle 72. So the layers are the same drawing
with half as much again around it, and the rider is a little smaller, to fit into a circle.
Phones that colour all icons alike use only how opaque the third layer is, so there the bright parts are opaque and the dark ones are not.
"""
import math
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.join(HERE, "../Unity/Assets/_Game")
WEB = os.path.join(HERE, "../Unity/Assets/WebGLTemplates/QuickTrick")
WEAR = ["body_man", "jacket_shell", "trousers_cargo", "boots_dial", "gloves_orange", "hat_helmet", "goggles_wide"]  # as in Prefabs/Rider.prefab
BODY = 0.55  # the size of the riders in the game (art/outfits.py); the board is made in metres
INK = "#0d1b33"


# ---------------------------------------------------------------- in Blender: the rider
def render(path):
    import bpy
    from mathutils import Euler, Matrix, Quaternion, Vector

    def turned(x, y, z):
        return Euler([math.radians(a) for a in (x, y, z)]).to_quaternion()

    def material(picture, glow):
        m = bpy.data.materials.new(picture)
        nodes, links = m.node_tree.nodes, m.node_tree.links
        shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        image = nodes.new("ShaderNodeTexImage")
        image.image = bpy.data.images.load(os.path.join(GAME, "Models/Riders", picture))
        links.new(image.outputs[0], shader.inputs["Base Color"])
        links.new(image.outputs[0], shader.inputs["Emission Color"])
        shader.inputs["Emission Strength"].default_value = glow
        shader.inputs["Roughness"].default_value = 0.75
        shader.inputs["Specular IOR Level"].default_value = 0.25
        return m

    def load(file):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=os.path.join(GAME, "Models", file + ".fbx"))
        new = [o for o in bpy.data.objects if o not in before]
        for o in new:
            if o.type == "MESH":
                o.data.materials[0] = looks[o.data.materials[0].name.split(".")[0]]
        return new

    def joint(a, c, first, second, pole):
        """Two bones from a to c: where the knee or elbow is when it points to the pole, and where the end is."""
        way = c - a
        reach = min(way.length, (first + second) * 0.995)
        way.normalize()
        along = (first ** 2 - second ** 2 + reach ** 2) / (2 * reach)
        side = (pole - way * pole.dot(way)).normalized() * math.sqrt(max(0, first ** 2 - along ** 2))
        return a + way * along + side, a + way * reach

    def pose(skeleton):
        """The body looks to -Y and the board lies along X. A turn is always meant from the shape the clothes are made for, like in SkeletonRider."""
        bones = skeleton.pose.bones
        rest = lambda name: bones[name].bone.matrix_local

        def turn(name, by, at=None):
            place = at or bones[name].head.copy()
            bones[name].matrix = Matrix.Translation(place) @ (by.to_matrix() @ rest(name).to_3x3()).to_4x4()
            bpy.context.view_layer.update()

        def aim(name, tip, way, twist=Quaternion()):
            by = (twist @ (rest(tip).translation - rest(name).translation)).rotation_difference(way) @ twist
            turn(name, by)
            return by

        def length(name, tip):
            return (rest(tip).translation - rest(name).translation).length

        hips, chest, head = turned(48, 0, 4), turned(64, 14, 14), turned(14, -6, 16)
        turn("Hips", hips, Vector((0, 0.46, 0.66)))
        turn("Spine", hips.slerp(chest, 0.35))
        turn("Chest", hips.slerp(chest, 0.7))
        turn("UpperChest", chest)
        turn("Neck", chest.slerp(head, 0.5))
        turn("Head", head)
        bones["Head"].scale = (1.22,) * 3  # larger than in the game, or there is no face left at 48 pixels
        bpy.context.view_layer.update()

        for side, s in (("Left", 1), ("Right", -1)):
            thigh, shin, foot = side + "UpLeg", side + "Leg", side + "Foot"
            out = turned(0, 0, 14 * s)
            hip = bones[thigh].head.copy()
            knee, ankle = joint(hip, Vector((s * 0.5, 0.11, 0.21)), length(thigh, shin), length(shin, foot), Vector((s * 0.7, -1, 0.2)))
            aim(thigh, shin, knee - hip, turned(0, 0, 20 * s))
            aim(shin, foot, ankle - knee, out)
            turn(foot, out)

            upper, lower, hand = side + "Arm", side + "ForeArm", side + "Hand"
            if side == "Left":  # up in the air
                ways = Vector((0.75, 0.25, 0.62)), Vector((0.62, -0.12, 0.8))
            else:  # on the edge of the board, between the feet
                shoulder = bones[upper].head.copy()
                elbow, wrist = joint(shoulder, Vector((-0.06, -0.36, 0.12)), length(upper, lower), length(lower, hand), Vector((-1, -0.2, 0.5)))
                ways = elbow - shoulder, wrist - elbow
            aim(upper, lower, ways[0])
            arm = aim(lower, hand, ways[1])
            turn(hand, arm)
            for i in (1, 2, 3):
                turn(f"{side}HandIndex{i}", Quaternion(arm @ Vector((0, 1, 0)), math.radians(9 * i * s)) @ arm)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    link = scene.collection.objects.link
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_x = scene.render.resolution_y = 1200
    scene.world = bpy.data.worlds.new("Sky")
    sky = next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND")
    sky.inputs[0].default_value, sky.inputs[1].default_value = (0.62, 0.8, 1, 1), 0.75

    for at, energy, colour in (((-0.5, -1, 1.1), 3.0, (1, 0.95, 0.86)), ((0.9, 0.8, 0.5), 2.6, (0.75, 0.88, 1)), ((0.6, -0.8, -0.5), 0.5, (0.8, 0.9, 1))):
        light = bpy.data.objects.new("Light", bpy.data.lights.new("Light", "SUN"))
        light.data.energy, light.data.color, light.data.angle = energy, colour, math.radians(8)
        light.rotation_euler = Vector(at).to_track_quat("Z", "Y").to_euler()
        link(light)

    looks = {"Cloth": material("cloth.png", 0.16), "Cloth2": material("cloth2.png", 0.16), "Skin": material("skin_man.png", 0.12)}
    rider = bpy.data.objects.new("Rider", None)
    link(rider)
    short = {piece.split("_")[0] for piece in WEAR if "_short_" in piece}
    covered = {piece.split("_")[0] for piece in WEAR}
    for piece in WEAR:
        body = piece.startswith("body")
        for o in load("Riders/" + piece):
            if o.type == "ARMATURE":
                pose(o)
                o.parent = rider
            elif body and (part := o.name.split(".")[0].split("_"))[0] in covered and not (len(part) > 1 and part[0] in short):
                o.hide_render = True  # covered by clothes, as Outfit.cs does it

    board, = load("snowboard")
    board.data.transform((turned(0, 0, 90).to_matrix() @ board.rotation_euler.to_matrix()).to_4x4() @ Matrix.Scale(1 / BODY, 4))
    board.matrix_world = Matrix()
    hit, deck, _, _ = board.ray_cast(Vector((0, 0, 3)), Vector((0, 0, -1)))
    assert hit, "the board is not under the rider"
    board.location.z = -deck.z - 0.045  # the plates of the bindings are that thick
    board.parent = rider

    rider.rotation_euler = turned(-16, -24, 0).to_euler()
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.location, camera.data.angle = (0.8, -7.2, -0.5), math.radians(25)
    camera.rotation_euler = (Vector((0.1, 0, 0.8)) - camera.location).to_track_quat("-Z", "Y").to_euler()
    link(camera)
    scene.camera = camera
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------- in the browser: the rest. The icon is 1024 x 1024, drawn 256 further on every side.
def path(points, colour, more=""):
    return f'<path d="M{"L".join(f"{x:.0f} {y:.0f}" for x, y in points)}Z" fill="{colour}" {more}/>'


def peak(x, y, w, h):
    """A mountain with the sun from the left and snow on top."""
    foot, k = y + h, 0.38
    ridge = (x + w * 0.07 * k, y + h * k * 0.9)
    return path([(x, y), (x - w / 2, foot), (x + w / 2, foot)], "#7fb2ea") + path([(x, y), (x + w * 0.07, foot), (x + w / 2, foot)], "#5a8fd3") \
        + path([(x, y), (x - w / 2 * k, y + h * k), (x - w * 0.16 * k, y + h * k * 0.8), (x - w * 0.03, y + h * k * 1.25), ridge], "#fff") \
        + path([(x, y), ridge, (x + w * 0.19 * k, y + h * k * 1.2), (x + w / 2 * k, y + h * k)], "#cfe3fb")


def background():
    ray = lambda i: [(512, 520)] + [(512 + 1500 * math.cos(a), 520 + 1500 * math.sin(a)) for a in (math.tau * i / 14, math.tau * (i + 0.5) / 14)]
    return '<linearGradient id="sky" gradientUnits="userSpaceOnUse" x1="0" y1="0" x2="0" y2="870"><stop stop-color="#1f74d1"/><stop offset="1" stop-color="#a9dcff"/></linearGradient>' \
        '<path d="M-256-256H1280V1280H-256Z" fill="url(#sky)"/>' + "".join(path(ray(i), "#fff", 'opacity=".13"') for i in range(14)) \
        + peak(150, 430, 620, 560) + peak(900, 360, 760, 640) \
        + '<path d="M-256 850Q-140 945 0 900Q300 800 560 880T1024 850T1280 880V1280H-256Z" fill="#fff"/>' \
        '<path d="M-256 930Q-140 1010 0 960Q320 870 620 940T1024 920T1280 940V1280H-256Z" fill="#d6e7fc"/>'


def rider(picture, size):
    corner = 512 - size / 2
    return f'''<filter id="line" x="-5%" y="-5%" width="110%" height="110%"><feMorphology in="SourceAlpha" operator="dilate" radius="11"/><feGaussianBlur stdDeviation="1.6"/>
        <feComponentTransfer result="around"><feFuncA type="linear" slope="3" intercept="-1"/></feComponentTransfer><feFlood flood-color="{INK}"/><feComposite in2="around" operator="in"/>
        <feMerge><feMergeNode/><feMergeNode in="SourceGraphic"/></feMerge></filter>
        <image href="{picture}" x="{corner + 10:.0f}" y="{corner - 22:.0f}" width="{size}" height="{size}" filter="url(#line)"/>'''


def one_colour(picture, size):
    corner = 512 - size / 2
    return f'''<filter id="bright" color-interpolation-filters="sRGB"><feColorMatrix result="bright" values="0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  .5 .9 .2 0 -.32"/>
        <feComposite in2="SourceAlpha" operator="in"/></filter>
        <image href="{picture}" x="{corner + 10:.0f}" y="{corner - 22:.0f}" width="{size}" height="{size}" filter="url(#bright)"/>'''


def main():
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        subprocess.run([os.environ.get("BLENDER", "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe"), "--background", "--factory-startup",
                        "--python-exit-code", "1", "--python", os.path.abspath(__file__), "--", os.path.join(folder, "rider.png")], check=True, stdout=subprocess.DEVNULL)

        def save(target, size, drawing, around=0):
            page, picture = os.path.join(folder, "icon.html"), os.path.join(folder, os.path.basename(target))
            with open(page, "w", encoding="utf8") as file:
                file.write(f'<style>body{{margin:0}}svg{{display:block}}</style><svg xmlns="http://www.w3.org/2000/svg" width="{size}" height="{size}" '
                           f'viewBox="{-around} {-around} {1024 + 2 * around} {1024 + 2 * around}">{drawing}</svg>')
            subprocess.run([os.environ.get("BROWSER", "C:/Program Files/Google/Chrome/Application/chrome.exe"), "--headless", "--mute-audio", "--disable-gpu", "--hide-scrollbars",
                            "--force-device-scale-factor=1", "--default-background-color=00000000", f"--user-data-dir={folder}/profile", f"--window-size={size},{size}",
                            f"--screenshot={picture}", "file:///" + page.replace(os.sep, "/")], check=True, capture_output=True)
            with open(picture, "rb") as file:  # the browser says nothing when it could not write
                made = file.read(24)
            assert made[16:24] == size.to_bytes(4, "big") * 2, f"{target} is not {size} x {size}"
            shutil.copyfile(picture, target)
            print(os.path.normpath(target))

        whole = background() + rider("rider.png", 920)
        save(os.path.join(GAME, "Icon/Icon.png"), 512, whole)
        save(os.path.join(WEB, "icon-512.png"), 512, whole)
        save(os.path.join(WEB, "icon.png"), 192, whole)
        save(os.path.join(GAME, "Icon/IconBackground.png"), 432, background(), 256)
        save(os.path.join(GAME, "Icon/IconForeground.png"), 432, rider("rider.png", 860), 256)
        save(os.path.join(GAME, "Icon/IconMonochrome.png"), 432, one_colour("rider.png", 860), 256)


if __name__ == "__main__":
    if "bpy" in sys.modules:
        render(sys.argv[-1])
    else:
        main()
