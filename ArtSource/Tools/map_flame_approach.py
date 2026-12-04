"""Author the fire fixtures and approach rockwork for VS04."""

import json
import math
from pathlib import Path
import runpy

import bpy


HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = HERE.parent / "Blender/Environment/FireAndApproaches"
KIT = runpy.run_path(str(HERE / "map_environment.py"))
MeshArt = KIT["MeshArt"]


def block(g, center, size, tone, bevel=.055):
    g.block(center,size,tone,bevel)


def round_surface(g, center, radii, tone, seed, bands=7):
    """Use rounded shoulders with a flattened bedding surface and asymmetrical layers."""
    x,y,z=center
    a,b,h=radii
    sides=(15,10,7)[g.detail]
    loops=[]
    profile=((0,.82),(.08,.98),(.22,1),(.48,.98),(.71,.91),(.89,.73),(1,.54))
    if g.detail>0: profile=profile[:2]+profile[3::2]
    if bands<7: profile=profile[::2]
    for level,scale in profile:
        ring=[]
        for i in range(sides):
            angle=i*math.tau/sides+.21*seed
            sin=math.sin(angle); cos=math.cos(angle)
            shape=1+.088*math.sin(3*angle+seed)+.057*math.cos(5*angle-.5*seed)
            shift=(.15*a*level,-.10*b*level)
            ring.append((x+shift[0]+a*scale*shape*cos,y+shift[1]+b*scale*shape*sin,
                         z+h*(level+.085*level*math.sin(3*angle+.79*seed))))
        loops.append(ring)
    g.loft(loops,tone,True,[min(3,i//2+1) for i in range(len(loops)-1)])


def pottery(g, center, scale, tone, profile, faces, open_band=False):
    """Lathe a clean, recessed profile with smooth transitions around the rim."""
    x,y,z=center
    rings=[[(x+scale*r*math.cos(i*math.tau/faces),y+scale*r*math.sin(i*math.tau/faces),z+scale*h)
            for i in range(faces)] for r,h in profile]
    shades=[2 if i%4==0 else 1 for i in range(len(rings)-1)]
    if open_band:
        sides=[(i*faces+j,i*faces+(j+1)%faces,(i+1)*faces+(j+1)%faces,(i+1)*faces+j)
               for i in range(len(rings)-1) for j in range(faces)]
        g.add([p for ring in rings for p in ring],sides,tone,[v for v in shades for _ in range(faces)],True)
    else:
        g.loft(rings,tone,True,shades)


def iron_bowl(g, z, size):
    n=(24,16,12)[g.detail]
    pottery(g,(0,0,z),size,"iron",((.23,0),(.30,.055),(.43,.11),(.56,.24),(.64,.30),(.64,.36),
             (.54,.37),(.50,.29),(.34,.17),(.17,.14)),n)
    pottery(g,(0,0,z),size,"stonecool",((.58,.275),(.646,.28),(.668,.31),(.657,.349),(.602,.355)),n,True)
    for i in range(7 if g.detail==0 else 4):
        a=i*math.tau/(7 if g.detail==0 else 4)
        g.bulb((size*.624*math.cos(a),size*.624*math.sin(a),z+size*.294),
               (.036*size,.036*size,.038*size),"gold",8,4,.09)
    g.bulb((0,0,z+size*.238),(.41*size,.38*size,.084*size),"shadecloth",13,5,.25)


def coals(g, size, height, count):
    for i in range(count):
        angle=i*2.399
        radius=math.sqrt((i+.3)/count)*size*.38
        x,y=math.cos(angle)*radius,math.sin(angle)*radius
        r=size*g.seed.uniform(.079,.143)
        g.bulb((x,y,height+g.seed.uniform(-.031,.028)*size),(r,r*.75,r*.46),
               ("ember","red","flame","redlight")[i%4],(10,8,6)[g.detail],4,.21,True,angle)


def torch(g):
    q=g.detail
    g.branch([(0,0,-.045),(-.016,0,.42),(.039,-.024,1.10),(.036,-.02,1.72)],
             [.074,.091,.077,.064],"oak",(16,12,8)[q])
    g.branch([(-.027,-.058,.27),(-.019,-.084,.74),(.029,-.081,1.20),(.030,-.072,1.48)],
             [.023,.021,.015,.006],"oakdark",(8,6,5)[q])
    pottery(g,(0,0,1.61),.38,"iron",((.20,0),(.25,.05),(.48,.18),(.58,.42),
             (.56,.55),(.39,.55),(.31,.41),(.20,.29)),(22,16,10)[q])
    pottery(g,(0,0,1.62),.38,"oakdark",((.26,0),(.31,.08),(.30,.16),(.27,.17)),(16,10,8)[q])
    coals(g,.42,1.825,(9,5,3)[q])


def brazier(g):
    q=g.detail
    round_surface(g,(0,0,-.045),(.72,.67,.23),"stonecool",3)
    round_surface(g,(0,0,.11),(.54,.51,.22),"stone",1)
    pottery(g,(0,0,.20),.77,"iron",((.39,0),(.42,.05),(.32,.23),(.22,.45),(.26,.65),(.44,.77)),
            (22,16,10)[q])
    for j in range(4):
        a=math.tau*j/4+.37
        x,y=math.cos(a),math.sin(a)
        g.branch([(x*.50,y*.50,.20),(x*.43,y*.43,.36),(x*.22,y*.22,.60),(x*.34,y*.34,.80)],
                 [.086,.081,.066,.056],"iron",(11,8,6)[q])
        if q==0:
            g.bulb((x*.50,y*.50,.253),(.097,.097,.097),"gold",9,5,.10)
    iron_bowl(g,.72,1.13)
    coals(g,.88,1.018,(15,8,4)[q])


def campfire(g):
    q=g.detail
    n=(12,9,7)[q]
    for i in range(n):
        angle=(i+.10)*math.tau/n
        offset=.77+g.seed.uniform(-.04,.05)
        round_surface(g,(offset*math.cos(angle),offset*math.sin(angle),-.036),
                      (g.seed.uniform(.24,.32),g.seed.uniform(.26,.36),g.seed.uniform(.25,.36)),
                      ("stonecool","stone","stonelight","stone")[i%4],i)
    round_surface(g,(0,0,.005),(.80,.76,.14),"oakdark",1)
    for i in range(5 if q==0 else 4 if q==1 else 3):
        a=i*2.4+.22
        x,y=math.cos(a),math.sin(a)
        base=(x*.62,y*.62,.18)
        peak=(-x*.24,y*.20,.33+i*.038)
        g.branch([base,(x*.23,y*.22,.25),(x*.04,y*.14,.31),peak],[.133,.148,.118,.074],
                 "oakdark" if i%2 else "oak",(15,10,7)[q])
        g.bulb((x*.621,y*.622,.184),(.098,.095,.092),"cut",(12,9,7)[q],5,.09)
        if q<2:
            g.branch([(x*.37,y*.36,.321),(x*.21,y*.23,.355),(x*.045,y*.14,.375)],[.031,.044,.020],"ember",7)
    coals(g,1.12,.166,(18,10,5)[q])


def shoulder(g, moss):
    q=g.detail
    layers=((-.44,.17,0,.79,.64,.76),( .33,-.12,0,.63,.61,.55),(.81,.25,0,.36,.33,.31))
    for i,(x,y,z,rx,ry,h) in enumerate(layers):
        tone=("stonecool","stone","stonelight")[i]
        round_surface(g,(x,y,z),(rx,ry,h),tone,i+1)
        if i<2:
            round_surface(g,(x+.12,y-.04,z+h*.60),(rx*.87,ry*.87,h*.32),
                          "moss" if moss and i==0 else "stonelight",i+2,5)
        if q==0:
            g.rock((x+rx*.77,y-.32,0),(rx*.34,.24,.14+i*.059),"stone",9,i*.59)
    if moss:
        for i in range((8,5,3)[q]):
            a=i*2.399
            g.blade((-.38+.28*math.cos(a),.18+.31*math.sin(a),.72),
                    .105+g.seed.random()*.25,.19,.040,a,"grasslight" if i%2 else "grass",3)


def stone_tread(g):
    for i,(x,y,w,d) in enumerate(((-.59,0,.44,.28),(.22,.16,.34,.25),(.68,-.08,.24,.21),(-.16,-.28,.25,.13))):
        if g.detail==2 and i==3: continue
        round_surface(g,(x,y,-.035),(w,d,.104),("stonelight","stone","stonecool")[i%3],i+4,5)


def build():
    OUT.mkdir(parents=True,exist_ok=True)
    catalog={"torch":torch,"brazier":brazier,"campfire":campfire,
             "ramp_ledge":lambda g:shoulder(g,False),"ramp_moss":lambda g:shoulder(g,True),"ramp_tread":stone_tread}
    counts={}
    scene=bpy.data.scenes.new("VS04 · Fire fixtures and elven approach rocks")
    scene.unit_settings.system="METRIC"
    window,previous=bpy.context.window,bpy.context.window.scene
    material=bpy.data.materials.new("VS04 props · palette atlas")
    material.use_nodes=True
    texture=material.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image=bpy.data.images.load(str(ROOT/"VS01/Assets/_Game/Art/Environment/EnvironmentPalette.png"),check_existing=False)
    texture.image.pack()
    shader=next(node for node in material.node_tree.nodes if node.type=="BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value=.71
    material.node_tree.links.new(texture.outputs["Color"],shader.inputs["Base Color"])
    try:
        window.scene=scene
        for name,make in catalog.items():
            collection=bpy.data.collections.new(name)
            scene.collection.children.link(collection)
            counts[name]=[]
            for lod in range(3):
                art=MeshArt(sum(map(ord,name))*17,lod)
                make(art)
                obj=KIT["create_object"](f"polish_{name}_LOD{lod}",art,collection,material)
                obj.select_set(True)
                counts[name].append(sum(len(face)-2 for face in art.faces))
        bpy.ops.export_scene.fbx(filepath=str(OUT/"VS04_Fire_Approaches.fbx"),use_selection=True,
            object_types={"MESH"},axis_forward="-Z",axis_up="Y",global_scale=1,apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_NONE",bake_space_transform=True,bake_anim=False,
            add_leaf_bones=False,path_mode="STRIP",use_mesh_modifiers=True)
        for obj in scene.objects:
            name,lod=obj.name.removeprefix("polish_").rsplit("_LOD",1)
            i=list(catalog).index(name)
            obj.location=((i%3)*3.65,(i//3)*9+int(lod)*3.25,0)
        bpy.data.libraries.write(str(OUT/"VS04_Fire_Approaches.blend"),{scene},fake_user=True,compress=True)
        (OUT/"Geometry.json").write_text(json.dumps(counts,indent=2)+"\n",encoding="utf-8")
        print(json.dumps({"models":len(counts),"meshes":sum(map(len,counts.values())),"triangles":counts}))
    finally:
        window.scene=previous
        for obj in list(scene.objects): bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.scenes.remove(scene)


if __name__=="__main__":
    build()
