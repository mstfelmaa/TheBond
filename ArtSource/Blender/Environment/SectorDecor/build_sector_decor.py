# TheBond sector decor props (one architectural decor piece per sector). 100 % original procedural geometry (Blender 5.3 bmesh).
# Single mesh per FBX, identity transforms, front = -Y in Blender (= +Z in Unity), box-projected UVs.
# Pivot: ground centre (footprint centre, base on Z 0) except ENV_S2_NeonSignHanging_4x2, which hangs from its top-centre mount.
# Uses the shared bmesh helpers from ArtSource/Blender/Characters/WeaponsAndBots/wb_common.py (imported read-only).
# Usage: blender -b --factory-startup --python build_sector_decor.py -- <repo> [ENV_S1_BrokenArch_8x4 ...]
import bpy, bmesh, math, os, sys, json, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "Characters", "WeaponsAndBots"))
import wb_common as W
from wb_common import *
from mathutils import Vector, Matrix
args = sys.argv[sys.argv.index("--")+1:]; repo = args[0]; only = set(args[1:])
OUT = os.path.join(repo, "Assets/Models/Environment/SectorDecor")
os.makedirs(OUT, exist_ok=True)
W.MAT_COLORS.update({
    "M_Decor_Sandstone": (0.62, 0.52, 0.38), "M_Decor_Bronze": (0.55, 0.38, 0.2), "M_Decor_NoirMetal": (0.08, 0.08, 0.09),
    "M_Decor_ReactorSteel": (0.3, 0.06, 0.05), "M_Decor_Obsidian": (0.03, 0.03, 0.05), "M_Decor_ColdSteel": (0.6, 0.64, 0.67),
    "M_Decor_FrostGlass": (0.75, 0.9, 0.95),
    "M_Decor_Glow_Magenta": (1.0, 0.1, 0.7), "M_Decor_Glow_Cyan": (0.15, 0.9, 1.0), "M_Decor_Glow_Crimson": (1.0, 0.08, 0.06),
    "M_Decor_Glow_Amber": (1.0, 0.55, 0.1), "M_Decor_Glow_Indigo": (0.35, 0.25, 1.0), "M_Decor_Glow_Ice": (0.6, 0.95, 1.0)})
W.DETAIL.update(cyl_scale=1.0, bevel_bonus=0)
report = {}

def finish(name, P, tile=1.0, pivot="ground"):
    col = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(col)
    o = build_object(name, P, col, tile)
    mn, mx = bounds([o])
    z = -mn[2] if pivot == "ground" else -mx[2]              # "top": hang point at the top-centre of the mount
    o.data.transform(Matrix.Translation((-(mn[0] + mx[0])/2, -(mn[1] + mx[1])/2, z)))
    export_fbx(os.path.join(OUT, name + ".fbx"), [o])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, name + ".blend"), compress=True)
    mn, mx = bounds([o]); report[name] = {"tris": tri_count([o]), "size": [round(mx[i] - mn[i], 3) for i in range(3)], "min": mn, "max": mx,
                                          "materials": [m.name for m in o.data.materials]}

def boxp(P, mn, mx, m, bev=0.02, seg=2): P.add(b_box(mn, mx), m, bev=bev, seg=seg)
def hullp(P, pts, m, bev=0.015): P.add(b_hull(pts), m, bev=bev, seg=2)
def cylp(P, a, b, r, m, seg=16, r1=None): P.add(b_cyl(a, b, r, r1, seg=seg), m)
def chunk(rnd, c, r, flat=0.8):
    return [Vector(c) + Vector((rnd.uniform(-1, 1)*r, rnd.uniform(-1, 1)*r, rnd.uniform(-0.6, 1)*r*flat)) for _ in range(9)]

def b_torus(c, R, w, h, n=48, M=None, a0=0.0, a1=2*math.pi):
    """Rectangular-section ring (radius R, radial width w, height h) in the local XY plane, optionally a partial arc."""
    closed = abs(a1 - a0 - 2*math.pi) < 1e-6; cnt = n if closed else n + 1
    secs = []
    for i in range(cnt):
        a = a0 + (a1 - a0)*i/n; d = Vector((math.cos(a), math.sin(a), 0))
        secs.append([d*(R - w/2) + Vector((0, 0, -h/2)), d*(R + w/2) + Vector((0, 0, -h/2)),
                     d*(R + w/2) + Vector((0, 0, h/2)), d*(R - w/2) + Vector((0, 0, h/2))])
    bm = bmesh.new(); rings = [[bm.verts.new(p) for p in s] for s in secs]
    pairs = list(zip(rings, rings[1:])) + ([(rings[-1], rings[0])] if closed else [])
    for a, b in pairs:
        for k in range(4): bm.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    if not closed: bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    xf(bm, Matrix.Translation(c) @ (M if M is not None else Matrix.Identity(4))); return bm

def tube(P, pts, r, m, seg=10, joints=True):
    """Neon/pipe tube along a polyline with spherical joints."""
    for a, b in zip(pts, pts[1:]): cylp(P, a, b, r, m, seg=seg)
    if joints:
        for p in pts[1:-1]: P.add(b_sphere(p, r, seg, max(6, seg//2)), m)

def sweep(P, pts, r, m, seg=16):
    """Smooth swept round tube (proper elbow) along a polyline: one ring per point, oriented by the averaged tangent."""
    secs = []; prev_s = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        s = prev_s if prev_s is not None else (t.cross(Vector((0, 1, 0))) if abs(t.y) < 0.9 else t.cross(Vector((1, 0, 0))))
        s = (s - t*s.dot(t)).normalized(); u = t.cross(s); prev_s = s
        secs.append([p + (s*math.cos(2*math.pi*k/seg) + u*math.sin(2*math.pi*k/seg))*r for k in range(seg)])
    P.add(b_loft(secs), m)

def bend(c, R, a0, a1, plane_u, plane_v, n=6):
    """Points on a circular elbow: centre c, radius R, from angle a0 to a1 in the plane (u, v)."""
    return [Vector(c) + (Vector(plane_u)*math.cos(a0 + (a1 - a0)*i/n) + Vector(plane_v)*math.sin(a0 + (a1 - a0)*i/n))*R for i in range(n + 1)]

# ===================== S1 Golden Haze: weathered brutalist broken archway, 8 x 4.5 m =====================
def s1():
    reset(); P = Part(); rnd = random.Random(31)
    SS, BRZ = "M_Decor_Sandstone", "M_Decor_Bronze"
    D = 0.5                                                                                     # half depth of the arch body
    for s in (-1, 1):                                                                           # two massive piers
        cx = s*3.35
        boxp(P, (cx - 0.65, -0.7, 0.0), (cx + 0.65, 0.7, 0.35), SS, 0.035)                    # stepped footing
        boxp(P, (cx - 0.6, -0.6, 0.35), (cx + 0.6, 0.6, 0.55), SS, 0.03)
        boxp(P, (cx - 0.55, -D, 0.55), (cx + 0.55, D, 2.05), SS, 0.03)                           # pier shaft
        boxp(P, (cx - 0.6, -D - 0.05, 2.05), (cx + 0.6, D + 0.05, 2.3), SS, 0.03)                # impost block
        boxp(P, (cx - 0.565, -D - 0.015, 0.62), (cx + 0.565, D + 0.015, 0.7), BRZ, 0.008)        # bronze base band
        boxp(P, (cx - 0.615, -D - 0.065, 2.0), (cx + 0.615, D + 0.065, 2.06), BRZ, 0.008)        # bronze impost band
        for fx in (-0.3, 0.0, 0.3):                                                             # vertical flutes front and back
            for fy in (-1, 1):
                boxp(P, (cx + fx - 0.05, fy*D - 0.03, 0.8), (cx + fx + 0.05, fy*D + 0.03, 1.9), SS, 0.012)
        boxp(P, (cx - 0.22, -D - 0.035, 1.05), (cx + 0.22, -D + 0.01, 1.55), BRZ, 0.01)          # bronze dedication plate (blank)
        for k in range(4):                                                                      # plate rivets
            rx, rz = cx + (-0.17 if k % 2 else 0.17), 1.1 + (k//2)*0.4
            cylp(P, (rx, -D - 0.03, rz), (rx, -D - 0.045, rz), 0.018, BRZ, seg=8)
    # elliptical arch ring of voussoirs; a fractured gap right of the crown
    a, b, zs = 2.85, 1.7, 2.3                                                                    # semi-axes, springline
    th = 0.5; n = 15; gap = {9, 10}
    def ell(t, off):
        x, z = a*math.cos(t), b*math.sin(t)
        nx, nz = math.cos(t)/a, math.sin(t)/b; l = math.hypot(nx, nz)
        return x + nx/l*off, zs + z + nz/l*off
    for i in range(n):
        if i in gap: continue
        t0 = math.pi*(1 - i/n); t1 = math.pi*(1 - (i + 1)/n)
        pts = []
        jag0 = rnd.uniform(-0.06, 0.06) if (i + 1) in gap or (i - 1) in gap else 0.0
        for t in (t0 + 0.004, t1 - 0.004):
            for off in (0.0, th):
                x, z = ell(t, off)
                for y in (-D + 0.03, D - 0.03): pts.append((x, y, z))
        hullp(P, pts, SS, 0.02)
        if i == 7: hullp(P, [(x*1.0, y, z) for (x, y, z) in pts] + [(pts[0][0], -D - 0.06, pts[0][2] + 0.1)], SS, 0.02)   # keystone proud
    # fractured stubs at the gap edges (rough chunks) and exposed bronze rebar
    for i in (8, 11):
        t = math.pi*(1 - (i + (1 if i == 8 else 0))/n)
        x, z = ell(t, th*0.5)
        hullp(P, chunk(rnd, (x, 0.0, z), 0.3), SS, 0.02)
        for k in range(5):
            y = -0.35 + k*0.17; x0, z0 = ell(t, 0.12 + 0.08*k)
            dx = 0.25 if i == 8 else -0.25
            cylp(P, (x0, y, z0), (x0 + dx + rnd.uniform(-0.08, 0.08), y + rnd.uniform(-0.05, 0.05), z0 + rnd.uniform(-0.15, 0.2)), 0.014, BRZ, seg=6)
    # bronze tie-band running over the extrados (follows the intact voussoirs)
    for i in range(n):
        if i in gap or i + 1 in gap: continue
        t0 = math.pi*(1 - i/n); t1 = math.pi*(1 - (i + 1)/n)
        x0, z0 = ell(t0, th + 0.01); x1, z1 = ell(t1, th + 0.01)
        hullp(P, [(x, y, z) for (x, z) in ((x0, z0), (x1, z1)) for y in (-0.16, 0.16)] +
                 [(x, y, z - 0.035) for (x, z) in ((x0, z0), (x1, z1)) for y in (-0.16, 0.16)], BRZ, 0.0)
    # one intact voussoir fallen flat on the ground, tilted, plus rubble under the gap
    vw = [(x, y, z) for x in (-0.3, 0.3) for y in (-0.45, 0.45) for z in (0.0, 0.5)] + [(x, y, 0.5) for x in (-0.38, 0.38) for y in (-0.45, 0.45)]
    Mv = Matrix.Translation((1.05, 0.05, 0.0)) @ Matrix.Rotation(0.5, 4, 'Z') @ Matrix.Rotation(math.radians(8), 4, 'Y')
    hullp(P, [Mv @ Vector(v) for v in vw], SS, 0.02)
    # fallen voussoirs and rubble under the gap (inside the 8 x 1.4 footprint)
    for c, r in (((0.3, -0.35, 0.16), 0.24), ((1.85, 0.3, 0.12), 0.18)):
        hullp(P, chunk(rnd, c, r, 0.6), SS, 0.02)
    for i in range(9):
        c = (rnd.uniform(-0.4, 2.3), rnd.uniform(-0.6, 0.6), 0.04); s = rnd.uniform(0.05, 0.11)
        hullp(P, chunk(rnd, c, s, 0.6), SS, 0.0)
    finish("ENV_S1_BrokenArch_8x4", P, 1.5)

# ===================== S2 Neon Magenta: hanging cyber-noir geometric neon sign, 4 x 0.6 x 2 m =====================
def s2():
    reset(); P = Part()
    DM, MAG, CY = "M_Decor_NoirMetal", "M_Decor_Glow_Magenta", "M_Decor_Glow_Cyan"
    # wall/ceiling mount: top rail with two arms reaching back to the wall plate
    boxp(P, (-2.0, -0.08, 1.9), (2.0, 0.08, 2.0), DM, 0.012)                                   # top rail
    for x in (-1.5, 1.5):
        boxp(P, (x - 0.05, -0.05, 1.92), (x + 0.05, 0.47, 1.99), DM, 0.01)                       # mount arm
        boxp(P, (x - 0.14, 0.43, 1.82), (x + 0.14, 0.47, 2.0), DM, 0.008)                        # wall/ceiling plate
        hullp(P, [(x + dx, y, z) for dx in (-0.025, 0.025) for (y, z) in ((0.06, 1.92), (0.43, 1.92), (0.43, 1.82))], DM, 0.005)   # gusset
        cylp(P, (x, 0.0, 1.9), (x, 0.0, 1.58), 0.012, DM, seg=8)                                # hanger rods
        boxp(P, (x - 0.05, -0.03, 1.55), (x + 0.05, 0.03, 1.6), DM, 0.006)                       # turnbuckle
    # sign cabinet: open box frame with a recessed back panel
    X0, X1, Z0, Z1 = -1.95, 1.95, 0.0, 1.55; FY0, FY1 = -0.12, 0.12
    boxp(P, (X0, FY0, Z1 - 0.06), (X1, FY1, Z1), DM, 0.01)
    boxp(P, (X0, FY0, Z0), (X1, FY1, Z0 + 0.06), DM, 0.01)
    for x in (X0, X1 - 0.06): boxp(P, (x, FY0, Z0), (x + 0.06, FY1, Z1), DM, 0.01)
    boxp(P, (X0 + 0.05, 0.06, Z0 + 0.05), (X1 - 0.05, 0.1, Z1 - 0.05), DM, 0.006)               # back panel
    for x in (-0.65, 0.65): boxp(P, (x - 0.025, -0.02, Z0 + 0.05), (x + 0.025, 0.06, Z1 - 0.05), DM, 0.004)   # dividers
    # trim lines along the cabinet edge
    boxp(P, (X0 + 0.02, FY0 - 0.012, Z1 - 0.04), (X1 - 0.02, FY0, Z1 - 0.025), CY, 0.0)
    boxp(P, (X0 + 0.02, FY0 - 0.012, Z0 + 0.025), (X1 - 0.02, FY0, Z0 + 0.04), MAG, 0.0)
    y = -0.03; r = 0.022; zc = 0.775
    # left emblem: hexagon ring with an inner chevron (magenta)
    hx = [Vector((-1.3 + 0.48*math.cos(math.pi/3*k + math.pi/6), y, zc + 0.48*math.sin(math.pi/3*k + math.pi/6))) for k in range(7)]
    tube(P, hx, r, MAG)
    tube(P, [Vector((-1.55, y, zc - 0.12)), Vector((-1.3, y, zc + 0.16)), Vector((-1.05, y, zc - 0.12))], r, MAG)
    tube(P, [Vector((-1.47, y, zc - 0.25)), Vector((-1.3, y, zc - 0.06)), Vector((-1.13, y, zc - 0.25))], r*0.8, CY)
    # centre emblem: concentric circles + diamond (cyan / magenta)
    for R, m, nseg in ((0.5, CY, 40), (0.34, MAG, 32)):
        P.add(b_torus(Vector((0, y, zc)), R, 0.045, 0.045, nseg, Matrix.Rotation(math.pi/2, 4, 'X')), m)
    tube(P, [Vector((0, y, zc + 0.2)), Vector((0.2, y, zc)), Vector((0, y, zc - 0.2)), Vector((-0.2, y, zc)), Vector((0, y, zc + 0.2))], r, CY)
    P.add(b_sphere((0, y, zc), 0.05, 12, 8), MAG)
    # right emblem: stacked triangles / broken frame (cyan)
    tri = lambda s, dz: [Vector((1.3 + s*math.sin(2*math.pi/3*k), y, zc + dz + s*math.cos(2*math.pi/3*k))) for k in range(4)]
    tube(P, tri(0.46, -0.06), r, CY)
    tube(P, tri(0.22, -0.03), r*0.9, MAG)
    for sx in (-1, 1):                                                                           # corner brackets, frame accents
        tube(P, [Vector((sx*1.88, y, 1.3)), Vector((sx*1.88, y, 1.46)), Vector((sx*1.7, y, 1.46))], r*0.8, CY, joints=True)
        tube(P, [Vector((sx*1.88, y, 0.25)), Vector((sx*1.88, y, 0.09)), Vector((sx*1.7, y, 0.09))], r*0.8, MAG, joints=True)
    # tube standoffs (insulators) behind the emblems
    for x in (-1.6, -1.0, -0.4, 0.4, 1.0, 1.6):
        for z in (0.35, 1.2): cylp(P, (x, y + 0.01, z), (x, 0.06, z), 0.012, DM, seg=8)
    # transformer box and cable on top
    boxp(P, (0.9, -0.06, 1.55), (1.3, 0.08, 1.68), DM, 0.01)
    tube(P, [Vector((1.1, 0.02, 1.68)), Vector((1.1, 0.02, 1.8)), Vector((1.5, 0.02, 1.86)), Vector((1.5, 0.3, 1.93))], 0.015, DM, seg=8)
    finish("ENV_S2_NeonSignHanging_4x2", P, 1.0, pivot="top")

# ===================== S3 Crimson Reactor: heavy overhead pipe manifold & conduit rack, 6 x 1.4 x 2 m =====================
def s3():
    reset(); P = Part()
    RS, DM, CR, AM = "M_Decor_ReactorSteel", "M_Decor_NoirMetal", "M_Decor_Glow_Crimson", "M_Decor_Glow_Amber"
    L = 3.0; LY = 0.55
    for x in (-2.75, 0.0, 2.75):                                                                 # three H-bents
        for y in (-LY, LY):
            boxp(P, (x - 0.16, y - 0.16, 0.0), (x + 0.16, y + 0.16, 0.03), DM, 0.0)             # base plate
            boxp(P, (x - 0.07, y - 0.07, 0.03), (x + 0.07, y + 0.07, 1.66), DM, 0.01)             # column
            boxp(P, (x - 0.075, y - 0.075, 0.25), (x + 0.075, y + 0.075, 0.33), AM, 0.0)         # amber hazard band
            for bx in (-0.1, 0.1):
                cylp(P, (x + bx, y + bx, 0.03), (x + bx, y + bx, 0.06), 0.014, DM, seg=6)
        for z in (0.95, 1.56): boxp(P, (x - 0.07, -0.7, z), (x + 0.07, 0.7, z + 0.1), DM, 0.01)   # cross beams (cantilevered)
        hullp(P, [(x + dx, y, z) for dx in (-0.02, 0.02) for (y, z) in ((-LY, 1.22), (-LY, 1.56), (-0.2, 1.56))], DM, 0.0)  # knee braces
        hullp(P, [(x + dx, y, z) for dx in (-0.02, 0.02) for (y, z) in ((LY, 1.22), (LY, 1.56), (0.2, 1.56))], DM, 0.0)
    for y in (-0.62, 0.62):                                                                       # longitudinal stringers
        boxp(P, (-L, y - 0.05, 1.64), (L, y + 0.05, 1.66), DM, 0.0)
    # top tier: three heavy crimson pipes with flanges, saddles and U-bolts
    for y, r in ((-0.38, 0.14), (0.0, 0.16), (0.38, 0.12)):
        zc = 1.66 + r                                                                           # pipes sit in saddles on the top beam
        cylp(P, (-L, y, zc), (L, y, zc), r, RS, seg=18)
        for x in (-2.2, -0.75, 0.75, 2.2): cylp(P, (x, y, zc), (x + 0.07, y, zc), r + 0.04, DM, seg=14)   # flanges
        for x in (-2.75, 0.0, 2.75):
            P.add(b_torus(Vector((x, y, zc)), r + 0.015, 0.02, 0.04, 8, Matrix.Rotation(math.pi/2, 4, 'Y'), 0.0, math.pi), DM)  # U-bolt (upper half)
        for x in (-1.45, 1.45): cylp(P, (x, y, zc), (x + 0.3, y, zc), r + 0.006, CR if y == 0.0 else AM, seg=14)  # glowing flow bands
    # lower tier: amber conduit bundle hanging under the 1.05 beams
    for k in range(5):
        y = -0.4 + k*0.2
        cylp(P, (-L, y, 0.88), (L, y, 0.88), 0.045, DM, seg=10)
    for x in (-2.75, 0.0, 2.75): boxp(P, (x - 0.035, -0.52, 0.93), (x + 0.035, 0.52, 0.95), DM, 0.0)   # strut channels
    cylp(P, (-L, 0.5, 0.88), (L, 0.5, 0.88), 0.03, AM, seg=10)                                     # amber marker conduit
    # manifold drop at +X end: elbow down to a valve block
    y0, r0 = 0.0, 0.16; zc0 = 1.66 + r0
    el = bend((2.35, y0, zc0 - 0.4), 0.4, math.pi/2, 0.0, (0, 0, 1), (1, 0, 0), 6)
    sweep(P, el, 0.12, RS, seg=16)
    cylp(P, (2.75, y0, zc0 - 0.4), (2.75, y0, 0.75), 0.12, RS, seg=16)
    boxp(P, (2.55, -0.2, 0.45), (2.95, 0.2, 0.75), DM, 0.02)                                      # valve body
    cylp(P, (2.75, -0.2, 0.6), (2.75, -0.32, 0.6), 0.03, DM, seg=8)
    P.add(b_torus(Vector((2.75, -0.34, 0.6)), 0.14, 0.025, 0.025, 20, Matrix.Rotation(math.pi/2, 4, 'X')), CR)   # crimson hand wheel
    boxp(P, (2.745, -0.345, 0.47), (2.755, -0.335, 0.73), DM, 0.0)                              # wheel spokes
    boxp(P, (2.62, -0.345, 0.595), (2.88, -0.335, 0.605), DM, 0.0)
    # gauge cluster on the middle column
    for z in (1.15, 1.35):
        c = Vector((0.0, -LY - 0.07, z)); cylp(P, c, c + Vector((0, -0.05, 0)), 0.06, DM, seg=16)
        cylp(P, c + Vector((0, -0.05, 0)), c + Vector((0, -0.054, 0)), 0.048, AM, seg=16)
    # junction box with crimson status strip on the -X column
    boxp(P, (-2.95, -LY - 0.2, 1.0), (-2.55, -LY - 0.07, 1.4), DM, 0.015)
    boxp(P, (-2.9, -LY - 0.205, 1.32), (-2.6, -LY - 0.2, 1.36), CR, 0.0)
    finish("ENV_S3_OverheadPipeRack_6x2", P, 1.0)

# ===================== S4 Obsidian Data Vault: suspended gyroscopic data rings, 3 x 3 x 2.5 m =====================
def s4():
    reset(); P = Part()
    OB, IN, CY, DM = "M_Decor_Obsidian", "M_Decor_Glow_Indigo", "M_Decor_Glow_Cyan", "M_Decor_NoirMetal"
    # emitter pedestal
    cylp(P, (0, 0, 0), (0, 0, 0.08), 1.0, OB, seg=48)
    cylp(P, (0, 0, 0.08), (0, 0, 0.2), 0.78, OB, seg=48, r1=0.66)
    P.add(b_torus(Vector((0, 0, 0.085)), 0.89, 0.03, 0.012, 48), CY)                           # cyan floor ring
    cylp(P, (0, 0, 0.2), (0, 0, 0.32), 0.3, OB, seg=32, r1=0.22)
    P.add(b_torus(Vector((0, 0, 0.205)), 0.6, 0.06, 0.012, 48), IN)
    for k in range(6):                                                                          # emitter fins
        a = math.pi/3*k; d = Vector((math.cos(a), math.sin(a), 0)); s = Vector((-d.y, d.x, 0))
        hullp(P, [d*r + s*sx*0.03 + Vector((0, 0, z)) for sx in (-1, 1) for (r, z) in ((0.3, 0.2), (0.75, 0.2), (0.32, 0.45))], OB, 0.006)
    zc = 1.32; ctr = Vector((0, 0, zc))
    # floating core: elongated octahedron crystal with an inner glow
    hullp(P, [ctr + Vector(v) for v in ((0, 0, 0.55), (0, 0, -0.55), (0.2, 0, 0), (-0.2, 0, 0), (0, 0.2, 0), (0, -0.2, 0))], IN, 0.0)
    for k in range(4):                                                                          # obsidian shards orbiting the core
        a = math.pi/2*k + math.pi/4; d = Vector((math.cos(a)*0.38, math.sin(a)*0.38, 0))
        hullp(P, [ctr + d + Vector(v) for v in ((0, 0, 0.22), (0, 0, -0.22), (0.05, 0, 0), (-0.05, 0, 0), (0, 0.05, 0), (0, -0.05, 0))], OB, 0.0)
    def ring(R, w, h, M, inlay):
        P.add(b_torus(ctr, R, w, h, 64, M), OB)
        P.add(b_torus(ctr, R + w/2 + 0.004, 0.01, h*0.3, 64, M), inlay)                         # outer glow inlay
        for k in range(8):                                                                      # data blocks on the ring
            a = 2*math.pi*k/8
            P.add(b_torus(ctr, R - w/2 - 0.02, 0.05, h*1.25, 4, M, a, a + 0.22), DM if k % 2 else inlay)
    Mo = Matrix.Rotation(math.radians(14), 4, 'X')                                               # outer: nearly level
    Mm = Matrix.Rotation(math.radians(30), 4, 'Z') @ Matrix.Rotation(math.radians(62), 4, 'X')  # mid: steep
    Mi = Matrix.Rotation(math.radians(-35), 4, 'Z') @ Matrix.Rotation(math.radians(90), 4, 'Y')  # inner: vertical
    ring(1.42, 0.12, 0.09, Mo, CY)
    ring(1.02, 0.1, 0.08, Mm, IN)
    ring(0.7, 0.08, 0.07, Mi, CY)
    # top data node
    hullp(P, [Vector(v) for v in ((0, 0, 2.5), (0, 0, 2.2), (0.1, 0, 2.35), (-0.1, 0, 2.35), (0, 0.1, 2.35), (0, -0.1, 2.35))], CY, 0.0)
    finish("ENV_S4_FloatingDataRings_3x3", P, 1.0)

# ===================== S5 Rainy Teal Containment: frosted cryo-glass lab canopy, 6 x 3 x 3.2 m =====================
def s5():
    reset(); P = Part()
    ST, GL, ICE, DM = "M_Decor_ColdSteel", "M_Decor_FrostGlass", "M_Decor_Glow_Ice", "M_Decor_NoirMetal"
    HX, HY = 2.75, 1.25; Zf, Zb = 2.95, 3.12                                                     # roof slopes up toward the back
    zr = lambda y: Zf + (Zb - Zf)*(y + HY)/(2*HY)
    for x, y in ((-HX, -HY), (-HX, HY), (HX, -HY), (HX, HY), (0.0, HY)):   # four corner posts + a rear middle post
        boxp(P, (x - 0.2, y - 0.2, 0.0), (x + 0.2, y + 0.2, 0.04), DM, 0.006)                     # base plate
        cylp(P, (x, y, 0.04), (x, y, 0.25), 0.11, ST, seg=20, r1=0.08)                           # tapered shoe
        cylp(P, (x, y, 0.25), (x, y, zr(y)), 0.07, ST, seg=20)                                   # slim post
        cylp(P, (x, y, 0.4), (x, y, 0.44), 0.075, ICE, seg=20)                                   # ice ring light
    # roof frame: perimeter beams, mullions, gutter
    def beam(p0, p1, w, h, m, bev=0.008):
        p0, p1 = Vector(p0), Vector(p1); d = (p1 - p0).normalized(); s = Vector((-d.y, d.x, 0)).normalized() if abs(d.z) < 0.99 else Vector((1, 0, 0))
        u = d.cross(s).normalized()
        hullp(P, [p + s*sx*w/2 + u*uz*h/2 for p in (p0, p1) for sx in (-1, 1) for uz in (-1, 1)], m, bev)
    for y in (-HY, HY): beam((-HX - 0.15, y, zr(y)), (HX + 0.15, y, zr(y)), 0.14, 0.2, ST)
    for x in (-HX, -HX/3, HX/3, HX): beam((x, -HY - 0.12, zr(-HY - 0.12)), (x, HY + 0.12, zr(HY + 0.12)), 0.1, 0.16, ST)
    for x in (-HX*2/3, 0.0, HX*2/3): beam((x, -HY, zr(-HY) + 0.04), (x, HY, zr(HY) + 0.04), 0.05, 0.06, ST, 0.004)   # glazing bars
    beam((-HX - 0.15, -HY - 0.16, Zf - 0.12), (HX + 0.15, -HY - 0.16, Zf - 0.12), 0.1, 0.1, DM)                     # front gutter
    # frosted glass panels between the glazing bars (6 bays)
    xs = [-HX, -HX*2/3, -HX/3, 0.0, HX/3, HX*2/3, HX]
    for x0, x1 in zip(xs, xs[1:]):
        hullp(P, [(x, y, zr(y) + 0.07 + dz) for x in (x0 + 0.03, x1 - 0.03) for y in (-HY + 0.04, HY - 0.04) for dz in (0.0, 0.02)], GL, 0.0)
    # ice-cyan underside light strips along the front and back beams and the middle mullions
    for y in (-HY, HY): beam((-HX + 0.1, y, zr(y) - 0.105), (HX - 0.1, y, zr(y) - 0.105), 0.06, 0.012, ICE, 0.0)
    for x in (-HX/3, HX/3): beam((x, -HY + 0.1, zr(-HY + 0.1) - 0.085), (x, HY - 0.1, zr(HY - 0.1) - 0.085), 0.04, 0.012, ICE, 0.0)
    # diagonal tension rods on the back bay and the sides
    for x0, x1 in ((-HX, 0.0), (0.0, HX)):
        for a, b in (((x0, HY, 0.4), (x1, HY, zr(HY) - 0.12)), ((x1, HY, 0.4), (x0, HY, zr(HY) - 0.12))):
            cylp(P, a, b, 0.015, DM, seg=8)
    for x in (-HX, HX):
        for a, b in (((x, -HY, 0.5), (x, HY, zr(HY) - 0.12)), ((x, HY, 0.5), (x, -HY, zr(-HY) - 0.12))):
            cylp(P, a, b, 0.015, DM, seg=8)
    # cryo-mist emitter pods hanging under the middle bays
    for x in (-1.375, 1.375):
        cylp(P, (x, 0.0, zr(0.0) + 0.02), (x, 0.0, zr(0.0) - 0.3), 0.02, ST, seg=8)
        cylp(P, (x, 0.0, zr(0.0) - 0.3), (x, 0.0, zr(0.0) - 0.42), 0.16, ST, seg=24, r1=0.12)
        cylp(P, (x, 0.0, zr(0.0) - 0.42), (x, 0.0, zr(0.0) - 0.44), 0.11, ICE, seg=24)
    finish("ENV_S5_RainCanopyGlass_6x3", P, 1.0)

for nm, fn in (("ENV_S1_BrokenArch_8x4", s1), ("ENV_S2_NeonSignHanging_4x2", s2), ("ENV_S3_OverheadPipeRack_6x2", s3),
               ("ENV_S4_FloatingDataRings_3x3", s4), ("ENV_S5_RainCanopyGlass_6x3", s5)):
    if not only or nm in only: fn()
print("JSON>" + json.dumps(report))
