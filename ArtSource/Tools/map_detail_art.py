"""Build the VS04 woodland and terrace detail collection in Blender."""

import json
import math
from pathlib import Path
import runpy

import bpy


HERE = Path(__file__).resolve().parent
SOURCE = HERE.parent / "Blender/Environment/DetailLayer"
KIT = runpy.run_path(str(HERE / "map_environment.py"))
MeshArt = KIT["MeshArt"]


def tree(g, name):
    height, width, lean, bark, crown, lit = {
        "canopy_ancient_oak": (8.5, 3.40, .80, "oakdark", "oakleaf", "oaklightleaf"),
        "canopy_autumn_birch": (7.2, 1.65, -.51, "bone", "bud", "grasslight"),
        "canopy_ridgeline_fir": (7.9, 2.25, .48, "oak", "pinedark", "pinelight"),
        "terrace_alder": (2.65, .89, -.17, "oakdark", "oakleaf", "grasslight"),
    }[name]
    q, rng = g.detail, g.seed
    radius = height * (.073 if name.endswith("oak") else .037)
    g.branch([(0, 0, -.055), (.02, -.04, height*.22), (lean*.77, .05, height*.57),
              (lean, -.13, height*.87)], [radius, radius*.77, radius*.49, radius*.17], bark, 10-q*2)
    for i in range(6 - q):
        a = i * math.tau / 6 + .21
        dx, dy = math.cos(a), math.sin(a)
        g.branch([(0, 0, radius*1.65), (dx*radius*.90, dy*radius*.90, radius*.54),
                  (dx*radius*2.7, dy*radius*2.7, -.025)],
                 [radius*.62, radius*.34, radius*.053], bark, 6)
    if name.endswith("fir"):
        for i in range(5):
            z = height*(.29 + i*.143)
            size = width*(1-i*.17)
            for j in range(3 if q == 0 else 1):
                a = i*1.7 + j*math.tau/3
                x, y = lean*z/height + math.cos(a)*size*.26, math.sin(a)*size*.21
                g.bulb((x,y,z), (size*(.84 if not j else .70),size*.74,height*.134),
                       lit if j==2 else crown, 10-q*2, 5-q, .24, True, a)
        g.bulb((lean,-.04,height*.93),(width*.28,width*.26,height*.12),"pine",8-q,5-q,.21)
        return
    for i in range(7 if q == 0 else 5 if q == 1 else 4):
        a = i*2.399 + rng.uniform(-.19,.19)
        distance = width*(.55 if i<5 else .24)*rng.uniform(.8,1.19)
        x,y = math.cos(a)*distance + lean*.86, math.sin(a)*distance
        z = height*(.60 + .065*i + rng.uniform(-.025,.025))
        g.branch([(lean*.38,0,height*.44),(x*.59,y*.58,z*.87),(x,y,z)],
                 [radius*.50,radius*.32,radius*.09],bark,7-q)
        span = width*rng.uniform(.39,.58)
        g.bulb((x,y,z),(span,span*.91,height*.155),crown,11-q*2,6-q,.27,True,a)
        if q < 2:
            g.bulb((x+span*.23,y-span*.28,z+height*.065),(span*.77,span*.63,height*.105),
                   lit,10-q,5-q,.26,True,a-.5)
    if name.endswith("birch") and q < 2:
        for i in range(8 - q*3):
            z = .45 + i*.39
            squeeze = radius*(1-z/(height*1.45))
            a = i*2.15
            x,y = lean*.76*max(0,(z-height*.19)/(height*.39)),0
            g.block((x+math.cos(a)*squeeze*.98,y+math.sin(a)*squeeze*.98,z),
                    (.12,.05,.052),"oakdark",.016,(0,.16,a-math.pi/2),simple=True)


def stone(g, name):
    q = g.detail
    shapes = {
        "slope_lichen_boulder": ((0,0,0,1.16,.83,.88,"stonecool"),(-.28,.07,.63,.74,.51,.22,"moss"),(.83,.27,0,.46,.38,.38,"stonelight")),
        "slope_split_shale": ((-.36,.09,0,.84,.57,1.10,"stone"),(.64,-.10,0,.49,.56,.63,"stonecool"),(-.36,.02,.68,.77,.48,.23,"stonelight")),
        "terrace_elf_marker": ((0,0,0,.35,.30,.40,"stonecool"),(0,0,.29,.26,.23,.86,"stonelight"),(0,.03,.93,.21,.17,.23,"sand")),
    }[name]
    for i,(x,y,z,w,d,h,tone) in enumerate(shapes):
        g.rock((x,y,z),(w,d,h),tone, 9 if not i else 7,i*.32-.11)
    if name.endswith("marker"):
        mark = [(0,-.196,.50),(-.10,-.238,.72),(0,-.220,.90),(.10,-.222,.72),(0,-.196,.50)]
        g.branch(mark,[.021]*5,"rune",5,False)
    elif q==0:
        for i in range(3):
            g.rock((.55+i*.23,-.68+i*.1,0),(.20,.17,.14),"stone",6)


def undergrowth(g, name):
    q, rng = g.detail,g.seed
    if name == "ground_fern_arc":
        for i in range((8,5,4)[q]):
            a = i*2.40
            g.blade((0,0,0), rng.uniform(.26,.64), rng.uniform(.44,.77), .11, a,
                    "grasslight" if i%2 else "bush", 3 if q==0 else 2)
            if q==0:
                x,y = math.cos(a)*.23,math.sin(a)*.23
                g.blade((x,y,.17),.14,.20,.052,a-.78,"meadow",2)
                g.blade((x,y,.19),.14,.24,.046,a+.73,"grasslight",2)
        return
    if name == "ground_clover_mat":
        for i in range((14,8,5)[q]):
            a,r=i*2.399,.24*math.sqrt(i)
            x,y=math.cos(a)*r,math.sin(a)*r
            g.bulb((x,y,rng.uniform(.065,.13)),(.12,.096,.06),
                   ("moss","bush","meadow")[i%3],6,3,.14,True,a)
            if q==0 and i in (0,3,7):
                g.bulb((x,y,.22),(.079,.070,.077),"white" if i==0 else "flower",6,3,.16)
        return
    for i in range((17,9,5)[q]):
        a=i*2.399
        x,y=rng.uniform(-.55,.55),rng.uniform(-.37,.37)
        g.blade((x,y,0),rng.uniform(.16,.53),rng.uniform(.19,.42),rng.uniform(.033,.066),a,
                ("grass","meadow","grasslight","oakleaf")[i%4],3 if q<1 else 2)


def build():
    SOURCE.mkdir(parents=True,exist_ok=True)
    library = SOURCE / "VS04_Woodland_Details.blend"
    scene = bpy.data.scenes.new("VS04 · Woodland and terrace detail sources")
    scene.unit_settings.system = "METRIC"
    material = bpy.data.materials.new("VS04 detail · shared environment palette")
    material.use_nodes = True
    texture = material.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image = bpy.data.images.load(str(HERE.parent.parent / "VS01/Assets/_Game/Art/Environment/EnvironmentPalette.png"),check_existing=False)
    texture.image.pack()
    shader = next(node for node in material.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value = .78
    material.node_tree.links.new(texture.outputs["Color"],shader.inputs["Base Color"])
    groups = (("Canopy",tree,("canopy_ancient_oak","canopy_autumn_birch","canopy_ridgeline_fir","terrace_alder")),
              ("Stone",stone,("slope_lichen_boulder","slope_split_shale","terrace_elf_marker")),
              ("Ground cover",undergrowth,("ground_fern_arc","ground_clover_mat","ground_tuft_dense")))
    counts = {}
    window = bpy.context.window
    original = window.scene
    try:
        window.scene = scene
        for group,create,names in groups:
            collection = bpy.data.collections.new(group)
            scene.collection.children.link(collection)
            for name in names:
                counts[name] = []
                for level in range(3):
                    art = MeshArt(sum(map(ord,name))*17,level)
                    create(art,name)
                    obj = KIT["create_object"](f"{name}_LOD{level}",art,collection,material)
                    counts[name].append(sum(len(face)-2 for face in art.faces))
                    obj.select_set(True)
        bpy.ops.export_scene.fbx(filepath=str(SOURCE / "VS04_Woodland_Details.fbx"),use_selection=True,
            object_types={"MESH"},axis_forward="-Z",axis_up="Y",global_scale=1,apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_NONE",bake_space_transform=True,bake_anim=False,
            add_leaf_bones=False,path_mode="STRIP",use_mesh_modifiers=True)
        for i,obj in enumerate(scene.objects):
            model,level=obj.name.rsplit("_LOD",1)
            index=list(counts).index(model)
            obj.location=((index%5)*10,(index//5)*16 + int(level)*10,0)
            obj.hide_set(False)
        bpy.data.libraries.write(str(library),{scene},fake_user=True,compress=True)
        (SOURCE/"Geometry.json").write_text(json.dumps(counts,indent=2)+"\n",encoding="utf-8")
        print(json.dumps({"models":len(counts),"meshes":sum(map(len,counts.values())),"geometry":counts}))
    finally:
        window.scene = original
        for obj in list(scene.objects):
            bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.scenes.remove(scene)


if __name__ == "__main__":
    build()
