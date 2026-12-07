"""Fit the Tripo arch to the northern VS04 ruin clearing and export three visual LODs."""

import json
import shutil
import subprocess
from math import pi
from pathlib import Path
from tempfile import TemporaryDirectory

import bpy
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/Blender/Environment/NorthRuinStyleSample"
UNITY = ROOT / "VS01/Assets/_Game/Art/Environment/NorthRuinStyleSample"
HEIGHT = 4.05


def select(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def mesh_report(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    uvs = mesh.uv_layers.active.uv
    degenerate = 0
    for triangle in mesh.loop_triangles:
        a, b, c = (uvs[index].vector for index in triangle.loops)
        if abs((b - a).cross(c - a)) < 1e-12:
            degenerate += 1
    return {
        "triangles": len(mesh.loop_triangles),
        "vertices": len(mesh.vertices),
        "uv_layers": len(mesh.uv_layers),
        "degenerate_uv_triangles": degenerate,
        "dimensions_m": [round(value, 3) for value in obj.dimensions],
        "min_z_m": round(min(vertex.co.z for vertex in mesh.vertices), 3),
    }


def save_blend(scene, output=SOURCE / "BrokenElvenArch.blend"):
    # Isolate the asset scene from any other files open in the interactive Blender.
    output = Path(output)
    with TemporaryDirectory(dir=output.parent) as folder:
        library = str(Path(folder) / "ArchScene.blend")
        bpy.data.libraries.write(library, {scene}, compress=True)
        expression = (
            "import bpy; bpy.context.preferences.filepaths.save_version = 0; "
            f"bpy.ops.wm.save_as_mainfile(filepath={str(output)!r}, compress=True)"
        )
        subprocess.run(
            [bpy.app.binary_path, "--background", library, "--python-exit-code", "1",
             "--python-expr", expression],
            check=True,
        )


def build():
    scene = bpy.data.scenes.new("VS04 · Broken elven arch")
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    visual = bpy.data.collections.new("Visual")
    scene.collection.children.link(visual)
    scene.collection.children.link(bpy.data.collections.new("Collision · intentionally empty"))
    bpy.ops.import_scene.gltf(filepath=str(SOURCE / "Tripo_Original.glb"))
    source, = [obj for obj in scene.objects if obj.type == "MESH"]
    mesh = source.data.copy()

    # Tripo delivered the front on +X. The Blender project uses -Y.
    mesh.transform(Matrix.Rotation(-pi / 2, 4, "Z") @ source.matrix_world)
    low = Vector(tuple(min(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    high = Vector(tuple(max(vertex.co[axis] for vertex in mesh.vertices) for axis in range(3)))
    pivot = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    mesh.transform(Matrix.Scale(HEIGHT / (high.z - low.z), 4) @ Matrix.Translation(-pivot))
    bpy.data.objects.remove(source, do_unlink=True)

    material, = mesh.materials
    material.name = "Arch_Stone"
    nodes = material.node_tree.nodes
    texture = next(node.image for node in nodes if node.type == "TEX_IMAGE")
    texture.name = "Arch_BaseColor"
    texture.file_format = "PNG"
    texture.save(filepath=str(SOURCE / "Arch_BaseColor.png"))
    texture.pack()
    shader = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .83
    shader.inputs["Metallic"].default_value = 0

    built = []
    for index, budget in enumerate((6800, 2620, 900)):
        name = f"Arch_LOD{index}"
        obj = bpy.data.objects.new(name, mesh.copy())
        obj.data.name = name
        visual.objects.link(obj)
        select(obj)
        modifier = obj.modifiers.new("Preserve arch and carved profile", "DECIMATE")
        modifier.ratio = budget / len(mesh.polygons)
        modifier.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        built.append(obj)

    select(built[0])
    for obj in built[1:]:
        obj.select_set(True)
    model = SOURCE / "BrokenElvenArch.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(model), use_selection=True, object_types={"MESH"},
        axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP",
    )
    shutil.copyfile(model, UNITY / model.name)
    shutil.copyfile(SOURCE / "Arch_BaseColor.png", UNITY / "Arch_BaseColor.png")
    report = {obj.name: mesh_report(obj) for obj in built}
    print(json.dumps(report, indent=2))
    (SOURCE / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    for obj in built[1:]:
        obj.hide_render = True
        obj.hide_set(True)
    save_blend(scene)


if __name__ == "__main__":
    build()
