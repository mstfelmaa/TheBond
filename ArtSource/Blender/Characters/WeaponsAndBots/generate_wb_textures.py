# Procedural PBR textures for TheBond weapons (1024 px) and robots (2048 px). Seeded numpy noise only; no external images.
#   blender -b --factory-startup --python generate_wb_textures.py -- <repo>
# Writes Assets/Models/Characters/Weapons/Textures/T_Wpn_* and Assets/Models/Characters/Robots/Textures/T_Bot_*
# Each set: _Albedo (sRGB), _Normal (tangent, OpenGL +Y), _MetallicSmoothness (R metallic, A smoothness).
import bpy, numpy as np, os, sys
repo = sys.argv[sys.argv.index("--")+1]
WT = os.path.join(repo, "Assets/Models/Characters/Weapons/Textures"); RT = os.path.join(repo, "Assets/Models/Characters/Robots/Textures")
os.makedirs(WT, exist_ok=True); os.makedirs(RT, exist_ok=True)
RNG = np.random.default_rng(1982)

def noise(n, beta=2.0, aniso=(1.0, 1.0)):
    w = RNG.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None] * aniso[1]; fx = np.fft.fftfreq(n)[None, :] * aniso[0]
    f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(w) / f**(beta/2))); s -= s.min(); return s / s.max()
def smooth(e0, e1, x): t = np.clip((x-e0)/(e1-e0), 0, 1); return t*t*(3-2*t)
def lines(n, cells, width):
    c = np.arange(n) % (n // cells); d = np.minimum(c, n // cells - c).astype(float); return np.clip(1 - d/width, 0, 1)
def normal(h, s):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1))*0.5*s; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0))*0.5*s
    nx, ny, nz = -dx, dy, np.ones_like(h); l = np.sqrt(nx*nx+ny*ny+nz*nz)
    return np.stack([nx/l*0.5+0.5, ny/l*0.5+0.5, nz/l*0.5+0.5], -1)
def save(d, name, rgb, alpha=None):
    n = rgb.shape[0]; a = np.ones((n, n)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    im = bpy.data.images.new(name, n, n, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(d, name + ".png"); im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)
tint = lambda v, c: v[..., None]*np.array(c)[None, None, :]
grey = lambda v: np.stack([v]*3, -1)
def pbr(d, name, alb, h, hs, met, sm):
    save(d, name + "_Albedo", alb); save(d, name + "_Normal", normal(h, hs)); save(d, name + "_MetallicSmoothness", grey(met), sm)

# ---------------- weapons, 1024 ----------------
n = 1024
# gunmetal: fine machining marks, micro scratches, edge-wear speckle
brush = noise(n, 1.5, (0.03, 1.0)); fine = noise(n, 0.8, (0.02, 1.0)); wear = noise(n, 2.6)
scr = np.maximum(smooth(0.88, 0.93, noise(n, 0.35, (0.01, 1.0))), smooth(0.9, 0.95, noise(n, 0.35, (1.0, 0.012))))
v = 0.16 + 0.05*brush + 0.03*wear + 0.25*scr
pbr(WT, "T_Wpn_Gunmetal", tint(v, (0.92, 0.96, 1.0)), 0.3*brush + 0.1*fine - 0.6*scr, 2.5, np.full((n, n), 0.9), 0.58 + 0.1*brush - 0.2*scr - 0.08*wear)
# polymer: stippled grip texture, matte
stip = noise(n, 0.15); blot = noise(n, 2.2)
pbr(WT, "T_Wpn_Polymer", tint(0.07 + 0.03*blot + 0.02*stip, (1.0, 1.0, 1.04)), 0.8*stip, 5.0, np.zeros((n, n)), 0.22 + 0.08*blot - 0.1*stip)
# steel (platinum trim): bright brushed, glossy
brush = noise(n, 1.6, (0.04, 1.0))
pbr(WT, "T_Wpn_Steel", tint(0.66 + 0.08*brush, (0.96, 0.98, 1.0)), 0.25*brush, 1.5, np.full((n, n), 0.95), 0.78 + 0.08*brush)
# grip wrap: diagonal diamond cord wrap (katana tsuka style), original pattern
y, x = np.mgrid[0:n, 0:n].astype(float); per = 128.0
u = ((x + y) % per)/per; w = ((x - y) % per)/per
cord = np.maximum(np.clip(1 - np.abs(u - 0.5)*4.2, 0, 1), np.clip(1 - np.abs(w - 0.5)*4.2, 0, 1))
diamond = 1 - cord
pbr(WT, "T_Wpn_GripWrap", tint(0.05 + 0.1*cord + 0.02*noise(n, 1.0), (1.0, 0.98, 1.0)) + tint(0.03*diamond, (0.2, 0.6, 0.7)),
    cord + 0.15*noise(n, 0.6), 4.0, np.zeros((n, n)), 0.25 + 0.2*diamond)

# ---------------- robots, 2048 ----------------
n = 2048
base = noise(n, 2.4); fine = noise(n, 0.7); wear = noise(n, 2.0)
panel = np.maximum(lines(n, 4, 4.0)[None, :], lines(n, 4, 4.0)[:, None])      # 4 x 4 armour panels per tile
sub = np.maximum(lines(n, 8, 2.0)[None, :]*(np.arange(n)[:, None] % 512 < 256), lines(n, 8, 2.0)[:, None]*(np.arange(n)[None, :] % 512 >= 256))*0.6
c = np.arange(n) % (n // 4); ci = np.minimum(np.abs(c - 36), np.abs(c - (n//4 - 36)))
bolts = np.clip(1 - np.hypot(*np.meshgrid(ci, ci))/9.0, 0, 1)
chip = smooth(0.78, 0.84, wear) * (1 - panel)                                  # chipped paint reveals bright metal
stripe = (((np.arange(n)[:, None] + np.arange(n)[None, :]) % 256) < 128) * ((np.arange(n)[:, None] % 512) < 40)   # small hazard bands
v = (0.13 + 0.05*base + 0.015*fine) * (1 - 0.6*panel) * (1 - 0.3*sub) + 0.35*chip + 0.05*bolts
alb = tint(v, (0.9, 0.95, 1.0)) + tint(stripe*0.25*(1 - chip), (0.9, 0.45, 0.05))
pbr(RT, "T_Bot_Armor", alb, 0.2*base + 0.06*fine - 1.4*panel - 0.6*sub + 0.9*bolts - 0.2*chip, 4.0,
    0.65 + 0.3*chip, 0.48 + 0.12*base - 0.25*panel + 0.25*chip)
# graphite under-structure: dense machined ribs
rib = (np.sin(np.arange(n)[:, None]*np.pi/16)**2) * np.ones((1, n))
pbr(RT, "T_Bot_Graphite", tint(0.07 + 0.04*rib + 0.03*base, (0.92, 0.96, 1.0)), 0.5*rib + 0.1*fine, 3.0, np.full((n, n), 0.7), 0.42 + 0.15*rib)
# joint rubber / cabling
cab = (np.sin(np.arange(n)[None, :]*np.pi/24)**2) * np.ones((n, 1))
pbr(RT, "T_Bot_Joint", tint(0.035 + 0.03*cab + 0.02*fine, (1.0, 1.0, 1.0)), 0.7*cab + 0.2*fine, 3.0, np.zeros((n, n)), 0.3 + 0.15*cab)
print("WB_TEXTURES_DONE")
