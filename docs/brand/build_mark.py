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


def material(name, code, emission=0.0):
    color = [linear(int(code[i : i + 2], 16) / 255) for i in (0, 2, 4)] + [1.0]
    result = bpy.data.materials.new(name)
    result.use_nodes = True
    shader = next(node for node in result.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value = color
    shader.inputs["Emission Color"].default_value = color
    shader.inputs["Emission Strength"].default_value = emission
    return result


def model(name, boxes, bevel):
    """Creates one object from (minimum, maximum, material) boxes."""
    vertices, faces, slots, materials = [], [], [], []
    for low, high, surface in boxes:
        if surface not in materials:
            materials.append(surface)
        start = len(vertices)
        for x in (low[0], high[0]):
            for y in (-high[2], -low[2]):
                for z in (low[1], high[1]):
                    vertices.append((x, y, z))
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


def tapered(steps, back, front, surface):
    """A lock that narrows down to a point, from (left, right, bottom, top) steps."""
    return [((left, low, back), (right, high, front), surface) for left, right, low, high in steps]


def build_head():
    skin = material("Skin", "FBDDC2")
    skin_dark = material("SkinDark", "E0A58A")
    hair = material("Hair", "7F90DC")
    hair_dark = material("HairDark", "5661A8")
    white = material("White", "FFFFFF")
    iris = material("Iris", "3F74DA")
    iris_dark = material("IrisDark", "1B2C6E")
    iris_light = material("IrisLight", "8FDCF7")
    lash = material("Lash", "1B1D2B")
    blush = material("Blush", "F4B5A4")
    mouth = material("Mouth", "8A4038")
    felt = material("Felt", "3D3D49")
    cloth = material("Cloth", "F1E8DF")
    gold = material("Gold", "D3A354")

    head = [
        ((-0.5, 0.14, -0.45), (0.5, 1.0, 0.45), skin),
        ((-0.41, 0.0, -0.4), (0.41, 0.16, 0.45), skin),
        ((-0.27, -0.09, -0.35), (0.27, 0.02, 0.45), skin),
    ]
    model("Head", head, 0.012)

    eyes = [
        ((0.09, 0.22, 0.45), (0.37, 0.58, 0.46), white),
        ((0.12, 0.22, 0.46), (0.32, 0.57, 0.47), iris),
        ((0.12, 0.49, 0.47), (0.32, 0.57, 0.474), iris_dark),
        ((0.185, 0.34, 0.47), (0.255, 0.5, 0.474), iris_dark),
        ((0.12, 0.22, 0.47), (0.32, 0.3, 0.474), iris_light),
        ((0.07, 0.57, 0.45), (0.39, 0.61, 0.485), lash),
        ((0.37, 0.5, 0.45), (0.41, 0.6, 0.48), lash),
        ((0.29, 0.13, 0.45), (0.41, 0.17, 0.456), blush),
    ]
    face = mirrored(eyes)
    face += [((x, 0.47, 0.474), (x + 0.07, 0.54, 0.48), white) for x in (-0.31, 0.13)]
    face += [
        ((-0.06, 0.055, 0.45), (0.06, 0.08, 0.46), mouth),
        ((-0.02, 0.19, 0.45), (0.02, 0.225, 0.47), skin_dark),
    ]
    model("Face", face, 0.003)

    sides = [
        ((0.49, 0.3, -0.44), (0.6, 1.0, 0.36), hair),
        ((0.46, -0.1, -0.52), (0.62, 0.5, -0.1), hair_dark),
        # The locks that flick outward beside the eyes.
        ((0.58, 0.4, 0.14), (0.7, 0.6, 0.42), hair),
        ((0.68, 0.35, 0.18), (0.81, 0.49, 0.38), hair),
        ((0.79, 0.32, 0.22), (0.9, 0.4, 0.34), hair),
    ]
    # The locks that frame the face, one ending at the cheek and a longer one behind it.
    cheek = [(0.4, 0.61, 0.72, 1.0), (0.44, 0.61, 0.4, 0.73), (0.43, 0.56, 0.24, 0.41), (0.41, 0.5, 0.13, 0.25)]
    sides += tapered(cheek, 0.4, 0.53, hair)
    sides += tapered([(0.48, 0.63, 0.0, 0.7), (0.5, 0.62, -0.22, 0.01), (0.52, 0.6, -0.36, -0.21)], 0.24, 0.43, hair)
    # The braids: strands that alternate from one side to the other, down to a ribbon and a tuft.
    sides.append(((0.58, -0.4, -0.3), (0.76, 0.3, -0.12), hair_dark))
    for index in range(5):
        top, left = 0.26 - index * 0.13, 0.52 + (index % 2) * 0.07
        sides.append(((left, top - 0.115, -0.34), (left + 0.23, top, -0.06), hair))
    sides += [
        ((0.58, -0.445, -0.31), (0.76, -0.375, -0.09), cloth),
        ((0.6, -0.57, -0.29), (0.74, -0.44, -0.11), hair),
    ]
    locks = mirrored(sides)
    locks += [
        ((-0.57, -0.2, -0.58), (0.57, 1.0, -0.42), hair_dark),
        # The shadow of the hat over the fringe.
        ((-0.5, 0.86, 0.4), (0.5, 1.0, 0.5), hair_dark),
    ]
    # The longest locks of the fringe meet between the eyes.
    center = [(-0.2, 0.12, 0.78, 1.0), (-0.16, 0.1, 0.67, 0.79), (-0.12, 0.07, 0.57, 0.68), (-0.07, 0.05, 0.49, 0.58)]
    locks += tapered([*center, (-0.03, 0.03, 0.42, 0.5)], 0.44, 0.57, hair)
    locks += tapered([(-0.36, -0.24, 0.76, 1.0), (-0.33, -0.26, 0.67, 0.77)], 0.44, 0.54, hair)
    locks += tapered([(0.22, 0.33, 0.8, 1.0), (0.25, 0.31, 0.7, 0.81)], 0.44, 0.54, hair)
    model("Hair", locks, 0.012)

    hat = []
    # The brim is rounded by steps. Each one is a little higher than the last, so that no two faces overlap.
    for index, (across, along) in enumerate(((1.08, 0.42), (1.0, 0.64), (0.86, 0.8), (0.64, 0.92))):
        hat.append(((-across, 0.98 - index * 0.004, -along), (across, 1.04 + index * 0.004, along), felt))
    # The crown narrows and falls to one side.
    crown = [
        (0.53, 1.04, 1.11, 0.0, cloth),
        (0.51, 1.11, 1.23, 0.0, gold),
        (0.49, 1.23, 1.3, 0.0, cloth),
        (0.44, 1.3, 1.46, 0.0, felt),
        (0.36, 1.46, 1.62, 0.02, felt),
        (0.27, 1.62, 1.78, 0.06, felt),
        (0.18, 1.78, 1.92, 0.13, felt),
        (0.12, 1.84, 1.96, 0.28, felt),
        (0.07, 1.8, 1.89, 0.42, felt),
    ]
    for half, low, high, x, surface in crown:
        # Two crossed boxes cut the corners.
        inner = half * 0.76
        hat.append(((x - half, low, -inner), (x + half, high, inner), surface))
        hat.append(((x - inner, low - 0.003, -half), (x + inner, high + 0.003, half), surface))
    model("Hat", hat, 0.012)


def build_chunks():
    """Chunks as slabs, with a column of blocks per component and a row per entity. One row is lit."""
    slab = material("Slab", "2A3566")
    lit = material("Lit", "6FCBF2", 0.25)
    colors = [material(f"Column{index}", code) for index, code in enumerate(("6F84C6", "F4EFEE", "4D5C9C", "B9B4F2"))]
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
    light("Rim", 0.8, 0.3, (0.9, -0.2, 0.3), (0.75, 0.82, 1.0))
    scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    background = next(node for node in scene.world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (0.72, 0.76, 1.0, 1.0)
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
    render(directory / "mark.png", 1024, (0, 0, 0.68), 2.8, -24, 14)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(directory / "mark.blend"))


main()
