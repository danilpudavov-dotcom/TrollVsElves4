"""Fit the four Tripo trees to VS04 and prepare three LODs per silhouette."""

import json
import math
import os
import runpy
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/Blender/Environment/VS04ForestTerrace"
OUT = Path(os.environ.get("VS04_FOREST_OUTPUT", SOURCE))
TOOLS = runpy.run_path(str(Path(__file__).with_name("vs04_north_ruin_sample.py")))
FAMILIES = {
    "AncientOak": (
        ("AncientOak", (6.70, 6.42, 7.30), (4400, 1700, 530)),
        ("GroveOak", (6.12, 5.75, 7.72), (3900, 1460, 520)),
    ),
    "YoungFir": (("YoungFir", (3.15, 2.60, 5.15), (2600, 1000, 315)),),
    "OliveTree": (("OliveTree", (3.45, 3.05, 5.0), (2700, 1060, 620)),),
    "LayeredFir": (("LayeredFir", (5.42, 4.75, 8.57), (3850, 1510, 470)),),
}


def load_tree(scene, family):
    before = set(scene.objects)
    asset = OUT / family
    asset.mkdir(parents=True, exist_ok=True)
    bpy.ops.import_scene.gltf(filepath=str(SOURCE / family / "Tripo_Original.glb"))
    imported = set(scene.objects) - before
    raw, = [obj for obj in imported if obj.type == "MESH"]
    mesh = raw.data.copy()
    mesh.transform(raw.matrix_world)
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00052)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    material, = mesh.materials
    material.name = family + "_Tree"
    nodes = material.node_tree.nodes
    image_node = next(node for node in nodes if node.type == "TEX_IMAGE")
    image_node.image.file_format = "PNG"
    color = asset / (family + "_BaseColor.png")
    image_node.image.save(filepath=str(color))
    image_node.image = bpy.data.images.load(str(color), check_existing=False)
    image_node.image.pack()
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .79
    shader.inputs["Metallic"].default_value = 0
    return mesh


def fit_tree(mesh, size):
    low = Vector(tuple(min(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
    high = Vector(tuple(max(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
    if high.y - low.y > high.x - low.x:
        mesh.transform(Matrix.Rotation(-math.pi * .5, 4, "Z"))
        low = Vector(tuple(min(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
        high = Vector(tuple(max(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
    root = [vertex.co for vertex in mesh.vertices if vertex.co.z < low.z + (high.z - low.z) * .14]
    middle = sum(root, Vector()) / len(root)
    pivot = Vector((middle.x, middle.y, low.z))
    # A single scale keeps the authored leaf and bark texel proportions.
    scale = min(target / span for target, span in zip(size, high - low))
    mesh.transform(Matrix.Scale(scale, 4) @ Matrix.Translation(-pivot))


def make_tree(scene, prototype, name, size, budgets):
    collection = bpy.data.collections.new(name + " · Visual")
    scene.collection.children.link(collection)
    mesh = prototype.copy()
    fit_tree(mesh, size)
    levels = []
    for index, budget in enumerate(budgets):
        label = f"{name}_LOD{index}"
        obj = bpy.data.objects.new(label, mesh.copy())
        obj.data.name = label
        collection.objects.link(obj)
        TOOLS["select"](obj)
        reduce = obj.modifiers.new("Preserve canopy and roots", "DECIMATE")
        reduce.ratio = min(1.0, budget / len(mesh.polygons))
        reduce.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=reduce.name)
        if index == 2 and len(obj.data.polygons) > budget * 1.28:
            prune_small_leaf_islands(obj.data, budget)
            if len(obj.data.polygons) > budget * 1.28:
                simplify = obj.modifiers.new("Merge nearly coplanar foliage", "DECIMATE")
                simplify.decimate_type = "DISSOLVE"
                simplify.angle_limit = math.radians(24)
                simplify.use_dissolve_boundaries = True
                simplify.delimit = {"MATERIAL"}
                bpy.ops.object.modifier_apply(modifier=simplify.name)
                triangulate = obj.modifiers.new("Triangulate the far silhouette", "TRIANGULATE")
                bpy.ops.object.modifier_apply(modifier=triangulate.name)
        ground = min(vertex.co.z for vertex in obj.data.vertices)
        obj.data.transform(Matrix.Translation((0, 0, -ground)))
        levels.append(obj)
    return levels


def prune_small_leaf_islands(mesh, budget):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    remaining = set(bm.verts)
    components = []
    extremes = {
        max(remaining, key=lambda vertex: sign * vertex.co[axis])
        for axis in range(3) for sign in (-1, 1)
    }
    while remaining:
        seed = remaining.pop()
        stack, island = [seed], [seed]
        faces = set()
        while stack:
            vertex = stack.pop()
            faces.update(vertex.link_faces)
            for edge in vertex.link_edges:
                other = edge.other_vert(vertex)
                if other in remaining:
                    remaining.remove(other)
                    stack.append(other)
                    island.append(other)
        area = sum(face.calc_area() for face in faces)
        components.append((not extremes.isdisjoint(island), area, len(faces), island))
    components.sort(key=lambda item: (item[0], item[1]), reverse=True)
    kept, remove = 0, []
    for protected, _, count, island in components:
        if protected or kept < budget:
            kept += count
        else:
            remove.extend(island)
    bmesh.ops.delete(bm, geom=remove, context="VERTS")
    bm.to_mesh(mesh)
    bm.free()


def build():
    scene = bpy.data.scenes.new("VS04 · New forest trees")
    bpy.context.window.scene = scene
    scene.collection.children.link(bpy.data.collections.new("Collision · separate gameplay terrain"))
    report, preview = {}, []
    for family, settings in FAMILIES.items():
        base = load_tree(scene, family)
        levels = []
        for name, size, budgets in settings:
            model = make_tree(scene, base, name, size, budgets)
            levels.extend(model)
            preview.append(model)
            report.update((obj.name, TOOLS["mesh_report"](obj)) for obj in model)
        TOOLS["select"](levels[0])
        for obj in levels[1:]:
            obj.select_set(True)
        bpy.ops.export_scene.fbx(filepath=str(OUT / family / (family + ".fbx")),
            use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
            apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, bake_anim=False,
            mesh_smooth_type="FACE", path_mode="STRIP")
    for index, model in enumerate(preview):
        for lod, obj in enumerate(model):
            obj.location.x = (index - 2) * 7
            if lod:
                obj.hide_set(True)
                obj.hide_render = True
    (OUT / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    TOOLS["save_blend"](scene, OUT / "VS04ForestTerrace.blend")
    print("Forest LODs:", {name: data["triangles"] for name, data in report.items()})


if __name__ == "__main__":
    build()
