# Holo terminal UI graphic for ENV_BuffTerminal_1x2 (original, abstract, greyscale so materials can tint it).
# Procedural only (numpy), no external images, text, logos or fonts.
#   blender -b --factory-startup --python generate_zone_textures.py -- <repo>/Assets/Models/Environment/Textures
import bpy, numpy as np, os, sys
out = sys.argv[sys.argv.index("--")+1]
RNG = np.random.default_rng(3)
def save(name, v):
    h, w = v.shape; px = np.concatenate([np.repeat(np.clip(v, 0, 1)[..., None], 3, -1), np.ones((h, w, 1))], -1)[::-1]
    im = bpy.data.images.new(name, w, h, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(out, name + ".png"); im.file_format = 'PNG'; im.save()
N = 1024
y, x = np.mgrid[0:N, 0:N].astype(float)
img = 0.06 + 0.06 * (y / N)
# central upgrade ring: segmented arcs + core
cx, cy = N * 0.5, N * 0.38; r = np.hypot(x - cx, y - cy); a = np.arctan2(y - cy, x - cx)
for R, t, k, gap in ((300, 10, 24, 0.25), (260, 4, 1, 0.0), (220, 26, 6, 0.35), (160, 6, 48, 0.5), (110, 3, 1, 0.0)):
    seg = (np.sin(a * k) > -1 + 2 * gap) if k > 1 else np.ones_like(a, bool)
    img += ((np.abs(r - R) < t) & seg) * 0.85
img += np.clip(1 - r / 60.0, 0, 1) * 0.9
prog = (np.abs(r - 190) < 8) & (a > -np.pi * 0.5) & (a < np.pi * 0.8)          # progress arc
img += prog * 1.0
# stat meters (bars) and a memory-cell grid in the lower half
for i in range(5):
    y0 = 720 + i * 46; ln = 180 + 520 * RNG.random()
    img += ((y > y0) & (y < y0 + 18) & (x > 160) & (x < 160 + ln)) * 0.7
    img += ((y > y0) & (y < y0 + 18) & (x > 110) & (x < 140)) * 0.9
cells = ((x % 32) < 26) & ((y % 32) < 26) & (x > 700) & (x < 900) & (y > 700) & (y < 940)
img += cells * np.kron(RNG.random((N // 32, N // 32)) > 0.5, np.ones((32, 32))) * 0.6
frame = (x < 14) | (x > N - 14) | (y < 14) | (y > N - 14)
brk = ((x < 120) | (x > N - 120)) & ((y < 120) | (y > N - 120)) & ((x < 34) | (x > N - 34) | (y < 34) | (y > N - 34))
img = np.maximum(img, np.maximum(frame * 0.6, brk * 1.0))
img *= 0.86 + 0.14 * ((y % 5) < 3)                                           # scanlines
save("T_Env_HoloUI_Emission", img)
save("T_Env_HoloUI_Albedo", 0.12 + 0.5 * np.clip(img, 0, 1))
print("ZONE_TEX_DONE")
