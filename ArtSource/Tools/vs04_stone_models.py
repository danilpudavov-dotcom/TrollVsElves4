"""Fit the four Tripo stones and sculpt eight UV-preserving Blender variants."""

import json
import math
import runpy
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector


ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ArtSource/Blender/Environment/VS04StonePack"
TOOLS = runpy.run_path(str(Path(__file__).with_name("vs04_north_ruin_sample.py")))
FAMILIES = {
    "ForestBoulder": (
        ("ForestBoulder", (2.38, 2.24, 1.54), (2100, 780, 260)),
        ("ForestRidge", (2.60, 1.70, 1.46), (1550, 590, 190)),
        ("ForestFragments", (.95, .74, .40), (970, 360, 110)),
    ),
    "Wedge": (
        ("Wedge", (2.35, 1.86, 1.81), (1900, 690, 215)),
        ("WedgeSheared", (3.10, 1.88, 1.07), (1550, 570, 180)),
        ("WedgeChips", (1.10, .72, .40), (900, 315, 105)),
    ),
    "RiverSlab": (
        ("RiverSlab", (2.86, 1.53, .80), (1650, 620, 190)),
        ("RiverSteps", (2.83, 2.32, 1.16), (1600, 590, 185)),
        ("RiverShingle", (1.55, .81, .35), (890, 325, 105)),
    ),
    "SlateCrag": (
        ("SlateCrag", (2.42, 1.56, 2.58), (2350, 850, 275)),
        ("SlateTipped", (2.90, 1.80, 1.10), (1700, 630, 195)),
        ("SlateBroken", (2.32, 2.11, 2.23), (2100, 760, 250)),
    ),
}


def normalize(mesh, size):
    low = Vector(tuple(min(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
    high = Vector(tuple(max(vertex.co[i] for vertex in mesh.vertices) for i in range(3)))
    pivot = Vector(((low.x + high.x) / 2, (low.y + high.y) / 2, low.z))
    scale = Matrix.Diagonal(Vector((*[target / max(span, .001) for target, span in zip(size, high - low)], 1)))
    mesh.transform(scale @ Matrix.Translation(-pivot))


def source_mesh(scene, family):
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=str(OUT / family / "Tripo_Original.glb"))
    imported = set(scene.objects) - before
    source, = [obj for obj in imported if obj.type == "MESH"]
    mesh = source.data.copy()
    mesh.transform(source.matrix_world)
    for obj in imported:
        bpy.data.objects.remove(obj, do_unlink=True)

    spans = [max(v.co[i] for v in mesh.vertices) - min(v.co[i] for v in mesh.vertices) for i in (0, 1)]
    if spans[1] > spans[0]:
        mesh.transform(Matrix.Rotation(-math.pi / 2, 4, "Z"))
    normalize(mesh, (1, 1, 1))
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00086)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    material, = mesh.materials
    material.name = family + "_Stone"
    bsdf = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = .88
    bsdf.inputs["Metallic"].default_value = 0.0
    image_node = next(node for node in material.node_tree.nodes if node.type == "TEX_IMAGE")
    raw = image_node.image
    pixels = np.empty(raw.size[0] * raw.size[1] * 4, dtype=np.float32)
    raw.pixels.foreach_get(pixels)
    rgba = pixels.reshape((-1, 4))
    moss = np.clip((rgba[:, 1] - rgba[:, 2] - .095) / .16, 0, 1)
    rgba[:, :3] *= np.array((.93, .88, .97), dtype=np.float32) + moss[:, None] * np.array((.07, .12, .03))
    texture = bpy.data.images.new(family + "_BaseColor", raw.size[0], raw.size[1], alpha=False)
    texture.colorspace_settings.name = "sRGB"
    texture.pixels.foreach_set(np.ascontiguousarray(pixels))
    texture.file_format = "PNG"
    path = OUT / family / (family + "_BaseColor.png")
    texture.save(filepath=str(path))
    packed = bpy.data.images.load(str(path), check_existing=False)
    packed.pack()
    image_node.image = packed
    bpy.data.images.remove(texture)
    return mesh


def sculpt(mesh, name):
    for vertex in mesh.vertices:
        x, y, z = vertex.co
        if name == "ForestRidge":
            # Lower the outer shoulders around a raised, diagonal rib.
            rib = math.exp(-((y + .44 * x) / .31) ** 2)
            vertex.co = (x + .12 * z, y - .12 * z, z * (.54 + .46 * rib) + .09 * x)
        elif name == "WedgeSheared":
            # Remove the thin side of the rise and leave a broken transverse edge.
            cut = min(z, .53 + .43 * x - .26 * y)
            vertex.co = (x - .21 * max(z - .34, 0), y * (1 - .24 * z), cut)
        elif name == "RiverSteps":
            # Push one bed of stone out from below the upper ledge.
            step = 1 / (1 + math.exp(27 * (z - .49)))
            vertex.co = (x - .11 * step, y + .24 * step * (.70 + x), z + .15 * max(y, 0))
        elif name == "SlateTipped":
            vertex.co = (x + .36 * z, y + .16 * z, z * (.77 + .33 * x) + .12 * y)
        elif name == "SlateBroken":
            cap = .62 + .19 * math.tanh((x - .07) * 8) - .17 * y
            vertex.co = (x - .23 * z, y * (1 - .23 * z), min(z, cap))
        vertex.co.z = max(0, vertex.co.z)


def broken_pieces(base, collection, name):
    layouts = {
        "ForestFragments": ((-.21, .03, .61, .74, 13), (.27, -.12, .39, .53, -37), (.10, .25, .28, .37, 45)),
        "WedgeChips": ((-.17, .01, .61, .67, -11), (.26, -.15, .41, .47, 42), (.15, .24, .31, .49, -55)),
        "RiverShingle": ((-.23, -.05, .69, .58, 12), (.27, .12, .47, .71, -18), (-.12, .27, .36, .34, 42)),
    }
    parts = []
    for i, (x, y, scale, height, angle) in enumerate(layouts[name]):
        data = base.copy()
        sculpt(data, {"ForestFragments": "ForestRidge", "WedgeChips": "WedgeSheared", "RiverShingle": "RiverSteps"}[name])
        data.transform(Matrix.Translation((x, y, 0)) @ Matrix.Rotation(math.radians(angle), 4, "Z")
                       @ Matrix.Diagonal(Vector((scale, scale * (.82 + .11 * i), height, 1))))
        obj = bpy.data.objects.new("Fragment source", data)
        collection.objects.link(obj)
        parts.append(obj)
    TOOLS["select"](parts[0])
    for part in parts[1:]:
        part.select_set(True)
    bpy.ops.object.join()
    mesh = parts[0].data
    bpy.data.objects.remove(parts[0], do_unlink=True)
    return mesh


def build_levels(scene, base, family, name, size, budgets):
    collection = bpy.data.collections.new(name + " · Visual")
    scene.collection.children.link(collection)
    if name in {"ForestFragments", "WedgeChips", "RiverShingle"}:
        mesh = broken_pieces(base, collection, name)
    else:
        mesh = base.copy()
        if family != name:
            sculpt(mesh, name)
    normalize(mesh, size)
    objects = []
    for i, budget in enumerate(budgets):
        label = f"{name}_LOD{i}"
        obj = bpy.data.objects.new(label, mesh.copy())
        obj.data.name = label
        collection.objects.link(obj)
        TOOLS["select"](obj)
        reduce = obj.modifiers.new("Preserve stone planes", "DECIMATE")
        reduce.ratio = min(1.0, budget / len(mesh.polygons))
        reduce.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=reduce.name)
        obj.data.transform(Matrix.Translation((0, 0, -min(vertex.co.z for vertex in obj.data.vertices))))
        objects.append(obj)
    return objects


def build():
    scene = bpy.data.scenes.new("VS04 · Slate, river and woodland stone")
    bpy.context.window.scene = scene
    scene.collection.children.link(bpy.data.collections.new("Collision · separate gameplay terrain"))
    output = []
    report = {}
    for column, (family, settings) in enumerate(FAMILIES.items()):
        base = source_mesh(scene, family)
        objects = []
        for variant, (name, size, budgets) in enumerate(settings):
            levels = build_levels(scene, base, family, name, size, budgets)
            objects.extend(levels)
            output.extend((obj, (column * 4 - 6, variant * 3.2, 0), i) for i, obj in enumerate(levels))
            report.update((obj.name, TOOLS["mesh_report"](obj)) for obj in levels)
        TOOLS["select"](objects[0])
        for obj in objects[1:]:
            obj.select_set(True)
        bpy.ops.export_scene.fbx(filepath=str(OUT / family / (family + ".fbx")),
            use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
            apply_scale_options="FBX_SCALE_UNITS", bake_space_transform=True, bake_anim=False,
            mesh_smooth_type="FACE", path_mode="STRIP")
    for obj, position, lod in output:
        obj.location = position
        if lod:
            obj.hide_set(True)
            obj.hide_render = True
    (OUT / "Geometry.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    TOOLS["save_blend"](scene, OUT / "VS04StonePack.blend")
    print("Stone tiers:", {name: entry["triangles"] for name, entry in report.items()})


if __name__ == "__main__":
    build()
