# TheBond environment PBR textures: procedural, tileable, generated from seeded noise only (no external sources).
# Runs in Blender's bundled Python (numpy + bpy image writer):
#   blender -b --factory-startup --python generate_env_textures.py -- <out_dir>
# Output per set: _Albedo (RGB), _Normal (tangent space, OpenGL +Y), _MetallicSmoothness (R metallic, A smoothness), optional _Emission.
import bpy, numpy as np, os, sys
out_dir = sys.argv[sys.argv.index("--")+1]
os.makedirs(out_dir, exist_ok=True)
RNG = np.random.default_rng(20261212)

def noise(n, beta=2.0, aniso=(1.0, 1.0)):
    """Periodic (tileable) fractal noise in 0..1 via spectral filtering."""
    w = RNG.standard_normal((n, n))
    fy = np.fft.fftfreq(n)[:, None] * aniso[1]; fx = np.fft.fftfreq(n)[None, :] * aniso[0]
    f = np.sqrt(fx*fx + fy*fy); f[0, 0] = 1.0
    s = np.real(np.fft.ifft2(np.fft.fft2(w) / f**(beta/2)))
    s -= s.min(); return s / s.max()

def grid_lines(n, cells, width_px):
    """Distance-to-seam mask (1 on seam, 0 away) for a cells x cells panel grid; tileable."""
    c = np.arange(n) % (n // cells); d = np.minimum(c, n // cells - c)
    line = np.clip(1.0 - d / width_px, 0, 1)
    return np.maximum(line[None, :], line[:, None])

def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)  # rows go top->bottom in our arrays; flip Y for OpenGL convention
    l = np.sqrt(nx*nx + ny*ny + nz*nz)
    return np.stack([nx/l*0.5+0.5, ny/l*0.5+0.5, nz/l*0.5+0.5], -1)

def save(name, rgb, alpha=None):
    n = rgb.shape[0]
    a = np.ones((n, n)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), np.clip(a, 0, 1)[..., None]], -1)[::-1]  # Blender rows are bottom-up
    img = bpy.data.images.new(name, n, n, alpha=True)
    img.colorspace_settings.name = 'Non-Color'  # write values verbatim
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = os.path.join(out_dir, name + ".png"); img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)

def tint(v, col):
    return v[..., None] * np.array(col)[None, None, :]

# 01 concrete: dark cast panels, recessed seams with grime, low smoothness
n = 1024
base = 0.55*noise(n, 2.4) + 0.3*noise(n, 1.4) + 0.15*noise(n, 0.6)
seam = grid_lines(n, 2, 5.0)
grime = np.clip(noise(n, 3.0) * 1.3 - 0.35, 0, 1) * 0.5 + np.clip(grid_lines(n, 2, 40.0) - 0.2, 0, 1) * 0.25
pits = (noise(n, 0.3) > 0.82).astype(float) * 0.25
v = 0.44 * (0.82 + 0.3*base) * (1 - 0.55*grime) * (1 - 0.6*seam) * (1 - pits*0.5)
save("T_Env_Concrete_Albedo", tint(v, (0.92, 0.98, 1.0)))
save("T_Env_Concrete_Normal", normal_from_height(0.6*base - 1.2*seam - pits*0.4, 4.0))
save("T_Env_Concrete_MetallicSmoothness", np.zeros((n, n, 3)), 0.18 + 0.14*noise(n, 2.0) - 0.08*grime)

# 02 graphite: powder-coated panel, fine orange-peel, panel border groove
coat = noise(n, 0.8); broad = noise(n, 2.6)
border = grid_lines(n, 1, 6.0); ci = np.abs(np.minimum(np.arange(n), n - np.arange(n)) - 40); rivet_r = np.hypot(*np.meshgrid(ci, ci))  # 4 corner rivets
rivets = np.clip(1 - rivet_r / 9.0, 0, 1)
v = 0.25 * (0.9 + 0.12*broad + 0.05*coat) * (1 - 0.5*border)
save("T_Env_Graphite_Albedo", tint(v + 0.06*rivets, (0.86, 0.96, 1.0)))
save("T_Env_Graphite_Normal", normal_from_height(0.15*coat - 1.0*border + 0.8*rivets, 3.0))
gm = 0.35 + 0.15*rivets
save("T_Env_Graphite_MetallicSmoothness", np.stack([gm, gm, gm], -1), 0.42 + 0.08*broad - 0.15*border)

# 03 satin steel: horizontal brushing, bright and semi-glossy
brush = noise(n, 1.6, aniso=(0.04, 1.0)); fine = noise(n, 0.9, aniso=(0.02, 1.0))
v = 0.62 + 0.10*brush + 0.05*fine
save("T_Env_SatinSteel_Albedo", tint(v, (0.95, 0.98, 1.0)))
save("T_Env_SatinSteel_Normal", normal_from_height(0.4*fine, 2.0))
save("T_Env_SatinSteel_MetallicSmoothness", np.full((n, n, 3), 0.92), 0.70 + 0.10*brush - 0.06*fine)

# 07 gunmetal: dark brushed metal with sparse scratches and worn edges
brush = noise(n, 1.6, aniso=(0.05, 1.0)); wear = noise(n, 2.8)
sc = noise(n, 0.4, aniso=(0.01, 1.0)); scratches = np.clip((sc - 0.86) * 8, 0, 1)
sc2 = noise(n, 0.4, aniso=(1.0, 0.01)); scratches = np.maximum(scratches, np.clip((sc2 - 0.9) * 8, 0, 1))
v = 0.24 + 0.06*brush + 0.05*wear + 0.22*scratches
save("T_Env_Gunmetal_Albedo", tint(v, (0.9, 0.97, 1.0)))
save("T_Env_Gunmetal_Normal", normal_from_height(0.3*brush - 0.8*scratches, 2.0))
save("T_Env_Gunmetal_MetallicSmoothness", np.full((n, n, 3), 0.85), 0.62 + 0.08*brush - 0.2*wear*0.5 - 0.25*scratches)

# 06 dark glass: near-black teal, very smooth, faint smudges, dim data scanlines for emission
n = 512
smudge = noise(n, 2.8)
save("T_Env_DarkGlass_Albedo", tint(0.9 + 0.1*smudge, (0.07, 0.13, 0.16)))
save("T_Env_DarkGlass_Normal", normal_from_height(0.05*smudge, 1.0))
save("T_Env_DarkGlass_MetallicSmoothness", np.full((n, n, 3), 0.1), 0.95 - 0.2*np.clip(smudge-0.6, 0, 1))
rows = np.arange(n); scan = ((rows % 16) < 2).astype(float)[:, None] * np.ones((1, n))
blocks = (noise(n, 0.2, aniso=(0.05, 1.0)) > 0.55).astype(float)
save("T_Env_DarkGlass_Emission", np.stack([scan*blocks*0.6 + 0.05]*3, -1))

# 05 safety amber: hazard stripes (subtle dark diagonals) with matching emission mask
x, y = np.meshgrid(np.arange(n), np.arange(n))
stripe = (((x + y) % 128) < 64).astype(float)  # 45 degree, tileable at 512
wearA = noise(n, 2.4)
v = 0.72 + 0.15*wearA
save("T_Env_Hazard_Albedo", tint(v * (1 - 0.45*(1 - stripe)), (1.0, 1.0, 1.0)))
save("T_Env_Hazard_Normal", normal_from_height(0.2*stripe + 0.2*wearA, 1.5))
save("T_Env_Hazard_MetallicSmoothness", np.zeros((n, n, 3)), 0.5 + 0.1*wearA)
save("T_Env_Hazard_Emission", np.stack([0.25 + 0.75*stripe]*3, -1))

# 04/08 light strip: neutral diffuser panel with segment dividers; tinted cyan or purple by the material
seg = ((x % 64) < 4).astype(float)
glow = (1 - seg) * (0.85 + 0.15*noise(n, 1.5))
save("T_Env_LightStrip_Albedo", tint(0.8 - 0.5*seg, (1.0, 1.0, 1.0)))
save("T_Env_LightStrip_Normal", normal_from_height(-0.6*seg, 2.0))
save("T_Env_LightStrip_MetallicSmoothness", np.zeros((n, n, 3)), 0.75 - 0.4*seg)
save("T_Env_LightStrip_Emission", np.stack([glow]*3, -1))
print("TEXTURES_DONE")
