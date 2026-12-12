"""TheBond - arena hazard props (100% original procedural geometry, no third-party assets).

  ENV_LaserEmitter_1x2          heavy industrial laser pylon, children Base + Head (Head pivot = tilt/yaw joint,
                                lens points +Z in Unity)
  ENV_DestructibleBarricade_4x2 cracked reinforced concrete/steel barricade, children Chunk_L / Chunk_M / Chunk_R
                                (each pivot at its own ground centre, so Combat can knock them apart) + WeakPoints
                                (glowing amber fracture seams)
  ENV_SlidingBarrier_4x2        hydraulic rail-mounted crusher gate, children Rail (static) + Gate (pivot on the
                                rail top centre; slide it along local X, crusher teeth lead on +X Blender = -X Unity)

blender -b --factory-startup --python build_hazards.py -- <repo_root>

Uses ArtSource/Blender/Characters/Bosses/procgeo.py (same author/task). 1 unit = 1 m, root pivot at the ground
centre, front = -Y Blender = +Z Unity, children have zero rotation / unit scale.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

REPO = sys.argv[sys.argv.index("--") + 1]
sys.path.insert(0, os.path.join(REPO, "ArtSource", "Blender", "Characters", "Bosses"))
import procgeo as pg  # noqa: E402
from procgeo import Part, X, Y, Z, basis, bezier, look  # noqa: E402

SRC = os.path.join(REPO, "ArtSource", "Blender", "Environment", "Hazards")
OUT = os.path.join(REPO, "Assets", "Models", "Environment", "Hazards")
V = lambda *a: Vector(a)  # noqa: E731
T = Matrix.Translation

PALETTE = {
    "Haz_Concrete": ((0.36, 0.35, 0.33), 0.0, 0.9, 0.0),
    "Haz_Steel": ((0.12, 0.125, 0.13), 0.85, 0.45, 0.0),
    "Haz_Chevron": ((0.9, 0.6, 0.05), 0.1, 0.5, 0.0),
    "Haz_Rubber": ((0.03, 0.03, 0.03), 0.0, 0.8, 0.0),
    "Haz_AmberGlow": ((1.0, 0.5, 0.08), 0.0, 0.3, 6.0),
    "Haz_LaserRed": ((1.0, 0.08, 0.05), 0.0, 0.2, 8.0),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    return pg.make_materials(PALETTE)


# ====================================================================== laser emitter
def laser_emitter(mats):
    base = Part("Base")
    base.box((0.98, 0.98, 0.24), T(V(0, 0, 0.12)), "Haz_Steel", bevel=0.04, segs=4)
    base.box((1.0, 1.0, 0.08), T(V(0, 0, 0.1)), "Haz_Chevron", bevel=0.01, segs=1)
    base.box((0.8, 0.8, 0.08), T(V(0, 0, 0.28)), "Haz_Steel", bevel=0.02, segs=2)
    for sx in (1, -1):
        for sy in (1, -1):
            base.cyl(0.035, 0.035, 0.05, 6, T(V(sx * 0.4, sy * 0.4, 0.26)), "Haz_Steel", bevel=0.008)
            base.box((0.12, 0.12, 0.34), T(V(sx * 0.33, sy * 0.33, 0.45)) @ Matrix.Rotation(math.radians(45), 4, "Z"),
                     "Haz_Steel", bevel=0.02, segs=2)  # corner buttress
    base.cyl(0.24, 0.24, 1.36, 8, T(V(0, 0, 0.98)), "Haz_Steel", bevel=0.015, bsegs=3)
    for i in range(8):  # column bolt rings
        a = 2 * math.pi * (i + 0.5) / 8
        for z in (0.4, 1.58):
            base.cyl(0.022, 0.022, 0.03, 10, look(V(0.245 * math.cos(a), 0.245 * math.sin(a), z), V(math.cos(a), math.sin(a), 0)), "Haz_Steel", bevel=0.005)
    for i in range(16):  # deck bolts
        a = 2 * math.pi * i / 16
        base.cyl(0.018, 0.018, 0.025, 10, T(V(0.33 * math.cos(a), 0.33 * math.sin(a), 0.33)), "Haz_Steel", bevel=0.005)
    for i in range(6):
        base.cyl(0.31, 0.31, 0.03, 32, T(V(0, 0, 0.62 + i * 0.15)), "Haz_Steel", bevel=0.006)
    base.cyl(0.27, 0.27, 0.05, 32, T(V(0, 0, 1.6)), "Haz_AmberGlow")
    for sx in (1, -1):  # cable conduits up the back
        path = bezier(V(sx * 0.2, 0.4, 0.3), V(sx * 0.2, 0.38, 0.9), V(sx * 0.22, 0.34, 1.3), V(sx * 0.2, 0.26, 1.7), 10)
        base.tube(path, [0.035] * 10, 12, "Haz_Rubber")
        base.box((0.1, 0.1, 0.1), T(V(sx * 0.2, 0.4, 0.33)), "Haz_Steel", bevel=0.015, segs=1)
    base.box((0.6, 0.5, 0.12), T(V(0, 0.02, 1.7)), "Haz_Steel", bevel=0.03, segs=2)
    for sx in (1, -1):  # yoke arms
        base.box((0.07, 0.34, 0.42), T(V(sx * 0.44, 0.02, 1.9)), "Haz_Steel", bevel=0.02, segs=2)

    pivot = V(0, 0.02, 1.95)
    head = Part("Head")
    head.box((0.76, 0.7, 0.42), T(pivot), "Haz_Steel", bevel=0.05, segs=5)
    for i in range(5):  # heat-sink fins
        head.box((0.66, 0.04, 0.05), T(V(0, -0.22 + i * 0.11, 2.185)), "Haz_Steel", bevel=0.008, segs=1)
    for sx in (1, -1):
        head.box((0.02, 0.5, 0.2), T(V(sx * 0.385, 0.02, 1.96)), "Haz_Chevron", bevel=0.004, segs=1)
        head.cyl(0.07, 0.07, 0.06, 24, look(V(sx * 0.43, 0.02, 1.95), V(sx, 0, 0)), "Haz_Steel", bevel=0.01)  # trunnion
    lens_c = V(0, -0.41, 1.95)
    head.cyl(0.17, 0.15, 0.16, 40, look(lens_c, -Y), "Haz_Steel", bevel=0.012, bsegs=2)
    for y in (-0.355, -0.44):
        head.cyl(0.19, 0.19, 0.025, 40, look(V(0, y, 1.95), -Y), "Haz_Steel", bevel=0.005)
    head.sphere(0.125, 32, 16, T(V(0, -0.455, 1.95)), "Haz_LaserRed", scale=(1, 0.35, 1))
    for i in range(3):  # rear amber vent slits
        head.box((0.5, 0.02, 0.04), T(V(0, 0.375, 1.86 + i * 0.08)), "Haz_AmberGlow")
    return [base.build(mats), head.build(mats, pivot=pivot)]


# ====================================================================== destructible barricade
def barricade(mats):
    rnd = random.Random(11)
    H = 1.6
    half_w = lambda z: 0.45 - 0.2 * (z / H) ** 1.2  # noqa: E731  sloped jersey profile
    cracks = [(-0.72, 1.3), (0.78, 4.1)]
    jag = lambda c, z: c[0] + 0.12 * math.sin(z * 6.5 + c[1]) + 0.05 * math.sin(z * 17 + c[1] * 2)  # noqa: E731
    gap = 0.03
    chip = {}

    def chunk(name, xl, xr):
        p = Part(name)
        levels = 20
        nx = 26
        rings = []
        for j in range(levels + 1):
            z = H * j / levels
            x0 = xl(z)
            x1 = xr(z)
            w = half_w(z)
            front, back = [], []
            for i in range(nx + 1):
                x = x0 + (x1 - x0) * i / nx
                key = (name, i, j)
                dent = chip.setdefault(key, rnd.uniform(0, 0.018) if 0 < i < nx and 0 < j < levels else 0.0)
                zz = z
                if j == levels:
                    zz = z - (0.06 * abs(math.sin(x * 5.3)) if 0 < i < nx else 0.0)
                front.append(V(x, -w + dent, zz))
                back.append(V(x, w - dent * 0.7, zz))
            rings.append(front + list(reversed(back)))
        p.loft(rings, "Haz_Concrete")
        cx = (xl(0) + xr(0)) / 2
        width = xr(0) - xl(0)
        # steel: skid, top cap channel, rail posts and rail, front/back straps
        p.box((width - 0.04, 0.9, 0.08), T(V(cx, 0, 0.04)), "Haz_Steel", bevel=0.015, segs=2)
        tw = xr(H) - xl(H)
        p.box((tw * 0.92, 0.56, 0.08), T(V(cx, 0, H + 0.0)), "Haz_Steel", bevel=0.015, segs=2)
        for i in range(2):
            px = cx + (i - 0.5) * tw * 0.6
            p.box((0.06, 0.06, 0.12), T(V(px, 0, H + 0.1)), "Haz_Steel", bevel=0.01, segs=1)
        p.box((tw * 0.88, 0.1, 0.07), T(V(cx, 0, H + 0.165)), "Haz_Steel", bevel=0.015, segs=2)
        for i in range(2):
            px = cx + (i - 0.5) * width * 0.55
            for sy in (-1, 1):
                zz = 0.85
                w = half_w(zz) + 0.004
                slope = math.atan2(0.2 * 1.2, H)  # approximate face slope
                M = T(V(px, sy * (w + 0.012), zz)) @ Matrix.Rotation(sy * slope, 4, "X")
                p.box((0.14, 0.03, 1.0), M, "Haz_Steel", bevel=0.008, segs=1)
                for zb in (0.45, 0.85, 1.25):
                    p.cyl(0.022, 0.022, 0.02, 10, look(V(px, sy * (half_w(zb) + 0.03), zb), V(0, sy, 0)), "Haz_Steel")
        return p, cx

    a, b = cracks
    parts = [
        # names follow the model's own left/right (left = Blender +X = Unity -X), like the boss legs
        chunk("Chunk_R", lambda z: -2.0, lambda z: jag(a, z) - gap),
        chunk("Chunk_M", lambda z: jag(a, z) + gap, lambda z: jag(b, z) - gap),
        chunk("Chunk_L", lambda z: jag(b, z) + gap, lambda z: 2.0),
    ]
    # rebar bridging the cracks (belongs to the left side of each crack)
    for (p, cx), c in ((parts[0], a), (parts[1], b)):
        for z, y in ((0.35, -0.15), (0.8, 0.12), (1.25, -0.05)):
            x = jag(c, z)
            path = [V(x - 0.18, y, z), V(x - 0.02, y, z + 0.01), V(x + 0.06, y - 0.06, z + 0.06), V(x + 0.1, y - 0.1, z + 0.14)]
            p.tube(path, [0.014] * 4, 6, "Haz_Steel")
    # weak points: glowing seam filling each crack + branching fracture veins on both faces
    weak = Part("WeakPoints")
    for c in cracks:
        rings = []
        for j in range(13):
            z = H * j / 12
            x = jag(c, z)
            w = half_w(z) - 0.03
            rings.append([V(x - gap, -w, z), V(x + gap, -w, z), V(x + gap, w, z), V(x - gap, w, z)])
        weak.loft(rings, "Haz_AmberGlow")
        for sy in (-1, 1):
            for k in range(3):
                z = rnd.uniform(0.3, 1.3)
                x = jag(c, z)
                dirx = rnd.choice((-1, 1))
                for step in range(4):
                    nx = x + dirx * rnd.uniform(0.08, 0.16)
                    nz = min(max(z + rnd.uniform(-0.12, 0.12), 0.08), H - 0.08)
                    mid = V((x + nx) / 2, 0, (z + nz) / 2)
                    w = half_w(mid.z)
                    ln = math.hypot(nx - x, nz - z)
                    ang = math.atan2(nz - z, nx - x)
                    M = T(V(mid.x, sy * (w - 0.004), mid.z)) @ Matrix.Rotation(-ang, 4, "Y")
                    weak.box((ln + 0.02, 0.02, 0.018 - step * 0.003), M, "Haz_AmberGlow")
                    x, z = nx, nz
    objs = [p.build(mats, pivot=V(cx, 0, 0)) for p, cx in parts]
    objs.append(weak.build(mats))
    return objs


# ====================================================================== sliding barrier
def sliding_barrier(mats):
    rail = Part("Rail")
    rail.box((4.0, 0.8, 0.12), T(V(0, 0, 0.06)), "Haz_Steel", bevel=0.02, segs=2)
    for sy in (-1, 1):
        rail.box((3.7, 0.06, 0.06), T(V(0, sy * 0.12, 0.15)), "Haz_Steel", bevel=0.01, segs=1)
        rail.box((3.6, 0.12, 0.015), T(V(0, sy * 0.33, 0.125)), "Haz_Chevron")
        for i in range(9):
            rail.cyl(0.02, 0.02, 0.02, 6, T(V(-1.6 + i * 0.4, sy * 0.22, 0.13)), "Haz_Steel")
    for sx in (-1, 1):  # end stops with rubber bumpers
        rail.box((0.14, 0.8, 0.32), T(V(sx * 1.93, 0, 0.28)), "Haz_Steel", bevel=0.025, segs=2)
        rail.box((0.14, 0.8, 0.07), T(V(sx * 1.93, 0, 0.38)), "Haz_Chevron")
        for sy in (-1, 1):
            rail.cyl(0.07, 0.07, 0.08, 14, look(V(sx * 1.83, sy * 0.2, 0.28), V(-sx, 0, 0)), "Haz_Rubber", bevel=0.015)
    pv = V(0, 0, 0.18)
    gate = Part("Gate")
    gate.box((3.56, 0.36, 1.72), T(V(0, 0, 1.12)), "Haz_Steel", bevel=0.03, segs=4)
    for sy in (-1, 1):  # rivet grid on both faces
        for i in range(15):
            for z in (0.62, 0.9, 1.22, 1.5):
                gate.cyl(0.018, 0.018, 0.02, 8, look(V(-1.65 + i * 0.236, sy * 0.185, z), V(0, sy, 0)), "Haz_Steel")
    for sy in (-1, 1):
        for i in range(7):  # vertical ribs
            gate.box((0.1, 0.05, 0.9), T(V(-1.5 + i * 0.5, sy * 0.2, 1.06)), "Haz_Steel", bevel=0.012, segs=1)
        gate.box((3.5, 0.02, 0.28), T(V(0, sy * 0.19, 1.72)), "Haz_Chevron", bevel=0.004, segs=1)
        gate.box((3.5, 0.02, 0.2), T(V(0, sy * 0.19, 0.46)), "Haz_Chevron", bevel=0.004, segs=1)
    gate.box((3.6, 0.5, 0.12), T(V(0, 0, 2.04)), "Haz_Steel", bevel=0.025, segs=2)
    # crusher teeth on the leading edge
    gate.box((0.08, 0.4, 1.66), T(V(1.79, 0, 1.12)), "Haz_Steel", bevel=0.015, segs=1)
    for i in range(6):
        for sy in (-0.1, 0.1):
            gate.cone(0.06, 0.15, 12, look(V(1.82, sy, 0.45 + i * 0.26), X), "Haz_Steel")
    # hydraulic rams on the back face
    for z in (0.75, 1.35):
        gate.cyl(0.07, 0.07, 1.3, 24, look(V(-0.6, 0.3, z), X), "Haz_Steel", bevel=0.012, bsegs=2)
        gate.cyl(0.035, 0.035, 0.9, 16, look(V(0.45, 0.3, z), X), "Haz_Steel")
        for x in (-1.25, 0.92):
            gate.box((0.12, 0.12, 0.16), T(V(x, 0.24, z)), "Haz_Steel", bevel=0.015, segs=1)
        hose = bezier(V(-1.2, 0.33, z + 0.05), V(-1.4, 0.36, z + 0.3), V(-1.5, 0.34, 1.8), V(-1.55, 0.28, 1.97), 10)
        gate.tube(hose, [0.025] * 10, 12, "Haz_Rubber")
    # rail rollers and warning beacons
    for x in (-1.5, -0.5, 0.5, 1.5):
        for sy in (-0.12, 0.12):
            gate.cyl(0.05, 0.05, 0.05, 20, look(V(x, sy, 0.23), Y), "Haz_Rubber", bevel=0.01, bsegs=2)
    for sx in (-1, 1):
        gate.cyl(0.05, 0.05, 0.04, 16, look(V(sx * 1.65, -0.26, 2.04), -Y), "Haz_AmberGlow")
    return [rail.build(mats), gate.build(mats, pivot=pv)]


def main():
    for name, fn in (("ENV_LaserEmitter_1x2", laser_emitter), ("ENV_DestructibleBarricade_4x2", barricade),
                     ("ENV_SlidingBarrier_4x2", sliding_barrier)):
        mats = reset()
        objs = fn(mats)
        print("==", name)
        pg.report(objs)
        pg.export(objs, os.path.join(SRC, name + ".blend"), os.path.join(OUT, name + ".fbx"))
    print("HAZARDS_OK")


main()
