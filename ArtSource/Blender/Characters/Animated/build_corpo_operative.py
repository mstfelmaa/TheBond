"""Corporate operative ("High-Tech Corpo") for TheBond -> Assets/Models/Characters/Animated/CHR_Anim_Operative.fbx

Base: Quaternius "Universal Base Characters" (Standard, CC0 1.0), Superhero_Female_FullBody
(Humanoid rig, Universal Animation Library compatible), Hair_Buns and Eyebrows_Female.
On top of it this script tailors original clothing geometry:
  * inner suit, gloves and boots: material regions on the body itself (boots/gloves pushed out a little)
  * coat body + sleeves: an offset, smoothed shell of the torso/arms, skinned like the body
  * long A-line coat skirt (front opening, back vent, soft folds) skinned to pelvis/thighs
  * high stand collar, belt + buckle, chest clasps and sleeve cuffs
Everything is joined into ONE skinned mesh named CHR_Anim_Operative_Mesh under the armature
"CharacterArmature", so Unity keeps the fileIDs that Player.prefab already references.

blender -b --factory-startup --python build_corpo_operative.py -- <ubc_standard_dir> <out.fbx> <out.blend>
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

UBC, OUT_FBX, OUT_BLEND = sys.argv[sys.argv.index("--") + 1:][:3]
TARGET_H = 1.87
MESH_NAME = "CHR_Anim_Operative_Mesh"
ARM_NAME = "CharacterArmature"

PALETTE = {  # Blender preview colours only; Unity uses the M_Anim_Op_* materials
    "OpCoat": (0.80, 0.76, 0.68, 0.0, 0.5),
    "OpUndersuit": (0.03, 0.03, 0.035, 0.0, 0.5),
    "OpGear": (0.012, 0.012, 0.014, 0.0, 0.35),
    "OpTrim": (0.80, 0.73, 0.60, 1.0, 0.3),
    "OpSkin": (0.75, 0.55, 0.45, 0.0, 0.6),
    "OpHair": (0.05, 0.035, 0.03, 0.0, 0.5),
    "OpEyes": (0.9, 0.9, 0.9, 0.0, 0.2),
}


def mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    r, g, b, metal, rough = PALETTE[name]
    m = bpy.data.materials.new(name)
    m.diffuse_color = (r, g, b, 1)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (r, g, b, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    return m


def select_only(objs, active=None):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]


# ------------------------------------------------------------------ import + clean
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(UBC, "Base Characters", "Unity", "Superhero_Female_FullBody.fbx"))
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
before = set(bpy.context.scene.objects)
bpy.ops.import_scene.fbx(filepath=os.path.join(UBC, "Hairstyles", "Rigged to Head Bone", "FBX (Unity)", "Hair_Buns.fbx"))
new = set(bpy.context.scene.objects) - before
hair = next(o for o in new if o.type == "MESH")
for o in new:
    if o.type == "ARMATURE":
        mw = hair.matrix_world.copy()
        hair.parent = arm
        hair.matrix_world = mw
        for md in hair.modifiers:
            if md.type == "ARMATURE":
                md.object = arm
        bpy.data.objects.remove(o)
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
for o in bpy.context.scene.objects:
    if o.animation_data:
        o.animation_data_clear()
for pb in arm.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.scale = (1, 1, 1)
arm.name = ARM_NAME
arm.data.name = ARM_NAME
body = bpy.data.objects["Superhero_Female"]
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]

# ------------------------------------------------------------------ orientation, scale, ground
# The source faces +Y in Blender; TheBond characters face -Y (= +Z in Unity after export).
arm.rotation_euler = (0, 0, 0)
bpy.context.view_layer.update()


def zrange(objs):
    lo, hi = 1e9, -1e9
    for m in objs:
        for v in m.data.vertices:
            z = (m.matrix_world @ v.co).z
            lo, hi = min(lo, z), max(hi, z)
    return lo, hi


lo, hi = zrange(meshes)
s = TARGET_H / (hi - lo)
arm.scale = (s, s, s)
select_only([arm] + meshes, arm)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
bpy.context.view_layer.update()
lo, _ = zrange(meshes)
arm.location.z -= lo
bpy.context.view_layer.update()
select_only([arm] + meshes, arm)
bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
bpy.context.view_layer.update()
for m in meshes:  # meshes must sit at identity under the armature
    if m.matrix_world != m.matrix_basis or any(abs(c) > 1e-6 for c in m.location):
        print("WARN mesh transform", m.name, m.location)


def bone_head(name):
    return arm.matrix_world @ arm.data.bones[name].head_local


Z_SHOULDER = bone_head("upperarm_r").z
Z_BELT = bone_head("spine_01").z - 0.02
Z_HEM = 0.34
Z_BOOT = 0.40
HAND_X = abs(bone_head("hand_l").x)
print("ANATOMY shoulder=%.3f belt=%.3f handx=%.3f pelvis=%.3f" % (Z_SHOULDER, Z_BELT, HAND_X, bone_head("pelvis").z))

# ------------------------------------------------------------------ materials on the source meshes
for o in meshes:
    for i, slot in enumerate(o.material_slots):
        n = slot.material.name if slot.material else ""
        if n.startswith("MI_Hair"):
            o.material_slots[i].material = mat("OpHair")
        elif n.startswith("MI_Eyes"):
            o.material_slots[i].material = mat("OpEyes")
    for uv in [u for u in o.data.uv_layers if u.name != "UVMap"]:
        o.data.uv_layers.remove(uv)

SKIN, SUIT, GEAR = 0, 1, 2
body.data.materials.clear()
for n in ("OpSkin", "OpUndersuit", "OpGear"):
    body.data.materials.append(mat(n))
gname = {g.index: g.name for g in body.vertex_groups}


def dominant(v):
    best, bw = None, -1
    for g in v.groups:
        if g.weight > bw:
            best, bw = gname[g.group], g.weight
    return best or ""


HAND = ("hand_", "index_", "middle_", "ring_", "pinky_", "thumb_")
vreg, vdom = [], []
for v in body.data.vertices:
    d = dominant(v)
    vdom.append(d)
    if d == "Head":
        vreg.append(SKIN)
    elif d.startswith(HAND) or d.startswith(("foot_", "ball_")) or (d.startswith("calf_") and v.co.z < Z_BOOT):
        vreg.append(GEAR)
    else:
        vreg.append(SUIT)
for p in body.data.polygons:
    regs = [vreg[i] for i in p.vertices]
    p.material_index = max(set(regs), key=regs.count)

bm = bmesh.new()
bm.from_mesh(body.data)
bm.verts.ensure_lookup_table()
bm.normal_update()
for v in bm.verts:  # boots get a little volume, gloves a hair
    d = vdom[v.index]
    if vreg[v.index] == GEAR:
        v.co += v.normal * (0.0015 if d.startswith(HAND) else 0.005)
        v.co.z = max(v.co.z, 0.0)
# UVs of suit/gear faces -> metres (tiling textures; Unity sets the repeat)
uvl = bm.loops.layers.uv["UVMap"]
a3 = auv = 0.0
for f in bm.faces:
    if f.material_index != SKIN:
        a3 += f.calc_area()
        auv += abs(sum((l[uvl].uv.x * l.link_loop_next[uvl].uv.y - l.link_loop_next[uvl].uv.x * l[uvl].uv.y) for l in f.loops)) * 0.5
M_PER_UV = math.sqrt(a3 / max(auv, 1e-9))
for f in bm.faces:
    if f.material_index != SKIN:
        for l in f.loops:
            l[uvl].uv *= M_PER_UV
bm.to_mesh(body.data)
bm.free()
print("BODY uv metres per unit %.3f" % M_PER_UV)

# ------------------------------------------------------------------ coat body + sleeves (offset shell)
TORSO = {"pelvis", "spine_01", "spine_02", "spine_03", "clavicle_l", "clavicle_r",
         "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r"}
coat = body.copy()
coat.data = body.data.copy()
coat.name = "CoatTop"
bpy.context.collection.objects.link(coat)
coat.data.materials.clear()
coat.data.materials.append(mat("OpCoat"))
bm = bmesh.new()
bm.from_mesh(coat.data)
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()
OI = bm.verts.layers.int.new("oi")
for v in bm.verts:
    v[OI] = v.index
keep_v = set()
for v in bm.verts:
    d = vdom[v.index]
    if d in TORSO and v.co.z > Z_BELT - 0.035 and abs(v.co.x) < HAND_X - 0.05:
        keep_v.add(v.index)
dead = [f for f in bm.faces if not all(v.index in keep_v for v in f.verts) or vreg[f.verts[0].index] == SKIN]
bmesh.ops.delete(bm, geom=dead, context="FACES")
loose = [v for v in bm.verts if not v.link_faces]
bmesh.ops.delete(bm, geom=loose, context="VERTS")
bm.normal_update()
orig = {v: (v.co.copy(), v.normal.copy()) for v in bm.verts}
for v in bm.verts:
    co, n = orig[v]
    d = vdom[v[OI]]
    sleeve = d.startswith(("upperarm", "lowerarm")) and abs(co.x) > 0.20
    off = 0.013 if sleeve else 0.021
    # structured shoulders: extra, squared volume over the deltoid / clavicle
    if abs(co.x) > 0.10 and abs(co.x) < 0.30 and co.z > Z_SHOULDER - 0.07:
        k = max(0.0, 1.0 - abs(abs(co.x) - 0.20) / 0.10)
        off += 0.014 * k
        v.co.z += 0.006 * k
    v.co += n * off
# front drape: the fabric falls from the bust line toward the belt instead of following the under-bust
front = [v for v in bm.verts if vdom[v[OI]] in ("pelvis", "spine_01", "spine_02", "spine_03")
         and v.co.y < 0.0 and Z_BELT - 0.04 < v.co.z < Z_SHOULDER]
new_y = {}
for v in front:
    env = min((u.co.y for u in front if abs(u.co.x - v.co.x) < 0.03 and v.co.z <= u.co.z <= v.co.z + 0.30),
              default=v.co.y)
    if env < v.co.y:
        t = min(1.0, max(0.0, (v.co.z - (Z_BELT - 0.03)) / 0.12))  # ease back in at the belt
        new_y[v] = v.co.y + (env - v.co.y) * 0.95 * t
for v, y in new_y.items():
    v.co.y = y
for _ in range(14):  # tailored, clean surface instead of anatomy
    bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if not v.is_boundary], factor=0.5,
                          use_axis_x=True, use_axis_y=True, use_axis_z=True)
for v in bm.verts:  # never sink below the body after smoothing
    co, n = orig[v]
    depth = (v.co - co).dot(n)
    if depth < 0.010:
        v.co += n * (0.010 - depth)
uvl = bm.loops.layers.uv["UVMap"]
for f in bm.faces:
    f.material_index = 0
    f.smooth = True
bm.to_mesh(coat.data)
bm.free()


# ------------------------------------------------------------------ helpers for built geometry
def body_band(z0, z1, doms=None, xmax=None):
    pts = []
    for v in body.data.vertices:
        if z0 <= v.co.z <= z1 and (doms is None or vdom[v.index] in doms) and (xmax is None or abs(v.co.x) <= xmax):
            pts.append(v.co.copy())
    return pts


def make_obj(name, verts, faces, uvs, weights, material, smooth=True, solidify=0.0):
    """verts: list of Vector; faces: list of index tuples; uvs: per-face list of (u, v) per corner;
    weights: per-vertex dict {group: weight}."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    uv = me.uv_layers.new(name="UVMap")
    li = 0
    for pi, p in enumerate(me.polygons):
        for k, _ in enumerate(p.loop_indices):
            uv.data[p.loop_start + k].uv = uvs[pi][k]
    me.materials.append(mat(material))
    for p in me.polygons:
        p.use_smooth = smooth
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    groups = {}
    for vi, wd in enumerate(weights):
        for g, w in wd.items():
            if w <= 0:
                continue
            if g not in groups:
                groups[g] = o.vertex_groups.new(name=g)
            groups[g].add([vi], w, "REPLACE")
    if solidify:
        md = o.modifiers.new("Solidify", "SOLIDIFY")
        md.thickness = solidify
        md.offset = 0.0
        md.use_even_offset = True
        md.use_rim = True
        select_only([o])
        bpy.ops.object.modifier_apply(modifier=md.name)
    return o


def smoothstep(a, b, x):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def ring_strips(levels, segs, section, gaps, weight_fn, fold_fn=None):
    """Rings around the vertical axis, split into strips (openings) by `gaps`.
    section(z) -> (cy, rx, ry); gaps(z) -> list of (theta_start, theta_end[, radius_scale]) strips;
    weight_fn(p, theta, strip_index); front = -Y."""
    verts, faces, uvs, weights = [], [], [], []
    strips = len(gaps(levels[0]))
    for si in range(strips):
        grid = []
        for li, z in enumerate(levels):
            sec = section(z)
            cy = sec[0]
            rfun = sec[1] if callable(sec[1]) else (lambda th, rx=sec[1], ry=sec[2]: (rx, ry))
            g = gaps(z)[si]
            t0, t1, rs = g[0], g[1], (g[2] if len(g) > 2 else 1.0)
            row, arc, prev = [], 0.0, None
            for k in range(segs + 1):
                th = t0 + (t1 - t0) * k / segs
                f = (fold_fn(z, th) if fold_fn else 1.0) * rs
                rx, ry = rfun(th)
                p = Vector((rx * f * math.cos(th), cy + ry * f * math.sin(th), z))
                if prev is not None:
                    arc += (p - prev).length
                prev = p
                verts.append(p)
                weights.append(weight_fn(p, th, si))
                row.append((len(verts) - 1, arc, z))
            grid.append(row)
        for li in range(len(levels) - 1):
            for k in range(segs):
                a, b = grid[li][k], grid[li][k + 1]
                c, d = grid[li + 1][k + 1], grid[li + 1][k]
                faces.append((a[0], d[0], c[0], b[0]))
                uvs.append([(a[1], a[2]), (d[1], d[2]), (c[1], c[2]), (b[1], b[2])])
    return verts, faces, uvs, weights


# ------------------------------------------------------------------ coat skirt
LEGS = {"pelvis", "thigh_l", "thigh_r", "calf_l", "calf_r", "spine_01"}
N_LEV = 18
levels = [Z_BELT + 0.01 - (Z_BELT + 0.01 - Z_HEM) * i / (N_LEV - 1) for i in range(N_LEV)]
band_all = body_band(Z_HEM - 0.05, Z_BELT + 0.05, LEGS)
SK_CY = sum(p.y for p in band_all) / len(band_all)
NB = 72


def polar_profile(pts, cy):
    """Max radius of the points per angle bin around (0, cy), gap-filled and smoothed."""
    r = [None] * NB
    for p in pts:
        th = math.atan2(p.y - cy, p.x)
        d = math.hypot(p.x, p.y - cy)
        for db in (-1, 0, 1):
            b = (int(round(th / (2 * math.pi) * NB)) + db) % NB
            r[b] = d if r[b] is None else max(r[b], d)
    known = [i for i in range(NB) if r[i] is not None]
    for i in range(NB):
        if r[i] is None:
            a = max((k for k in known if k < i), default=known[-1] - NB)
            b = min((k for k in known if k > i), default=known[0] + NB)
            ra, rb = r[a % NB], r[b % NB]
            r[i] = ra + (rb - ra) * (i - a) / (b - a)
    for _ in range(6):
        r = [(r[i - 1] + 2 * r[i] + r[(i + 1) % NB]) / 4 for i in range(NB)]
    return r


def profile_fn(prof, extra=0.0):
    def f(th):
        x = (th / (2 * math.pi) * NB) % NB
        i = int(math.floor(x))
        t = x - i
        r = prof[i % NB] * (1 - t) + prof[(i + 1) % NB] * t + extra
        return (r, r)
    return f


sections, prev = {}, None
for z in levels:
    prof = polar_profile(body_band(z - 0.03, z + 0.03, LEGS), SK_CY)
    t = max(0.0, (Z_BELT - z) / (Z_BELT - Z_HEM))
    prof = [r + 0.020 + 0.085 * t ** 1.2 for r in prof]
    if prev:  # A-line: never narrower going down
        prof = [max(a, b) for a, b in zip(prof, prev)]
    prev = prof
    sections[z] = (SK_CY, profile_fn(prof))
Z_OPEN, Z_VENT = 0.86, 0.62


def skirt_gaps(z):
    # wrap front: the left panel (+X) overlaps the right one by 0.10 rad and opens below Z_OPEN
    op = 0.0 if z > Z_OPEN else 0.27 * smoothstep(Z_OPEN, Z_HEM, z) ** 0.8
    gv = 0.004 if z > Z_VENT else 0.004 + 0.05 * smoothstep(Z_VENT, Z_HEM, z)
    return [(-math.pi / 2 - 0.10 + op, math.pi / 2 - gv, 1.014),
            (math.pi / 2 + gv, 3 * math.pi / 2 + 0.10 - op, 1.0)]


def skirt_w(p, th, si):
    a = smoothstep(0.95, 0.72, p.z)  # 0 at the waist (pelvis) -> 1 at the knees (thighs)
    left = 1.0 if si == 0 else 0.0
    return {"pelvis": 1 - a, "thigh_l": a * left, "thigh_r": a * (1 - left)}


def skirt_fold(z, th):
    t = max(0.0, (Z_BELT - z) / (Z_BELT - Z_HEM))
    return 1 + 0.035 * t ** 1.5 * math.sin(7 * th + 0.6) + 0.014 * t * math.sin(13 * th + 1.7)


v, f, u, w = ring_strips(levels, 28, lambda z: sections[min(sections, key=lambda k: abs(k - z))],
                         skirt_gaps, skirt_w, skirt_fold)
skirt = make_obj("CoatSkirt", v, f, u, w, "OpCoat", solidify=0.008)

# ------------------------------------------------------------------ high stand collar
neck = [p for p in body_band(1.0, 3.0, {"neck_01"})]
ncy = sum(p.y for p in neck) / len(neck)
nr = sum(math.hypot(p.x, p.y - ncy) for p in neck) / len(neck)
Z_C0, Z_C1 = Z_SHOULDER - 0.04, bone_head("Head").z - 0.015
c_levels = [Z_C0 + (Z_C1 - Z_C0) * i / 5 for i in range(6)]


def collar_section(z):
    t = (z - Z_C0) / (Z_C1 - Z_C0)
    r = nr + 0.050 - 0.012 * t + 0.010 * t * t
    return (ncy + 0.004, r, r * 1.05)


def collar_gaps(z):
    t = (z - Z_C0) / (Z_C1 - Z_C0)
    g = 0.14 + 0.20 * t
    return [(-math.pi / 2 + g, 3 * math.pi / 2 - g)]


def collar_w(p, th, si):
    t = (p.z - Z_C0) / (Z_C1 - Z_C0)
    return {"spine_03": 1 - 0.45 * t, "neck_01": 0.45 * t}


def collar_fold(z, th):  # taller at the back, lower at the front
    return 1.0


v, f, u, w = ring_strips(c_levels, 30, collar_section, collar_gaps, collar_w, collar_fold)
for i, p in enumerate(v):
    t = (p.z - Z_C0) / (Z_C1 - Z_C0)
    back = (p.y - ncy) / max(nr * 2, 1e-3)  # + toward the back
    p.z += 0.025 * t * back
collar = make_obj("CoatCollar", v, f, u, w, "OpCoat", solidify=0.008)

# ------------------------------------------------------------------ belt, buckle, clasps, cuffs
top_prof = sections[levels[0]][1]
bcy = SK_CY
bry = top_prof(-math.pi / 2)[0]
belt_levels = [Z_BELT + 0.026, Z_BELT - 0.026]
v, f, u, w = ring_strips(belt_levels, 48, lambda z: (bcy, lambda th: tuple(r + 0.006 for r in top_prof(th))),
                         lambda z: [(-math.pi / 2, 3 * math.pi / 2)],
                         lambda p, th, si: {"pelvis": 0.5, "spine_01": 0.5})
belt = make_obj("CoatBelt", v, f, u, w, "OpGear", smooth=True, solidify=0.006)
# belt top: closes the waist between the coat body and the skirt (seen from the 45-degree camera)
zt = Z_BELT + 0.026
inner = polar_profile([coat.matrix_world @ vv.co for vv in coat.data.vertices if abs(vv.co.z - zt) < 0.02], SK_CY)
inner_fn = profile_fn([r - 0.004 for r in inner])
outer_fn = lambda th: tuple(r + 0.006 for r in top_prof(th))
verts, faces, uvs, weights = [], [], [], []
n = 72
for k in range(n):
    th = -math.pi / 2 + 2 * math.pi * k / n
    for fn in (inner_fn, outer_fn):
        r = fn(th)[0]
        verts.append(Vector((r * math.cos(th), SK_CY + r * math.sin(th), zt)))
        weights.append({"pelvis": 0.5, "spine_01": 0.5})
for k in range(n):
    a0, a1 = 2 * k, 2 * k + 1
    b0, b1 = 2 * ((k + 1) % n), 2 * ((k + 1) % n) + 1
    faces.append((a0, a1, b1, b0))
    uvs.append([(verts[i].x, verts[i].y) for i in (a0, a1, b1, b0)])
parts_belt_top = make_obj("CoatBeltTop", verts, faces, uvs, weights, "OpGear", smooth=False, solidify=0.004)


def box_obj(name, center, size, material, weights):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for vv in bm.verts:
        vv.co = Vector((vv.co.x * size[0], vv.co.y * size[1], vv.co.z * size[2])) + Vector(center)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    verts = [vv.co.copy() for vv in me.vertices]
    faces = [tuple(p.vertices) for p in me.polygons]
    uvs = [[(verts[i].x + verts[i].y, verts[i].z) for i in fc] for fc in faces]
    bpy.data.meshes.remove(me)
    return make_obj(name, verts, faces, uvs, [weights] * len(verts), material, smooth=False)


parts = [coat, skirt, collar, belt, parts_belt_top]


def shoe(side):
    """Clean closed-toe boot foot: convex hull of the foot/toe vertices, pushed out a little."""
    src = [v for v in body.data.vertices if vdom[v.index] in ("foot_" + side, "ball_" + side) and v.co.z < 0.13]
    bm = bmesh.new()
    vs = [bm.verts.new(v.co) for v in src]
    res = bmesh.ops.convex_hull(bm, input=vs)
    dead = {g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)}
    bmesh.ops.delete(bm, geom=list(dead), context="VERTS")
    bm.normal_update()
    bgn = {g.index: g.name for g in body.vertex_groups}
    verts, weights, index = [], [], {}
    for v, s in zip(vs, src):
        if not v.is_valid:
            continue
        p = v.co + v.normal * 0.004
        p.z = max(p.z, 0.0)
        index[v] = len(verts)
        verts.append(p)
        weights.append({bgn[g.group]: g.weight for g in s.groups})
    faces = [tuple(index[v] for v in f.verts) for f in bm.faces]
    uvs = [[(verts[i].x + verts[i].y, verts[i].z) for i in fc] for fc in faces]
    bm.free()
    return make_obj("Boot_" + side, verts, faces, uvs, weights, "OpGear", smooth=True)


parts += [shoe("l"), shoe("r")]
parts.append(box_obj("Buckle", (0.0, bcy - bry - 0.012, Z_BELT), (0.07, 0.014, 0.042), "OpTrim",
                     {"pelvis": 0.5, "spine_01": 0.5}))
coat_pts = [(coat.matrix_world @ vv.co, vv) for vv in coat.data.vertices]
cg = {g.index: g.name for g in coat.vertex_groups}
for i, zc in enumerate((Z_BELT + 0.10, Z_BELT + 0.19, Z_BELT + 0.28)):
    cand = [(p, vv) for p, vv in coat_pts if abs(p.x - 0.045) < 0.02 and abs(p.z - zc) < 0.02]
    p, vv = min(cand, key=lambda c: c[0].y)
    wts = {cg[g.group]: g.weight for g in vv.groups}
    parts.append(box_obj("Clasp_%d" % i, (p.x, p.y - 0.005, p.z), (0.045, 0.010, 0.013), "OpTrim", wts))
for side, sx in (("l", 1), ("r", -1)):
    xc = sx * (HAND_X - 0.06)
    pts = [p for p, vv in coat_pts if abs(p.x - xc) < 0.012]
    cy = sum(p.y for p in pts) / len(pts)
    cz = sum(p.z for p in pts) / len(pts)
    r = max(math.hypot(p.y - cy, p.z - cz) for p in pts) + 0.004
    verts, faces, uvs, weights = [], [], [], []
    n = 24
    for j, x in enumerate((xc - sx * 0.012, xc + sx * 0.008)):
        for k in range(n):
            a = 2 * math.pi * k / n
            verts.append(Vector((x, cy + r * math.cos(a), cz + r * math.sin(a))))
            q = verts[-1]  # skin like the nearest sleeve vertex so the cuff stays on the sleeve end
            _, vv = min(coat_pts, key=lambda c: (c[0] - q).length_squared)
            weights.append({cg[g.group]: g.weight for g in vv.groups})
    for k in range(n):
        a, b, c, d = k, (k + 1) % n, n + (k + 1) % n, n + k
        faces.append((a, b, c, d) if sx > 0 else (a, d, c, b))
        uvs.append([(k / n * 0.2, 0), ((k + 1) / n * 0.2, 0), ((k + 1) / n * 0.2, 0.02), (k / n * 0.2, 0.02)])
    parts.append(make_obj("Cuff_" + side, verts, faces, uvs, weights, "OpTrim", solidify=0.004))

# ------------------------------------------------------------------ join into one skinned mesh
for o in parts:
    o.parent = arm
select_only([body] + [m for m in meshes if m is not body] + parts, body)
bpy.ops.object.join()
mesh = bpy.context.active_object
mesh.name = MESH_NAME
mesh.data.name = MESH_NAME
# merge material slots that share a material (joined meshes bring duplicates)
order = ["OpCoat", "OpUndersuit", "OpGear", "OpTrim", "OpSkin", "OpHair", "OpEyes"]
remap = {i: order.index(s.material.name) for i, s in enumerate(mesh.material_slots)}
target = [remap[p.material_index] for p in mesh.data.polygons]
mesh.data.materials.clear()
for n in order:
    mesh.data.materials.append(mat(n))
mesh.data.polygons.foreach_set("material_index", target)
mesh.data.update()
for md in mesh.modifiers:
    if md.type == "ARMATURE":
        md.object = arm
bpy.context.view_layer.update()

# ------------------------------------------------------------------ report, save, export
lo, hi = zrange([mesh])
xs = [v.co.x for v in mesh.data.vertices]
ys = [v.co.y for v in mesh.data.vertices]
tris = sum(len(p.vertices) - 2 for p in mesh.data.polygons)
print("BUILT %s height=%.3f zmin=%.4f x=%.3f..%.3f y=%.3f..%.3f tris=%d verts=%d mats=%s bones=%d" % (
    MESH_NAME, hi - lo, lo, min(xs), max(xs), min(ys), max(ys), tris, len(mesh.data.vertices),
    [m.name for m in mesh.data.materials], len(arm.data.bones)))
os.makedirs(os.path.dirname(OUT_BLEND), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND, compress=True)
select_only([arm, mesh], arm)
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
    axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
    add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE", use_armature_deform_only=False)
print("EXPORT_OK", OUT_FBX)
