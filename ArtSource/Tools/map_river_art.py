"""Author the VS04 crossings, banks and water plants in Blender."""

import json
import math
from pathlib import Path
import runpy

import bpy


HERE = Path(__file__).resolve().parent
PROJECT = HERE.parent.parent
OUTPUT = HERE.parent / "Blender/Environment/RiverLayer"
KIT = runpy.run_path(str(HERE / "map_environment.py"))
MeshArt = KIT["MeshArt"]


def bridge(g, arch):
    q, rng = g.detail,g.seed
    rise = .33 if arch else .065
    def deck(x):
        return .25 + rise * (1-(x/7.0)**2)

    for side in (-1,1):
        for end in (-1,1):
            x = end*6.28
            y = side*4.54
            for z, size, tone in ((-.38,(1.64,.89,.76),"stonecool"),(.04,(1.53,.81,.33),"stone"),
                                  (.26,(1.57,.95,.20),"stonelight")):
                g.block((x,y,z),size,tone,.10)
            if q==0:
                g.block((x+end*.36,y+side*.39,.057),(.23,.095,.25),"moss",.045)
        beam_spans = (-6.65,-4.43,-2.22,0,2.22,4.43,6.65) if q<2 else (-6.65,-3.3,0,3.3,6.65)
        for a,b in zip(beam_spans,beam_spans[1:]):
            g.beam((a,side*3.13,deck(a)-.27),(b,side*3.13,deck(b)-.27),.37,.35,"oakdark",.07)
            g.beam((a,side*4.52,deck(a)-.11),(b,side*4.52,deck(b)-.11),.28,.35,"oak",.068)
        posts=(-6.66,-4.44,-2.23,0,2.23,4.44,6.66) if q<1 else (-6.66,-3.33,0,3.33,6.66)
        for i,x in enumerate(posts):
            tall = 1.22 if i in (0,len(posts)-1) else 1.06
            z=deck(x)
            g.block((x,side*4.61,z+tall*.48),(.34,.32,tall),"oak",.065)
            g.block((x,side*4.61,z+tall),(.51,.48,.20),"oaklight",.074)
            if q<2:
                g.block((x,side*4.61,z+.25),(.385,.38,.16),"iron",.034)
                g.bulb((x,side*4.82,z+.25),(.067,.041,.067),"gold",7,4,.09)
                if i in (0,len(posts)-1):
                    g.block((x,side*4.61,z+tall-.29),(.407,.395,.12),"rope",.028)
            if q==0 and i in (1,len(posts)-2):
                for k in range(3):
                    g.block((x,side*4.61,z+.70+k*.053),(.38,.366,.036),"rope",.017,simple=True)
        for i,(a,b) in enumerate(zip(posts,posts[1:])):
            for h,w,tone in ((.93,.245,"oaklight"),(.48,.16,"oak")) if q<2 else ((.86,.24,"oaklight"),):
                g.beam((a,side*4.62,deck(a)+h),(b,side*4.62,deck(b)+h),w,.18,tone,.050)
            if q==0:
                g.beam((a+.18,side*4.55,deck(a)+(.66 if i%2 else .33)),
                       (b-.18,side*4.55,deck(b)+(.33 if i%2 else .66)),.115,.11,"oakdark",.024)
    n=(27,18,11)[q]
    for i in range(n):
        x=(i+.5)*14/n-7
        z=deck(x)-rng.uniform(0,.026)
        tone=("oaklight","oak","cut","oaklight","oak")[i%5]
        g.block((x,0,z),(13.85/n,9.20+rng.uniform(-.08,.08),.165),tone,.032,
                (0,math.atan(2*rise*x/49),0))
        if q==0:
            for side in (-1,1):
                g.bulb((x,side*4.16,z+.084),(.042,.046,.023),"iron",6,3,.12)
            if i%2==0:
                y=rng.uniform(-2.2,2.2)
                for shift in (-.11,.07):
                    g.branch([(x+shift-.04,y-.47,z+.086),(x+shift+.014,y-.07,z+.087),
                              (x+shift-.035,y+.64,z+.085)],
                             [.006,.017,.004],"oakdark",4,False)
    for end in (-1,1):
        g.block((end*6.88,0,.225),(.25,9.27,.20),"oakdark",.056)


BANKS = {
    "shore_moss_stack": ((-.45,0,0,.75,.50,.92,"stonecool"),(.64,.03,0,.73,.60,.59,"stone"),
                         (-.43,-.07,.69,.50,.41,.13,"moss"),(.31,-.42,0,.26,.23,.27,"stonelight")),
    "shore_shingle_fan": ((-.58,.19,0,.58,.34,.25,"stone"),(.18,-.21,0,.57,.34,.33,"stonelight"),
                           (.77,.26,.02,.36,.33,.31,"stonecool"),(-.21,-.54,0,.32,.25,.21,"stonecool")),
    "shore_flat_ledges": ((-.37,.03,0,.91,.58,.44,"stonecool"),(-.21,.05,.32,.83,.50,.16,"stonelight"),
                         (.82,-.18,0,.39,.39,.35,"stone"),(-.38,.22,.46,.54,.34,.11,"moss")),
    "shore_leaning_boulders": ((0,0,0,.56,.63,1.05,"stone"),(.68,.41,0,.60,.47,.42,"stonecool"),
                               (-.63,.18,0,.42,.49,.59,"stonelight"),(.08,-.14,.86,.37,.45,.17,"moss")),
    "terrace_chalk_cluster": ((-.36,.07,0,.74,.50,.80,"stonelight"),(.52,.06,0,.65,.42,.51,"stone"),
                              (-.41,.03,.61,.52,.33,.14,"moss"))
}


def bank(g,name):
    for i,(x,y,z,sx,sy,sz,tone) in enumerate(BANKS[name]):
        g.rock((x,y,z),(sx,sy,sz),tone, 9 if i==0 else 7, .27-i*.49)
        if tone=="moss":
            for j in range((5, 3, 1)[g.detail]):
                a=j*2.39
                p=(x+sx*.62*math.cos(a),y+sy*.57*math.sin(a),z+sz*.84)
                g.bulb(p,(sx*.48,sy*.40,.12),"grasslight" if j%3==0 else "moss",6,4,.24,True,a)
    if g.detail==0:
        for i in range(4):
            x=.85 + .15*i
            g.rock((x,-.21+.18*i,0),(.16,.14,.12+.03*i),"stone" if i%2 else "stonelight",6)


def reeds(g):
    q=g.detail
    rng=g.seed
    for i in range((16,10,6)[q]):
        a=i*2.399
        x,y=rng.uniform(-.53,.53),rng.uniform(-.33,.33)
        h=rng.uniform(.29,.92)
        g.blade((x,y,0),h,rng.uniform(.16,.48),.054,a,("bush","meadow","grasslight")[i%3],3-q//2)
        if i%3==0:
            g.branch([(x,y,0),(x+.03,y,h*.66),(x+.09,y+.04,h+.12)], [.02,.015,.013],"pine",5)
            g.bulb((x+.087,y+.04,h+.085),(.046,.044,.14),"oakdark",6,4,.11)


def lilies(g, flower):
    q=g.detail
    sizes=((-0.41,.22,.31),(.28,.11,.44),(.11,-.28,.28),(-.18,-.24,.19),(.69,-.21,.24))
    for j,(x,y,r) in enumerate(sizes[:(5,4,3)[q]]):
        segments=12-q*2
        angle=j*1.52
        center=(x,y,.04 if j%2 else .061)
        ring=[]
        for i in range(segments+1):
            a=angle+.24+(math.tau-.48)*i/segments
            rr=r*(1+.07*math.sin(3*a+j))
            ring.append((x+rr*math.cos(a),y+rr*math.sin(a)*.87,center[2]+.025+.016*math.sin(4*a)))
        g.add([center,*ring],[(0,i+1,i+2) for i in range(segments)],
              ("pine","meadow","bush")[j%3],[1+(i+j)%3 for i in range(segments)],True)
        if q==0:
            for i in (2,5,8):
                edge=ring[i]
                g.branch([(x,y,center[2]+.006),(x+.72*(edge[0]-x),y+.72*(edge[1]-y),edge[2]+.009)],
                         [.008,.003],"grasslight",4,False)
    if flower:
        x,y=.23,.12
        for i in range(11-q*3):
            a=i*math.tau/(11-q*3)
            g.bulb((x+.107*math.cos(a),y+.107*math.sin(a),.128),(.115,.049,.043),
                   "white" if i%3 else "flower",7-q,4,.1,True,a)
        g.bulb((x,y,.156),(.077,.071,.047),"bud",7,4,.13)


def yew(g):
    q=g.detail
    g.branch([(0,0,-.045),(.04,.04,.48),(-.15,.06,1.13),(-.26,0,2.54)],
             [.16,.115,.071,.024],"oakdark",9-q*2)
    for i in range(5-q):
        a=i*2.39
        x,y=.50*math.cos(a),.47*math.sin(a)
        z=1.13+i*.33
        g.branch([(0,0,.75),(x*.70,y*.68,z-.18),(x,y,z)],[.068,.046,.020],"oak",6)
        g.bulb((x,y,z+.12),(.59,.51,.73),"pine" if i%2==0 else "pinelight",10-q*2,5-q,.23,True,a)
        if q==0:
            g.bulb((x+.11,y-.09,z+.43),(.35,.34,.40),"oakleaf",8,4,.22,True,a)


def build():
    OUTPUT.mkdir(parents=True,exist_ok=True)
    catalog={"bridge_elven_arch":lambda g:bridge(g,True),"bridge_elven_flat":lambda g:bridge(g,False),
             **{name:(lambda g,n=name:bank(g,n)) for name in BANKS},"shore_cattails":reeds,
             "river_lily_leaves":lambda g:lilies(g,False),"river_lily_bloom":lambda g:lilies(g,True),"terrace_yew":yew}
    counts={}
    scene=bpy.data.scenes.new("VS04 · Crossings and river sources")
    scene.unit_settings.system="METRIC"
    window,previous=bpy.context.window,bpy.context.window.scene
    material=bpy.data.materials.new("River models · shared palette")
    material.use_nodes=True
    tex=material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image=bpy.data.images.load(str(PROJECT/"VS01/Assets/_Game/Art/Environment/EnvironmentPalette.png"),check_existing=False)
    tex.image.pack()
    shader=next(node for node in material.node_tree.nodes if node.type=="BSDF_PRINCIPLED")
    shader.inputs["Roughness"].default_value=.76
    material.node_tree.links.new(tex.outputs["Color"],shader.inputs["Base Color"])
    try:
        window.scene=scene
        for i,(name,make) in enumerate(catalog.items()):
            collection=bpy.data.collections.new(name)
            scene.collection.children.link(collection)
            counts[name]=[]
            for lod in range(3):
                art=MeshArt(sum(map(ord,name))*17,lod)
                make(art)
                obj=KIT["create_object"](f"{name}_LOD{lod}",art,collection,material)
                obj.select_set(True)
                counts[name].append(sum(len(face)-2 for face in art.faces))
        bpy.ops.export_scene.fbx(filepath=str(OUTPUT/"VS04_River_Art.fbx"),use_selection=True,
            object_types={"MESH"},axis_forward="-Z",axis_up="Y",global_scale=1,apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_NONE",bake_space_transform=True,bake_anim=False,
            add_leaf_bones=False,path_mode="STRIP",use_mesh_modifiers=True)
        for obj in scene.objects:
            name,lod=obj.name.rsplit("_LOD",1)
            i=list(catalog).index(name)
            obj.location=((i%4)*19,(i//4)*41+int(lod)*12,0)
        bpy.data.libraries.write(str(OUTPUT/"VS04_River_Art.blend"),{scene},fake_user=True,compress=True)
        (OUTPUT/"Geometry.json").write_text(json.dumps(counts,indent=2)+"\n",encoding="utf-8")
        print(json.dumps({"models":len(counts),"meshes":sum(map(len,counts.values())),"geometry":counts}))
    finally:
        window.scene=previous
        for obj in list(scene.objects):
            bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.scenes.remove(scene)


if __name__=="__main__":
    build()
