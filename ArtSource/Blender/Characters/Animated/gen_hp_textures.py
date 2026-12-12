"""High-poly pass: 2048 px PBR maps for the corporate operative and the fast digital enemy.

Everything is generated from seeded noise and simple math (original work, no external images).

blender -b --factory-startup --python gen_hp_textures.py -- <repo_root>

Writes (all 2048 x 2048, tileable):
  Assets/Models/Characters/Animated/Textures/
    T_Anim_Op_Coat_MetalSmooth.png     R = metallic 0, A = smoothness (satin, damp streaks)       (was 1024)
    T_Anim_Op_Knit_Normal.png          fine rib knit for the inner suit                         (was 1024)
    T_Anim_Op_Leather_Normal.png       pebbled leather grain + soft creases                     (was 1024)
    T_Anim_Op_Leather_MetalSmooth.png  A = smoothness 0.30-0.55, satin leather, worn creases     (new)
    T_Anim_Op_Platinum_Normal.png      fine brushed platinum with micro scratches               (new)
  Assets/Models/Characters/Textures/
    T_Chr_DigitalFast_Shell_Normal.png crisp hex micro-facets + engraved panel lines            (new)
"""
import os
import sys

import bpy
import numpy as np

repo = sys.argv[sys.argv.index("--") + 1]
ANIM_TEX = os.path.join(repo, "Assets", "Models", "Characters", "Animated", "Textures")
CHR_TEX = os.path.join(repo, "Assets", "Models", "Characters", "Textures")
rng = np.random.default_rng(4096)
N = 2048


def field(n, sx, sy=None):
    """Tileable smooth noise in [0, 1] (white noise low-pass filtered in Fourier space)."""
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


def coat_smooth():
    d = field(N, 90, 420)
    fine = field(N, 4)
    smooth = 0.46 + np.clip(d - 0.5, 0, 1) * 0.42 + (fine - 0.5) * 0.04
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Coat_MetalSmooth.png"), np.zeros((N, N, 3)), alpha=smooth, non_color=True)


def knit():
    y, x = np.mgrid[0:N, 0:N].astype(np.float64)
    p = 8.0
    rib = 0.5 + 0.5 * np.cos(2 * np.pi * x / p)
    loops = 0.5 + 0.5 * np.cos(2 * np.pi * (y + 0.5 * p * (np.floor(x / p) % 2)) / p)
    h = rib ** 0.7 * 0.75 + loops * 0.3 + field(N, 40) * 0.5 + field(N, 3) * 0.08
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Knit_Normal.png"), normal_from_height(h, 1.3), non_color=True)


def leather():
    pebble = field(N, 5)
    cell = np.abs(pebble - 0.5)
    pores = field(N, 1.6)
    crease = field(N, 30, 180)
    folds = np.abs(crease - 0.5) < 0.012
    h = (0.5 - cell) * 1.4 + pores * 0.15 + field(N, 90) * 2.0 - folds * 0.6
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Leather_Normal.png"), normal_from_height(h, 1.6), non_color=True)
    wear = field(N, 120)
    smooth = 0.36 + (0.5 - cell) * 0.12 + np.clip(wear - 0.6, 0, 1) * 0.35 - folds * 0.08
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Leather_MetalSmooth.png"), np.zeros((N, N, 3)), alpha=smooth, non_color=True)


def platinum():
    h = field(N, 400, 0.8) * 0.9 + field(N, 80, 0.6) * 0.4
    y, x = np.mgrid[0:N, 0:N].astype(np.float64)
    for _ in range(60):  # sparse fine scratches
        a = rng.uniform(0, np.pi)
        c = rng.uniform(0, N, 2)
        dist = np.abs((x - c[0]) * np.sin(a) - (y - c[1]) * np.cos(a))
        along = np.abs((x - c[0]) * np.cos(a) + (y - c[1]) * np.sin(a))
        h -= ((dist < 0.8) & (along < rng.uniform(40, 220))) * 0.25
    save(os.path.join(ANIM_TEX, "T_Anim_Op_Platinum_Normal.png"), normal_from_height(h, 1.2), non_color=True)


def digital_shell():
    """Hex micro-facets (each cell tilted like a cut crystal) + engraved panel lines."""
    y, x = np.mgrid[0:N, 0:N].astype(np.float64)
    s = N / 32.0  # 32 hex columns per tile (tile = 0.5 m -> ~16 mm cells)
    q = (x * 2.0 / 3.0) / s
    r = (-x / 3.0 + np.sqrt(3) / 3.0 * y) / s
    cx, cz = q, -q - r
    cy = r
    rx, ry, rz = np.round(cx), np.round(cy), np.round(cz)
    dx, dy, dz = np.abs(rx - cx), np.abs(ry - cy), np.abs(rz - cz)
    m1 = (dx > dy) & (dx > dz)
    m2 = (~m1) & (dy > dz)
    rx = np.where(m1, -ry - rz, rx)
    ry = np.where(m2, -rx - rz, ry)
    rx, ry = np.mod(rx, 32), ry
    cid = (rx * 7919 + ry * 104729).astype(np.int64)
    tilt_a = (np.sin(cid * 12.9898) * 43758.5453) % 1.0 * 2 * np.pi
    edge = np.maximum(np.maximum(dx, dy), dz)  # 0 centre -> 0.5 edge
    plane = np.cos(tilt_a) * (x / s) * 0.18 + np.sin(tilt_a) * (y / s) * 0.18
    plane -= np.round(plane)  # keep it bounded
    h = -np.clip(edge - 0.42, 0, 1) * 6.0 + plane * 0.0
    # panel grooves every 1/4 tile, both directions
    gx = np.abs(((x / (N / 4)) % 1.0) - 0.5) > 0.497
    gy = np.abs(((y / (N / 4)) % 1.0) - 0.5) > 0.497
    h -= (gx | gy) * 1.5
    nrm = normal_from_height(h, 2.0)
    # per-cell facet tilt baked into the normal directly (crisp, not blurred)
    tx = np.cos(tilt_a) * 0.10
    ty = np.sin(tilt_a) * 0.10
    nrm[..., 0] = np.clip(nrm[..., 0] + tx * 0.5, 0, 1)
    nrm[..., 1] = np.clip(nrm[..., 1] + ty * 0.5, 0, 1)
    save(os.path.join(CHR_TEX, "T_Chr_DigitalFast_Shell_Normal.png"), nrm, non_color=True)


os.makedirs(ANIM_TEX, exist_ok=True)
os.makedirs(CHR_TEX, exist_ok=True)
coat_smooth()
knit()
leather()
platinum()
digital_shell()
print("TEXTURES_OK")
