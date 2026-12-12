# TheBond quad missile mech: procedural PBR textures (armour 2048 px, frame 1024 px). Seeded numpy noise only.
#   blender -b --factory-startup --python generate_qmm_textures.py -- <repo>
# Writes Assets/Models/Characters/MissileMech/Textures/T_QMM_{Armor,Frame}_{Albedo,Normal,MetallicSmoothness}.png
import bpy, numpy as np, os, sys
repo = sys.argv[sys.argv.index("--")+1]
OUT = os.path.join(repo, "Assets/Models/Characters/MissileMech/Textures"); os.makedirs(OUT, exist_ok=True)
RNG = np.random.default_rng(4040)

def make(N):
    Y, X = np.mgrid[0:N, 0:N].astype(float)
    def noise(beta=2.0, aniso=(1.0, 1.0)):
        w = RNG.standard_normal((N, N)); fy = np.fft.fftfreq(N)[:, None]*aniso[1]; fx = np.fft.fftfreq(N)[None, :]*aniso[0]
        f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0; s = np.real(np.fft.ifft2(np.fft.fft2(w)/f**(beta/2))); s -= s.min(); return s/s.max()
    def seams(cx, cy, w):
        px, py = N/cx, N/cy; dx = np.minimum(X % px, px - X % px); dy = np.minimum(Y % py, py - Y % py)
        return np.clip(1 - np.minimum(dx, dy)/w, 0, 1)
    return X, Y, noise, seams
def sm(e0, e1, x): t = np.clip((x-e0)/(e1-e0), 0, 1); return t*t*(3-2*t)
def normal(h, s):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1))*0.5*s; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0))*0.5*s
    l = np.sqrt(dx*dx + dy*dy + 1); return np.stack([-dx/l*0.5+0.5, dy/l*0.5+0.5, 1/l*0.5+0.5], -1)
def save(name, rgb, alpha=None):
    N = rgb.shape[0]; a = np.ones((N, N)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]
    im = bpy.data.images.new(name, N, N, alpha=True); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.astype(np.float32).ravel()); im.filepath_raw = os.path.join(OUT, name + ".png"); im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)
C = lambda v, c: v[..., None]*np.array(c, float)[None, None, :]
def pbr(name, alb, h, hs, met, smooth):
    N = alb.shape[0]
    save(name + "_Albedo", alb); save(name + "_Normal", normal(h, hs))
    save(name + "_MetallicSmoothness", np.stack([np.broadcast_to(met, (N, N))]*3, -1), smooth)

# Armour (2048): gunmetal plates, panel seams, bolt rows, chipped edges, amber hazard chevrons, stencil blocks
X, Y, noise, seams = make(2048); N = 2048
big, mid, fine = noise(2.5), noise(1.6), noise(0.6)
ps = seams(4, 4, 4.0); sub = seams(8, 4, 2.0)*0.5
c = np.minimum(X % 512, 512 - X % 512); r = np.minimum(Y % 512, 512 - Y % 512)
bolt = np.clip(1 - np.hypot(np.minimum(c, 512) - 28, r - 28)/8, 0, 1)
chev = (Y % 512 > 430) & (Y % 512 < 482) & (((X + Y) % 96) < 48) & ((X // 512) % 2 == 0)
sten = (Y % 512 > 60) & (Y % 512 < 84) & (X % 512 > 300) & (X % 512 < 470) & (((X // 14) % 3) != 2)
chip = sm(0.78, 0.84, noise(2.0))*(1 - ps)
v = (0.14 + 0.05*big + 0.02*fine)*(1 - 0.6*ps)*(1 - 0.3*sub)
alb = C(v, (0.88, 0.92, 0.98)) + C(0.4*chip, (1, 1, 1)) + C(0.05*bolt, (1, 1, 1))
alb = np.where(chev[..., None], C(0.7 + 0.1*fine, (1.0, 0.55, 0.08))*(1 - chip[..., None]) + C(0.4*chip, (1, 1, 1)), alb)
alb = np.where(sten[..., None], C(0.5 + 0*fine, (0.85, 0.85, 0.85)), alb)
pbr("T_QMM_Armor", alb, 0.25*big + 0.05*fine - 1.4*ps - 0.6*sub + 1.0*bolt - 0.2*chip, 4.0,
    np.where(chev, 0.1, 0.7) + 0.3*chip, 0.45 + 0.12*big - 0.25*ps + 0.25*chip)
# Frame (1024): dark machined graphite with ribbing (legs, actuators, tubes)
X, Y, noise, seams = make(1024); N = 1024
rib = np.sin(Y*np.pi/12)**2; fine = noise(0.7); mid = noise(1.8)
pbr("T_QMM_Frame", C(0.07 + 0.04*rib + 0.03*mid, (0.92, 0.95, 1.0)), 0.5*rib + 0.1*fine, 3.0, np.full((N, N), 0.75), 0.4 + 0.18*rib)
print("QMM_TEXTURES_DONE")
