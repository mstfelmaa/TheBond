# TheBond sector themes: seamless procedural PBR texture sets (1024 px). Seeded numpy noise only; no external images.
#   blender -b --factory-startup --python generate_sector_textures.py -- <repo>
# Writes Assets/Models/Environment/SectorThemes/Textures/T_Theme_<Set>_{Albedo,Normal,MetallicSmoothness}[,_Emission].png
# Normal: tangent space, OpenGL (+Y up). MetallicSmoothness: R = metallic, A = smoothness. All patterns tile (periodic).
import bpy, numpy as np, os, sys
repo = sys.argv[sys.argv.index("--")+1]
OUT = os.path.join(repo, "Assets/Models/Environment/SectorThemes/Textures"); os.makedirs(OUT, exist_ok=True)
RNG = np.random.default_rng(2077); N = 1024
Y, X = np.mgrid[0:N, 0:N].astype(float)

def noise(beta=2.0, aniso=(1.0, 1.0)):
    w = RNG.standard_normal((N, N))
    fy = np.fft.fftfreq(N)[:, None]*aniso[1]; fx = np.fft.fftfreq(N)[None, :]*aniso[0]
    f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(w)/f**(beta/2))); s -= s.min(); return s/s.max()
def sm(e0, e1, x): t = np.clip((x-e0)/(e1-e0), 0, 1); return t*t*(3-2*t)
def seams(cx, cy, w):       # grid seam mask with cx x cy cells per tile
    px, py = N/cx, N/cy
    dx = np.minimum(X % px, px - X % px); dy = np.minimum(Y % py, py - Y % py)
    return np.clip(1 - np.minimum(dx, dy)/w, 0, 1)
def cellid(cx, cy): return (X//(N/cx)).astype(int), (Y//(N/cy)).astype(int)
def cellrand(cx, cy):
    r = RNG.random((cy, cx)); ix, iy = cellid(cx, cy); return r[iy, ix]
def normal(h, s):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1))*0.5*s; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0))*0.5*s
    nx, ny, nz = -dx, dy, np.ones_like(h); l = np.sqrt(nx*nx+ny*ny+nz*nz)
    return np.stack([nx/l*0.5+0.5, ny/l*0.5+0.5, nz/l*0.5+0.5], -1)
def save(name, rgb, alpha=None):
    a = np.ones((N, N)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    im = bpy.data.images.new(name, N, N, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)
C = lambda v, c: v[..., None]*np.array(c, float)[None, None, :]
def pbr(name, alb, h, hs, met, smooth, emi=None):
    save(f"T_Theme_{name}_Albedo", alb); save(f"T_Theme_{name}_Normal", normal(h, hs))
    save(f"T_Theme_{name}_MetallicSmoothness", np.stack([np.broadcast_to(met, (N, N))]*3, -1), smooth)
    if emi is not None: save(f"T_Theme_{name}_Emission", emi)
    print("set", name)

# ---- S1 Golden Haze: dusty sandstone / bronze-concrete slabs
big, mid, fine = noise(2.6), noise(1.8), noise(0.6); crack = sm(0.47, 0.5, noise(2.2)) * (1 - sm(0.5, 0.53, noise(2.2)))
crack = np.abs(noise(2.4) - 0.5) < 0.006
sj = seams(2, 2, 3.0); tone = cellrand(2, 2)
v = 0.55 + 0.12*big + 0.06*mid + 0.05*fine - 0.07*tone
alb = C(v, (1.0, 0.8, 0.58)) * (1 - 0.45*sj[..., None]) * (1 - 0.5*crack[..., None]) + C(0.06*sm(0.6, 0.8, mid), (0.35, 0.22, 0.08))
pbr("S1_Floor", alb, 0.4*mid + 0.15*fine - 1.2*sj - 0.8*crack, 3.0, 0.08*sm(0.7, 0.85, big), 0.18 + 0.1*fine - 0.08*sj)
# S1 wall: formwork boards (horizontal), tie holes, bronze band at the bottom of each tile
board = seams(1, 6, 1.6); ties = np.clip(1 - np.hypot((X % 256) - 128, (Y % (N/6)) - N/12)/7, 0, 1)
band = (Y > N*0.86) & (Y < N*0.97); bandedge = seams(1, 1, 2.0) + ((np.abs(Y - N*0.86) < 2) | (np.abs(Y - N*0.97) < 2))
streak = noise(1.6, (0.03, 1.0))
v = 0.6 + 0.1*big + 0.06*streak + 0.04*fine
alb = np.where(band[..., None], C(0.5 + 0.15*mid + 0.1*fine, (0.78, 0.55, 0.28)), C(v, (0.95, 0.86, 0.72)) * (1 - 0.3*board[..., None]) * (1 - 0.7*ties[..., None]))
pbr("S1_Wall", alb, 0.3*big + 0.2*streak + 0.1*fine - 0.6*board - 1.5*ties + 0.8*band, 3.0,
    np.where(band, 0.9, 0.0), np.where(band, 0.55 + 0.15*fine, 0.2 + 0.08*fine))

# ---- S2 Neon Magenta: wet basalt-asphalt with faint neon reflection tint in puddles
agg = sm(0.72, 0.8, noise(0.3)); pud = sm(0.6, 0.68, noise(2.7)); tint = noise(2.0)
v = 0.07 + 0.05*big + 0.04*mid + 0.12*agg + 0.03*fine
alb = C(v, (0.95, 0.95, 1.0)) * (1 - 0.35*pud[..., None]) + pud[..., None]*(C(0.03*tint, (0.9, 0.1, 0.6)) + C(0.02*(1 - tint), (0.1, 0.8, 0.9)))
pbr("S2_Floor", alb, 0.5*agg + 0.2*fine - 0.3*pud, 2.5, np.zeros((N, N)), 0.45 + 0.1*fine + 0.5*pud)
# S2 wall: dark chrome storefront panels 4 x 2, brushed
ps = seams(4, 2, 2.5); pr = cellrand(4, 2); br = noise(1.4, (1.0, 0.03))
v = 0.12 + 0.08*pr + 0.05*br
pbr("S2_Wall", C(v, (0.92, 0.95, 1.0)) * (1 - 0.8*ps[..., None]), 0.15*br - 1.5*ps, 3.0, np.where(ps > 0.3, 0.3, 1.0), 0.7 + 0.12*br - 0.5*ps)

# ---- S3 Crimson Reactor: red-black diamond-plate grate walkway
p = 64.0; u = (X % p)/p - 0.5; w = (Y % p)/p - 0.5
d1 = np.abs((u + w)*np.sqrt(0.5)); d2 = np.abs((u - w)*np.sqrt(0.5))
alt = ((X//p + Y//p) % 2).astype(bool)
dia = np.where(alt, sm(0.06, 0.03, d1)*sm(0.3, 0.22, d2), sm(0.06, 0.03, d2)*sm(0.3, 0.22, d1))
slots = seams(8, 2, 3.5) * 0                    # (no through-holes: walkway reads solid from above)
frame = seams(2, 2, 6.0); wear = sm(0.55, 0.7, noise(2.2))
paint = C(0.22 + 0.06*mid, (1.0, 0.15, 0.1)); steel = C(0.32 + 0.1*fine, (0.9, 0.9, 0.92)); black = C(0.04 + 0.02*fine, (1, 1, 1))
expo = np.clip(dia*wear + 0.3*dia, 0, 1)[..., None]
alb = (paint*(1 - expo) + steel*expo)*(1 - frame[..., None]) + black*frame[..., None]
pbr("S3_Floor", alb, 1.2*dia + 0.1*fine + 0.8*frame, 2.5, np.clip(0.35 + 0.6*expo[..., 0] + 0.5*frame, 0, 1), 0.35 + 0.25*expo[..., 0])
# S3 wall: bulkhead plates, rivet rows, amber-black hazard band
pl = seams(2, 3, 3.0); rv = np.clip(1 - np.hypot((X % 32) - 16, np.minimum(Y % (N/3), N/3 - Y % (N/3)) - 12)/4.5, 0, 1)
hz = (Y < N*0.2); stripes = (((X + Y) % 128) < 64)
plate = C(0.1 + 0.05*mid + 0.03*fine, (1.0, 0.85, 0.85)) * (1 - 0.6*pl[..., None])
haz = np.where(stripes[..., None], C(0.75 + 0.1*fine, (1.0, 0.62, 0.1)), C(0.04 + 0.02*fine, (1, 1, 1)))
chip = sm(0.75, 0.82, noise(1.2))[..., None]
alb = np.where(hz[..., None], haz*(1 - chip) + C(0.3 + 0*fine, (0.9, 0.9, 0.9))*chip, plate) + C(0.25*rv, (1, 1, 1))
pbr("S3_Wall", alb, 0.2*mid - 1.4*pl + 1.2*rv, 3.0, np.where(hz, 0.15 + 0.7*chip[..., 0], 0.75), np.where(hz, 0.35, 0.45 + 0.1*fine))

# ---- S4 Obsidian Data Vault: polished obsidian tiles with indigo-silver circuit inlays
ts = seams(4, 4, 1.5); vein = sm(0.48, 0.5, noise(2.3))*(1 - sm(0.5, 0.52, noise(2.3)))
g = 32.0; gx, gy = (X % (N/4)) // g, (Y % (N/4)) // g
trace_r = RNG.random((N//int(g), N//int(g)))
tr = trace_r[(Y//g).astype(int) % trace_r.shape[0], (X//g).astype(int) % trace_r.shape[1]]
hor = (np.abs((Y % g) - g/2) < 1.2) & (tr < 0.35); ver = (np.abs((X % g) - g/2) < 1.2) & (tr > 0.7)
pads = (np.hypot((X % g) - g/2, (Y % g) - g/2) < 3.5) & ((tr < 0.12) | (tr > 0.9))
circ = (hor | ver | pads) & (ts < 0.1)
alb = C(0.02 + 0.015*big + 0.02*vein, (0.85, 0.85, 1.0)) + C(circ*0.35, (0.55, 0.5, 1.0)) + C(ts*0.4, (0.8, 0.82, 0.9))
pbr("S4_Floor", alb, -0.6*ts + 0.15*circ + 0.05*fine, 2.0, np.clip(0.2 + 0.8*circ + 0.8*ts, 0, 1), 0.9 - 0.15*ts)
# S4 wall: vertical server-matrix blades with LED grids (emission map)
cols = 8; colw = N/cols; cx = X % colw; slot = (cx > colw*0.12) & (cx < colw*0.88)
edge = (np.abs(cx - colw*0.12) < 2) | (np.abs(cx - colw*0.88) < 2)
led = slot & (np.hypot((cx % 16) - 8, (Y % 24) - 12) < 3.0)
on = RNG.random((N//24 + 1, N//16 + 1))[(Y//24).astype(int), (X//16).astype(int)]
colr = cellrand(cols, 1)
ledcol = np.where((colr > 0.5)[..., None], np.array([0.2, 0.85, 1.0]), np.array([0.65, 0.3, 1.0]))
emi = ledcol*(led & (on > 0.45))[..., None]*(0.5 + 0.5*on[..., None]) + ledcol*0.18*(edge[..., None])
hb = seams(1, 4, 2.0)
alb = C(0.04 + 0.03*np.where(slot, 0.4, 1.0) + 0.02*fine, (0.9, 0.9, 1.0))*(1 - 0.5*hb[..., None]) + emi*0.5
pbr("S4_Wall", alb, np.where(slot, -0.4, 0.0) - 0.8*hb + 0.4*led, 3.0, np.where(slot, 0.4, 0.9), np.where(slot, 0.6, 0.85), emi)

# ---- S5 Rainy Teal Containment: wet cold clinic concrete-slate
sj = seams(2, 2, 2.5); tone = cellrand(2, 2); rain = sm(0.62, 0.72, noise(2.5)); drip = noise(1.0, (0.05, 1.0))
v = 0.38 + 0.08*big + 0.04*fine - 0.05*tone
alb = C(v, (0.88, 0.96, 1.0))*(1 - 0.4*sj[..., None])*(1 - 0.25*rain[..., None])
pbr("S5_Floor", alb, 0.25*mid + 0.15*fine - 1.0*sj, 2.5, np.zeros((N, N)), 0.3 + 0.08*fine + 0.55*rain + 0.15*drip*rain)
# S5 wall: frosted lab steel panels framed by teal glass strips (faint emission)
ps = seams(2, 2, 3.0); frameT = (seams(2, 2, 10.0) > 0) & (ps < 0.5)
br = noise(1.2, (1.0, 0.04)); frost = noise(0.5)
alb = np.where(frameT[..., None], C(0.35 + 0*fine, (0.25, 0.85, 0.85)), C(0.62 + 0.06*br + 0.04*frost, (0.92, 0.97, 1.0)))*(1 - 0.7*ps[..., None])
emi = C(frameT*0.6, (0.15, 0.8, 0.8))
pbr("S5_Wall", alb, 0.1*br + 0.08*frost - 1.4*ps + 0.3*frameT, 3.0, np.where(frameT, 0.1, 0.8), np.where(frameT, 0.9, 0.42 + 0.08*br), emi)

# ---- shared prop trims: weathered bronze, dark machined metal
br = noise(1.6, (0.04, 1.0)); pat = sm(0.6, 0.75, noise(2.4))
alb = C(0.5 + 0.12*br, (0.8, 0.55, 0.28))*(1 - pat[..., None]*0.5) + C(pat*0.25, (0.2, 0.45, 0.38))
pbr("Bronze", alb, 0.2*br + 0.2*pat, 2.0, 1.0 - 0.7*pat, 0.6 - 0.35*pat)
ps = seams(4, 4, 2.0)
pbr("DarkMetal", C(0.1 + 0.04*mid + 0.02*fine, (0.92, 0.95, 1.0))*(1 - 0.6*ps[..., None]), 0.2*mid + 0.1*fine - 1.0*ps, 2.5, 0.85, 0.55 + 0.1*fine)
print("SECTOR_TEXTURES_DONE")
