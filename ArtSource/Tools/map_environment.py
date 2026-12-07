"""Build the stylized VS04 environment kit in Blender 5.3."""
from pathlib import Path
import json
import math
import random
import struct
import zlib

import bpy
from mathutils import Euler, Vector


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "ArtSource/Blender/Environment"
DELIVERY = ROOT / "VS01/Assets/_Game/Art/Environment"
PALETTE = {
    "oak": "#9C663D", "oakdark": "#63402D", "oaklight": "#CF9857", "cut": "#DBAB6C",
    "ring": "#9B643C", "iron": "#3D4746", "gold": "#D3A14B", "bone": "#F0D8A4",
    "stone": "#827985", "stonecool": "#655C73", "stonelight": "#B1A296",
    "dirt": "#BA8452", "dirtdeep": "#805A43", "sand": "#D5AA70",
    "meadow": "#819D43", "grass": "#6D8B3B", "grasslight": "#ACBB58", "moss": "#8A9B3D",
    "oakleaf": "#658235", "oaklightleaf": "#9CAE48", "oakdarkleaf": "#416637",
    "pine": "#376B48", "pinelight": "#759447", "pinedark": "#295440",
    "bush": "#67913B", "bud": "#DDB457", "white": "#FFF0C8", "flower": "#A88EC7",
    "red": "#AD5438", "redlight": "#D47B4F", "shadecloth": "#783D30",
    "berry": "#D95650", "fungus": "#B95D40", "funguslight": "#E68B54",
    "leather": "#AF8251", "sack": "#C09C65", "rope": "#CEB686",
    "ice": "#5BC6C0", "icelight": "#A4EFE0", "icedark": "#409DA7",
    "rune": "#A97ED0", "runedark": "#655180", "flame": "#FF982E",
    "flamelight": "#FFE280", "ember": "#DA5F38", "tealcloth": "#3F8271",
}
SHADE = (0.75, 0.88, 1., 1.10, 1.18)
TILE = 16
GRID = 16
SIZE = TILE * GRID
COLORS = {name: i for i, name in enumerate(PALETTE)}


def png_chunk(kind, value):
    return struct.pack(">I", len(value)) + kind + value + struct.pack(">I", zlib.crc32(kind + value))


def write_palette(path):
    colors = [tuple(bytes.fromhex(value[1:])) for value in PALETTE.values()]
    rows = bytearray()
    for y in range(SIZE):
        rows.append(0)
        for x in range(SIZE):
            slot = y // TILE * GRID + x // TILE
            base, shade = divmod(slot, len(SHADE))
            c = colors[min(base, len(colors)-1)]
            u, v = (x % TILE)/(TILE-1), (y % TILE)/(TILE-1)
            grain = math.sin(u * 18 + math.sin(v * 7) * .8)
            brush = math.cos(8 * v + 3 * u) * math.cos(11 * u - 7 * v)
            band = .035 * grain if base < 5 else .020 * brush
            value = SHADE[shade] * (1 + .09 * (.5-v) + .038 * (u-.5) + band)
            rows.extend(min(255, round(n*value)) for n in c)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" +
                     png_chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 2, 0, 0, 0)) +
                     png_chunk(b"sRGB", b"\0") +
                     png_chunk(b"IDAT", zlib.compress(rows, 9)) + png_chunk(b"IEND", b""))


def v3(value):
    return Vector(value)


def rotz(p, a):
    x, y, z = p
    c, s = math.cos(a), math.sin(a)
    return c*x-s*y, s*x+c*y, z


def transform(p, origin, angle=0):
    return tuple(a+b for a,b in zip(rotz(p,angle),origin))


class MeshArt:
    def __init__(self, seed, detail):
        self.seed = random.Random(seed)
        self.detail = detail
        self.verts, self.faces, self.tags = [], [], []

    def add(self, verts, faces, tone, shade=2, smooth=False):
        first = len(self.verts)
        self.verts.extend(verts)
        for i, face in enumerate(faces):
            self.faces.append(tuple(first+j for j in face))
            self.tags.append((tone, shade if isinstance(shade,int) else shade[i], smooth))

    def loft(self, loops, tone, smooth=False, colors=None):
        n = len(loops[0])
        faces = [tuple(reversed(range(n)))]
        shades = [0]
        for k in range(len(loops)-1):
            for i in range(n):
                j = (i+1) % n
                a = k*n
                faces.append((a+i,a+j,a+n+j,a+n+i))
                shades.append((colors[k] if colors else 2) + (1 if i%5==1 else 0))
        faces.append(tuple(range((len(loops)-1)*n,len(loops)*n)))
        shades.append(3)
        self.add([p for ring in loops for p in ring],faces,tone,shades,smooth)

    def block(self, pos, size, tone, bevel=.065, rotation=(0,0,0), shade=2, simple=False):
        sx,sy,sz=(i*.5 for i in size)
        cut=min(bevel,sx*.45,sy*.45,sz*.65)
        matrix=Euler(rotation).to_matrix()
        loops=[]
        profile = ((-sz,0),(sz,0)) if simple or self.detail == 2 else ((-sz,cut),(-sz+cut,0),(sz-cut,0),(sz,cut))
        for z, inset in profile:
            x,y=sx-inset,sy-inset
            k=max(cut*.18,cut-inset*.7)
            xy=[(-x+k,-y),(x-k,-y),(x,-y+k),(x,y-k),(x-k,y),(-x+k,y),(-x,y-k),(-x,-y+k)]
            loops.append([tuple(matrix @ v3((a,b,z)) + v3(pos)) for a,b in xy])
        self.loft(loops,tone,False,[max(0,shade-1),shade,min(3,shade+1)])

    def branch(self, path, radii, tone, sides=8, smooth=True):
        loops=[]
        for i,p in enumerate(path):
            tangent=v3(path[min(i+1,len(path)-1)])-v3(path[max(0,i-1)])
            tangent.normalize()
            axis=tangent.cross(v3((0,0,1))) if abs(tangent.z)<.90 else tangent.cross(v3((1,0,0)))
            axis.normalize()
            other=tangent.cross(axis)
            loops.append([tuple(v3(p)+radii[i]*(axis*math.cos(j*math.tau/sides)+
                         other*math.sin(j*math.tau/sides))) for j in range(sides)])
        self.loft(loops,tone,smooth)

    def beam(self, a, b, width, depth, tone, bevel=.045, simple=False):
        a,b=v3(a),v3(b)
        vector=b-a
        self.block((a+b)*.5,(width,depth,vector.length),tone,bevel,vector.to_track_quat("Z","Y").to_euler(),simple=simple)

    def bulb(self, pos, size, tone, sides=10, tiers=6, rough=.13, smooth=True, turn=0):
        sx,sy,sz=size
        phase=self.seed.random()*math.tau
        verts=[transform((0,0,-sz),pos,turn)]
        for j in range(1,tiers):
            a=math.pi*j/tiers
            for i in range(sides):
                b=math.tau*i/sides
                wave=1+rough*(math.cos(3*b+phase)*math.sin(a)+.32*math.sin(5*b-2*a))
                verts.append(transform((sx*math.sin(a)*math.cos(b)*wave,sy*math.sin(a)*math.sin(b)*wave,
                                        -sz*math.cos(a)),pos,turn))
        verts.append(transform((0,0,sz),pos,turn))
        end=len(verts)-1
        faces=[]
        shades=[]
        for i in range(sides):
            k=(i+1)%sides
            faces.append((0,k+1,i+1))
            shades.append(0)
            for j in range(tiers-2):
                a=1+j*sides
                faces.append((a+i,a+k,a+sides+k,a+sides+i))
                shades.append(min(4,int(j*4/max(1,tiers-2))+int(i%4==0)))
            a=1+(tiers-2)*sides
            faces.append((a+i,a+k,end))
            shades.append(3+int(i%3==0))
        self.add(verts,faces,tone,shades,smooth)

    def rock(self, pos, size, tone="stone", sides=7, angle=0):
        sides=max(5,sides-self.detail)
        x,y,h=size
        phase=self.seed.random()*.4
        outline=[(math.cos(i*math.tau/sides+phase)*(1+self.seed.uniform(-.13,.13)),
                  math.sin(i*math.tau/sides+phase)*(1+self.seed.uniform(-.12,.12))) for i in range(sides)]
        loops=[]
        for z,f,dx,dy in ((0,.84,0,0),(.18,1,0,0),(.65,.94,.045,-.06),(1,.67,.15,.035)):
            loops.append([transform((a*x*f+dx*x,b*y*f+dy*y,h*(z+self.seed.uniform(-.10,.06) if z>.6 else z)),
                                     pos,angle) for a,b in outline])
        self.loft(loops,tone,False,[1,2,2])

    def blade(self, pos, height, spread, width, angle, tone, sections=4):
        verts=[]
        for i in range(sections+1):
            t=i/sections
            w=width*(1-t)*(.60+.9*t)+.002
            x=spread*t*t
            verts.extend(transform((x,y,height*t),pos,angle) for y in (-w,0,w))
            verts[-2]=(verts[-2][0],verts[-2][1],verts[-2][2]+.043*math.sin(math.pi*t))
        faces=[(3*i+j,3*(i+1)+j,3*(i+1)+j+1,3*i+j+1) for i in range(sections) for j in (0,1)]
        shades=[min(4,1+i*3//sections+j) for i in range(sections) for j in (0,1)]
        self.add(verts,faces,tone,shades,True)


def plants(g, name):
    q=g.detail
    rnd=g.seed
    n=8 if q==0 else 6
    if name.startswith(("oak","pine")):
        oak=name.startswith("oak")
        young="young" in name
        spread=name=="oak_spread"
        tall=5.0 if young else (7.2 if spread else 8.2 if oak else 8.8)
        wide=tall*(.45 if spread else .35 if oak else .27)
        shift=.42 if oak else .14
        trunk=[(0,0,0),(-.21,0,tall*.15),(-.27,.13,tall*.33),(.20,.04,tall*.52),
               (shift,.14,tall*.72),(.11,.04,tall*(.85 if oak else .99))]
        g.branch(trunk,[tall*f for f in (.065,.055,.047,.034,.021,.005)],"oak",n)
        for i in range(7 if q==0 else 4):
            a=i*math.tau/7+.22
            g.branch([transform((f,0,z),(0,0,0),a) for f,z in ((1.24,0),(.69,.13),(.23,.66))],
                     [.06,.21,.27],"oakdark" if i%2 else "oak",6)
        if oak:
            clusters=[(.04,.04,.79,.51),(-.62,-.13,.67,.44),(.59,.03,.69,.49),
                      (-.29,.49,.65,.42),(.25,-.61,.62,.44),(.34,.32,.80,.35),(-.45,-.08,.88,.36)]
            for idx,(x,y,z,span) in enumerate(clusters[:(7 if q==0 else 5 if q==1 else 3)]):
                center=(x*wide,y*wide,z*tall)
                base=(x*wide*.20,y*wide*.16,z*tall*.64)
                g.branch([base,(x*wide*.66,y*wide*.61,z*tall*.86),center],[.24,.15,.07],"oak",6)
                hue=("oakleaf","oaklightleaf","oakleaf","oakdarkleaf")[idx%4]
                g.bulb(center,(wide*span,wide*span*.91,tall*.119),hue,n,5,.24)
                for j in range(6 if q==0 else 3 if q==1 else 0):
                    a=j*2.39+idx*.29
                    p=(center[0]+math.cos(a)*wide*span*.77,center[1]+math.sin(a)*wide*span*.73,
                       center[2]+tall*(.018+rnd.random()*.080))
                    g.bulb(p,(.44*wide*span,.35*wide*span,.049*tall),
                           "oaklightleaf" if (j+idx)%4==0 else hue,6,3,.28,True,a)
        else:
            for i,(z,r) in enumerate(((.30,1),(.48,.83),(.66,.65),(.82,.43))):
                if q==2 and i==1:
                    continue
                loops=[]
                count=14 if q==0 else 10 if q==1 else 8
                for u,v in ((.05,.68),(.0,1),(.075,.86),(.172,.51),(.30,.051)):
                    points=[]
                    for j in range(count):
                        a=j*math.tau/count
                        ripple=1+.13*math.cos(5*a+i*.55)
                        points.append((wide*r*v*ripple*math.cos(a),wide*r*v*ripple*math.sin(a),
                                       tall*(z+u+.027*math.cos(5*a+i*.55)*(v**2))))
                    loops.append(points)
                g.loft(loops,("pinedark","pine","pine","pinelight")[i],True,[1,2,2,3])
        return
    if name=="meadow_grass":
        for i,(x,y,count,height) in enumerate((
            (0,.05,12,.54),(-.58,.46,7,.35),(.55,.29,8,.42),
            (.87,-.33,5,.25),(-.57,-.46,7,.31),(.13,-.70,5,.28))):
            for j in range(count):
                offset=(x+rnd.uniform(-.24,.24),y+rnd.uniform(-.23,.23),0)
                g.blade(offset,rnd.uniform(height*.55,height*1.12),rnd.uniform(.13,.41),
                        rnd.uniform(.028,.068),j*2.39+i*.68,
                        ("grass","grasslight","bush","oaklightleaf")[j%4],sections=2)
        return
    if name.startswith("bush"):
        for i in range(7 if q==0 else 4 if q==1 else 3):
            a=i*2.39
            p=(.60*math.cos(a),.49*math.sin(a),.38+.10*math.sin(i*3))
            g.bulb(p,(.65,.53,.43),"bush" if i%3 else "oaklightleaf",n,5,.22,True,a)
            for j in range((5, 2, 0)[q]):
                b = a + (j-2)*.75
                leaf = (p[0]+math.cos(b)*.36, p[1]+math.sin(b)*.35, p[2]+.32+(j%2)*.10)
                g.bulb(leaf,(.29,.165,.075),("oakleaf","oaklightleaf","bush")[j%3],
                       6,4,.20,True,b)
        if "berry" in name:
            for i in range(17 if q==0 else 6 if q==1 else 3):
                a=i*2.39
                g.bulb((.83*math.cos(a),.76*math.sin(a),.54+rnd.random()*.40),(.10,.10,.10),"berry",6,4,.04)
        return
    if name=="mushrooms":
        for i,(x,y,h,r) in enumerate(((0,.1,.76,.39),(.49,-.19,.43,.27),(-.38,-.24,.29,.21))):
            g.branch([(x,y,0),(x-.03,y,h*.50),(x+.04,y,h)],[.10,.088,.091],"bone",7)
            g.bulb((x+.03,y,h), (r,r*.94,r*.46),("funguslight","fungus","flower")[i],10,5,.06)
            for j in range(5 if q==0 else 2):
                a=j*2.25
                g.bulb((x+.03+r*.51*math.cos(a),y+r*.50*math.sin(a),h+r*.37),(.056,.05,.024),"bone",6,3)
        return
    if name=="stump":
        g.branch([(0,0,.03),(-.035,0,.22),(0,.03,.72)],[.63,.43,.39],"oak",10)
        g.branch([(0,.03,.713),(0,.03,.732)],[.36,.35],"cut",10,False)
        for r in (.25,.16):
            path=[(math.cos(i*math.tau/12)*r,math.sin(i*math.tau/12)*r+.03,.738) for i in range(13)]
            g.branch(path,[.010]*len(path),"ring",4)
        for a in range(6):
            g.branch([transform((r,0,z),(0,0,0),a*1.03) for r,z in ((.91,0),(.60,.105),(.22,.32))],
                     [.03,.13,.20],"oakdark",6)
            g.bulb(transform((.47,.05,.12),(0,0,0),a*1.03),(.22,.13,.09),"moss",6,4,.22,True,a)
        return
    if name=="fern":
        for j in range(6 if q==0 else 5):
            a=j*math.tau/6
            g.blade((0,0,0),.67,.73,.106,a,"grasslight")
            for i in range(1,5 if q==0 else 4):
                t=i/5
                p=transform((.73*t*t,0,.67*t),(0,0,0),a)
                for s in (-1,1):
                    g.blade(p,.075,.29*(1-t*.6),.067,a+s*1.04,"bush")
        return
    count=(10 if q==0 else 6) if name=="grass" else (7 if q==0 else 4)
    for i in range(count):
        a=i*2.39
        p=(rnd.uniform(-.22,.22),rnd.uniform(-.24,.24),0)
        height=rnd.uniform(.33,.86) if name!="reeds" else rnd.uniform(.63,1.34)
        g.blade(p,height,rnd.uniform(.21,.56),rnd.uniform(.07,.12),a,("grass","grasslight","bush")[i%3])
        if name=="reeds" and i%2==0:
            top=transform((.25,0,height),p,a)
            g.branch([p,top],[.022,.028],"grass",5)
            g.bulb(top,(.06,.06,.17),"oaklight",6,4,.04)
        if name=="flowers" and i%2==0:
            top=(p[0],p[1],height*.63)
            g.branch([p,top],[.02,.022],"bush",5)
            for j in range(5):
                a=j*math.tau/5
                g.bulb((top[0]+.10*math.cos(a),top[1]+.10*math.sin(a),top[2]),
                       (.09,.047,.037),("white","flower","bud")[i%3],6,4,.04,True,a)
            g.bulb(top,(.07,.07,.054),"bud",7,4,.02)


ROCK_VARIANTS = {
    "rock_blunt_slab": ((-.34,0,1.05,1.35,.76,"stone"),(.89,-.12,.62,.48,.54,"stonecool")),
    "rock_twin_spires": ((-.54,.06,2.50,.65,.66,"stonecool"),(.56,-.11,1.73,.63,.54,"stone")),
    "rock_rounded_moss": ((0,0,1.46,1.08,.94,"stone"),(.73,.25,.68,.56,.47,"stonelight")),
    "rock_split_granite": ((-.49,-.04,1.77,.67,.95,"stonelight"),(.55,.14,1.44,.68,.91,"stone")),
    "rock_layered_shelf": ((0,0,.70,1.30,1.0,"stonecool"),(-.27,.05,1.13,.91,.72,"stone")),
    "rock_ore_seam": ((0,0,1.37,1.05,.81,"stonecool"),(-.84,.04,.68,.49,.42,"stonecool")),
    "rock_violet_shale": ((-.45,0,1.07,1.14,.69,"stonecool"),(.73,.15,.87,.62,.68,"stonecool")),
    "rock_warm_sandstone": ((-.34,0,1.44,1.02,.72,"dirtdeep"),(.71,.03,.91,.63,.72,"dirt")),
    "rock_broken_crown": ((-.29,.02,2.14,.76,.89,"stone"),(.48,.35,1.57,.79,.64,"stonelight")),
    "rock_low_scree": ((-.59,-.36,.63,.71,.55,"stone"),(.32,.33,.79,.81,.65,"stonecool"),
                       (1.10,-.36,.42,.49,.41,"stonelight"))
}


def rock_variant(g, name):
    profile=ROCK_VARIANTS[name]
    for i,(x,y,h,r,d,tone) in enumerate(profile):
        axis=.23*math.sin(i*3.4+len(name))
        g.rock((x,y,0),(r,d,h),tone,8,axis)
        if name in ("rock_layered_shelf","rock_warm_sandstone","rock_violet_shale","rock_blunt_slab"):
            g.rock((x+.08,y+.03,h*.72),(r*.91,d*.95,h*.29),
                   "sand" if name.endswith("sandstone") else "stonelight",7,axis*.5)
        if name in ("rock_rounded_moss","rock_broken_crown","rock_blunt_slab"):
            g.rock((x-.10,y-.09,h*.79),(r*.69,d*.80,h*.24),"moss",7,axis)
        if name=="rock_ore_seam" and not i:
            for j in range(3 if g.detail==0 else 2):
                offset=j*.37-.36
                g.branch([(offset-.25,-.625,.29),(offset,-.774,.64),(offset+.25,-.672,1.01)],
                         [.034,.051,.023],"gold",5,False)
        if g.detail<2:
            g.rock((x+r*.72,y-d*.77,0),(r*.37,d*.45,.29+.065*i),"stonecool",6,axis)
        if g.detail==0 and name!="rock_ore_seam":
            g.rock((x-r*.55,y+d*.74,0),(r*.33,d*.47,.45),"stone",6,axis)


def cliffs(g, name):
    q=g.detail
    rnd=g.seed
    if name in ROCK_VARIANTS:
        rock_variant(g,name)
        return
    if name=="cliff_shelf":
        masses=[(-1.04,-.04,0,(1.27,.85,1.91),"stone"),
                (.61,.04,0,(1.13,.77,2.38),"stonecool"),
                (1.73,.093,.02,(.68,.74,1.38),"stone"),
                (-.34,-.67,0,(.72,.47,.77),"stonelight")]
        for i,(x,y,z,shape,tone) in enumerate(masses[:4-q]):
            g.rock((x,y,z),shape,tone,8,rnd.uniform(-.25,.25))
            if i<2:
                g.rock((x+.05,y+.04,shape[2]*.74),(shape[0]*.91,shape[1]*.70,.47),
                       "stonelight",7,rnd.uniform(-.10,.10))
            if q==0 and i in (0,2):
                g.rock((x+.19,y+.08,shape[2]*.85),(shape[0]*.61,shape[1]*.68,.33),
                       "moss",6,rnd.uniform(-.2,.2))
        return
    if name=="scree_shoulder":
        for i,(x,y,h,r) in enumerate((
            (-.63,.18,.82,.62),(.33,.10,.53,.74),(.89,.22,.38,.48),
            (-.26,-.53,.39,.39),(.43,-.52,.24,.31),(-.81,-.49,.18,.22))):
            g.rock((x,y,0),(r,r*.68,h),("stonelight","stone","stonecool","stone")[i%4],7,
                   rnd.uniform(-.42,.42))
            if i in (0,2):
                g.rock((x+.11,y+.08,h*.79),(r*.62,r*.51,.17),"moss",6)
        for i in range(10):
            g.blade((rnd.uniform(-1.02,1.26),rnd.uniform(-.39,.51),.045),rnd.uniform(.17,.37),
                    rnd.uniform(.16,.27),.045,i*2.39,"grasslight" if i%2 else "grass")
        return
    if name in ("cliff","cliff_outer","cliff_inner","cliff_end","mountain"):
        mountain=name=="mountain"
        count=(5 if q==0 else 4 if q==1 else 3)
        for i in range(count):
            x=(i+.5)/count*6-3
            y=.05+(rnd.random()-.5)*.24
            if name=="cliff_outer":
                y+=math.sin(i*.72)*.44
            if name=="cliff_inner":
                y-=math.sin(i*.72)*.44
            h=3.0 if not mountain else 2.4+.98*math.sin((i+1)*1.5)**2
            if name=="cliff_end":
                h*=.36+.64*(i+.4)/count
            tone=("stonecool","stone","stonelight")[i%3]
            g.rock((x,y,0),(3.1/count+.09,.94,h),tone,7 if q==0 else 6,rnd.uniform(-.10,.10))
            if not mountain:
                g.rock((x,.03,h*.90),(3.05/count,.79,.31),"moss",7)
                if q==0:
                    g.rock((x+.15,-.73,h*.35),(.20,.22,.21),"moss",6)
                    g.rock((x-.19,-.59,.04),(.37,.35,.37),"stonecool",6)
        return
    if name in ("bank","bank_bend"):
        for i in range(6 if q==0 else 4):
            count=6 if q==0 else 4
            x=(i+.5)*6/count-3
            y=.0 if name=="bank" else .11*x*x-.38
            g.rock((x,y,-.29),(3.20/count,.47,.45),"dirtdeep",6)
            g.rock((x,-.32+y,-.22),(3.15/count,.37,.31),"stone",6)
            g.rock((x,y,.035),(3.08/count,.42,.125),"grass",6)
        return
    if name in ("terrace","ramp","path","old_road"):
        if name=="terrace":
            g.block((0,0,.12),(6,6,.24),"dirt",.15)
            g.block((0,0,.25),(5.93,5.93,.14),"meadow",.09)
        elif name=="ramp":
            verts=[(-3,-4,0),(3,-4,0),(3,4,0),(-3,4,0),(-3,-4,3),(3,-4,3),(3,4,.055),(-3,4,.055)]
            g.add(verts,[(3,2,1,0),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],"dirt")
            g.add(verts,[(4,5,6,7)],"meadow",3)
        elif name=="path":
            g.block((0,0,.03),(3.15,5.96,.07),"sand",.025)
        else:
            for i in range(6 if q==0 else 4):
                for j in range(4 if q==0 else 3):
                    g.rock(((j-1.5)*.74+(-.09 if i%2 else .09),(i-2.5)*.91,.0),
                           (.36,.42,.164),("stone","stonelight","stonecool")[(i+j)%3],6,rnd.uniform(-.12,.12))
        return
    if name.startswith("bridge"):
        arched=name=="bridge_arch"
        rise=.29 if arched else .045
        z=lambda x:.19+rise*(1-(x/7)**2)
        num=21 if q==0 else 14 if q==1 else 8
        for i in range(num):
            x=(i+.5)*14/num-7
            g.block((x,0,z(x)),(13.86/num,9.89,.16),
                    ("oaklight","oak","oaklight")[i%3],.038,(0,-math.atan(-2*rise*x/49),0),simple=True)
        for s in (-1,1):
            for xx in (-6.63,6.63):
                g.block((xx,s*4.77,-.32),(1.34,.72,.95),"stonecool",.07)
                g.block((xx,s*4.77,.16),(1.40,.75,.30),"stonelight",.068)
            posts=(-6.55,-3.30,0,3.30,6.55) if q==0 else (-6.55,-2.14,2.14,6.55) if q==1 else (-6.55,0,6.55)
            for x in posts:
                g.block((x,s*4.90,z(x)+.64),(.33,.32,1.13),"oak",.061)
                g.block((x,s*4.90,z(x)+1.16),(.44,.42,.16),"oaklight",.052)
            for a,b in zip(posts,posts[1:]):
                for h in ((.48,.99) if q<2 else (.93,)):
                    g.beam((a,s*4.91,z(a)+h),(b,s*4.91,z(b)+h),.20,.17,
                           "oaklight" if h>.5 else "oak",.04,simple=True)
        return
    if name=="boulder":
        for i,(x,y,h) in enumerate(((0,0,2.38),(-1.06,-.54,1.14),(.88,-.43,.83))):
            g.rock((x,y,0),(1.12-.29*i,.89-.18*i,h),("stone","stonecool","stonelight")[i],7)
        g.rock((-.28,-.38,1.38),(.59,.37,.31),"moss",6)
    if name=="talus":
        for i in range(9 if q==0 else 5):
            x,y=rnd.uniform(-1.12,1.12),rnd.uniform(-.64,.64)
            f=rnd.uniform(.15,.43)
            g.rock((x,y,0),(f,f*.83,f*1.28),("stone","stonecool","stonelight")[i%3],6)


def prop(g, name):
    q=g.detail
    rnd=g.seed
    if name=="elf_start_stone":
        g.rock((0,0,.01),(.92,.64,1.52),"stone",9,.14)
        emblem=[(0,-.55,.46),(.01,-.54,1.17)]
        g.branch(emblem,[.038,.017],"bone",6)
        for side in (-1,1):
            for z in (.65,.86):
                g.branch([(0,-.55,z),(side*.12,-.55,z+.080),(side*.24,-.52,z+.14)],
                         [.034,.031,.013],"bone",5)
        for i in range(5):
            a=i*2.39
            g.bulb((.72*math.cos(a),.45*math.sin(a),.13),(.23,.18,.11),"moss",6,4,.20)
        return
    if name=="camp_fence":
        for side in (-1,1):
            x=side*1.14
            g.rock((x,0,0),(.27,.29,.26),"stonecool",6,.21)
            g.block((x,0,.61),(.27,.29,1.08),"oak",.043,(.021,side*.037,0))
            g.block((x,-.018,.91),(.30,.30,.105),"rope",.022)
        for z, sag in ((.49,.045),(.91,.065)):
            for side in (-1,1):
                g.beam((side*1.10,0,z),(0,0,z-sag),.106,.151,"oaklight",.032)
        return
    if name=="camp_pot":
        for z,r,hue in ((.03,.22,"dirtdeep"),(.18,.36,"fungus"),(.48,.44,"fungus"),
                        (.68,.35,"dirt"),(.75,.28,"oaklight"),(.79,.33,"cut"),(.80,.25,"dirtdeep")):
            if z==.03:
                outline=[]
            outline.append([(math.cos(j*math.tau/12)*r,math.sin(j*math.tau/12)*r,z) for j in range(12)])
        g.loft(outline,"dirt",True,[1,2,2,3,4,0])
        for side in (-1,1):
            g.branch([(side*.29,0,.68),(side*.52,0,.62),(side*.49,0,.46),(side*.39,0,.41)],
                     [.047,.053,.051,.041],"oaklight",7)
        return
    if name in ("ruin_gate","ruin_sanctuary","ruin_fallen_arc","ruin_moon_altar"):
        ancient_ruin(g,name)
        return
    if name in ("ruin_arch","ruin_pillar","ruin_wall","rune_stone"):
        if name=="ruin_arch":
            for x in (-1.35,1.35):
                g.block((x,0,.17),(1.01,1.16,.33),"stonecool",.07)
                g.block((x,0,.47),(.75,.91,.32),"stonelight",.065)
            for j in range(4):
                g.block((-1.24,.0,.78+j*.47),(.58,.65,.44),("stone","stonelight")[j%2],.067)
            for j in range(7 if q<2 else 4):
                a=math.pi*(.05+j*.101)
                g.block((-1.26*math.cos(a),0,2.12+1.26*math.sin(a)),(.51,.68,.59),
                        ("stonelight","stone","stonelight")[j%3],.072,(0,-a,0))
            for j in range(2):
                g.block((1.28,.03,.76+.42*j),(.58-j*.08,.69,.39),"stone",.07,(0,0,j*.10))
            for i in range(8 if q==0 else 3):
                g.bulb((-1.50+.34*i,-.37,2.1+min(i,6)*.18),(.19,.105,.17),"moss",6,4,.20)
            for x in (-1.35,1.35):
                for flank in (-1,1):
                    g.beam((x+flank*.24,-.34,.62),(x+flank*.24,-.34,1.55),
                           .085,.105,"stonelight",.022)
                for i in range(4 if q==0 else 2):
                    a=i*2.39
                    p=(x+math.cos(a)*.56,math.sin(a)*.64,.02)
                    g.rock(p,(.24,.19,.26),"stonecool",6,a)
                    g.bulb((p[0],p[1],.21),(.23,.18,.085),"moss",6,4,.22,True,a)
        elif name=="ruin_pillar":
            for z,s in ((.14,.91),(.37,.72),(.60,.63)):
                g.block((0,0,z),(s,s,.23),"stonelight",.06)
            for i in range(5):
                g.block((i*.023,0,.9+i*.43),(.49,.54,.41),("stone","stonelight")[i%2],.07,(0,0,i*.022))
            g.rock((.02,0,2.84),(.36,.35,.34),"stonelight",6)
            for i in range(5 if q==0 else 2):
                g.bulb((-.25,-.25,.84+i*.34),(.21,.18,.148),"moss",6,4,.22)
        elif name=="ruin_wall":
            for z,count in ((.29,5),(.74,4),(1.16,4),(1.59,2),(2.03,1)):
                for i in range(count):
                    x=(i-(count-1)*.5)*.59+.14*math.sin(z*4)
                    g.block((x,0,z),(.575,.72,.43),"stone" if i%2 else "stonelight",.062,(0,0,.06*math.sin(i)))
                    if (i+round(z*4))%3==0:
                        g.bulb((x,-.30,z+.19),(.30,.14,.12),"moss",6,4,.22)
        else:
            g.rock((0,0,0),(.67,.433,1.70),"stone",7)
            points=[(-.24,-.444,.68),(0,-.469,1.13),(.23,-.443,.72),(0,-.449,.39),(-.24,-.444,.68)]
            g.branch(points,[.046]*len(points),"runedark",5)
            g.branch([(0,-.486,.61),(.019,-.486,.85)],[.031,.031],"rune",6)
        return
    if name in ("crystals","ore"):
        if name=="ore":
            g.rock((0,0,0),(.93,.68,1.23),"stonecool",8)
            for i in range(5):
                x=-.55+i*.24
                g.branch([(x-.14,-.58,.35),(x,-.649,.61),(x+.22,-.51,1.01)],[.055,.046,.026],"gold",5,False)
            return
        g.rock((0,0,0),(.57,.48,.28),"stone",7)
        for x,y,h,r in ((0,0,1.53,.25),(-.33,.05,1.04,.20),(.29,.06,.81,.19),(.01,-.32,.68,.14)):
            loops=[]
            for z,rad in ((.045,r*.72),(.37*h,r),(.72*h,r*.80),(h,.012)):
                loops.append([(x+.27*z*x+rad*math.cos(i*math.tau/6),
                               y+.22*z*y+rad*math.sin(i*math.tau/6),z) for i in range(6)])
            g.loft(loops,"ice",False,[2,3,3])
        return
    if name in ("log","firewood"):
        def log(a,b,r):
            g.branch([a,b],[r,r*.90],"oakdark",9)
            direction=(v3(b)-v3(a)).normalized()
            g.branch([v3(a)-.018*direction,a],[r*.83,r*.82],"cut",9,False)
            g.branch([b,v3(b)+.019*direction],[r*.77,r*.77],"cut",9,False)
        if name=="log":
            log((-1.34,-.03,.37),(1.28,.17,.38),.38)
            g.branch([(.27,.055,.49),(.51,-.26,.91),(.84,-.43,1.04)],[.18,.12,.050],"oak",7)
            for i in range(5):
                g.bulb((-.87+i*.31,.07,.70),(.30,.27,.12),"moss",7,4,.24)
        else:
            for i in range(6 if q==0 else 4):
                y=(i%3-1)*.30
                z=.16+.25*(i//3)
                log((-.56,y,z),(.53+.09*math.sin(i),y,z),.14)
        return
    if name in ("torch","brazier","lantern_wood","lantern_stone","campfire"):
        if name=="torch":
            g.branch([(0,0,0),(0,0,1.75)],[.087,.105],"oak",7)
            g.block((0,0,1.69),(.29,.29,.26),"iron",.048)
            flame(g,(0,0,1.80),.40)
        elif name in ("brazier","campfire"):
            for i in range(6):
                a=i*math.tau/6
                p=transform((.49,0,0),(0,0,0),a)
                g.rock(p,(.23,.20,.27),"stone",6,a)
            if name=="brazier":
                rings=[[(math.cos(i*math.tau/10)*r, math.sin(i*math.tau/10)*r,z) for i in range(10)]
                       for r,z in ((.29,0),(.29,.45),(.60,.68),(.61,.78),(.48,.82),(.36,.65))]
                g.loft(rings,"stonecool",False)
                flame(g,(0,0,.78),.52)
            else:
                for a in (0,2.14,4.4):
                    g.beam(transform((-.51,0,.17),(0,0,0),a),transform((.48,0,.23),(0,0,0),a),
                           .18,.16,"oakdark",.036)
                flame(g,(0,0,.26),.64)
        else:
            if name=="lantern_stone":
                g.block((0,0,.18),(.65,.65,.34),"stone",.06)
                g.block((0,0,.65),(.39,.39,.66),"stonelight",.06)
                at=(0,0,1.23)
            else:
                g.block((-.25,0,.16),(.41,.44,.28),"stone",.062)
                g.beam((-.25,0,.22),(-.25,0,1.88),.17,.20,"oak",.036)
                g.beam((-.28,0,1.82),(.41,0,1.82),.19,.15,"oaklight",.032)
                g.beam((.33,0,1.79),(.33,0,1.49),.054,.05,"iron",.018)
                at=(.33,0,1.24)
            lantern(g,at)
        return
    if name.startswith("banner"):
        cloth="tealcloth" if name.endswith("elf") else "red"
        g.beam((-.36,0,0),(-.36,0,2.42),.095,.11,"oakdark",.02)
        g.beam((-.53,0,2.30),(.64,0,2.30),.083,.076,"oaklight",.02)
        shape=[(-.35,2.30),(.51,2.30),(.51,1.21),(.07,.85),(-.35,1.21)]
        g.add([(x,-.086-.064*math.sin((x+.35)*3),z) for x,z in shape],[(0,1,2,3,4)],cloth)
        g.add([(x,-.081-.064*math.sin((x+.35)*3),z) for x,z in shape],[(4,3,2,1,0)],cloth)
        for a,b in zip(shape, shape[1:]+shape[:1]):
            g.branch([(a[0],-.124-.061*math.sin((a[0]+.35)*3),a[1]),
                      (b[0],-.124-.061*math.sin((b[0]+.35)*3),b[1])],[.025,.025],"gold",5)
        for s in (-1,1):
            g.branch([(.07,-.173,1.22),(.07+s*.25,-.155,1.64),(.07+s*.18,-.159,1.88)],
                     [.025,.044,.010],"gold",5)
    if name=="crate":
        g.block((0,0,.46),(.90,.85,.91),"oakdark",.065)
        for side in range(4):
            a=side*math.pi/2
            for zz in (.10,.80):
                g.beam(transform((-.44,-.451,zz),(0,0,0),a),transform((.44,-.451,zz),(0,0,0),a),
                       .145,.088,"oaklight",.026)
            g.beam(transform((-.37,-.455,.14),(0,0,0),a),transform((.37,-.455,.78),(0,0,0),a),
                   .113,.080,"oak",.023)
        for i in range(3):
            g.block((0,(i-1)*.254,.918),(.82,.244,.09),"oaklight" if i%2 else "oak",.026)
    if name=="barrel":
        loops=[[(math.cos(a*math.tau/12)*r,math.sin(a*math.tau/12)*r,z) for a in range(12)]
               for r,z in ((.34,0),(.42,.24),(.46,.51),(.42,.76),(.34,.99))]
        g.loft(loops,"oak",False,[2,3,2,1])
        for zz,r in ((.15,.412),(.83,.396)):
            g.branch([(0,0,zz-.043),(0,0,zz+.043)],[r,r],"iron",12,False)
        g.branch([(0,0,.99),(0,0,1.017)],[.32,.32],"cut",12,False)
    if name=="sack":
        g.bulb((0,0,.30),(.34,.29,.33),"sack",9,6,.18)
        g.branch([(0,0,.54),(.020,.016,.68),(.053,.035,.75)],[.21,.11,.15],"sack",8)
        g.branch([(.018,.014,.657),(.023,.018,.695)],[.143,.141],"rope",8)
    if name=="curbs":
        for i in range(4):
            g.block(((i-1.5)*.56,0,.15),(.545,.30,.34),("stone","stonelight")[i%2],.063)
            if i%2==0:
                g.rock(((i-1.5)*.56,.04,.26),(.20,.15,.12),"moss",6)


def flame(g,p,size):
    for i,(x,y,h,tone) in enumerate(((0,0,1,"flame"),(-.32,.13,.62,"ember"),(.29,.10,.72,"flame"),
                                     (-.06,-.16,.77,"flamelight"))):
        center=(p[0]+x*size,p[1]+y*size,p[2])
        loops=[]
        for r,z,dx in ((.13,0,0),(.29,.25,0),(.19,.60,.13),(.015,h,.34)):
            loops.append([(center[0]+size*(dx+math.cos(a*math.tau/7)*r),
                           center[1]+size*math.sin(a*math.tau/7)*r,center[2]+z*size) for a in range(7)])
        g.loft(loops,tone,True,[2,3,3])


def ancient_ruin(g,name):
    q=g.detail
    if name=="ruin_gate":
        for side in (-1,1):
            x=side*1.52
            for z,w in ((.17,1.12),(.39,.91)):
                g.block((x,0,z),(w,.98,.30),"stonecool" if z<.3 else "stonelight",.085)
            for i in range(4 if side<0 else 3):
                g.block((x+.035*math.sin(i*3),0,.64+i*.48),(.70,.77,.50),
                        ("stone","stonelight","stonecool")[i%3],.080,(0,0,.035*i*side))
        for i in range(8 if q<2 else 6):
            a=(i/(7 if q<2 else 5))*.86*math.pi+.09
            x=1.46*math.cos(a)
            g.block((x,0,2.36+1.23*math.sin(a)),(.59,.82,.59),
                    ("stonelight","stone","stonelight")[i%3],.089,(0,-a,0))
        g.block((-.13,-.45,3.54),(.54,.18,.43),"stonelight",.061,(0,.24,0))
        path=[(-.25,-.57,3.45),(-.13,-.57,3.62),(-.03,-.57,3.45),(-.13,-.57,3.32),(-.25,-.57,3.45)]
        g.branch(path,[.024]*len(path),"rune",5)
        for i in range(7 if q==0 else 4):
            g.bulb((-1.73+i*.42,-.33,1.96+1.16*math.sin(i*.40)),(.22,.15,.18),"moss",6,4,.21)
        return
    if name=="ruin_sanctuary":
        for i in range(5 if q==0 else 4):
            for j in range(4 if q==0 else 3):
                g.block(((j-1.6)*.78,(i-2)*.62,.145),(.75,.59,.22),
                        ("stonecool","stone","stonelight")[(i+j)%3],.053,(0,0,rnd_range(g,.045)))
        for i,(x,y,h) in enumerate(((-1.48,1.26,1.78),(1.54,1.02,2.45),(-1.54,-1.11,1.05),(1.55,-1.28,.70))):
            g.block((x,y,.27),(.84,.80,.36),"stonecool",.073)
            g.block((x,y,.65),(.64,.65,.43),"stonelight",.061)
            g.rock((x,y,.79),(.34,.32,h-.65),"stone",8,i*.21)
            if i<2:
                g.rock((x,y,h+.12),(.44,.40,.25),"stonelight",7,i*.29)
        for j in range(4):
            g.rock((-1.04+j*.69,1.49,.28),(.42,.43,.45+j*.13),"moss" if j==0 else "stone",6,j*.15)
        return
    if name=="ruin_fallen_arc":
        for i in range(8 if q<2 else 5):
            a=.21+i*.44
            x=(i-3.1)*.52
            y=.62*math.sin(i*.44)
            g.block((x,y,.41+.32*math.sin(a)),(.63,.91,.68),
                    ("stone","stonelight","stonecool")[i%3],.084,(.20*math.sin(i),a,.23*math.cos(i)))
            if i%2==0:
                g.rock((x-.04,y-.61,0),(.38,.34,.31),"moss" if i%3==0 else "stonecool",6)
        for i in range(4):
            g.rock((-.93+i*.65,-.87,0),(.27,.40,.38),"stone",6,i*.12)
        return
    for z,w,d in ((.12,2.98,2.36),(.29,2.51,2.15),(.47,1.73,1.51)):
        g.block((0,0,z),(w,d,.25),"stonecool" if z<.3 else "stonelight",.092)
    for side in (-1,1):
        g.rock((side*.92,.55,.42),(.36,.44,.92),"stone",7,side*.33)
        g.rock((side*1.18,.66,.23),(.31,.36,.52),"moss",7)
    g.rock((0,.14,.53),(.54,.43,1.24),"stone",7,.27)
    path=[(.25*math.cos(i*math.tau/10),-.288,1.25+.28*math.sin(i*math.tau/10)) for i in range(9)]
    g.branch(path,[.030]*len(path),"rune",5)
    g.rock((.46,-.48,.57),(.14,.16,.51),"ice",6,.20)


def rnd_range(g, extent):
    return g.seed.uniform(-extent,extent)


def lantern(g,p):
    at=lambda z:(p[0],p[1],p[2]+z)
    g.block(at(-.20),(.36,.36,.11),"iron",.038)
    g.block(at(.015),(.27,.27,.37),"flamelight",.040)
    g.block(at(.24),(.41,.41,.145),"iron",.06)
    for x,y in ((-1,-1),(1,-1),(1,1),(-1,1)):
        g.beam((p[0]+x*.148,p[1]+y*.148,p[2]-.20),(p[0]+x*.146,p[1]+y*.146,p[2]+.24),
               .045,.046,"gold",.013)


def roof_skin(g, center, width, depth, high, colors, stripes=9):
    x,y,z=center
    for j in range(stripes):
        a=(j/stripes-.5)*width
        b=((j+1)/stripes-.5)*width
        verts=[]
        for i in range(7):
            t=(i-3)/3
            wav=.095*math.sin(j*2.28+i*1.89)*abs(t)
            for v in (a,b):
                verts.append((x+v,y+depth*t*.5,z+high*(1-abs(t)**1.27)+wav
                              -.16*(abs(v)/width*2)**1.8))
        faces=[(2*i,2*i+1,2*i+3,2*i+2) for i in range(6)]
        g.add(verts,faces,colors[j%len(colors)],[2,2,3,3,2,1],True)
        g.add([(a,b,c-.062) for a,b,c in verts],[f[::-1] for f in faces],"shadecloth",1,True)
        g.branch([verts[0],verts[1]],[.053,.053],"oaklight" if j%3==0 else colors[j%len(colors)],5)


def landmark(g,name):
    q=g.detail
    if name=="troll_hut":
        # Open doorway and front tusks under a patchwork hide roof.
        n=10
        for i in range(n):
            a=(i+.50)*math.tau/n
            if i in (7,):
                continue
            x,y=1.89*math.cos(a),1.74*math.sin(a)+.13
            g.block((x,y,.27),(1.09,.73,.55),"stonecool",.071,(0,0,a+math.pi/2))
            for h in (.81,1.28,1.76):
                g.block((x,y,h),(1.12,.58,.47),"oak" if i%2 else "oakdark",.060,(0,0,a+math.pi/2))
            g.beam((x,y,.32),(x*.95,y*.93,2.22),.23,.27,"oaklight",.064)
        for s in (-1,1):
            g.rock((s*1.18,-1.75,0),(.35,.34,.50),"stone",7)
            g.branch([(s*1.24,-1.76,.42),(s*1.37,-1.71,1.10),(s*1.50,-1.61,1.78),
                      (s*1.32,-1.55,2.37),(s*1.17,-1.53,2.66)],
                     [.28,.24,.188,.09,.014],"bone",8)
            g.beam((s*.78,-1.89,.06),(s*.82,-1.85,2.24),.32,.32,"oak",.057)
        roof_skin(g,(0,0,2.27),4.90,4.65,1.77,("red","red","redlight","shadecloth","leather"),
                  14 if q==0 else 9 if q==1 else 6)
        g.beam((-2.49,0,3.98),(2.52,0,3.98),.22,.24,"oakdark",.061)
        for i in range(4):
            x=-1.60+i*1.07
            g.branch([(x,-.12,4.11),(x,-.20,4.19),(x,.16,4.16)],[.105,.096,.095],"rope",7)
        for x in (-1.64,1.64):
            lantern(g,(x,-1.63,1.55))
        return
    # Three adjoining stalls share one continuous counter and roofline.
    for i, x in enumerate((-5.80,0,5.80)):
        y=(-.11,-.72,-.11)[i]
        width=5.69
        for s in (-1,1):
            g.beam((x+s*(width*.49),y-1.45,.03),(x+s*(width*.49-.13),y-1.45,3.04),.29,.30,
                   "oak",.064)
            g.beam((x+s*(width*.49),y+1.56,.02),(x+s*(width*.49),y+1.56,3.0),.31,.31,"oakdark",.057)
            g.beam((x+s*(width*.49),y-1.45,2.09),(x+s*(width*.49-.66),y-1.45,2.94),.22,.21,
                   "oaklight",.043)
        for j in range(7 if q==0 else 5):
            xx=x+(j-(3 if q==0 else 2))*(.79 if q==0 else 1.08)
            g.block((xx,y+1.43,1.08),(.76 if q==0 else 1.04,.18,2.14),"oakdark" if j%2 else "oak",.037)
        g.block((x,y-.62,.52),(width-.50,.85,1.02),"oakdark",.073)
        g.block((x,y-.70,1.04),(width-.43,.99,.20),"oaklight",.056)
        g.beam((x-2.74,y+1.46,2.82),(x+2.74,y+1.46,2.82),.22,.27,"oak",.049)
        g.beam((x-2.88,y-1.45,2.88),(x+2.88,y-1.45,2.88),.25,.24,"oaklight",.054)
        hues=(("red","shadecloth","redlight"),("red","redlight","leather"),("red","shadecloth","redlight"))[i]
        roof_skin(g,(x,y+.05,2.97),5.87,3.86,1.02,hues,10 if q==0 else 6)
        g.block((x,y-1.65,2.72),(1.09,.16,.50),"oakdark",.061)
        diamond=[(x-.23,y-1.748,2.72),(x,y-1.748,2.91),(x+.23,y-1.748,2.72),(x,y-1.748,2.52)]
        g.add(diamond,[(0,3,2,1)],("gold","rune","ice")[i])
        for s in (-1,1):
            lantern(g,(x+s*1.96,y-1.57,2.29))
    for x in (-2.90,2.90):
        g.beam((x,-1.78,2.89),(x,-1.78,3.53),.24,.24,"oakdark",.061)


CATALOG = {
    "Terrain": ("terrace","cliff","cliff_outer","cliff_inner","cliff_end","cliff_shelf","scree_shoulder",
                "ramp","bank","bank_bend","path","old_road","bridge_arch","bridge_flat","mountain","boulder","talus",
                *ROCK_VARIANTS),
    "Vegetation": ("oak_adult","oak_young","oak_spread","pine_adult","pine_young","bush","bush_berry",
                   "grass","meadow_grass","fern","reeds","flowers","mushrooms","stump"),
    "Props": ("ruin_arch","ruin_pillar","ruin_wall","ruin_gate","ruin_sanctuary",
             "ruin_fallen_arc","ruin_moon_altar","rune_stone","crystals","ore",
             "log","firewood","torch","brazier","lantern_wood","lantern_stone","banner_elf","banner_troll",
             "crate","barrel","sack","curbs","campfire","elf_start_stone","camp_fence","camp_pot"),
    "Landmarks": ("troll_hut","shared_market")
}
GENERATE = {"Terrain": cliffs, "Vegetation": plants, "Props": prop, "Landmarks": landmark}
MAJOR = {"cliff","cliff_outer","cliff_inner","cliff_end","cliff_shelf","mountain","bridge_arch","bridge_flat","boulder",
         "oak_adult","oak_young","oak_spread","pine_adult","pine_young","ruin_arch","ruin_pillar","ruin_wall",
         "ruin_gate","ruin_sanctuary","ruin_fallen_arc","ruin_moon_altar",
         "bush","bush_berry","troll_hut","shared_market",*ROCK_VARIANTS}


def create_object(name, g, collection, material):
    if not g.faces:
        raise ValueError(f"{name} has no geometry")
    data = bpy.data.meshes.new(name)
    data.from_pydata(g.verts, [], g.faces)
    data.update()
    data.materials.append(material)
    uv = data.uv_layers.new(name="Palette")
    for face, (tone, shade, smooth) in zip(data.polygons, g.tags):
        face.use_smooth = smooth
        key = COLORS[tone]*len(SHADE) + max(0,min(4,shade))
        x,y=key%GRID,key//GRID
        for i, link in enumerate(face.loop_indices):
            u=(x*TILE + (5 if i%2==0 else 11))/SIZE
            v=1-(y*TILE + (5 if i<2 else 11))/SIZE
            uv.data[link].uv=(u,v)
    obj = bpy.data.objects.new(name, data)
    collection.objects.link(obj)
    return obj


def build():
    name = "Troll vs Elves 4 · VS04 Environment Kit"
    target=SOURCE/"TVE_Map_Environment_Refit.blend"
    current=Path(bpy.data.filepath) if bpy.data.filepath else None
    retry = bpy.context.scene.name == name and (not current or current==target)
    if not retry and (current or set(bpy.data.objects.keys()) != {"Camera","Cube","Light"}):
        raise RuntimeError("Use a new Blender session for the environment asset kit")
    SOURCE.mkdir(parents=True, exist_ok=True)
    DELIVERY.mkdir(parents=True, exist_ok=True)
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    if retry:
        for collection in list(bpy.data.collections):
            if collection.name.startswith(("01 · Models", "02 · LOD meshes")) or collection.name in CATALOG:
                bpy.data.collections.remove(collection)

    scene=bpy.context.scene
    scene.name=name
    scene.unit_settings.system="METRIC"
    texture=DELIVERY/"EnvironmentPalette.png"
    write_palette(texture)
    image=bpy.data.images.load(str(texture),check_existing=False)
    image.pack()
    material=bpy.data.materials.new("Environment · shared palette")
    material.use_nodes=True
    p=next(x for x in material.node_tree.nodes if x.type=="BSDF_PRINCIPLED")
    p.inputs["Roughness"].default_value=.73
    tex=material.node_tree.nodes.new("ShaderNodeTexImage")
    tex.image=image
    material.node_tree.links.new(tex.outputs["Color"],p.inputs["Base Color"])

    all_objects=[]
    counts={}
    palette_root=bpy.data.collections.new("01 · Models")
    lod_root=bpy.data.collections.new("02 · LOD meshes")
    scene.collection.children.link(palette_root)
    scene.collection.children.link(lod_root)
    for row,(group,names) in enumerate(CATALOG.items()):
        group_collection=bpy.data.collections.new(group)
        palette_root.children.link(group_collection)
        for col,name in enumerate(names):
            lods=[]
            for lod in range(3 if name in MAJOR else 1):
                art=MeshArt(157+sum((i+1)*ord(c) for i,c in enumerate(name)),lod)
                GENERATE[group](art,name)
                obj=create_object(f"{name}_LOD{lod}",art,group_collection if lod==0 else lod_root,material)
                obj.data.calc_loop_triangles()
                lods.append(len(obj.data.loop_triangles))
                all_objects.append((obj,(col%7*9,(row*4+col//7)*8,0),lod))
            counts[name]=lods

    bpy.ops.object.select_all(action="DESELECT")
    for obj,_,_ in all_objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active=all_objects[0][0]
    staged=SOURCE/"EnvironmentKit.pending.fbx"
    bpy.ops.export_scene.fbx(filepath=str(staged),use_selection=True,
        object_types={"MESH"},axis_forward="-Z",axis_up="Y",global_scale=1,apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_NONE",bake_space_transform=True,bake_anim=False,
        use_mesh_modifiers=True,use_triangles=True,mesh_smooth_type="OFF",
        path_mode="STRIP",embed_textures=False,add_leaf_bones=False)
    staged.replace(DELIVERY/"EnvironmentKit.fbx")

    for obj,pos,lod in all_objects:
        obj.location = pos if lod==0 else (pos[0],pos[1]+70,-10)
        obj.select_set(False)
    lod_root.hide_render=True
    lod_root.hide_viewport=True
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type=="VIEW_3D":
                area.spaces.active.region_3d.view_distance=115
                area.spaces.active.region_3d.view_location=(25,48,0)
                area.spaces.active.shading.type="MATERIAL"
    old_versions=bpy.context.preferences.filepaths.save_version
    bpy.context.preferences.filepaths.save_version=0
    try:
        bpy.ops.wm.save_as_mainfile(filepath=str(target))
    finally:
        bpy.context.preferences.filepaths.save_version=old_versions
    (SOURCE/"Geometry.json").write_text(json.dumps(counts,indent=2),encoding="utf-8")
    print(json.dumps({"asset_count":len(counts),"lod_meshes":len(all_objects),"lod0_total":sum(v[0] for v in counts.values()),"source":str(SOURCE)}))


if __name__ == "__main__":
    build()
