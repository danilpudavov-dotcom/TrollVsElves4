"""Transfer Tripo Studio's skeleton-only clips to the existing ART02 skeleton.

Run in Blender with Elf_Default.blend open. Only an animation FBX is written.
"""

import json
import struct
import sys
from pathlib import Path

import bpy
from mathutils import Vector


FPS = 30
MOTIONS = {
    "Idle": 3.0, "Walk": .90, "Run": .65, "Build": 1.20, "Repair": .80,
    "Dash": .40, "Hit": .25, "Death": 1.50, "Respawn": 1.20,
    "Victory": 2.50, "Defeat": 2.50,
}


def read_glb(path):
    with path.open("rb") as file:
        magic, version, _ = struct.unpack("<4sII", file.read(12))
        json_length, json_type = struct.unpack("<II", file.read(8))
        if (magic, version, json_type) != (b"glTF", 2, 0x4E4F534A):
            raise ValueError(f"{path.name} is not a glTF 2.0 binary")
        gltf = json.loads(file.read(json_length))
        binary_length, binary_type = struct.unpack("<II", file.read(8))
        if binary_type != 0x004E4942:
            raise ValueError(f"{path.name} has no binary data")
        return gltf, file.read(binary_length)


def attach_clips(original, clips, output):
    """Use the original skin definition so Blender interprets animation axes as bones."""
    gltf, original_data = read_glb(original)
    binary = bytearray(original_data)
    gltf["animations"] = []
    bones = {node.get("name"): index for index, node in enumerate(gltf["nodes"])}
    for name, file in clips.items():
        motion, data = read_glb(file)
        if len(motion["animations"]) != 1 or motion.get("meshes"):
            raise ValueError(f"{name} must be a single standalone Tripo animation")
        animation = motion["animations"][0]
        view_offset = len(gltf["bufferViews"])
        accessor_offset = len(gltf["accessors"])
        for view in motion["bufferViews"]:
            if view["buffer"] != 0:
                raise ValueError(f"{name} has an unexpected buffer reference")
            view["byteOffset"] = len(binary) + view.get("byteOffset", 0)
            gltf["bufferViews"].append(view)
        binary.extend(data)
        for accessor in motion["accessors"]:
            if "sparse" in accessor:
                raise ValueError(f"{name} has an unsupported sparse animation accessor")
            accessor["bufferView"] += view_offset
            gltf["accessors"].append(accessor)
        for sampler in animation["samplers"]:
            sampler["input"] += accessor_offset
            sampler["output"] += accessor_offset
        for channel in animation["channels"]:
            target = channel["target"]
            target["node"] = bones[motion["nodes"][target["node"]]["name"]]
        animation["name"] = "Tripo_" + name
        gltf["animations"].append(animation)

    gltf["buffers"][0]["byteLength"] = len(binary)
    document = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    document += b" " * (-len(document) % 4)
    with output.open("wb") as file:
        file.write(struct.pack("<4sIIII", b"glTF", 2, 28 + len(document) + len(binary), len(document), 0x4E4F534A))
        file.write(document)
        file.write(struct.pack("<II", len(binary), 0x004E4942))
        file.write(binary)


def foot_levels(mesh, samples):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    visual = mesh.evaluated_get(depsgraph)
    evaluated = visual.to_mesh()
    try:
        return min((visual.matrix_world @ evaluated.vertices[i].co).z for i in samples)
    finally:
        visual.to_mesh_clear()


def bake_motion(scene, target, source, name, imported, scale, mesh, boots, window):
    if not 0 <= window[0] < window[1] <= 1:
        raise ValueError(f"{name} has an invalid source window")
    scene.render.fps = FPS
    animation = source.animation_data
    animation.action = imported
    animation.action_slot = imported.slots[0]
    target_data = target.animation_data
    action = bpy.data.actions.new(name)
    target_data.action = action
    frames = round(MOTIONS[name] * FPS)
    first, last = imported.frame_range
    first, last = first + (last - first) * window[0], first + (last - first) * window[1]
    target_hips = target.pose.bones["Hips"]
    source_hips = source.pose.bones["Hips"]
    hip_rest_rotation = target_hips.bone.matrix_local.to_quaternion()
    source_rest_rotation = source_hips.bone.matrix_local.to_quaternion()
    orientation = hip_rest_rotation @ source_rest_rotation.inverted()
    matched = [(bone, source.pose.bones[bone.name]) for bone in target.pose.bones if bone.name in source.pose.bones]
    rotations = {bone.name: [] for bone, _ in matched}
    heights = []
    grounds = []

    for frame in range(frames + 1):
        sample = first + (last - first) * frame / frames
        scene.frame_set(int(sample), subframe=sample % 1)
        for bone, source_bone in matched:
            source_axes = source_bone.bone.matrix_local.to_quaternion()
            target_axes = bone.bone.matrix_local.to_quaternion()
            basis = target_axes.inverted() @ orientation @ source_axes
            rotation = basis @ source_bone.matrix_basis.to_quaternion() @ basis.inverted()
            previous = rotations[bone.name]
            if previous and rotation.dot(previous[-1]) < 0:
                rotation.negate()
            previous.append(rotation)
            bone.rotation_quaternion = rotation
        # The match owns horizontal motion. Keep the pelvis's vertical weight shift.
        height = (orientation @ source_rest_rotation @ source_hips.location).z * scale
        heights.append(height)
        target_hips.location = hip_rest_rotation.inverted() @ Vector((0, 0, height))
        bpy.context.view_layer.update()
        grounds.append(foot_levels(mesh, boots) if name != "Death" else foot_levels(mesh, range(len(mesh.data.vertices))))

    # Foot contact is checked on the actual boots, including target proportions.
    # Keep airborne phases and lift only poses that penetrate the terrain.
    for frame, (height, ground) in enumerate(zip(heights, grounds)):
        target_hips.location = hip_rest_rotation.inverted() @ Vector((0, 0, height + max(0, -ground)))
        target_hips.keyframe_insert(data_path="location", frame=frame, group="Hips")
        for bone, _ in matched:
            bone.rotation_quaternion = rotations[bone.name][frame]
            bone.keyframe_insert(data_path="rotation_quaternion", frame=frame, group=bone.name)
    target_data.action = None
    track = target_data.nla_tracks.new()
    track.name = name
    track.strips.new(name, 0, action)
    track.mute = True
    return {"seconds": frames / FPS, "source_frames": [first, last], "bones": len(matched),
            "largest_floor_correction_m": round(max(0, -min(grounds)), 4)}


def main(source_folder, destination, input_window=None):
    scene = bpy.context.scene
    scene.render.fps = FPS
    target = bpy.data.objects["Elf_Pivot"]
    mesh = bpy.data.objects["Elf_LOD0"]
    boots = [vertex.index for vertex in mesh.data.vertices if vertex.co.z < .211]
    original_objects = set(scene.objects)
    target.animation_data_clear()
    for bone in target.pose.bones:
        bone.rotation_mode = "QUATERNION"
        bone.rotation_quaternion.identity()
        bone.location.zero()
    for action in list(bpy.data.actions):
        if not action.users or action.use_fake_user and action.users == 1:
            bpy.data.actions.remove(action)
    target.animation_data_create()
    names = {name: source_folder / (name + ".glb") for name in MOTIONS if (source_folder / (name + ".glb")).is_file()}
    if not names:
        raise ValueError("No Tripo motion sources found.")

    combined = destination.parent / "Tripo_Source_Clips.glb"
    attach_clips(source_folder.parent / "Elf_Rigged_Tripo.glb", names, combined)
    bpy.ops.import_scene.gltf(filepath=str(combined), bone_heuristic="TEMPERANCE")
    additions = set(scene.objects) - original_objects
    source = next(obj for obj in additions if obj.type == "ARMATURE")
    source_mesh = next(obj for obj in additions if obj.type == "MESH")
    scale = 2.2 / source_mesh.dimensions.z
    for track in source.animation_data.nla_tracks:
        track.mute = True
    windows = json.loads(input_window.read_text(encoding="utf-8")) if input_window else {}
    report = {}
    for name in names:
        report[name] = bake_motion(scene, target, source, name, bpy.data.actions["Tripo_" + name],
                                   scale, mesh, boots, windows.get(name, [0, 1]))
    for obj in additions:
        bpy.data.objects.remove(obj, do_unlink=True)

    for track in target.animation_data.nla_tracks:
        track.mute = False
    bpy.ops.object.select_all(action="DESELECT")
    target.select_set(True)
    bpy.context.view_layer.objects.active = target
    bpy.ops.export_scene.fbx(
        filepath=str(destination), use_selection=True, object_types={"ARMATURE"},
        axis_forward="-Z", axis_up="Y", add_leaf_bones=False, bake_anim=True,
        bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=.10, use_armature_deform_only=False,
    )
    destination.with_suffix(".json").write_text(json.dumps(report, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main(*map(Path, sys.argv[sys.argv.index("--") + 1:]))
