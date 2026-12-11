# Adds world-space box-projected UVs (1 texture tile per metre) to props that were built without UVs,
# then re-exports their FBX with the kit's export settings. Geometry, object names and materials are unchanged.
# Usage: blender -b --factory-startup --python add_box_uvs.py -- <blend_dir> <fbx_dir>
import bpy, bmesh, os, sys, json
from mathutils import Vector
blend_dir, fbx_dir = sys.argv[sys.argv.index("--")+1:][:2]
PROPS = ["ENV_Terminal", "ENV_ContainmentCapsule", "ENV_Barricade_2x1", "ENV_DataPillar_1x1x3", "ENV_FloorDetail_2x2"]
TILE_M = 1.0
report = {}
for name in PROPS:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(blend_dir, name + ".blend"))
    col = bpy.data.collections[name]
    obs = [o for o in col.objects if o.type == 'MESH']
    for o in obs:
        me = o.data
        while me.uv_layers: me.uv_layers.remove(me.uv_layers[0])
        me.uv_layers.new(name="UVMap")
        bm = bmesh.new(); bm.from_mesh(me); uv = bm.loops.layers.uv.active
        mw = o.matrix_world
        for f in bm.faces:
            nrm = (mw.to_3x3() @ f.normal); a = [abs(c) for c in nrm]
            for l in f.loops:
                p = mw @ l.vert.co
                if a[2] >= a[0] and a[2] >= a[1]: u, v = p.x * (1 if nrm.z >= 0 else -1), p.y
                elif a[0] >= a[1]:                u, v = p.y * (-1 if nrm.x >= 0 else 1), p.z
                else:                             u, v = p.x * (1 if nrm.y < 0 else -1), p.z
                l[uv].uv = (u / TILE_M, v / TILE_M)
        bm.to_mesh(me); bm.free()
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.export_scene.fbx(filepath=os.path.join(fbx_dir, name + ".fbx"), use_selection=True, object_types={'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type='FACE', use_tspace=False, add_leaf_bones=False, bake_anim=False,
        embed_textures=False, use_custom_props=False)
    bpy.ops.wm.save_mainfile(compress=False)
    report[name] = {"objects": len(obs), "names": sorted(o.name for o in obs)[:3], "uv": all(o.data.uv_layers for o in obs)}
print("JSON>" + json.dumps(report))
