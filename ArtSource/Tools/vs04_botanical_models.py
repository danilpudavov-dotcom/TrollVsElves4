"""Model six stylized woodland plants with three handmade LODs and one palette."""

import json
import math
import random
import runpy
from pathlib import Path

import bpy
from mathutils import Vector


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ArtSource/Blender/Environment/VS04ShopAndPlants/Plants"
TOOLS = runpy.run_path(str(Path(__file__).with_name("vs04_north_ruin_sample.py")))
PALETTES = [
    ((.21, .33, .064), (.56, .67, .20)), ((.27, .38, .075), (.70, .75, .24)),
    ((.13, .29, .096), (.47, .64, .22)), ((.27, .39, .061), (.63, .73, .24)),
    ((.63, .57, .33), (.99, .95, .77)), ((.61, .32, .073), (.98, .78, .29)),
    ((.55, .28, .31), (.91, .59, .66)), ((.34, .24, .061), (.78, .59, .16)),
]
NAMES = ("MeadowTuft", "BroadSedge", "WoodlandFern", "GreenRosette", "IvoryBlossoms", "GoldenBlossoms")


class Mesh:
    def __init__(self):
        self.verts, self.uv, self.faces = [], [], []

    def piece(self, vertices, faces, tone, gradients, horizontal):
        start = len(self.verts)
        self.verts.extend(vertices)
        self.faces.extend(tuple(start + i for i in face) for face in faces)
        self.uv.extend(((tone + u) / len(PALETTES), .04 + t * .92) for u, t in zip(horizontal, gradients))

    def leaf(self, root, angle, reach, height, width, tone, segments, droop=.0):
        axis = Vector((math.cos(angle), math.sin(angle), 0))
        side = Vector((-axis.y, axis.x, 0))
        origin = Vector(root)
        vertices, gradients = [], []
        for i in range(segments + 1):
            t = i / segments
            center = origin + axis * (reach * t ** 1.65)
            center.z += height * math.sin(t * math.pi * .5) - droop * t ** 3
            span = max(.035, math.sin(math.pi * (.075 + .925 * t)) ** .79) * width
            vertices.extend((center - side * span, center + Vector((0, 0, span * .27)), center + side * span))
            gradients.extend((t * .82, t, t * .94))
        faces = []
        for i in range(segments):
            row = i * 3
            faces.extend(((row, row + 3, row + 4, row + 1), (row + 1, row + 4, row + 5, row + 2)))
        self.piece(vertices, faces, tone, gradients, (.16, .50, .84) * (segments + 1))

    def bloom(self, center, petals, radius, tone, rotation):
        x, y, z = center
        vertices = [(x, y, z + .016)]
        for i in range(petals * 2):
            angle = rotation + i * math.pi / petals
            distance = radius * (1 if i % 2 == 0 else .54)
            vertices.append((x + math.cos(angle) * distance, y + math.sin(angle) * distance, z))
        self.piece(vertices, [(0, 1 + i, 1 + (i + 1) % (petals * 2)) for i in range(petals * 2)],
                   tone, [.70 + (vertex[1] - y) / radius * .28 for vertex in vertices],
                   [.5 + (vertex[0] - x) / radius * .34 for vertex in vertices])
        self.piece([(x + math.cos(i * math.pi / 3) * radius * .32,
                     y + math.sin(i * math.pi / 3) * radius * .32, z + .019) for i in range(6)],
                   [tuple(range(6))], 7, [.78 + .11 * math.sin(i * math.pi / 3) for i in range(6)],
                   [.5 + .18 * math.cos(i * math.pi / 3) for i in range(6)])

    def make_object(self, name, collection, material):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.verts, [], self.faces)
        mesh.update()
        layer = mesh.uv_layers.new(name="Palette")
        for loop in mesh.loops:
            layer.uv[loop.index].vector = self.uv[loop.vertex_index]
        for face in mesh.polygons:
            face.use_smooth = True
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        mesh.materials.append(material)
        return obj


def palette():
    image = bpy.data.images.new("PlantsPalette", 128, 64, alpha=False)
    image.colorspace_settings.name = "sRGB"
    pixels = []
    for y in range(64):
        t = (y / 63) ** .68
        for x in range(128):
            low, high = PALETTES[x // 16]
            pixels.extend([*(a + (b - a) * t for a, b in zip(low, high)), 1.0])
    image.pixels[:] = pixels
    image.file_format = "PNG"
    image.save(filepath=str(OUT / "PlantsPalette.png"))
    image.pack()
    material = bpy.data.materials.new("VS04 Plants")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    texture = nodes.new("ShaderNodeTexImage")
    texture.image = image
    bsdf = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = .78
    material.node_tree.links.new(texture.outputs["Color"], bsdf.inputs["Base Color"])
    return material


def model(kind, lod):
    rng = random.Random(2016 + NAMES.index(kind) * 594)
    mesh = Mesh()
    segments = (5, 3, 2)[lod]
    if kind == "WoodlandFern":
        for i in range((8, 6, 4)[lod]):
            angle = i * 2.4
            axis = Vector((math.cos(angle), math.sin(angle), 0))
            reach, height = rng.uniform(.38, .66), rng.uniform(.37, .63)
            mesh.leaf((0, 0, 0), angle, reach, height, .028, 2, segments, .19)
            for j in range((6, 4, 3)[lod]):
                t = (j + 1) / ((6, 4, 3)[lod] + 1)
                root = axis * reach * t ** 1.65
                root.z = height * math.sin(t * math.pi * .5) - .19 * t ** 3
                for flank in (-1, 1):
                    mesh.leaf(root, angle + flank * 1.03, .11 * (1.3 - t), .064,
                              .033 * (1.5 - t), (i + j) % 4, 2, .024)
        return mesh
    if kind.endswith("Blossoms"):
        tone = 4 if kind.startswith("Ivory") else 5
        for i in range((8, 5, 3)[lod]):
            angle = i * 2.4
            x, y = math.cos(angle) * rng.uniform(.06, .30), math.sin(angle) * rng.uniform(.06, .30)
            height = rng.uniform(.16, .40)
            mesh.leaf((x, y, 0), angle, .006, height, .010, 2, 2)
            mesh.leaf((x, y, height * .32), angle + .68, .11, .073, .027, 3, 2)
            mesh.bloom((x, y, height), 5, rng.uniform(.045, .081), tone, angle)
        return mesh

    count, spread, tall, blade = {
        "MeadowTuft": ((17, 11, 6), .25, .30, .047),
        "BroadSedge": ((13, 9, 6), .38, .75, .079),
        "GreenRosette": ((14, 9, 6), .35, .29, .127),
    }[kind]
    for i in range(count[lod]):
        angle = i * 2.4
        offset = rng.uniform(.015, .10)
        start = (math.cos(angle) * offset, math.sin(angle) * offset, 0)
        mesh.leaf(start, angle, spread * rng.uniform(.49, 1.0), tall * rng.uniform(.55, 1),
                  blade * rng.uniform(.64, 1), i % 4, segments,
                  tall * (.38 if kind == "GreenRosette" else .19))
    return mesh


def build():
    OUT.mkdir(parents=True, exist_ok=True)
    scene = bpy.data.scenes.new("VS04 · Woodland plants")
    bpy.context.window.scene = scene
    material = palette()
    report, levels = {}, []
    for index, name in enumerate(NAMES):
        collection = bpy.data.collections.new(name + " · Visual")
        scene.collection.children.link(collection)
        for lod in range(3):
            obj = model(name, lod).make_object(f"{name}_LOD{lod}", collection, material)
            levels.append(obj)
            report[obj.name] = TOOLS["mesh_report"](obj)
    TOOLS["select"](levels[0])
    for obj in levels[1:]:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT / "WoodlandPlants.fbx"), use_selection=True,
        object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    for index, obj in enumerate(levels):
        obj.location = ((index // 3) % 3 * 1.45 - 1.45, (index // 3) // 3 * 1.6, 0)
        if index % 3:
            obj.hide_set(True)
            obj.hide_render = True
    (OUT / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    TOOLS["save_blend"](scene, OUT / "WoodlandPlants.blend")
    print("PLANT MODELS", {name: data["triangles"] for name, data in report.items()})


if __name__ == "__main__":
    build()
