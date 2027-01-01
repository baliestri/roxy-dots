"""Builds the head used in the logo and the chunks of the social preview, out of boxes, on transparent backgrounds.

Coordinates are X right, Y up, and Z toward the viewer.
"""

import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector


def linear(channel):
    return channel / 12.92 if channel <= 0.04045 else ((channel + 0.055) / 1.055) ** 2.4


def material(name, code, emission=0.0, roughness=0.5, metallic=0.0):
    color = [linear(int(code[i : i + 2], 16) / 255) for i in (0, 2, 4)] + [1.0]
    result = bpy.data.materials.new(name)
    result.use_nodes = True
    shader = next(node for node in result.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value = color
    shader.inputs["Emission Color"].default_value = color
    shader.inputs["Emission Strength"].default_value = emission
    shader.inputs["Roughness"].default_value = roughness
    shader.inputs["Metallic"].default_value = metallic
    return result


def model(name, boxes, bevel):
    """Creates one object from (minimum, maximum, material) boxes, each with an optional matrix that places it."""
    vertices, faces, slots, materials = [], [], [], []
    for low, high, surface, *places in boxes:
        if surface not in materials:
            materials.append(surface)
        start = len(vertices)
        for x in (low[0], high[0]):
            for z in (high[2], low[2]):
                for y in (low[1], high[1]):
                    corner = Vector((x, y, z))
                    for place in places:
                        corner = place @ corner
                    vertices.append((corner.x, -corner.z, corner.y))
        for face in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            faces.append([start + index for index in face])
            slots.append(materials.index(surface))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    for surface in materials:
        mesh.materials.append(surface)
    mesh.polygons.foreach_set("material_index", slots)
    mesh.update()
    result = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(result)
    modifier = result.modifiers.new("Bevel", "BEVEL")
    modifier.width = bevel
    modifier.segments = 1


def mirrored(boxes):
    """The given boxes and their reflections on the other side of the face."""
    return boxes + [((-high[0], *low[1:]), (-low[0], *high[1:]), surface) for low, high, surface in boxes]


def rounded(center, half, low, high, surface, cut=0.74):
    """A slab with its corners cut, out of two crossed boxes. The second is a little taller, so no faces overlap."""
    x, z = center
    inner = half * cut
    return [
        ((x - half, low, z - inner), (x + half, high, z + inner), surface),
        ((x - inner, low - 0.003, z - half), (x + inner, high + 0.003, z + half), surface),
    ]


def move(x, y, z):
    return Matrix.Translation((x, y, z))


def turn(degrees, axis):
    return Matrix.Rotation(math.radians(degrees), 4, axis)


def build_face():
    skin = material("Skin", "FBDCC6")
    skin_dark = material("SkinDark", "E9B39C")
    white = material("White", "FFFFFF")
    iris = material("Iris", "1E9E68")
    iris_dark = material("IrisDark", "0A4634")
    iris_light = material("IrisLight", "8EEBB0")
    lash = material("Lash", "3A1420")
    brow = material("Brow", "C58C94")
    blush = material("Blush", "F3AFA6")
    mouth = material("Mouth", "B23A48")

    head = [
        ((-0.5, 0.2, -0.45), (0.5, 1.0, 0.45), skin),
        ((-0.44, 0.08, -0.42), (0.44, 0.22, 0.45), skin),
        ((-0.33, -0.02, -0.38), (0.33, 0.1, 0.45), skin),
        ((-0.2, -0.09, -0.3), (0.2, 0.0, 0.45), skin),
        ((-0.15, -0.34, -0.17), (0.15, 0.0, 0.15), skin),
    ]
    model("Head", head, 0.014)

    face = mirrored(
        [
            ((0.1, 0.26, 0.45), (0.385, 0.6, 0.46), white),
            ((0.13, 0.26, 0.46), (0.335, 0.6, 0.47), iris),
            ((0.13, 0.5, 0.47), (0.335, 0.6, 0.474), iris_dark),
            ((0.2, 0.36, 0.47), (0.268, 0.51, 0.474), iris_dark),
            ((0.13, 0.26, 0.47), (0.335, 0.335, 0.474), iris_light),
            ((0.155, 0.335, 0.47), (0.31, 0.365, 0.473), iris_light),
            # The lashes arch over the eye and flick outward.
            ((0.125, 0.598, 0.45), (0.36, 0.63, 0.492), lash),
            ((0.085, 0.575, 0.45), (0.127, 0.61, 0.486), lash),
            ((0.358, 0.555, 0.45), (0.41, 0.615, 0.49), lash),
            ((0.395, 0.525, 0.45), (0.45, 0.56, 0.485), lash),
            ((0.15, 0.745, 0.45), (0.27, 0.768, 0.458), brow),
            ((0.268, 0.73, 0.45), (0.36, 0.753, 0.457), brow),
            ((0.3, 0.165, 0.45), (0.42, 0.2, 0.456), blush),
        ]
    )
    # The light falls on both eyes from the same side.
    face += [((x, 0.46, 0.474), (x + 0.075, 0.545, 0.48), white) for x in (-0.325, 0.145)]
    face += [((x, 0.28, 0.474), (x + 0.035, 0.315, 0.48), white) for x in (-0.195, 0.27)]
    face += [
        ((-0.055, 0.075, 0.45), (0.055, 0.1, 0.46), mouth),
        ((0.05, 0.092, 0.45), (0.08, 0.115, 0.46), mouth),
        ((-0.08, 0.092, 0.45), (-0.05, 0.115, 0.46), mouth),
        ((-0.018, 0.215, 0.45), (0.018, 0.245, 0.47), skin_dark),
    ]
    model("Face", face, 0.003)


def build_hair():
    # From the roots to the tips.
    codes = ("F1DAD8", "EBC4C6", "DC8E99", "BE4058", "8E1830")
    shades = [material(f"Hair{index}", code, roughness=0.42) for index, code in enumerate(codes)]
    root = shades[0]
    sheen = material("HairSheen", "F8E7E3", roughness=0.42)
    dark = material("HairDark", "B97E88")
    strands = [material(f"Braid{index}", code, roughness=0.42) for index, code in enumerate(("F9EAE5", "DFA4AB"))]

    def shade(height):
        return shades[max(0, min(len(shades) - 1, int((0.52 - height) / 0.2)))]

    locks = [
        ((-0.57, 0.05, -0.57), (0.57, 1.0, -0.38), dark),
        ((-0.5, 0.95, -0.5), (0.5, 1.02, 0.46), root),
        *mirrored([((0.49, 0.3, -0.5), (0.58, 1.0, 0.3), root)]),
        *rounded((0, -0.03), 0.58, 0.98, 1.09, root, 0.86),
        *rounded((0, -0.05), 0.5, 1.09, 1.18, root, 0.82),
        *rounded((0, -0.07), 0.38, 1.18, 1.25, root, 0.8),
    ]
    # The fringe, as (left, right, bottom, front), parts off center and sweeps to both sides.
    for left, right, bottom, front, surface in (
        (-0.06, 0.1, 0.9, 0.5, sheen),
        (-0.19, -0.05, 0.84, 0.531, root),
        (-0.32, -0.18, 0.77, 0.563, sheen),
        (-0.45, -0.31, 0.67, 0.57, root),
        (-0.6, -0.44, 0.5, 0.56, root),
        (0.1, 0.23, 0.88, 0.52, sheen),
        (0.22, 0.36, 0.8, 0.547, sheen),
        (0.35, 0.48, 0.69, 0.565, root),
        (0.47, 0.6, 0.5, 0.562, root),
    ):
        locks.append(((left, bottom, 0.4), (right, 1.06, front), surface))
    # The locks that frame the face narrow down to a point.
    frame = [
        ((0.47, 0.28, 0.4), (0.6, 0.52, 0.545), shade(0.28)),
        ((0.48, 0.1, 0.4), (0.585, 0.3, 0.53), shade(0.1)),
        ((0.49, -0.04, 0.4), (0.57, 0.12, 0.515), shade(-0.04)),
        ((0.5, -0.14, 0.4), (0.55, -0.02, 0.5), shade(-0.14)),
    ]
    model("Hair", locks + mirrored(frame), 0.014)

    # The ringlets: squares that turn and narrow on their way down.
    ringlets, count = [], 11
    for side in (-1, 1):
        for index in range(count):
            along = index / (count - 1)
            half, top = 0.165 * (1 - 0.68 * along**1.5), 0.42 - index * 0.092
            place = move(side * (0.66 + 0.03 * math.sin(along * math.pi)), top, 0.02)
            place = place @ turn(side * 28 * index, "Y") @ turn(side * 13, "Z")
            surface = shade(top - (0.17 if index % 2 else 0.09))
            ringlets.append(((-half, -0.085, -half), (half, 0, half), surface, place))
    model("Ringlets", ringlets, 0.014)

    def arch(angle):
        """A point of the braid, at an angle from the top of the head."""
        across, up = math.sin(angle), max(0.0, math.cos(angle))
        return Vector((math.copysign(abs(across) ** 0.72, across) * 0.635, 0.66 + 0.6 * up**0.72, 0.27))

    # The braid goes over the head from ear to ear, and a smaller one goes around the chignon.
    braid, count = [], 21
    for index in range(count):
        angle = math.radians(-88 + 176 * index / (count - 1))
        slope = arch(min(angle + 0.05, math.pi / 2)) - arch(max(angle - 0.05, -math.pi / 2))
        place = Matrix.Translation(arch(angle)) @ Matrix.Rotation(math.atan2(slope.y, slope.x), 4, "Z")
        place = place @ turn(26 if index % 2 else -26, "Y")
        braid.append(((-0.062, -0.07, -0.125), (0.062, 0.07, 0.125), strands[index % 2], place))
    for index in range(14):
        angle = 360 * index / 14
        place = move(0.02, 1.2, -0.3) @ turn(angle, "Y") @ move(0, 0, 0.3) @ turn(24 if index % 2 else -24, "Z")
        braid.append(((-0.065, -0.05, -0.055), (0.065, 0.05, 0.055), strands[index % 2], place))
    model("Braid", braid, 0.02)

    chignon = []
    for index, half in enumerate((0.25, 0.31, 0.31, 0.25, 0.16)):
        chignon += rounded((0.02, -0.3), half, 1.13 + index * 0.08, 1.21 + index * 0.08, root, 0.7)
    model("Chignon", chignon, 0.016)


def build_dahlia():
    """Rings of petals that close toward the heart of the flower."""
    heart = material("Heart", "E2789A")
    # Each ring, from the outside: petals, where they start and end, half of their width, height, and how far they close.
    rings = [
        (12, 0.1, 0.42, 0.082, 0.0, 10, material("Petal0", "7E0F26")),
        (12, 0.09, 0.34, 0.07, 0.05, 24, material("Petal1", "9B1730")),
        (9, 0.07, 0.25, 0.062, 0.085, 40, material("Petal2", "B42440")),
        (6, 0.045, 0.16, 0.048, 0.11, 58, material("Petal3", "C73A5C")),
    ]
    facing = Vector((-0.62, 0.36, 0.7)).normalized()
    base = Matrix.Translation(Vector((-0.56, 0.99, 0.36)) + facing * 0.05)
    base = base @ facing.to_track_quat("Z", "Y").to_matrix().to_4x4()
    petals = [((-0.04, -0.04, 0.1), (0.04, 0.04, 0.22), heart, base @ turn(45, "Z"))]
    for ring, (count, start, end, half, height, closed, surface) in enumerate(rings):
        length, side = end - start - half, half * 0.98 / math.sqrt(2)
        for index in range(count):
            place = base @ turn(360 * (index + ring % 2 / 2) / count, "Z") @ move(start, 0, height) @ turn(-closed, "Y")
            petals.append(((0, -half * 0.98, -0.018), (length, half * 0.98, 0.018), surface, place))
            # A square on its corner gives the petal its point.
            point = place @ move(length, 0, 0) @ turn(45, "Z")
            petals.append(((-side, -side, -0.017), (side, side, 0.0175), surface, point))
    model("Dahlia", petals, 0.007)


def build_jewels():
    """The emerald earrings, and the collar with its brooch."""
    gold = material("Gold", "DDAE55", roughness=0.3, metallic=0.25)
    emerald = material("Emerald", "17A06A", 0.12, roughness=0.15)
    emerald_light = material("EmeraldLight", "7FE8B0", 0.1, roughness=0.15)
    lace = material("Lace", "FAF3EC")
    velvet = material("Velvet", "3A1526")

    jewels = []
    for side in (-1, 1):
        place = move(side * 0.43, -0.03, 0.3)
        jewels += [
            ((-0.025, -0.02, -0.025), (0.025, 0.06, 0.025), gold, place),
            ((-0.045, -0.13, -0.045), (0.045, -0.02, 0.045), emerald, place @ turn(45, "Y")),
            ((-0.022, -0.17, -0.022), (0.022, -0.13, 0.022), gold, place),
        ]
    jewels += rounded((0, 0), 0.22, -0.25, -0.16, velvet)
    jewels += rounded((0, 0), 0.235, -0.275, -0.245, gold)
    jewels += rounded((0, 0), 0.32, -0.335, -0.27, lace)
    jewels += rounded((0, 0), 0.41, -0.4, -0.33, lace)
    jewels += rounded((0, 0), 0.37, -0.46, -0.395, velvet)
    brooch = move(0, -0.34, 0.43) @ turn(45, "Z")
    jewels += [
        ((-0.1, -0.1, -0.06), (0.1, 0.1, 0.01), gold, brooch),
        ((-0.07, -0.07, 0.0), (0.07, 0.07, 0.035), emerald, brooch),
        ((-0.07, 0.0, 0.035), (0.0, 0.07, 0.04), emerald_light, brooch),
    ]
    model("Jewels", jewels, 0.008)


def build_head():
    build_face()
    build_hair()
    build_dahlia()
    build_jewels()


def build_chunks():
    """Chunks as slabs, with a column of blocks per component and a row per entity. One row is lit."""
    slab = material("Slab", "3A2A48")
    lit = material("Lit", "3CCB8C", 0.25)
    colors = [material(f"Column{index}", code) for index, code in enumerate(("B5344E", "F4EFEE", "7A2440", "E3A3AC"))]
    layouts = [(0, 1, 2, 3), (0, 3, 1), (0, 2, 1, 3), (0, 1, 3)]
    rows, blocks, slabs = 7, [], []
    for chunk, columns in enumerate(layouts):
        left, back = (chunk % 2) * 5.0, (chunk // 2) * 8.2
        slabs.append(((left - 0.7, -0.35, back - 0.7), (left + len(columns) - 0.3, 0, back + rows - 0.3), slab))
        for row in range(rows):
            chosen = chunk == 0 and row == 4
            for column, color in enumerate(columns):
                height = 0.8 if chosen else (0.34, 0.62, 0.22, 0.46)[color]
                low = (left + column - 0.36, 0, back + row - 0.36)
                high = (left + column + 0.36, height, back + row + 0.36)
                blocks.append((low, high, lit if chosen else colors[color]))
    model("Slabs", slabs, 0.05)
    model("Blocks", blocks, 0.05)


def light(name, energy, angle, direction, color):
    data = bpy.data.lights.new(name, "SUN")
    data.energy, data.angle, data.color = energy, angle, color
    result = bpy.data.objects.new(name, data)
    result.rotation_euler = Vector(direction).to_track_quat("Z", "Y").to_euler()
    bpy.context.scene.collection.objects.link(result)


def render(path, size, target, scale, yaw, elevation):
    scene = bpy.context.scene
    camera = bpy.data.cameras.new("Camera")
    camera.type = "ORTHO"
    camera.ortho_scale = scale
    view = bpy.data.objects.new("Camera", camera)
    yaw, elevation = math.radians(yaw), math.radians(elevation)
    toward = Vector((math.sin(yaw) * math.cos(elevation), -math.cos(yaw) * math.cos(elevation), math.sin(elevation)))
    place = Matrix.Translation(Vector(target) + toward * 40)
    view.matrix_world = place @ toward.to_track_quat("Z", "Y").to_matrix().to_4x4()
    scene.collection.objects.link(view)
    scene.camera = view

    light("Sun", 2.25, 0.15, (-0.45, -0.75, 0.9), (1.0, 0.95, 0.88))
    light("Rim", 0.8, 0.3, (0.9, -0.2, 0.3), (0.85, 0.85, 1.0))
    scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    background = next(node for node in scene.world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (0.86, 0.82, 0.95, 1.0)
    background.inputs["Strength"].default_value = 0.55

    scene.render.engine = "CYCLES"
    scene.cycles.samples = 96
    scene.view_settings.view_transform = "Standard"
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def main():
    directory = Path(sys.argv[sys.argv.index("--") + 1])
    bpy.context.preferences.filepaths.save_version = 0

    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_chunks()
    render(directory / "chunks.png", 1280, (3.6, -6.9, 0), 18, 45, 35)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    build_head()
    render(directory / "mark.png", 1024, (0, 0, 0.53), 2.34, -24, 12)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(directory / "mark.blend"))


main()
