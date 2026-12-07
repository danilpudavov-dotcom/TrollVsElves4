"""Bake the Tripo fir onto a shared UV atlas and export five game tree LOD sets."""

import math
import shutil
from pathlib import Path

import bmesh
import bpy
import numpy as np


ROOT = Path(__file__).resolve().parents[2]
ENV = ROOT / "ArtSource/Blender/Environment"
FOREST = ENV / "ForestRefit"
DELIVERY = ROOT / "VS01/Assets/_Game/Art/Environment/ForestRefit"


def activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def simplify(obj, budget):
    activate(obj)
    modifier = obj.modifiers.new("Preserve canopy silhouette", "DECIMATE")
    modifier.ratio = min(1, budget / len(obj.data.polygons))
    modifier.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier=modifier.name)


def coordinates(mesh):
    buf = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", buf)
    return buf.reshape(-1, 3)


def update_coordinates(obj, positions):
    obj.data.vertices.foreach_set("co", np.ascontiguousarray(positions, np.float32).ravel())
    obj.data.update()


def make_fir():
    bpy.ops.import_scene.gltf(filepath=str(FOREST / "Source/Fir_Tripo.glb"))
    high = next(obj for obj in bpy.context.scene.objects if obj.type == "MESH")
    positions = coordinates(high.data) @ np.asarray(high.matrix_world.to_3x3()).T
    ground = positions[:, 2].min()
    trunk = positions[positions[:, 2] < ground + np.ptp(positions[:, 2]) * .05]
    positions = (positions - (*np.median(trunk[:, :2], axis=0), ground)) * 8.8 / np.ptp(positions[:, 2])
    high.matrix_world.identity()
    update_coordinates(high, positions)
    original = high.data.materials[0]
    nodes = original.node_tree.nodes
    links = original.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    output = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
    images = {im.name.split("_")[0]: im for im in bpy.data.images if im.packed_file}

    fir = high.copy()
    fir.data = high.data.copy()
    bpy.context.scene.collection.objects.link(fir)
    bm = bmesh.new()
    bm.from_mesh(fir.data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00018)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(fir.data)
    bm.free()
    simplify(fir, 3800)
    for poly in fir.data.polygons:
        poly.use_smooth = True
    while fir.data.uv_layers:
        fir.data.uv_layers.remove(fir.data.uv_layers[0])
    fir.data.uv_layers.new(name="Fir Atlas")
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(59), island_margin=.009)
    bpy.ops.object.mode_set(mode="OBJECT")

    material = bpy.data.materials.new("M_Valley_Fir")
    material.use_nodes = True
    fir.data.materials.clear()
    fir.data.materials.append(material)
    for poly in fir.data.polygons:
        poly.material_index = 0
    target = material.node_tree.nodes.new("ShaderNodeTexImage")
    material.node_tree.nodes.active = target
    emission = nodes.new("ShaderNodeEmission")
    tex = nodes.new("ShaderNodeTexImage")
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 1
    scene.render.bake.use_selected_to_active = True
    scene.render.bake.cage_extrusion = .12
    scene.render.bake.max_ray_distance = .48
    scene.render.bake.margin = 12
    high.select_set(True)
    baked = {}
    for key, name, mode in (("Color", "Fir_BaseColor", "EMIT"), ("NormalGL", "Fir_Normal", "NORMAL")):
        image = bpy.data.images.new(name, 2048, 2048)
        if mode == "NORMAL":
            image.colorspace_settings.name = "Non-Color"
            links.new(shader.outputs[0], output.inputs["Surface"])
        else:
            tex.image = images[key]
            links.new(tex.outputs["Color"], emission.inputs["Color"])
            links.new(emission.outputs[0], output.inputs["Surface"])
        target.image = image
        bpy.ops.object.bake(type=mode)
        filename = name + ".png"
        image.filepath_raw = str(FOREST / "Textures" / filename)
        image.file_format = "PNG"
        image.save()
        image.pack()
        shutil.copyfile(image.filepath_raw, DELIVERY / "Textures" / filename)
        baked[mode] = image

    target.image = baked["EMIT"]
    mat_nodes = material.node_tree.nodes
    mat_links = material.node_tree.links
    bsdf = next(n for n in mat_nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = .83
    normal_tex = mat_nodes.new("ShaderNodeTexImage")
    normal_tex.image = baked["NORMAL"]
    normal = mat_nodes.new("ShaderNodeNormalMap")
    normal.inputs["Strength"].default_value = .65
    mat_links.new(target.outputs["Color"], bsdf.inputs["Base Color"])
    mat_links.new(normal_tex.outputs["Color"], normal.inputs["Color"])
    mat_links.new(normal.outputs[0], bsdf.inputs["Normal"])
    bpy.data.objects.remove(high, do_unlink=True)
    return fir


def fit(obj, width, height, depth, young=False):
    p = coordinates(obj.data)
    h = (p[:, 2] - p[:, 2].min()) / np.ptp(p[:, 2])
    if young:
        p[:, :2] *= (.79 + .18 * h)[:, None]
        p[:, 0] += .35 * h**2
        h = h**.89
    p[:, 0] *= width / np.ptp(p[:, 0])
    p[:, 1] *= depth / np.ptp(p[:, 1])
    p[:, 2] = h * height
    update_coordinates(obj, p)


def copy_mesh(obj, collection, name):
    copy = bpy.data.objects.new(name, obj.data.copy())
    copy.data.name = name
    collection.objects.link(copy)
    return copy


def build():
    for folder in (FOREST / "Textures", FOREST / "FBX", DELIVERY / "Textures"):
        folder.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = "Valley · Forest assets"
    scene.unit_settings.system = "METRIC"
    fir = make_fir()
    with bpy.data.libraries.load(str(ENV / "Trees/Oak/Oak_Family.blend"), link=False) as (source, target):
        target.objects = [name for name in source.objects if name.startswith("Oak_")]
    sources = {obj.name: obj for obj in target.objects}
    trees = (
        ("pine_adult", 5.5, 9.0, 5.3, None),
        ("pine_young", 3.2, 5.2, 3.15, None),
        ("oak_adult", 6.7, 8.3, 6.45, "Oak_01_Default"),
        ("oak_young", 4.0, 5.0, 3.8, "Oak_02_Young"),
        ("oak_spread", 7.8, 7.3, 7.25, "Oak_03_Ancient"),
    )
    export = []
    for name, width, height, depth, source in trees:
        collection = bpy.data.collections.new(name)
        scene.collection.children.link(collection)
        for lod, budget in enumerate((3800, 1500, 420)):
            label = f"{name}_LOD{lod}"
            obj = copy_mesh(sources[f"{source}_LOD{lod}"] if source else fir, collection, label)
            if source is None and lod:
                simplify(obj, budget)
            fit(obj, width, height, depth, name == "pine_young")
            export.append(obj)
            print(label, len(obj.data.polygons), flush=True)
    bpy.data.objects.remove(fir, do_unlink=True)
    for obj in sources.values():
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.ops.object.select_all(action="DESELECT")
    for obj in export:
        obj.select_set(True)
    path = FOREST / "FBX/ValleyForest.fbx"
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True,
        bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")
    shutil.copyfile(path, DELIVERY / path.name)
    for index, obj in enumerate(export):
        obj.location = (index//3 * 10, 0, 0)
        if index % 3:
            obj.hide_set(True)
            obj.hide_render = True
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(FOREST / "ValleyForest.blend"))


if __name__ == "__main__":
    build()
