# Readability pass on the floor/wall texture sets, applied IN PLACE (same file names, so Unity .meta GUIDs stay).
# Run once on the output of generate_bladerunner_textures.py:
#   blender -b --factory-startup --python relight_env_textures.py -- <repo>/Assets/Models/Environment/Textures
# - Albedo: value lifted ~25 % (v * 1.22 + 0.02) so dark floors stop swallowing characters; hue unchanged.
# - MetallicSmoothness alpha: contrast curve around 0.4 (x1.5) so dry areas get rougher (brighter, matte)
#   and wet puddles/run-off get sharper (up to 0.97), giving cleaner neon reflections.
import bpy, numpy as np, os, sys
d = sys.argv[sys.argv.index("--")+1]
SETS = ("Concrete", "Graphite")   # used by floor, detail floor, walls, corners, trims
def load(p):
    im = bpy.data.images.load(p); im.colorspace_settings.name = 'Non-Color'
    w, h = im.size; a = np.array(im.pixels[:], np.float32).reshape(h, w, 4); return im, a
def store(im, a, p):
    im.pixels.foreach_set(np.clip(a, 0, 1).ravel()); im.filepath_raw = p; im.file_format = 'PNG'; im.save()
report = {}
for s in SETS:
    p = os.path.join(d, f"T_Env_{s}_Albedo.png"); im, a = load(p); before = float(a[..., :3].mean())
    a[..., :3] = a[..., :3] * 1.22 + 0.02; store(im, a, p); report[s + " albedo mean"] = (round(before, 3), round(float(np.clip(a[..., :3], 0, 1).mean()), 3))
    p = os.path.join(d, f"T_Env_{s}_MetallicSmoothness.png"); im, a = load(p); sm = a[..., 3]; b = (float(sm.min()), float(sm.max()))
    a[..., 3] = np.clip(0.4 + (sm - 0.4) * 1.5, 0.05, 0.97); store(im, a, p)
    report[s + " smoothness range"] = (tuple(round(x, 3) for x in b), (round(float(a[..., 3].min()), 3), round(float(a[..., 3].max()), 3)))
print("RELIGHT>", report)
