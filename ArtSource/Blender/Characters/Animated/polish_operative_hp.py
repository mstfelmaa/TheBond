"""High-poly polish of the corporate operative's platinum hardware (in place).

Opens CHR_Anim_Operative_Corpo.blend (built by build_corpo_operative.py), replaces the
blocky OpTrim parts with crisp, chamfered high-detail versions, saves the .blend and
re-exports CHR_Anim_Operative.fbx with the same settings, object, mesh and bone names.

  * sleeve cuffs: a chamfered platinum band (48 segments) that hugs the sleeve end per angle
    instead of a thin floating ring sized to the widest sleeve vertex
  * chest clasps: rounded-rectangle plates with a chamfered face and a raised centre bar
  * belt buckle: rounded frame with a hole, chamfered edges and a centre prong
Every new vertex is skinned like the nearest coat / belt vertex, so it moves with the cloth.

blender -b --factory-startup <Corpo.blend> --python polish_operative_hp.py -- <CHR_Anim_Operative.fbx>
"""
import math
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.kdtree import KDTree

OUT_FBX = sys.argv[sys.argv.index("--") + 1]
MESH_NAME = "CHR_Anim_Operative_Mesh"
COAT, GEAR, TRIM = 0, 2, 3

obj = bpy.data.objects[MESH_NAME]
arm = bpy.data.objects["CharacterArmature"]
me = obj.data
tris0 = sum(len(p.vertices) - 2 for p in me.polygons)

bm = bmesh.new()
bm.from_mesh(me)
dl = bm.verts.layers.deform.verify()
uvl = bm.loops.layers.uv.active
bm.verts.ensure_lookup_table()
bm.faces.ensure_lookup_table()

# ------------------------------------------------------------------ find the old trim islands
trim_faces = [f for f in bm.faces if f.material_index == TRIM]
seen, islands = set(), []
for f in trim_faces:
    if f in seen:
        continue
    stack, isl = [f], []
    seen.add(f)
    while stack:
        g = stack.pop()
        isl.append(g)
        for v in g.verts:
            for h in v.link_faces:
                if h.material_index == TRIM and h not in seen:
                    seen.add(h)
                    stack.append(h)
    islands.append(isl)

info = []
for isl in islands:
    vs = {v for f in isl for v in f.verts}
    lo = Vector((min(v.co.x for v in vs), min(v.co.y for v in vs), min(v.co.z for v in vs)))
    hi = Vector((max(v.co.x for v in vs), max(v.co.y for v in vs), max(v.co.z for v in vs)))
    info.append({"verts": vs, "lo": lo, "hi": hi, "c": (lo + hi) / 2, "size": hi - lo})
cuffs = [i for i in info if abs(i["c"].x) > 0.3]
centre = sorted([i for i in info if abs(i["c"].x) <= 0.3], key=lambda i: i["c"].z)
buckle, clasps = centre[0], centre[1:]
print("TRIM islands=%d cuffs=%d clasps=%d buckle size=%s" % (len(info), len(cuffs), len(clasps), tuple(round(s, 3) for s in buckle["size"])))
assert len(cuffs) == 2 and len(clasps) == 3, "unexpected trim layout"

# KD trees of skinning donors (coat, belt)
def donor_tree(mat_index):
    vs = list({v for f in bm.faces if f.material_index == mat_index for v in f.verts})
    kd = KDTree(len(vs))
    for i, v in enumerate(vs):
        kd.insert(v.co, i)
    kd.balance()
    return kd, vs

coat_kd, coat_vs = donor_tree(COAT)
gear_kd, gear_vs = donor_tree(GEAR)

# sleeve-end samples for each cuff (taken before anything is deleted)
cuff_rings = []
for c in cuffs:
    xc = c["c"].x
    pts = [v.co.copy() for v in coat_vs if abs(v.co.x - xc) < 0.014]
    cy = sum(p.y for p in pts) / len(pts)
    cz = sum(p.z for p in pts) / len(pts)
    nb = 48
    rad = [0.0] * nb
    for p in pts:
        a = math.atan2(p.z - cz, p.y - cy) % (2 * math.pi)
        k = int(a / (2 * math.pi) * nb) % nb
        rad[k] = max(rad[k], math.hypot(p.y - cy, p.z - cz))
    for _ in range(nb):  # gap fill
        for k in range(nb):
            if rad[k] == 0.0:
                l, r = rad[(k - 1) % nb], rad[(k + 1) % nb]
                rad[k] = max(l, r)
    for _ in range(2):  # light smoothing
        rad = [0.25 * rad[(k - 1) % nb] + 0.5 * rad[k] + 0.25 * rad[(k + 1) % nb] for k in range(nb)]
    cuff_rings.append((xc, cy, cz, rad, 1 if xc > 0 else -1))

bmesh.ops.delete(bm, geom=list({v for i in info for v in i["verts"]}), context="VERTS")

# ------------------------------------------------------------------ helpers
new_faces = []


def add_part(verts, faces, kd, donors, uv_fn):
    bv = []
    for p in verts:
        v = bm.verts.new(p)
        _, idx, _ = kd.find(p)
        src = donors[idx]
        for g, w in src[dl].items():
            v[dl][g] = w
        bv.append(v)
    for fc in faces:
        try:
            f = bm.faces.new([bv[i] for i in fc])
        except ValueError:
            continue
        f.material_index = TRIM
        f.smooth = True
        for lp in f.loops:
            lp[uvl].uv = uv_fn(lp.vert.co)
        new_faces.append(f)
    return bv


def rounded_rect(w, h, r, seg=6):
    """Counter-clockwise outline (u, v) of a w x h rectangle with corner radius r."""
    pts = []
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for s in range(seg + 1):
            a = math.radians(a0 + 90 * s / seg)
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def offset_outline(pts, d):
    """Move an outline outward (d > 0) or inward (d < 0) along its vertex normals."""
    n = len(pts)
    out = []
    for i in range(n):
        p0, p1, p2 = Vector(pts[i - 1]), Vector(pts[i]), Vector(pts[(i + 1) % n])
        t = (p2 - p0).normalized()
        nrm = Vector((t.y, -t.x))
        out.append(tuple(p1 + nrm * d))
    return out


def loft(rings, closed_loop=True):
    """rings: list of point lists with equal counts -> (verts, quad faces) between consecutive rings."""
    verts, faces = [], []
    m = len(rings[0])
    for r in rings:
        verts += r
    for j in range(len(rings) - 1):
        for k in range(m if closed_loop else m - 1):
            a, b = j * m + k, j * m + (k + 1) % m
            faces.append((a, b, b + m, a + m))
    return verts, faces


def plate(center, w, h, r, t, chamfer, frame_hole=None, normal=Vector((0, -1, 0))):
    """Chamfered rounded plate (optionally a frame with a rounded hole) facing `normal`."""
    up = Vector((0, 0, 1))
    side = up.cross(normal).normalized()  # u axis
    vax = normal.cross(side).normalized()  # v axis

    def to3(u, v, d):
        return Vector(center) + side * u + vax * v + normal * d

    outer = rounded_rect(w, h, r)
    o_ch = offset_outline(outer, -chamfer)
    rings = [[to3(u, v, 0.0) for u, v in outer], [to3(u, v, t - chamfer) for u, v in outer],
             [to3(u, v, t) for u, v in o_ch]]
    verts, faces = loft(rings)
    m = len(outer)
    if frame_hole is None:
        top0 = 2 * m
        faces.append(tuple(range(top0, top0 + m)))
        faces.append(tuple(reversed(range(0, m))))
    else:
        hw, hh = frame_hole
        inner = rounded_rect(hw, hh, max(r * 0.6, 0.002))
        i_ch = offset_outline(inner, chamfer)
        base = len(verts)
        irings = [[to3(u, v, t) for u, v in i_ch], [to3(u, v, t - chamfer) for u, v in inner], [to3(u, v, 0.0) for u, v in inner]]
        iv, ifc = loft(irings)
        verts += iv
        faces += [tuple(i + base for i in fc) for fc in ifc]
        # top ring between outer chamfer edge and inner chamfer edge, bottom ring between bases
        for k in range(m):
            k1 = (k + 1) % m
            faces.append((2 * m + k, 2 * m + k1, base + k1, base + k))
            faces.append((k1, k, base + 2 * m + k, base + 2 * m + k1))
    # make every face point outward from the plate centre
    fixed = []
    for fc in faces:
        a, b, c = verts[fc[0]], verts[fc[1]], verts[fc[2]]
        n = (b - a).cross(c - a)
        cen = sum((verts[i] for i in fc), Vector()) / len(fc)
        mid = Vector(center) + normal * (t * 0.5)
        fixed.append(fc if n.dot(cen - mid) >= 0 or frame_hole is not None else tuple(reversed(fc)))
    return verts, fixed


metric_uv = lambda p: (p.x + p.y, p.z)

# ------------------------------------------------------------------ cuffs
for xc, cy, cz, rad, sx in cuff_rings:
    w, t, c, gap = 0.036, 0.0075, 0.0025, 0.0015
    prof = [(-w / 2, -0.002), (-w / 2, t - c), (-w / 2 + c, t), (-0.004, t), (-0.0025, t + 0.0012),
            (0.0025, t + 0.0012), (0.004, t), (w / 2 - c, t), (w / 2, t - c), (w / 2, -0.002)]
    nb = len(rad)
    rings = []
    for dx, dr in prof:
        ring = []
        for k in range(nb):
            a = (k + 0.5) / nb * 2 * math.pi
            rr = rad[k] + gap + dr
            ring.append(Vector((xc - sx * 0.004 + sx * dx, cy + rr * math.cos(a), cz + rr * math.sin(a))))
        rings.append(ring)
    rings.append(rings[0])  # close the profile (inner face)
    verts, faces = loft(rings)
    if sx < 0:
        faces = [tuple(reversed(f)) for f in faces]
    # outward check on the top ring: normals must point away from the sleeve axis
    a, b, cc = verts[faces[2 * nb][0]], verts[faces[2 * nb][1]], verts[faces[2 * nb][2]]
    nrm = (b - a).cross(cc - a)
    radial = Vector((0, a.y - cy, a.z - cz))
    if nrm.dot(radial) < 0:
        faces = [tuple(reversed(f)) for f in faces]
    add_part(verts, faces, coat_kd, coat_vs, lambda p: (p.x * 5.0, (math.atan2(p.z, p.y) % 6.283) * 0.03))

# ------------------------------------------------------------------ clasps
for c in clasps:
    cen = Vector((c["c"].x, c["lo"].y + 0.001, c["c"].z))
    verts, faces = plate(cen, 0.046, 0.014, 0.0055, 0.0075, 0.002)
    add_part(verts, faces, coat_kd, coat_vs, metric_uv)
    bar_c = cen + Vector((0, -0.0075, 0))
    verts, faces = plate(bar_c, 0.026, 0.0035, 0.0015, 0.0025, 0.0009)
    add_part(verts, faces, coat_kd, coat_vs, metric_uv)

# ------------------------------------------------------------------ buckle
cen = Vector((buckle["c"].x, buckle["lo"].y + 0.002, buckle["c"].z))
verts, faces = plate(cen, 0.074, 0.046, 0.009, 0.010, 0.0028, frame_hole=(0.046, 0.022))
add_part(verts, faces, gear_kd, gear_vs, metric_uv)
verts, faces = plate(cen + Vector((0, -0.002, 0)), 0.042, 0.006, 0.0025, 0.006, 0.0015)
add_part(verts, faces, gear_kd, gear_vs, metric_uv)

bmesh.ops.recalc_face_normals(bm, faces=new_faces)
# crisp silhouette edges, soft chamfers: mark only edges sharper than 60 degrees as sharp
new_edges = {e for f in new_faces for e in f.edges}
for e in new_edges:
    if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(60):
        e.smooth = False

bm.to_mesh(me)
bm.free()
me.update()
bpy.context.view_layer.update()

tris = sum(len(p.vertices) - 2 for p in me.polygons)
zs = [v.co.z for v in me.vertices]
print("POLISHED %s tris %d -> %d height=%.3f zmin=%.4f mats=%s" % (MESH_NAME, tris0, tris, max(zs) - min(zs), min(zs), [m.name for m in me.materials]))

bpy.ops.wm.save_mainfile(compress=True)
bpy.ops.object.select_all(action="DESELECT")
arm.select_set(True)
obj.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT_FBX, use_selection=True, object_types={"ARMATURE", "MESH"},
    axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
    add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE", use_armature_deform_only=False)
print("EXPORT_OK", OUT_FBX)
