"""Fit the Tripo settlement meshes to their game footprints and export their LODs."""

import json
import math
import runpy
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ArtSource/Blender/Environment/VS04ShopAndPlants"
TOOLS = runpy.run_path(str(Path(__file__).with_name("vs04_north_ruin_sample.py")))
SPECS = {
    "TrollHut": ((4.86, 4.42, 3.72), (7100, 3400, 1450), 90),
    "CommonMarket": ((11.40, 3.92, 4.12), (7800, 3800, 1500), -90),
}


def remove_door_curtain(obj, collection, interior):
    outline = [(-.91, -.12), (.91, -.12)]
    outline.extend((.91 * math.cos(i * math.pi / 12), 1.42 + .59 * math.sin(i * math.pi / 12))
                   for i in range(13))
    vertices = [(x, y, z) for y in (-3.6, .25) for x, z in outline]
    count = len(outline)
    faces = [tuple(range(count)), tuple(range(2 * count - 1, count - 1, -1))]
    faces.extend((i, i + count, (i + 1) % count + count, (i + 1) % count) for i in range(count))
    mesh = bpy.data.meshes.new("Entrance shape")
    mesh.from_pydata(vertices, [], faces)
    cutter = bpy.data.objects.new("Entrance shape", mesh)
    collection.objects.link(cutter)
    mesh.materials.append(interior)
    obj.data.materials.append(interior)
    for data, epsilon in ((obj.data, .0002), (mesh, .00001)):
        bm = bmesh.new()
        bm.from_mesh(data)
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=epsilon)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(data)
        bm.free()
    TOOLS["select"](obj)
    modifier = obj.modifiers.new("Open arched doorway", "BOOLEAN")
    modifier.operation = "DIFFERENCE"
    modifier.solver = "EXACT"
    modifier.object = cutter
    modifier.use_hole_tolerant = True
    modifier.material_mode = "TRANSFER"
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.data.objects.remove(cutter, do_unlink=True)

    bm = bmesh.new()
    bm.from_mesh(obj.data)
    dark = list(obj.data.materials).index(interior)
    back = bm.faces.new([bm.verts.new((x * .985, .12, z)) for x, z in outline])
    back.material_index = dark
    bm.normal_update()
    uv = bm.loops.layers.uv.active
    for face in bm.faces:
        if face.material_index != dark:
            continue
        axis = max(range(3), key=lambda index: abs(face.normal[index]))
        u, v = [index for index in range(3) if index != axis]
        for loop in face.loops:
            point = loop.vert.co
            loop[uv].uv = (.5 + point[u] * .12, .5 + point[v] * .12)
    bm.to_mesh(obj.data)
    bm.free()


def build_asset(scene, name, size, budgets, rotation):
    asset = OUT / name
    collection = bpy.data.collections.new(name + " · Visual")
    scene.collection.children.link(collection)
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=str(asset / "Tripo_Original.glb"))
    imported = set(scene.objects) - before
    source, = [obj for obj in imported if obj.type == "MESH"]
    mesh = source.data.copy()
    mesh.transform(Matrix.Rotation(math.radians(rotation), 4, "Z") @ source.matrix_world)
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)
    low = Vector(tuple(min(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    high = Vector(tuple(max(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    pivot = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    scale = Matrix.Diagonal(Vector((*[target / current for target, current in zip(size, high - low)], 1)))
    mesh.transform(scale @ Matrix.Translation(-pivot))

    material, = mesh.materials
    material.name = name + "_Surface"
    nodes = material.node_tree.nodes
    texture = next(node.image for node in nodes if node.type == "TEX_IMAGE")
    texture.file_format = "PNG"
    texture.save(filepath=str(asset / (name + "_BaseColor.png")))
    texture.pack()
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .77
    shader.inputs["Metallic"].default_value = 0

    if name == "TrollHut":
        interior = bpy.data.materials.new("DoorInterior")
        interior.diffuse_color = (.067, .035, .017, 1)
        interior.use_nodes = True
        inside = next(node for node in interior.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
        inside.inputs["Base Color"].default_value = interior.diffuse_color
        inside.inputs["Roughness"].default_value = .96
        work = bpy.data.objects.new("Hut working mesh", mesh)
        collection.objects.link(work)
        remove_door_curtain(work, collection, interior)
        mesh = work.data
        bpy.data.objects.remove(work, do_unlink=True)

    levels, report = [], {}
    for index, budget in enumerate(budgets):
        label = f"{name}_LOD{index}"
        obj = bpy.data.objects.new(label, mesh.copy())
        obj.data.name = label
        collection.objects.link(obj)
        TOOLS["select"](obj)
        modifier = obj.modifiers.new("Preserve roof and post silhouettes", "DECIMATE")
        modifier.ratio = min(1, budget / len(mesh.polygons))
        modifier.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        ground = min(vertex.co.z for vertex in obj.data.vertices)
        obj.data.transform(Matrix.Translation((0, 0, -ground)))
        levels.append(obj)
        report[label] = TOOLS["mesh_report"](obj)

    TOOLS["select"](levels[0])
    for obj in levels[1:]:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(asset / (name + ".fbx")), use_selection=True,
        object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    for obj in levels[1:]:
        obj.hide_render = True
        obj.hide_set(True)
    (asset / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(name, [(obj.name, len(obj.data.polygons), [m.name for m in obj.data.materials]) for obj in levels])
    return collection


def build(names):
    scene = bpy.data.scenes.new("VS04 · Hut and market")
    bpy.context.window.scene = scene
    scene.collection.children.link(bpy.data.collections.new("Collision · separate in Unity"))
    for name in names:
        collection = build_asset(scene, name, *SPECS[name])
        for obj in collection.objects:
            obj.location.x = -12 if name == "TrollHut" and len(names) == 2 else 0
    TOOLS["save_blend"](scene, OUT / ("ShopAndHut.blend" if len(names) == 2 else names[0] + "_Draft.blend"))


if __name__ == "__main__":
    build(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else tuple(SPECS))
