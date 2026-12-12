# TheBond robots: ranged enforcer (CHR_Anim_RangedEnemy, in place), security droid (CHR_Anim_SecurityRobot, in place, with
# original keyframed clips) and the standalone heavy mech (CHR_HeavyMech). 100 % original procedural geometry, skeletons
# and animation; no external assets. Blender axes: character faces -Y (= Unity +Z), up +Z, its left side is +X.
# Usage: blender -b --factory-startup --python build_robots.py -- <repo> [names...]
import bpy, bmesh, math, os, sys, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wb_common import *
from mathutils import Vector, Matrix, Quaternion, Euler
args = sys.argv[sys.argv.index("--")+1:]; repo = args[0]; only = set(args[1:])
SRC = os.path.join(repo, "ArtSource/Blender/Characters/WeaponsAndBots"); OUT = os.path.join(repo, "Assets/Models/Characters")
AR, GR, JT, AG, RG, STL = "M_Bot_Armor", "M_Bot_Graphite", "M_Bot_Joint", "M_Bot_AmberGlow", "M_Bot_RedGlow", "M_Bot_Steel"
report = {}
DETAIL.update(cyl_scale=1.15, bevel_bonus=1)   # robots: keep each model inside the 8k-25k tri budget

# ---------------------------------------------------------------- skeleton
def joints(H):
    k = H / 1.9; J = {}
    def p(x, y, z): return Vector((x*k, y*k, z*k))
    J.update(root=p(0, 0, 0), hips=p(0, 0, 0.98), spine=p(0, 0, 1.08), chest=p(0, 0, 1.2), upper=p(0, 0, 1.33), neck=p(0, 0, 1.56),
             head=p(0, 0, 1.66), headtop=p(0, 0, 1.86))
    for s, side in ((1, "L"), (-1, "R")):
        J["clav" + side] = p(s*0.05, 0, 1.48); J["sho" + side] = p(s*0.19, 0, 1.5); J["elb" + side] = p(s*0.46, 0, 1.5)
        J["wri" + side] = p(s*0.71, 0, 1.5); J["fin" + side] = p(s*0.8, 0, 1.5); J["finend" + side] = p(s*0.86, 0, 1.5)
        J["hip" + side] = p(s*0.11, 0, 0.97); J["kne" + side] = p(s*0.11, 0, 0.53); J["ank" + side] = p(s*0.11, 0, 0.1)
        J["toe" + side] = p(s*0.11, -0.13, 0.03); J["toeend" + side] = p(s*0.11, -0.19, 0.03)
    return J

def ranged_bones(J):  # same names/hierarchy as the previous CHR_Anim_RangedEnemy rig, so prefab references stay valid
    B = [("Bone", J["root"], J["root"] + Vector((0, 0, 0.15)), None), ("Body", J["hips"], J["spine"], "Bone"), ("Hips", J["spine"], J["chest"], "Body"),
         ("Abdomen", J["chest"], J["upper"], "Hips"), ("Torso", J["upper"], J["neck"], "Abdomen"), ("Neck", J["neck"], J["head"], "Torso"),
         ("Head", J["head"], J["headtop"], "Neck"), ("Head_end", J["headtop"], J["headtop"] + Vector((0, 0, 0.06)), "Head")]
    for s in ("L", "R"):
        B += [(f"Shoulder.{s}", J["clav" + s], J["sho" + s], "Torso"), (f"UpperArm.{s}", J["sho" + s], J["elb" + s], f"Shoulder.{s}"),
              (f"LowerArm.{s}", J["elb" + s], J["wri" + s], f"UpperArm.{s}"), (f"Fist.{s}", J["wri" + s], J["fin" + s], f"LowerArm.{s}"),
              (f"Fist.{s}_end", J["fin" + s], J["finend" + s], f"Fist.{s}"), (f"UpperLeg.{s}", J["hip" + s], J["kne" + s], "Body"),
              (f"LowerLeg.{s}", J["kne" + s], J["ank" + s], f"UpperLeg.{s}"), (f"Foot.{s}", J["ank" + s], J["toe" + s], f"LowerLeg.{s}"),
              (f"Foot.{s}_end", J["toe" + s], J["toeend" + s], f"Foot.{s}"),
              (f"LowerLeg.{s}_end", J["ank" + s] + Vector((0, 0.03, 0)), J["ank" + s] + Vector((0, 0.03, -0.05)), f"LowerLeg.{s}")]
    roles = dict(hips="Body", spine="Hips", chest="Abdomen", upper="Torso", neck="Neck", head="Head")
    for s in ("L", "R"):
        roles.update({"clav" + s: f"Shoulder.{s}", "uarm" + s: f"UpperArm.{s}", "larm" + s: f"LowerArm.{s}", "hand" + s: f"Fist.{s}",
                      "uleg" + s: f"UpperLeg.{s}", "lleg" + s: f"LowerLeg.{s}", "foot" + s: f"Foot.{s}"})
    return B, roles

def unity_bones(J):   # Unity-standard humanoid names (auto-mappable)
    B = [("Root", J["root"], J["root"] + Vector((0, 0, 0.15)), None), ("Hips", J["hips"], J["spine"], "Root"), ("Spine", J["spine"], J["chest"], "Hips"),
         ("Chest", J["chest"], J["upper"], "Spine"), ("UpperChest", J["upper"], J["neck"], "Chest"), ("Neck", J["neck"], J["head"], "UpperChest"),
         ("Head", J["head"], J["headtop"], "Neck")]
    for s, n in (("L", "Left"), ("R", "Right")):
        B += [(f"{n}Shoulder", J["clav" + s], J["sho" + s], "UpperChest"), (f"{n}UpperArm", J["sho" + s], J["elb" + s], f"{n}Shoulder"),
              (f"{n}LowerArm", J["elb" + s], J["wri" + s], f"{n}UpperArm"), (f"{n}Hand", J["wri" + s], J["fin" + s], f"{n}LowerArm"),
              (f"{n}UpperLeg", J["hip" + s], J["kne" + s], "Hips"), (f"{n}LowerLeg", J["kne" + s], J["ank" + s], f"{n}UpperLeg"),
              (f"{n}Foot", J["ank" + s], J["toe" + s], f"{n}LowerLeg"), (f"{n}Toes", J["toe" + s], J["toeend" + s], f"{n}Foot")]
    roles = dict(hips="Hips", spine="Spine", chest="Chest", upper="UpperChest", neck="Neck", head="Head")
    for s, n in (("L", "Left"), ("R", "Right")):
        roles.update({"clav" + s: f"{n}Shoulder", "uarm" + s: f"{n}UpperArm", "larm" + s: f"{n}LowerArm", "hand" + s: f"{n}Hand",
                      "uleg" + s: f"{n}UpperLeg", "lleg" + s: f"{n}LowerLeg", "foot" + s: f"{n}Foot"})
    return B, roles

def make_armature(name, bones, col):
    arm = bpy.data.armatures.new(name); o = bpy.data.objects.new(name, arm); col.objects.link(o)
    bpy.context.view_layer.objects.active = o
    with bpy.context.temp_override(object=o, active_object=o):
        bpy.ops.object.mode_set(mode='EDIT')
        eb = {}
        for n, h, t, par in bones:
            b = arm.edit_bones.new(n); b.head = h; b.tail = t; b.roll = 0.0
            if par: b.parent = eb[par]; b.use_connect = False
            eb[n] = b
        bpy.ops.object.mode_set(mode='OBJECT')
    return o

def skin(mesh_obj, arm_obj):
    mesh_obj.parent = arm_obj
    m = mesh_obj.modifiers.new("Armature", "ARMATURE"); m.object = arm_obj

# ---------------------------------------------------------------- armour helpers
def seg_limb(P, a, b, r0, r1, mat_, bone, seg=24):
    P.add(b_cyl(a, b, r0, r1, seg=seg), mat_, bone)

def plate(P, pts, mat_, bone, bev=0.012, seg=2):
    P.add(b_hull(pts), mat_, bone, bev=bev, seg=seg)

def boxp(P, mn, mx, mat_, bone, bev=0.01, seg=2):
    P.add(b_box(mn, mx), mat_, bone, bev=bev, seg=seg)

def ring_pts(c, rx, ry, n=10):
    return [(c[0] + rx*math.cos(2*math.pi*i/n), c[1] + ry*math.sin(2*math.pi*i/n), c[2]) for i in range(n)]

def limb_plate(P, a, b, w0, w1, d0, d1, off, mat_, bone, bev=0.01):
    """Armour shell around the segment a->b (vertical or horizontal), rectangular-ish sections offset by `off`."""
    a, b = Vector(a), Vector(b); ax = (b - a).normalized()
    up = Vector((0, 0, 1)) if abs(ax.z) < 0.7 else Vector((0, -1, 0))
    s1 = ax.cross(up).normalized(); s2 = s1.cross(ax).normalized()
    pts = []
    for c, w, d in ((a, w0, d0), (b, w1, d1)):
        c = c + s2*off
        for i in range(8):
            ang = 2*math.pi*i/8 + math.pi/8
            pts.append(c + s1*(w*math.cos(ang)) + s2*(d*math.sin(ang)))
    plate(P, pts, mat_, bone, bev=bev, seg=2)

def hand(P, J, s, bone, scale=1.0):
    w = J["wri" + s]; sg = 1 if s == "L" else -1
    boxp(P, (w.x + sg*0.0 if sg > 0 else w.x - sg*0.0 - 0.09*scale, -0.04*scale, w.z - 0.03*scale) if sg > 0 else (w.x - 0.09*scale, -0.04*scale, w.z - 0.03*scale),
         (w.x + 0.09*scale, 0.04*scale, w.z + 0.03*scale) if sg > 0 else (w.x, 0.04*scale, w.z + 0.03*scale), GR, bone, bev=0.008)
    for i, y in enumerate((-0.028, -0.009, 0.01, 0.029)):                       # four fingers, two segments each
        x0 = w.x + sg*0.09*scale
        seg_limb(P, (x0, y*scale, w.z), (x0 + sg*0.045*scale, y*scale, w.z - 0.004), 0.009*scale, 0.008*scale, AR, bone, seg=10)
        seg_limb(P, (x0 + sg*0.045*scale, y*scale, w.z - 0.004), (x0 + sg*0.075*scale, y*scale, w.z - 0.012), 0.008*scale, 0.007*scale, AR, bone, seg=10)
    seg_limb(P, (w.x + sg*0.03*scale, -0.045*scale, w.z), (w.x + sg*0.07*scale, -0.07*scale, w.z - 0.01), 0.011*scale, 0.009*scale, AR, bone, seg=10)

# ---------------------------------------------------------------- ranged enforcer
def ranged():
    reset(); col = bpy.data.collections.new("CHR_Anim_RangedEnemy"); bpy.context.scene.collection.children.link(col)
    H = 1.9; J = joints(H); B, R = ranged_bones(J); arm = make_armature("CharacterArmature", B, col); P = Part()
    hb, sp, ch, up, nk, hd = R["hips"], R["spine"], R["chest"], R["upper"], R["neck"], R["head"]
    # head: angular helmet, red visor slit, jaw guard, crest, ear pods
    plate(P, [(x*0.105, y, z) for x in (-1, 1) for (y, z) in ((-0.12, 1.72), (-0.13, 1.79), (-0.1, 1.87), (0.08, 1.88), (0.12, 1.78), (0.1, 1.68), (-0.06, 1.66))], AR, hd, bev=0.018, seg=3)
    plate(P, [(x*0.095, y, z) for x in (-1, 1) for (y, z) in ((-0.135, 1.755), (-0.14, 1.79), (-0.12, 1.8), (-0.12, 1.75))], RG, hd, bev=0.004)
    plate(P, [(x*0.085, y, z) for x in (-1, 1) for (y, z) in ((-0.125, 1.7), (-0.13, 1.745), (-0.05, 1.68), (-0.06, 1.66))], GR, hd, bev=0.008)
    plate(P, [(x*0.012, y, z) for x in (-1, 1) for (y, z) in ((-0.08, 1.88), (0.1, 1.9), (0.12, 1.86), (-0.06, 1.865))], AG, hd, bev=0.003)
    for s in (-1, 1): seg_limb(P, (s*0.1, 0.0, 1.77), (s*0.125, 0.0, 1.77), 0.045, 0.04, GR, hd, seg=28)
    seg_limb(P, (0, 0.02, 1.56), (0, 0.02, 1.68), 0.055, 0.05, JT, nk, seg=28)
    for z in (1.59, 1.62, 1.65): seg_limb(P, (0, 0.02, z), (0, 0.02, z + 0.012), 0.062, seg=28, mat_=GR, bone=nk) if False else P.add(b_cyl((0, 0.02, z), (0, 0.02, z + 0.012), 0.062, seg=28), GR, nk)
    # torso: heavy cuirass, amber core, collar, power pack with red vents
    plate(P, [(x, y, z) for x in (-0.23, 0.23) for (y, z) in ((-0.13, 1.52), (-0.16, 1.44), (0.12, 1.53), (0.13, 1.42))] +
             [(x, y, z) for x in (-0.18, 0.18) for (y, z) in ((-0.13, 1.34), (0.11, 1.34))] + [(0, -0.19, 1.46)], AR, up, bev=0.02, seg=3)
    P.add(b_cyl((0, -0.175, 1.45), (0, -0.19, 1.45), 0.045, seg=36), AG, up)
    P.add(b_cyl((0, -0.165, 1.45), (0, -0.177, 1.45), 0.06, seg=36), GR, up)
    plate(P, [(x, y, z) for x in (-0.13, 0.13) for (y, z) in ((-0.1, 1.53), (0.1, 1.53), (-0.08, 1.58), (0.08, 1.58))], GR, up, bev=0.01)
    boxp(P, (-0.16, 0.12, 1.3), (0.16, 0.25, 1.58), GR, up, bev=0.02)
    for i in range(4): boxp(P, (-0.12 + i*0.065, 0.25, 1.36), (-0.085 + i*0.065, 0.258, 1.52), RG, up, bev=0.002)
    for s in (-1, 1): plate(P, [(s*x, y, z) for x in (0.12, 0.22) for (y, z) in ((-0.165, 1.4), (-0.16, 1.43))] + [(s*0.12, -0.17, 1.415)], AG, up, bev=0.002)
    # abdomen: segmented plates over a graphite core
    seg_limb(P, (0, 0, 1.08), (0, 0, 1.34), 0.105, 0.115, JT, sp, seg=32)
    for i, (z0, z1) in enumerate(((1.2, 1.26), (1.265, 1.33))):
        plate(P, [(x, y, z) for x in (-0.13 + 0.01*i, 0.13 - 0.01*i) for y in (-0.12, 0.08) for z in (z0, z1)], AR, ch, bev=0.012)
    plate(P, [(x, y, z) for x in (-0.12, 0.12) for y in (-0.115, 0.075) for z in (1.12, 1.19)], AR, sp, bev=0.012)
    # pelvis
    plate(P, [(x, y, z) for x in (-0.17, 0.17) for (y, z) in ((-0.11, 1.08), (0.1, 1.08), (-0.12, 0.98), (0.1, 0.98))] + [(x, -0.07, 0.9) for x in (-0.06, 0.06)], AR, hb, bev=0.015, seg=3)
    boxp(P, (-0.175, -0.125, 1.045), (0.175, 0.115, 1.07), GR, hb, bev=0.006)
    boxp(P, (-0.07, -0.128, 1.05), (0.07, -0.124, 1.065), AG, hb, bev=0.001)
    for s in (-1, 1):
        plate(P, [(s*x, y, z) for x in (0.16, 0.22) for (y, z) in ((-0.09, 1.06), (0.09, 1.06), (-0.08, 0.86), (0.08, 0.86))], AR, hb, bev=0.01)
    # arms
    for s in ("L", "R"):
        sg = 1 if s == "L" else -1
        sh, el, wr = J["sho" + s], J["elb" + s], J["wri" + s]
        P.add(b_sphere(sh, 0.075), JT, R["uarm" + s])
        plate(P, [(sg*x, y, z) for x in (0.13, 0.34) for (y, z) in ((-0.13, 1.56), (0.13, 1.56), (-0.11, 1.46), (0.11, 1.46))] + [(sg*0.24, 0, 1.64)], AR, R["uarm" + s], bev=0.02, seg=3)
        plate(P, [(sg*x, -0.135, z) for x in (0.16, 0.32) for z in (1.47, 1.49)] + [(sg*x, -0.125, z) for x in (0.16, 0.32) for z in (1.47, 1.49)], AG, R["uarm" + s], bev=0.002)
        seg_limb(P, sh, el, 0.05, 0.045, JT, R["uarm" + s])
        limb_plate(P, sh + Vector((sg*0.07, 0, 0)), el - Vector((sg*0.04, 0, 0)), 0.068, 0.06, 0.068, 0.058, 0.0, AR, R["uarm" + s])
        P.add(b_sphere(el, 0.058), JT, R["larm" + s])
        limb_plate(P, el + Vector((sg*0.03, 0, 0)), wr - Vector((sg*0.01, 0, 0)), 0.062, 0.075, 0.064, 0.074, 0.0, AR, R["larm" + s])
        plate(P, [(sg*x, y, 1.5 + 0.075) for x in (0.52, 0.68) for y in (-0.02, 0.02)] + [(sg*x, y, 1.5 + 0.068) for x in (0.52, 0.68) for y in (-0.025, 0.025)], RG, R["larm" + s], bev=0.002)
        hand(P, J, s, R["hand" + s])
    # right forearm cannon (ranged enforcer signature)
    seg_limb(P, (-0.5, 0.0, 1.43), (-0.79, 0.0, 1.43), 0.032, 0.03, GR, R["larmR"], seg=32)
    boxp(P, (-0.66, -0.035, 1.4), (-0.5, 0.035, 1.455), AR, R["larmR"], bev=0.008)
    P.add(b_cyl((-0.79, 0, 1.43), (-0.795, 0, 1.43), 0.024, seg=32), RG, R["larmR"])
    # legs
    for s in ("L", "R"):
        sg = 1 if s == "L" else -1
        hp, kn, an, to = J["hip" + s], J["kne" + s], J["ank" + s], J["toe" + s]
        P.add(b_sphere(hp, 0.08), JT, R["uleg" + s])
        seg_limb(P, hp, kn, 0.07, 0.055, JT, R["uleg" + s])
        limb_plate(P, hp - Vector((0, 0, 0.06)), kn + Vector((0, 0, 0.06)), 0.09, 0.075, 0.085, 0.07, -0.01, AR, R["uleg" + s])
        plate(P, [(hp.x + sg*x, -0.1, z) for x in (-0.04, 0.05) for z in (0.82, 0.66)] + [(hp.x + sg*x, -0.085, z) for x in (-0.05, 0.06) for z in (0.84, 0.64)], AG, R["uleg" + s], bev=0.003) if False else None
        P.add(b_sphere(kn, 0.065), JT, R["lleg" + s])
        plate(P, [(kn.x + x, y, z) for x in (-0.06, 0.06) for (y, z) in ((-0.09, 0.6), (-0.11, 0.53), (-0.08, 0.46), (-0.02, 0.6), (-0.03, 0.46))], AR, R["lleg" + s], bev=0.012)
        seg_limb(P, kn, an, 0.05, 0.04, JT, R["lleg" + s])
        limb_plate(P, kn - Vector((0, 0, 0.07)), an + Vector((0, 0, 0.07)), 0.07, 0.055, 0.08, 0.06, 0.01, AR, R["lleg" + s])
        boxp(P, (kn.x - 0.018, -0.084, 0.2), (kn.x + 0.018, -0.078, 0.4), AG, R["lleg" + s], bev=0.002)
        P.add(b_sphere(an, 0.045), JT, R["foot" + s])
        plate(P, [(an.x + x, y, z) for x in (-0.06, 0.06) for (y, z) in ((0.07, 0.0), (0.07, 0.11), (-0.03, 0.13), (-0.2, 0.05), (-0.21, 0.0))], AR, R["foot" + s], bev=0.012, seg=3)
        boxp(P, (an.x - 0.062, -0.215, 0.0), (an.x + 0.062, 0.075, 0.022), GR, R["foot" + s], bev=0.006)
    o = build_object("CHR_Anim_RangedEnemy_Mesh", P, col, 0.5); skin(o, arm)
    export_fbx(os.path.join(OUT, "Animated/CHR_Anim_RangedEnemy.fbx"), [arm, o], anim=False, rig=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, "CHR_Anim_RangedEnemy.blend"), compress=True)
    mn, mx = bounds([o]); report["CHR_Anim_RangedEnemy"] = {"tris": tri_count([o]), "min": mn, "max": mx, "bones": len(arm.data.bones)}

# ---------------------------------------------------------------- security droid
def security_geometry(J, R):
    Pb, Pl = Part(), Part()                                 # upper body -> QuadShell_Body, legs -> QuadShell_Legs
    hb, sp, ch, up, nk, hd = R["hips"], R["spine"], R["chest"], R["upper"], R["neck"], R["head"]
    k = J["headtop"].z / 1.86
    z = lambda v: v*k
    # sensor head: rounded pod, single big amber optic, antenna ring
    Pb.add(b_sphere((0, 0.0, z(1.77)), (0.11, 0.13, 0.1), 40, 24), AR, hd)
    Pb.add(b_cyl((0, -0.105, z(1.775)), (0, -0.14, z(1.775)), 0.055, 0.05, seg=40), GR, hd)
    Pb.add(b_cyl((0, -0.14, z(1.775)), (0, -0.146, z(1.775)), 0.038, seg=40), AG, hd)
    Pb.add(b_cyl((0, 0.0, z(1.86)), (0, 0.0, z(1.875)), 0.13, 0.125, seg=40, cap=False), STL, hd)
    for s in (-1, 1): Pb.add(b_cyl((s*0.06, 0.05, z(1.85)), (s*0.08, 0.08, z(1.92)), 0.006, 0.004, seg=10), STL, hd)
    Pb.add(b_cyl((0, 0, z(1.58)), (0, 0, z(1.7)), 0.035, seg=24), STL, nk)
    for zz in (1.6, 1.64, 1.68): Pb.add(b_cyl((0, 0, z(zz)), (0, 0, z(zz) + 0.01), 0.05, seg=24), JT, nk)
    # chest: open frame cage around a glowing core, shoulder yoke
    Pb.add(b_sphere((0, -0.01, z(1.43)), 0.075, 32, 18), AG, up)
    for s in (-1, 1):
        plate(Pb, [(s*x, y, zz) for x in (0.05, 0.2) for (y, zz) in ((-0.13, z(1.55)), (-0.1, z(1.36)), (0.1, z(1.36)), (0.1, z(1.55)))], AR, up, bev=0.015)
    plate(Pb, [(x, y, zz) for x in (-0.24, 0.24) for y in (-0.08, 0.1) for zz in (z(1.53), z(1.58))], GR, up, bev=0.012)
    boxp(Pb, (-0.09, 0.09, z(1.34)), (0.09, 0.17, z(1.56)), GR, up, bev=0.012)
    Pb.add(b_cyl((0.0, 0.17, z(1.5)), (0.0, 0.17, z(1.93)), 0.008, 0.004, seg=10), STL, up)      # back whip antenna
    Pb.add(b_sphere((0.0, 0.17, z(1.93)), 0.012, 12, 8), RG, up)
    # exposed spine pistons and pelvis
    for x in (-0.05, 0.05): Pb.add(b_cyl((x, 0.02, z(1.08)), (x, 0.02, z(1.36)), 0.022, seg=20), STL, sp)
    Pb.add(b_cyl((0, 0.02, z(1.08)), (0, 0.02, z(1.36)), 0.045, seg=24), JT, ch)
    plate(Pb, [(x, y, zz) for x in (-0.15, 0.15) for (y, zz) in ((-0.09, z(1.08)), (0.09, z(1.08)), (-0.1, z(0.95)), (0.08, z(0.95)))], AR, hb, bev=0.014, seg=3)
    boxp(Pb, (-0.06, -0.106, z(1.0)), (0.06, -0.1, z(1.03)), AG, hb, bev=0.002)
    # arms: shoulder discs, twin-rod limbs, armoured forearms
    for s in ("L", "R"):
        sg = 1 if s == "L" else -1
        sh, el, wr = J["sho" + s], J["elb" + s], J["wri" + s]
        Pb.add(b_cyl(sh - Vector((sg*0.03, 0, 0)), sh + Vector((sg*0.03, 0, 0)), 0.085, seg=40), AR, R["uarm" + s])
        Pb.add(b_cyl(sh + Vector((sg*0.03, 0, 0)), sh + Vector((sg*0.034, 0, 0)), 0.05, seg=32), RG, R["uarm" + s])
        for dy in (-0.025, 0.025): Pb.add(b_cyl(sh + Vector((0, dy, 0)), el + Vector((0, dy, 0)), 0.016, seg=16), STL, R["uarm" + s])
        Pb.add(b_cyl(sh + Vector((sg*0.06, 0, 0)), el - Vector((sg*0.05, 0, 0)), 0.04, 0.034, seg=24), GR, R["uarm" + s])
        Pb.add(b_sphere(el, 0.048, 24, 14), JT, R["larm" + s])
        limb_plate(Pb, el + Vector((sg*0.04, 0, 0)), wr - Vector((sg*0.02, 0, 0)), 0.05, 0.062, 0.052, 0.06, 0.0, AR, R["larm" + s])
        Pb.add(b_cyl(el + Vector((sg*0.12, 0, 0.055)), el + Vector((sg*0.2, 0, 0.055)), 0.012, seg=16), AG, R["larm" + s])
        hand(Pb, J, s, R["hand" + s], scale=0.95)
    # legs: thin armoured thighs, piston shins, splayed feet
    for s in ("L", "R"):
        sg = 1 if s == "L" else -1
        hp, kn, an = J["hip" + s], J["kne" + s], J["ank" + s]
        Pl.add(b_sphere(hp, 0.065, 24, 14), JT, R["uleg" + s])
        limb_plate(Pl, hp - Vector((0, 0, 0.05)), kn + Vector((0, 0, 0.05)), 0.07, 0.055, 0.075, 0.06, -0.01, AR, R["uleg" + s])
        Pl.add(b_sphere(kn, 0.055, 24, 14), JT, R["lleg" + s])
        plate(Pl, [(kn.x + x, y, zz) for x in (-0.05, 0.05) for (y, zz) in ((-0.07, kn.z + 0.06), (-0.09, kn.z), (-0.06, kn.z - 0.07))], AR, R["lleg" + s], bev=0.01)
        for dx in (-0.025, 0.025): Pl.add(b_cyl(kn + Vector((dx, 0.01, 0)), an + Vector((dx, 0.01, 0)), 0.014, seg=16), STL, R["lleg" + s])
        Pl.add(b_cyl(kn - Vector((0, 0, 0.08)), an + Vector((0, 0, 0.12)), 0.042, 0.035, seg=24), GR, R["lleg" + s])
        Pl.add(b_cyl(kn + Vector((0, -0.045, -0.15)), kn + Vector((0, -0.045, -0.3)), 0.008, seg=12), AG, R["lleg" + s])
        Pl.add(b_sphere(an, 0.04, 20, 12), JT, R["foot" + s])
        plate(Pl, [(an.x + x, y, zz) for x in (-0.055, 0.055) for (y, zz) in ((0.06, 0.0), (0.05, 0.09), (-0.05, 0.1), (-0.21, 0.04), (-0.22, 0.0))], AR, R["foot" + s], bev=0.012, seg=3)
        for dx in (-0.04, 0.04): Pl.add(b_cyl((an.x + dx, -0.2, 0.02), (an.x + dx*1.6, -0.27, 0.015), 0.016, 0.012, seg=16), GR, R["foot" + s])
    return Pb, Pl

# ---- keyframed clips (armature-space rotation deltas, converted to bone-local quaternions)
def qx(d): return Quaternion((1, 0, 0), math.radians(d))
def qy(d): return Quaternion((0, 1, 0), math.radians(d))
def qz(d): return Quaternion((0, 0, 1), math.radians(d))

def key_pose(arm, frame, rots, hips_off=Vector()):
    for pb in arm.pose.bones:
        rest = pb.bone.matrix_local.to_quaternion()
        q = rots.get(pb.name, Quaternion())
        pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = rest.inverted() @ q @ rest
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        if pb.name == "Hips":
            pb.location = rest.inverted() @ hips_off; pb.keyframe_insert("location", frame=frame)

def base_pose(down=72.0, elbow=14.0):
    return {"LeftUpperArm": qy(down), "RightUpperArm": qy(-down), "LeftLowerArm": qz(-elbow), "RightLowerArm": qz(elbow)}

def arm_swing(r, side, swing, down=72.0):
    r[f"{side}UpperArm"] = qx(swing) @ (qy(down) if side == "Left" else qy(-down))

def make_clip(arm, name, frames, fn, step=2):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm.animation_data_create(); arm.animation_data.action = act
    for f in list(range(0, frames, step)) + [frames]:
        rots, off = fn(f / frames); key_pose(arm, f, rots, off)
    return act

def security_clips(arm):
    s = math.sin; c = math.cos; P2 = 2*math.pi
    def idle(t):
        r = base_pose(); r["UpperChest"] = qx(2*s(P2*t)); r["Head"] = qz(8*s(P2*t)) @ qx(-3); return r, Vector((0, 0, 0.008*s(P2*t)))
    def gait(t, leg, knee, arm_, elb, lean, bob):
        ph = P2*t; r = base_pose(elbow=elb)
        r["LeftUpperLeg"] = qx(-leg*s(ph)); r["RightUpperLeg"] = qx(leg*s(ph))
        r["LeftLowerLeg"] = qx(8 + knee*max(0.0, s(ph - 1.9))); r["RightLowerLeg"] = qx(8 + knee*max(0.0, s(ph + math.pi - 1.9)))
        r["LeftFoot"] = qx(leg*0.4*s(ph)); r["RightFoot"] = qx(-leg*0.4*s(ph))
        arm_swing(r, "Left", arm_*s(ph)); arm_swing(r, "Right", -arm_*s(ph))
        r["Spine"] = qx(lean) @ qz(4*s(ph)); r["Head"] = qx(-lean*0.6)
        return r, Vector((0, 0, -0.02 + bob*c(2*ph)))
    walk = lambda t: gait(t, 24, 40, 18, 18, 3, 0.015)
    run = lambda t: gait(t, 40, 80, 38, 75, 12, 0.03)
    def attack(t):  # wind-up, baton strike with the right arm, recover
        r = base_pose(); w = min(1, t/0.33); h = max(0.0, min(1, (t - 0.33)/0.2)); rec = max(0.0, (t - 0.6)/0.4)
        amt = (w - h*1.0) if t < 0.53 else (1 - rec)*-1.0
        sw = 40*w if t < 0.33 else (40 - 140*h if t < 0.53 else -100*(1 - rec))
        arm_swing(r, "Right", sw); r["RightLowerArm"] = qz(14 + 50*(1 - h if t < 0.53 else rec))
        tw = 18*w if t < 0.33 else (18 - 40*h if t < 0.53 else -22*(1 - rec))
        r["UpperChest"] = qz(tw) @ qx(8*h*(1 - rec)); r["LeftUpperLeg"] = qx(-12*h*(1 - rec)); r["RightUpperLeg"] = qx(10*h*(1 - rec))
        return r, Vector((0, -0.05*h*(1 - rec), -0.02*h*(1 - rec)))
    def hit(t):
        e = s(math.pi*min(1, t/0.6))*(1 - max(0, t - 0.6)/0.4)
        r = base_pose(down=60 - 10*e); r["UpperChest"] = qx(-16*e); r["Head"] = qx(-22*e) @ qz(10*e); r["Spine"] = qx(-6*e)
        return r, Vector((0, 0.05*e, 0))
    def turnoff(t):  # power-down collapse to a kneeling slump (feet stay on the floor)
        e = min(1.0, t/0.75); e = e*e*(3 - 2*e)
        r = base_pose(down=72 + 14*e, elbow=14 + 10*e)
        for sd in ("Left", "Right"):
            r[f"{sd}UpperLeg"] = qx(-60*e); r[f"{sd}LowerLeg"] = qx(110*e); r[f"{sd}Foot"] = qx(-50*e)
        r["Spine"] = qx(20*e); r["UpperChest"] = qx(25*e); r["Head"] = qx(35*e)
        return r, Vector((0, 0.05*e, -0.36*e))
    def charge(t):
        cr = s(math.pi*min(1, t/0.4)) if t < 0.4 else 0.0; lu = s(math.pi*max(0.0, (t - 0.3)/0.7))
        r = base_pose(); arm_swing(r, "Left", 50*lu); arm_swing(r, "Right", 50*lu)
        for sd in ("Left", "Right"): r[f"{sd}UpperLeg"] = qx(-30*cr); r[f"{sd}LowerLeg"] = qx(55*cr); r[f"{sd}Foot"] = qx(-25*cr)
        r["Spine"] = qx(25*lu + 10*cr); r["Head"] = qx(-15*lu)
        return r, Vector((0, -0.12*lu, -0.12*cr))
    def look(t):
        r = base_pose(); r["Head"] = qz(45*s(P2*t)); r["UpperChest"] = qz(12*s(P2*t)); return r, Vector()
    for nm, fr, fn in (("Idle", 60, idle), ("Walk", 32, walk), ("Run", 20, run), ("Attack", 30, attack), ("Hit", 16, hit),
                       ("TurnOff", 45, turnoff), ("Charge", 30, charge), ("Look", 60, look)):
        make_clip(arm, nm, fr, fn)
    arm.animation_data.action = bpy.data.actions["Idle"]

def security():
    reset(); col = bpy.data.collections.new("CHR_Anim_SecurityRobot"); bpy.context.scene.collection.children.link(col)
    J = joints(1.95); B, R = unity_bones(J); arm = make_armature("Rig", B, col)
    Pb, Pl = security_geometry(J, R)
    ob = build_object("QuadShell_Body", Pb, col, 0.5); ol = build_object("QuadShell_Legs", Pl, col, 0.5)
    skin(ob, arm); skin(ol, arm)
    bpy.context.view_layer.update()
    mn, mx = bounds([ob, ol])
    security_clips(arm)
    arm.animation_data.action = None                      # bind pose = T-pose rest for the Unity Humanoid avatar
    for pb in arm.pose.bones: pb.rotation_quaternion = Quaternion(); pb.location = Vector()
    bpy.context.scene.frame_set(0)
    export_fbx(os.path.join(OUT, "Animated/CHR_Anim_SecurityRobot.fbx"), [arm, ob, ol], anim=True, rig=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, "CHR_Anim_SecurityRobot.blend"), compress=True)
    report["CHR_Anim_SecurityRobot"] = {"tris": tri_count([ob, ol]), "min": mn, "max": mx, "bones": len(arm.data.bones), "actions": sorted(a.name for a in bpy.data.actions)}

# ---------------------------------------------------------------- heavy mech (static)
def heavy():
    reset(); col = bpy.data.collections.new("CHR_HeavyMech"); bpy.context.scene.collection.children.link(col); P = Part()
    # armoured hull with sloped glacis, cockpit sensor, belly
    plate(P, [(x, y, z) for x in (-0.62, 0.62) for (y, z) in ((-0.55, 1.95), (0.55, 1.95), (0.62, 1.3), (-0.75, 1.55), (-0.6, 1.25))] +
             [(x, -0.85, 1.62) for x in (-0.35, 0.35)], AR, None, bev=0.03, seg=3)
    plate(P, [(x, y, z) for x in (-0.5, 0.5) for (y, z) in ((-0.5, 1.3), (0.5, 1.3), (-0.4, 1.12), (0.4, 1.12))], GR, None, bev=0.02)
    plate(P, [(x, y, z) for x in (-0.3, 0.3) for (y, z) in ((-0.82, 1.58), (-0.84, 1.7), (-0.6, 1.78), (-0.62, 1.55))], GR, None, bev=0.02)
    plate(P, [(x, y, z) for x in (-0.26, 0.26) for (y, z) in ((-0.852, 1.64), (-0.86, 1.68), (-0.84, 1.68), (-0.835, 1.64))], RG, None, bev=0.004)
    for s in (-1, 1):
        P.add(b_cyl((s*0.2, -0.84, 1.59), (s*0.2, -0.88, 1.59), 0.03, seg=32), AG)
        plate(P, [(s*x, y, z) for x in (0.62, 0.66) for (y, z) in ((-0.5, 1.9), (0.5, 1.9), (0.55, 1.4), (-0.6, 1.5))], GR, None, bev=0.008)
        boxp(P, (s*0.665 - 0.003, -0.4, 1.7), (s*0.665 + 0.003, 0.4, 1.73), AG, None, bev=0.001)
    boxp(P, (-0.45, 0.4, 1.5), (0.45, 0.72, 1.92), GR, None, bev=0.025)                            # rear reactor
    for i in range(5): boxp(P, (-0.35 + i*0.16, 0.72, 1.58), (-0.27 + i*0.16, 0.73, 1.84), RG, None, bev=0.003)
    # shoulder cannon pods
    for s in (-1, 1):
        boxp(P, (s*0.32 - 0.17, -0.3, 1.95), (s*0.32 + 0.17, 0.45, 2.17), AR, None, bev=0.03)
        for dz in (2.02, 2.1):
            for dx in (-0.07, 0.07):
                P.add(b_cyl((s*0.32 + dx, -0.3, dz), (s*0.32 + dx, -0.85, dz), 0.034, seg=32), GR)
                P.add(b_cyl((s*0.32 + dx, -0.85, dz), (s*0.32 + dx, -0.9, dz), 0.042, seg=32), AR)
                P.add(b_cyl((s*0.32 + dx, -0.901, dz), (s*0.32 + dx, -0.9, dz), 0.024, seg=24), AG)
        boxp(P, (s*0.32 - 0.12, -0.6, 2.17), (s*0.32 + 0.12, -0.3, 2.2), GR, None, bev=0.01)
    # four armoured legs: hip actuator, thigh up/out to knee, shin down to a wide foot pad
    for sx in (-1, 1):
        for sy in (-1, 1):
            hip = Vector((sx*0.55, sy*0.45, 1.25)); knee = Vector((sx*1.0, sy*0.85, 1.42)); foot = Vector((sx*1.12, sy*1.0, 0.12))
            P.add(b_sphere(hip, 0.15, 24, 12), JT)
            P.add(b_cyl(hip, knee, 0.1, 0.085, seg=32), GR)
            limb_plate(P, hip.lerp(knee, 0.15), hip.lerp(knee, 0.85), 0.12, 0.1, 0.13, 0.11, 0.03, AR, None, bev=0.015)
            P.add(b_sphere(knee, 0.12, 24, 12), JT)
            P.add(b_cyl(knee, foot + Vector((0, 0, 0.1)), 0.085, 0.07, seg=32), GR)
            limb_plate(P, knee.lerp(foot, 0.1), knee.lerp(foot, 0.7), 0.13, 0.11, 0.14, 0.12, 0.04, AR, None, bev=0.015)
            P.add(b_cyl(hip + Vector((0, 0, -0.08)), knee.lerp(foot, 0.5) + Vector((0, 0, 0)), 0.025, seg=16), STL)   # hydraulic ram
            P.add(b_cyl(knee.lerp(foot, 0.35), knee.lerp(foot, 0.36), 0.095, seg=32), AG)
            plate(P, [(foot.x + x, foot.y + y, z) for x in (-0.18, 0.18) for y in (-0.2, 0.2) for z in (0.0, 0.08)] + [(foot.x, foot.y, 0.18)], GR, None, bev=0.025, seg=3)
            boxp(P, (foot.x - 0.19, foot.y - 0.21, 0.0), (foot.x + 0.19, foot.y + 0.21, 0.025), JT, None, bev=0.008)
    o = build_object("CHR_HeavyMech", P, col, 0.6)
    export_fbx(os.path.join(OUT, "CHR_HeavyMech.fbx"), [o])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, "CHR_HeavyMech.blend"), compress=True)
    mn, mx = bounds([o]); report["CHR_HeavyMech"] = {"tris": tri_count([o]), "min": mn, "max": mx}

for nm, fn in (("CHR_Anim_RangedEnemy", ranged), ("CHR_Anim_SecurityRobot", security), ("CHR_HeavyMech", heavy)):
    if not only or nm in only: fn()
print("JSON>" + json.dumps(report))
