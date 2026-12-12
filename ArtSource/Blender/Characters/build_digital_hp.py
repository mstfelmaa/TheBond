"""TheBond - high-detail digital enemies (replaces the pass-2 blockouts in place).

Builds CHR_EnemyDigital and CHR_EnemyDigital_Fast as crisp, chamfered, layered
crystalline sci-fi entities. Original procedural work, no external assets.

  blender -b --factory-startup --python build_digital_hp.py -- <repo_root> [CHR_EnemyDigital] [CHR_EnemyDigital_Fast]

Kept identical to the blockouts, so prefabs, GUIDs and gameplay sizes keep working:
  * object name = file name, mesh name = <name>_Mesh, one joined mesh
  * material slot ORDER (prefabs map materials by slot index):
      CHR_EnemyDigital       0 M_PurpleGlow, 1 M_PurpleDark
      CHR_EnemyDigital_Fast  0 M_MagentaGlow, 1 M_PurpleDark, 2 M_PurpleGlow
  * pivot on the ground at (0, 0, 0), faces -Y in Blender (= +Z in Unity), Z up, metres
  * same overall size (digital ~1.6 x 1.8 x 2.1 m, fast ~1.3 x 1.5 x 1.4 m)

Every part gets a Bevel modifier (angle-limited, 2 segments, hardened normals) that is
applied before joining: sharp facets with soft highlight edges, no blocky shading.
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

PALETTE = {
    "M_PurpleDark": ((0.08, 0.03, 0.14), 0.4, 0.4, 0.0),
    "M_PurpleGlow": ((0.55, 0.10, 1.0), 0.0, 0.3, 4.0),
    "M_MagentaGlow": ((1.0, 0.05, 0.65), 0.0, 0.3, 4.0),
}
SLOTS = {
    "CHR_EnemyDigital": ["M_PurpleGlow", "M_PurpleDark"],
    "CHR_EnemyDigital_Fast": ["M_MagentaGlow", "M_PurpleDark", "M_PurpleGlow"],
}
TILE_M = {"CHR_EnemyDigital": 1.0, "CHR_EnemyDigital_Fast": 0.5}
PARTS = []


def mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    rgb, metal, rough, emit = PALETTE[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    if emit > 0:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*rgb, 1.0)
    return m


# --------------------------------------------------------------------------- part factory
def part(name, bm, material, bevel=0.006, seg=2, angle=28.0, xform=None):
    """bmesh -> object with an applied angle-limited bevel, stored in PARTS."""
    if xform is not None:
        bmesh.ops.transform(bm, matrix=xform, verts=bm.verts)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    ob.data.materials.append(mat(material))
    if bevel <= 0:  # no bevel: keep chamfered profiles crisp with split (sharp) normals
        bm2 = bmesh.new()
        bm2.from_mesh(me)
        for e in bm2.edges:
            if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(angle):
                e.smooth = False
        bm2.to_mesh(me)
        bm2.free()
    else:
        md = ob.modifiers.new("Bevel", "BEVEL")
        md.width = bevel
        md.segments = seg
        md.limit_method = "ANGLE"
        md.angle_limit = math.radians(angle)
        md.harden_normals = True
        md.miter_outer = "MITER_ARC"
        md.use_clamp_overlap = True
    dg = bpy.context.evaluated_depsgraph_get()
    baked = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear()
    old = ob.data
    ob.data = baked
    baked.name = name
    bpy.data.meshes.remove(old)
    PARTS.append(ob)
    if os.environ.get("PART_DEBUG"):
        print("PART", name, sum(len(p.vertices) - 2 for p in baked.polygons))
    return ob


def M(loc=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    return Matrix.LocRotScale(Vector(loc), Euler(tuple(math.radians(r) for r in rot)), Vector(scale))


def bm_crystal(r, up, down, sides=6, mid=0.0, twist=0.0):
    """Faceted crystal: prism band of height `mid` with pyramids of `up` / `down` length, axis +Z."""
    bm = bmesh.new()
    top_tip = bm.verts.new((0, 0, mid / 2 + up))
    bot_tip = bm.verts.new((0, 0, -mid / 2 - down))
    ring_t, ring_b = [], []
    for k in range(sides):
        a = 2 * math.pi * k / sides + math.radians(twist)
        ring_t.append(bm.verts.new((r * math.cos(a), r * math.sin(a), mid / 2)))
        ring_b.append(bm.verts.new((r * math.cos(a), r * math.sin(a), -mid / 2)))
    for k in range(sides):
        k1 = (k + 1) % sides
        bm.faces.new((ring_t[k], ring_t[k1], top_tip))
        bm.faces.new((ring_b[k1], ring_b[k], bot_tip))
        if mid > 1e-6:
            bm.faces.new((ring_b[k], ring_b[k1], ring_t[k1], ring_t[k]))
    if mid <= 1e-6:
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    return bm


def bm_ring(R, width, thick, segs=64, chamfer=0.25, style=8):
    """Rectangular-section ring in the XY plane (width along radius, thick along Z).
    style 8: all four corners chamfered; 6: only the outer corners; 4: plain (small channels)."""
    c = min(width, thick) * chamfer
    if style == 4:
        prof = [(R - width / 2, -thick / 2), (R + width / 2, -thick / 2), (R + width / 2, thick / 2), (R - width / 2, thick / 2)]
    elif style == 6:
        prof = [(R - width / 2, -thick / 2), (R + width / 2 - c, -thick / 2), (R + width / 2, -thick / 2 + c),
                (R + width / 2, thick / 2 - c), (R + width / 2 - c, thick / 2), (R - width / 2, thick / 2)]
    else:
        prof = [(R - width / 2, -thick / 2 + c), (R - width / 2 + c, -thick / 2), (R + width / 2 - c, -thick / 2),
                (R + width / 2, -thick / 2 + c), (R + width / 2, thick / 2 - c), (R + width / 2 - c, thick / 2),
                (R - width / 2 + c, thick / 2), (R - width / 2, thick / 2 - c)]
    bm = bmesh.new()
    rows = []
    for s in range(segs):
        a = 2 * math.pi * s / segs
        ca, sa = math.cos(a), math.sin(a)
        rows.append([bm.verts.new((rr * ca, rr * sa, z)) for rr, z in prof])
    n = len(prof)
    for s in range(segs):
        r0, r1 = rows[s], rows[(s + 1) % segs]
        for k in range(n):
            k1 = (k + 1) % n
            bm.faces.new((r0[k], r0[k1], r1[k1], r1[k]))
    return bm


def bm_box(sx, sy, sz):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts)
    return bm


def bm_plate(outline, thick):
    """Extrude a planar outline (list of 3D points) by `thick` along its normal (centred)."""
    pts = [Vector(p) for p in outline]
    n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
    bm = bmesh.new()
    top = [bm.verts.new(p + n * thick / 2) for p in pts]
    bot = [bm.verts.new(p - n * thick / 2) for p in pts]
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    m = len(pts)
    for i in range(m):
        j = (i + 1) % m
        bm.faces.new((top[j], top[i], bot[i], bot[j]))
    return bm


def bm_sweep(points, radii, sides=6, flat=1.0, close_tip=True):
    """Sweep a `sides`-gon (squashed by `flat` on its second axis) along a polyline with taper."""
    pts = [Vector(p) for p in points]
    bm = bmesh.new()
    rings = []
    t_prev = (pts[1] - pts[0]).normalized()
    ref = Vector((0, 0, 1)) if abs(t_prev.z) < 0.9 else Vector((1, 0, 0))
    u = t_prev.cross(ref).normalized()
    for i, p in enumerate(pts):
        if i < len(pts) - 1:
            t = (pts[i + 1] - p).normalized()
        else:
            t = (p - pts[i - 1]).normalized()
        if i > 0:  # parallel transport
            axis = t_prev.cross(t)
            if axis.length > 1e-6:
                ang = t_prev.angle(t)
                u = Matrix.Rotation(ang, 3, axis.normalized()) @ u
        v = t.cross(u).normalized()
        t_prev = t
        r = radii[i]
        if r <= 1e-5 and close_tip:
            rings.append([bm.verts.new(p)])
            continue
        rings.append([bm.verts.new(p + u * (r * math.cos(2 * math.pi * k / sides)) + v * (r * flat * math.sin(2 * math.pi * k / sides)))
                      for k in range(sides)])
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        if len(b) == 1:
            for k in range(sides):
                bm.faces.new((a[k], a[(k + 1) % sides], b[0]))
        else:
            for k in range(sides):
                k1 = (k + 1) % sides
                bm.faces.new((a[k], a[k1], b[k1], b[k]))
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    return bm


def bm_loft(sections):
    """sections: list of rings (equal vertex counts); nose/tail rings of 1 vertex allowed."""
    bm = bmesh.new()
    rings = [[bm.verts.new(p) for p in s] for s in sections]
    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        if len(a) == 1:
            n = len(b)
            for k in range(n):
                bm.faces.new((a[0], b[k], b[(k + 1) % n]))
        elif len(b) == 1:
            n = len(a)
            for k in range(n):
                bm.faces.new((a[k], a[(k + 1) % n], b[0]))
        else:
            n = len(a)
            for k in range(n):
                k1 = (k + 1) % n
                bm.faces.new((a[k], a[k1], b[k1], b[k]))
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1])
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    return bm


def bez(p0, p1, p2, n):
    p0, p1, p2 = Vector(p0), Vector(p1), Vector(p2)
    return [(1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t * t * p2 for t in (i / (n - 1) for i in range(n))]


def geodesic_plates(R, depth, gap, sub=1):
    """Shell of separate chamfered triangular plates on an icosphere (gaps show the glow core)."""
    src = bmesh.new()
    bmesh.ops.create_icosphere(src, subdivisions=sub, radius=R)
    bm = bmesh.new()
    for f in src.faces:
        c = f.calc_center_median()
        outer = [c + (v.co - c) * (1 - gap) for v in f.verts]
        inner = [p * ((R - depth) / R) for p in outer]
        vo = [bm.verts.new(p) for p in outer]
        vi = [bm.verts.new(p) for p in inner]
        bm.faces.new(vo)
        bm.faces.new(list(reversed(vi)))
        for i in range(3):
            j = (i + 1) % 3
            bm.faces.new((vo[j], vo[i], vi[i], vi[j]))
    src.free()
    return bm


# --------------------------------------------------------------------------- digital sentinel
def build_digital_enemy():
    """Floating digital sentinel, ~2.1 m: crystalline geodesic core with a glowing eye,
    crown and keel crystal clusters, swept segmented horns, three chamfered orbital rings
    with violet channels and six orbiting crystal shards over a ground glyph."""
    G, D = "M_PurpleGlow", "M_PurpleDark"
    core = Vector((0, 0, 1.22))
    # ground glyph
    part("GroundRing", bm_ring(0.45, 0.05, 0.016, 48, style=6), G, 0.0, xform=M((0, 0, 0.02)))
    part("GroundRingInner", bm_ring(0.26, 0.03, 0.014, 32, style=4), G, 0.0, xform=M((0, 0, 0.02)))
    for i in range(12):
        a = 360 * i / 12
        part(f"GroundTick_{i}", bm_box(0.09 if i % 3 else 0.14, 0.018, 0.012), G, 0.003, seg=1,
             xform=M((0, 0, 0.02), (0, 0, a)) @ M((0.355 + (0.0 if i % 3 else 0.025), 0, 0)))
    # keel crystals (pointing down)
    part("Keel", bm_crystal(0.17, 0.10, 0.62, 6, 0.06, 30), D, 0.008, xform=M((0, 0, 0.96)))
    for i in range(3):
        a = 120 * i + 60
        part(f"KeelShard_{i}", bm_crystal(0.07, 0.05, 0.30, 6, 0.03), D, 0.004,
             xform=M((0, 0, 0.90), (0, 0, a)) @ M((0.12, 0, 0), (0, -18, 0)))
    part("KeelSeam", bm_ring(0.15, 0.02, 0.02, 32, style=4), G, 0.0, xform=M((0, 0, 1.02)))
    # core: glowing inner gem + dark geodesic plate shell
    inner = bmesh.new()
    bmesh.ops.create_icosphere(inner, subdivisions=2, radius=0.235)
    part("CoreInner", inner, G, 0.0, xform=M(core))
    part("CoreShell", geodesic_plates(0.31, 0.045, 0.10, 1), D, 0.006, seg=1, angle=25, xform=M(core))
    # eye: lens + chamfered rim, facing -Y
    lens = bmesh.new()
    bmesh.ops.create_uvsphere(lens, u_segments=20, v_segments=10, radius=0.12)
    part("Eye", lens, G, 0.0, xform=M((0, -0.29, 1.24), (90, 0, 0), (1.0, 0.72, 0.42)))
    part("EyeRim", bm_ring(0.13, 0.035, 0.04, 32, style=6), D, 0.0, xform=M((0, -0.30, 1.24), (90, 0, 0), (1.0, 0.75, 1.0)))
    # crown cluster
    part("Crown", bm_crystal(0.20, 0.52, 0.06, 6, 0.10, 30), D, 0.008, xform=M((0, 0, 1.52)))
    for s, x in (("L", 1), ("R", -1)):
        part(f"CrownSide_{s}", bm_crystal(0.09, 0.30, 0.04, 6, 0.06), D, 0.005,
             xform=M((0.13 * x, 0.02, 1.55), (0, 22 * x, 0)))
    part("CrownSeam", bm_ring(0.19, 0.022, 0.022, 32, style=4), G, 0.0, xform=M((0, 0, 1.49)))
    # swept horns with glowing segment bands
    for s, x in (("L", 1), ("R", -1)):
        path = bez((0.20 * x, 0.02, 1.33), (0.50 * x, 0.10, 1.48), (0.56 * x, 0.04, 1.88), 10)
        radii = [0.065 * (1 - i / 9) ** 0.8 for i in range(10)]
        radii[-1] = 0.0
        part(f"Horn_{s}", bm_sweep(path, radii, 6, 0.7), D, 0.004, angle=35)
        for k in (3, 6):
            t = (path[k + 1] - path[k]).normalized()
            rot = t.to_track_quat("Z", "Y").to_matrix().to_4x4()
            part(f"HornBand_{s}{k}", bm_ring(radii[k] + 0.012, 0.016, 0.022, 12, style=4), G, 0.0,
                 xform=Matrix.Translation(path[k]) @ rot)
    # orbital rings: dark chamfered band + raised violet channel on its outer rim
    for name, R, rot, z in (("OrbitA", 0.60, (70, 0, 20), 1.22), ("OrbitB", 0.60, (70, 0, -50), 1.22), ("OrbitC", 0.72, (0, 0, 0), 1.15)):
        xf = M((0, 0, z), rot)
        part(name, bm_ring(R, 0.05, 0.028, 48, style=6), D, 0.0, xform=xf)
        part(name + "_Channel", bm_ring(R + 0.027, 0.008, 0.012, 48, style=4), G, 0.0, xform=xf)
        n_nodes = 6 if name == "OrbitC" else 3
        for k in range(n_nodes):
            a = 360 * (k + 0.5) / n_nodes
            part(f"{name}_Node{k}", bm_box(0.045, 0.07, 0.04), D, 0.006, seg=1, xform=xf @ M((0, 0, 0), (0, 0, a)) @ M((R, 0, 0)))
    # orbiting crystal shards
    for i in range(6):
        a = math.radians(30 + i * 60)
        loc = (0.82 * math.cos(a), 0.82 * math.sin(a), 1.0 + 0.18 * (i % 2))
        part(f"Shard_{i}", bm_crystal(0.075, 0.20, 0.16, 6, 0.04, 30), G, 0.004, seg=1, xform=M(loc, (0, 0, math.degrees(a))))
        part(f"ShardCollar_{i}", bm_ring(0.082, 0.018, 0.03, 12, style=4), D, 0.0, xform=M(loc, (0, 0, math.degrees(a))))


# --------------------------------------------------------------------------- fast hunter
def build_digital_fast():
    """Fast digital hunter, ~1.4 m long, 1.3 m span; floats, body centre at 0.95 m.
    Lofted faceted fuselage with layered dorsal armour, swept double-layer wings with
    magenta leading edges, violet canards, a dorsal blade and ventral spike, a chamfered
    thruster ring with a magenta core and an orbital ring around the tail; a chamfered
    chevron glyph on the ground shows its heading from the top-down camera."""
    MG, D, VG = "M_MagentaGlow", "M_PurpleDark", "M_PurpleGlow"
    z = 0.95

    # ground chevron glyph (pointing -Y)
    for s, x in (("L", 1), ("R", -1)):
        a, b = Vector((0, -0.30, 0.02)), Vector((0.22 * x, 0.05, 0.02))
        d = b - a
        part(f"Glyph_{s}", bm_box(d.length + 0.03, 0.028, 0.012), MG, 0.003, seg=1,
             xform=M((a + b) / 2, (0, 0, math.degrees(math.atan2(d.y, d.x)))))

    # fuselage: 12-sided chamfered hexagon sections
    def section(y, w, h, zc):
        ch = 0.28
        base = [(1, 0), (0.5, 1), (-0.5, 1), (-1, 0), (-0.5, -1), (0.5, -1)]
        pts = []
        for i in range(6):
            p0, p1 = Vector(base[i]), Vector(base[(i + 1) % 6])
            pts.append(p0 + (p1 - p0) * ch)
            pts.append(p1 + (p0 - p1) * ch)
        return [Vector((p.x * w, y, zc + p.y * h)) for p in pts]

    ys = [-0.80, -0.74, -0.62, -0.48, -0.32, -0.15, -0.02, 0.12, 0.26, 0.40, 0.52, 0.58]
    sections = [[Vector((0, -0.84, z - 0.02))]]
    for y in ys:
        t = (y + 0.80) / 1.38
        w = 0.145 * math.sin(min(1.0, t * 1.9) * math.pi / 2) ** 0.9 * (1 - 0.72 * max(0, t - 0.55) / 0.45)
        h = 0.085 * math.sin(min(1.0, t * 1.7) * math.pi / 2) * (1 - 0.6 * max(0, t - 0.55) / 0.45)
        sections.append(section(y, max(w, 0.02), max(h, 0.014), z - 0.02 + 0.05 * t))
    part("Fuselage", bm_loft(sections), D, 0.006, angle=24)

    # layered dorsal armour: three overlapping plates with gaps
    for i, (y0, y1) in enumerate(((-0.52, -0.25), (-0.22, 0.08), (0.11, 0.38))):
        w0, w1 = 0.12 - 0.012 * i, 0.10 - 0.018 * i
        zt = z + 0.075 - 0.004 * i
        outline = [(-w0, y0, zt - 0.02), (-w0 * 0.45, y0 - 0.03, zt + 0.012), (w0 * 0.45, y0 - 0.03, zt + 0.012), (w0, y0, zt - 0.02),
                   (w1, y1, zt - 0.015), (0, y1 + 0.05, zt + 0.02), (-w1, y1, zt - 0.015)]
        part(f"Armour_{i}", bm_plate(outline, 0.02), D, 0.004, angle=20)
    # spine channel + eye slit
    spine = [(0, y, z + 0.085 + 0.02 * (y + 0.5)) for y in (-0.56, -0.3, 0.0, 0.3, 0.46)]
    part("SpineGlow", bm_sweep(spine, [0.012, 0.014, 0.014, 0.012, 0.006], 6, 0.6, close_tip=False), MG, 0.0)
    part("EyeSlit", bm_box(0.16, 0.05, 0.026), MG, 0.004, seg=1, xform=M((0, -0.44, z + 0.055), (-6, 0, 0)))
    part("EyeVisor", bm_box(0.20, 0.07, 0.016), D, 0.004, seg=1, xform=M((0, -0.43, z + 0.075), (-6, 0, 0)))
    # thruster: chamfered ring, magenta core cone and an orbital ring around the tail
    part("ThrusterRing", bm_ring(0.055, 0.026, 0.05, 24), D, 0.0, xform=M((0, 0.60, z + 0.05), (90, 0, 0)))
    cone = bm_crystal(0.042, 0.0, 0.12, 12, 0.02)
    part("Thruster", cone, MG, 0.0, xform=M((0, 0.62, z + 0.05), (-90, 0, 0)))
    part("TailOrbit", bm_ring(0.20, 0.022, 0.016, 48, style=6), D, 0.0, xform=M((0, 0.40, z + 0.04), (90, 0, 0), (1.0, 0.75, 1.0)))
    part("TailOrbitGlow", bm_ring(0.211, 0.006, 0.008, 48, style=4), VG, 0.0, xform=M((0, 0.40, z + 0.04), (90, 0, 0), (1.0, 0.75, 1.0)))
    for s, x in (("L", 1), ("R", -1)):
        # swept main wing: lower plate + raised upper layer, magenta leading edge, violet trailing slits
        root_f, root_b, tip = Vector((0.08 * x, -0.20, z)), Vector((0.08 * x, 0.36, z + 0.01)), Vector((0.66 * x, 0.58, z + 0.10))
        notch = root_b + (tip - root_b) * 0.45 + Vector((0, -0.07, 0))
        part(f"Wing_{s}", bm_plate([root_f, tip, notch, root_b], 0.026), D, 0.006, angle=22)
        up = Vector((0, 0, 0.022))
        part(f"WingLayer_{s}", bm_plate([root_f * 0.9 + tip * 0.1 + up, root_f * 0.25 + tip * 0.75 + up + Vector((0, -0.02, 0)),
                                        root_b * 0.55 + tip * 0.45 + up, root_b * 0.95 + root_f * 0.05 + up], 0.014), D, 0.004, angle=22)
        edge = [root_f + (tip - root_f) * t + Vector((0, -0.015, 0.004)) for t in (0.0, 0.35, 0.7, 1.0)]
        part(f"WingEdge_{s}", bm_sweep(edge, [0.016, 0.014, 0.01, 0.0], 6, 0.55), MG, 0.0)
        for k, t in enumerate((0.3, 0.55)):
            p = root_b + (notch - root_b) * t + Vector((0, 0, 0.014))
            part(f"WingSlit_{s}{k}", bm_box(0.11, 0.012, 0.01), VG, 0.002, seg=1,
                 xform=M(p, (0, 0, math.degrees(math.atan2((tip - root_f).y, (tip - root_f).x)))))
        # forward canard + violet edge
        cf, cb, ct = Vector((0.06 * x, -0.48, z - 0.01)), Vector((0.06 * x, -0.28, z - 0.01)), Vector((0.31 * x, -0.21, z - 0.06))
        part(f"Canard_{s}", bm_plate([cf, ct, cb], 0.02), D, 0.004, angle=22)
        cedge = [cf + (ct - cf) * t + Vector((0, -0.01, 0.003)) for t in (0.0, 0.5, 1.0)]
        part(f"CanardEdge_{s}", bm_sweep(cedge, [0.01, 0.008, 0.0], 6, 0.55), VG, 0.0)
    # dorsal blade + magenta edge, ventral spike
    a, b, t = Vector((0, 0.05, z + 0.08)), Vector((0, 0.48, z + 0.06)), Vector((0, 0.62, z + 0.42))
    part("DorsalFin", bm_plate([a, t, b], 0.022), D, 0.005, angle=22)
    part("DorsalEdge", bm_sweep([a + Vector((0, -0.005, 0.012)), (a + t) / 2 + Vector((0, -0.01, 0.006)), t + Vector((0, 0, 0.004))],
                                [0.009, 0.007, 0.0], 6, 0.6), MG, 0.0)
    part("VentralSpike", bm_plate([Vector((0, -0.12, z - 0.08)), Vector((0, 0.16, 0.60)), Vector((0, 0.22, z - 0.08))], 0.024), D, 0.005, angle=22)


CHARACTERS = {"CHR_EnemyDigital": build_digital_enemy, "CHR_EnemyDigital_Fast": build_digital_fast}


def box_uvs(obj, tile_m):
    me = obj.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bm = bmesh.new()
    bm.from_mesh(me)
    uv = bm.loops.layers.uv.active
    for f in bm.faces:
        nrm = f.normal
        a = [abs(c) for c in nrm]
        for lp in f.loops:
            p = lp.vert.co
            if a[2] >= a[0] and a[2] >= a[1]:
                u, v = p.x * (1 if nrm.z >= 0 else -1), p.y
            elif a[0] >= a[1]:
                u, v = p.y * (-1 if nrm.x >= 0 else 1), p.z
            else:
                u, v = p.x * (1 if nrm.y < 0 else -1), p.z
            lp[uv].uv = (u / tile_m, v / tile_m)
    bm.to_mesh(me)
    bm.free()


def build_one(name, repo):
    PARTS.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0
    for n in SLOTS[name]:
        mat(n)
    CHARACTERS[name]()
    # every part gets the full slot list in the fixed order before joining
    for p in PARTS:
        own = p.data.materials[0].name
        idx = SLOTS[name].index(own)
        p.data.materials.clear()
        for n in SLOTS[name]:
            p.data.materials.append(mat(n))
        p.data.polygons.foreach_set("material_index", [idx] * len(p.data.polygons))
    bpy.ops.object.select_all(action="DESELECT")
    for p in PARTS:
        p.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0]
    bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name + "_Mesh"
    assert [m.name for m in obj.data.materials] == SLOTS[name], [m.name for m in obj.data.materials]
    box_uvs(obj, TILE_M[name])
    blend = os.path.join(repo, "ArtSource", "Blender", "Characters", name + ".blend")
    fbx = os.path.join(repo, "Assets", "Models", "Characters", name + ".fbx")
    bpy.ops.wm.save_as_mainfile(filepath=blend, compress=True)
    bpy.ops.export_scene.fbx(
        filepath=fbx, use_selection=False, object_types={"MESH"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y", bake_space_transform=True,
        use_mesh_modifiers=True, mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="AUTO")
    co = [v.co for v in obj.data.vertices]
    lo = Vector((min(c.x for c in co), min(c.y for c in co), min(c.z for c in co)))
    hi = Vector((max(c.x for c in co), max(c.y for c in co), max(c.z for c in co)))
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    per = [0] * len(SLOTS[name])
    for p in obj.data.polygons:
        per[p.material_index] += len(p.vertices) - 2
    print(f"BUILT {name} dims=({hi.x - lo.x:.3f},{hi.y - lo.y:.3f},{hi.z - lo.z:.3f}) zmin={lo.z:.4f} "
          f"x={lo.x:.3f}..{hi.x:.3f} y={lo.y:.3f}..{hi.y:.3f} tris={tris} per_slot={per} mats={SLOTS[name]}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    repo, names = argv[0], argv[1:] or list(CHARACTERS)
    for n in names:
        build_one(n, repo)


if __name__ == "__main__":
    main()
