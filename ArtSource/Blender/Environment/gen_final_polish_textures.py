# TheBond environment "final showcase polish" texture pass. Procedural only (seeded numpy, anti-aliased SDF shapes),
# no external images, scans, logos, letters or fonts. AI-assisted (Claude).
# In place (same file names, so the Unity .meta GUIDs stay): T_Env_WindowGrid_{Albedo,Emission,MetallicSmoothness} (now 2048,
# 16 x 16 denser window cells), T_Env_HoloAd_{Albedo,Emission} (2048 x 1024 corporate neo-noir billboard),
# T_Env_HoloUI_{Albedo,Emission} (now 2048, sharper terminal UI), T_Env_Concrete_Normal (crisper: XY detail x1.35).
# New: T_Env_WindowGrid_Normal (2048, raised mullions / recessed glass), wired into materials 11 and 12 by the Unity helper.
# Run AFTER generate_bladerunner_textures.py + relight_env_textures.py + generate_zone_textures.py:
#   blender -b --factory-startup --python gen_final_polish_textures.py -- <repo>/Assets/Models/Environment/Textures
import bpy, numpy as np, os, sys
out = sys.argv[sys.argv.index("--")+1]
RNG = np.random.default_rng(2612)

def save(name, rgb, alpha=None):
    h, w = rgb.shape[:2]; a = np.ones((h, w)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    im = bpy.data.images.new(name, w, h, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(out, name + ".png")
    im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)
grey = lambda v: np.stack([v]*3, -1)
tint = lambda v, c: v[..., None] * np.array(c)[None, None, :]
aa = lambda d: np.clip(0.5 - d, 0, 1)                       # 1 px anti-aliased fill of a signed distance (pixels)
def sd_box(x, y, cx, cy, hx, hy, ch=0.0):                    # chamfered rectangle (45 degree corner cut ch)
    qx, qy = np.abs(x - cx) - hx, np.abs(y - cy) - hy
    d = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0)
    if ch > 0: d = np.maximum(d, (np.abs(x - cx) + np.abs(y - cy) - (hx + hy - ch)) / np.sqrt(2))
    return d
def sd_poly(x, y, cx, cy, r, n, rot=0.0):                    # regular n-gon (circumradius r)
    a = np.arctan2(y - cy, x - cx) - rot; seg = 2*np.pi/n
    a = (a % seg) - seg/2; return np.hypot(x - cx, y - cy) * np.cos(a) - r*np.cos(np.pi/n)
outline = lambda d, t: aa(np.abs(d) - t)
def normal_from_height(h, s):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * s; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * s
    l = np.sqrt(dx*dx + dy*dy + 1); return np.stack([-dx/l*0.5+0.5, dy/l*0.5+0.5, 1/l*0.5+0.5], -1)
report = {}

# ---- WindowGrid 2048: 16 x 16 cells per tile (0.5 m windows on the 8 m tower UV tile), lit floors cluster in rows ----
n, cells = 2048, 16; cs = n // cells
yy, xx = np.mgrid[0:n, 0:n]; cx, cy = xx % cs, yy % cs
mull = ((cx < 12) | (cy < 18)).astype(float)                 # crisp vertical + horizontal mullions
floor_on = RNG.random(cells) > 0.25                          # whole floors dark/lit -> band reading from far away
lit = (RNG.random((cells, cells)) > 0.3) & floor_on[:, None]
lvl = np.where(lit, 0.6 + 0.4*RNG.random((cells, cells)), 0.03)
warm = np.kron(RNG.random((cells, cells)) > 0.85, np.ones((cs, cs)))   # a few hot windows
cell = np.kron(lvl, np.ones((cs, cs)))
blind = 0.82 + 0.18*((yy % 9) < 6)
em = np.clip(cell*blind*(1 - mull) + 0.35*warm*(1 - mull)*cell, 0, 1)
save("T_Env_WindowGrid_Emission", grey(em))
save("T_Env_WindowGrid_Albedo", tint(0.05 + 0.07*mull + 0.25*cell*(1 - mull), (0.85, 0.95, 1.0)))
save("T_Env_WindowGrid_MetallicSmoothness", grey(0.7*mull), 0.92 - 0.45*mull)
hgt = mull*1.0 - (1 - mull)*0.15*np.clip(np.minimum(cx - 12, cy - 18) / 6.0, 0, 1)   # mullions proud, glass recessed with a lip
save("T_Env_WindowGrid_Normal", normal_from_height(hgt, 6.0))
report["WindowGrid lit fraction"] = round(float(lit.mean()), 3)

# ---- HoloAd 2048 x 1024: corporate neo-noir geometric billboard, crisp chamfered shapes (greyscale, tinted in Unity) ----
H, W = 1024, 2048
y, x = np.mgrid[0:H, 0:W].astype(float) + 0.5
img = 0.04 + 0.06*(1 - y/H)
img += 0.05*((((x // 64) + (y // 64)) % 2) == 0) * (x < 1000)                        # faint backing checker
# emblem: nested hexagon outlines + rotated diamond + core, left third
ex, ey = 520, 512
for r, t, a in ((400, 7, 1.0), (360, 2.5, 0.6), (300, 16, 0.9), (210, 3, 0.7)):
    img += outline(sd_poly(x, y, ex, ey, r, 6, np.pi/6), t) * a
img += outline(sd_poly(x, y, ex, ey, 250, 4, 0.0), 4) * 0.9
img += aa(sd_poly(x, y, ex, ey, 120, 6, np.pi/6)) * 0.95 - aa(sd_poly(x, y, ex, ey, 70, 6, np.pi/6)) * 0.7
img += aa(sd_poly(x, y, ex, ey, 34, 4, 0.0)) * 0.8
spoke = np.abs(np.sin(6*np.arctan2(y - ey, x - ex))) < 0.035
rr = np.hypot(x - ex, y - ey); img += spoke * ((rr > 140) & (rr < 290)) * 0.55
# headline block + copy blocks (no letters): chamfered bars, right two thirds
img += aa(sd_box(x, y, 1420, 230, 400, 46, 20)) * 1.0
img -= aa(sd_box(x, y, 1420, 230, 388, 34, 14)) * 0.55
for i in range(7):
    ln = 160 + 300*RNG.random(); yc = 340 + i*44
    img += aa(sd_box(x, y, 1040 + ln, yc, ln, 10, 6)) * (0.7 if i % 3 else 0.9)
    img += aa(sd_box(x, y, 1006, yc, 10, 10, 4)) * 0.95
# data columns with chamfered tops
for i in range(14):
    hgt = 60 + 220*RNG.random(); xc = 1060 + i*56
    img += aa(sd_box(x, y, xc, 900 - hgt/2, 18, hgt/2, 10)) * 0.65
img += aa(sd_box(x, y, 1440, 910, 400, 2.5)) * 0.9                                        # rule
img += ((np.abs(((x - 1040) % 40) - 20) < 1.5) & (y > 912) & (y < 926) & (x > 1040) & (x < 1840)) * 0.8   # ticks
chev = np.abs(((x - 1860 + np.abs(y - 820)*0.9) % 46) - 23) < 7
img += chev * (np.abs(y - 820) < 70) * (x > 1860) * (x < 1990) * 0.85
hatch = (((x + y) % 28) < 9) & (y > 950) & (y < 990) & (x > 60) & (x < 980)
img += hatch * 0.5
# chamfered border with notched corners
fr = sd_box(x, y, W/2, H/2, W/2 - 22, H/2 - 22, 60)
img = np.maximum(img, outline(fr, 4) * 1.0)
img = np.maximum(img, outline(sd_box(x, y, W/2, H/2, W/2 - 44, H/2 - 44, 70), 1.2) * 0.5)
for sx in (-1, 1):
    for sy in (-1, 1):
        img = np.maximum(img, aa(sd_box(x, y, W/2 + sx*(W/2 - 120), H/2 + sy*(H/2 - 22), 70, 7)) * 1.0)
img *= 0.86 + 0.14*((y % 4) < 2)                                                       # fine scanlines
for _ in range(3):                                                                        # sparse glitch slices
    y0 = RNG.integers(60, H - 60); h0 = RNG.integers(3, 10); img[y0:y0+h0, :] = np.roll(img[y0:y0+h0, :], RNG.integers(-40, 40), 1)
img = np.clip(img, 0, 1)
save("T_Env_HoloAd_Emission", grey(img)); save("T_Env_HoloAd_Albedo", grey(0.12 + 0.55*img))
report["HoloAd mean"] = round(float(img.mean()), 3)

# ---- HoloUI 2048: sharper upgrade-terminal UI (same layout idea as generate_zone_textures.py, anti-aliased) ----
N = 2048; y, x = np.mgrid[0:N, 0:N].astype(float) + 0.5
ui = 0.05 + 0.06*(y/N); cx0, cy0 = N*0.5, N*0.38
rr = np.hypot(x - cx0, y - cy0); an = np.arctan2(y - cy0, x - cx0)
for R, t, k, gap, a in ((600, 14, 24, 0.25, 0.9), (520, 3, 1, 0.0, 0.8), (440, 40, 6, 0.35, 0.85), (320, 8, 48, 0.5, 0.8), (220, 4, 1, 0.0, 0.8)):
    seg = (np.sin(an*k) > -1 + 2*gap) if k > 1 else np.ones_like(an, bool)
    ui += aa(np.abs(rr - R) - t) * seg * a
ui += aa(sd_poly(x, y, cx0, cy0, 120, 6, np.pi/6)) * 0.9 - aa(sd_poly(x, y, cx0, cy0, 80, 6, np.pi/6)) * 0.5
ui += aa(np.abs(rr - 380) - 12) * ((an > -np.pi*0.5) & (an < np.pi*0.8)) * 1.0             # progress arc
for i in range(5):
    y0 = 1440 + i*92; ln = 360 + 640*RNG.random()
    ui += aa(sd_box(x, y, 320 + ln/2, y0, ln/2, 18, 10)) * 0.7 + aa(sd_box(x, y, 250, y0, 30, 18, 8)) * 0.9
cells = (((x % 64) < 52) & ((y % 64) < 52) & (x > 1408) & (x < 1792) & (y > 1408) & (y < 1856))
ui += cells * np.kron(RNG.random((N//64, N//64)) > 0.5, np.ones((64, 64))) * 0.6
ui = np.maximum(ui, outline(sd_box(x, y, N/2, N/2, N/2 - 28, N/2 - 28, 90), 6) * 0.9)
ui *= 0.86 + 0.14*((y % 6) < 4)
ui = np.clip(ui, 0, 1)
save("T_Env_HoloUI_Emission", grey(ui)); save("T_Env_HoloUI_Albedo", grey(0.12 + 0.5*ui))

# ---- Concrete normal: crisper contrast, in place (XY x1.35, renormalised) ----
p = os.path.join(out, "T_Env_Concrete_Normal.png"); im = bpy.data.images.load(p); im.colorspace_settings.name = 'Non-Color'
w, h = im.size; a = np.array(im.pixels[:], np.float32).reshape(h, w, 4)
v = a[..., :3]*2 - 1; before = float(np.abs(v[..., :2]).mean()); v[..., :2] *= 1.35
v /= np.linalg.norm(v, axis=-1, keepdims=True); a[..., :3] = v*0.5 + 0.5
im.pixels.foreach_set(np.clip(a, 0, 1).ravel()); im.filepath_raw = p; im.file_format = 'PNG'; im.save()
report["Concrete normal mean |xy|"] = (round(before, 4), round(float(np.abs(v[..., :2]).mean()), 4))
print("POLISH_TEX>", report)
