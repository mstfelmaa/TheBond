# TheBond environment props: computer terminal and human containment capsule.
# AI-assisted procedural build, Blender 5.3 headless. Original primitives only, no external assets/textures.
# Usage: blender -b --factory-startup --python build_terminal_capsule.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, math, os, sys, json
from mathutils import Vector, Matrix
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
MATS = {  # same palette as Facility_Kit.blend
 "01 Warm grey concrete":((0.34,0.38,0.40),0.0,0.67),
 "02 Cool graphite":((0.13,0.18,0.21),0.25,0.67),
 "03 Satin steel":((0.37,0.45,0.48),0.55,0.67),
 "04 Muted cyan":((0.12,0.48,0.53),0.0,0.67),
 "05 Safety amber":((0.74,0.37,0.09),0.0,0.67),
 "06 Dark observation glass":((0.055,0.13,0.16),0.35,0.3),
 "07 Gunmetal":((0.09,0.11,0.13),0.6,0.55),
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
def box(name, mn, mx, material, col, bevel=0.0, rot=None, pivot=None):
    bm=bmesh.new(); bmesh.ops.create_cube(bm,size=1.0)
    size=Vector(mx)-Vector(mn); ctr=(Vector(mx)+Vector(mn))/2
    bmesh.ops.scale(bm,vec=size,verts=bm.verts); bmesh.ops.translate(bm,vec=ctr,verts=bm.verts)
    if rot is not None:  # rotate about X axis (deg) around pivot
        p=Vector(pivot); M=Matrix.Translation(p)@Matrix.Rotation(math.radians(rot),4,'X')@Matrix.Translation(-p)
        bmesh.ops.transform(bm,matrix=M,verts=bm.verts)
    return finish(name,bm,material,col,bevel)
def prism_x(name, profile_yz, x0, x1, material, col, bevel=0.0):
    """Extrude a closed YZ profile along X from x0 to x1."""
    bm=bmesh.new()
    a=[bm.verts.new((x0,y,z)) for y,z in profile_yz]; b=[bm.verts.new((x1,y,z)) for y,z in profile_yz]
    n=len(a); bm.faces.new(list(reversed(a))); bm.faces.new(b)
    for i in range(n): bm.faces.new((a[i],a[(i+1)%n],b[(i+1)%n],b[i]))
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    return finish(name,bm,material,col,bevel)
def cyl_z(name, cx, cy, r, z0, z1, material, col, seg=12, bevel=0.0):
    bm=bmesh.new(); bmesh.ops.create_cone(bm,cap_ends=True,segments=seg,radius1=r,radius2=r,depth=z1-z0)
    bmesh.ops.translate(bm,vec=(cx,cy,(z0+z1)/2),verts=bm.verts)
    return finish(name,bm,material,col,bevel)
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
report={}
# ---------------- Terminal: ground-centre pivot, operator stands on -Y (front) ----------------
reset(); col=bpy.data.collections.new("ENV_Terminal"); bpy.context.scene.collection.children.link(col)
box("Terminal plinth",(-0.36,-0.26,0.0),(0.36,0.26,0.08),"02 Cool graphite",col,0.01)
box("Terminal pedestal",(-0.2,-0.12,0.08),(0.2,0.2,0.86),"07 Gunmetal",col,0.012)
box("Pedestal cyan strip",(-0.12,-0.13,0.2),(0.12,-0.12,0.23),"04 Muted cyan",col)
# angled control deck, tilted 18 degrees toward the operator
box("Control deck",(-0.4,-0.3,0.86),(0.4,0.16,0.93),"02 Cool graphite",col,0.012,rot=-18,pivot=(0,0.16,0.9))
box("Deck keypad",(-0.28,-0.24,0.93),(0.2,-0.02,0.945),"03 Satin steel",col,0.004,rot=-18,pivot=(0,0.16,0.9))
box("Deck amber key",(0.24,-0.2,0.93),(0.32,-0.12,0.945),"05 Safety amber",col,rot=-18,pivot=(0,0.16,0.9))
# monitor housing on a short neck, leaning back 12 degrees (top toward +Y)
box("Monitor neck",(-0.06,0.12,0.9),(0.06,0.2,1.12),"07 Gunmetal",col,0.008)
box("Monitor housing",(-0.4,0.12,1.08),(0.4,0.22,1.58),"02 Cool graphite",col,0.012,rot=-12,pivot=(0,0.17,1.08))
box("Monitor screen",(-0.35,0.11,1.13),(0.35,0.12,1.53),"04 Muted cyan",col,rot=-12,pivot=(0,0.17,1.08))
box("Monitor amber tab",(-0.36,0.225,1.5),(-0.24,0.235,1.54),"05 Safety amber",col,rot=-12,pivot=(0,0.17,1.08))
report["ENV_Terminal"]=export("ENV_Terminal",col)
# ---------------- Containment capsule: ground-centre pivot, length along X, head end +X ----------------
reset(); col=bpy.data.collections.new("ENV_ContainmentCapsule"); bpy.context.scene.collection.children.link(col)
box("Capsule plinth",(-1.2,-0.58,0.0),(1.2,0.58,0.12),"02 Cool graphite",col,0.015)
box("Capsule tub",(-1.08,-0.46,0.12),(1.0,0.46,0.68),"07 Gunmetal",col,0.02)
box("Bed tray",(-1.0,-0.34,0.68),(0.92,0.34,0.72),"02 Cool graphite",col,0.006)
for s,y in (("left",-0.465),("right",0.465)):
    box(f"Side cyan strip {s}",(-0.95,y-0.006,0.56),(0.88,y+0.006,0.59),"04 Muted cyan",col)
# glass canopy: half-octagon arch over the bed, along X
R=0.40; seg=6; prof=[(R*math.cos(math.pi*i/seg), 0.68+R*0.95*math.sin(math.pi*i/seg)) for i in range(seg+1)]
inner=[(y*0.93,0.68+(z-0.68)*0.93) for y,z in reversed(prof)]
prism_x("Glass canopy",prof+inner,-1.02,0.94,"06 Dark observation glass",col)
for s,x0,x1 in (("foot",-1.06,-1.0),("head",0.92,0.98)):
    prism_x(f"Canopy rib {s}",[(y*1.04,0.68+(z-0.68)*1.04) for y,z in prof]+[(y*0.9,0.68+(z-0.68)*0.9) for y,z in reversed(prof)],x0,x1,"03 Satin steel",col)
box("Head unit",(0.98,-0.5,0.12),(1.2,0.5,1.18),"07 Gunmetal",col,0.02)
box("Head unit cap",(0.96,-0.52,1.18),(1.2,0.52,1.24),"02 Cool graphite",col,0.01)
box("Head top cyan panel",(1.02,-0.3,1.24),(1.16,0.3,1.25),"04 Muted cyan",col)
box("Head amber status",(1.04,-0.512,0.82),(1.14,-0.5,1.02),"05 Safety amber",col)
box("Foot unit",(-1.2,-0.5,0.12),(-1.06,0.5,0.86),"07 Gunmetal",col,0.02)
box("Foot cyan readout",(-1.18,-0.512,0.62),(-1.08,-0.5,0.76),"04 Muted cyan",col)
for s,y in (("left",-0.36),("right",0.36)):
    cyl_z(f"Coolant conduit {s}",1.13,y,0.045,1.24,1.36,"03 Satin steel",col,seg=8)
report["ENV_ContainmentCapsule"]=export("ENV_ContainmentCapsule",col)
print("JSON>"+json.dumps(report))
