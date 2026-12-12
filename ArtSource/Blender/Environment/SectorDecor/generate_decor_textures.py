# TheBond sector decor: seamless procedural PBR texture sets (1024 px). Seeded numpy noise and pattern math only; no external images.
#   blender -b --factory-startup --python generate_decor_textures.py -- <repo>
# Writes Assets/Models/Environment/SectorDecor/Textures/T_Decor_<Set>_{Albedo,Normal,MetallicSmoothness}[,_Emission].png
# Normal: tangent space, OpenGL (+Y up). MetallicSmoothness: R = metallic, A = smoothness. Every pattern tiles (periodic).
import bpy, numpy as np, os, sys
repo = sys.argv[sys.argv.index("--")+1]
OUT = os.path.join(repo, "Assets/Models/Environment/SectorDecor/Textures"); os.makedirs(OUT, exist_ok=True)
RNG = np.random.default_rng(5150); N = 1024
Y, X = np.mgrid[0:N, 0:N].astype(float)

def noise(beta=2.0, aniso=(1.0, 1.0)):
    w = RNG.standard_normal((N, N))
    fy = np.fft.fftfreq(N)[:, None]*aniso[1]; fx = np.fft.fftfreq(N)[None, :]*aniso[0]
    f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(w)/f**(beta/2))); s -= s.min(); return s/s.max()
def sm(e0, e1, x): t = np.clip((x - e0)/(e1 - e0), 0, 1); return t*t*(3 - 2*t)
def seams(cx, cy, w):
    px, py = N/cx, N/cy
    dx = np.minimum(X % px, px - X % px); dy = np.minimum(Y % py, py - Y % py)
    return np.clip(1 - np.minimum(dx, dy)/w, 0, 1)
def cellrand(cx, cy):
    r = RNG.random((cy, cx)); return r[(Y//(N/cy)).astype(int), (X//(N/cx)).astype(int)]
def normal(h, s):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1))*0.5*s; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0))*0.5*s
    nx, ny, nz = -dx, dy, np.ones_like(h); l = np.sqrt(nx*nx + ny*ny + nz*nz)
    return np.stack([nx/l*0.5 + 0.5, ny/l*0.5 + 0.5, nz/l*0.5 + 0.5], -1)
def save(name, rgb, alpha=None):
    a = np.ones((N, N)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    im = bpy.data.images.new(name, N, N, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)
C = lambda v, c: v[..., None]*np.array(c, float)[None, None, :]
def pbr(name, alb, h, hs, met, smooth, emi=None, alb_alpha=None):
    save(f"T_Decor_{name}_Albedo", alb, alb_alpha); save(f"T_Decor_{name}_Normal", normal(h, hs))
    save(f"T_Decor_{name}_MetallicSmoothness", np.stack([np.broadcast_to(met, (N, N))]*3, -1), smooth)
    if emi is not None: save(f"T_Decor_{name}_Emission", emi)
    print("set", name)

big, mid, fine = noise(2.6), noise(1.8), noise(0.6)

# ---- S1 weathered sandstone ashlar: large cut blocks, wind-eroded pits, sand-dust streaks, faint cracks
bj = seams(2, 4, 2.5); off = ((Y//(N/4)) % 2)*(N/4)                                     # staggered running-bond joints
bj = np.maximum(np.clip(1 - np.minimum(np.abs(Y % (N/4)), N/4 - Y % (N/4))/2.5, 0, 1),
                np.clip(1 - np.minimum((X + off) % (N/2), N/2 - (X + off) % (N/2))/2.5, 0, 1))
pits = sm(0.72, 0.8, noise(0.9)); crack = np.abs(noise(2.4) - 0.5) < 0.005; dust = noise(1.5, (0.05, 1.0))
tone = cellrand(2, 4)
v = 0.58 + 0.12*big + 0.06*mid + 0.05*fine - 0.06*tone
alb = C(v, (1.0, 0.84, 0.62))*(1 - 0.45*bj[..., None])*(1 - 0.35*pits[..., None])*(1 - 0.5*crack[..., None]) + C(0.07*sm(0.55, 0.8, dust), (0.4, 0.3, 0.15))
pbr("Sandstone", alb, 0.35*mid + 0.18*fine - 1.2*bj - 0.6*pits - 0.8*crack, 3.0, np.zeros((N, N)), 0.16 + 0.08*fine - 0.08*bj)

# ---- S1 weathered bronze: brushed, verdigris patina pooling in noise valleys
br = noise(1.6, (0.04, 1.0)); pat = sm(0.6, 0.75, noise(2.4))
alb = C(0.52 + 0.12*br, (0.82, 0.56, 0.28))*(1 - pat[..., None]*0.55) + C(pat*0.28, (0.22, 0.48, 0.4))
pbr("Bronze", alb, 0.2*br + 0.25*pat, 2.0, 1.0 - 0.75*pat, 0.62 - 0.38*pat)

# ---- S2 noir metal: dark powder-coated steel with fine panel seams and wet sheen streaks
ps = seams(4, 4, 2.0); wet = sm(0.6, 0.75, noise(1.4, (0.06, 1.0)))
pbr("NoirMetal", C(0.09 + 0.04*mid + 0.02*fine, (0.92, 0.94, 1.0))*(1 - 0.6*ps[..., None]), 0.2*mid + 0.1*fine - 1.0*ps, 2.5,
    0.8, 0.5 + 0.1*fine + 0.3*wet)

# ---- S3 reactor steel: crimson painted pipe steel, chipped to bare steel, heat discolouration, stencil rings
chip = sm(0.74, 0.8, noise(1.1)); heat = sm(0.5, 0.9, noise(2.8, (0.2, 1.0)))
ring = (np.abs(X % 512 - 256) < 10)                                                   # painted ring band every half tile
paint = C(0.3 + 0.06*mid + 0.03*fine, (1.0, 0.16, 0.1))*(1 - 0.35*heat[..., None]) + C(0.06*heat, (0.25, 0.12, 0.3))
paint = np.where(ring[..., None], C(0.72 + 0.05*fine, (1.0, 0.6, 0.12)), paint)
steel = C(0.42 + 0.1*fine, (0.9, 0.9, 0.92))
alb = paint*(1 - chip[..., None]) + steel*chip[..., None]
pbr("ReactorSteel", alb, 0.15*mid + 0.1*fine + 0.4*(1 - chip) + 0.2*ring, 2.5, 0.25 + 0.7*chip, 0.38 + 0.3*chip + 0.05*fine)

# ---- S4 obsidian: polished volcanic glass with indigo circuit inlays (emission)
vein = sm(0.48, 0.5, noise(2.3))*(1 - sm(0.5, 0.52, noise(2.3)))
g = 32.0; tr = RNG.random((N//int(g), N//int(g)))[(Y//g).astype(int), (X//g).astype(int)]
hor = (np.abs((Y % g) - g/2) < 1.2) & (tr < 0.3); ver = (np.abs((X % g) - g/2) < 1.2) & (tr > 0.75)
pads = (np.hypot((X % g) - g/2, (Y % g) - g/2) < 3.5) & ((tr < 0.1) | (tr > 0.92))
circ = (hor | ver | pads)
emi = C(circ*1.0, (0.4, 0.3, 1.0)) + C(pads*0.6, (0.2, 0.8, 1.0))
alb = C(0.025 + 0.015*big + 0.03*vein, (0.85, 0.85, 1.0)) + emi*0.3
pbr("Obsidian", alb, 0.12*circ + 0.04*fine + 0.05*vein, 2.0, np.clip(0.3 + 0.7*circ, 0, 1), 0.92 - 0.1*fine, emi)

# ---- S5 cold steel: brushed lab stainless with faint rain runs
br = noise(1.2, (1.0, 0.04)); rain = sm(0.62, 0.74, noise(1.8, (0.04, 1.0))); ps = seams(2, 2, 2.0)
alb = C(0.66 + 0.07*br - 0.05*rain, (0.92, 0.97, 1.0))*(1 - 0.5*ps[..., None])
pbr("ColdSteel", alb, 0.12*br - 1.0*ps + 0.05*rain, 2.5, 0.95, 0.55 + 0.1*br + 0.25*rain)

# ---- S5 frosted cryo-glass: sandblasted frost with clear rain-wiped streaks and droplets (alpha in albedo)
frost = noise(0.4); runs = sm(0.6, 0.72, noise(1.6, (0.03, 1.0)))
drops = (np.hypot((X % 48) - 24 + 10*(noise(1.0) - 0.5), (Y % 64) - 32) < 3.0) & (cellrand(32, 16) > 0.55)
clear = np.clip(runs + drops, 0, 1)
alb = C(0.82 + 0.08*frost, (0.86, 0.96, 1.0))
alpha = 0.55 + 0.12*frost - 0.35*clear
pbr("FrostGlass", alb, 0.06*frost + 0.2*drops - 0.05*runs, 2.0, np.zeros((N, N)), 0.55 + 0.4*clear, None, alpha)
print("DECOR_TEXTURES_DONE")
