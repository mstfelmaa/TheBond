"""TheBond - tileable procedural texture helpers (numpy only, original code, no source images).

Arrays are (H, W) with row 0 = bottom (v = 0), matching Blender's pixel order, so a +v height slope gives
+green in the OpenGL-style normal maps Unity expects. Everything wraps, so every map tiles seamlessly.
"""
import os

import bpy
import numpy as np


def value_noise(n, freq, rng):
    g = rng.random((freq, freq))
    c = np.arange(n) * freq / n
    i0 = np.floor(c).astype(int)
    f = c - i0
    f = f * f * (3 - 2 * f)
    i1 = (i0 + 1) % freq
    a = g[i0][:, i0] * (1 - f)[None, :] + g[i0][:, i1] * f[None, :]
    b = g[i1][:, i0] * (1 - f)[None, :] + g[i1][:, i1] * f[None, :]
    return a * (1 - f)[:, None] + b * f[:, None]


def fbm(n, base, octaves, seed, gain=0.5):
    rng = np.random.default_rng(seed)
    out = np.zeros((n, n))
    amp, tot, fr = 1.0, 0.0, base
    for _ in range(octaves):
        if fr > n:
            break
        out += value_noise(n, fr, rng) * amp
        tot += amp
        amp *= gain
        fr *= 2
    return out / tot


def streaks(n, fx, fy, seed):
    """Anisotropic noise (long along v, thin along u) for brushed / scratched metal."""
    rng = np.random.default_rng(seed)
    g = rng.random((fy, fx))
    cx = np.arange(n) * fx / n
    cy = np.arange(n) * fy / n
    x0 = np.floor(cx).astype(int); fxr = cx - x0; x1 = (x0 + 1) % fx
    y0 = np.floor(cy).astype(int); fyr = cy - y0; y1 = (y0 + 1) % fy
    a = g[y0][:, x0] * (1 - fxr) + g[y0][:, x1] * fxr
    b = g[y1][:, x0] * (1 - fxr) + g[y1][:, x1] * fxr
    return a * (1 - fyr)[:, None] + b * fyr[:, None]


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nz = np.ones_like(h)
    ln = np.sqrt(dx * dx + dy * dy + nz)
    return np.stack([(-dx / ln + 1) / 2, (-dy / ln + 1) / 2, (nz / ln + 1) / 2], -1)


def blur(a, r):
    for _ in range(r):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5
    return a


def srgb(lin):
    lin = np.clip(lin, 0, 1)
    return np.where(lin <= 0.0031308, lin * 12.92, 1.055 * np.power(lin, 1 / 2.4) - 0.055)


def save(path, rgb, alpha=None):
    """rgb: (n, n, 3) in 0..1 (already encoded: sRGB for colour maps, raw for data maps)."""
    n = rgb.shape[0]
    a = np.ones((n, n, 1)) if alpha is None else alpha[..., None]
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)], -1).astype(np.float32)
    name = os.path.basename(path)
    img = bpy.data.images.new(name, n, n, alpha=True)
    img.colorspace_settings.name = "Non-Color"  # store the values exactly as given
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print("TEX", os.path.basename(path), n)
