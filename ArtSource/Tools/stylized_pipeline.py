"""Blender Python toolkit for Troll vs Elves 4. Run with Blender, or import from MCP."""

import argparse
import html
import json
import math
import re
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector


HERE = Path(__file__).resolve().parent
VIEWS = {
    "front": (0, -1, 0), "back": (0, 1, 0),
    "left": (1, 0, 0), "right": (-1, 0, 0),
    "iso": (1, -1, 1), "top": (0, 0, 1),
}
GAME_VIEWS = {"game_near": 12, "game": 21, "game_far": 72}


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def write_json(path, data):
    Path(path).write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def new_file(path, suffix):
    path = Path(path).resolve()
    if path.suffix.lower() != suffix:
        raise ValueError(f"Expected a {suffix} path: {path}")
    path.parent.mkdir(parents=True, exist_ok=True)
    if path.exists():
        raise FileExistsError(path)
    return path


def asset_collection(name):
    collection = bpy.data.collections.get(name)
    if collection is None or collection not in bpy.context.scene.collection.children_recursive:
        raise ValueError(f"Collection must be linked to the active scene: {name}")
    if not any(obj.type == "MESH" for obj in collection.all_objects):
        raise ValueError(f"No mesh in collection: {name}")
    excluded = [obj.name for obj in collection.all_objects if obj.name not in bpy.context.view_layer.objects]
    if excluded:
        raise ValueError(f"Enable the whole Visual collection in the active View Layer: {', '.join(excluded)}")
    return collection


def require_meters():
    units = bpy.context.scene.unit_settings
    if units.system != "METRIC" or abs(units.scale_length - 1) > 1e-6:
        raise ValueError("The source scene must use Metric, unit scale 1")


def evaluated_points(collection):
    graph = bpy.context.evaluated_depsgraph_get()
    return [
        obj_eval.matrix_world @ Vector(corner)
        for obj in collection.all_objects if obj.type == "MESH"
        for obj_eval in (obj.evaluated_get(graph),)
        for corner in obj_eval.bound_box
    ]


def image_pixels(path):
    image = bpy.data.images.load(str(Path(path).resolve()), check_existing=False)
    try:
        width, height = image.size
        pixels = np.empty(width * height * 4, dtype=np.float32)
        image.pixels.foreach_get(pixels)
        return pixels.reshape(height, width, 4)[::-1].copy()
    finally:
        bpy.data.images.remove(image)


def pixel_image(name, pixels):
    height, width = pixels.shape[:2]
    image = bpy.data.images.new(name, width, height, alpha=True)
    image.pixels.foreach_set(np.ascontiguousarray(pixels[::-1], dtype=np.float32).ravel())
    image.update()
    return image


def save_png(path, pixels):
    image = pixel_image(Path(path).stem, pixels)
    try:
        image.filepath_raw = str(Path(path).resolve())
        image.file_format = "PNG"
        image.save()
    finally:
        bpy.data.images.remove(image)


def register_panel(pixels, panel, size, anchor, px_per_m):
    """Uniformly reproject source pixels onto the square camera raster."""
    x, y, width, height = panel["crop"]
    if min(x, y) < 0 or min(width, height) <= 0 or x + width > pixels.shape[1] or y + height > pixels.shape[0]:
        raise ValueError(f"Panel crop is outside its image: {panel['crop']}")
    ox, oy = panel["anchor_px"]
    source_rate = float(panel["px_per_m"])
    if not (x <= ox <= x + width and y <= oy <= y + height and source_rate > 0):
        raise ValueError("Invalid source anchor or scale")
    sx = np.floor(ox + (np.arange(size) + .5 - anchor[0]) * source_rate / px_per_m).astype(int)
    sy = np.floor(oy + (np.arange(size) + .5 - anchor[1]) * source_rate / px_per_m).astype(int)
    valid_x = (sx >= x) & (sx < x + width)
    valid_y = (sy >= y) & (sy < y + height)
    canvas = np.zeros((size, size, 4), dtype=np.float32)
    canvas[np.ix_(valid_y, valid_x)] = pixels[np.ix_(sy[valid_y], sx[valid_x])]
    return canvas


def add_camera(scene, view, direction, center, distance, span):
    camera = bpy.data.cameras.new(f"QA {view}")
    camera.type = "ORTHO"
    camera.ortho_scale = span
    camera.clip_end = distance * 3 + 100
    obj = bpy.data.objects.new(camera.name, camera)
    scene.collection.objects.link(obj)
    obj.location = center + Vector(direction).normalized() * distance
    obj.rotation_euler = (center - obj.location).to_track_quat("-Z", "Y").to_euler()
    return obj


def project_orthographic(camera, point, size):
    """Project onto a square raster. Camera local axes are available before depsgraph evaluation."""
    local = camera.rotation_euler.to_matrix().transposed() @ (Vector(point) - camera.location)
    span = camera.data.ortho_scale
    return (size * (.5 + local.x / span), size * (.5 - local.y / span))


def review_lights(scene, center, size):
    world = bpy.data.worlds.new("QA Studio")
    scene.world = world
    world.use_nodes = True
    background = next(node for node in world.node_tree.nodes if node.type == "BACKGROUND")
    background.inputs["Color"].default_value = (.28, .28, .28, 1)
    background.inputs["Strength"].default_value = .35
    for name, offset, power, color in (
        ("Key", (-2, -3, 5), 1100, (1, .93, .86)),
        ("Fill", (3, -1, 2), 650, (.84, .92, 1)),
        ("Rim", (2, 3, 4), 1000, (1, 1, 1)),
    ):
        light = bpy.data.lights.new(f"QA {name}", "AREA")
        light.energy = power * size ** 2
        light.size = 3 * size
        light.color = color
        obj = bpy.data.objects.new(light.name, light)
        scene.collection.objects.link(obj)
        obj.location = center + Vector(offset) * size
        obj.rotation_euler = (center - obj.location).to_track_quat("-Z", "Y").to_euler()


def clear_review(scene):
    """Remove generated scene datablocks. Shared Visual collection remains linked to its source."""
    if not scene.get("tve_generated_review"):
        raise ValueError(f"Not a generated review scene: {scene.name}")
    world = scene.world
    clay = scene.view_layers[0].material_override
    for obj in list(scene.collection.objects):
        data = obj.data
        images = [slot.image for slot in data.background_images] if obj.type == "CAMERA" else []
        bpy.data.objects.remove(obj, do_unlink=True)
        if isinstance(data, bpy.types.Camera):
            bpy.data.cameras.remove(data)
        elif isinstance(data, bpy.types.Light):
            bpy.data.lights.remove(data)
        for image in images:
            if image and not image.users:
                bpy.data.images.remove(image)
    bpy.data.scenes.remove(scene)
    if world and not world.users:
        bpy.data.worlds.remove(world)
    if clay and not clay.users:
        bpy.data.materials.remove(clay)


def create_review(collection=None, *, spec=None, reference_root=None, size=640, game=False, clay=False,
                  name="QA Review", frame_span=None, frame_center=None):
    """Create an independent scene linked to the explicitly scoped Visual collection."""
    if not 128 <= size <= 2048:
        raise ValueError("Review size must be 128–2048 pixels")
    if name in bpy.data.scenes:
        raise ValueError(f"Review scene already exists: {name}")
    spec = spec or {}
    panels = spec.get("views", {})
    if panels and reference_root is None:
        raise ValueError("Set the source reference root")
    if set(panels) - set(VIEWS):
        raise ValueError(f"Unknown reference views: {set(panels) - set(VIEWS)}")
    if collection is None and not panels:
        raise ValueError("Supply a Visual collection or a reference set")
    if collection is not None:
        require_meters()
    points = evaluated_points(collection) if collection else []
    camera_center = frame_center if frame_center is not None else spec.get("frame_center")
    if points and camera_center is None:
        camera_center = [(min(p[i] for p in points) + max(p[i] for p in points)) / 2 for i in range(3)]
    center = Vector(camera_center if camera_center is not None else (0, 0, 0))
    radius = max((center - point).length for point in points) if points else 1.0
    span = frame_span if frame_span is not None else spec.get("ortho_span_m", max(radius * 2.25, .1))
    if not math.isfinite(span) or span <= 0:
        raise ValueError("Orthographic span must be positive")
    distance = max(radius * 4, span * 2, 2)
    source = bpy.context.scene
    scene = bpy.data.scenes.new(name)
    scene["tve_generated_review"] = True
    cameras, references = {}, {}
    try:
        if collection:
            scene.collection.children.link(collection)
        scene.frame_set(source.frame_current)
        scene.unit_settings.system = "METRIC"
        scene.render.resolution_x = size
        scene.render.resolution_y = size
        scene.render.resolution_percentage = 100
        scene.render.film_transparent = True
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGBA"
        scene.render.engine = "BLENDER_EEVEE"
        if clay:
            scene.view_layers[0].material_override = create_material("QA Clay", "A8A8A8", .68, 0)
        review_lights(scene, center, max(radius, .2))
        views = {view: direction for view, direction in VIEWS.items() if view != "top" or view in panels}
        if game:
            views.update({view: (1, 1, 1) for view in GAME_VIEWS})
        source_pixels = {}
        for view, direction in views.items():
            camera_span = 2 * GAME_VIEWS[view] if view in GAME_VIEWS else span
            target = Vector((0, 0, 0)) if view in GAME_VIEWS else center
            camera = add_camera(scene, view, direction, target, distance, camera_span)
            cameras[view] = camera
            if view not in panels:
                continue
            panel = panels[view]
            source_path = Path(reference_root) / panel.get("source", spec.get("source", ""))
            if source_path not in source_pixels:
                source_pixels[source_path] = image_pixels(source_path)
            origin = Vector(panel.get("anchor_world", spec.get("anchor_world", (0, 0, 0))))
            anchor = project_orthographic(camera, origin, size)
            rate = size / camera_span
            canvas = register_panel(source_pixels[source_path], panel, size, anchor, rate)
            image = pixel_image(f"QA Guide {view}", canvas)
            image.pack()
            slot = camera.data.background_images.new()
            slot.image = image
            slot.display_depth = "BACK"
            slot.alpha = .6
            camera.data.show_background_images = True
            references[view] = (panel, canvas, anchor, rate)
        scene.camera = cameras["front"]
        return scene, cameras, references
    except Exception:
        clear_review(scene)
        raise


def project_landmarks(scene, camera, names, size):
    points = {}
    for name in names:
        obj = scene.objects.get(name)
        if obj is None or obj.type != "EMPTY":
            raise ValueError(f"Expected a landmark Empty in the Visual collection: {name}")
        points[name] = project_orthographic(camera, obj.matrix_world.translation, size)
    return points


def bounds_2d(mask):
    y, x = np.where(mask)
    if not len(x):
        raise ValueError("An input silhouette is empty")
    return [int(x.min()), int(y.min()), int(x.max()) + 1, int(y.max()) + 1]


def compare_masks(model, reference):
    if model.shape != reference.shape or model.ndim != 2:
        raise ValueError("Masks must have the same registered size")
    a, b = bounds_2d(model), bounds_2d(reference)
    model_ratio = (a[2] - a[0]) / (a[3] - a[1])
    ref_ratio = (b[2] - b[0]) / (b[3] - b[1])
    overlay = np.empty((*model.shape, 4), dtype=np.float32)
    overlay[:] = (.08, .10, .14, 1)
    overlay[model & reference] = (.94, .94, .94, 1)
    overlay[model & ~reference] = (.12, .70, 1, 1)
    overlay[reference & ~model] = (1, .44, .20, 1)
    return {
        "iou": float(np.count_nonzero(model & reference) / np.count_nonzero(model | reference)),
        "model_bbox_px": a, "reference_bbox_px": b,
        "model_width_over_height": model_ratio, "reference_width_over_height": ref_ratio,
        "bbox_edge_delta_px": [actual - expected for actual, expected in zip(a, b)],
    }, overlay


def compare_images(model, reference, out, *, reference_alpha=False):
    """Compare already registered files without rendering a Blender scene."""
    model_mask = image_pixels(model)[..., 3] >= .5
    reference_mask = image_pixels(reference)[..., 3 if reference_alpha else 0] >= .5
    metrics, overlay = compare_masks(model_mask, reference_mask)
    out = Path(out).resolve()
    out.mkdir(parents=True, exist_ok=False)
    save_png(out / "overlay.png", overlay)
    write_json(out / "proportions.json", metrics)
    return metrics


def collage(images, columns, path):
    height, width = images[0].shape[:2]
    gap = max(4, width // 48)
    rows = math.ceil(len(images) / columns)
    canvas = np.empty((rows * (height + gap) + gap, columns * (width + gap) + gap, 4), dtype=np.float32)
    canvas[:] = (.10, .12, .16, 1)
    for index, pixels in enumerate(images):
        row, column = divmod(index, columns)
        x, y = gap + column * (width + gap), gap + row * (height + gap)
        tile = canvas[y:y+height, x:x+width, :3]
        alpha = pixels[..., 3:4]
        tile[:] = pixels[..., :3] * alpha + tile * (1 - alpha)
    save_png(path, canvas)


def review_report(out, rows):
    sections = []
    for view, files in rows.items():
        figures = "".join(
            f'<figure><img src="{html.escape(file)}" alt="{html.escape(label)}">'
            f'<figcaption>{html.escape(label)}</figcaption></figure>' for label, file in files
        )
        sections.append(f"<section><h2>{html.escape(view)}</h2><div>{figures}</div></section>")
    (out / "review.html").write_text(
        '<!doctype html><meta charset="utf-8"><title>Blender review</title>'
        '<style>body{font:16px system-ui;background:#1a2029;color:#fff;margin:24px}'
        'section>div{display:flex;flex-wrap:wrap;gap:12px}figure{margin:0;width:min(28vw,360px)}'
        'img{width:100%;background:#272e38}a{color:#9edbff}</style>'
        '<h1>Blender review</h1><p><a href="collage.png">PNG collage</a> · '
        '<a href="proportions.json">Proportions report</a></p>' + "".join(sections),
        encoding="utf-8",
    )


def render_review(scene, cameras, references, out, *, reference_root=None):
    """Render a review and compare against supplied registered human-traced masks."""
    out = Path(out).resolve()
    out.mkdir(parents=True, exist_ok=False)
    rows, renders, comparisons, results = {}, [], [], {}
    size = scene.render.resolution_x
    for view, camera in cameras.items():
        scene.camera = camera
        filename = f"{view}.png"
        scene.render.filepath = str(out / filename)
        result = bpy.ops.render.render(scene=scene.name, write_still=True)
        if "FINISHED" not in result:
            raise RuntimeError(f"Render failed for {view}")
        rendered = image_pixels(out / filename)
        model = rendered[..., 3] >= .5
        row = rows[view] = [("Model", filename)]
        renders.append(rendered)
        if not model.any():
            results[view] = {"status": "empty_render"}
            continue
        if view not in references:
            results[view] = {"status": "no_reference", "model_bbox_px": bounds_2d(model)}
            continue
        panel, guide, anchor, rate = references[view]
        guide_file = f"{view}_reference.png"
        save_png(out / guide_file, guide)
        row.append(("Registered reference", guide_file))
        pair = [guide, rendered]
        metrics = {"status": "guide_only", "model_bbox_px": bounds_2d(model)}
        if panel.get("mask"):
            raw = image_pixels(Path(reference_root) / panel["mask"])
            registered = register_panel(raw, panel, size, anchor, rate)
            channel = 3 if panel.get("mask_channel") == "alpha" else 0
            metrics, overlay = compare_masks(model, registered[..., channel] >= .5)
            metrics["status"] = "compared"
            overlay_file = f"{view}_overlay.png"
            save_png(out / overlay_file, overlay)
            row.append(("Overlap · white both · blue model · orange reference", overlay_file))
            pair.append(overlay)
        metrics["registration"] = {"output_px_per_m": rate, "source_px_per_m": panel["px_per_m"],
                                   "source_crop": panel["crop"], "source_anchor_px": panel["anchor_px"]}
        if panel.get("landmarks_px"):
            projected = project_landmarks(scene, camera, panel["landmarks_px"], size)
            metrics["landmarks"] = {}
            for name, point in panel["landmarks_px"].items():
                expected = [
                    offset + (value - source) * rate / panel["px_per_m"]
                    for offset, value, source in zip(anchor, point, panel["anchor_px"])
                ]
                actual = projected[name]
                metrics["landmarks"][name] = {
                    "model_px": actual, "reference_px": expected,
                    "error_px": math.dist(actual, expected),
                    "error_m_in_image_plane": math.dist(actual, expected) / rate,
                }
        results[view] = metrics
        comparisons.append(pair)
    scene.camera = cameras["front"]
    collage(renders, min(3, len(renders)), out / "collage.png")
    if comparisons:
        blank = np.zeros_like(renders[0])
        collage([tile for pair in comparisons for tile in (pair + [blank])[:3]], 3, out / "comparison.png")
    write_json(out / "proportions.json", results)
    review_report(out, rows)
    return results


def geometry_check(collection, budget):
    """Inspect evaluated meshes. Use a separate budget/wanted bounds for each LOD."""
    require_meters()
    if type(budget.get("triangles_max")) is not int or budget["triangles_max"] <= 0:
        raise ValueError("A positive integer triangles_max is required")
    graph = bpy.context.evaluated_depsgraph_get()
    members = set(collection.all_objects)
    points = []
    objects, errors, warnings = {}, [], []
    for obj in collection.all_objects:
        if obj.type != "MESH":
            continue
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=graph)
        bm = bmesh.new()
        try:
            mesh.calc_loop_triangles()
            bm.from_mesh(mesh)
            bm.verts.index_update()
            faces = {tuple(sorted(v.index for v in face.verts)) for face in bm.faces}
            slots = {face.material_index for face in mesh.polygons}
            invalid_slots = sum(index >= len(mesh.materials) or mesh.materials[index] is None for index in slots)
            uv_layer = mesh.uv_layers.active
            uv_degenerate = 0
            for face in mesh.loop_triangles if uv_layer else ():
                a, b, c = (uv_layer.uv[index].vector for index in face.loops)
                uv_degenerate += abs((b - a).cross(c - a)) <= 1e-10
            counts = {
                "vertices": len(mesh.vertices), "triangles": len(mesh.loop_triangles),
                "boundary_edges": sum(edge.is_boundary for edge in bm.edges),
                "loose_edges": sum(edge.is_wire for edge in bm.edges),
                "loose_vertices": sum(not vertex.link_edges for vertex in bm.verts),
                "non_manifold_edges": sum(len(edge.link_faces) > 2 for edge in bm.edges),
                "inconsistent_winding_edges": sum(edge.is_manifold and not edge.is_contiguous for edge in bm.edges),
                "degenerate_faces": sum(face.calc_area() <= 1e-10 for face in bm.faces),
                "duplicate_faces": len(bm.faces) - len(faces),
                "missing_uv": uv_layer is None,
                "degenerate_uv_triangles": uv_degenerate,
                "used_material_slots": len(slots),
                "unassigned_material_slots": invalid_slots,
                "negative_or_zero_world_scale": evaluated.matrix_world.to_3x3().determinant() <= 0,
                "non_unit_local_scale": any(abs(value - 1) > 1e-4 for value in obj.scale),
            }
            if bm.faces and all(edge.is_manifold and edge.is_contiguous for edge in bm.edges):
                counts["inverted_closed_mesh"] = bm.calc_volume(signed=True) < -1e-10
            objects[obj.name] = counts
            if not counts["triangles"]:
                errors.append(f"{obj.name}: mesh has no triangles")
            for key in ("loose_edges", "loose_vertices", "non_manifold_edges", "inconsistent_winding_edges",
                        "degenerate_faces", "duplicate_faces", "negative_or_zero_world_scale", "inverted_closed_mesh"):
                if counts.get(key):
                    errors.append(f"{obj.name}: {key} = {counts[key]}")
            boundary_ok = obj.name in budget.get("open_meshes", [])
            if counts["boundary_edges"] and not boundary_ok:
                warnings.append(f"{obj.name}: {counts['boundary_edges']} boundary edges")
            for key, check in (
                ("missing_uv", budget.get("require_uv", True)),
                ("degenerate_uv_triangles", budget.get("require_uv", True)),
                ("unassigned_material_slots", budget.get("require_material", True)),
                ("non_unit_local_scale", True),
            ):
                if counts[key] and check:
                    warnings.append(f"{obj.name}: {key} = {counts[key]}")
            points.extend(evaluated.matrix_world @ v.co for v in mesh.vertices)
        finally:
            bm.free()
            evaluated.to_mesh_clear()
    pending_instances = sorted({
        item.parent.original.name for item in graph.object_instances
        if item.is_instance and item.parent and item.parent.original in members
    })
    if pending_instances:
        errors.append(f"Realize or convert instances for audit and FBX: {', '.join(pending_instances)}")
    minimum = [min(p[axis] for p in points) for axis in range(3)] if points else None
    maximum = [max(p[axis] for p in points) for axis in range(3)] if points else None
    dimensions = [b - a for a, b in zip(minimum, maximum)] if points else None
    triangles = sum(data["triangles"] for data in objects.values())
    used_slots = sum(data["used_material_slots"] for data in objects.values())
    for key, actual in (("triangles_max", triangles), ("material_slots_max", used_slots)):
        if key in budget and actual > budget[key]:
            errors.append(f"{key}: {actual} > {budget[key]}")
    tolerance = float(budget.get("tolerance_m", .02))
    if not math.isfinite(tolerance) or tolerance < 0:
        raise ValueError("Invalid meter tolerance")
    if points and "dimensions_m" in budget:
        if len(budget["dimensions_m"]) != 3:
            raise ValueError("dimensions_m must contain X, Y, Z")
        for axis, actual, expected in zip("XYZ", dimensions, budget["dimensions_m"]):
            if expected is not None and abs(actual - expected) > tolerance:
                errors.append(f"{axis} dimension: {actual:.4f} m, expected {expected} ± {tolerance} m")
    if points and "ground_z_m" in budget and abs(minimum[2] - budget["ground_z_m"]) > tolerance:
        errors.append(f"Ground Z: {minimum[2]:.4f} m, expected {budget['ground_z_m']} ± {tolerance} m")
    if "pivot_object" in budget:
        root = collection.all_objects.get(budget["pivot_object"])
        expected = Vector(budget.get("pivot_m", (0, 0, 0)))
        if root is None or (root.matrix_world.translation - expected).length > tolerance:
            errors.append(f"Pivot {budget['pivot_object']} missing or outside tolerance of {list(expected)}")
    return {
        "collection": collection.name, "triangles": triangles, "used_material_slots": used_slots,
        "bounds_min_m": minimum, "bounds_max_m": maximum, "dimensions_m": dimensions,
        "objects": objects, "errors": errors, "warnings": warnings,
    }


def export_fbx(collection, path, *, animation=False):
    """Export a scoped collection. Preserve author mesh, modifiers, hierarchy and selection."""
    require_meters()
    object_types = {"MESH", "ARMATURE", "EMPTY"}
    objects = set(collection.all_objects)
    for obj in objects:
        if obj.type not in object_types or (obj.type == "EMPTY" and obj.empty_display_type == "IMAGE"):
            raise ValueError(f"Unexpected object in FBX collection: {obj.name} ({obj.type})")
        if obj.parent and obj.parent not in objects:
            raise ValueError(f"Include the parent of {obj.name} in the FBX collection")
        if any(mod.type == "ARMATURE" and mod.object not in objects for mod in obj.modifiers):
            raise ValueError(f"Include the armature of {obj.name} in the FBX collection")
    path = new_file(path, ".fbx")
    result = bpy.ops.export_scene.fbx(
        filepath=str(path), collection=collection.name, object_types=object_types,
        axis_forward="-Z", axis_up="Y", global_scale=1, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", use_mesh_modifiers=True,
        use_mesh_modifiers_render=False, use_triangles=True, add_leaf_bones=False, bake_anim=animation,
        bake_anim_use_all_actions=False, bake_anim_use_nla_strips=False, path_mode="STRIP",
    )
    if "FINISHED" not in result or not path.is_file() or not path.stat().st_size:
        raise RuntimeError(f"No FBX exported: {path}")
    return path


def snapshot(path):
    path = new_file(path, ".blend")
    result = bpy.ops.wm.save_as_mainfile(filepath=str(path), copy=True)
    if "FINISHED" not in result or not path.is_file():
        raise RuntimeError(f"No snapshot saved: {path}")
    return path


def linear_color(hex_color):
    if not re.fullmatch(r"[a-fA-F0-9]{6}", hex_color):
        raise ValueError(f"Expected RGB hex color: {hex_color}")
    rgb = [int(hex_color[i:i+2], 16) / 255 for i in range(0, 6, 2)]
    return tuple(value / 12.92 if value <= .04045 else ((value + .055) / 1.055) ** 2.4 for value in rgb) + (1,)


def create_material(name, color, roughness, metallic, emission=None, strength=0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    shader = next(node for node in mat.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    mat.diffuse_color = shader.inputs["Base Color"].default_value = linear_color(color)
    mat.roughness = shader.inputs["Roughness"].default_value = roughness
    mat.metallic = shader.inputs["Metallic"].default_value = metallic
    if emission:
        shader.inputs["Emission Color"].default_value = linear_color(emission)
        shader.inputs["Emission Strength"].default_value = strength
    return mat


def write_material_library(path):
    """Generate an appendable .blend Asset Browser library from the editable swatches."""
    path = new_file(path, ".blend")
    swatches = read_json(HERE / "materials.json")
    collisions = set(swatches).intersection(bpy.data.materials.keys())
    if collisions:
        raise ValueError(f"Use a clean Blender file to build the library: {sorted(collisions)}")
    materials = set()
    try:
        for name, recipe in swatches.items():
            mat = create_material(name, **recipe)
            materials.add(mat)
            mat.asset_mark()
            mat.asset_data.description = f"Troll vs Elves 4 | {name}"
        bpy.data.libraries.write(str(path), materials, fake_user=True, compress=True)
    finally:
        for mat in materials:
            bpy.data.materials.remove(mat)
    return path


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    review = commands.add_parser("review")
    review.add_argument("--collection")
    review.add_argument("--spec", type=Path)
    review.add_argument("--reference-root", type=Path)
    review.add_argument("--out", type=Path)
    review.add_argument("--scene-copy", type=Path)
    review.add_argument("--size", type=int, default=640)
    review.add_argument("--span", type=float)
    review.add_argument("--center", nargs=3, type=float)
    review.add_argument("--game", action="store_true")
    review.add_argument("--clay", action="store_true")
    check = commands.add_parser("check")
    check.add_argument("collection")
    check.add_argument("budget", type=Path)
    check.add_argument("report", type=Path)
    export = commands.add_parser("fbx")
    export.add_argument("collection")
    export.add_argument("path", type=Path)
    export.add_argument("--animation", action="store_true")
    compare = commands.add_parser("compare")
    compare.add_argument("model", type=Path)
    compare.add_argument("reference", type=Path)
    compare.add_argument("out", type=Path)
    compare.add_argument("--reference-alpha", action="store_true")
    for action in ("snapshot", "materials"):
        commands.add_parser(action).add_argument("path", type=Path)
    args = parser.parse_args(argv)
    if args.action == "review":
        if not args.out and not args.scene_copy:
            parser.error("review needs --out or --scene-copy")
        if args.out and not args.collection:
            parser.error("--out requires a Visual collection. For guides only, use --scene-copy.")
        collection = asset_collection(args.collection) if args.collection else None
        spec = read_json(args.spec) if args.spec else None
        scene, cameras, references = create_review(
            collection, spec=spec, reference_root=args.reference_root, size=args.size, game=args.game,
            clay=args.clay, frame_span=args.span, frame_center=args.center,
        )
        if args.out:
            render_review(scene, cameras, references, args.out, reference_root=args.reference_root)
        if args.scene_copy:
            if bpy.context.window:
                bpy.context.window.scene = scene
            snapshot(args.scene_copy)
    elif args.action == "check":
        report = geometry_check(asset_collection(args.collection), read_json(args.budget))
        write_json(new_file(args.report, ".json"), report)
        if report["errors"]:
            raise RuntimeError("\n".join(report["errors"]))
    elif args.action == "fbx":
        export_fbx(asset_collection(args.collection), args.path, animation=args.animation)
    elif args.action == "compare":
        compare_images(args.model, args.reference, args.out, reference_alpha=args.reference_alpha)
    elif args.action == "snapshot":
        snapshot(args.path)
    elif args.action == "materials":
        write_material_library(args.path)


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
