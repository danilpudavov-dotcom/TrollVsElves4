"""Build the two VS04 camp landmarks from the approved environment sheets."""

import json
import math
from pathlib import Path
import runpy

import bpy
from mathutils import Euler, Vector


HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = HERE.parent / "Blender/Environment/TrollCamp"
KIT = runpy.run_path(str(HERE / "map_environment.py"))
MeshArt = KIT["MeshArt"]
HUT_SCALE = 1.6


def at(a, b, t):
    return tuple(x+(y-x)*t for x,y in zip(a,b))


def round_log(g,a,b,r,tone="oak",cuts=True):
    q=g.detail
    g.branch([a,at(a,b,.30),b],[r*.86,r,r*.81],tone,7-q)
    if cuts and q==0:
        g.branch([at(a,b,.986),at(a,b,1.008)],[r*.69,r*.67],"cut",6)


def board(g, pos, size, tone, yaw=0):
    x,y,z=(s/2 for s in size)
    rotation=Euler((0,0,yaw)).to_matrix()
    points=[tuple(rotation @ Vector(p)+Vector(pos)) for p in
            ((-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),(-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z))]
    g.add(points,[(3,2,1,0),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7),(4,5,6,7)],tone,[0,2,1,1,2,3])


def lash(g, a, b, radius, count=3):
    axis=(Vector(b)-Vector(a)).normalized()
    right=axis.cross(Vector((0,0,1))) if abs(axis.z)<.91 else axis.cross(Vector((0,1,0)))
    right.normalize()
    up=axis.cross(right)
    segments=(7,6,5)[g.detail]
    for j in range(count if g.detail==0 else max(1,count-1)):
        points=[]
        for i in range(segments+1):
            t=i/segments
            base=Vector(at(a,b,(j+t)/count))
            angle=math.tau*t+.30*j
            points.append(tuple(base+radius*(right*math.cos(angle)+up*math.sin(angle))))
        g.branch(points,[.026 if radius<.23 else .037]*len(points),"rope",4)


def skin(g,points,faces,tone,shades):
    g.add(points,faces,tone,shades,True)
    g.add([(x,y,z-.045) for x,y,z in points],[face[::-1] for face in faces],"shadecloth",1,True)


def stitch(g,p,across,scale=1):
    g.branch([(p[0]-across[0]*scale,p[1]-across[1]*scale,p[2]-.014),
              (p[0],p[1],p[2]+.025*scale),
              (p[0]+across[0]*scale,p[1]+across[1]*scale,p[2]-.014)],
                 [.017*scale]*3,"rope",4)


def hut(g):
    q,rng=g.detail,g.seed
    def roof(a, t, rag=0):
        front=max(0,math.cos(a))
        x=math.sin(a)*2.43*t+.08*(1-t)
        y=-.59*(1-t)-math.cos(a)*2.28*t
        z=3.10-(1.85-.52*front)*t**1.12-(.12+.05*math.sin(5*a))*math.sin(math.pi*t)
        return (x,y,z+rag*t**8)

    # Individual upright split logs leave a recessed opening in the front wall.
    wall_count=(30,23,16)[q]
    for i in range(wall_count):
        a=(i+.52)*math.tau/wall_count
        if math.cos(a)>.91: continue
        x,y=1.99*math.sin(a),-1.83*math.cos(a)
        height=roof(a,.79)[2]-.15
        board(g,(x,y,(height+.22)*.5),(.975*math.tau*1.94/wall_count,.25,height-.20),
              ("oak","oakdark","oak","ring")[i%4],a)
        if q==0 and i%2==0:
            g.rock((x*1.035,y*1.05,0),(.28,.28,.26+rng.uniform(-.05,.08)),
                   ("stone","stonelight","stonecool")[i%3],7,a)
    for i,a in enumerate((.52,1.12,1.79,2.52,3.22,3.94,4.59,5.25,5.77)):
        x,y=2.06*math.sin(a),-1.92*math.cos(a)
        g.rock((x*1.01,y*1.01,0),(.32,.33,.31),"stonecool" if i%2 else "stone",7,a)
        base=(x,y,.17)
        end=(x*.89,y*.92,roof(a,.80)[2]+.075)
        round_log(g,base,end,.145 if i%2 else .16,"oaklight" if i%3==0 else "oak")
        if q==0 and i%2==0: lash(g,at(base,end,.08),at(base,end,.18),.17,2)

    g.block((0,-.54,.052),(1.81,2.61,.104),"oakdark",.04,simple=True)
    for i in range(7 if q==0 else 4):
        g.block((0,-1.92+(i+.5)*(1.08/(7 if q==0 else 4)),.09),(1.47,.135 if q==0 else .22,.12),
                "oak" if i%2 else "oakdark",.024,simple=True)
    for side in (-1,1):
        base=(side*.76,-1.85,.13); end=(side*.70,-1.74,2.18)
        round_log(g,base,end,.145,"oak")
        if q<2: lash(g,at(base,end,.08),at(base,end,.16),.171,2)
        x=side*1.00
        g.rock((x,-1.96,0),(.33,.31,.39),"stone",8,side*.4)
        g.branch([(x,-1.99,.23),(side*1.14,-2.015,.69),(side*1.17,-1.99,1.20),
                  (side*1.12,-1.93,1.62),(side*.94,-1.82,2.04)],
                 [.181,.16,.118,.064,.008],"bone",10-q*2)
        if q==0: lash(g,(side*1.096,-1.997,.51),(side*1.126,-2.01,.60),.174,2)
    round_log(g,(-.84,-1.83,1.98),(.82,-1.82,2.00),.13,"oakdark")
    # The wooden interior stays recessed behind the dark doorway.
    g.block((0,.63,1.03),(2.0,.22,1.96),"oakdark",.04,simple=True)
    g.block((0,.47,.29),(1.64,.30,.42),"iron",.045,simple=True)
    for side in (-1,1):
        board(g,(side*.91,-.44,.95),(.15,2.08,1.88),"oakdark")

    panels=(12,10,8)[q]
    slices=(4,3,2)[q]
    tones=("red","red","redlight","red","shadecloth","red","redlight","red","shadecloth","red","redlight","red")
    for index in range(panels):
        a0=(index-.5)*math.tau/panels
        a1=(index+.5)*math.tau/panels
        points=[]
        radial=(.047,.33,.63,.85,1.0) if q==0 else (.049,.48,.80,1.0)
        for t in radial:
            for i in range(slices+1):
                a=a0+(a1-a0)*i/slices
                rag=.034*math.sin(11*a) if i in (0,slices) else .052*math.sin(index*1.72+i*3.1)-(.14 if i%2 else .02)
                points.append(roof(a,t,rag))
        faces=[]
        shades=[]
        stride=slices+1
        for row in range(len(radial)-1):
            for j in range(slices):
                i=row*stride+j
                faces.append((i,i+stride,i+stride+1,i+1))
                shades.append((3 if row==1 else 2)+(1 if j == 0 and index%3==0 else 0))
        skin(g,points,faces,tones[index%len(tones)],shades)
        if q<2:
            for t in ((.53,.67,.81,.89) if q==0 else (.67,.84)):
                point=roof(a1,t)
                stitch(g,(point[0],point[1],point[2]+.010),(.050*math.cos(a1),.047*math.sin(a1)),.84)

    for i,a in enumerate((-.90,.88,2.38,3.26,4.17)):
        base=roof(a,1.02)
        top=(.08+.085*math.sin(a),-.596,3.18)
        a1=(base[0],base[1],base[2]+.105)
        round_log(g,a1,top,.114,"oak" if i%2 else "oakdark")
        if q<2: lash(g,at(a1,top,.19),at(a1,top,.28),.138,2)
    for end in ((-.36,-.63,3.47),(.43,-.58,3.52),(.08,-.55,3.60)):
        round_log(g,(.08,-.59,3.05),end,.097,"oaklight")
    lash(g,(.08,-.59,3.07),(.08,-.59,3.23),.24,2)

    # Scalloped dyed flap over the mouth, with an off-centre painted bone mark.
    points=[]
    for i in range(9):
        t=-1+i/4
        z=2.49-.26*abs(t)
        points.extend([(t*.83,-1.99+abs(t)*.18,z),(t*.94,-2.16+abs(t)*.24,z-.24-(i%3)*.07)])
    skin(g,points,[(2*i,2*i+1,2*i+3,2*i+2) for i in range(8)],"red",[2,2,3,3,2,2,1,2])
    if q<2:
        g.add([(-.30,-2.07,2.38),(.03,-2.085,2.35),(.34,-2.06,2.41),(.10,-2.121,2.29),(-.10,-2.13,2.27)],
              [(0,1,4),(1,3,4),(1,2,3)],"bone")
    if q==0:
        for i in range(5):
            z=.13+(.24 if i>2 else 0)
            y=.15+(i%3)*.25
            round_log(g,(1.59,y,z),(2.18,y,z),.106,"oakdark")
    for side in (-1,1):
        g.rock((side*1.58,-1.80,0),(.22,.25,.19),"stonelight",6)


def hanging_panel(g,x,y,z,width,height,tone):
    points=[]
    for i in range(8):
        t=(i/7-.5)*width
        points.extend([(x+t,y,z),(x+t*.90,y-.083-.023*(i%2),z-height*(.79+.18*(i%3)/2))])
    skin(g,points,[(2*i,2*i+1,2*i+3,2*i+2) for i in range(7)],tone,[2,3,3,2,2,2,2])


def market_stamp(g,name,x,y,z,scale=1,tone="oakdark"):
    p=lambda u,v: (x+u*scale,y,z+v*scale)
    if name=="smith":
        g.beam(p(-.29,-.25),p(.21,.23),.107*scale,.056*scale,tone,.026,simple=True)
        g.block(p(.12,.15),(.47*scale,.074*scale,.183*scale),tone,.034,(0,.65,0),simple=True)
    elif name=="shaman":
        g.bulb(p(0,-.12),(.208*scale,.045*scale,.159*scale),tone,8,4,.09)
        g.block(p(0,.085),(.125*scale,.050*scale,.27*scale),tone,.025,simple=True)
        g.block(p(0,.228),(.21*scale,.059*scale,.067*scale),tone,.016,simple=True)
    else:
        border=[p(0,.28),p(.27,0),p(0,-.28),p(-.27,0),p(0,.28)]
        g.branch(border,[.028*scale]*5,tone,5,False)
        g.add([p(0,.16),p(-.153,0),p(0,-.16),p(.153,0)],[(0,1,2,3),(3,2,1,0)],tone)


def carved_stamp(g,name,x,y,z):
    outline={
        "smith": ((-.40,-.22),(.06,.11),(-.07,.23),(.18,.37),(.39,.17),(.21,.03),(.13,.06),(-.30,-.31)),
        "shaman": ((-.26,-.04),(-.14,.095),(-.095,.24),(.10,.24),(.13,.095),(.26,-.05),(.20,-.26),(-.19,-.26)),
        "relics": ((0,.34),(.31,0),(0,-.34),(-.31,0)),
    }[name]
    verts=[(x+u*.48,y,z+v*.48) for u,v in outline]
    ids=tuple(range(len(verts)))
    g.add(verts,[ids,ids[::-1]],"sack")


def urn(g,x,y,z,w,h,tone):
    sides=9-g.detail*2
    profile=((0,.62),(.11,.79),(.34,1),(.64,.89),(.82,.48),(.94,.46),(1,.57))
    loops=[]
    for t,r in profile:
        loops.append([(x+w*r*math.cos(i*math.tau/sides),y+w*r*math.sin(i*math.tau/sides),z+t*h) for i in range(sides)])
    g.loft(loops,tone,True,[1,2,2,3,2,2])


def trading_props(g,name,x):
    q=g.detail
    if name=="smith":
        g.block((x-.88,-.77,1.08),(.76,.55,.18),"oak",.055,simple=True)
        g.block((x-.88,-.77,1.33),(.60,.38,.28),"iron",.050)
        g.block((x-.88,-.77,1.49),(1.14,.47,.145),"iron",.039)
        g.branch([(x-1.31,-.77,1.46),(x-1.67,-.77,1.47),(x-1.87,-.77,1.52)], [.163,.087,.015],"iron",7,False)
        for i in range(4 if q==0 else 2):
            g.block((x+.48+.40*(i%3),-.94+.31*(i//3),1.027+.15*(i//3)),(.31,.24,.14),
                    "gold" if i%3 else "stonelight",.048,simple=True)
    elif name=="shaman":
        for a,b,w,h,tone in ((-.92,-.70,.31,.58,"dirt"),(.01,-.63,.37,.74,"red"),(.82,-.93,.23,.49,"oaklight"),
                             (1.14,.12,.19,.38,"tealcloth"))[:4 if q==0 else 3]:
            urn(g,x+a,b,.934,w,h,tone)
        if q<2:
            for j in range(4 if q==0 else 2):
                p=(x-1.04+j*.65,-1.13,2.58+.04*(j%2))
                g.branch([p,(p[0]+.018,p[1],p[2]-.44)],[.016,.013],"rope",5)
                for k in range(3 if q==0 else 2):
                    g.bulb((p[0]+(.07 if k%2 else -.068),p[1]-.042,p[2]-.25-k*.095),
                           (.090,.046,.16),"moss" if k%2 else "meadow",7,4,.16,True,k*.51)
    else:
        g.block((x+.79,-.56,1.15),(.91,.64,.43),"oakdark",.071)
        g.block((x+.79,-.56,1.43),(.91,.64,.22),"oak",.096)
        for side in (-1,1):
            g.block((x+.79+side*.27,-.56,1.29),(.098,.67,.48),"iron",.040,simple=True)
        g.bulb((x+.79,-.90,1.31),(.088,.046,.073),"gold",7,4,.08)
        for j in range(3):
            xx=x-1.35+.40*j
            g.rock((xx,-.63,.94),(.17,.145,.47+.10*(j%2)),"stonecool" if j else "stonelight",6,j*.25)
            if q<2: market_stamp(g,"relics",xx,-.772,1.17+j*.025,.29,"rune")


def market(g):
    q,rng=g.detail,g.seed
    # +X in this source faces the existing smith after Unity's 180-degree placement.
    shops=((5.76,"smith","redlight"),(0,"shaman","moss"),(-5.76,"relics","rune"))
    bays=(8.53,2.86,-2.86,-8.53)
    for j,x in enumerate(bays):
        for y in (-1.47,1.52):
            z=3.51 if y<0 else 2.92
            base=(x,y,.16); end=(x+(.078 if x>0 else -.070),y+(.09 if y<0 else .08),z+.12)
            g.rock((x,y,0),(.31,.33,.32),"stonecool" if j%2 else "stone",7,j*.42)
            round_log(g,base,end,.22,"oak" if j%2 else "oaklight")
            if q<2 and y<0:
                lash(g,at(base,end,.08),at(base,end,.15),.246,2)
                if q==0: lash(g,at(base,end,.82),at(base,end,.89),.225,2)
            if y<0 and q==0:
                g.branch([(x-.08,y-.214,.76),(x+.019,y-.221,1.37),(x-.048,y-.207,2.35)],
                         [.018,.017,.007],"oakdark",5)
    for x,name,apron in shops:
        yShift=-.10 if name=="shaman" else .035
        board(g,(x,1.505,1.28),(5.70,.093,2.36),"oakdark")
        for i in range((10,6,2)[q]):
            n=(10,6,2)[q]; width=5.56/n
            xx=x-2.78+(i+.5)*width
            board(g,(xx,1.49,1.28),(width*.95,.18,2.35+rng.uniform(-.054,.05)),
                  ("oakdark","oak","ring","oak")[i%4],rng.uniform(-.015,.015))
        round_log(g,(x-2.78,1.64,1.19),(x+2.78,1.64,1.19),.115,"oak",False)
        round_log(g,(x-2.78,1.62,.24),(x+2.78,1.62,.24),.108,"oakdark",False)
        for i in range((10,6,2)[q]):
            n=(10,6,2)[q]; w=4.64/n
            xx=x-2.32+(i+.5)*w
            board(g,(xx,-.89+yShift,.443),(w*.95,.32,.716),("oak","oakdark","oak","ring")[i%4])
        g.block((x,-.90+yShift,.848),(4.86,.79,.162),"oaklight",.077)
        round_log(g,(x-2.40,-1.10+yShift,.20),(x+2.40,-1.10+yShift,.20),.105,"oakdark",False)
        hanging_panel(g,x,-1.314+yShift,.91,1.17,.62,apron)
        if q<2: trading_props(g,name,x)
        # Forward lintel stays above the sightline to the goods and unifies all bays.
        round_log(g,(x-2.852,-1.48,3.30),(x+2.852,-1.48,3.31),.177,"oak")
        round_log(g,(x-2.85,1.50,2.74),(x+2.85,1.50,2.75),.156,"oakdark",False)
        if q<2:
            for side in (-1,1):
                round_log(g,(x+side*2.71,-1.48,2.36),(x+side*1.92,-1.45,3.26),.125,"oaklight",False)
        cloth_count=(6,4,3)[q]
        for i in range(cloth_count):
            xa=x-2.851+5.702*i/cloth_count
            xb=x-2.851+5.702*(i+1)/cloth_count
            points=[]
            rows=(0,.24,.55,.82,1) if q==0 else (0,.30,.68,1)
            across=3 if q==0 else 2
            for t in rows:
                for k in range(across):
                    portion=k/(across-1)
                    xx=xa+(xb-xa)*portion
                    sag=-.13*math.sin(math.pi*portion)*math.sin(math.pi*t)
                    yy=-1.87+3.70*t
                    rag=(.093*math.sin(i*2.21+k*3.41)-.13*(k%2))*max(1-t,0)**5
                    peak=.26*max(0,1-abs(xx-x)/2.85) if name=="shaman" else .06*math.sin(xx*.7)
                    zz=3.29-.53*t+.20*math.sin(math.pi*t)+sag+rag+peak
                    points.append((xx,yy,zz))
            faces=[(across*j+k,across*j+k+1,across*(j+1)+k+1,across*(j+1)+k)
                   for j in range(len(rows)-1) for k in range(across-1)]
            tone=("red","red","redlight","leather","red","redlight")[i%6]
            skin(g,points,faces,tone,[2,2,3,2,3,2,2,1])
            if q==0 and i%2==0:
                for j in (1,2,3): stitch(g,points[3*j],(.035,.025),.72)
        g.block((x,-1.958,2.81),(1.17,.13,.69),"cut",.095)
        if q<2:
            for side in (-1,1):
                g.branch([(x+side*.43,-1.83,3.38),(x+side*.43,-2.03,3.30),
                          (x+side*.43,-2.05,3.11)],[.038,.036,.034],"rope",6)
            market_stamp(g,name,x,-2.034,2.82,.81)
        if q<2:
            # A matching small maker's board on the rear remains legible from the game camera.
            g.block((x,1.639,2.05),(.70,.11,.44),"oak",.051,simple=True)
            carved_stamp(g,name,x,1.708,2.06)
        if q==0:
            g.bulb((x+1.93,-1.49,2.40),(.102,.102,.164),"flamelight",7,4,.11)
            g.block((x+1.93,-1.49,2.50),(.23,.22,.07),"iron",.024,simple=True)
            g.branch([(x+1.93,-1.49,2.51),(x+1.93,-1.49,2.74)],[.029,.025],"iron",6)
    for x in (-8.52,8.52):
        for j in range(5 if q==0 else 3):
            y=-.98+j*(.51 if q==0 else .91)
            board(g,(x,y,.58),(.17,.43 if q==0 else .85,1.0),"oak" if j%2 else "oakdark")
        round_log(g,(x,-1.49,3.29),(x,1.50,2.83),.163,"oakdark")


def studio(scene):
    def aim(obj,target): obj.rotation_euler=(Vector(target)-obj.location).to_track_quat("-Z","Y").to_euler()
    def camera(name,location,target,size):
        data=bpy.data.cameras.new(name); data.type="ORTHO"; data.ortho_scale=size
        obj=bpy.data.objects.new(name,data); scene.collection.objects.link(obj)
        obj.location=location; aim(obj,target)
        return obj
    scene.camera=camera("01 · Camp landmarks",(19,-29,18),(3,1,1.4),25.5)
    for name,x,y,size,center,depth in (("Troll hut",-6,-3,10.4,2.50,9.3),
                                       ("Common market",7,4,19.5,1.68,6.2)):
        camera(name+" · front",(x,y-32,center),(x,y,center),size)
        camera(name+" · rear",(x,y+32,center),(x,y,center),size)
        camera(name+" · left",(x-28,y,center),(x,y,center),depth)
        camera(name+" · right",(x+28,y,center),(x,y,center),depth)
        camera(name+" · three quarters",(x+12,y-17,9),(x,y,center),size)
    for name,loc,power,area,color in (("Warm key",(-6,-8,17),2600,11,(1,.79,.61)),
        ("Sky fill",(6,-15,11),1950,14,(.77,.86,1)),("Roof rim",(0,13,16),2800,11,(1,.87,.68))):
        data=bpy.data.lights.new(name,"AREA"); data.energy=power; data.shape="DISK"; data.size=area; data.color=color
        obj=bpy.data.objects.new(name,data); scene.collection.objects.link(obj); obj.location=loc; aim(obj,(1,1,0))
    scene.world=bpy.data.worlds.new("Warm daylight"); scene.world.use_nodes=True
    background=next(n for n in scene.world.node_tree.nodes if n.type=="BACKGROUND")
    background.inputs[0].default_value=(.24,.19,.15,1)
    background.inputs[1].default_value=.58
    stage=bpy.data.meshes.new("Matte sand stage")
    stage.from_pydata([(-70,-50,-.035),(70,-50,-.035),(70,50,-.035),(-70,50,-.035)],[],[(0,1,2,3)])
    platform=bpy.data.objects.new("Studio ground",stage); scene.collection.objects.link(platform)
    surface=bpy.data.materials.new("Warm stone studio floor"); surface.use_nodes=True
    surface_node=next(n for n in surface.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
    surface_node.inputs["Base Color"].default_value=(.39,.31,.23,1)
    surface_node.inputs["Roughness"].default_value=.90
    stage.materials.append(surface)
    scene.render.resolution_x=1500; scene.render.resolution_y=1000


def build():
    OUT.mkdir(parents=True,exist_ok=True)
    counts={}
    window,previous=bpy.context.window,bpy.context.window.scene
    scene=bpy.data.scenes.new("VS04 · Troll hut and common market")
    scene.unit_settings.system="METRIC"
    material=bpy.data.materials.new("Camp · shared terrain atlas")
    material.use_nodes=True
    tex=material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image=bpy.data.images.load(str(ROOT/"VS01/Assets/_Game/Art/Environment/EnvironmentPalette.png"),check_existing=False)
    tex.image.pack()
    node=next(n for n in material.node_tree.nodes if n.type=="BSDF_PRINCIPLED")
    node.inputs["Roughness"].default_value=.76
    material.node_tree.links.new(tex.outputs["Color"],node.inputs["Base Color"])
    models={"troll_hut":(hut,(-6,-3,0)),"shared_market":(market,(7,4,0))}
    try:
        window.scene=scene
        for name,(make,_) in models.items():
            collection=bpy.data.collections.new(name+" · Visual")
            scene.collection.children.link(collection)
            counts[name]=[]
            for level in range(3):
                art=MeshArt(sum(map(ord,name))*17,level)
                make(art)
                if name=="troll_hut":
                    art.verts=[tuple(component*HUT_SCALE for component in vertex) for vertex in art.verts]
                obj=KIT["create_object"](f"camp_{name}_LOD{level}",art,collection,material)
                obj.select_set(True)
                counts[name].append(sum(len(face)-2 for face in art.faces))
        markers=bpy.data.collections.new("Attachment markers")
        scene.collection.children.link(markers)
        for name,position in {"Hut_Front" : (0,-1.98*HUT_SCALE,1.25*HUT_SCALE),"Market_Smith" : (5.76,-1.6,2.1),
                              "Market_Shaman" : (0,-1.6,2.1),"Market_Relics" : (-5.76,-1.6,2.1)}.items():
            mark=bpy.data.objects.new(name,None); markers.objects.link(mark)
            mark.location=position; mark.empty_display_size=.22; mark.select_set(True)
        out=OUT/"VS04_Troll_Camp.fbx"
        bpy.ops.export_scene.fbx(filepath=str(out),use_selection=True,object_types={"MESH","EMPTY"},
            axis_forward="-Z",axis_up="Y",global_scale=1,apply_unit_scale=True,apply_scale_options="FBX_SCALE_NONE",
            bake_space_transform=True,bake_anim=False,add_leaf_bones=False,path_mode="STRIP",use_mesh_modifiers=True)
        for obj in list(scene.objects):
            if obj.type=="MESH":
                key,lod=obj.name.removeprefix("camp_").rsplit("_LOD",1)
                obj.location=models[key][1]
                if lod!="0": obj.hide_render=True; obj.hide_viewport=True
            else:
                obj.location+=Vector(models["troll_hut" if obj.name.startswith("Hut_") else "shared_market"][1])
                obj.hide_render=True; obj.hide_set(True)
        studio(scene)
        bpy.data.libraries.write(str(OUT/"VS04_Troll_Camp.blend"),{scene},fake_user=True,compress=True)
        (OUT/"Geometry.json").write_text(json.dumps(counts,indent=2)+"\n",encoding="utf-8")
        print(json.dumps({"triangles":counts,"file":str(out)}))
    finally:
        window.scene=previous
        for obj in list(scene.objects): bpy.data.objects.remove(obj,do_unlink=True)
        bpy.data.scenes.remove(scene)


if __name__=="__main__":
    build()
