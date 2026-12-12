# TheBond 4-legged missile mech (CHR_QuadMissileMech). 100 % original procedural geometry (Blender 5.3 bmesh), no external assets.
# Blender axes: front = -Y (Unity +Z), up = +Z, left = +X (Unity -X). Root pivot at ground centre.
# Hierarchy (all rotations identity, scale 1; children pivoted at their joints for COMBAT-side procedural animation):
#   CHR_QuadMissileMech (empty, ground centre)
#     Chassis (pivot = body centre)
#       Leg_FL / Leg_FR / Leg_BL / Leg_BR   (pivot = hip joint)       -> Leg_XX_Lower (pivot = knee joint)
#       Pod_L / Pod_R                        (pivot = launcher mount; missile tubes point +Z)
# Uses the shared bmesh helpers from ../WeaponsAndBots/wb_common.py (read only).
# Usage: blender -b --factory-startup --python build_quad_missile_mech.py -- <repo>
import bpy, math, os, sys, json
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, os.path.join(HERE, "..", "WeaponsAndBots"))
import wb_common as W
from wb_common import *
from mathutils import Vector, Matrix
repo = sys.argv[sys.argv.index("--")+1]
OUT = os.path.join(repo, "Assets/Models/Characters/MissileMech")
AR, FR, JT, ST, RG, AG = "M_QMM_Armor", "M_QMM_Frame", "M_QMM_Joint", "M_QMM_Steel", "M_QMM_RedGlow", "M_QMM_AmberGlow"
W.MAT_COLORS.update({AR: (0.13, 0.14, 0.15), FR: (0.06, 0.065, 0.07), JT: (0.03, 0.03, 0.035), ST: (0.55, 0.57, 0.6),
                     RG: (1.0, 0.12, 0.05), AG: (1.0, 0.5, 0.08)})
W.DETAIL.update(cyl_scale=0.9, bevel_bonus=0)   # keeps the mech inside its 12k-16k tri budget

reset(); col = bpy.data.collections.new("CHR_QuadMissileMech"); bpy.context.scene.collection.children.link(col)
root = bpy.data.objects.new("CHR_QuadMissileMech", None); col.objects.link(root)
objs = {}

def place(name, P, pivot, parent, tile=0.5):
    o = build_object(name, P, col, tile)
    pivot = Vector(pivot); o.data.transform(Matrix.Translation(-pivot))
    pw = parent.get("pivot", Vector()) if isinstance(parent, dict) else Vector()
    o.parent = parent["obj"] if isinstance(parent, dict) else parent
    o.location = pivot - pw
    objs[name] = {"obj": o, "pivot": pivot}; return objs[name]

def plate(P, pts, m, bev=0.015): P.add(b_hull(pts), m, bev=bev, seg=2)
def boxp(P, mn, mx, m, bev=0.012): P.add(b_box(mn, mx), m, bev=bev, seg=2)

def limb_plate(P, a, b, w, d, off, m, bev=0.015):
    a, b = Vector(a), Vector(b); ax = (b - a).normalized(); up = Vector((0, 0, 1)) if abs(ax.z) < 0.7 else Vector((0, -1, 0))
    s1 = ax.cross(up).normalized(); s2 = s1.cross(ax).normalized(); pts = []
    for c, k in ((a, 1.0), (b, 0.85)):
        c = c + s2*off
        for i in range(8):
            t = 2*math.pi*i/8 + math.pi/8; pts.append(c + s1*(w*k*math.cos(t)) + s2*(d*k*math.sin(t)))
    plate(P, pts, m, bev)

# ------------------------------------------------------------------ chassis
BODY = Vector((0, 0, 1.15)); P = Part()
plate(P, [(x, y, z) for x in (-0.55, 0.55) for (y, z) in ((-0.72, 1.18), (-0.6, 1.42), (0.62, 1.45), (0.72, 1.2), (0.6, 0.92), (-0.55, 0.95))] +
         [(x, -0.82, 1.25) for x in (-0.32, 0.32)], AR, 0.03)                                            # armoured hull, sloped glacis
plate(P, [(x, y, z) for x in (-0.42, 0.42) for (y, z) in ((-0.5, 0.92), (0.5, 0.92), (-0.4, 0.82), (0.4, 0.82))], FR, 0.02)  # belly
plate(P, [(x, y, z) for x in (-0.22, 0.22) for (y, z) in ((-0.8, 1.2), (-0.84, 1.3), (-0.66, 1.4), (-0.66, 1.16))], FR, 0.02)   # sensor head
boxp(P, (-0.18, -0.855, 1.26), (0.18, -0.835, 1.29), RG, 0.004)                                          # red sensor slit
for s in (-1, 1):
    P.add(b_cyl((s*0.13, -0.84, 1.215), (s*0.13, -0.875, 1.215), 0.028, seg=24), AG)                     # amber range finders
    plate(P, [(s*x, y, z) for x in (0.55, 0.6) for (y, z) in ((-0.55, 1.38), (0.55, 1.4), (0.6, 1.0), (-0.5, 1.0))], FR, 0.01)    # side skirts
    boxp(P, (s*0.6 - 0.004, -0.4, 1.26), (s*0.6 + 0.004, 0.4, 1.28), AG, 0.002)                         # amber side strip
    for sy in (-1, 1):                                                                                     # hip housings
        P.add(b_cyl((s*0.38, sy*0.5, 1.05), (s*0.52, sy*0.5, 1.05), 0.17, seg=28), FR)
boxp(P, (-0.34, 0.45, 1.05), (0.34, 0.78, 1.4), FR, 0.025)                                              # rear reactor block
for i in range(4): boxp(P, (-0.26 + i*0.14, 0.78, 1.12), (-0.18 + i*0.14, 0.79, 1.34), RG, 0.003)          # reactor vents
boxp(P, (-0.14, -0.2, 1.42), (0.14, 0.4, 1.5), FR, 0.015)                                               # dorsal spine / pod rail
for s in (-1, 1): P.add(b_cyl((s*0.16, 0.02, 1.47), (s*0.3, 0.02, 1.47), 0.06, seg=24), JT)                # pod trunnions
P.add(b_cyl((0.0, 0.55, 1.4), (0.0, 0.62, 1.78), 0.008, 0.005, seg=8), ST)                                 # antenna
chassis = place("Chassis", P, BODY, root)

# ------------------------------------------------------------------ legs
for tag, sx, sy in (("FL", 1, -1), ("FR", -1, -1), ("BL", 1, 1), ("BR", -1, 1)):
    hip = Vector((sx*0.55, sy*0.5, 1.05)); knee = Vector((sx*0.88, sy*0.82, 1.28)); ank = Vector((sx*0.96, sy*0.92, 0.2))
    U = Part()
    U.add(b_sphere(hip, 0.14, 16, 10), JT)
    U.add(b_cyl(hip, knee, 0.085, 0.075, seg=20), FR)
    limb_plate(U, hip.lerp(knee, 0.12), hip.lerp(knee, 0.9), 0.12, 0.11, 0.04, AR)
    U.add(b_cyl(hip + Vector((0, 0, -0.1)), knee + Vector((0, 0, -0.1)), 0.022, seg=12), ST)                   # hydraulic ram
    U.add(b_cyl(hip.lerp(knee, 0.5) + Vector((0, 0, 0.12)), hip.lerp(knee, 0.52) + Vector((0, 0, 0.12)), 0.03, seg=16), AG)
    upper = place(f"Leg_{tag}", U, hip, chassis)
    L = Part()
    L.add(b_sphere(knee, 0.11, 16, 10), JT)
    L.add(b_cyl(knee, ank, 0.07, 0.06, seg=20), FR)
    limb_plate(L, knee.lerp(ank, 0.08), knee.lerp(ank, 0.7), 0.12, 0.12, 0.05, AR)
    L.add(b_cyl(knee.lerp(ank, 0.3), knee.lerp(ank, 0.31), 0.085, seg=24), AG)                                     # amber knee band
    L.add(b_cyl(ank + Vector((0, 0, 0.25)), ank, 0.05, 0.05, seg=16), ST)                                          # shock strut
    L.add(b_sphere(ank, 0.07, 12, 8), JT)
    plate(L, [(ank.x + x, ank.y + y, z) for x in (-0.17, 0.17) for y in (-0.17, 0.17) for z in (0.0, 0.07)] + [(ank.x, ank.y, 0.17)], FR, 0.025)
    boxp(L, (ank.x - 0.18, ank.y - 0.18, 0.0), (ank.x + 0.18, ank.y + 0.18, 0.022), JT, 0.008)
    for a in (-0.35, 0.0, 0.35):                                                                                      # toe claws, forward-ish
        d = Vector((math.sin(a), -1 if sy < 0 else 1, 0)).normalized()
        plate(L, [ank + d*0.12 + Vector((dx, 0, z)) for dx in (-0.025, 0.025) for z in (0.0, 0.06)] + [ank + d*0.26 + Vector((0, 0, 0.0))], AR, 0.006)
    place(f"Leg_{tag}_Lower", L, knee, upper)

# ------------------------------------------------------------------ missile pods
for tag, s in (("L", 1), ("R", -1)):
    mount = Vector((s*0.4, 0.02, 1.52)); P = Part()
    x0, x1 = s*0.26, s*0.6
    plate(P, [(x, y, z) for x in (min(x0, x1), max(x0, x1)) for (y, z) in ((-0.42, 1.56), (-0.42, 1.9), (0.3, 1.95), (0.38, 1.6))], AR, 0.025)
    boxp(P, (min(x0, x1) - 0.004, -0.2, 1.86), (max(x0, x1) + 0.004, 0.2, 1.9), FR, 0.008)
    cx = s*0.43
    for i, dx in enumerate((-0.1, 0.0, 0.1)):                                                                       # 3 x 2 missile tubes -> +Z
        for dz in (1.64, 1.8):
            c = Vector((cx + dx, -0.42, dz))
            P.add(b_cyl(c + Vector((0, 0.02, 0)), c + Vector((0, -0.05, 0)), 0.042, seg=20), FR)
            P.add(b_cyl(c + Vector((0, -0.051, 0)), c + Vector((0, -0.045, 0)), 0.03, seg=16), JT)
            P.add(b_cyl(c + Vector((0, -0.044, 0)), c + Vector((0, 0.05, 0)), 0.022, 0.014, seg=12), RG)            # glowing warhead tips
    boxp(P, (cx - 0.06, -0.3, 1.95), (cx + 0.06, -0.14, 2.0), FR, 0.01)                                            # targeting sensor housing
    P.add(b_cyl((cx, -0.3, 1.975), (cx, -0.315, 1.975), 0.02, seg=20), RG)                                          # red targeting eye
    P.add(b_cyl((cx + 0.035, -0.3, 1.975), (cx + 0.035, -0.31, 1.975), 0.009, seg=12), AG)
    boxp(P, (s*0.6 - 0.004 if s > 0 else s*0.6 - 0.004, -0.36, 1.68), (s*0.6 + 0.004, 0.24, 1.7), AG, 0.002)        # outer amber stripe
    P.add(b_cyl((s*0.26, 0.02, 1.52), (s*0.3, 0.02, 1.52), 0.085, seg=24), JT)                                       # mount ring
    place(f"Pod_{tag}", P, mount, chassis)

# ------------------------------------------------------------------ export
bpy.context.view_layer.update()
meshes = [d["obj"] for d in objs.values()]
bpy.ops.object.select_all(action='DESELECT')
for o in [root] + meshes: o.select_set(True)
bpy.context.view_layer.objects.active = root
# Blender's own "Apply Transform" (bake_space_transform) mis-converts grand-children of a converted parent, so the
# hierarchy is pre-converted here instead: Blender Z-up -> FBX Y-up (x, y, z) -> (x, z, -y) applied to every mesh and
# every local pivot offset (all parents are pure translations), then written with an identity global matrix while
# the file still declares Y-up / -Z forward. Unity then imports identity rotations and exact joint pivots.
from io_scene_fbx import export_fbx_bin
G = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
for o in meshes:
    o.data.transform(G); o.location = G @ o.location
bpy.context.view_layer.update()
class _Op:
    def report(self, kind, msg): print("FBX", kind, msg)
export_fbx_bin.save(_Op(), bpy.context, filepath=os.path.join(OUT, "CHR_QuadMissileMech.fbx"), use_selection=True,
    global_matrix=Matrix(), axis_up='Y', axis_forward='-Z', object_types={'EMPTY', 'MESH'}, apply_unit_scale=True,
    global_scale=1.0, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False, use_mesh_modifiers=True,
    mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False, bake_anim=False, embed_textures=False,
    use_custom_props=False, path_mode='AUTO', batch_mode='OFF')
for o in meshes:   # restore the Blender-space scene before saving the .blend
    o.data.transform(G.inverted()); o.location = G.inverted() @ o.location
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "CHR_QuadMissileMech.blend"), compress=True)
mn, mx = bounds(meshes)
print("JSON>" + json.dumps({"tris": tri_count(meshes), "min": mn, "max": mx,
      "parts": {n: [tri_count([d["obj"]]), [round(v, 3) for v in d["pivot"]]] for n, d in objs.items()}}))
