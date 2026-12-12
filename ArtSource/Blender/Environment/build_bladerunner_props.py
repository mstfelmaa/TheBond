# TheBond "wet megacity" corridor and backdrop kit: window wall, glass parapet, two city towers,
# holo billboard and overhead bridge. AI-assisted procedural build, Blender 5.3 headless.
# Original primitives only, no external assets. Every mesh gets UVs (world box projection, or a 0-1 face map for the billboard screen).
# Usage: blender -b --factory-startup --python build_bladerunner_props.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, math, os, sys, json
from mathutils import Vector, Matrix
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
MATS = {  # name: (viewport colour, metallic, roughness); Unity materials of the same name replace these via remap
 "01 Warm grey concrete":((0.34,0.38,0.40),0.0,0.67), "02 Cool graphite":((0.13,0.18,0.21),0.25,0.67),
 "03 Satin steel":((0.37,0.45,0.48),0.55,0.67), "04 Muted cyan":((0.12,0.48,0.53),0.0,0.67),
 "05 Safety amber":((0.74,0.37,0.09),0.0,0.67), "07 Gunmetal":((0.09,0.11,0.13),0.6,0.55),
 "09 Neon magenta":((0.75,0.08,0.55),0.0,0.5), "10 Tinted window glass":((0.05,0.12,0.15),0.2,0.05),
 "11 Tower windows amber":((0.8,0.45,0.15),0.0,0.4), "12 Tower windows teal":((0.1,0.55,0.6),0.0,0.4),
 "13 Holo billboard":((0.8,0.3,0.7),0.0,0.3),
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
def finish(name, bm, material, col, tile=1.0, bevel=0.0):
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.normal_update()
    if tile: box_uv(bm, tile)
    me=bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new(name,me); col.objects.link(o); me.materials.append(mat(material))
    if bevel>0:
        bv=o.modifiers.new("Bevel","BEVEL"); bv.width=bevel; bv.segments=1; bv.limit_method='ANGLE'
        o.modifiers.new("WeightedNormal","WEIGHTED_NORMAL")
    return o
def box(name, mn, mx, material, col, tile=1.0, bevel=0.0):
    bm=bmesh.new(); bmesh.ops.create_cube(bm,size=1.0)
    size=Vector(mx)-Vector(mn); ctr=(Vector(mx)+Vector(mn))/2
    bmesh.ops.scale(bm,vec=size,verts=bm.verts); bmesh.ops.translate(bm,vec=ctr,verts=bm.verts)
    return finish(name,bm,material,col,tile,bevel)
def hull(name, pts, material, col, tile=1.0):
    bm=bmesh.new(); vs=[bm.verts.new(p) for p in pts]
    res=bmesh.ops.convex_hull(bm,input=vs)
    bmesh.ops.delete(bm,geom=[g for g in res["geom_interior"]+res["geom_unused"] if isinstance(g,bmesh.types.BMVert)],context='VERTS')
    return finish(name,bm,material,col,tile)
def export(name, col):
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
    ws=[o.matrix_world@v.co for o in col.objects for v in o.data.vertices]
    return {"objects":len(col.objects),"tris":sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in col.objects),
            "uv":all(o.data.uv_layers for o in col.objects),
            "min":[round(min(w[i] for w in ws),4) for i in range(3)],"max":[round(max(w[i] for w in ws),4) for i in range(3)]}
def new_col(name):
    reset(); c=bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c); return c
report={}

# ---- Window wall 4x4: wall-kit pivot (lower-left end, interior face at Y 0, exterior toward +Y) ----
col=new_col("ENV_WindowWall_4x4")
box("Sill plinth",(0,0.012,0),(4,0.5,0.35),"01 Warm grey concrete",col,2.0,0.01)
box("Head beam",(0,0,3.55),(4,0.5,4.0),"01 Warm grey concrete",col,2.0,0.01)
box("End fin left",(0,0,0.35),(0.16,0.5,3.55),"01 Warm grey concrete",col,2.0)
box("End fin right",(3.84,0,0.35),(4,0.5,3.55),"01 Warm grey concrete",col,2.0)
for i,x in enumerate((1.33,2.67)):
    box(f"Mullion {i+1}",(x-0.06,0.08,0.35),(x+0.06,0.42,3.55),"07 Gunmetal",col)
box("Transom",(0.16,0.12,2.55),(3.84,0.38,2.65),"07 Gunmetal",col)
box("Window glass",(0.16,0.24,0.35),(3.84,0.26,3.55),"10 Tinted window glass",col)
box("Sill light strip",(0.16,0.0,0.27),(3.84,0.012,0.31),"04 Muted cyan",col)
report["ENV_WindowWall_4x4"]=export("ENV_WindowWall_4x4",col)

# ---- Glass parapet 2x0.9: wall-kit pivot (lower-left end, walkway face at Y 0) ----
col=new_col("ENV_GlassParapet_2x1")
box("Parapet curb",(0,0.008,0),(2,0.12,0.1),"07 Gunmetal",col)
box("Parapet glass",(0.05,0.05,0.1),(1.95,0.07,0.86),"10 Tinted window glass",col)
for s,x0,x1 in (("left",0,0.05),("right",1.95,2.0)):
    box(f"Parapet post {s}",(x0,0.02,0.1),(x1,0.1,0.86),"03 Satin steel",col)
box("Parapet handrail",(0,0,0.86),(2,0.12,0.9),"03 Satin steel",col)
box("Curb neon strip",(0.02,0.0,0.04),(1.98,0.008,0.06),"09 Neon magenta",col)
report["ENV_GlassParapet_2x1"]=export("ENV_GlassParapet_2x1",col)

# ---- City tower A 14x14x32: slanted brutalist monolith with structural fins, ground-centre pivot ----
col=new_col("ENV_CityTower_A")
B,T,Z=6.6,2.2,30.0   # body half-width at base / top, body height
hull("Tower A body",[(sx*B,sy*B,0) for sx in (-1,1) for sy in (-1,1)]+[(sx*T,sy*T,Z) for sx in (-1,1) for sy in (-1,1)],"01 Warm grey concrete",col,4.0)
def on_face(t, z, out=0.0):  # point on the -Y face at lateral fraction t (-1..1) and height z, pushed out by `out`
    k=z/Z; half=B+(T-B)*k; return Vector((t*half, -(half+out), z))
fin_id=0
for face in range(4):
    R=Matrix.Rotation(math.radians(90*face),3,'Z')
    for t in (-0.62,0.0,0.62):
        fin_id+=1; pts=[]
        for z,o in ((0,0.4),(Z*0.97,0.25)):
            for dt in (-0.05,0.05):
                for oo in (-0.2,o):
                    p=on_face(t,z,oo); p.x+=dt*(B if z==0 else T); pts.append(R@p)
        hull(f"Structural fin {fin_id:02d}",pts,"02 Cool graphite",col,4.0)
    for j,z in enumerate((7.5,15.0,22.5)):
        pts=[R@on_face(t,zz,oo) for t in (-0.9,0.9) for zz in (z,z+0.6) for oo in (-0.1,0.04)]
        hull(f"Amber slit {face+1}{j+1}",pts,"11 Tower windows amber",col,4.0)
box("Crown block",(-1.6,-1.6,Z-0.5),(1.6,1.6,31.2),"02 Cool graphite",col,4.0)
box("Crown beacon",(-0.25,-0.25,31.2),(0.25,0.25,32.0),"05 Safety amber",col,1.0)
for s,(x,y) in enumerate(((-7,-7),(7,-7),(7,7),(-7,7))):   # buttress footings define the 14 x 14 m footprint
    sx,sy=(1 if x>0 else -1),(1 if y>0 else -1)
    box(f"Footing {s+1}",(min(x,x-sx*1.6),min(y,y-sy*1.6),0),(max(x,x-sx*1.6),max(y,y-sy*1.6),1.2),"02 Cool graphite",col,4.0)
report["ENV_CityTower_A"]=export("ENV_CityTower_A",col)

# ---- City tower B 10x10x38: corporate skyscraper, recessed window-grid bands, ground-centre pivot ----
col=new_col("ENV_CityTower_B")
box("Tower B window core",(-4.3,-4.3,0),(4.3,4.3,35.6),"12 Tower windows teal",col,8.0)
for i,z in enumerate([0.0]+[3.0*k+2.2 for k in range(1,12)]):
    h=2.2 if i==0 else 0.8
    box(f"Spandrel band {i+1:02d}",(-4.55,-4.55,z),(4.55,4.55,min(z+h,35.6)),"02 Cool graphite",col,4.0)
for s,(sx,sy) in enumerate(((-1,-1),(1,-1),(1,1),(-1,1))):
    box(f"Corner pier {s+1}",(min(sx*4.4,sx*5.0),min(sy*4.4,sy*5.0),0),(max(sx*4.4,sx*5.0),max(sy*4.4,sy*5.0),36.0),"07 Gunmetal",col,4.0)
    box(f"Pier cyan edge {s+1}",(min(sx*5.0,sx*5.0-sx*0.06),min(sy*4.4,sy*4.46),2.2),(max(sx*5.0,sx*5.0-sx*0.06),max(sy*4.4,sy*4.46),35.6),"04 Muted cyan",col,4.0)
box("Roof slab",(-4.6,-4.6,35.6),(4.6,4.6,36.0),"02 Cool graphite",col,4.0)
box("Crown setback",(-2.8,-2.8,36.0),(2.8,2.8,37.2),"07 Gunmetal",col,4.0)
box("Crown teal band",(-2.85,-2.85,36.5),(2.85,2.85,36.7),"12 Tower windows teal",col,4.0)
box("Antenna mast",(-0.12,-0.12,37.2),(0.12,0.12,38.0),"03 Satin steel",col)
report["ENV_CityTower_B"]=export("ENV_CityTower_B",col)

# ---- Holo billboard 4x2: bottom-centre pivot, screen faces -Y, screen UV 0-1 across the full face ----
col=new_col("ENV_HoloBillboard_4x2")
box("Billboard housing",(-2,0.0,0),(2,0.18,2),"02 Cool graphite",col)
for s,(mn,mx) in {"top":((-2,-0.06,1.9),(2,0.0,2)),"bottom":((-2,-0.06,0),(2,0.0,0.1)),
                  "left":((-2,-0.06,0.1),(-1.9,0.0,1.9)),"right":((1.9,-0.06,0.1),(2,0.0,1.9))}.items():
    box(f"Frame {s}",mn,mx,"07 Gunmetal",col)
box("Frame neon top",(-1.9,-0.065,1.88),(1.9,-0.06,1.9),"09 Neon magenta",col)
box("Frame neon bottom",(-1.9,-0.065,0.1),(1.9,-0.06,0.12),"04 Muted cyan",col)
bm=bmesh.new(); vs=[bm.verts.new(p) for p in ((-1.9,-0.02,0.1),(1.9,-0.02,0.1),(1.9,-0.02,1.9),(-1.9,-0.02,1.9))]
f=bm.faces.new(vs); uv=bm.loops.layers.uv.verify()
for l,(u,v) in zip(f.loops,((0,0),(1,0),(1,1),(0,1))): l[uv].uv=(u,v)
f.normal_update()
if f.normal.y>0: f.normal_flip()
me=bpy.data.meshes.new("Billboard screen"); bm.to_mesh(me); bm.free()
o=bpy.data.objects.new("Billboard screen",me); col.objects.link(o); me.materials.append(mat("13 Holo billboard"))
report["ENV_HoloBillboard_4x2"]=export("ENV_HoloBillboard_4x2",col)

# ---- Overhead bridge 6x2: span along X, underside-centre pivot (Z 0 = lowest point) ----
col=new_col("ENV_OverheadBridge_6x2")
for s,sy in (("south",-1),("north",1)):
    y0,y1=sorted((sy*0.78,sy*1.0)); yw0,yw1=sorted((sy*0.86,sy*0.92))
    box(f"Girder {s} bottom flange",(-3,y0,0.0),(3,y1,0.08),"07 Gunmetal",col)
    box(f"Girder {s} web",(-3,yw0,0.08),(3,yw1,0.82),"07 Gunmetal",col)
    box(f"Girder {s} top flange",(-3,y0,0.82),(3,y1,0.9),"07 Gunmetal",col)
    for i,x in enumerate((-2.25,-0.75,0.75,2.25)):
        box(f"Girder {s} stiffener {i+1}",(x-0.04,y0,0.08),(x+0.04,y1,0.82),"03 Satin steel",col)
    yl0,yl1=sorted((sy*1.0,sy*0.995))
    box(f"Girder {s} neon line",(-2.9,yl0,0.42),(2.9,yl1,0.46),"09 Neon magenta" if sy<0 else "04 Muted cyan",col)
    for i,x in enumerate((-2.9,-1.45,0.0,1.45,2.9)):
        box(f"Rail post {s} {i+1}",(x-0.03,sy*0.9-0.03,0.9),(x+0.03,sy*0.9+0.03,1.2),"03 Satin steel",col)
    box(f"Hand rail {s}",(-3,sy*0.9-0.04,1.16),(3,sy*0.9+0.04,1.2),"03 Satin steel",col)
box("Bridge deck",(-3,-0.78,0.62),(3,0.78,0.72),"01 Warm grey concrete",col,2.0)
for i,x in enumerate((-2.5,-1.25,0.0,1.25,2.5)):
    box(f"Cross beam {i+1}",(x-0.08,-0.86,0.42),(x+0.08,0.86,0.62),"07 Gunmetal",col)
box("Deck underside amber light",(-2.6,-0.05,0.40),(2.6,0.05,0.42),"05 Safety amber",col)
report["ENV_OverheadBridge_6x2"]=export("ENV_OverheadBridge_6x2",col)
print("JSON>"+json.dumps(report))
