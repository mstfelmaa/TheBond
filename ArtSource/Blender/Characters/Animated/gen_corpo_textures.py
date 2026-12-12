"""Procedural, tileable PBR textures for the corporate operative and the SurrealCore partner.

Everything is generated from seeded noise (original work, no external images).

blender -b --factory-startup --python gen_corpo_textures.py -- <repo_root>

Writes:
  Assets/Models/Characters/Animated/Textures/
    T_Anim_Op_Coat_BaseColor.png      2048  warm pearl-ivory satin twill
    T_Anim_Op_Coat_Normal.png         2048  twill weave + soft rain-damp ripples (OpenGL / Y+)
    T_Anim_Op_Coat_MetalSmooth.png    1024  R = metallic (0), A = smoothness (satin, damp streaks)
    T_Anim_Op_Knit_Normal.png         1024  fine rib knit for the inner suit
    T_Anim_Op_Leather_Normal.png      1024  fine leather grain for boots, gloves and belt
  Assets/Models/Characters/Textures/
    T_Chr_BrushedMetal_Normal.png     1024  brushed metal (operative trim, partner crest and rings)
"""
import os
import sys

import bpy
import numpy as np

repo = sys.argv[sys.argv.index("--") + 1]
ANIM_TEX = os.path.join(repo, "Assets", "Models", "Characters", "Animated", "Textures")
CHR_TEX = os.path.join(repo, "Assets", "Models", "Characters", "Textures")
rng = np.random.default_rng(2049)


def field(n, sx, sy=None):
    """Tileable smooth noise in [0, 1]: white noise low-pass filtered in Fourier space.
    sx / sy are feature sizes in pixels along x / y (anisotropic when they differ)."""
    sy = sx if sy is None else sy
    w = rng.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None]
    fx = np.fft.fftfreq(n)[None, :]
    g = np.exp(-((fx * sx) ** 2 + (fy * sy) ** 2) * 2.0)
    f = np.real(np.fft.ifft2(np.fft.fft2(w) * g))
    f -= f.min()
    return f / max(f.max(), 1e-9)


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -dx, -dy, np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5], axis=-1)


def save(path, rgb, alpha=None, non_color=False):
    """rgb: (n, n, 3) floats in [0, 1], row 0 = bottom (Blender convention)."""
    n = rgb.shape[0]
    a = np.ones((n, n)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], axis=-1).astype(np.float32)
    img = bpy.data.images.new(os.path.basename(path), n, n, alpha=True, float_buffer=False)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("WROTE", path, n)


def coat():
    n = 2048
    y, x = np.mgrid[0:n, 0:n].astype(np.float64)
    p = 8.0  # thread pitch (tile = 0.25 m -> ~1 mm threads)
    warp = 0.5 + 0.5 * np.cos(2 * np.pi * x / p)
    weft = 0.5 + 0.5 * np.cos(2 * np.pi * y / p)
    sel = ((np.floor(x / p) + np.floor(y / p)) % 4) < 2  # 2/2 twill diagonal
    weave = np.where(sel, warp, weft)
    slub = field(n, 6, 60)  # thread thickness variation along the warp
    damp = field(n, 90, 420)  # long vertical rain-damp streaks
    ripple = field(n, 140)
    h = weave * (0.75 + 0.25 * slub) + ripple * 3.0
    nrm = normal_from_height(h, 1.6)
    base = np.array([0.905, 0.875, 0.815])  # pearl-ivory (sRGB)
    var = 1.0 + (weave - 0.5) * 0.035 + (slub - 0.5) * 0.03 - np.clip(damp - 0.55, 0, 1) * 0.12
    col = base[None, None, :] * var[..., None]
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Coat_BaseColor.png"), col)
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Coat_Normal.png"), nrm, non_color=True)
    m = 1024
    d2 = field(m, 45, 210)
    smooth = 0.46 + np.clip(d2 - 0.5, 0, 1) * 0.42  # satin, glossier where damp
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Coat_MetalSmooth.png"), np.zeros((m, m, 3)), alpha=smooth, non_color=True)


def knit():
    n = 1024
    y, x = np.mgrid[0:n, 0:n].astype(np.float64)
    rib = 0.5 + 0.5 * np.cos(2 * np.pi * x / 6.0)
    loops = 0.5 + 0.5 * np.cos(2 * np.pi * (y + 3.0 * (np.floor(x / 6.0) % 2)) / 6.0)
    h = rib * 0.7 + loops * 0.3 + field(n, 30) * 0.4
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Knit_Normal.png"), normal_from_height(h, 1.2), non_color=True)


def leather():
    n = 1024
    a = field(n, 3)
    b = field(n, 10)
    h = np.abs(a - 0.5) * 1.2 + b * 0.6 + field(n, 60) * 1.5
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Leather_Normal.png"), normal_from_height(h, 1.4), non_color=True)


def brushed():
    n = 1024
    h = field(n, 300, 0.7) * 0.9 + field(n, 60, 0.5) * 0.4
    save(os.path.join(CHR_TEX, "T_Chr_BrushedMetal_Normal.png"), normal_from_height(h, 1.1), non_color=True)


os.makedirs(ANIM_TEX, exist_ok=True)
os.makedirs(CHR_TEX, exist_ok=True)
coat()
knit()
leather()
brushed()
print("TEXTURES_OK")
