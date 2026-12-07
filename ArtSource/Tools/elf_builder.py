"""Package the ART02 elf, hand socket and separate prop from the Tripo originals."""

import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).parent))
from elf_animations import CLIPS, ElfAnimator


PROJECT = Path(__file__).resolve().parents[2]
SOURCE = PROJECT / "ArtSource/Blender/Characters/Elf"
OUTPUT = SOURCE / "Exports"


def new_scene(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = name
    return scene


def read_model(path):
    bpy.ops.import_scene.gltf(filepath=str(path), bone_heuristic='TEMPERANCE')
    return list(bpy.context.selected_objects)


def select(objects, active):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = active


def source_color(mesh, filename):
    material = mesh.data.materials[0]
    bsdf = next(node for node in material.node_tree.nodes if node.type == 'BSDF_PRINCIPLED')
    base = bsdf.inputs["Base Color"]
    image = base.links[0].from_node.image
    image.save(filepath=str(OUTPUT / filename))
    for channel, value in (("Roughness", .76), ("Metallic", 0.)):
        socket = bsdf.inputs[channel]
        for link in list(socket.links):
            material.node_tree.links.remove(link)
        socket.default_value = value
    return image


def outfit_variants(image):
    width, height = image.size
    pixels = np.empty(width * height * 4, dtype=np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape((-1, 4))
    rgb = pixels[:, :3]
    r, g, b = rgb.T
    # Tint the tunic and the hood, using the source atlas to preserve skin, leather and the apron.
    dominance = g - r
    mask = np.clip((dominance - .013) * 13, 0, 1) * np.clip((g - b + .012) * 11, 0, 1)
    value = rgb @ np.array((.2126, .7152, .0722))
    palette = ((1.24, .81, .48), (.56, .96, 1.97), (1.42, .62, 1.55), (1.42, .68, .69))
    for index, color in enumerate(palette, 2):
        painted = pixels.copy()
        tinted = np.clip(value[:, None] * np.array(color), 0, 1)
        painted[:, :3] = rgb * (1 - mask[:, None]) + tinted * mask[:, None]
        variant = bpy.data.images.new(f"Elf Team {index}", width=width, height=height, alpha=True)
        variant.pixels.foreach_set(painted.ravel())
        variant.filepath_raw = str(OUTPUT / f"Elf_Team_{index}.png")
        variant.file_format = 'PNG'
        variant.save()
        bpy.data.images.remove(variant)


def export_fbx(filename, objects, active, animation=False):
    select(objects, active)
    bpy.ops.export_scene.fbx(
        filepath=str(OUTPUT / filename), use_selection=True,
        object_types={'MESH', 'ARMATURE'}, axis_forward='-Z', axis_up='Y',
        add_leaf_bones=False, bake_anim=animation, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=.10, use_armature_deform_only=False,
        use_mesh_modifiers=True,
    )


def reduce_mesh(obj, ratio):
    select([obj], obj)
    decimate = obj.modifiers.new("Triangle budget", 'DECIMATE')
    decimate.ratio = ratio
    bpy.ops.object.modifier_apply(modifier=decimate.name)


def make_hammer():
    new_scene("ART02 · Carpenter's hammer")
    objects = read_model(SOURCE / "Hammer_Tripo.glb")
    parts = [obj for obj in objects if obj.type == 'MESH']
    if not parts:
        raise ValueError("The hammer GLB has no mesh.")
    for obj in parts:
        transform = obj.matrix_world.copy()
        obj.parent = None
        obj.matrix_world = Matrix.Identity(4)
        obj.data.transform(transform)
    select(parts, parts[0])
    if len(parts) > 1:
        bpy.ops.object.join()
    hammer = bpy.context.object
    hammer.name = "HammerMesh"
    points = np.array([vertex.co[:] for vertex in hammer.data.vertices])
    _, basis = np.linalg.eigh(np.cov(points.T))
    direction = basis[:, -1]
    depths = points @ direction
    low, high = depths.min(), depths.max()
    lower_spread = np.std(points[depths < low + (high - low) * .24] @ basis[:, -2])
    upper_spread = np.std(points[depths > high - (high - low) * .24] @ basis[:, -2])
    if lower_spread > upper_spread:
        direction *= -1
    alignment = Vector(direction).rotation_difference(Vector((0, 0, 1))).to_matrix().to_4x4()
    hammer.data.transform(alignment)
    points = np.array([vertex.co[:] for vertex in hammer.data.vertices])
    low, high = points[:, 2].min(), points[:, 2].max()
    length = high - low
    grip = low + .29 * length
    grip_band = points[abs(points[:, 2] - grip) < .055 * length]
    centre = Vector((*np.mean(grip_band[:, :2], axis=0), grip))
    # Stabilize the striking head's azimuth, using its most extended horizontal direction.
    head = points[points[:, 2] > high - .20 * length]
    _, head_axes = np.linalg.eigh(np.cov(head[:, :2].T))
    azimuth = math.atan2(*reversed(head_axes[:, -1]))
    transform = Matrix.Scale(.48 / length, 4) @ Matrix.Rotation(-azimuth, 4, 'Z') @ Matrix.Translation(-centre)
    hammer.data.transform(transform)
    reduce_mesh(hammer, min(1., 1500 / len(hammer.data.polygons)))
    source_color(hammer, "Hammer_BaseColor.jpg")
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "Elf_Hammer.blend"))
    export_fbx("Elf_Hammer.fbx", [hammer], hammer)
    return len(hammer.data.polygons)


def normalize(rig, geometry):
    rest = rig.data.bones
    right = rig.matrix_world.to_3x3() @ (
        rest["Right_UpperArm"].head_local - rest["Left_UpperArm"].head_local)
    forward = Vector((0, 0, 1)).cross(right)
    angle = -math.pi / 2 - math.atan2(forward.y, forward.x)
    rotate = Matrix.Rotation(angle, 4, 'Z')
    points = np.array([tuple(rotate @ obj.matrix_world @ vertex.co)
                       for obj in geometry for vertex in obj.data.vertices])
    lo, hi = points.min(axis=0), points.max(axis=0)
    centre = Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]))
    correction = Matrix.Scale(2.2 / (hi[2] - lo[2]), 4) @ Matrix.Translation(-centre) @ rotate
    armature_transform = correction @ rig.matrix_world
    geometry_transforms = [(mesh, correction @ mesh.matrix_world) for mesh in geometry]
    rig.parent = None
    rig.matrix_world = Matrix.Identity(4)
    rig.data.transform(armature_transform)
    for mesh, transform in geometry_transforms:
        mesh.parent = rig
        mesh.matrix_parent_inverse = Matrix.Identity(4)
        mesh.matrix_world = Matrix.Identity(4)
        mesh.data.transform(transform)
    return (hi - lo) * (2.2 / (hi[2] - lo[2]))


def add_grip(rig):
    select([rig], rig)
    bpy.ops.object.mode_set(mode='EDIT')
    bones = rig.data.edit_bones
    hand = bones["Right_Hand"]
    index = bones.get("Right_IndexProximal")
    pinky = bones.get("Right_PinkyProximal")
    centre = (hand.head + hand.tail) / 2
    shaft = Vector((0, 0, 1))
    if index and pinky:
        centre = (index.head + pinky.head) * .30 + hand.head * .40
        shaft = (index.head - pinky.head).normalized()
    grip = bones.new("HammerGrip")
    grip.head = centre + Vector((0, -.022, 0))
    grip.tail = grip.head + shaft * .10
    grip.align_roll((hand.tail - hand.head).normalized())
    grip.parent = hand
    grip.use_deform = False
    bpy.ops.object.mode_set(mode='OBJECT')


def visual_lods(base):
    lods = [base]
    base.name = "Elf_LOD0"
    for index, target in enumerate((11500, 6300, 2850)):
        if index == 0:
            reduce_mesh(base, min(1., target / len(base.data.polygons)))
            continue
        obj = base.copy()
        obj.data = base.data.copy()
        bpy.context.scene.collection.objects.link(obj)
        obj.name = f"Elf_LOD{index}"
        reduce_mesh(obj, min(1., target / len(obj.data.polygons)))
        lods.append(obj)
    return lods


def make_elf():
    scene = new_scene("ART02 · Forest elf builder")
    objects = read_model(SOURCE / "Elf_Rigged_Tripo.glb")
    rig = next(obj for obj in objects if obj.type == 'ARMATURE')
    rig.name = "Elf_Pivot"
    rig.animation_data_clear()
    geometry = [obj for obj in objects if obj.type == 'MESH']
    # The Tripo Unity preset includes hand joints suitable for anchoring the separate prop.
    essential = {"Hips", "Spine", "Head", "Right_Hand", "Left_Hand"}
    if not essential.issubset(rig.data.bones.keys()):
        raise ValueError(f"Unexpected skeleton preset: {list(rig.data.bones.keys())}")
    dimensions = normalize(rig, geometry)
    select(geometry, geometry[0])
    if len(geometry) > 1:
        bpy.ops.object.join()
    base = bpy.context.object
    image = source_color(base, "Elf_BaseColor.jpg")
    outfit_variants(image)
    # Use one mesh per LOD with the same skin, atlas and skeleton.
    lods = visual_lods(base)
    add_grip(rig)
    motion = ElfAnimator(rig, (0, -1, 0))
    motion.animate()
    triangle_counts = {}
    for obj in lods:
        obj.data.calc_loop_triangles()
        triangle_counts[obj.name] = len(obj.data.loop_triangles)
    report = {
        "dimensions_m": list(dimensions), "triangle_counts": triangle_counts,
        "bones": len(rig.data.bones), "clips_sec": {name: data[0] for name, data in CLIPS.items()},
        "socket": "HammerGrip",
    }
    bpy.ops.file.pack_all()
    scene.frame_start = 0
    scene.frame_end = 90
    for lod in lods[1:]:
        lod.hide_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "Elf_Default.blend"))
    for lod in lods[1:]:
        lod.hide_set(False)
    export_fbx("Elf_Default.fbx", [rig, *lods], rig)
    export_fbx("Elf_Motion.fbx", [rig], rig, animation=True)
    return report


if __name__ == "__main__":
    OUTPUT.mkdir(parents=True, exist_ok=True)
    hammer_triangles = make_hammer()
    report = make_elf()
    report["hammer_input_faces"] = hammer_triangles
    (OUTPUT / "Geometry.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
