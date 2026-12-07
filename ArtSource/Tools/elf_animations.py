"""Author ART02's in-place animation poses on the builder's deform rig."""

import math
import bpy
from mathutils import Quaternion, Vector


FPS = 30
CLIPS = {
    "Idle": (3.0, True), "Walk": (.90, True), "Run": (.65, True),
    "Build": (1.20, True), "Repair": (.80, True), "Dash": (.40, False),
    "Hit": (.25, False), "Death": (1.50, False), "Respawn": (1.20, False),
    "Victory": (2.50, False), "Defeat": (2.50, False),
}


def interpolate(keys, time):
    for (start, first), (end, last) in zip(keys, keys[1:]):
        if time <= end:
            t = (time - start) / (end - start)
            t *= t * (3 - 2 * t)
            return tuple(a + (b - a) * t for a, b in zip(first, last))
    return keys[-1][1]


BUILD_POSES = (
    (0., (.50, .73, .15, .84, .51, .08, 3)),
    (.34, (.31, .54, .62, -.08, .55, .83, -8)),
    (.49, (.44, .60, .36, .86, .30, -.15, 3)),
    (.59, (.34, .77, -.45, .90, .10, -.45, 15)),
    (.72, (.41, .75, -.39, .87, .21, -.15, 10)),
    (1., (.50, .73, .15, .84, .51, .08, 3)),
)

REPAIR_POSES = (
    (0., (.42, .78, -.35, .91, .16, -.22, 10)),
    (.32, (.41, .79, -.15, .84, .22, .45, 8)),
    (.47, (.38, .77, -.24, .93, .12, -.18, 12)),
    (.59, (.36, .76, -.40, .90, .13, -.42, 15)),
    (.75, (.40, .77, -.33, .92, .16, -.26, 12)),
    (1., (.42, .78, -.35, .91, .16, -.22, 10)),
)


class ElfAnimator:
    def __init__(self, rig, forward):
        self.rig = rig
        self.forward = Vector(forward).normalized()
        self.up = Vector((0, 0, 1))
        self.right = self.forward.cross(self.up).normalized()
        self.pose = rig.pose.bones
        self.hips = self.pose["Hips"]
        for bone in self.pose:
            bone.rotation_mode = 'QUATERNION'

    def turn(self, name, axis, degrees):
        bone = self.pose.get(name)
        if bone:
            local = bone.bone.matrix_local.to_quaternion().inverted() @ axis
            bone.rotation_quaternion = Quaternion(local, math.radians(degrees))

    def aim(self, name, side, reach, height):
        bone = self.pose[name]
        rest = bone.bone.tail_local - bone.bone.head_local
        direction = self.right * side + self.forward * reach + self.up * height
        rotation = rest.normalized().rotation_difference(direction.normalized())
        local = bone.bone.matrix_local.to_quaternion()
        bone.rotation_quaternion = local.inverted() @ rotation @ local

    def arm(self, side, outer, front, height, bend):
        sign = 1 if side == "Right" else -1
        self.aim(side + "_UpperArm", sign * outer, front, height)
        self.turn(side + "_LowerArm", self.right, bend)

    def body(self, height, lean, twist=0, head=0):
        offset = self.up * height
        self.hips.location = self.hips.bone.matrix_local.to_quaternion().inverted() @ offset
        self.turn("Hips", self.up, twist)
        self.turn("Spine", self.right, lean)
        self.turn("Head", self.right, head)

    def legs(self, left, right, left_knee, right_knee):
        for side, swing, knee in (("Left", left, left_knee), ("Right", right, right_knee)):
            self.turn(side + "_UpperLeg", self.right, swing)
            self.turn(side + "_LowerLeg", self.right, -knee)
            self.turn(side + "_Foot", self.right, knee - swing)

    def grip(self, tightness):
        for digit in ("Index", "Middle", "Ring", "Pinky"):
            for joint, factor in (("Proximal", .82), ("Intermediate", .62), ("Distal", .29)):
                self.turn("Right_" + digit + joint, self.right, tightness * factor)

    def pose_at(self, clip, t):
        for bone in self.pose:
            bone.matrix_basis.identity()
        cycle = t * 2 * math.pi
        self.arm("Left", .18, .04, -1, 13)
        self.arm("Right", .18, .04, -1, 13)
        self.legs(3, -3, 5, 6)
        if clip == "Idle":
            self.body(.012 * math.sin(cycle), 1.4 * math.sin(cycle), math.sin(cycle), -2)
        elif clip in {"Walk", "Run"}:
            run = clip == "Run"
            step = math.sin(cycle)
            swing = (39 if run else 24) * step
            self.body((.065 if run else .03) * (1 - math.cos(cycle * 2)), 12 if run else 5, step * 6, -6 if run else -2)
            self.legs(swing, -swing, 9 + max(0, -step) * (57 if run else 39),
                      9 + max(0, step) * (57 if run else 39))
            self.arm("Left", .23, -step * (.78 if run else .37), -.85, 53 if run else 23)
            self.arm("Right", .23, step * (.78 if run else .37), -.85, 53 if run else 23)
        elif clip in {"Build", "Repair"}:
            outer, reach, up, bend, brace, wrist, lean = interpolate(BUILD_POSES if clip == "Build" else REPAIR_POSES, t)
            self.body(-.022 - max(lean, 0) * .003, lean, -brace * 13, -lean * .35)
            self.arm("Right", outer, reach, up, bend * 29)
            self.arm("Left", .43, .28 + brace * .31, -.80, 16)
            self.legs(13, -8, 18, 16)
            self.turn("Right_Hand", self.right, wrist * 35)
            self.grip(66)
        elif clip == "Dash":
            push = math.sin(math.pi * (.15 + .72 * t))
            self.body(-.11 + .16 * push, 24 + 14 * push, 6, -15)
            self.legs(48 * push, -44 * push, 13, 61 * push)
            self.arm("Left", .32, .62, -.52, 69)
            self.arm("Right", .24, -.77, -.49, 28)
        elif clip == "Hit":
            recoil = math.sin(math.pi * t) ** .7
            self.body(-.13 * recoil, -22 * recoil, 10 * recoil, -9 * recoil)
            self.legs(9, -12, 12 + 23 * recoil, 14 + 24 * recoil)
            self.arm("Right", .39, .31, -1, 34 * recoil)
            self.arm("Left", .39, .31, -1, 43 * recoil)
        elif clip == "Death":
            drop, fall = interpolate(((0., (0., 0.)), (.30, (.13, 12)), (.72, (.83, 87)), (1., (.89, 92))), t)
            self.body(-drop, 0)
            self.turn("Hips", self.right, -fall)
            self.legs(10, -11, 12 + fall * .67, 11 + fall * .32)
            self.arm("Right", .43 + fall / 180, .27, -.63, 23)
            self.arm("Left", .57 + fall / 210, .22, -.59, 18)
        elif clip == "Respawn":
            settle = (1 - t) ** 2
            self.body(-.44 * settle, 31 * settle, 0, -12 * settle)
            self.legs(34 * settle, 30 * settle, 63 * settle, 68 * settle)
            self.arm("Right", .26, .53 * settle, -.9, 47 * settle)
            self.arm("Left", .24, .45 * settle, -.9, 44 * settle)
        elif clip == "Victory":
            lift = math.sin(math.pi * min(t / .92, 1)) ** .65
            self.body(.085 * lift, -6 * lift, 7 * lift, -8 * lift)
            self.arm("Right", .42, .41, -1 + 1.9 * lift, 52)
            self.arm("Left", .42, .41, -1 + 1.9 * lift, 47)
        elif clip == "Defeat":
            slump = min(t / .5, 1)
            self.body(-.12 * slump, 20 * slump, -3 * slump, 18 * slump)
            self.legs(12 * slump, 5 * slump, 21 * slump, 13 * slump)

    def animate(self):
        scene = bpy.context.scene
        scene.render.fps = FPS
        self.rig.animation_data_clear()
        animation = self.rig.animation_data_create()
        for name, (seconds, loop) in CLIPS.items():
            action = bpy.data.actions.new(name)
            action.use_fake_user = True
            animation.action = action
            end = round(seconds * FPS)
            for frame in range(end + 1):
                time = frame / end
                self.pose_at(name, 0 if loop and frame == end else time)
                self.hips.keyframe_insert(data_path="location", frame=frame, group="Hips")
                for bone in self.pose:
                    if not bone.name.endswith("End"):
                        bone.keyframe_insert(data_path="rotation_quaternion", frame=frame, group=bone.name)
            animation.action = None
            track = animation.nla_tracks.new()
            track.name = name
            track.strips.new(name, 0, action)
            track.mute = name != "Idle"
        scene.frame_set(0)
