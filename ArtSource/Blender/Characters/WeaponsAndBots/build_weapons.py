# TheBond weapons: heavy sci-fi revolver (WPN_Handgun, in place), retro-futuristic tactical shotgun, cyber mono-blade.
# 100 % original procedural geometry. Blender axes: grip pivot at (0,0,0), muzzle/blade toward -Y (= Unity +Z), up +Z.
# Usage: blender -b --factory-startup --python build_weapons.py -- <repo> [names...]
import bpy, bmesh, math, os, sys, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from wb_common import *
from mathutils import Vector, Matrix
args = sys.argv[sys.argv.index("--")+1:]; repo = args[0]; only = set(args[1:])
SRC = os.path.join(repo, "ArtSource/Blender/Characters/WeaponsAndBots"); OUT = os.path.join(repo, "Assets/Models/Characters")
GM, PO, ST, GC, GA, BE, GW = "M_Wpn_Gunmetal", "M_Wpn_Polymer", "M_Wpn_Steel", "M_Wpn_GlowCyan", "M_Wpn_GlowAmber", "M_Wpn_BladeEdge", "M_Wpn_GripWrap"
Rx = lambda deg: Matrix.Rotation(math.radians(deg), 4, 'X')
report = {}

def finish(name, P, tile, squash=None):
    if squash:   # compress geometry ahead of y0 along -Y by factor k (shortens the barrel without touching the grip)
        y0, k = squash
        for bm, _, _ in P.pieces:
            for v in bm.verts:
                if v.co.y < y0: v.co.y = y0 + (v.co.y - y0) * k
    col = bpy.data.collections.new(name); bpy.context.scene.collection.children.link(col)
    o = build_object(name, P, col, tile)
    export_fbx(os.path.join(OUT, name + ".fbx"), [o])
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(SRC, name + ".blend"), compress=True)
    mn, mx = bounds([o]); report[name] = {"tris": tri_count([o]), "min": mn, "max": mx, "materials": [m.name for m in o.data.materials]}

def grip(P, top, bot, w, d, tilt, mat_, bev):
    """Angled pistol grip as a lofted rounded section from top centre to bottom centre."""
    secs = []
    for i in range(7):
        t = i/6; c = Vector(top).lerp(Vector(bot), t); ww = w*(1 - 0.08*t); dd = d*(1 + 0.06*math.sin(t*math.pi))
        ring = []
        for k in range(16):
            a = 2*math.pi*k/16; ring.append((c.x + ww*0.5*math.cos(a), c.y + dd*0.5*math.sin(a), c.z))
        secs.append(ring)
    bm = b_loft(secs); P.add(bm, mat_)

# ===================== WPN_Handgun: heavy revolver, ~0.33 m =====================
def handgun():
    reset(); P = Part()
    grip(P, (0, 0.012, 0.03), (0, 0.04, -0.085), 0.032, 0.048, 0, PO, 0)
    P.add(b_box((-0.0175, -0.004, -0.09), (0.0175, 0.062, -0.078)), GM, bev=0.003, seg=3)                 # grip base cap
    for s in (-1, 1):                                                                                      # grip side panels w/ cyan inlay
        P.add(xf(b_box((s*0.0165 - 0.002, -0.012, -0.065), (s*0.0165 + 0.002, 0.03, 0.02)), Matrix.Translation((0, 0.012, 0.03)) @ Rx(14) @ Matrix.Translation((0, -0.012, -0.03))), GM, bev=0.0015, seg=2)
        P.add(xf(b_box((s*0.0185 - 0.0005, 0.0, -0.04), (s*0.0185 + 0.0005, 0.008, 0.0)), Matrix.Translation((0, 0.012, 0.03)) @ Rx(14) @ Matrix.Translation((0, -0.012, -0.03))), GC)
    P.add(b_box((-0.0165, -0.105, 0.02), (0.0165, 0.06, 0.062)), GM, bev=0.003, seg=3)                   # lower frame
    P.add(b_box((-0.0175, -0.095, 0.094), (0.0175, 0.055, 0.112)), GM, bev=0.003, seg=3)                 # top strap
    P.add(b_box((-0.0175, 0.035, 0.055), (0.0175, 0.062, 0.1)), GM, bev=0.004, seg=3)                    # recoil shield
    P.add(b_cyl((0, -0.005, 0.077), (0, -0.075, 0.077), 0.027, seg=40), ST)                              # cylinder
    for k in range(6):                                                                                     # cylinder flutes
        a = 2*math.pi*k/6; c = Vector((0.026*math.cos(a), 0, 0.077 + 0.026*math.sin(a)))
        P.add(b_cyl((c.x, -0.012, c.z), (c.x, -0.068, c.z), 0.006, seg=12), GM)
        cc = Vector((0.016*math.cos(a+0.52), 0, 0.077 + 0.016*math.sin(a+0.52)))
        P.add(b_cyl((cc.x, -0.0755, cc.z), (cc.x, -0.0745, cc.z), 0.0055, seg=16), PO)                   # chamber mouths
    P.add(b_cyl((0, -0.001, 0.077), (0, 0.004, 0.077), 0.011, seg=24), GM)                                # cylinder hub
    P.add(b_box((-0.019, -0.29, 0.052), (0.019, -0.078, 0.104)), GM, bev=0.004, seg=3)                  # heavy barrel shroud
    for i in range(7):                                                                                     # side vent slots
        y0 = -0.27 + i*0.026
        for s in (-1, 1): P.add(b_box((s*0.0192 - 0.0012, y0, 0.07), (s*0.0192 + 0.0012, y0 + 0.014, 0.088)), PO, bev=0.0006, seg=1)
    for s in (-1, 1): P.add(b_box((s*0.0196 - 0.0006, -0.28, 0.06), (s*0.0196 + 0.0006, -0.09, 0.064)), GC)   # cyan side light lines
    P.add(b_box((-0.008, -0.285, 0.104), (0.008, -0.08, 0.109)), GM, bev=0.0015, seg=2)                  # top rib base
    for i in range(14): P.add(b_box((-0.007, -0.28 + i*0.0145, 0.109), (0.007, -0.272 + i*0.0145, 0.114)), ST, bev=0.001, seg=1)   # rail teeth
    P.add(b_cyl((0, -0.29, 0.078), (0, -0.296, 0.078), 0.017, seg=40), GM)                               # muzzle face
    P.add(b_cyl((0, -0.2965, 0.078), (0, -0.2955, 0.078), 0.012, 0.0115, seg=40), GC)                     # glowing muzzle ring
    P.add(b_cyl((0, -0.297, 0.078), (0, -0.25, 0.078), 0.007, seg=24), PO)                                 # bore
    P.add(b_cyl((0, -0.2, 0.043), (0, -0.078, 0.043), 0.0065, seg=20), ST)                                 # ejector rod
    P.add(b_box((-0.008, -0.205, 0.036), (0.008, -0.19, 0.052)), GM, bev=0.002, seg=2)                   # rod lug
    P.add(b_hull([(x, y, z) for x in (-0.006, 0.006) for (y, z) in ((0.05, 0.088), (0.062, 0.1), (0.075, 0.118), (0.068, 0.124), (0.055, 0.112))]), GM)   # hammer
    P.add(b_box((-0.005, 0.03, 0.112), (0.005, 0.042, 0.12)), ST, bev=0.001, seg=1)                      # rear sight
    P.add(b_box((-0.0025, -0.282, 0.114), (0.0025, -0.268, 0.124)), GA, bev=0.0008, seg=1)               # amber front sight
    tg = [((0, -0.07, 0.02), (0, -0.075, -0.004)), ((0, -0.075, -0.004), (0, -0.04, -0.016)), ((0, -0.04, -0.016), (0, 0.005, -0.004))]
    for a, b in tg: P.add(b_cyl(a, b, 0.0035, seg=12), GM)                                                 # trigger guard
    P.add(b_hull([(x, y, z) for x in (-0.003, 0.003) for (y, z) in ((-0.03, 0.02), (-0.022, 0.02), (-0.036, 0.0), (-0.03, -0.004))]), ST)   # trigger
    P.add(b_box((-0.0175, -0.06, 0.062), (0.0175, -0.004, 0.066)), GA)                                     # amber charge line
    finish("WPN_Handgun", P, 0.12, squash=(-0.078, 0.8))

# ===================== WPN_Shotgun: retro-futuristic tactical, ~0.82 m =====================
def shotgun():
    reset(); P = Part()
    grip(P, (0, 0.03, 0.03), (0, 0.06, -0.09), 0.03, 0.045, 0, PO, 0)
    P.add(b_box((-0.025, -0.13, 0.02), (0.025, 0.1, 0.1)), GM, bev=0.005, seg=3)                         # receiver
    P.add(b_box((-0.0255, -0.1, 0.045), (0.0255, 0.05, 0.075)), PO, bev=0.002, seg=2)                    # ejection panel
    for s in (-1, 1): P.add(b_box((s*0.026 - 0.0008, -0.12, 0.08), (s*0.026 + 0.0008, 0.09, 0.086)), GA)   # amber receiver lines
    for i in range(6): P.add(b_cyl((0.0265, -0.08 + i*0.022, 0.034), (0.029, -0.08 + i*0.022, 0.034), 0.006, seg=16), GA)   # shell window
    P.add(b_box((-0.012, -0.12, 0.1), (0.012, 0.08, 0.106)), GM, bev=0.002, seg=2)                       # top rail
    for i in range(12): P.add(b_box((-0.011, -0.115 + i*0.016, 0.106), (0.011, -0.107 + i*0.016, 0.111)), ST, bev=0.001, seg=1)
    P.add(b_box((-0.016, -0.06, 0.111), (0.016, 0.01, 0.15)), GM, bev=0.004, seg=3)                      # holo sight body
    P.add(b_box((-0.012, -0.058, 0.118), (0.012, -0.056, 0.145)), GC)                                     # cyan sight lens
    P.add(b_cyl((0, -0.1, 0.082), (0, -0.53, 0.082), 0.0145, seg=32), GM)                                  # barrel
    P.add(b_cyl((0, -0.1, 0.048), (0, -0.46, 0.048), 0.0135, seg=32), GM)                                  # magazine tube
    P.add(b_hull([(x, y, z) for x in (-0.03, 0.03) for y in (-0.53, -0.18) for z in (0.06, 0.103)]), GM)  # heat shield shell
    bm = b_hull([(x, y, z) for x in (-0.024, 0.024) for y in (-0.5, -0.19) for z in (0.068, 0.1)])
    P.add(bm, PO)                                                                                           # shield inner (dark)
    for i in range(9): P.add(b_box((-0.031, -0.49 + i*0.033, 0.074), (0.031, -0.474 + i*0.033, 0.096)), PO, bev=0.002, seg=1)   # vents
    P.add(b_box((-0.034, -0.19, 0.03), (0.034, -0.35, 0.068)), PO, bev=0.008, seg=3)                     # pump fore-end
    for i in range(7): P.add(b_box((-0.0345, -0.205 - i*0.02, 0.032), (0.0345, -0.214 - i*0.02, 0.066)), GM, bev=0.0015, seg=1)  # pump grooves
    P.add(b_box((-0.024, -0.56, 0.035), (0.024, -0.525, 0.11)), GM, bev=0.004, seg=3)                    # muzzle brake
    for s in (-1, 1): P.add(b_box((s*0.0245 - 0.001, -0.555, 0.07), (s*0.0245 + 0.001, -0.53, 0.098)), PO)
    P.add(b_cyl((0, -0.5615, 0.082), (0, -0.5605, 0.082), 0.011, seg=32), GA)                             # amber muzzle glow
    P.add(b_hull([(x, y, z) for x in (-0.02, 0.02) for (y, z) in ((0.1, 0.095), (0.1, 0.035), (0.2, 0.08), (0.2, 0.02))]), GM)   # stock spine
    P.add(b_hull([(x, y, z) for x in (-0.015, 0.015) for (y, z) in ((0.2, 0.08), (0.2, 0.05), (0.29, 0.085), (0.29, 0.06))]), GM)   # stock top strut
    P.add(b_hull([(x, y, z) for x in (-0.015, 0.015) for (y, z) in ((0.2, 0.035), (0.2, 0.0), (0.29, -0.02), (0.29, -0.045))]), GM) # stock lower strut
    P.add(b_box((-0.022, 0.285, -0.06), (0.022, 0.31, 0.095)), PO, bev=0.008, seg=3)                     # butt pad
    P.add(b_box((-0.023, 0.282, 0.0), (0.023, 0.285, 0.05)), GA)                                           # amber butt stripe
    tg = [((0, -0.04, 0.02), (0, -0.045, -0.006)), ((0, -0.045, -0.006), (0, 0.0, -0.016)), ((0, 0.0, -0.016), (0, 0.03, -0.004))]
    for a, b in tg: P.add(b_cyl(a, b, 0.004, seg=12), GM)
    P.add(b_hull([(x, y, z) for x in (-0.003, 0.003) for (y, z) in ((0.0, 0.02), (0.008, 0.02), (-0.006, 0.0), (0.0, -0.004))]), ST)
    finish("WPN_Shotgun", P, 0.2, squash=(-0.13, 0.88))

# ===================== WPN_MeleeBlade: cyber mono-blade katana, ~1.05 m =====================
def blade():
    reset(); P = Part()
    # handle (tsuka): oval section, slight taper, wrapped
    secs = []
    for i in range(37):
        y = 0.115 - i*(0.215/36); s = 1 + 0.06*math.sin(i/36*math.pi) + 0.012*math.cos(i*math.pi/3)
        secs.append([(0.0145*s*math.cos(2*math.pi*k/48), y, 0.017*s*math.sin(2*math.pi*k/48)) for k in range(48)])
    P.add(b_loft(secs), GW)
    P.add(b_cyl((0, 0.115, 0), (0, 0.13, 0), 0.019, 0.016, seg=32), ST)                                   # pommel cap
    P.add(b_cyl((0, 0.122, 0), (0, 0.131, 0), 0.008, seg=24), GC)                                          # pommel cyan core
    for y in (0.07, 0.01, -0.05): P.add(b_cyl((0, y, 0), (0, y - 0.006, 0), 0.0185, seg=32), ST)          # handle rings
    # guard (tsuba): hexagonal plate with cyan ring
    hexg = [(0.045*math.cos(math.pi/3*k + math.pi/6), 0.052*math.sin(math.pi/3*k + math.pi/6)) for k in range(6)]
    P.add(b_loft([[(x, -0.1, z) for x, z in hexg], [(x, -0.112, z) for x, z in hexg]]), GM, bev=0.002, seg=2)
    P.add(b_cyl((0, -0.0995, 0), (0, -0.1125, 0), 0.034, seg=48, cap=False), GC)
    P.add(b_box((-0.008, -0.13, -0.017), (0.008, -0.112, 0.02)), ST, bev=0.002, seg=2)                    # collar (habaki)
    # blade: lofted along -Y with gentle upward curve, spine on top (+Z), edge below
    L = 0.8; N = 240; sec, edge = [], []
    for i in range(N + 1):
        t = i/N; y = -0.13 - t*L; zc = 0.035*t*t
        hgt = 0.032*(1 - 0.25*t) if t < 0.94 else 0.032*0.765*max(0.0, (1 - t)/0.06)
        th = 0.0034*(1 - 0.4*t)
        if t >= 0.94: th *= max(0.15, (1 - t)/0.06)
        top = zc + hgt*0.5; bot = zc - hgt*0.5; mid = zc + hgt*0.1
        if t >= 0.94: top = zc + hgt*0.5 + (0.032*0.765*0.5 - hgt*0.5)  # keep spine line straight into the tip, edge sweeps up
        sec.append([(0, y, top), (th, y, top - 0.002), (th, y, mid), (0.0006, y, bot + 0.004), (-0.0006, y, bot + 0.004), (-th, y, mid), (-th, y, top - 0.002)])
        edge.append([(0.00065, y, bot + 0.0042), (0.0002, y, bot + 0.0002), (-0.0002, y, bot + 0.0002), (-0.00065, y, bot + 0.0042)])
    P.add(b_loft(sec), GM)
    P.add(b_loft(edge), BE)                                                                                 # platinum mirror edge
    hl = []
    for i in range(N - 6):                                                                                  # subtle cyan fuller line
        t = i/N; y = -0.15 - t*L*0.97; zc = 0.035*t*t; hgt = 0.032*(1 - 0.25*t); th = 0.0034*(1 - 0.4*t) + 0.0002
        hl.append([(th, y, zc + hgt*0.18), (th, y, zc + hgt*0.24), (-th, y, zc + hgt*0.24), (-th, y, zc + hgt*0.18)])
    P.add(b_loft(hl), GC)
    finish("WPN_MeleeBlade", P, 0.15)

for nm, fn in (("WPN_Handgun", handgun), ("WPN_Shotgun", shotgun), ("WPN_MeleeBlade", blade)):
    if not only or nm in only: fn()
print("JSON>" + json.dumps(report))
