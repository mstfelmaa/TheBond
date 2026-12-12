"""TheBond - procedural PBR maps for the arena hazard props (original, numpy-generated).

blender -b --factory-startup --python gen_hazard_textures.py -- <repo_root>

Output: Assets/Models/Environment/Hazards/Textures/  (model UVs are metres; 1 tile = 1 m)
  T_Haz_Concrete_BaseColor / _Normal / _MetalSmooth  2048  pitted, stained reinforced concrete
  T_Haz_Steel_BaseColor / _Normal / _MetalSmooth     1024  painted gunmetal plate with chipped, brushed edges
  T_Haz_Chevron_BaseColor / _Normal / _MetalSmooth   1024  worn amber/black 45-degree warning stripes (0.25 m pitch)
MetalSmooth = URP packing: R metallic, A smoothness. Uses ArtSource/Blender/Characters/Bosses/proctex.py.
"""
import os
import sys

import numpy as np

REPO = sys.argv[sys.argv.index("--") + 1]
sys.path.insert(0, os.path.join(REPO, "ArtSource", "Blender", "Characters", "Bosses"))
import proctex as pt  # noqa: E402

OUT = os.path.join(REPO, "Assets", "Models", "Environment", "Hazards", "Textures")
os.makedirs(OUT, exist_ok=True)
P = lambda n: os.path.join(OUT, n + ".png")  # noqa: E731


def concrete(n=2048):
    big = pt.fbm(n, 3, 6, 51)
    mid = pt.fbm(n, 24, 4, 52)
    fine = pt.fbm(n, 256, 2, 53)
    pores = np.clip((pt.fbm(n, 512, 1, 54) - 0.82) * 10, 0, 1)
    stain = np.clip((pt.fbm(n, 4, 5, 55) - 0.55) * 2.5, 0, 1)
    drip = np.clip((pt.streaks(n, 64, 3, 56) - 0.7) * 3, 0, 1) * stain
    h = 0.5 + 0.12 * mid + 0.05 * fine - 0.35 * pores
    tone = 0.85 + 0.3 * big + 0.08 * (fine - 0.5)
    base = np.array([0.19, 0.185, 0.17])[None, None] * tone[..., None]
    base = base * (1 - 0.45 * np.maximum(stain, drip)[..., None]) * (1 - 0.5 * pores[..., None])
    smooth = np.clip(0.12 + 0.08 * stain - 0.08 * pores, 0, 1)
    pt.save(P("T_Haz_Concrete_BaseColor"), pt.srgb(base))
    pt.save(P("T_Haz_Concrete_Normal"), pt.normal_from_height(h, 6.0))
    z = np.zeros((n, n))
    pt.save(P("T_Haz_Concrete_MetalSmooth"), np.stack([z, z, z], -1), smooth)


def chipped_paint(n, seed):
    chips = np.clip((pt.fbm(n, 10, 6, seed) - 0.66) * 7, 0, 1)
    brushed = pt.streaks(n, 768, 6, seed + 1)
    return chips, brushed


def steel(n=1024):
    chips, brushed = chipped_paint(n, 61)
    var = pt.fbm(n, 6, 4, 63)
    h = 0.5 - 0.12 * chips + 0.02 * brushed + 0.03 * pt.fbm(n, 48, 3, 64)
    paint = np.array([0.052, 0.056, 0.062])[None, None] * (0.8 + 0.4 * var)[..., None]
    bare = np.array([0.42, 0.42, 0.41])[None, None] * (0.8 + 0.3 * brushed)[..., None]
    base = paint * (1 - chips[..., None]) + bare * chips[..., None]
    metal = 0.35 + 0.65 * chips
    smooth = np.clip(0.42 + 0.25 * chips + 0.08 * (brushed - 0.5), 0, 1)
    pt.save(P("T_Haz_Steel_BaseColor"), pt.srgb(base))
    pt.save(P("T_Haz_Steel_Normal"), pt.normal_from_height(h, 4.0))
    pt.save(P("T_Haz_Steel_MetalSmooth"), np.stack([metal, metal, metal], -1), smooth)


def chevron(n=1024):
    y, x = np.mgrid[0:n, 0:n].astype(float)
    s = ((x + y) / n * 4) % 1.0  # 4 stripe pairs per metre, wraps seamlessly
    edge = np.clip(np.minimum(np.abs(s - 0.5), np.minimum(s, 1 - s)) * n / 4 / 2.0, 0, 1)  # soft AA edge
    yellow = (s < 0.5).astype(float)
    chips, brushed = chipped_paint(n, 71)
    chips = np.clip((chips - 0.35) * 1.5, 0, 1) * 0.85  # smaller, duller scuffs on the paint
    grime = np.clip((pt.fbm(n, 5, 5, 73) - 0.5) * 2, 0, 1)
    amber = np.array([0.78, 0.36, 0.012])[None, None]
    black = np.array([0.012, 0.012, 0.014])[None, None]
    paint = amber * yellow[..., None] + black * (1 - yellow[..., None])
    paint = paint * (0.85 + 0.15 * edge[..., None]) * (1 - 0.45 * grime[..., None])
    bare = np.array([0.4, 0.4, 0.39])[None, None] * (0.8 + 0.3 * brushed)[..., None]
    base = paint * (1 - chips[..., None]) + bare * chips[..., None]
    h = 0.5 - 0.15 * chips + 0.02 * brushed
    metal = 0.1 + 0.9 * chips
    smooth = np.clip(0.5 - 0.2 * grime + 0.2 * chips, 0, 1)
    pt.save(P("T_Haz_Chevron_BaseColor"), pt.srgb(base))
    pt.save(P("T_Haz_Chevron_Normal"), pt.normal_from_height(h, 4.0))
    pt.save(P("T_Haz_Chevron_MetalSmooth"), np.stack([metal, metal, metal], -1), smooth)


concrete()
steel()
chevron()
print("HAZ_TEX_OK")
