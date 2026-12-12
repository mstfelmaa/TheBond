# TheBond environment "final showcase polish": rebuilds five props IN PLACE (same FBX file names, so the Unity .meta GUIDs,
# scene placements and prefab references keep working). Footprints, pivots and envelopes are unchanged:
#   ENV_CityTower_A (X/Y +-7, Z 0-32), ENV_CityTower_B (X/Y +-5, Z 0-38), ENV_HoloBillboard_4x2 (X +-2, Y -0.065-0.18, Z 0-2,
#   child "Billboard screen" kept with one slot, because scenes override its material), ENV_Barricade_2x1 (X +-1, Y +-0.25, Z 0-1),
#   ENV_FloorDetail_2x2 (X/Y 0-2, Z -0.18-0, nothing above Z 0).
# Only material slot names that each FBX already remaps are used. AI-assisted procedural build (Claude), Blender 5.3 headless,
# original primitives only, no external assets.
# Usage: blender -b --factory-startup --python build_final_polish.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, math, os, sys, json
from mathutils import Vector, Matrix
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
MATS = {
 "01 Warm grey concrete":((0.34,0.38,0.40),0.0,0.67), "02 Cool graphite":((0.13,0.18,0.21),0.25,0.67),
 "03 Satin steel":((0.37,0.45,0.48),0.55,0.67), "04 Muted cyan":((0.12,0.48,0.53),0.0,0.67),
 "05 Safety amber":((0.74,0.37,0.09),0.0,0.67), "07 Gunmetal":((0.09,0.11,0.13),0.6,0.55),
 "09 Neon magenta":((0.75,0.08,0.55),0.0,0.5), "11 Tower windows amber":((0.8,0.45,0.15),0.0,0.4),
 "12 Tower windows teal":((0.1,0.55,0.6),0.0,0.4), "13 Holo billboard":((0.8,0.3,0.7),0.0,0.3),
}
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s=bpy.context.scene; s.unit_settings.system='METRIC'; s.unit_settings.scale_length=1.0
def mat(name):
    m=bpy.data.materials.get(name)
    if m: return m
    c,met,r=MATS[name]; m=bpy.data.materials.new(name); m.use_nodes=True
    b=m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value=(*c,1); b.inputs["Metallic"].default_value=met; b.inputs["Roughness"].default_value=r
    m.diffuse_color=(*c,1); return m

# ---------- geometry primitives, each appended into a bmesh so many parts can share one object ----------
def add_box(bm, mn, mx):
    r=bmesh.ops.create_cube(bm,size=1.0); vs=r["verts"]
    size=Vector(mx)-Vector(mn); ctr=(Vector(mx)+Vector(mn))/2
    bmesh.ops.scale(bm,vec=size,verts=vs); bmesh.ops.translate(bm,vec=ctr,verts=vs)
def add_hull(bm, pts):
    tmp=bmesh.new(); vs=[tmp.verts.new(p) for p in pts]
    res=bmesh.ops.convex_hull(tmp,input=vs)
    bmesh.ops.delete(tmp,geom=[g for g in res["geom_interior"]+res["geom_unused"] if isinstance(g,bmesh.types.BMVert)],context='VERTS')
    me=bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free(); bm.from_mesh(me); bpy.data.meshes.remove(me)
def add_frustum(bm, z0, z1, h0, h1, cx=0.0, cy=0.0):          # square frustum, half widths h0 (bottom) -> h1 (top)
    add_hull(bm,[(cx+sx*h,cy+sy*h,z) for z,h in ((z0,h0),(z1,h1)) for sx in (-1,1) for sy in (-1,1)])
def add_cyl(bm, p0, p1, r, seg=8):                              # cylinder between two points
    p0,p1=Vector(p0),Vector(p1); d=p1-p0
    res=bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r,radius2=r,depth=d.length); vs=res["verts"]
    q=Vector((0,0,1)).rotation_difference(d.normalized())
    bmesh.ops.rotate(bm,cent=(0,0,0),matrix=q.to_matrix(),verts=vs); bmesh.ops.translate(bm,vec=(p0+p1)/2,verts=vs)
def add_tube(bm, path, r, seg=10):                              # swept tube along a polyline, capped
    rings=[]
    for i,p in enumerate(path):
        p=Vector(p); t=(Vector(path[min(i+1,len(path)-1)])-Vector(path[max(i-1,0)])).normalized()
        q=Vector((0,0,1)).rotation_difference(t)
        rings.append([bm.verts.new(p+q@Vector((r*math.cos(2*math.pi*k/seg),r*math.sin(2*math.pi*k/seg),0))) for k in range(seg)])
    for a,b in zip(rings,rings[1:]):
        for k in range(seg): bm.faces.new((a[k],a[(k+1)%seg],b[(k+1)%seg],b[k]))
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
def add_prism_x(bm, prof, x0, x1):                              # closed YZ profile extruded along X
    a=[bm.verts.new((x0,y,z)) for y,z in prof]; b=[bm.verts.new((x1,y,z)) for y,z in prof]; n=len(a)
    bm.faces.new(list(reversed(a))); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
def add_bolt(bm, p, nrm, r=0.012, h=0.008, seg=6):              # hex fastener head standing on a surface
    p=Vector(p); n=Vector(nrm).normalized(); add_cyl(bm,p-n*0.002,p+n*h,r,seg)
def box_uv(bm, tile):
    uv=bm.loops.layers.uv.verify()
    for f in bm.faces:
        n=f.normal; a=[abs(c) for c in n]
        for l in f.loops:
            p=l.vert.co
            if a[2]>=a[0] and a[2]>=a[1]: u,v=p.x*(1 if n.z>=0 else -1),p.y
            elif a[0]>=a[1]:              u,v=p.y*(-1 if n.x>=0 else 1),p.z
            else:                         u,v=p.x*(1 if n.y<0 else -1),p.z
            l[uv].uv=(u/tile,v/tile)
def obj(name, bm, material, col, tile=1.0, bevel=0.0, seg=3, angle=30):
    bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-6)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.normal_update()
    if tile: box_uv(bm,tile)
    me=bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new(name,me); col.objects.link(o); me.materials.append(mat(material))
    if bevel>0:
        bv=o.modifiers.new("Bevel","BEVEL"); bv.width=bevel; bv.segments=seg; bv.limit_method='ANGLE'
        bv.angle_limit=math.radians(angle); bv.use_clamp_overlap=True
    return o
def B(): return bmesh.new()

def finalize(o):
    """Bake modifiers, smooth-shade with sharp edges above 40 degrees and face-area weighted normals (crisp bevels)."""
    bpy.context.view_layer.objects.active=o
    for m in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)
    me=o.data
    for p in me.polygons: p.use_smooth=True
    me.set_sharp_from_angle(angle=math.radians(40))
    wn=o.modifiers.new("WN","WEIGHTED_NORMAL"); wn.keep_sharp=True; wn.weight=50
    bpy.ops.object.modifier_apply(modifier=wn.name)
def export(name, col):
    for o in col.objects: finalize(o)
    bpy.ops.object.select_all(action='DESELECT')
    for o in col.objects: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(fbx_dir,name+".fbx"),use_selection=True,object_types={'MESH'},
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,
        use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=False,add_leaf_bones=False,bake_anim=False,
        embed_textures=False,use_custom_props=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir,name+".blend"),compress=False)
    ws=[o.matrix_world@v.co for o in col.objects for v in o.data.vertices]
    return {"objects":len(col.objects),"tris":sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in col.objects),
            "uv":all(o.data.uv_layers for o in col.objects),"slots":sorted({s.material.name for o in col.objects for s in o.material_slots}),
            "min":[round(min(w[i] for w in ws),4) for i in range(3)],"max":[round(max(w[i] for w in ws),4) for i in range(3)]}
def new_col(name):
    reset(); c=bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c); return c
report={}
ROT=[Matrix.Rotation(math.radians(90*f),3,'Z') for f in range(4)]

# =====================================================================================================
# City tower A (14 x 14 x 32 m, ground centre): brutalist megastructure in four tapered tiers with deep setback
# ledges, structural fins per tier, dense amber window bands and a tiered spire crowned by the amber beacon.
# =====================================================================================================
col=new_col("ENV_CityTower_A")
TIERS=[(1.0,10.0,6.3,5.6),(10.6,18.4,4.9,4.3),(19.0,25.2,3.7,3.2),(25.8,28.9,2.6,2.3)]  # z0, z1, half at z0, half at z1
def half_at(t,z): z0,z1,h0,h1=t; return h0+(h1-h0)*(z-z0)/(z1-z0)
bm=B()
add_hull(bm,[(sx*6.9,sy*6.9,0) for sx in (-1,1) for sy in (-1,1)]+[(sx*6.5,sy*6.5,1.0) for sx in (-1,1) for sy in (-1,1)])  # podium
for t in TIERS: add_frustum(bm,*t)
obj("Tower A body",bm,"01 Warm grey concrete",col,4.0,0.06,2)
bm=B()
for i,t in enumerate(TIERS[:-1]):                                  # setback ledges: overhanging graphite slabs
    nz=TIERS[i+1][0]; add_box(bm,(-t[3]-0.4,-t[3]-0.4,t[1]),(t[3]+0.4,t[3]+0.4,nz))
for s,(x,y) in enumerate(((-7,-7),(7,-7),(7,7),(-7,7))):           # buttress footings keep the 14 x 14 m footprint
    sx,sy=(1 if x>0 else -1),(1 if y>0 else -1)
    add_box(bm,(min(x,x-sx*1.6),min(y,y-sy*1.6),0),(max(x,x-sx*1.6),max(y,y-sy*1.6),1.4))
obj("Setback ledges",bm,"02 Cool graphite",col,4.0,0.04,2)
bm=B(); bands=B()
for t in TIERS:
    z0,z1,_,_=t
    fins=(-0.7,0.0,0.7) if t[2]>4.0 else ((-0.55,0.55) if t[2]>3.0 else ())
    for R in ROT:
        for ft in fins:                                            # fins follow the tier slope, deeper at the base
            pts=[]
            for z,o in ((z0,0.55),(z1-0.05,0.35)):
                h=half_at(t,z)
                for dt in (-0.09,0.09):
                    for oo in (-0.2,o): pts.append(R@Vector((ft*h+dt,-(h+oo),z)))
            add_hull(bm,pts)
        z=z0+0.55
        while z+0.42<z1-0.2:                                       # dense emissive window bands, proud by 4 cm
            pts=[R@Vector((tt*half_at(t,zz),-(half_at(t,zz)+oo),zz)) for tt in (-0.9,0.9) for zz in (z,z+0.42) for oo in (-0.06,0.04)]
            add_hull(bands,pts); z+=0.95
obj("Structural fins",bm,"02 Cool graphite",col,4.0,0.03,2)
obj("Amber window bands",bands,"11 Tower windows amber",col,8.0)
bm=B()                                                             # tiered spire
add_box(bm,(-1.9,-1.9,28.9),(1.9,1.9,29.7)); add_frustum(bm,29.7,30.6,1.35,1.05); add_frustum(bm,30.6,31.3,0.7,0.45)
add_frustum(bm,31.3,31.75,0.2,0.06)
for R in ROT:                                                      # corner spire blades
    add_hull(bm,[R@Vector(p) for p in ((1.55,-1.75,28.9),(1.75,-1.55,28.9),(1.75,-1.75,28.9),(1.05,-1.25,31.0),(1.25,-1.05,31.0),(1.2,-1.2,31.0))])
obj("Spire tiers",bm,"02 Cool graphite",col,4.0,0.025,2)
bm=B(); add_box(bm,(-1.4,-1.4,30.0),(1.4,1.4,30.14)); add_box(bm,(-0.74,-0.74,30.9),(0.74,0.74,30.98))
obj("Spire amber rings",bm,"11 Tower windows amber",col,8.0)
bm=B(); add_box(bm,(-0.12,-0.12,31.75),(0.12,0.12,32.0))
for i,t in enumerate(TIERS[:-1]):                                  # aviation lights on the ledge corners
    h=t[3]+0.3
    for sx in (-1,1):
        for sy in (-1,1): add_box(bm,(sx*h-0.08,sy*h-0.08,TIERS[i+1][0]),(sx*h+0.08,sy*h+0.08,TIERS[i+1][0]+0.14))
obj("Crown beacon",bm,"05 Safety amber",col,1.0)
report["ENV_CityTower_A"]=export("ENV_CityTower_A",col)

# =====================================================================================================
# City tower B (10 x 10 x 38 m, ground centre): corporate megatower in three setback blocks, dense spandrel bands
# over the teal window grid, gunmetal piers with cyan edges, ledge neon, rooftop plant and a tiered antenna spire.
# =====================================================================================================
col=new_col("ENV_CityTower_B")
BLK=[(0.0,22.4,4.3,4.55,5.0),(23.0,31.0,3.4,3.6,3.95),(31.5,35.2,2.4,2.55,2.85)]   # z0, z1, core half, spandrel half, pier outer
bm=B()
for z0,z1,c,_,_ in BLK: add_box(bm,(-c,-c,z0),(c,c,z1))
add_box(bm,(-1.75,-1.75,36.0),(1.75,1.75,36.2))
obj("Tower B window core",bm,"12 Tower windows teal",col,8.0)
bm=B()
for bi,(z0,z1,c,s,_) in enumerate(BLK):
    if bi==0: add_box(bm,(-s,-s,0.0),(s,s,2.2))
    z=(2.2 if bi==0 else z0)+1.25
    while z+0.3<z1:
        add_box(bm,(-s,-s,z),(s,s,z+0.3)); z+=1.55
    if bi<2: add_box(bm,(-s-0.1,-s-0.1,z1),(s+0.1,s+0.1,BLK[bi+1][0]))      # setback ledge slab
add_box(bm,(-2.75,-2.75,35.2),(2.75,2.75,35.6))                             # roof slab
add_box(bm,(-1.0,-1.0,36.6),(1.0,1.0,37.2))                                 # spire tier
for R in ROT:                                                               # mid-block vertical fins
    for t in (-1.3,0.0,1.3):
        a=R@Vector((t-0.07,-3.85,23.0)); b=R@Vector((t+0.07,-3.6,31.0))
        add_box(bm,(min(a.x,b.x),min(a.y,b.y),23.0),(max(a.x,b.x),max(a.y,b.y),31.0))
obj("Spandrel bands",bm,"02 Cool graphite",col,4.0,0.02,2)
bm=B(); cy_=B()
for z0,z1,c,s,po in BLK:
    pi=c+0.1
    for sx,sy in ((-1,-1),(1,-1),(1,1),(-1,1)):
        add_box(bm,(min(sx*pi,sx*po),min(sy*pi,sy*po),z0),(max(sx*pi,sx*po),max(sy*pi,sy*po),z1+0.4))
        e0,e1=sorted((sx*po,sx*po-sx*0.06)); f0,f1=sorted((sy*pi,sy*(pi+0.06)))
        add_box(cy_,(e0,f0,z0+(2.2 if z0==0 else 0.4)),(e1,f1,z1))           # cyan pier edge light
for bi in (0,1):                                                            # ledge neon rim
    s=BLK[bi][3]+0.1; z=BLK[bi][1]
    for R in ROT:
        a=R@Vector((-s,-s-0.02,0)); b=R@Vector((s,-s,0))
        add_box(cy_,(min(a.x,b.x),min(a.y,b.y),z+0.22),(max(a.x,b.x),max(a.y,b.y),z+0.3))
add_box(bm,(-1.7,-1.7,35.6),(1.7,1.7,36.6))                                 # crown setback
for i,(x,y) in enumerate(((-3.0,-3.0),(2.2,-3.0),(-3.0,2.4),(2.0,2.0))):    # rooftop plant on the first ledge
    add_box(bm,(x,y,23.0),(x+0.9,y+0.7,23.6))
for x,y in ((-2.2,-2.2),(1.4,-2.2),(-2.2,1.6)):                             # plant on the second ledge
    add_box(bm,(x,y,31.5),(x+0.8,y+0.6,31.95))
obj("Corner piers",bm,"07 Gunmetal",col,4.0,0.02,2)
obj("Pier cyan edges",cy_,"04 Muted cyan",col,4.0)
bm=B(); add_cyl(bm,(0,0,37.2),(0,0,38.0),0.08,8)
for z,r in ((37.35,0.22),(37.6,0.16),(37.8,0.11)): add_cyl(bm,(0,0,z),(0,0,z+0.04),r,12)
for R in ROT: add_cyl(bm,R@Vector((0.7,-0.7,37.2)),R@Vector((0.7,-0.7,37.55)),0.03,6)
obj("Antenna mast",bm,"03 Satin steel",col,1.0)
report["ENV_CityTower_B"]=export("ENV_CityTower_B",col)

# =====================================================================================================
# Holo billboard 4 x 2 (bottom centre, screen faces -Y): chamfered gunmetal frame, corner brackets with fasteners,
# ribbed graphite housing, neon edges. "Billboard screen" is the same 3.8 x 1.8 m quad (UV 0-1, single slot).
# =====================================================================================================
col=new_col("ENV_HoloBillboard_4x2")
bm=B(); add_box(bm,(-1.97,0.0,0.03),(1.97,0.165,1.97))
for x in (-1.5,-0.5,0.5,1.5): add_box(bm,(x-0.06,0.165,0.1),(x+0.06,0.18,1.9))                 # back ribs
for z in (0.45,1.55): add_box(bm,(-1.85,0.165,z-0.05),(1.85,0.18,z+0.05))
obj("Billboard housing",bm,"02 Cool graphite",col,1.0,0.012,2)
bm=B(); loops=[]
for hx,hz,yv in ((2.0,1.0,0.0),(2.0,1.0,-0.045),(1.985,0.985,-0.06),(1.93,0.93,-0.06),(1.9,0.9,-0.022),(1.9,0.9,0.0)):
    loops.append([bm.verts.new((sx*hx,yv,1.0+sz*hz)) for sx,sz in ((-1,-1),(1,-1),(1,1),(-1,1))])
for i in range(len(loops)):
    a,b=loops[i],loops[(i+1)%len(loops)]
    for k in range(4): bm.faces.new((a[k],a[(k+1)%4],b[(k+1)%4],b[k]))
obj("Frame chamfered",bm,"07 Gunmetal",col,1.0)
bm=B(); bolts=B()
for sx in (-1,1):
    for sz in (-1,1):                                                   # L-shaped corner brackets on the flat frame face
        add_box(bm,(min(sx*1.70,sx*1.98),-0.063,min(sz*0.935,sz*0.98)+1.0),(max(sx*1.70,sx*1.98),-0.06,max(sz*0.935,sz*0.98)+1.0))
        add_box(bm,(min(sx*1.935,sx*1.98),-0.063,min(sz*0.70,sz*0.935)+1.0),(max(sx*1.935,sx*1.98),-0.06,max(sz*0.70,sz*0.935)+1.0))
        for bx,bz in ((1.958,0.958),(1.76,0.958),(1.958,0.76)):
            add_bolt(bolts,(sx*bx,-0.063,1.0+sz*bz),(0,-1,0),0.007,0.002,6)
for x in (-1.0,0.0,1.0):                                                # top/bottom fasteners along the frame face
    for z in (1.965,0.035): add_bolt(bolts,(x,-0.06,z),(0,-1,0),0.006,0.0028,6)
obj("Corner brackets",bm,"02 Cool graphite",col,1.0)
obj("Frame fasteners",bolts,"07 Gunmetal",col,1.0)
bm=B(); add_box(bm,(-1.62,-0.065,1.947),(1.62,-0.06,1.958)); add_box(bm,(1.94,-0.065,0.25),(1.952,-0.06,0.7))
obj("Frame neon top",bm,"09 Neon magenta",col)
bm=B(); add_box(bm,(-1.62,-0.065,0.042),(1.62,-0.06,0.053)); add_box(bm,(-1.952,-0.065,1.3),(-1.94,-0.065+0.005,1.75))
obj("Frame neon bottom",bm,"04 Muted cyan",col)
bm=B(); vs=[bm.verts.new(p) for p in ((-1.9,-0.02,0.1),(1.9,-0.02,0.1),(1.9,-0.02,1.9),(-1.9,-0.02,1.9))]
f=bm.faces.new(vs); uv=bm.loops.layers.uv.verify()
for l,(u,v) in zip(f.loops,((0,0),(1,0),(1,1),(0,1))): l[uv].uv=(u,v)
f.normal_update()
if f.normal.y>0: f.normal_flip()
me=bpy.data.meshes.new("Billboard screen"); bm.to_mesh(me); bm.free()
o=bpy.data.objects.new("Billboard screen",me); col.objects.link(o); me.materials.append(mat("13 Holo billboard"))
report["ENV_HoloBillboard_4x2"]=export("ENV_HoloBillboard_4x2",col)

# =====================================================================================================
# Barricade 2 x 1 (ground centre, long axis X, faces -Y/+Y): same tapered silhouette, now with rounded 3-segment
# bevels, six chamfered armour plates per side with hex fasteners, ribbed cap, vented end bumpers and a cable conduit.
# =====================================================================================================
col=new_col("ENV_Barricade_2x1")
YB,YT,ZB,ZT=0.22,0.14,0.12,0.92
bm=B(); add_box(bm,(-1.0,-0.25,0.0),(1.0,0.25,0.12))
obj("Barricade plinth",bm,"02 Cool graphite",col,1.0,0.012,3)
bm=B(); add_prism_x(bm,[(-YB,ZB),(YB,ZB),(YT,ZT),(-YT,ZT)],-0.92,0.92)
obj("Barricade body",bm,"07 Gunmetal",col,1.0,0.01,3)
bm=B(); add_box(bm,(-0.96,-0.16,0.92),(0.96,0.16,0.98))
for x in [(-0.84+0.12*i) for i in range(13)]: add_box(bm,(x-0.02,-0.12,0.98),(x+0.02,0.12,0.992))  # grip ribs
obj("Barricade cap",bm,"03 Satin steel",col,1.0,0.006,3)
bm=B(); vents=B()
for s,x0,x1 in (("left",-1.0,-0.92),("right",0.92,1.0)):
    add_box(bm,(x0,-0.24,0.12),(x1,0.24,1.0))
    for z in (0.35,0.45,0.55,0.65):                                   # vent louvres on both bumper faces
        for sy in (-1,1): add_box(vents,(x0+0.015,sy*0.245-0.003,z),(x1-0.015,sy*0.245+0.003,z+0.035))
obj("End bumpers",bm,"02 Cool graphite",col,1.0,0.01,3)
def face_pt(t, side, out=0.0):
    """(y,z) on the sloped face at height fraction t (0..1), pushed out along the face normal."""
    p=Vector((-(YB+(YT-YB)*t),ZB+(ZT-ZB)*t)); n=Vector((-(ZT-ZB),-(YT-YB))).normalized()*out
    q=p+n; return (q.x*(-side), q.y) if side>0 else (q.x,q.y)
def face_n(side):
    n=Vector((-(ZT-ZB),-(YT-YB))).normalized(); return Vector((0,n.x*(-side) if side>0 else n.x,n.y))
plates=B(); bolts=B(); haz=B()
for side in (-1,1):
    for x0,x1 in ((-0.86,-0.32),(-0.28,0.28),(0.32,0.86)):
        for t0,t1 in ((0.06,0.36),(0.40,0.70)):
            prof=[face_pt(t0,side),face_pt(t1,side),face_pt(t1,side,0.014),face_pt(t0,side,0.014)]
            if side>0: prof=list(reversed(prof))
            add_prism_x(plates,prof,x0,x1)
            for xx in (x0+0.035,x1-0.035):
                for tt in (t0+0.05,t1-0.05):
                    y,z=face_pt(tt,side,0.014); add_bolt(bolts,(xx,y,z),face_n(side),0.011,0.007,6)
    prof=[face_pt(0.78,side),face_pt(0.86,side),face_pt(0.86,side,0.009),face_pt(0.78,side,0.009)]
    if side>0: prof=list(reversed(prof))
    add_prism_x(haz,prof,-0.86,0.86)
    for x in (-0.96,0.96):                                            # bumper bolts
        for z in (0.25,0.85): add_bolt(bolts,(x,side*0.24,z),(0,side,0),0.012,0.008,6)
for x in (-0.9,-0.3,0.3):
    for sy in (-1,1): add_bolt(bolts,(x,sy*0.14,0.98),(0,0,1),0.01,0.006,6)
obj("Armour plates",plates,"02 Cool graphite",col,1.0,0.004,2)
obj("Fasteners",bolts,"03 Satin steel",col,1.0)
obj("Amber hazard bands",haz,"05 Safety amber",col,1.0,0.003,2)
for side in (-1,1):                                                   # cable conduit along the plinth top + clamps
    add_tube(vents,[(-0.9,side*0.233,0.137),(0.9,side*0.233,0.137)],0.013,10)
    for x in (-0.7,-0.2,0.3,0.8): add_box(vents,(x-0.015,side*0.233-0.017,0.12),(x+0.015,side*0.233+0.017,0.154))
obj("Vents and conduit",vents,"07 Gunmetal",col,1.0)
bm=B(); add_box(bm,(0.68,-0.075,0.98),(0.88,0.075,0.995))
obj("Status light housing",bm,"07 Gunmetal",col,1.0,0.003,2)
bm=B(); add_box(bm,(0.7,-0.06,0.995),(0.86,0.06,1.0))
obj("Cyan status light",bm,"04 Muted cyan",col)
report["ENV_Barricade_2x1"]=export("ENV_Barricade_2x1",col)

# =====================================================================================================
# Detail floor 2 x 2 (SW top corner pivot, X/Y 0-2, Z -0.18-0): one watertight slab with a chamfered service-well
# lip, bevelled steel rim with countersunk fasteners, a 24-bar grate on runners and cross ties, and five swept cables
# with clamps and a junction box on the well floor. Highest point is exactly Z 0.
# =====================================================================================================
col=new_col("ENV_FloorDetail_2x2")
W0,W1,WZ,CH=0.35,1.65,-0.10,0.015
bm=B()
def rect(z,a0,a1): return [bm.verts.new(p) for p in ((a0,a0,z),(a1,a0,z),(a1,a1,z),(a0,a1,z))]
L=[rect(-0.18,0,2),rect(0,0,2),rect(0,W0-CH,W1+CH),rect(-CH,W0,W1),rect(WZ,W0,W1)]
bm.faces.new(list(reversed(L[0])))
for a,b in zip(L,L[1:]):
    for k in range(4):
        q=(a[k],a[(k+1)%4],b[(k+1)%4],b[k]); bm.faces.new(q)
bm.faces.new(L[-1])
obj("Floor slab",bm,"01 Warm grey concrete",col,2.0)
R,RT=0.04,-0.006
bm=B()
add_box(bm,(W0,W0,WZ),(W1,W0+R,RT)); add_box(bm,(W0,W1-R,WZ),(W1,W1,RT))
add_box(bm,(W0,W0+R,WZ),(W0+R,W1-R,RT)); add_box(bm,(W1-R,W0+R,WZ),(W1,W1-R,RT))
obj("Well rim",bm,"03 Satin steel",col,1.0,0.003,2)
bm=B()
for i,(x,y) in enumerate(((W0,W0),(W1-0.12,W0),(W1-0.12,W1-R),(W0,W1-R))):
    add_box(bm,(x,y,RT-0.002),(x+0.12,y+R,-0.003))
obj("Rim amber tabs",bm,"05 Safety amber",col,1.0)
bolts=B()
for t in (0.3,0.5,0.7):
    p=W0+(W1-W0)*t
    for (x,y) in ((p,W0+R/2),(p,W1-R/2),(W0+R/2,p),(W1-R/2,p)): add_bolt(bolts,(x,y,RT),(0,0,1),0.008,0.0025,6)
n=24; pitch=(W1-W0-2*R)/n; grate=B()
for s,x in (("w",0.55),("c",1.0),("e",1.45)): add_box(grate,(x-0.018,W0+R,-0.056),(x+0.018,W1-R,-0.04))
for i in range(n):
    y=W0+R+pitch*(i+0.5); add_box(grate,(W0+R+0.01,y-0.009,-0.04),(W1-R-0.01,y+0.009,-0.012))
for x in (0.78,1.22): add_box(grate,(x-0.006,W0+R+0.01,-0.03),(x+0.006,W1-R-0.01,-0.014))
obj("Grate",grate,"02 Cool graphite",col,1.0,0.002,2)
cab=B(); cyan=B()
def cable(bmx,x,r,amp,ph):
    path=[(x+amp*math.sin(ph+k*0.9),W0+R+0.005+k*(W1-W0-2*R-0.01)/10,WZ+r) for k in range(11)]
    add_tube(bmx,path,r,12)
for x,r,amp,ph,m in ((0.72,0.022,0.012,0.0,cab),(0.86,0.013,0.02,1.4,cab),(0.98,0.022,0.01,2.1,cyan),(1.12,0.013,0.018,0.6,cab),(1.26,0.022,0.012,2.8,cab)):
    cable(m,x,r,amp,ph)
for y in (0.6,1.0,1.4): add_box(bolts,(0.66,y-0.02,WZ),(1.32,y+0.02,WZ+0.05))      # cable clamp saddles
add_box(bolts,(W0+R+0.02,W0+R+0.03,WZ),(W0+R+0.2,W0+R+0.18,-0.06))                    # junction box
obj("Service cables",cab,"07 Gunmetal",col,1.0)
obj("Cyan data cable",cyan,"04 Muted cyan",col,1.0)
obj("Clamps and fasteners",bolts,"07 Gunmetal",col,1.0)
report["ENV_FloorDetail_2x2"]=export("ENV_FloorDetail_2x2",col)
print("JSON>"+json.dumps(report))
