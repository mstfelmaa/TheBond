# TheBond zone props: hero containment capsule (rebuilt in place, same FBX name), laser gate, buff terminal, ceiling light bar.
# AI-assisted procedural build, Blender 5.3 headless. Original primitives only, no external assets. Every mesh gets UVs.
# Usage: blender -b --factory-startup --python build_zone_props.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, math, os, sys, json
from mathutils import Vector, Matrix
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
MATS = {  # viewport stand-ins; Unity materials of the same name replace these via externalObjects remap
 "01 Warm grey concrete":((0.34,0.38,0.40),0.0,0.67), "02 Cool graphite":((0.13,0.18,0.21),0.25,0.67),
 "03 Satin steel":((0.62,0.66,0.70),0.8,0.3), "04 Muted cyan":((0.12,0.48,0.53),0.0,0.67),
 "05 Safety amber":((0.74,0.37,0.09),0.0,0.67), "07 Gunmetal":((0.09,0.11,0.13),0.6,0.55),
 "14 Cryo glass":((0.5,0.85,0.95),0.1,0.05), "15 Suspended body":((0.62,0.70,0.74),0.0,0.6),
 "16 Barrier energy red":((1.0,0.22,0.06),0.0,0.4), "17 Light diffuser white":((0.95,0.95,0.92),0.0,0.4),
 "18 Holo terminal screen":((0.6,0.9,1.0),0.0,0.3),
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
# ---- bmesh primitives (each returns a new BMesh in final world position) ----
def b_box(mn, mx):
    bm=bmesh.new(); bmesh.ops.create_cube(bm,size=1.0)
    bmesh.ops.scale(bm,vec=Vector(mx)-Vector(mn),verts=bm.verts); bmesh.ops.translate(bm,vec=(Vector(mx)+Vector(mn))/2,verts=bm.verts); return bm
def b_cyl(cx, cy, r, z0, z1, seg=16, r2=None, cap=True):
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=cap,segments=seg,radius1=r,radius2=r if r2 is None else r2,depth=z1-z0)
    bmesh.ops.translate(bm,vec=(cx,cy,(z0+z1)/2),verts=bm.verts); return bm
def b_between(p0, p1, r0, r1=None, seg=8):
    p0,p1=Vector(p0),Vector(p1); d=p1-p0
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r0,radius2=r0 if r1 is None else r1,depth=d.length)
    q=Vector((0,0,1)).rotation_difference(d.normalized())
    bmesh.ops.transform(bm,matrix=Matrix.Translation((p0+p1)/2)@q.to_matrix().to_4x4(),verts=bm.verts); return bm
def b_hull(pts):
    bm=bmesh.new(); vs=[bm.verts.new(p) for p in pts]; res=bmesh.ops.convex_hull(bm,input=vs)
    bmesh.ops.delete(bm,geom=list({g for g in res["geom_interior"]+res["geom_unused"] if isinstance(g,bmesh.types.BMVert)}),context="VERTS"); return bm
def b_sphere(c, rad, u=10, v=7):
    bm=bmesh.new(); bmesh.ops.create_uvsphere(bm,u_segments=u,v_segments=v,radius=1.0)
    bmesh.ops.scale(bm,vec=rad,verts=bm.verts); bmesh.ops.translate(bm,vec=c,verts=bm.verts); return bm
def b_path(pts, r, seg=8):
    out=[b_between(pts[i],pts[i+1],r,r,seg) for i in range(len(pts)-1)]
    out+= [b_sphere(p,(r,r,r),seg,5) for p in pts[1:-1]]; return merge(out)
def merge(bms):
    me=bpy.data.meshes.new("tmp"); acc=bmesh.new()
    for b in bms: b.to_mesh(me); acc.from_mesh(me); b.free()
    bpy.data.meshes.remove(me); return acc
def obj(name, bm, material, col, tile=1.0, uv01=None):
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.normal_update()
    if uv01 is None: box_uv(bm,tile)
    else:
        uv=bm.loops.layers.uv.verify(); (x0,x1),(z0,z1)=uv01
        for f in bm.faces:
            for l in f.loops: l[uv].uv=((l.vert.co.x-x0)/(x1-x0),(l.vert.co.z-z0)/(z1-z0))
    me=bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new(name,me); col.objects.link(o); me.materials.append(mat(material)); return o
def export(name, col):
    bpy.ops.object.select_all(action='DESELECT')
    for o in col.objects: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(fbx_dir,name+".fbx"),use_selection=True,object_types={'MESH'},
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,
        use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=False,add_leaf_bones=False,bake_anim=False,
        embed_textures=False,use_custom_props=False)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(blend_dir,name+".blend"),compress=False)
    ws=[o.matrix_world@v.co for o in col.objects for v in o.data.vertices]
    return {"objects":sorted(o.name for o in col.objects) if len(col.objects)<6 else len(col.objects),
            "tris":sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in col.objects),
            "min":[round(min(w[i] for w in ws),4) for i in range(3)],"max":[round(max(w[i] for w in ws),4) for i in range(3)]}
def new_col(name):
    reset(); c=bpy.data.collections.new(name); bpy.context.scene.collection.children.link(c); return c
report={}

# ======== ENV_ContainmentCapsule (hero, in place): vertical cryo chamber, ground-centre pivot, front = -Y ========
col=new_col("ENV_ContainmentCapsule")
TT=2.95   # glass top ~0.6 m above the head so the whole body reads through the glass from the 45 degree camera
obj("Plinth base",b_cyl(0,0,0.825,0,0.18,8),"02 Cool graphite",col)
obj("Plinth hazard ring",b_cyl(0,0,0.83,0.12,0.15,8),"05 Safety amber",col)
obj("Plinth upper tier",b_cyl(0,0,0.72,0.18,0.34,8),"07 Gunmetal",col)
obj("Lower housing",b_cyl(0,0,0.63,0.34,0.56,16),"07 Gunmetal",col)
obj("Lower light ring",b_cyl(0,0,0.64,0.47,0.5,16),"04 Muted cyan",col)
obj("Cryo tube glass",b_cyl(0,0,0.55,0.56,TT,20,cap=False),"14 Cryo glass",col)
obj("Upper housing",b_cyl(0,0,0.63,TT,TT+0.2,16),"07 Gunmetal",col)
obj("Upper light ring",b_cyl(0,0,0.64,TT+0.06,TT+0.09,16),"04 Muted cyan",col)
obj("Crown dome",b_cyl(0,0,0.63,TT+0.2,TT+0.38,16,r2=0.32),"02 Cool graphite",col)
obj("Conduit hub",b_cyl(0,0,0.14,TT+0.38,TT+0.48,8),"03 Satin steel",col)
struts=[]
for k in range(4):
    a=math.radians(45+90*k); c=Vector((math.cos(a),math.sin(a),0))*0.585
    struts.append(b_box((c.x-0.025,c.y-0.025,0.56),(c.x+0.025,c.y+0.025,TT)))
obj("Tube struts",merge(struts),"03 Satin steel",col)
cond,cables=[],[]
for s,tag in ((-1,"L"),(1,"R")):
    obj(f"Life support column {tag}",b_box((min(s*0.94,s*1.2),-0.22,0),(max(s*0.94,s*1.2),0.22,TT-0.2)),"07 Gunmetal",col)
    obj(f"Column cap {tag}",b_box((min(s*0.92,s*1.2),-0.24,TT-0.2),(max(s*0.92,s*1.2),0.24,TT-0.1)),"02 Cool graphite",col)
    obj(f"Column base link {tag}",b_box((min(s*0.7,s*0.94),-0.12,0),(max(s*0.7,s*0.94),0.12,0.22)),"02 Cool graphite",col)
    obj(f"Coolant tube {tag}",b_cyl(s*1.07,-0.25,0.055,0.25,TT-0.45,10),"04 Muted cyan",col)
    obj(f"Column status {tag}",b_box((min(s*0.97,s*1.17),-0.23,TT-0.38),(max(s*0.97,s*1.17),-0.22,TT-0.31)),"05 Safety amber",col)
    cond.append(b_path([(s*1.07,0,TT-0.1),(s*0.98,0,TT+0.22),(s*0.55,0,TT+0.42),(s*0.14,0,TT+0.44)],0.045))
    cond.append(b_path([(s*1.07,-0.25,TT-0.45),(s*1.07,-0.25,TT-0.2)],0.055))
    cables.append(b_path([(s*0.25,0.6,TT+0.12),(s*0.36,0.72,1.8),(s*0.45,0.75,0.6),(s*0.5,0.7,0.2)],0.035))
obj("Life support conduits",merge(cond),"04 Muted cyan",col)
obj("Power cables",merge(cables),"02 Cool graphite",col)
# suspended male body silhouette (stylised, 1.7 m: feet at 0.66 m, head top at 2.36 m; glass top at 2.95 m), facing -Y, head slightly bowed
z0,H=0.66,1.7; Z=lambda f: z0+H*f
def ring(w,d,z,yo=0.0,n=8): return [(w*math.cos(2*math.pi*i/n), yo+d*math.sin(2*math.pi*i/n), z) for i in range(n)]
parts=[b_sphere((0,-0.025,Z(0.94)),(0.085,0.1,0.11)),
       b_between((0,-0.01,Z(0.855)),(0,-0.02,Z(0.9)),0.045,0.042),
       b_hull(ring(0.2,0.075,Z(0.82))+ring(0.17,0.105,Z(0.74))+ring(0.12,0.08,Z(0.6))+ring(0.155,0.09,Z(0.52)))]
for s in (-1,1):
    sh,el,wr,ft=(s*0.2,0,Z(0.8)),(s*0.29,0.02,Z(0.63)),(s*0.34,0,Z(0.48)),(s*0.36,0,Z(0.42))
    parts+= [b_sphere(sh,(0.06,)*3,8,5),b_between(sh,el,0.052,0.042),b_between(el,wr,0.042,0.032),b_between(wr,ft,0.032,0.02),b_sphere(el,(0.042,)*3,8,5)]
    hp,kn,an,to=(s*0.095,0,Z(0.5)),(s*0.11,-0.02,Z(0.27)),(s*0.115,0,Z(0.045)),(s*0.115,-0.07,Z(0.0)+0.025)
    parts+= [b_between(hp,kn,0.078,0.055),b_between(kn,an,0.052,0.035),b_between(an,to,0.035,0.024),b_sphere(kn,(0.054,)*3,8,5)]
obj("Suspended body",merge(parts),"15 Suspended body",col)
neural=[b_path([(0,0.12,TT),(0,0.11,TT-0.15),(0,0.07,Z(0.95))],0.012,6),
        b_path([(0.1,0.2,TT),(0.06,0.14,TT-0.3),(0.02,0.1,Z(0.82))],0.01,6),
        b_path([(-0.1,0.2,TT),(-0.06,0.14,TT-0.3),(-0.02,0.1,Z(0.82))],0.01,6)]
obj("Neural link cables",merge(neural),"04 Muted cyan",col)
report["ENV_ContainmentCapsule"]=export("ENV_ContainmentCapsule",col)

# ======== ENV_LaserGate_12x4: ground-centre pivot, span along X, corridor axis Y ========
col=new_col("ENV_LaserGate_12x4")
for s,tag in ((-1,"L"),(1,"R")):
    obj(f"Pylon {tag}",b_box((min(s*5.1,s*6.0),-0.6,0),(max(s*5.1,s*6.0),0.6,3.4)),"01 Warm grey concrete",col,2.0)
    obj(f"Pylon armour {tag}",b_box((min(s*5.0,s*5.1),-0.45,0.1),(max(s*5.0,s*5.1),0.45,3.3)),"07 Gunmetal",col)
    obj(f"Emitter rail {tag}",b_box((min(s*4.95,s*5.0),-0.12,0.2),(max(s*4.95,s*5.0),0.12,2.7)),"02 Cool graphite",col)
    obj(f"Emitter base {tag}",b_box((min(s*4.7,s*5.0),-0.3,0),(max(s*4.7,s*5.0),0.3,0.25)),"02 Cool graphite",col)
    obj(f"Pylon hazard {tag}",b_box((min(s*5.1,s*6.0),-0.6,3.0),(max(s*5.1,s*6.0),0.6,3.08)),"05 Safety amber",col)
    obj(f"Warning light {tag}",b_box((s*4.5-0.15,-0.6,3.6),(s*4.5+0.15,-0.59,3.8)),"05 Safety amber",col)
obj("Header beam",b_box((-6,-0.55,3.4),(6,0.55,4.0)),"01 Warm grey concrete",col,2.0)
obj("Header fascia",b_box((-5.1,-0.59,3.5),(5.1,-0.55,3.9)),"07 Gunmetal",col)
obj("Header hazard stripe",b_box((-5.0,-0.6,3.42),(5.0,-0.59,3.48)),"05 Safety amber",col)
nodes=[b_box((s*4.94-0.04*(s>0),-0.06,z-0.05),(s*4.94+0.04*(s<0),0.06,z+0.05)) for s in (-1,1) for z in (0.35,0.8,1.25,1.7,2.15,2.6)]
obj("Emitter nodes",merge(nodes),"05 Safety amber",col)
beams=[b_box((-4.95,-0.025,z-0.025),(4.95,0.025,z+0.025)) for z in (0.35,0.8,1.25,1.7,2.15,2.6)]
obj("BarrierBeams",merge(beams),"16 Barrier energy red",col)   # toggle this child to drop the barrier
report["ENV_LaserGate_12x4"]=export("ENV_LaserGate_12x4",col)

# ======== ENV_BuffTerminal_1x2: ground-centre pivot, user side = -Y ========
col=new_col("ENV_BuffTerminal_1x2")
obj("Terminal plinth",b_hull([(sx*0.5,sy*0.5,0) for sx in (-1,1) for sy in (-1,1)]+[(sx*0.45,sy*0.45,0.12) for sx in (-1,1) for sy in (-1,1)]),"02 Cool graphite",col)
rl=[b_box((-0.42,-0.42,0.12),(0.42,-0.38,0.13)),b_box((-0.42,0.38,0.12),(0.42,0.42,0.13)),
    b_box((-0.42,-0.38,0.12),(-0.38,0.38,0.13)),b_box((0.38,-0.38,0.12),(0.42,0.38,0.13))]
obj("Floor ring light",merge(rl),"04 Muted cyan",col)
obj("Pedestal",b_hull([(sx*0.25,sy*0.2,0.12) for sx in (-1,1) for sy in (-1,1)]+[(sx*0.18,sy*0.15,1.0) for sx in (-1,1) for sy in (-1,1)]),"03 Satin steel",col)
obj("Pedestal spine light",b_hull([(x,y,z) for x in (-0.03,0.03) for (y,z) in ((-0.206,0.2),(-0.196,0.2),(-0.156,0.95),(-0.146,0.95))]),"04 Muted cyan",col)
obj("Console deck",b_hull([(x,y,z) for x in (-0.42,0.42) for (y,z) in ((-0.36,1.0),(-0.36,1.04),(0.1,1.14),(0.1,1.18))]),"02 Cool graphite",col)
obj("Deck edge light",b_hull([(x,y,z) for x in (-0.4,0.4) for (y,z) in ((-0.365,1.005),(-0.365,1.035),(-0.355,1.005),(-0.355,1.035))]),"04 Muted cyan",col)
obj("Screen backlight",b_box((-0.46,0.14,1.16),(0.46,0.17,2.1)),"04 Muted cyan",col)
fr=[b_box((-0.44,0.08,1.18),(-0.4,0.14,2.06)),b_box((0.4,0.08,1.18),(0.44,0.14,2.06)),
    b_box((-0.4,0.08,1.18),(0.4,0.14,1.22)),b_box((-0.4,0.08,2.02),(0.4,0.14,2.06))]
obj("Screen frame",merge(fr),"03 Satin steel",col)
q=bmesh.new(); vs=[q.verts.new(p) for p in ((-0.4,0.1,1.22),(0.4,0.1,1.22),(0.4,0.1,2.02),(-0.4,0.1,2.02))]; q.faces.new(vs)
obj("HoloScreen",q,"18 Holo terminal screen",col,uv01=((-0.4,0.4),(1.22,2.02)))
report["ENV_BuffTerminal_1x2"]=export("ENV_BuffTerminal_1x2",col)

# ======== ENV_CeilingLightBar_6x1: underside-centre pivot (Z 0 = diffuser face), length along X ========
col=new_col("ENV_CeilingLightBar_6x1")
for s,tag in ((-1,"S"),(1,"N")):
    obj(f"Side rail {tag}",b_box((-3,min(s*0.42,s*0.5),0),(3,max(s*0.42,s*0.5),0.24)),"07 Gunmetal",col)
    obj(f"End cap {'W' if s<0 else 'E'}",b_box((min(s*2.92,s*3.0),-0.42,0),(max(s*2.92,s*3.0),0.42,0.24)),"07 Gunmetal",col)
    obj(f"Edge glow {tag}",b_box((-2.9,min(s*0.43,s*0.49),0.24),(2.9,max(s*0.43,s*0.49),0.26)),"17 Light diffuser white",col)
obj("Top housing",b_box((-2.92,-0.42,0.16),(2.92,0.42,0.3)),"02 Cool graphite",col)
obj("Diffuser panel",b_box((-2.92,-0.42,0.0),(2.92,0.42,0.04)),"17 Light diffuser white",col)
obj("Hanger rods",merge([b_cyl(x,0,0.02,0.3,1.16,8) for x in (-2.4,2.4)]),"03 Satin steel",col)
obj("Ceiling plates",merge([b_box((x-0.1,-0.1,1.16),(x+0.1,0.1,1.2)) for x in (-2.4,2.4)]),"07 Gunmetal",col)
report["ENV_CeilingLightBar_6x1"]=export("ENV_CeilingLightBar_6x1",col)
print("JSON>"+json.dumps(report))
