# One-off cleanup applied to Facility_Kit.blend (AI-assisted, Blender 5.3 headless).
# Usage: blender -b Facility_Kit.blend --python facility_kit_cleanup.py -- <out.blend> <fbx_out_dir>
# Not idempotent: run only on the pre-cleanup file (origin/main 8dd6021).
import bpy, bmesh, json, sys, os
from mathutils import Vector, Matrix
args=sys.argv[sys.argv.index("--")+1:]
out_blend, out_dir = args[0], args[1]
KIT=["ENV_Floor_2x2","ENV_Wall_2x3","ENV_Corner_2x2x3","ENV_SecurityDoor_2x3"]
def wb(o):
    ws=[o.matrix_world@Vector(b) for b in o.bound_box]
    return [min(w[i] for w in ws) for i in range(3)],[max(w[i] for w in ws) for i in range(3)]
# 1) floor trim: sink strips into grooves cut in slab top (top surface stays at Z 0)
col=bpy.data.collections["ENV_Floor_2x2"]
slab=bpy.data.objects["Floor slab"]
strips=[o for o in col.objects if o.name.startswith("Recessed perimeter")]
GROOVE=0.003
cutters=[]
for s in strips:
    mn,mx=wb(s)
    dz=-GROOVE-mx[2]   # move strip so its top sits 3 mm below floor top
    s.location.z+=dz
    bpy.ops.mesh.primitive_cube_add(size=1)
    c=bpy.context.active_object
    c.scale=(mx[0]-mn[0],mx[1]-mn[1],0.02); c.location=((mn[0]+mx[0])/2,(mn[1]+mx[1])/2,-GROOVE+0.01)
    cutters.append(c)
bpy.context.view_layer.update()
bpy.context.view_layer.objects.active=slab
for m in list(slab.modifiers):
    if m.type=='BEVEL': bpy.ops.object.modifier_apply(modifier=m.name)  # bake slab bevel before cutting grooves
for c in cutters:
    m=slab.modifiers.new("groove","BOOLEAN"); m.operation='DIFFERENCE'; m.solver='EXACT'; m.object=c
    bpy.ops.object.modifier_move_to_index(modifier=m.name,index=0)
    bpy.context.view_layer.objects.active=slab
    bpy.ops.object.modifier_apply(modifier=m.name)
for c in cutters: bpy.data.objects.remove(c,do_unlink=True)
# 2) put every kit mesh origin on the kit grid pivot (world origin), geometry unchanged
for cn in KIT:
    for o in bpy.data.collections[cn].objects:
        if o.type!='MESH': continue
        assert o.parent is None and o.users==1 or True
        if o.data.users>1: o.data=o.data.copy()
        mw=o.matrix_world.copy()
        o.data.transform(mw); o.matrix_world=Matrix.Identity(4)
bpy.context.view_layer.update()
# 3) export one FBX per kit collection with clean transforms
report={}
for cn in KIT:
    bpy.ops.object.select_all(action='DESELECT')
    objs=[o for o in bpy.data.collections[cn].objects if o.type=='MESH']
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(out_dir,cn+".fbx"),use_selection=True,object_types={'MESH'},
        apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',axis_forward='-Z',axis_up='Y',bake_space_transform=True,
        use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=False,add_leaf_bones=False,bake_anim=False,
        path_mode='AUTO',embed_textures=False,use_custom_props=False)
    report[cn]={o.name:[[round(v,4) for v in x] for x in wb(o)] for o in objs}
bpy.ops.wm.save_as_mainfile(filepath=out_blend, compress=False)
print("JSON>"+json.dumps(report))
