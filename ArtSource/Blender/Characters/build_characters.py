"""TheBond - simple low-poly character blockouts.

Procedurally builds the four first-pass character models from primitives,
saves one .blend per character and exports one FBX per character.

Run (Blender 5.x, background):
  blender -b --factory-startup --python build_characters.py -- <repo_root> [names...]

Conventions
  * metres, 1 Blender unit = 1 m = 1 Unity unit
  * Z up, character faces -Y in Blender (= +Z forward in Unity after export)
  * origin / pivot at the feet (0, 0, 0), all transforms applied
  * one joined mesh object per character, flat shaded, simple materials
"""
import math
import os
import sys

import bpy
from mathutils import Vector

# --------------------------------------------------------------------------
# Palette
# --------------------------------------------------------------------------
PALETTE = {
    # name: (base rgb, metallic, roughness, emission strength)
    "M_Graphite": ((0.035, 0.037, 0.042), 0.2, 0.6, 0.0),
    "M_Gunmetal": ((0.11, 0.12, 0.13), 0.8, 0.35, 0.0),
    "M_SteelTrim": ((0.45, 0.47, 0.50), 0.7, 0.3, 0.0),
    "M_Skin": ((0.62, 0.43, 0.33), 0.0, 0.6, 0.0),
    "M_Hair": ((0.03, 0.02, 0.018), 0.0, 0.5, 0.0),
    "M_CompanionShell": ((0.05, 0.08, 0.10), 0.3, 0.45, 0.0),
    "M_CyanGlow": ((0.0, 0.85, 1.0), 0.0, 0.3, 3.0),
    "M_AmberPaint": ((0.90, 0.42, 0.03), 0.3, 0.45, 0.0),
    "M_RedGlow": ((1.0, 0.05, 0.02), 0.0, 0.3, 4.0),
    "M_PurpleDark": ((0.08, 0.03, 0.14), 0.4, 0.4, 0.0),
    "M_PurpleGlow": ((0.55, 0.10, 1.0), 0.0, 0.3, 4.0),
    "M_WeaponGlow": ((0.85, 0.95, 1.0), 0.0, 0.3, 2.0),
}


def mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    rgb, metal, rough, emit = PALETTE[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1.0)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    if emit > 0:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*rgb, 1.0)  # viewport / workbench colour
    return m


# --------------------------------------------------------------------------
# Primitive helpers (every helper returns the new object, transforms applied)
# --------------------------------------------------------------------------
PARTS = []


def _finish(obj, material, name):
    obj.name = name
    obj.data.materials.clear()
    obj.data.materials.append(mat(material))
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    PARTS.append(obj)
    return obj


def box(name, size, loc, material, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    return _finish(o, material, name)


def cone(name, r_bottom, r_top, z0, z1, material, xy=(0, 0), verts=8, sy=1.0, rot_z=0.0):
    bpy.ops.mesh.primitive_cone_add(
        vertices=verts, radius1=r_bottom, radius2=r_top, depth=z1 - z0,
        location=(xy[0], xy[1], (z0 + z1) / 2), rotation=(0, 0, rot_z))
    o = bpy.context.active_object
    if rot_z:  # bake the spin first so the depth squash stays axis-aligned
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    o.scale = (1, sy, 1)
    return _finish(o, material, name)


def limb(name, p0, p1, r0, r1, material, verts=8):
    """Tapered cylinder from p0 (radius r0) to p1 (radius r1)."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    bpy.ops.mesh.primitive_cone_add(
        vertices=verts, radius1=r0, radius2=r1, depth=d.length,
        location=(p0 + p1) / 2)
    o = bpy.context.active_object
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return _finish(o, material, name)


def ball(name, r, loc, material, scale=(1, 1, 1), seg=8, rings=6):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=r, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, material, name)


def ico(name, r, loc, material, sub=1, scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=r, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return _finish(o, material, name)


def ring(name, major, minor, loc, material, rot=(0, 0, 0), seg=16, minor_seg=4):
    bpy.ops.mesh.primitive_torus_add(
        major_segments=seg, minor_segments=minor_seg, major_radius=major,
        minor_radius=minor, location=loc, rotation=rot)
    return _finish(bpy.context.active_object, material, name)


def shard(name, r, h, loc, material, rot=(0, 0, 0)):
    """Double pyramid (octahedron-like) crystal."""
    bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=r, radius2=0, depth=h / 2,
                                    location=(loc[0], loc[1], loc[2] + h / 4), rotation=rot)
    _finish(bpy.context.active_object, material, name + "_a")
    bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=r, radius2=0, depth=h / 2,
                                    location=(loc[0], loc[1], loc[2] - h / 4),
                                    rotation=(rot[0] + math.pi, rot[1], rot[2]))
    return _finish(bpy.context.active_object, material, name + "_b")


# --------------------------------------------------------------------------
# Characters (all face -Y)
# --------------------------------------------------------------------------
def build_operative():
    """Female corporate operative, ~1.75 m. Long coat silhouette, ponytail."""
    for s, x in (("L", 0.1), ("R", -0.1)):
        box(f"Boot_{s}", (0.11, 0.24, 0.12), (x, -0.03, 0.06), "M_Gunmetal")
        cone(f"Leg_{s}", 0.055, 0.08, 0.12, 0.90, "M_Graphite", xy=(x, 0))
        box(f"KneePad_{s}", (0.09, 0.04, 0.10), (x, -0.07, 0.50), "M_Gunmetal")
    cone("Coat", 0.27, 0.17, 0.52, 1.02, "M_Graphite", sy=0.72)
    box("Belt", (0.34, 0.24, 0.05), (0, 0, 1.0), "M_SteelTrim")
    cone("Torso", 0.15, 0.19, 1.0, 1.40, "M_Graphite", sy=0.68)
    box("ChestPlate", (0.28, 0.06, 0.17), (0, -0.115, 1.25), "M_Gunmetal")
    for s, x in (("L", 1), ("R", -1)):
        box(f"Shoulder_{s}", (0.12, 0.17, 0.08), (0.2 * x, 0, 1.40), "M_Gunmetal")
        limb(f"UpperArm_{s}", (0.22 * x, 0, 1.38), (0.27 * x, 0.0, 1.10), 0.05, 0.043, "M_Graphite")
        limb(f"Forearm_{s}", (0.27 * x, 0.0, 1.10), (0.29 * x, -0.04, 0.84), 0.043, 0.036, "M_Graphite")
        box(f"Glove_{s}", (0.06, 0.08, 0.09), (0.295 * x, -0.045, 0.79), "M_Gunmetal")
    cone("Collar", 0.09, 0.07, 1.39, 1.48, "M_Gunmetal")
    cone("Neck", 0.045, 0.045, 1.44, 1.53, "M_Skin")
    ball("Head", 0.105, (0, 0, 1.61), "M_Skin", scale=(0.9, 1.0, 1.15))
    ball("Hair", 0.115, (0, 0.02, 1.64), "M_Hair", scale=(0.95, 0.95, 1.0))
    box("Visor", (0.15, 0.03, 0.03), (0, -0.095, 1.62), "M_SteelTrim")
    limb("Ponytail", (0, 0.09, 1.66), (0, 0.17, 1.40), 0.045, 0.015, "M_Hair", verts=6)


def build_companion():
    """Male digital companion, ~1.82 m. Broad, angular, cyan circuit lines."""
    for s, x in (("L", 0.12), ("R", -0.12)):
        box(f"Foot_{s}", (0.12, 0.26, 0.10), (x, -0.03, 0.05), "M_CompanionShell")
        cone(f"Leg_{s}", 0.065, 0.09, 0.10, 0.92, "M_CompanionShell", xy=(x, 0), verts=6)
        box(f"LegLine_{s}", (0.02, 0.02, 0.6), (x, -0.075, 0.5), "M_CyanGlow")
    box("Pelvis", (0.36, 0.22, 0.14), (0, 0, 0.95), "M_CompanionShell")
    cone("Torso", 0.16, 0.25, 1.0, 1.46, "M_CompanionShell", verts=6, sy=0.62)
    box("ChestLine", (0.03, 0.03, 0.34), (0, -0.14, 1.22), "M_CyanGlow")
    box("CoreNode", (0.10, 0.03, 0.10), (0, -0.145, 1.34), "M_CyanGlow", rot=(0, math.radians(45), 0))
    for s, x in (("L", 1), ("R", -1)):
        box(f"Shoulder_{s}", (0.14, 0.18, 0.09), (0.25 * x, 0, 1.45), "M_Graphite")
        limb(f"UpperArm_{s}", (0.27 * x, 0, 1.42), (0.32 * x, 0, 1.12), 0.058, 0.05, "M_CompanionShell", verts=6)
        limb(f"Forearm_{s}", (0.32 * x, 0, 1.12), (0.34 * x, -0.05, 0.85), 0.05, 0.042, "M_CompanionShell", verts=6)
        box(f"ArmLine_{s}", (0.02, 0.02, 0.22), (0.33 * x, -0.07, 0.98), "M_CyanGlow")
        box(f"Hand_{s}", (0.07, 0.09, 0.10), (0.345 * x, -0.055, 0.79), "M_Graphite")
    cone("Neck", 0.055, 0.05, 1.46, 1.56, "M_Graphite", verts=6)
    ico("Head", 0.12, (0, 0, 1.66), "M_CompanionShell", sub=1, scale=(0.92, 1.0, 1.12))
    box("VisorBand", (0.2, 0.05, 0.035), (0, -0.09, 1.67), "M_CyanGlow")
    box("CrestLine", (0.02, 0.2, 0.02), (0, 0.0, 1.795), "M_CyanGlow")


def build_robot():
    """Physical corporate security robot, ~2.05 m. Bulky, hunched, amber/red."""
    for s, x in (("L", 1), ("R", -1)):
        box(f"Foot_{s}", (0.22, 0.36, 0.12), (0.2 * x, -0.04, 0.06), "M_Gunmetal")
        box(f"Shin_{s}", (0.16, 0.18, 0.46), (0.2 * x, 0, 0.35), "M_Graphite")
        box(f"KneeGuard_{s}", (0.18, 0.08, 0.16), (0.2 * x, -0.11, 0.56), "M_AmberPaint")
        box(f"Thigh_{s}", (0.18, 0.2, 0.36), (0.19 * x, 0, 0.78), "M_Gunmetal")
    box("Pelvis", (0.52, 0.30, 0.18), (0, 0, 1.0), "M_Graphite")
    cone("Torso", 0.37, 0.54, 1.08, 1.72, "M_Gunmetal", verts=4, sy=0.62, rot_z=math.radians(45))
    box("ChestStripe", (0.50, 0.04, 0.07), (0, -0.215, 1.52), "M_AmberPaint")
    box("ChestLight", (0.10, 0.04, 0.10), (0, -0.195, 1.33), "M_RedGlow")
    box("Backpack", (0.40, 0.18, 0.38), (0, 0.24, 1.48), "M_Graphite")
    for s, x in (("L", 1), ("R", -1)):
        box(f"ShoulderPad_{s}", (0.26, 0.36, 0.20), (0.48 * x, 0, 1.70), "M_AmberPaint")
        box(f"UpperArm_{s}", (0.15, 0.16, 0.36), (0.50 * x, 0, 1.40), "M_Graphite")
        box(f"Forearm_{s}", (0.21, 0.24, 0.38), (0.52 * x, -0.03, 1.03), "M_Gunmetal")
        box(f"ForearmLight_{s}", (0.03, 0.02, 0.18), (0.52 * x, -0.16, 1.05), "M_RedGlow")
        box(f"Fist_{s}", (0.17, 0.18, 0.16), (0.52 * x, -0.04, 0.76), "M_Graphite")
    box("Neck", (0.16, 0.14, 0.10), (0, -0.04, 1.77), "M_Graphite")
    box("Head", (0.30, 0.26, 0.20), (0, -0.07, 1.90), "M_Gunmetal")
    box("SensorBar", (0.24, 0.03, 0.05), (0, -0.205, 1.91), "M_RedGlow")
    box("Antenna", (0.02, 0.02, 0.14), (0.1, 0.0, 2.05), "M_AmberPaint")


def build_digital_enemy():
    """Abstract digital security entity, ~2.0 m. Floating core, rings, shards."""
    ring("GroundRing", 0.42, 0.02, (0, 0, 0.03), "M_PurpleGlow", seg=12)
    cone("Spike", 0.0, 0.22, 0.28, 0.95, "M_PurpleDark", verts=6)
    ico("Core", 0.30, (0, 0, 1.20), "M_PurpleDark", sub=1)
    ball("Eye", 0.09, (0, -0.25, 1.22), "M_PurpleGlow", scale=(1.0, 0.5, 0.7), seg=8, rings=4)
    cone("Crown", 0.22, 0.0, 1.42, 2.0, "M_PurpleDark", verts=6)
    ring("OrbitA", 0.55, 0.025, (0, 0, 1.20), "M_PurpleGlow", rot=(math.radians(70), 0, math.radians(20)))
    ring("OrbitB", 0.55, 0.025, (0, 0, 1.20), "M_PurpleGlow", rot=(math.radians(70), 0, math.radians(-50)))
    for i in range(4):
        a = math.radians(45 + i * 90)
        shard(f"Shard_{i}", 0.08, 0.32, (0.72 * math.cos(a), 0.72 * math.sin(a), 1.05 + 0.12 * (i % 2)),
              "M_PurpleGlow")


def build_handgun():
    """Futuristic handgun for the operative, ~0.23 m long.

    Pivot (0,0,0) = centre of the grip where the palm sits.
    Muzzle points -Y in Blender (= +Z forward in Unity), top of slide is +Z (= +Y up).
    """
    box("Slide", (0.032, 0.20, 0.038), (0, -0.065, 0.047), "M_Gunmetal")
    box("SlideTop", (0.022, 0.15, 0.010), (0, -0.07, 0.069), "M_Graphite")
    box("Frame", (0.028, 0.17, 0.024), (0, -0.05, 0.018), "M_Graphite")
    box("Grip", (0.030, 0.042, 0.105), (0, 0.006, -0.030), "M_Graphite", rot=(math.radians(-16), 0, 0))
    box("GripPlate", (0.034, 0.030, 0.070), (0, 0.008, -0.030), "M_Gunmetal", rot=(math.radians(-16), 0, 0))
    box("TriggerGuard", (0.010, 0.050, 0.008), (0, -0.045, -0.012), "M_Graphite")
    box("GuardFront", (0.010, 0.008, 0.025), (0, -0.068, 0.000), "M_Graphite")
    box("Trigger", (0.006, 0.008, 0.020), (0, -0.033, 0.000), "M_SteelTrim")
    limb("Muzzle", (0, -0.165, 0.050), (0, -0.185, 0.050), 0.011, 0.009, "M_SteelTrim", verts=8)
    limb("EnergyCell", (0.019, -0.01, 0.045), (0.019, -0.06, 0.045), 0.009, 0.009, "M_SteelTrim", verts=6)
    box("GlowStrip_L", (0.003, 0.10, 0.006), (0.0165, -0.105, 0.052), "M_WeaponGlow")
    box("GlowStrip_R", (0.003, 0.10, 0.006), (-0.0165, -0.105, 0.052), "M_WeaponGlow")
    box("RearSight", (0.020, 0.008, 0.010), (0, 0.028, 0.078), "M_Graphite")
    box("FrontSight", (0.006, 0.008, 0.008), (0, -0.155, 0.077), "M_WeaponGlow")


CHARACTERS = {
    "CHR_Operative": build_operative,
    "CHR_Companion": build_companion,
    "CHR_EnemyRobot": build_robot,
    "CHR_EnemyDigital": build_digital_enemy,
    "WPN_Handgun": build_handgun,
}


# --------------------------------------------------------------------------
# Build / save / export
# --------------------------------------------------------------------------
def build_one(name, repo):
    PARTS.clear()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0

    CHARACTERS[name]()

    # join all parts into one mesh object with origin at the feet
    bpy.ops.object.select_all(action="DESELECT")
    for p in PARTS:
        p.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0]
    bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name + "_Mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.shade_flat()

    blend_dir = os.path.join(repo, "ArtSource", "Blender", "Characters")
    fbx_dir = os.path.join(repo, "Assets", "Models", "Characters")
    os.makedirs(blend_dir, exist_ok=True)
    os.makedirs(fbx_dir, exist_ok=True)
    blend_path = os.path.join(blend_dir, name + ".blend")
    fbx_path = os.path.join(fbx_dir, name + ".fbx")

    bpy.ops.wm.save_as_mainfile(filepath=blend_path, compress=True)
    bpy.ops.export_scene.fbx(
        filepath=fbx_path,
        use_selection=False,
        object_types={"MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="AUTO",
    )
    d = obj.dimensions
    print(f"BUILT {name} dims=({d.x:.3f},{d.y:.3f},{d.z:.3f}) "
          f"tris={sum(len(p.vertices) - 2 for p in obj.data.polygons)} "
          f"mats={[m.name for m in obj.data.materials]}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    repo = argv[0]
    names = argv[1:] or list(CHARACTERS)
    for n in names:
        build_one(n, repo)


if __name__ == "__main__":
    main()
