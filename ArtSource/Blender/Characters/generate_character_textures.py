# TheBond character PBR textures: procedural and tileable, generated from seeded noise only (no external sources).
# Runs in Blender's bundled Python (numpy + bpy image writer):
#   blender -b --factory-startup --python generate_character_textures.py -- <repo>/Assets/Models/Characters/Textures
# Output per set: _Albedo (sRGB RGB), _Normal (tangent space, OpenGL +Y), _MetallicSmoothness (R metallic,
# A smoothness, linear) and _Emission where used. Same conventions as the environment kit (generate_env_textures.py).
import os
import sys

import bpy
import numpy as np

out_dir = sys.argv[sys.argv.index("--") + 1]
os.makedirs(out_dir, exist_ok=True)
RNG = np.random.default_rng(20261212)


def noise(n, beta=2.0, aniso=(1.0, 1.0)):
    """Periodic (tileable) fractal noise in 0..1 via spectral filtering."""
    w = RNG.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None] * aniso[1]
    fx = np.fft.fftfreq(n)[None, :] * aniso[0]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(w) / f ** (beta / 2)))
    s -= s.min()
    return s / s.max()


def seam_1d(n, cells, width_px, offset=0):
    c = (np.arange(n) + offset) % (n // cells)
    d = np.minimum(c, n // cells - c)
    return np.clip(1.0 - d / width_px, 0, 1)


def grid_lines(n, cells, width_px):
    line = seam_1d(n, cells, width_px)
    return np.maximum(line[None, :], line[:, None])


def dots(n, spacing, radius, offset=0):
    """Tileable grid of round bumps (rivets), centred `offset` px from a cell corner."""
    c = (np.arange(n) - offset) % spacing
    d = np.minimum(c, spacing - c)
    r = np.hypot(d[None, :], d[:, None])
    return np.clip(1.0 - r / radius, 0, 1)


def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / ln * 0.5 + 0.5, ny / ln * 0.5 + 0.5, nz / ln * 0.5 + 0.5], -1)


def save(name, rgb, alpha=None):
    n = rgb.shape[0]
    a = np.ones((n, n)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    img = bpy.data.images.new(name, n, n, alpha=True)
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = os.path.join(out_dir, name + ".png")
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def tint(v, col):
    return v[..., None] * np.array(col)[None, None, :]


def gray(v):
    return np.stack([v, v, v], -1)


n = 1024
x, y = np.meshgrid(np.arange(n), np.arange(n))

# --- CoatFabric: light cool-silver tactical twill, quilted seams with stitching (operative coat/body) ----------
twill = (np.sin((x + y) * (2 * np.pi / 8.0)) * 0.5 + 0.5)          # 45 deg weave, period 8 px (tileable at 1024)
fibre = noise(n, 0.7)
broad = noise(n, 2.6)
qseam = seam_1d(n, 4, 3.0)[:, None] * np.ones((1, n))               # horizontal quilt seams every 256 px
stitch = (seam_1d(n, 4, 1.5, offset=10)[:, None] * ((x % 12) < 6)) + (seam_1d(n, 4, 1.5, offset=-10)[:, None] * ((x % 12) < 6))
vseam = seam_1d(n, 2, 3.0)[None, :] * np.ones((n, 1))              # vertical panel seam every 512 px
seams = np.maximum(qseam, vseam)
v = 0.60 * (0.9 + 0.08 * twill + 0.05 * fibre + 0.08 * broad) * (1 - 0.45 * seams) + 0.10 * np.clip(stitch, 0, 1)
save("T_Chr_CoatFabric_Albedo", tint(v, (0.86, 0.92, 1.0)))
save("T_Chr_CoatFabric_Normal", normal_from_height(0.35 * twill + 0.2 * fibre - 1.4 * seams + 0.5 * np.clip(stitch, 0, 1), 3.0))
save("T_Chr_CoatFabric_MetallicSmoothness", gray(np.full((n, n), 0.05)), 0.32 + 0.06 * twill - 0.12 * seams)

# --- LightPlate: brushed light gunmetal armour, crisp panel seams + corner rivets (operative plates/trim) -------
brush = noise(n, 1.6, aniso=(0.04, 1.0))
fine = noise(n, 0.9, aniso=(0.02, 1.0))
wear = noise(n, 2.8)
panel = grid_lines(n, 2, 4.0)
inset = np.maximum(seam_1d(n, 2, 2.0, offset=48)[None, :], seam_1d(n, 2, 2.0, offset=48)[:, None]) * 0.6
rivets = dots(n, 512, 10.0, offset=24)
edge = np.clip(grid_lines(n, 2, 14.0) - panel, 0, 1)                 # bright worn bevel next to each seam
v = (0.58 + 0.07 * brush + 0.03 * fine - 0.05 * wear) * (1 - 0.6 * panel) * (1 - 0.25 * inset) + 0.10 * edge + 0.12 * rivets
save("T_Chr_LightPlate_Albedo", tint(v, (0.92, 0.96, 1.0)))
save("T_Chr_LightPlate_Normal", normal_from_height(0.25 * fine - 1.6 * panel - 0.6 * inset + 1.2 * rivets, 3.0))
save("T_Chr_LightPlate_MetallicSmoothness", gray(np.full((n, n), 0.55)), 0.58 + 0.10 * brush - 0.10 * wear - 0.3 * panel)

# --- ArmorPlate: brushed gunmetal with riveted seams and scratches (robot + handgun; graphite = tinted) -----
brush = noise(n, 1.6, aniso=(0.05, 1.0))
wear = noise(n, 2.8)
sc = noise(n, 0.4, aniso=(0.01, 1.0))
sc2 = noise(n, 0.4, aniso=(1.0, 0.01))
scratches = np.maximum(np.clip((sc - 0.86) * 8, 0, 1), np.clip((sc2 - 0.9) * 8, 0, 1))
panel = grid_lines(n, 2, 5.0)
rivet_row = np.maximum(dots(n, 64, 6.0, offset=0) * seam_1d(n, 2, 22.0)[:, None],
                       dots(n, 64, 6.0, offset=0) * seam_1d(n, 2, 22.0)[None, :])
rivet_row = rivet_row * (1 - panel)                                  # rivets sit beside the seam, not in it
edge = np.clip(grid_lines(n, 2, 12.0) - panel, 0, 1)
v = (0.44 + 0.06 * brush + 0.05 * wear) * (1 - 0.65 * panel) + 0.10 * edge + 0.18 * scratches + 0.14 * rivet_row
save("T_Chr_ArmorPlate_Albedo", tint(v, (0.90, 0.96, 1.0)))
save("T_Chr_ArmorPlate_Normal", normal_from_height(0.3 * brush - 1.8 * panel - 0.6 * scratches + 1.3 * rivet_row, 3.0))
# metallic kept moderate (0.45) so armour keeps a readable diffuse value in dark, low-reflection arenas
save("T_Chr_ArmorPlate_MetallicSmoothness", gray(np.full((n, n), 0.45)),
     0.58 + 0.08 * brush - 0.10 * wear - 0.25 * scratches - 0.3 * panel)

# --- Hazard: crisp amber industrial paint with black 45 deg stripes and chipped edges (robot) ---------------
n = 512
x, y = np.meshgrid(np.arange(n), np.arange(n))
stripe = (((x + y) % 128) < 64).astype(float)                        # tileable at 512
chips = np.clip((noise(n, 1.2) - 0.78) * 6, 0, 1)
dirt = noise(n, 2.6)
amber = tint(0.92 + 0.08 * dirt, (1.0, 0.55, 0.07))
black = tint(0.10 + 0.04 * dirt, (1.0, 1.0, 1.0))
alb = amber * stripe[..., None] + black * (1 - stripe[..., None])
metal = tint(np.full((n, n), 0.45), (0.85, 0.9, 1.0))
alb = alb * (1 - chips[..., None]) + metal * chips[..., None]
save("T_Chr_Hazard_Albedo", alb)
save("T_Chr_Hazard_Normal", normal_from_height(0.15 * stripe - 0.8 * chips + 0.1 * dirt, 2.0))
save("T_Chr_Hazard_MetallicSmoothness", gray(0.1 + 0.7 * chips), 0.48 + 0.1 * dirt + 0.1 * chips)

# --- Glow: segmented emissive diffuser with scanlines (visor/sights via WeaponGlow, robot lights via RedGlow) -
seg = ((x % 64) < 3).astype(float)
scan = ((y % 8) < 1).astype(float) * 0.25
glow = (1 - seg) * (0.85 + 0.15 * noise(n, 1.5)) * (1 - scan)
save("T_Chr_Glow_Albedo", gray(0.85 - 0.5 * seg))
save("T_Chr_Glow_Normal", normal_from_height(-0.6 * seg, 2.0))
save("T_Chr_Glow_MetallicSmoothness", gray(np.zeros((n, n))), 0.85 - 0.4 * seg)
save("T_Chr_Glow_Emission", gray(glow))
print("TEXTURES_DONE")
