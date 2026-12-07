"""Fit the reference models to the existing VS04 visual envelopes."""

import json
import runpy
import subprocess
from math import radians
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[2]
PACK = ROOT / "ArtSource/Blender/Environment/VS04ReferencePack"
ARCH_TOOLS = runpy.run_path(str(Path(__file__).with_name("vs04_north_ruin_sample.py")))
select = ARCH_TOOLS["select"]
mesh_report = ARCH_TOOLS["mesh_report"]

# Dimensions are the existing VS04 assets expressed in Blender X, Y, Z.
ASSETS = {
    "RuinPillar": ((.916, .910, 3.168), (3000, 1150, 400)),
    "MossBoulder": ((2.383, 2.244, 1.547), (2200, 850, 300)),
    "ElfRuinWall": ((2.948, .812, 2.170), (5000, 1900, 650)),
    "Bush": ((2.609, 2.380, 1.065), (2400, 900, 320)),
    "RuinArch": ((4.149, 1.654, 3.646), (6800, 2620, 900)),
}


def build_asset(scene, name, envelope, budgets, yaw):
    collection = bpy.data.collections.new(name + " · Visual")
    scene.collection.children.link(collection)
    asset = PACK / name
    asset.mkdir(exist_ok=True)
    original = asset / "Tripo_Original.glb"
    if name == "RuinArch":
        original = PACK.parent / "NorthRuinStyleSample/Tripo_Original.glb"
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=str(original))
    imported = set(scene.objects) - before
    source, = [obj for obj in imported if obj.type == "MESH"]
    mesh = source.data.copy()
    mesh.transform(Matrix.Rotation(radians(yaw), 4, "Z") @ source.matrix_world)
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)

    low = Vector(tuple(min(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    high = Vector(tuple(max(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    pivot = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    # Allow mild remapping toward the envelope and preserve the generated profile.
    ratios = [target / measured for target, measured in zip(envelope, high - low)]
    safe = min(ratios)
    scale = Matrix.Diagonal(Vector((*[min(ratio, safe * 1.22) for ratio in ratios], 1)))
    mesh.transform(scale @ Matrix.Translation(-pivot))

    material, = mesh.materials
    material.name = name + "_Surface"
    nodes = material.node_tree.nodes
    texture = next(node.image for node in nodes if node.type == "TEX_IMAGE")
    texture_name = name + "_BaseColor"
    texture.name = texture_name
    texture.file_format = "PNG"
    texture.save(filepath=str(asset / (texture_name + ".png")))
    texture.pack()
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .83
    shader.inputs["Metallic"].default_value = 0

    levels = []
    for index, budget in enumerate(budgets):
        label = f"{name}_LOD{index}"
        obj = bpy.data.objects.new(label, mesh.copy())
        obj.data.name = label
        collection.objects.link(obj)
        select(obj)
        modifier = obj.modifiers.new("Preserve silhouette", "DECIMATE")
        modifier.ratio = min(1, budget / len(mesh.polygons))
        modifier.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        ground = min(vertex.co.z for vertex in obj.data.vertices)
        obj.data.transform(Matrix.Translation((0, 0, -ground)))
        levels.append(obj)

    select(levels[0])
    for obj in levels[1:]:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=str(asset / (name + ".fbx")), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP",
    )
    report = {obj.name: mesh_report(obj) for obj in levels}
    (asset / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    for obj in levels[1:]:
        obj.hide_render = True
        obj.hide_set(True)
    return levels[0], report


def build():
    scene = bpy.data.scenes.new("VS04 · Reference Pack")
    bpy.context.window.scene = scene
    scene.collection.children.link(bpy.data.collections.new("Collision · terrain remains authoritative"))
    report = {}
    for index, (name, (envelope, budgets)) in enumerate(ASSETS.items()):
        model, report[name] = build_asset(scene, name, envelope, budgets, -90)
        for obj in model.users_collection[0].objects:
            obj.location.x = (index - (len(ASSETS) - 1) / 2) * 4
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type == "VIEW_3D":
                view = area.spaces.active.region_3d
                view.view_location = (0, 0, 1)
                view.view_distance = 19
                view.view_rotation = Vector((-.28, 1, -.36)).to_track_quat("-Z", "Y")
    print(json.dumps(report))

    output = str(PACK / "VS04ReferencePack.blend")
    with TemporaryDirectory(dir=PACK) as folder:
        library = str(Path(folder) / "PackScene.blend")
        bpy.data.libraries.write(library, {scene}, compress=True)
        expression = (
            "import bpy; bpy.context.preferences.filepaths.save_version = 0; "
            f"bpy.ops.wm.save_as_mainfile(filepath={output!r}, compress=True)"
        )
        subprocess.run(
            [bpy.app.binary_path, "--background", library, "--python-exit-code", "1",
             "--python-expr", expression], check=True,
        )


if __name__ == "__main__":
    build()
