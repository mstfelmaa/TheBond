# TheBond environment kit 2: combat barricade, data pillar, detail floor tile.
# AI-assisted procedural build, Blender 5.3 headless. Original primitives only, no external assets/textures.
# Usage: blender -b --factory-startup --python build_kit2_props.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, math, os, sys, json
from mathutils import Vector, Matrix
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
MATS = {  # Facility_Kit palette (01-07) plus one digital-arena accent
 "01 Warm grey concrete":((0.34,0.38,0.40),0.0,0.67),
 "02 Cool graphite":((0.13,0.18,0.21),0.25,0.67),
 "03 Satin steel":((0.37,0.45,0.48),0.55,0.67),
 "04 Muted cyan":((0.12,0.48,0.53),0.0,0.67),
 "05 Safety amber":((0.74,0.37,0.09),0.0,0.67),
 "06 Dark observation glass":((0.055,0.13,0.16),0.35,0.3),
 "07 Gunmetal":((0.09,0.11,0.13),0.6,0.55),
 "08 Muted purple":((0.30,0.13,0.46),0.0,0.67),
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
def finish(name, bm, material, col, bevel=0.0):
    me=bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new(name,me); col.objects.link(o); me.materials.append(mat(material))
    if bevel>0:
        bv=o.modifiers.new("Bevel","BEVEL"); bv.width=bevel; bv.segments=1; bv.limit_method='ANGLE'; bv.harden_normals=False
        o.modifiers.new("WeightedNormal","WEIGHTED_NORMAL")
    return o
def box(name, mn, mx, material, col, bevel=0.0):
    bm=bmesh.new(); bmesh.ops.create_cube(bm,size=1.0)
    size=Vector(mx)-Vector(mn); ctr=(Vector(mx)+Vector(mn))/2
    bmesh.ops.scale(bm,vec=size,verts=bm.verts); bmesh.ops.translate(bm,vec=ctr,verts=bm.verts)
    return finish(name,bm,material,col,bevel)
def prism_x(name, profile_yz, x0, x1, material, col, bevel=0.0):
    """Extrude a closed YZ profile along X from x0 to x1."""
    bm=bmesh.new()
    a=[bm.verts.new((x0,y,z)) for y,z in profile_yz]; b=[bm.verts.new((x1,y,z)) for y,z in profile_yz]
    n=len(a); bm.faces.new(list(reversed(a))); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    return finish(name,bm,material,col,bevel)
def cyl_y(name, cx, cz, r, y0, y1, material, col, seg=8):
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r,radius2=r,depth=y1-y0)
    bmesh.ops.rotate(bm,cent=(0,0,0),matrix=Matrix.Rotation(math.radians(90),3,'X'),verts=bm.verts)
    bmesh.ops.translate(bm,vec=(cx,(y0+y1)/2,cz),verts=bm.verts)
    return finish(name,bm,material,col)
def export(name, col):
    # bake modifiers into the stored mesh so the .blend and FBX match exactly
    for o in col.objects:
        bpy.context.view_layer.objects.active=o
        for m in list(o.modifiers): bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.ops.object.select_all(action='DESELECT')
    for o in col.objects: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(fbx_dir,name+".fbx"),use_selection=True,object_types={'MESH'},
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,
        use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=False,add_leaf_bones=False,bake_anim=False,
        embed_textures=False,use_custom_props=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir,name+".blend"),compress=False)
    ws=[o.matrix_world@Vector(c) for o in col.objects for c in o.bound_box]
    return {"objects":len(col.objects),"tris":sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in col.objects),
            "min":[round(min(w[i] for w in ws),4) for i in range(3)],"max":[round(max(w[i] for w in ws),4) for i in range(3)]}
def new_col(name):
    reset(); c=bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c); return c
report={}

# ---------------- Barricade 2x1: ground-centre pivot, long axis X, faces -Y / +Y ----------------
col=new_col("ENV_Barricade_2x1")
box("Barricade plinth",(-1.0,-0.25,0.0),(1.0,0.25,0.12),"02 Cool graphite",col,0.012)
# tapered body: 0.44 m deep at the plinth, 0.28 m at the top, so it reads as cover from 45 degrees
YB,YT,ZB,ZT=0.22,0.14,0.12,0.92
prism_x("Barricade body",[(-YB,ZB),(YB,ZB),(YT,ZT),(-YT,ZT)],-0.92,0.92,"07 Gunmetal",col,0.01)
box("Barricade cap",(-0.96,-0.16,0.92),(0.96,0.16,0.98),"03 Satin steel",col,0.008)
for s,x0,x1 in (("left",-1.0,-0.92),("right",0.92,1.0)):
    box(f"End bumper {s}",(x0,-0.24,0.12),(x1,0.24,1.0),"02 Cool graphite",col,0.01)
def face_quad(t0,t1,th,side):
    """Parallelogram lying on the sloped body face between heights t0..t1 (0..1), thickness th outward."""
    p=lambda t: Vector((-(YB+(YT-YB)*t),ZB+(ZT-ZB)*t))
    a,b=p(t0),p(t1); out=Vector((-(ZT-ZB),-(YT-YB))).normalized()*th  # outward normal of the -Y face (-Y, slightly +Z)
    pts=[a,b,b+out,a+out]
    if side>0: pts=[Vector((-v.x,v.y)) for v in pts]
    return [(v.x,v.y) for v in pts]
for side,tag in ((-1,"front"),(1,"back")):
    for s,x0,x1 in (("L",-0.86,-0.04),("R",0.04,0.86)):
        prism_x(f"Armour panel {tag} {s}",face_quad(0.06,0.68,0.012,side),x0,x1,"02 Cool graphite",col)
    prism_x(f"Amber hazard band {tag}",face_quad(0.78,0.86,0.008,side),-0.86,0.86,"05 Safety amber",col)
box("Cyan status light",(0.7,-0.06,0.98),(0.86,0.06,0.99),"04 Muted cyan",col)
report["ENV_Barricade_2x1"]=export("ENV_Barricade_2x1",col)

# ---------------- Data pillar 1x1x3: ground-centre pivot ----------------
col=new_col("ENV_DataPillar_1x1x3")
box("Pillar base",(-0.5,-0.5,0.0),(0.5,0.5,0.2),"02 Cool graphite",col,0.015)
box("Pillar core",(-0.42,-0.42,0.2),(0.42,0.42,2.8),"07 Gunmetal",col,0.01)
box("Pillar crown",(-0.49,-0.49,2.8),(0.49,0.49,3.0),"02 Cool graphite",col,0.015)
for i,(sx,sy) in enumerate(((-1,-1),(1,-1),(1,1),(-1,1))):
    x0,x1=sorted((sx*0.40,sx*0.48)); y0,y1=sorted((sy*0.40,sy*0.48))
    box(f"Corner rail {i+1}",(x0,y0,0.2),(x1,y1,2.8),"03 Satin steel",col,0.006)
# one data window + one accent strip per face; cyan on the Y faces, purple on the X faces
for tag,axis,sgn,accent in (("front","Y",-1,"04 Muted cyan"),("back","Y",1,"04 Muted cyan"),
                            ("left","X",-1,"08 Muted purple"),("right","X",1,"08 Muted purple")):
    o0,o1=sorted((sgn*0.42,sgn*0.435)); a0,a1=sorted((sgn*0.42,sgn*0.43))
    if axis=="Y":
        box(f"Data window {tag}",(-0.26,o0,0.55),(0.22,o1,2.45),"06 Dark observation glass",col)
        box(f"Accent strip {tag}",(0.27,a0,0.55),(0.32,a1,2.45),accent,col)
    else:
        box(f"Data window {tag}",(o0,-0.22,0.55),(o1,0.26,2.45),"06 Dark observation glass",col)
        box(f"Accent strip {tag}",(a0,-0.32,0.55),(a1,-0.27,2.45),accent,col)
# crown light bands: cyan front/back, purple left/right, flush with the 1 m footprint
box("Crown band front",(-0.3,-0.5,2.86),(0.3,-0.49,2.92),"04 Muted cyan",col)
box("Crown band back",(-0.3,0.49,2.86),(0.3,0.5,2.92),"04 Muted cyan",col)
box("Crown band left",(-0.5,-0.3,2.86),(-0.49,0.3,2.92),"08 Muted purple",col)
box("Crown band right",(0.49,-0.3,2.86),(0.5,0.3,2.92),"08 Muted purple",col)
report["ENV_DataPillar_1x1x3"]=export("ENV_DataPillar_1x1x3",col)

# ---------------- Detail floor 2x2: same pivot/footprint as ENV_Floor_2x2 (SW top corner, X/Y 0..2, Z -0.18..0) ----------------
col=new_col("ENV_FloorDetail_2x2")
W0,W1,WZ=0.35,1.65,-0.10   # recessed service well, floor of the well at Z -0.10
box("Floor slab base",(0,0,-0.18),(2,2,WZ),"01 Warm grey concrete",col)
box("Floor slab south",(0,0,WZ),(2,W0,0),"01 Warm grey concrete",col)
box("Floor slab north",(0,W1,WZ),(2,2,0),"01 Warm grey concrete",col)
box("Floor slab west",(0,W0,WZ),(W0,W1,0),"01 Warm grey concrete",col)
box("Floor slab east",(W1,W0,WZ),(2,W1,0),"01 Warm grey concrete",col)
R=0.04; RT=-0.006   # steel rim ledge inside the well, top 6 mm below the walking surface
box("Well rim south",(W0,W0,WZ),(W1,W0+R,RT),"03 Satin steel",col)
box("Well rim north",(W0,W1-R,WZ),(W1,W1,RT),"03 Satin steel",col)
box("Well rim west",(W0,W0+R,WZ),(W0+R,W1-R,RT),"03 Satin steel",col)
box("Well rim east",(W1-R,W0+R,WZ),(W1,W1-R,RT),"03 Satin steel",col)
for i,(x,y) in enumerate(((W0,W0),(W1-0.12,W0),(W1-0.12,W1-R),(W0,W1-R))):
    box(f"Rim amber tab {i+1}",(x,y,RT-0.002),(x+0.12,y+R,RT+0.002),"05 Safety amber",col)
# cables lie on the well floor, running along Y
for i,(x,m) in enumerate(((0.78,"07 Gunmetal"),(0.95,"04 Muted cyan"),(1.12,"07 Gunmetal"))):
    cyl_y(f"Service cable {i+1}",x,WZ+0.022,0.022,W0+R,W1-R,m,col)
for s,x in (("west",0.6),("east",1.4)):
    box(f"Grate runner {s}",(x-0.02,W0+R,-0.055),(x+0.02,W1-R,-0.04),"07 Gunmetal",col)
n=12; pitch=(W1-W0-2*R)/n
for i in range(n):
    y=W0+R+pitch*(i+0.5)
    box(f"Grate bar {i+1:02d}",(W0+R,y-0.015,-0.04),(W1-R,y+0.015,-0.012),"02 Cool graphite",col)
report["ENV_FloorDetail_2x2"]=export("ENV_FloorDetail_2x2",col)
print("JSON>"+json.dumps(report))
