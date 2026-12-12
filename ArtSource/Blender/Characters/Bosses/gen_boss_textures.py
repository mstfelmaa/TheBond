"""TheBond - procedural PBR maps for the bosses and the Dark Mirror replica materials (original, numpy-generated).

blender -b --factory-startup --python gen_boss_textures.py -- <repo_root>

Output: Assets/Models/Characters/Bosses/Textures/
  T_Boss_Carapace_BaseColor / _Normal / _MetalSmooth   2048  armour panels, 1 tile = 1 m (model UVs are metres)
  T_Boss_Mech_Normal                                   1024  ribbed joint / cable sheathing, 1 tile = 0.5 m
  T_Boss_Replica_Coat_BaseColor / _Normal / _MetalSmooth 2048 obsidian twill with crimson tracer threads
                                                        (tiled 4x4 on CHR_Anim_Operative's metre UVs, like its coat)
  T_Boss_Replica_Gear_BaseColor / _Normal              1024  graphite carbon weave
MetalSmooth = URP packing: R metallic, A smoothness.
"""
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import proctex as pt  # noqa: E402

REPO = sys.argv[sys.argv.index("--") + 1]
OUT = os.path.join(REPO, "Assets", "Models", "Characters", "Bosses", "Textures")
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + ".png")  # noqa: E731


def carapace(n=2048):
    rng = np.random.default_rng(3)
    y, x = np.mgrid[0:n, 0:n].astype(float)
    rows = 4
    rh = n // rows
    row = (y // rh).astype(int)
    dy = np.minimum(y % rh, rh - (y % rh))
    # 3 panels per row, staggered seams
    offs = rng.integers(0, n, rows)
    period = n / 3
    xs = (x + offs[row]) % period
    dx = np.minimum(xs, period - xs)
    d = np.minimum(dx, dy)
    groove = np.clip(1 - d / 5.0, 0, 1)
    rim = np.clip(1 - np.abs(d - 9) / 6.0, 0, 1)  # bevelled lip beside each seam
    # rivets along the horizontal seams
    rv = np.zeros((n, n))
    pitch = n / 24
    rx = (x % pitch) - pitch / 2
    for sgn in (1, -1):
        ry = (y % rh) - (16 if sgn > 0 else rh - 16)
        r = np.sqrt(rx * rx + ry * ry)
        rv = np.maximum(rv, np.clip(1 - r / 5.5, 0, 1))
    big = pt.fbm(n, 4, 6, 11)
    fine = pt.fbm(n, 64, 4, 12)
    scratch = np.clip((pt.streaks(n, 512, 8, 13) - 0.78) * 8, 0, 1) * np.clip((pt.fbm(n, 8, 3, 14) - 0.5) * 4, 0, 1)
    h = 0.5 + 0.04 * big + 0.015 * fine - 0.45 * groove + 0.1 * rim + 0.25 * rv - 0.04 * scratch
    nrm = pt.normal_from_height(pt.blur(h, 1), 9.0)
    wear = np.clip(rim * 1.4 * (pt.fbm(n, 16, 4, 15) - 0.35) * 2.5, 0, 1)
    wear = np.maximum(wear, scratch * 0.8)
    sand = np.clip(groove * 1.2 + np.clip((pt.fbm(n, 6, 5, 16) - 0.62) * 3, 0, 1) * 0.6, 0, 1)
    base = np.array([0.045, 0.047, 0.052])[None, None] * (0.75 + 0.5 * big)[..., None]
    base = base * (1 - wear[..., None]) + np.array([0.32, 0.3, 0.27])[None, None] * wear[..., None]
    base = base * (1 - sand[..., None] * 0.85) + np.array([0.26, 0.18, 0.09])[None, None] * (sand[..., None] * 0.85)
    metal = np.clip(0.92 - 0.75 * sand, 0, 1)
    smooth = np.clip(0.5 + 0.12 * (fine - 0.5) + 0.25 * wear - 0.4 * sand, 0, 1)
    pt.save(P("T_Boss_Carapace_BaseColor"), pt.srgb(base))
    pt.save(P("T_Boss_Carapace_Normal"), nrm)
    pt.save(P("T_Boss_Carapace_MetalSmooth"), np.stack([metal, metal, metal], -1), smooth)


def mech(n=1024):
    y, x = np.mgrid[0:n, 0:n].astype(float)
    rib = 0.5 + 0.5 * np.cos(2 * np.pi * y / 32)
    hexa = 0.5 + 0.5 * np.cos(2 * np.pi * x / 64) * np.cos(2 * np.pi * y / 64)
    h = 0.6 * rib ** 3 + 0.1 * hexa + 0.06 * pt.fbm(n, 16, 4, 21)
    pt.save(P("T_Boss_Mech_Normal"), pt.normal_from_height(h, 5.0))


def weave(n, threads, twill, seed):
    y, x = np.mgrid[0:n, 0:n].astype(float)
    tw = n / threads
    i = (x // tw).astype(int)
    j = (y // tw).astype(int)
    fu = (x % tw) / tw
    fv = (y % tw) / tw
    warp_up = ((i + j) % (2 * twill)) < twill
    prof_u = np.sin(np.pi * fu)  # warp runs along v, rounded across u
    prof_v = np.sin(np.pi * fv)
    h = np.where(warp_up, prof_u * (0.75 + 0.25 * prof_v), prof_v * (0.75 + 0.25 * prof_u))
    h = h + 0.08 * pt.fbm(n, 32, 3, seed)
    return h, warp_up, i


def replica_coat(n=2048):
    h, warp_up, i = weave(n, 128, 2, 31)
    tracer = (i % 32 == 0) & warp_up
    var = pt.fbm(n, 8, 4, 32)
    base = np.array([0.011, 0.011, 0.013])[None, None] * (0.8 + 0.4 * var)[..., None] * (0.8 + 0.35 * h)[..., None]
    base = np.where(tracer[..., None], np.array([0.30, 0.025, 0.012])[None, None] * (0.6 + 0.4 * h)[..., None], base)
    metal = np.where(tracer, 0.6, 0.12)
    smooth = np.clip(0.48 + 0.24 * h, 0, 1)
    pt.save(P("T_Boss_Replica_Coat_BaseColor"), pt.srgb(base))
    pt.save(P("T_Boss_Replica_Coat_Normal"), pt.normal_from_height(h, 2.2))
    pt.save(P("T_Boss_Replica_Coat_MetalSmooth"), np.stack([metal, metal, metal], -1), smooth)


def replica_gear(n=1024):
    h, warp_up, i = weave(n, 48, 2, 41)
    base = np.array([0.03, 0.031, 0.034])[None, None] * np.where(warp_up, 1.25, 0.8)[..., None] * (0.85 + 0.3 * h)[..., None]
    pt.save(P("T_Boss_Replica_Gear_BaseColor"), pt.srgb(base))
    pt.save(P("T_Boss_Replica_Gear_Normal"), pt.normal_from_height(h, 1.6))


carapace()
mech()
replica_coat()
replica_gear()
print("BOSS_TEX_OK")
