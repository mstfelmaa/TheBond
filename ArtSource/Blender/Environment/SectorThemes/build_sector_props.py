# TheBond sector setpiece props (one per sector). 100 % original procedural geometry (Blender 5.3 bmesh), no external assets.
# Single mesh per FBX, ground-centre pivot, front = -Y in Blender (= +Z in Unity), identity transforms, box-projected UVs.
# Uses the shared bmesh helpers from ArtSource/Blender/Characters/WeaponsAndBots/wb_common.py (read only).
# Usage: blender -b --factory-startup --python build_sector_props.py -- <repo> [ENV_S1_RuinedPillar ...]
import bpy, bmesh, math, os, sys, json, random
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "Characters", "WeaponsAndBots"))
import wb_common as W
from wb_common import *
from mathutils import Vector, Matrix
args = sys.argv[sys.argv.index("--")+1:]; repo = args[0]; only = set(args[1:])
OUT = os.path.join(repo, "Assets/Models/Environment/SectorThemes")
W.MAT_COLORS.update({
    "M_Theme_S1_Floor": (0.55, 0.44, 0.32), "M_Theme_S1_Wall": (0.62, 0.56, 0.47), "M_Theme_Bronze": (0.55, 0.38, 0.2),
    "M_Theme_S2_Floor": (0.07, 0.07, 0.08), "M_Theme_S2_Wall": (0.16, 0.17, 0.19), "M_Theme_DarkMetal": (0.1, 0.105, 0.11),
    "M_Theme_S3_Floor": (0.25, 0.05, 0.04), "M_Theme_S3_Wall": (0.12, 0.1, 0.1),
    "M_Theme_S4_Floor": (0.03, 0.03, 0.045), "M_Theme_S4_Wall": (0.05, 0.05, 0.07),
    "M_Theme_S5_Floor": (0.38, 0.42, 0.44), "M_Theme_S5_Wall": (0.6, 0.64, 0.66), "M_Theme_TealGlass": (0.3, 0.75, 0.75),
    "M_Theme_Glow_Magenta": (1.0, 0.1, 0.7), "M_Theme_Glow_Cyan": (0.15, 0.9, 1.0), "M_Theme_Glow_Crimson": (1.0, 0.08, 0.06),
    "M_Theme_Glow_Amber": (1.0, 0.55, 0.1), "M_Theme_Glow_Violet": (0.6, 0.25, 1.0), "M_Theme_Glow_Teal": (0.1, 0.9, 0.8)})
W.DETAIL.update(cyl_scale=1.0, bevel_bonus=1)
report = {}

def finish(name, P, tile=1.0):
    col = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(col)
    o = build_object(name, P, col, tile)
    mn, mx = bounds([o])                                   # ground-centre pivot: centre XY of the footprint, base at Z 0
    o.data.transform(Matrix.Translation((-(mn[0] + mx[0])/2, -(mn[1] + mx[1])/2, -mn[2])))
    export_fbx(os.path.join(OUT, name + ".fbx"), [o])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, name + ".blend"), compress=True)
    mn, mx = bounds([o]); report[name] = {"tris": tri_count([o]), "size": [round(mx[i] - mn[i], 3) for i in range(3)], "min": mn, "max": mx,
                                          "materials": [m.name for m in o.data.materials]}

def boxp(P, mn, mx, m, bev=0.02, seg=2): P.add(b_box(mn, mx), m, bev=bev, seg=seg)
def hullp(P, pts, m, bev=0.015): P.add(b_hull(pts), m, bev=bev, seg=2)
def chunk(rnd, c, r):
    return [Vector(c) + Vector((rnd.uniform(-1, 1)*r, rnd.uniform(-1, 1)*r, rnd.uniform(-0.6, 1)*r*0.8)) for _ in range(9)]
def arc_pts(r, a0, a1, n, z, cy=0.0):
    return [(r*math.sin(a0 + (a1 - a0)*i/(n - 1)), cy - r*math.cos(a0 + (a1 - a0)*i/(n - 1)), z) for i in range(n)]

# ===================== S1 Golden Haze: fractured brutalist boulevard column =====================
def s1():
    reset(); P = Part(); rnd = random.Random(11)
    WAL, FLO, BRZ = "M_Theme_S1_Wall", "M_Theme_S1_Floor", "M_Theme_Bronze"
    boxp(P, (-0.7, -0.7, 0.0), (0.7, 0.7, 0.28), WAL, 0.03)                                     # plinth
    boxp(P, (-0.52, -0.52, 0.28), (0.52, 0.52, 0.42), WAL, 0.025)
    boxp(P, (-0.545, -0.545, 0.4), (0.545, 0.545, 0.46), BRZ, 0.008)                              # bronze collar
    # shaft: chamfered square section, slight entasis, fractured slanted top
    sec = lambda z, w: [(w*math.cos(math.pi/4*k + math.pi/8)/math.cos(math.pi/8), w*math.sin(math.pi/4*k + math.pi/8)/math.cos(math.pi/8), z) for k in range(8)]
    rings = []
    for i in range(9):
        z = 0.46 + i*0.27; w = 0.38 - 0.03*(i/8)
        rings.append(sec(z, w))
    for k, p in enumerate(rings[-1]):                                                               # slanted fracture plane
        rings[-1][k] = (p[0], p[1], p[2] + 0.25*p[0]/0.38 + 0.12*p[1]/0.38 + rnd.uniform(-0.05, 0.05))
    P.add(b_loft(rings), WAL)
    for z in (1.1, 2.0): P.add(b_cyl((0, 0, z), (0, 0, z + 0.06), 0.4, seg=8), BRZ)                 # bronze bands
    for k in range(4):                                                                               # vertical grooves (fluting)
        a = math.pi/2*k
        boxp(P, (0.37*math.cos(a) - 0.03, 0.37*math.sin(a) - 0.03, 0.55), (0.37*math.cos(a) + 0.03, 0.37*math.sin(a) + 0.03, 2.4), WAL, 0.01)
    # broken top fragments and exposed rebar
    hullp(P, chunk(rnd, (0.05, 0.0, 3.0), 0.22), WAL, 0.02)
    for i in range(7):
        a = rnd.uniform(0, 2*math.pi); r = rnd.uniform(0.08, 0.26); x, y = r*math.cos(a), r*math.sin(a)
        top = Vector((x + rnd.uniform(-0.12, 0.12), y + rnd.uniform(-0.12, 0.12), 3.05 + rnd.uniform(0.0, 0.16)))
        P.add(b_cyl((x, y, 2.7), top, 0.012, seg=6), BRZ)
    # rubble field around the base (stays inside 1.4 x 1.4)
    for i in range(16):
        a = rnd.uniform(0, 2*math.pi); r = rnd.uniform(0.5, 0.58); s = rnd.uniform(0.05, 0.11)
        hullp(P, chunk(rnd, (r*math.cos(a), r*math.sin(a), s*0.6), s), FLO if i % 3 else WAL, 0.01)
    hullp(P, chunk(rnd, (0.35, -0.48, 0.42), 0.16), WAL, 0.015)                                     # fallen slab resting on plinth
    finish("ENV_S1_RuinedPillar", P, 1.0)

# ===================== S2 Neon Magenta: cyber-noir street kiosk =====================
def s2():
    reset(); P = Part()
    WAL, DM, MAG, CY, FLO = "M_Theme_S2_Wall", "M_Theme_DarkMetal", "M_Theme_Glow_Magenta", "M_Theme_Glow_Cyan", "M_Theme_S2_Floor"
    boxp(P, (-1.2, -0.7, 0.0), (1.2, 0.7, 0.08), FLO, 0.02)                                         # base slab
    boxp(P, (-1.1, 0.25, 0.08), (1.1, 0.62, 2.25), WAL, 0.02)                                       # back booth
    boxp(P, (-1.05, -0.35, 0.08), (1.05, 0.25, 1.0), WAL, 0.02)                                     # counter
    boxp(P, (-1.1, -0.45, 1.0), (1.1, 0.25, 1.06), DM, 0.012)                                       # counter top
    boxp(P, (-1.02, -0.36, 0.86), (1.02, -0.35, 0.9), CY, 0.002)                                    # cyan counter strip
    for x in (-1.12, 1.12): boxp(P, (x - 0.04, -0.62, 0.08), (x + 0.04, -0.54, 2.45), DM, 0.01)    # front posts
    # slanted awning with glowing magenta edge and underside light bars
    aw = [(x, y, z) for x in (-1.2, 1.2) for (y, z) in ((0.66, 2.45), (-0.7, 2.25), (-0.7, 2.31), (0.66, 2.52))]
    hullp(P, aw, DM, 0.012)
    boxp(P, (-1.2, -0.72, 2.24), (1.2, -0.69, 2.3), MAG, 0.004)
    for x in (-0.7, 0.0, 0.7): boxp(P, (x - 0.25, -0.4, 2.27), (x + 0.25, -0.36, 2.29), MAG, 0.002)
    # roof sign box
    boxp(P, (-0.8, 0.1, 2.48), (0.8, 0.26, 2.6), DM, 0.01)
    boxp(P, (-0.74, 0.09, 2.5), (0.74, 0.1, 2.58), CY, 0.002)
    # terminal: angled screen + keypad on the counter
    hullp(P, [(x, y, z) for x in (-0.35, 0.35) for (y, z) in ((0.05, 1.06), (0.2, 1.06), (0.12, 1.62), (0.2, 1.62))], DM, 0.012)
    hullp(P, [(x, y, z) for x in (-0.3, 0.3) for (y, z) in ((0.04, 1.12), (0.11, 1.57))] + [(x, 0.035, 1.12) for x in (-0.3, 0.3)], CY, 0.002)
    boxp(P, (-0.25, -0.3, 1.06), (0.25, -0.1, 1.09), DM, 0.006)
    for i in range(4):
        for j in range(2): boxp(P, (-0.2 + i*0.1, -0.27 + j*0.08, 1.09), (-0.13 + i*0.1, -0.21 + j*0.08, 1.1), MAG if (i + j) % 2 else CY, 0.002)
    # side poster light boxes and shelves of glowing product cans
    for s in (-1, 1):
        boxp(P, (s*0.95 - 0.12, 0.2, 1.2), (s*0.95 + 0.12, 0.25, 2.1), DM, 0.008)
        boxp(P, (s*0.95 - 0.1, 0.19, 1.25), (s*0.95 + 0.1, 0.2, 2.05), MAG if s > 0 else CY, 0.002)
    for z in (1.35, 1.75):
        boxp(P, (-0.75, 0.05, z), (0.75, 0.25, z + 0.025), DM, 0.006)
        for i in range(9):
            x = -0.68 + i*0.17
            if abs(x) < 0.42: continue
            P.add(b_cyl((x, 0.15, z + 0.025), (x, 0.15, z + 0.13), 0.03, seg=12), CY if i % 2 else MAG)
    # cable bundle from roof to ground
    for dx in (0.0, 0.035):
        P.add(b_cyl((1.18 + dx, 0.55, 0.08), (1.18 + dx, 0.55, 2.45), 0.014, seg=8), DM)
    finish("ENV_S2_NeonKiosk", P, 1.0)

# ===================== S3 Crimson Reactor: pressurised coolant tank + manifold =====================
def s3():
    reset(); P = Part()
    WAL, DM, CR, AM, FLO = "M_Theme_S3_Wall", "M_Theme_DarkMetal", "M_Theme_Glow_Crimson", "M_Theme_Glow_Amber", "M_Theme_S3_Floor"
    boxp(P, (-0.9, -0.9, 0.0), (0.9, 0.9, 0.12), FLO, 0.02)                                         # grate skid
    boxp(P, (-0.62, -0.62, 0.12), (0.62, 0.62, 0.32), WAL, 0.02)                                    # hazard plinth
    P.add(b_cyl((0, 0, 0.32), (0, 0, 2.45), 0.55, seg=40), WAL)                                      # tank shell
    P.add(b_sphere((0, 0, 2.45), (0.55, 0.55, 0.38), 40, 12), WAL)                                   # dome (lower half buried)
    for z in (0.55, 1.15, 1.75, 2.3): P.add(b_cyl((0, 0, z), (0, 0, z + 0.07), 0.575, seg=40), DM)  # reinforcement rings
    # crimson sight-glass windows (front and side), framed
    for a in (0.0, math.pi/2, -math.pi/2):
        d = Vector((math.sin(a), -math.cos(a), 0))
        c0 = d*0.55; side = Vector((d.y, -d.x, 0))
        hullp(P, [c0 + side*sx*0.09 + d*dd + Vector((0, 0, z)) for sx in (-1, 1) for dd in (-0.02, 0.03) for z in (0.7, 2.1)], DM, 0.01)
        hullp(P, [c0 + side*sx*0.06 + d*dd + Vector((0, 0, z)) for sx in (-1, 1) for dd in (0.0, 0.035) for z in (0.75, 2.05)], CR, 0.004)
    # top valve stack, pressure relief and pipe manifold down the back
    P.add(b_cyl((0, 0, 2.8), (0, 0, 2.95), 0.12, seg=24), DM)
    P.add(b_cyl((0, 0, 2.95), (0, 0, 3.0), 0.18, seg=24), WAL)
    for ang in (0.6, 2.4, 4.2):
        a = Vector((math.cos(ang)*0.3, math.sin(ang)*0.3, 2.7)); b = Vector((math.cos(ang)*0.78, math.sin(ang)*0.78, 2.6))
        P.add(b_cyl(a, b, 0.06, seg=16), DM); P.add(b_cyl(b, Vector((b.x, b.y, 0.12)), 0.06, seg=16), DM)
        P.add(b_sphere(b, 0.075, 16, 10), DM)
        for z in (0.6, 1.4, 2.2): P.add(b_cyl(Vector((b.x, b.y, z)), Vector((b.x, b.y, z + 0.05)), 0.085, seg=16), WAL)   # flanges
        P.add(b_cyl(Vector((b.x, b.y, 1.0)), Vector((b.x*1.1, b.y*1.1, 1.0)), 0.04, seg=12), DM)                         # valve stem
        P.add(b_cyl(Vector((b.x*1.12, b.y*1.12, 1.0)), Vector((b.x*1.15, b.y*1.15, 1.0)), 0.09, seg=20), CR)            # crimson valve wheel
    # gauges
    for z in (1.3, 1.5):
        c = Vector((0.3, -0.48, z)); P.add(b_cyl(c, c + Vector((0.03, -0.06, 0)), 0.06, seg=20), DM)
        P.add(b_cyl(c + Vector((0.03, -0.061, 0)), c + Vector((0.031, -0.064, 0)), 0.045, seg=20), AM)
    # warning beacons on the plinth corners
    for sx in (-1, 1): P.add(b_cyl((sx*0.5, -0.5, 0.32), (sx*0.5, -0.5, 0.42), 0.05, seg=16), AM)
    finish("ENV_S3_ReactorTank", P, 1.0)

# ===================== S4 Obsidian Data Vault: server monolith =====================
def s4():
    reset(); P = Part()
    SH, PAN, CY, VI = "M_Theme_S4_Floor", "M_Theme_S4_Wall", "M_Theme_Glow_Cyan", "M_Theme_Glow_Violet"
    boxp(P, (-0.7, -0.7, 0.0), (0.7, 0.7, 0.1), SH, 0.02)                                           # stepped base
    boxp(P, (-0.58, -0.58, 0.1), (0.58, 0.58, 0.22), SH, 0.02)
    boxp(P, (-0.6, -0.6, 0.2), (0.6, 0.6, 0.215), CY, 0.003)
    # tapered glossy shell (open front/back faces carry the server panels)
    hullp(P, [(x*s, y*s, z) for (s, z) in ((1.0, 0.22), (0.82, 3.25)) for x in (-0.48, 0.48) for y in (-0.36, 0.36)], SH, 0.03)
    for side in (-1, 1):                                                                             # recessed server panels front/back
        hullp(P, [(x*s, side*(0.36*s + 0.004), z) for (s, z) in ((0.98, 0.45), (0.84, 3.0)) for x in (-0.36, 0.36)] +
                 [(x*s, side*(0.33*s), z) for (s, z) in ((0.98, 0.45), (0.84, 3.0)) for x in (-0.36, 0.36)], PAN, 0.006)
        for k in range(6):                                                                         # blade strips, alternating cyan/violet
            x = -0.3 + k*0.12
            hullp(P, [(x*s + dx, side*(0.365*s + 0.01), z) for (s, z) in ((0.98, 0.5), (0.84, 2.95)) for dx in (-0.006, 0.006)] +
                     [(x*s + dx, side*(0.365*s), z) for (s, z) in ((0.98, 0.5), (0.84, 2.95)) for dx in (-0.006, 0.006)], CY if k % 2 else VI, 0.0)
    for sx in (-1, 1):                                                                               # side cooling fins
        for i in range(10):
            z = 0.5 + i*0.25; s = 1.0 - 0.18*(z - 0.22)/3.03
            boxp(P, (min(sx*0.48*s, sx*0.53*s), -0.25*s, z), (max(sx*0.48*s, sx*0.53*s), 0.25*s, z + 0.05), SH, 0.006)
    boxp(P, (-0.42, -0.32, 3.25), (0.42, 0.32, 3.31), SH, 0.015)                                    # cap
    boxp(P, (-0.3, -0.2, 3.31), (0.3, 0.2, 3.4), VI, 0.01)                                          # violet crown light
    finish("ENV_S4_ServerMonolith", P, 1.0)

# ===================== S5 Rainy Teal Containment: curved cryo vitals console =====================
def s5():
    reset(); P = Part()
    WAL, DM, GL, TL = "M_Theme_S5_Wall", "M_Theme_DarkMetal", "M_Theme_TealGlass", "M_Theme_Glow_Teal"
    R = 1.1; CY = 1.1                                                                                # arc centre behind the console (+Y)
    a0, a1 = -0.72, 0.72; n = 16
    def band(r_in, r_out, z0, z1, a0=a0, a1=a1, n=n):
        inner0, outer0 = arc_pts(r_in, a0, a1, n, z0, CY), arc_pts(r_out, a0, a1, n, z0, CY)
        inner1, outer1 = arc_pts(r_in, a0, a1, n, z1, CY), arc_pts(r_out, a0, a1, n, z1, CY)
        bm = bmesh.new()
        v = lambda p: bm.verts.new(p)
        rows = [[v(p) for p in ring] for ring in (outer0, outer1, inner1, inner0)]
        for i in range(n - 1):
            for k in range(4):
                a, b = rows[k], rows[(k + 1) % 4]
                bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
        bm.faces.new([r[0] for r in rows][::-1]); bm.faces.new([r[-1] for r in rows])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm
    hullp(P, [(x, y, z) for x in (-0.36, 0.36) for y in (CY - R - 0.02, CY - R + 0.56) for z in (0.0, 1.25)], WAL, 0.02)   # rear cryo pump cabinet
    for k in range(5): boxp(P, (-0.3, CY - R + 0.56, 0.25 + k*0.18), (0.3, CY - R + 0.57, 0.3 + k*0.18), TL, 0.002)       # teal vents
    P.add(band(R - 0.05, R + 0.25, 0.0, 0.1), DM)                                                   # plinth
    P.add(band(R + 0.0, R + 0.2, 0.1, 0.85), WAL, bev=0.015)                                         # curved body
    P.add(band(R - 0.02, R + 0.42, 0.85, 0.93), WAL, bev=0.012)                                      # desk top lip
    P.add(band(R + 0.205, R + 0.215, 0.2, 0.7, n=14), TL)                                            # teal front light line (thin)
    # sloped control surface with glowing readouts
    for i in range(5):
        aa = a0 + 0.12 + i*(a1 - a0 - 0.24)/4
        p = lambda r, z, da=0.0: (r*math.sin(aa + da), CY - r*math.cos(aa + da), z)
        hullp(P, [p(r, z, da) for da in (-0.09, 0.09) for (r, z) in ((R + 0.38, 0.93), (R + 0.12, 1.02))] +
                 [p(R + 0.38, 0.95, da) for da in (-0.09, 0.09)], DM, 0.006)
        hullp(P, [p(r, z + 0.012, da) for da in (-0.075, 0.075) for (r, z) in ((R + 0.34, 0.94), (R + 0.15, 1.01))], TL, 0.0)
    # upright curved holo-glass panel with framed readout bars
    P.add(band(R + 0.02, R + 0.05, 1.0, 1.8, a0 + 0.06, a1 - 0.06), GL)
    P.add(band(R + 0.0, R + 0.07, 1.78, 1.82, a0 + 0.04, a1 - 0.04), DM, bev=0.004)
    P.add(band(R + 0.0, R + 0.07, 0.98, 1.02, a0 + 0.04, a1 - 0.04), DM, bev=0.004)
    for aa in (a0 + 0.05, 0.0, a1 - 0.05):
        P.add(band(R - 0.005, R + 0.075, 1.0, 1.8, aa - 0.012, aa + 0.012, 3), DM)
    for i, (z, w) in enumerate(((1.65, 0.36), (1.5, 0.22), (1.38, 0.3), (1.26, 0.16), (1.14, 0.26))):
        P.add(band(R + 0.05, R + 0.058, z, z + 0.04, -0.6, -0.6 + w, 6), TL)                         # vitals bars (left pane)
    for k in range(10):                                                                               # heartbeat trace (right pane)
        aa = 0.08 + k*0.045; h = (0.12 if k in (4, 6) else 0.0) + (-0.06 if k == 5 else 0.0)
        P.add(band(R + 0.05, R + 0.058, 1.35 + h, 1.38 + h, aa, aa + 0.04, 2), TL)
    finish("ENV_S5_CryoConsole", P, 1.0)

for nm, fn in (("ENV_S1_RuinedPillar", s1), ("ENV_S2_NeonKiosk", s2), ("ENV_S3_ReactorTank", s3),
               ("ENV_S4_ServerMonolith", s4), ("ENV_S5_CryoConsole", s5)):
    if not only or nm in only: fn()
print("JSON>" + json.dumps(report))
