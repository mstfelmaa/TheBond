"""Make a Quaternius UACP character (CC0) Unity-Humanoid friendly.

- Foot.L/R are IK controls parented to the root bone in the source; reparent them
  under LowerLeg.L/R so a Humanoid avatar can drive them.
- Remove the unweighted PoleTarget IK helper bones.
- Scale to TARGET_H metres tall and apply transforms (pivot stays at the feet).
- Export mesh + armature only (no takes; TheBond drives them with the shared
  Universal Animation Library clips through Unity Humanoid retargeting).

blender -b --factory-startup --python prep_uacp_character.py -- <in.fbx> <out.fbx> <target_height_m>
"""
import sys
import bpy
from mathutils import Vector

src, dst, target_h = sys.argv[sys.argv.index("--") + 1:][:3]
target_h = float(target_h)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=src)
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
arm = next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
if arm.animation_data:
    arm.animation_data.action = None
# The importer leaves the armature posed on a take frame; the FBX node transforms must be the
# rest (T-) pose so Unity builds the Humanoid avatar from it.
for pb in arm.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_mode = 'QUATERNION'
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.view_layer.update()

weighted = set()
for m in meshes:
    for vg in m.vertex_groups:
        weighted.add(vg.name)

bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.data.edit_bones
for side in ("L", "R"):
    foot = eb["Foot." + side]
    foot.use_connect = False
    foot.parent = eb["LowerLeg." + side]
for name in [b.name for b in eb if b.name.startswith("PoleTarget")]:
    if name in weighted:
        raise SystemExit("PoleTarget bone is weighted: " + name)
    eb.remove(eb[name])
bpy.ops.object.mode_set(mode='OBJECT')

# Height from the undeformed (bind-pose) mesh.
def zrange():
    lo, hi = 1e9, -1e9
    for m in meshes:
        for v in m.data.vertices:
            z = (m.matrix_world @ v.co).z
            lo, hi = min(lo, z), max(hi, z)
    return lo, hi
zmin, zmax = zrange()
s = target_h / (zmax - zmin)
arm.scale = (arm.scale[0] * s, arm.scale[1] * s, arm.scale[2] * s)
bpy.ops.object.select_all(action='DESELECT')
arm.select_set(True)
for m in meshes:
    m.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
bpy.context.view_layer.update()
# Soles on Y = 0 (Blender Z): lift the rig by the bind-pose floor offset.
lo, _ = zrange()
arm.location.z -= lo
bpy.context.view_layer.update()
bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
bpy.context.view_layer.update()
lo2, hi2 = zrange()
print("BIND_Z", round(lo2, 4), round(hi2, 4))

# The source mesh object is called "Body", like the hip bone: Unity Humanoid needs unique names.
import os
for i, m in enumerate(meshes):
    m.name = os.path.splitext(os.path.basename(dst))[0] + ("_Mesh" if i == 0 else "_Mesh%d" % i)

bpy.ops.export_scene.fbx(
    filepath=dst,
    use_selection=True,
    object_types={'ARMATURE', 'MESH'},
    axis_forward='-Z', axis_up='Y',
    apply_scale_options='FBX_SCALE_ALL',
    add_leaf_bones=False,
    bake_anim=False,
    mesh_smooth_type='FACE',
)
print("PREP_OK scale=%.4f src_height=%.3f zmin=%.3f" % (s, zmax - zmin, zmin))
