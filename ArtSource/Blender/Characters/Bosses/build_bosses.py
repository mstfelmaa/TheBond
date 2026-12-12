"""TheBond - boss models (100% original procedural geometry, no third-party assets).

  CHR_Boss_SandWorm    armoured segmented cybernetic sand-worm, arched emergence pose
                       children: BodySegments, Head (-> Jaws nested under Head so the mandibles follow it)
  CHR_Boss_CyberSpider cyber-arachnid: Torso + six articulated legs Leg_L1..L3 / Leg_R1..R3
                       (1 = front, 3 = back; L = model's left = Unity -X)

blender -b --factory-startup --python build_bosses.py -- <repo_root>

Conventions: 1 unit = 1 m, root pivot on the ground centre, faces -Y in Blender (= +Z in Unity),
every child has zero rotation / unit scale and its pivot at its natural joint (Head at the neck,
Jaws at the mouth, legs at the hip, Torso at the body centre). Material slot names are remapped in Unity
to the textured URP Lit materials in Assets/Models/Characters/Bosses/Materials.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import procgeo as pg  # noqa: E402
from procgeo import Part, Spine, X, Y, Z, basis, bezier, look, ring  # noqa: E402

REPO = sys.argv[sys.argv.index("--") + 1]
SRC = os.path.join(REPO, "ArtSource", "Blender", "Characters", "Bosses")
OUT = os.path.join(REPO, "Assets", "Models", "Characters", "Bosses")
V = lambda *a: Vector(a)  # noqa: E731
R = math.radians

PALETTE = {  # name: (rgb, metallic, roughness, emission)
    "Boss_Carapace": ((0.075, 0.078, 0.085), 0.9, 0.38, 0.0),
    "Boss_MechJoint": ((0.025, 0.026, 0.03), 0.6, 0.5, 0.0),
    "Boss_Fang": ((0.55, 0.52, 0.48), 1.0, 0.25, 0.0),
    "Boss_Debris": ((0.16, 0.15, 0.14), 0.0, 0.85, 0.0),
    "Boss_CoreAmber": ((1.0, 0.45, 0.08), 0.0, 0.3, 6.0),
    "Boss_OpticCrimson": ((1.0, 0.06, 0.04), 0.0, 0.2, 6.0),
}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    return pg.make_materials(PALETTE)


def recenter(objs, lo, hi):
    """Put the ground-plane centre of the footprint on the root pivot (X stays symmetric)."""
    off = Vector((0, -(lo.y + hi.y) / 2, 0))
    for o in objs:
        if o.location.length < 1e-6:
            o.data.transform(Matrix.Translation(off))
        else:
            o.location = o.location + off


def rescale(objs, f):
    for o in objs:
        o.data.transform(Matrix.Scale(f, 4))
        o.location = o.location * f


# ====================================================================== sand-worm
def build_worm(mats):
    sp = Spine(bezier(V(0, 1.4, 0), V(0, 1.25, 2.0), V(0, 0.1, 2.75), V(0, -0.85, 1.95), 300))
    L = sp.length
    body = Part("BodySegments")
    rad = lambda s: 0.55 - 0.11 * (s / L)  # noqa: E731
    nseg = 9
    seg = L / nseg
    for k in range(nseg):
        s0, s1 = k * seg + 0.035, (k + 1) * seg - 0.075
        st = [s0 + (s1 - s0) * i / 5 for i in range(6)]
        fr = [sp.at(s) for s in st]
        frames = [(p, s, u) for p, t, s, u in fr]
        r = [rad(s) for s in st]
        # inner barrel (exposed between plates)
        body.loft([ring(p, s, u, rr * 0.9, rr * 0.9, 14, belly=0.82) for (p, s, u), rr in zip(frames, r)], "Boss_MechJoint")
        # dorsal carapace plate, flared at the tail-side edge so plates overlap like scales
        body.shell(frames, [rr * (1.05 + 0.09 * (1 - i / 5)) for i, rr in enumerate(r)], R(-25), R(205), 0.07, 16,
                   "Boss_Carapace")
        # ventral plate
        body.shell(frames, [rr * 0.95 for rr in r], R(222), R(318), 0.05, 7, "Boss_Carapace")
        # glowing amber core vents in the side gaps
        for a0, a1 in ((207, 219), (321, 333)):
            body.shell(frames[1:5], [rr * 0.93 for rr in r[1:5]], R(a0), R(a1), 0.03, 4, "Boss_CoreAmber")
        # dorsal core vent housing + slit
        p, t, s, u = fr[2]
        top = p + u * (r[2] * 1.11)
        M = basis(s, t, u, top)
        body.box((0.34, 0.36, 0.1), M, "Boss_Carapace", bevel=0.025, segs=2)
        for dx in (-0.07, 0.07):
            body.box((0.05, 0.28, 0.06), M @ Matrix.Translation((dx, 0, 0.05)), "Boss_CoreAmber", bevel=0.01, segs=1)
        # dorsal spike, raked towards the tail
        p, t, s, u = fr[4]
        base = p + u * (r[4] * 1.07)
        body.cone(0.07, 0.3 - 0.1 * k / nseg, 10, look(base, (u - t * 0.7)), "Boss_Fang")
    # ribbed joints between segments
    for k in range(nseg - 1):
        sa, sb = (k + 1) * seg - 0.09, (k + 1) * seg + 0.05
        rings = []
        for i in range(6):
            s_ = sa + (sb - sa) * i / 5
            p, t, s, u = sp.at(s_)
            rr = rad(s_) * (0.86 if i % 2 else 0.8)
            rings.append(ring(p, s, u, rr, rr, 14, belly=0.85))
        body.loft(rings, "Boss_MechJoint")
    # neck joint (body -> head)
    rings = []
    for i in range(5):
        s_ = L - 0.075 + 0.075 * i / 4
        p, t, s, u = sp.at(s_)
        rings.append(ring(p, s, u, rad(L) * (0.84 if i % 2 else 0.78), rad(L) * (0.84 if i % 2 else 0.78), 18))
    body.loft(rings, "Boss_MechJoint")
    # burrow collar: broken floor slabs + rubble around the emergence point
    rnd = random.Random(7)
    root_p = sp.at(0.0)[0]
    for i in range(13):
        a = 2 * math.pi * i / 13 + rnd.uniform(-0.15, 0.15)
        d = Vector((math.cos(a), math.sin(a), 0))
        dist = rnd.uniform(0.68, 0.84)
        tilt = R(rnd.uniform(18, 38))
        c = root_p + d * dist + Z * rnd.uniform(0.06, 0.12)
        side = Z.cross(d).normalized()
        Mrot = basis(side, d, Z, c) @ Matrix.Rotation(tilt, 4, "X")
        body.box((rnd.uniform(0.34, 0.5), rnd.uniform(0.3, 0.42), rnd.uniform(0.07, 0.11)), Mrot, "Boss_Debris",
                 bevel=0.015, segs=1)
    for i in range(10):
        a = rnd.uniform(0, 2 * math.pi)
        c = root_p + Vector((math.cos(a), math.sin(a), 0)) * rnd.uniform(0.92, 1.06) + Z * 0.04
        Mr = Matrix.Translation(c) @ Matrix.Rotation(rnd.uniform(0, 3), 4, "Z") @ Matrix.Rotation(rnd.uniform(-0.4, 0.4), 4, "X")
        e = rnd.uniform(0.08, 0.16)
        body.box((e, e * 1.2, e * 0.7), Mr, "Boss_Debris", bevel=0.012, segs=1)

    # ------------------------------------------------------------------ head
    hp, ht, hs, hu = sp.at(L)
    head = Part("Head")
    prof = [(0.0, 0.47), (0.12, 0.51), (0.28, 0.53), (0.45, 0.51), (0.62, 0.47), (0.78, 0.42), (0.9, 0.38), (1.0, 0.35)]
    head.loft([ring(hp + ht * e, hs, hu, r * 1.08, r, 22, belly=0.72) for e, r in prof], "Boss_Carapace", cap1=False)
    # throat: front ring folds inward into a dark maw
    throat = [(1.0, 0.35), (0.92, 0.25), (0.78, 0.14), (0.6, 0.05)]
    head.loft([ring(hp + ht * e, hs, hu, r * 1.08, r, 22, belly=0.72) for e, r in throat], "Boss_MechJoint", cap0=False)
    pr = dict(prof)
    rint = lambda e: next(r0 + (r1 - r0) * (e - e0) / (e1 - e0)  # noqa: E731
                          for (e0, r0), (e1, r1) in zip(prof, prof[1:]) if e0 <= e <= e1)
    # neck collar
    head.shell([(hp + ht * e, hs, hu) for e in (-0.1, -0.03, 0.04)], [0.56, 0.58, 0.56], 0, 2 * math.pi * 0.999, 0.09, 26,
               "Boss_Carapace", rx_scale=1.06)
    head.shell([(hp + ht * e, hs, hu) for e in (0.05, 0.08)], [0.505, 0.505], 0, 2 * math.pi * 0.999, 0.03, 26,
               "Boss_CoreAmber", rx_scale=1.06)
    # crown plates
    for e0, e1 in ((0.04, 0.42), (0.32, 0.7), (0.6, 0.96)):
        es = [e0 + (e1 - e0) * i / 4 for i in range(5)]
        head.shell([(hp + ht * e, hs, hu) for e in es], [rint(e) * 1.05 + 0.04 + 0.03 * (1 - i / 4) for i, e in enumerate(es)],
                   R(22), R(158), 0.06, 12, "Boss_Carapace", rx_scale=1.08)
    # cheek plates
    for a0, a1 in ((-38, 14), (166, 218)):
        es = [0.12 + 0.7 * i / 4 for i in range(5)]
        head.shell([(hp + ht * e, hs, hu) for e in es], [rint(e) * 1.03 + 0.02 for e in es], R(a0), R(a1), 0.05, 8,
                   "Boss_Carapace", rx_scale=1.08)
    # dorsal crest ridge
    for i, e in enumerate((0.15, 0.35, 0.55, 0.75)):
        top = hp + ht * e + hu * (rint(e) * 1.05 + 0.08)
        head.cone(0.06, 0.24 - 0.04 * i, 10, look(top, hu - ht * 0.6), "Boss_Fang")
    # amber sensor slits (eyes) + core vents
    for side in (1, -1):
        for e, ang in ((0.62, 24), (0.72, 34), (0.82, 44)):
            a = R(ang if side > 0 else 180 - ang)
            r = rint(e)
            pos = hp + ht * e + hs * (math.cos(a) * r * 1.1) + hu * (math.sin(a) * r * 1.0)
            n = (hs * math.cos(a) * 1.08 + hu * math.sin(a)).normalized()
            sd = ht.cross(n).normalized()
            head.box((0.035, 0.12, 0.05), basis(sd, ht, n, pos), "Boss_CoreAmber", bevel=0.01, segs=1)
    # ring of teeth inside the maw
    mouth_c = hp + ht * 0.96
    for i in range(14):
        a = 2 * math.pi * i / 14
        rd = hs * math.cos(a) + hu * math.sin(a)
        b = mouth_c + rd * 0.3 * (1.08 if abs(math.cos(a)) > 0.5 else 1.0) - ht * 0.05
        head.cone(0.035, 0.17, 8, look(b, -rd + ht * 0.45), "Boss_Fang")

    # ------------------------------------------------------------------ jaws (4 mandibles)
    jaws = Part("Jaws")
    jaw_pivot = hp + ht * 0.95
    for ang in (45, 135, 225, 315):
        a = R(ang)
        rd = (hs * math.cos(a) * 1.08 + hu * math.sin(a)).normalized()
        h = jaw_pivot + rd * 0.36
        path = bezier(h, h + rd * 0.24 + ht * 0.22, h + rd * 0.16 + ht * 0.58, h - rd * 0.14 + ht * 0.76, 12)
        radii = [0.095 - 0.06 * (i / 11) ** 1.3 for i in range(12)]
        jaws.tube(path, radii, 8, "Boss_Carapace", rx_scale=0.55, up_hint=rd)
        axis = ht.cross(rd).normalized()
        jaws.cyl(0.075, 0.075, 0.2, 14, look(h, axis), "Boss_MechJoint", bevel=0.012)
        tip_dir = (path[-1] - path[-2]).normalized()
        jaws.cone(0.035, 0.15, 8, look(path[-1] - tip_dir * 0.02, tip_dir), "Boss_Fang")
        for j in (4, 6, 8):
            jaws.cone(0.025, 0.08, 6, look(path[j] - rd * radii[j] * 0.6, -rd + ht * 0.2), "Boss_Fang")
        # amber hinge glow
        jaws.cyl(0.05, 0.05, 0.215, 12, look(h, axis), "Boss_CoreAmber")

    ob_body = body.build(mats, clamp_ground=True)
    ob_head = head.build(mats, pivot=hp.copy())
    ob_jaws = jaws.build(mats, pivot=jaw_pivot.copy())
    return [ob_body, ob_head, ob_jaws], (ob_head, ob_jaws)


# ====================================================================== cyber-spider
def seg_frames(a, b, n):
    t = (b - a).normalized()
    s = t.cross(Z).normalized()
    u = s.cross(t).normalized()
    return [(a.lerp(b, i / (n - 1)), s, u) for i in range(n)], t, s, u


def build_leg(name, hip, d):
    leg = Part(name)
    knee = hip + d * 0.4 + Z * 0.56
    ankle = hip + d * 0.72 + Z * -0.42
    foot = hip + d * 0.8 + Z * -hip.z
    # hip ball + coxa
    leg.sphere(0.12, 8, 5, Matrix.Translation(hip), "Boss_MechJoint")
    leg.cyl(0.1, 0.085, 0.16, 10, look(hip + d * 0.07, d), "Boss_MechJoint", bevel=0.01)
    # femur: core + dorsal armour
    a = hip + d * 0.12
    fr, t, s, u = seg_frames(a, knee, 6)
    rr = [0.1 - 0.025 * i / 5 for i in range(6)]
    leg.loft([ring(p, s_, u_, r * 0.75, r, 10) for (p, s_, u_), r in zip(fr, rr)], "Boss_MechJoint")
    leg.shell(fr, [r + 0.035 for r in rr], R(-15), R(195), 0.04, 9, "Boss_Carapace", rx_scale=0.82)
    leg.cone(0.035, 0.12, 8, look(fr[3][0] + u * 0.13, u - t * 0.5), "Boss_Fang")
    # hydraulic actuator under the femur
    pa = a - u * 0.1
    pb = knee - u * 0.12 - t * 0.12
    ln = (pb - pa).length
    dd = (pb - pa).normalized()
    leg.cyl(0.045, 0.045, ln * 0.55, 8, look(pa + dd * ln * 0.275, dd), "Boss_MechJoint", bevel=0.008)
    leg.cyl(0.022, 0.022, ln * 0.5, 6, look(pa + dd * ln * 0.72, dd), "Boss_Fang")
    # knee joint + crimson status light
    axis = d.cross(Z).normalized()
    leg.cyl(0.1, 0.1, 0.22, 12, look(knee, axis), "Boss_MechJoint", bevel=0.015)
    leg.cyl(0.06, 0.06, 0.235, 8, look(knee, axis), "Boss_Fang")
    leg.sphere(0.035, 8, 5, Matrix.Translation(knee + Z * 0.1 + d * 0.03), "Boss_OpticCrimson")
    # tibia
    fr, t, s, u = seg_frames(knee, ankle, 7)
    rr = [0.085 - 0.03 * i / 6 for i in range(7)]
    leg.loft([ring(p, s_, u_, r * 0.75, r, 10) for (p, s_, u_), r in zip(fr, rr)], "Boss_MechJoint")
    leg.shell(fr[:-1], [r + 0.03 for r in rr[:-1]], R(-20), R(200), 0.035, 9, "Boss_Carapace", rx_scale=0.8)
    for i in (2, 4):
        leg.cone(0.025, 0.08, 6, look(fr[i][0] + u * 0.1, u - t * 0.4), "Boss_Fang")
    # ankle + tarsus spike
    leg.sphere(0.06, 8, 5, Matrix.Translation(ankle), "Boss_MechJoint")
    path = [ankle.lerp(foot, i / 5) for i in range(6)]
    leg.tube(path, [0.05 - 0.04 * i / 5 for i in range(6)], 8, "Boss_Fang", rx_scale=0.85)
    leg.cyl(0.05, 0.02, 0.05, 10, look(foot + Z * 0.025, Z), "Boss_MechJoint")
    return leg


def build_spider(mats):
    torso = Part("Torso")
    center = V(0, -0.1, 0.95)
    # cephalothorax (front body), lofted along -Y
    ceph = [(0.0, 0.30, 0.22, 0.93), (0.1, 0.40, 0.28, 0.94), (0.25, 0.47, 0.32, 0.95), (0.45, 0.50, 0.33, 0.96),
            (0.65, 0.48, 0.31, 0.97), (0.8, 0.44, 0.28, 0.98), (0.92, 0.40, 0.25, 0.99), (1.0, 0.34, 0.2, 0.99)]
    cy = lambda e: 0.1 - 1.0 * e  # noqa: E731
    torso.loft([ring(V(0, cy(e), zc), X, Z, rx, rz, 18, belly=0.72) for e, rx, rz, zc in ceph], "Boss_Carapace")
    for e0, e1 in ((0.0, 0.45), (0.35, 0.76), (0.66, 0.97)):
        es = [e0 + (e1 - e0) * i / 4 for i in range(5)]
        rz = [next(b + (d - b) * (e - a) / (c - a) for (a, _, b, _), (c, _, d, _) in zip(ceph, ceph[1:]) if a <= e <= c)
              for e in es]
        zc = [next(b + (d - b) * (e - a) / (c - a) for (a, _, _, b), (c, _, _, d) in zip(ceph, ceph[1:]) if a <= e <= c)
              for e in es]
        torso.shell([(V(0, cy(e), z), X, Z) for e, z in zip(es, zc)], [r * 1.1 + 0.03 + 0.02 * (1 - i / 4) for i, r in enumerate(rz)],
                    R(12), R(168), 0.05, 14, "Boss_Carapace", rx_scale=1.5)
    # crimson optical cluster on a face mask
    torso.box((0.74, 0.1, 0.36), Matrix.Translation(V(0, -0.94, 1.03)), "Boss_MechJoint", bevel=0.03, segs=2)
    for x, z, r in ((0.11, 1.0, 0.085), (0.27, 0.97, 0.06), (0.06, 1.14, 0.045), (0.19, 1.12, 0.04)):
        for sx in (1, -1):
            c = V(sx * x, -0.99, z)
            torso.cyl(r * 1.35, r * 1.25, 0.08, 12, look(c, -Y), "Boss_MechJoint", bevel=0.008)
            torso.sphere(r, 12, 7, Matrix.Translation(c - Y * 0.035) @ Matrix.Scale(1, 4), "Boss_OpticCrimson",
                         scale=(1, 0.55, 1))
    # chelicerae fangs
    for sx in (1, -1):
        torso.box((0.12, 0.12, 0.14), Matrix.Translation(V(sx * 0.13, -0.93, 0.8)), "Boss_MechJoint", bevel=0.02, segs=2)
        path = bezier(V(sx * 0.13, -0.96, 0.78), V(sx * 0.13, -1.06, 0.7), V(sx * 0.1, -1.1, 0.58), V(sx * 0.06, -1.04, 0.5), 9)
        torso.tube(path, [0.06 - 0.05 * i / 8 for i in range(9)], 10, "Boss_Fang", rx_scale=0.7)
    # hip hub
    torso.box((0.86, 0.78, 0.18), Matrix.Translation(V(0, -0.36, 0.82)), "Boss_MechJoint", bevel=0.05, segs=3)
    # pedicel (waist)
    for i, (y, r) in enumerate(((0.12, 0.2), (0.2, 0.23), (0.28, 0.2))):
        torso.cyl(r, r, 0.08, 14, look(V(0, y, 0.98), Y), "Boss_MechJoint", bevel=0.01)
    torso.cyl(0.16, 0.16, 0.3, 14, look(V(0, 0.2, 0.98), Y), "Boss_Fang")
    # abdomen
    ab = [(0.0, 0.25, 0.2), (0.1, 0.42, 0.34), (0.25, 0.55, 0.44), (0.42, 0.61, 0.48), (0.6, 0.6, 0.47),
          (0.75, 0.53, 0.41), (0.88, 0.4, 0.31), (1.0, 0.2, 0.15)]
    ay = lambda e: 0.3 + 1.0 * e  # noqa: E731
    az = lambda e: 0.99 + 0.03 * e  # noqa: E731
    torso.loft([ring(V(0, ay(e), az(e)), X, Z, rx, rz, 16, belly=0.85) for e, rx, rz in ab], "Boss_MechJoint")
    rzf = lambda e: next(b + (d - b) * (e - a) / (c - a) for (a, _, b), (c, _, d) in zip(ab, ab[1:]) if a <= e <= c)  # noqa: E731
    rxf = lambda e: next(b + (d - b) * (e - a) / (c - a) for (a, b, _), (c, d, _) in zip(ab, ab[1:]) if a <= e <= c)  # noqa: E731
    bands = ((0.04, 0.24), (0.2, 0.42), (0.38, 0.6), (0.56, 0.78), (0.74, 0.94))
    for e0, e1 in bands:
        es = [e0 + (e1 - e0) * i / 4 for i in range(5)]
        torso.shell([(V(0, ay(e), az(e)), X, Z) for e in es], [rzf(e) * 1.06 + 0.02 + 0.03 * (i / 4) for i, e in enumerate(es)],
                    R(-32), R(212), 0.05, 18, "Boss_Carapace", rx_scale=1.25)
    for e0, e1 in bands[1:]:  # crimson vents glowing between bands
        es = [e0 - 0.035 + 0.03 * i for i in range(3)]
        torso.shell([(V(0, ay(e), az(e)), X, Z) for e in es], [rzf(e) * 1.02 + 0.015 for e in es], R(55), R(125), 0.02, 6,
                    "Boss_OpticCrimson", rx_scale=1.25)
    for sx in (1, -1):  # lateral amber cores
        for e in (0.32, 0.5, 0.68):
            c = V(sx * rxf(e) * 1.02, ay(e), az(e) - 0.08)
            torso.sphere(0.05, 10, 6, Matrix.Translation(c), "Boss_OpticCrimson", scale=(0.5, 1.4, 1))
    # dorsal spines on the abdomen
    for e in (0.3, 0.48, 0.66):
        top = V(0, ay(e), az(e) + rzf(e) * 1.06 + 0.035)
        torso.cone(0.05, 0.11, 8, look(top, V(0, 0.7, 1)), "Boss_Fang")
    # rear spinneret turret
    torso.cyl(0.14, 0.11, 0.18, 14, look(V(0, 1.32, 1.02), Y), "Boss_MechJoint", bevel=0.015)
    for i in range(3):
        a = 2 * math.pi * i / 3 + 0.5
        torso.cyl(0.032, 0.032, 0.14, 10, look(V(0.06 * math.cos(a), 1.44, 1.02 + 0.06 * math.sin(a)), Y), "Boss_Fang")
    torso.sphere(0.07, 10, 6, Matrix.Translation(V(0, 1.41, 1.02)), "Boss_OpticCrimson", scale=(1, 0.6, 1))

    objs = [torso.build(mats, pivot=center)]
    hips = ((-0.62, -42), (-0.36, -6), (-0.1, 32))
    for side, sx in (("L", 1), ("R", -1)):
        for i, (yh, yaw) in enumerate(hips):
            a = R(yaw)
            d = Vector((sx * math.cos(a), math.sin(a), 0)).normalized()
            hip = V(sx * 0.44, yh, 0.84)
            objs.append(build_leg("Leg_%s%d" % (side, i + 1), hip, d).build(mats, pivot=hip, clamp_ground=True))
    return objs


def main():
    mats = reset()
    objs, (head, jaws) = build_worm(mats)
    total, lo, hi = pg.report(objs)
    f = 4.5 / (hi.y - lo.y)
    rescale(objs, f)
    total, lo, hi = pg.report(objs)
    recenter(objs, lo, hi)
    pg.parent_keep(jaws, head)
    total, lo, hi = pg.report(objs)
    print("WORM scale %.3f" % f)
    pg.export(objs, os.path.join(SRC, "CHR_Boss_SandWorm.blend"), os.path.join(OUT, "CHR_Boss_SandWorm.fbx"))

    mats = reset()
    objs = build_spider(mats)
    total, lo, hi = pg.report(objs)
    recenter(objs, lo, hi)
    total, lo, hi = pg.report(objs)
    pg.export(objs, os.path.join(SRC, "CHR_Boss_CyberSpider.blend"), os.path.join(OUT, "CHR_Boss_CyberSpider.fbx"))
    print("BOSSES_OK")


main()
