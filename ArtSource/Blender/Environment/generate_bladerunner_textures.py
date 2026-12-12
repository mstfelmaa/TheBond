# TheBond "wet megacity" texture pass. Procedural only (seeded numpy noise), no external images.
# Overwrites the Concrete / Graphite / Gunmetal sets at 2048 px (same file names, so Unity .meta GUIDs are kept)
# and adds WindowGrid (tower windows) and HoloAd (billboard graphic) sets. Other sets from generate_env_textures.py are untouched.
#   blender -b --factory-startup --python generate_bladerunner_textures.py -- <repo>/Assets/Models/Environment/Textures
import bpy, numpy as np, os, sys
out_dir = sys.argv[sys.argv.index("--")+1]
os.makedirs(out_dir, exist_ok=True)
RNG = np.random.default_rng(2049)

def noise(h, w=None, beta=2.0, aniso=(1.0, 1.0)):
    """Periodic (tileable) fractal noise in 0..1."""
    w = w or h
    wn = RNG.standard_normal((h, w))
    fy = np.fft.fftfreq(h)[:, None] * aniso[1]; fx = np.fft.fftfreq(w)[None, :] * aniso[0]
    f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(wn) / f**(beta/2)))
    s -= s.min(); return s / s.max()

def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t*t*(3 - 2*t)

def seam_dist(n, cells):
    c = np.arange(n) % (n // cells); return np.minimum(c, n // cells - c).astype(float)

def grid(n, cells, width):
    d = seam_dist(n, cells); l = np.clip(1 - d/width, 0, 1); return np.maximum(l[None, :], l[:, None])

def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    l = np.sqrt(nx*nx + ny*ny + nz*nz)
    return np.stack([nx/l*0.5+0.5, ny/l*0.5+0.5, nz/l*0.5+0.5], -1)

def save(name, rgb, alpha=None):
    h, w = rgb.shape[:2]
    a = np.ones((h, w)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.colorspace_settings.name = 'Non-Color'
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = os.path.join(out_dir, name + ".png"); img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)

tint = lambda v, c: v[..., None] * np.array(c)[None, None, :]
grey = lambda v: np.stack([v]*3, -1)
N = 2048

# ---- 01 Concrete: board-formed brutalist panels, tie holes, pour lines, rain stains, wet puddles ----
base = 0.5*noise(N, beta=2.4) + 0.3*noise(N, beta=1.3) + 0.2*noise(N, beta=0.5)
seam = grid(N, 2, 7.0)                                   # 2 x 2 formwork panels per tile
c = np.arange(N) % (N // 2)
tie = np.clip(1 - np.hypot(*np.meshgrid(np.minimum(np.abs(c-N//8), np.abs(c-3*N//8)), np.minimum(np.abs(c-N//8), np.abs(c-3*N//8)))) / 11.0, 0, 1)
board = np.clip(1 - (np.arange(N) % 128) / 2.5, 0, 1)[:, None] * np.ones((1, N)) * 0.35   # faint board-form lines
streak = noise(N, beta=1.8, aniso=(0.03, 1.0))           # vertical rain staining
puddle = smooth(0.66, 0.74, noise(N, beta=2.7))         # wet puddles (~15 % coverage)
grime = smooth(0.4, 0.9, noise(N, beta=2.8)) * 0.4 + np.clip(grid(N, 2, 60.0) - 0.3, 0, 1) * 0.25
v = 0.36 * (0.8 + 0.35*base) * (1 - 0.35*grime) * (1 - 0.18*streak) * (1 - 0.65*seam) * (1 - 0.6*tie) * (1 - 0.08*board)
v *= (1 - 0.35*puddle)                                   # wet concrete reads darker
save("T_Env_Concrete_Albedo", tint(v, (0.90, 0.97, 1.0)))
h = (0.7*base + 0.25*noise(N, beta=0.6)) * (1 - puddle) - 1.6*seam - 1.2*tie - 0.15*board
save("T_Env_Concrete_Normal", normal_from_height(h, 5.0))
sm = 0.2 + 0.12*noise(N, beta=1.0) - 0.06*grime + 0.25*smooth(0.5, 0.6, noise(N, beta=3.2)) * 0.5
sm = np.maximum(sm, 0.93*puddle) + 0.12*seam*puddle      # puddles become mirror-like
save("T_Env_Concrete_MetallicSmoothness", grey(np.zeros((N, N))), sm)

# ---- 02 Graphite: heavy brutalist cladding panel, chamfer groove, bolts, rain-wet streaks ----
coat = noise(N, beta=0.8); broad = noise(N, beta=2.6)
border = grid(N, 1, 10.0); inner = np.clip(grid(N, 1, 48.0) - border, 0, 1) * 0.5   # chamfered edge
mid = grid(N, 2, 4.0) * (1 - grid(N, 1, 30.0))           # shallow centre cross groove
ci = np.abs(np.minimum(np.arange(N), N - np.arange(N)) - 70)
bolts = np.clip(1 - np.hypot(*np.meshgrid(ci, ci)) / 16.0, 0, 1)
wet = smooth(0.45, 0.85, noise(N, beta=1.8, aniso=(0.04, 1.0)))   # vertical wet run-off
v = 0.22 * (0.9 + 0.14*broad + 0.05*coat) * (1 - 0.55*border) * (1 - 0.25*mid) * (1 - 0.25*wet) + 0.08*bolts
save("T_Env_Graphite_Albedo", tint(v, (0.84, 0.95, 1.0)))
save("T_Env_Graphite_Normal", normal_from_height(0.12*coat - 1.4*border + 0.6*inner - 0.6*mid + 1.0*bolts, 4.0))
met = 0.35 + 0.3*bolts
save("T_Env_Graphite_MetallicSmoothness", grey(met), np.clip(0.38 + 0.08*broad - 0.18*border + 0.45*wet, 0, 0.92))

# ---- 07 Gunmetal: dark brushed plate, crisp scratches, wet sheen patches ----
brush = noise(N, beta=1.6, aniso=(0.04, 1.0)); fine = noise(N, beta=0.9, aniso=(0.02, 1.0)); wear = noise(N, beta=2.8)
s1 = noise(N, beta=0.35, aniso=(0.01, 1.0)); s2 = noise(N, beta=0.35, aniso=(1.0, 0.01))
scr = np.maximum(smooth(0.87, 0.92, s1), smooth(0.9, 0.95, s2))
seamG = grid(N, 2, 5.0)
sheen = smooth(0.55, 0.75, noise(N, beta=3.0))
v = (0.2 + 0.06*brush + 0.04*wear + 0.25*scr) * (1 - 0.5*seamG)
save("T_Env_Gunmetal_Albedo", tint(v, (0.88, 0.96, 1.0)))
save("T_Env_Gunmetal_Normal", normal_from_height(0.3*brush + 0.1*fine - 0.9*scr - 1.2*seamG, 3.0))
save("T_Env_Gunmetal_MetallicSmoothness", grey(np.full((N, N), 0.88)),
     np.clip(0.55 + 0.08*brush - 0.1*wear - 0.25*scr + 0.25*sheen, 0, 0.95))

# ---- WindowGrid (towers): 8 x 8 window cells per tile, random lit/unlit, mullions ----
n = 1024; cells = 8; cs = n // cells
yy, xx = np.mgrid[0:n, 0:n]; cx, cy = xx % cs, yy % cs
mull = ((cx < 10) | (cy < 14)).astype(float)               # vertical + horizontal mullions
lit = RNG.random((cells, cells)); lvl = np.where(lit > 0.45, 0.55 + 0.45*RNG.random((cells, cells)), 0.04)
cell = np.kron(lvl, np.ones((cs, cs)))
blind = 0.85 + 0.15*np.clip(np.sin(yy * 0.6), 0, 1)        # horizontal blinds inside windows
em = cell * blind * (1 - mull) * (0.9 + 0.1*noise(n, beta=1.0))
save("T_Env_WindowGrid_Emission", grey(em))
save("T_Env_WindowGrid_Albedo", tint(0.06 + 0.05*mull + 0.25*cell*(1 - mull), (0.85, 0.95, 1.0)))
save("T_Env_WindowGrid_MetallicSmoothness", grey(0.6*mull), 0.85 - 0.4*mull)

# ---- HoloAd (billboard face, 2:1): original abstract tintable graphic, greyscale ----
H, W = 1024, 2048
yy, xx = np.mgrid[0:H, 0:W].astype(float)
g = 0.05 + 0.08 * (1 - yy / H)                              # dim vertical gradient
cxr, cyr = W*0.26, H*0.5; r = np.hypot(xx - cxr, yy - cyr); ang = np.arctan2(yy - cyr, xx - cxr)
rings = sum(((np.abs(r - R) < t) & (np.sin(ang*k + ph) > -0.3)).astype(float) * a
            for R, t, k, ph, a in ((360, 14, 3, 0.4, 1.0), (300, 6, 5, 1.1, 0.7), (250, 22, 2, 2.0, 0.9), (180, 5, 7, 0.2, 0.6), (120, 40, 1, 0.0, 1.0)))
core = np.clip(1 - r / 70.0, 0, 1)
bars = np.zeros((H, W))
for i in range(9):                                          # abstract "copy" blocks, no letters
    y0 = 170 + i*78; ln = 380 + 420*RNG.random()
    bars += ((yy > y0) & (yy < y0 + (44 if i == 0 else 22)) & (xx > 1060) & (xx < 1060 + ln)).astype(float) * (1.0 if i == 0 else 0.55)
chev = (((xx - 1060) % 120 + np.abs(yy - 900)) < 60) & (yy > 860) & (yy < 940) & (xx > 1060) & (xx < 1900)
frame = ((xx < 18) | (xx > W-18) | (yy < 18) | (yy > H-18)).astype(float) * 0.9
corner = (((xx < 140) | (xx > W-140)) & ((yy < 60) | (yy > H-60)) & ((xx < 40) | (xx > W-40) | (yy < 40) | (yy > H-40))).astype(float)
scan = 0.82 + 0.18*((yy % 6) < 3)
glitch = np.zeros((H, W))
for _ in range(6):
    y0 = RNG.integers(0, H-30); glitch[y0:y0+RNG.integers(4, 26), :] = 0.25 * RNG.random()
img = np.clip(g + np.clip(rings + core, 0, 1)*0.95 + bars*0.8 + chev*0.7 + np.maximum(frame, corner) + glitch, 0, 1) * scan
save("T_Env_HoloAd_Emission", grey(img))
save("T_Env_HoloAd_Albedo", grey(0.15 + 0.5*img))
print("BR_TEXTURES_DONE")
