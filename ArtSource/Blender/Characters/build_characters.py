"""TheBond - simple low-poly character blockouts.

Procedurally builds the four first-pass character models from primitives,
saves one .blend per character and exports one FBX per character.

Run (Blender 5.x, background):
  blender -b --factory-startup --python build_characters.py -- <repo_root> [names...]
  blender -b --factory-startup --python build_characters.py -- <repo_root> --uv-only <names...>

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
    "M_AmberGlow": ((1.0, 0.55, 0.10), 0.0, 0.3, 3.0),
    "M_MagentaGlow": ((1.0, 0.05, 0.65), 0.0, 0.3, 4.0),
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


def blade(name, a, b, tip, thick, material):
    """Thin triangular blade (prism) through the points a, b (root edge) and tip."""
    import bmesh
    a, b, tip = Vector(a), Vector(b), Vector(tip)
    n = (b - a).cross(tip - a).normalized() * (thick / 2)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    top = [bm.verts.new(p + n) for p in (a, b, tip)]
    bot = [bm.verts.new(p - n) for p in (a, b, tip)]
    bm.faces.new(top)
    bm.faces.new(list(reversed(bot)))
    for i in range(3):
        j = (i + 1) % 3
        bm.faces.new((top[j], top[i], bot[i], bot[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    return _finish(o, material, name)


# --------------------------------------------------------------------------
# Characters (all face -Y)
# --------------------------------------------------------------------------
def build_operative():
    """Female corporate operative, pass 2, ~1.76 m.

    Sharp 6-sided long coat, high collar, angled shoulder pads, glowing visor.
    Right arm (-X in Blender = +X in Unity) is raised in a one-handed aim pose.
    Right-hand weapon socket: Blender (-0.19, -0.45, 1.27) = Unity (0.19, 1.27, 0.45).
    Place WPN_Handgun's pivot there with zero rotation; its muzzle then points +Z.
    """
    for s, x in (("L", 0.1), ("R", -0.1)):
        box(f"Boot_{s}", (0.11, 0.25, 0.16), (x, -0.03, 0.08), "M_Gunmetal")
        cone(f"Leg_{s}", 0.055, 0.08, 0.16, 0.92, "M_Graphite", xy=(x, 0), verts=6)
        box(f"KneePad_{s}", (0.09, 0.04, 0.09), (x, -0.075, 0.50), "M_Gunmetal")
    cone("Coat", 0.30, 0.18, 0.40, 1.04, "M_Graphite", verts=6, sy=0.70)
    box("Belt", (0.36, 0.25, 0.05), (0, 0, 1.0), "M_SteelTrim")
    cone("Torso", 0.15, 0.20, 1.0, 1.40, "M_Graphite", verts=6, sy=0.68)
    box("ChestPlate", (0.26, 0.06, 0.16), (0, -0.115, 1.26), "M_Gunmetal")
    for s, x in (("L", 1), ("R", -1)):
        box(f"ShoulderPad_{s}", (0.15, 0.20, 0.06), (0.215 * x, 0, 1.42), "M_Gunmetal",
            rot=(0, math.radians(18) * x, 0))
    cone("Collar", 0.10, 0.125, 1.38, 1.52, "M_Gunmetal", verts=6)
    cone("Neck", 0.045, 0.045, 1.44, 1.54, "M_Skin")
    ball("Head", 0.105, (0, 0, 1.62), "M_Skin", scale=(0.9, 1.0, 1.15))
    ball("Hair", 0.115, (0, 0.02, 1.65), "M_Hair", scale=(0.95, 0.95, 1.0))
    box("Visor", (0.20, 0.035, 0.032), (0, -0.09, 1.625), "M_WeaponGlow")
    limb("Ponytail", (0, 0.09, 1.67), (0, 0.18, 1.40), 0.045, 0.015, "M_Hair", verts=6)
    # right arm: aim pose, hand forward at chest height
    limb("UpperArm_R", (-0.22, 0, 1.38), (-0.21, -0.22, 1.33), 0.05, 0.043, "M_Graphite")
    limb("Forearm_R", (-0.21, -0.22, 1.33), (-0.19, -0.42, 1.28), 0.043, 0.036, "M_Graphite")
    box("Glove_R", (0.06, 0.09, 0.08), (-0.19, -0.45, 1.27), "M_Gunmetal")
    # left arm: relaxed at the side
    limb("UpperArm_L", (0.22, 0, 1.38), (0.27, 0.01, 1.10), 0.05, 0.043, "M_Graphite")
    limb("Forearm_L", (0.27, 0.01, 1.10), (0.29, -0.03, 0.85), 0.043, 0.036, "M_Graphite")
    box("Glove_L", (0.06, 0.08, 0.09), (0.295, -0.035, 0.80), "M_Gunmetal")


def build_companion():
    """Male digital companion, pass 2, ~1.87 m incl. halo.

    Square tapered limbs, V-shaped torso outlined in cyan, floating shoulder
    plates and a vertical halo ring behind the head (reads from above).
    """
    sq = math.radians(45)
    for s, x in (("L", 0.11), ("R", -0.11)):
        cone(f"Leg_{s}", 0.03, 0.085, 0.06, 0.92, "M_CompanionShell", xy=(x, 0), verts=4, rot_z=sq)
        box(f"Foot_{s}", (0.08, 0.18, 0.06), (x, -0.03, 0.03), "M_CompanionShell")
        box(f"LegLine_{s}", (0.015, 0.015, 0.55), (x, -0.042, 0.55), "M_CyanGlow")
    box("Pelvis", (0.30, 0.20, 0.12), (0, 0, 0.96), "M_CompanionShell")
    cone("Torso", 0.19, 0.34, 1.0, 1.47, "M_CompanionShell", verts=4, sy=0.55, rot_z=sq)
    for s, x in (("L", 1), ("R", -1)):
        limb(f"TorsoEdge_{s}", (0.134 * x, -0.074, 1.0), (0.24 * x, -0.132, 1.47), 0.012, 0.012,
             "M_CyanGlow", verts=4)
    box("CoreNode", (0.10, 0.03, 0.10), (0, -0.115, 1.32), "M_CyanGlow", rot=(0, math.radians(45), 0))
    ring("CollarRing", 0.10, 0.012, (0, 0, 1.49), "M_CyanGlow", seg=12)
    for s, x in (("L", 1), ("R", -1)):
        box(f"ShoulderPlate_{s}", (0.12, 0.16, 0.07), (0.31 * x, 0, 1.46), "M_Graphite",
            rot=(0, math.radians(12) * x, 0))
        limb(f"UpperArm_{s}", (0.29 * x, 0, 1.40), (0.33 * x, 0, 1.12), 0.055, 0.048, "M_CompanionShell", verts=4)
        limb(f"Forearm_{s}", (0.33 * x, 0, 1.12), (0.35 * x, -0.05, 0.86), 0.048, 0.04, "M_CompanionShell", verts=4)
        box(f"ArmLine_{s}", (0.015, 0.015, 0.22), (0.34 * x, -0.06, 0.99), "M_CyanGlow")
        box(f"Hand_{s}", (0.06, 0.08, 0.09), (0.355 * x, -0.055, 0.80), "M_Graphite")
    cone("Neck", 0.05, 0.045, 1.47, 1.57, "M_Graphite", verts=6)
    ico("Head", 0.12, (0, 0, 1.67), "M_CompanionShell", sub=1, scale=(0.9, 1.0, 1.12))
    box("VisorBand", (0.21, 0.05, 0.035), (0, -0.09, 1.68), "M_CyanGlow")
    ring("Halo", 0.17, 0.01, (0, 0.07, 1.70), "M_CyanGlow", rot=(math.radians(90), 0, 0), seg=16)


def build_robot():
    """Physical corporate security robot, pass 2, ~2.0 m, 1.4 m wide.

    Wide diamond torso, big tilted amber pauldrons, head sunk between them,
    wide red visor, amber forearm bands, twin exhaust stacks on the back.
    """
    sq = math.radians(45)
    for s, x in (("L", 1), ("R", -1)):
        box(f"Foot_{s}", (0.24, 0.38, 0.13), (0.21 * x, -0.05, 0.065), "M_Gunmetal")
        box(f"Shin_{s}", (0.18, 0.20, 0.46), (0.21 * x, 0, 0.36), "M_Graphite")
        box(f"KneeGuard_{s}", (0.20, 0.09, 0.18), (0.21 * x, -0.12, 0.58), "M_AmberPaint")
        box(f"Thigh_{s}", (0.20, 0.22, 0.34), (0.20 * x, 0, 0.78), "M_Gunmetal")
    box("Pelvis", (0.56, 0.32, 0.18), (0, 0, 1.0), "M_Graphite")
    cone("Torso", 0.40, 0.62, 1.08, 1.76, "M_Gunmetal", verts=4, sy=0.60, rot_z=sq)
    box("ChestStripe", (0.62, 0.04, 0.08), (0, -0.24, 1.55), "M_AmberPaint")
    box("ChestLight", (0.16, 0.04, 0.08), (0, -0.215, 1.33), "M_RedGlow")
    box("Backpack", (0.44, 0.20, 0.40), (0, 0.28, 1.50), "M_Graphite")
    for s, x in (("L", 1), ("R", -1)):
        limb(f"Exhaust_{s}", (0.14 * x, 0.33, 1.55), (0.14 * x, 0.33, 1.95), 0.045, 0.045, "M_Gunmetal", verts=6)
        box(f"ExhaustCap_{s}", (0.10, 0.10, 0.03), (0.14 * x, 0.33, 1.965), "M_AmberPaint")
        box(f"ShoulderPad_{s}", (0.32, 0.42, 0.22), (0.53 * x, 0, 1.74), "M_AmberPaint",
            rot=(0, math.radians(10) * x, 0))
        box(f"ShoulderLight_{s}", (0.05, 0.03, 0.10), (0.53 * x, -0.215, 1.74), "M_RedGlow")
        box(f"UpperArm_{s}", (0.16, 0.17, 0.34), (0.55 * x, 0, 1.44), "M_Graphite")
        box(f"Forearm_{s}", (0.24, 0.27, 0.40), (0.57 * x, -0.03, 1.06), "M_Gunmetal")
        box(f"ForearmBand_{s}", (0.25, 0.28, 0.05), (0.57 * x, -0.03, 1.20), "M_AmberPaint")
        box(f"ForearmLight_{s}", (0.03, 0.02, 0.18), (0.57 * x, -0.175, 1.03), "M_RedGlow")
        box(f"Fist_{s}", (0.20, 0.21, 0.18), (0.57 * x, -0.04, 0.77), "M_Graphite")
    box("Head", (0.32, 0.28, 0.20), (0, -0.09, 1.86), "M_Gunmetal")
    box("Visor", (0.28, 0.03, 0.06), (0, -0.235, 1.87), "M_RedGlow")
    box("HeadCrest", (0.06, 0.24, 0.04), (0, -0.08, 1.98), "M_AmberPaint")


def build_digital_enemy():
    """Abstract digital security entity, pass 2, ~2.1 m. Floats above a ground glyph.

    Tall crown spike and two swept horns give a claw/V silhouette; three orbit
    rings and six shards widen it; large glowing eye on the core.
    """
    sq = math.radians(45)
    ring("GroundRing", 0.45, 0.02, (0, 0, 0.03), "M_PurpleGlow", seg=12)
    ring("GroundRingInner", 0.26, 0.015, (0, 0, 0.03), "M_PurpleGlow", seg=8)
    cone("Spike", 0.0, 0.24, 0.35, 1.0, "M_PurpleDark", verts=4, rot_z=sq)
    ico("Core", 0.30, (0, 0, 1.22), "M_PurpleDark", sub=1)
    ball("Eye", 0.12, (0, -0.26, 1.24), "M_PurpleGlow", scale=(1.0, 0.5, 0.7), seg=8, rings=4)
    cone("Crown", 0.24, 0.0, 1.44, 2.10, "M_PurpleDark", verts=4, rot_z=sq)
    for s, x in (("L", 1), ("R", -1)):
        limb(f"Horn_{s}", (0.22 * x, 0, 1.35), (0.55 * x, 0.02, 1.85), 0.06, 0.0, "M_PurpleDark", verts=4)
    ring("OrbitA", 0.60, 0.025, (0, 0, 1.22), "M_PurpleGlow", rot=(math.radians(70), 0, math.radians(20)))
    ring("OrbitB", 0.60, 0.025, (0, 0, 1.22), "M_PurpleGlow", rot=(math.radians(70), 0, math.radians(-50)))
    ring("OrbitC", 0.72, 0.02, (0, 0, 1.15), "M_PurpleGlow", seg=20)
    for i in range(6):
        a = math.radians(30 + i * 60)
        shard(f"Shard_{i}", 0.09, 0.34, (0.82 * math.cos(a), 0.82 * math.sin(a), 1.0 + 0.18 * (i % 2)),
              "M_PurpleGlow")


def build_digital_fast():
    """Fast digital hunter, ~1.45 m long, 1.3 m span. Floats; lowest body point at 0.6 m.

    Narrow dart fuselage with a long nose, swept razor wings with magenta leading
    edges, forward canards, a dorsal blade and a ventral spike. A small chevron glyph
    on the ground (pivot) shows its position and heading from the top-down camera.
    """
    z = 0.95
    # ground chevron glyph, pointing forward (-Y)
    for s, x in (("L", 1), ("R", -1)):
        limb(f"Glyph_{s}", (0, -0.30, 0.02), (0.22 * x, 0.05, 0.02), 0.012, 0.012, "M_MagentaGlow", verts=4)
    # fuselage: long nose + tapering tail
    limb("Nose", (0, -0.05, z), (0, -0.80, z - 0.02), 0.13, 0.0, "M_PurpleDark", verts=4)
    limb("Tail", (0, -0.05, z), (0, 0.55, z + 0.03), 0.13, 0.035, "M_PurpleDark", verts=4)
    box("EyeSlit", (0.13, 0.05, 0.025), (0, -0.42, z + 0.065), "M_MagentaGlow", rot=(math.radians(-5), 0, 0))
    limb("Thruster", (0, 0.55, z + 0.03), (0, 0.68, z + 0.03), 0.05, 0.0, "M_MagentaGlow", verts=6)
    for s, x in (("L", 1), ("R", -1)):
        # swept main wing with a slight dihedral
        blade(f"Wing_{s}", (0.07 * x, -0.20, z), (0.07 * x, 0.38, z), (0.65 * x, 0.58, z + 0.10), 0.025, "M_PurpleDark")
        limb(f"WingEdge_{s}", (0.08 * x, -0.21, z + 0.005), (0.66 * x, 0.57, z + 0.105), 0.014, 0.006, "M_MagentaGlow", verts=4)
        # forward canard
        blade(f"Canard_{s}", (0.06 * x, -0.48, z - 0.01), (0.06 * x, -0.28, z - 0.01), (0.30 * x, -0.22, z - 0.06), 0.02, "M_PurpleDark")
        limb(f"CanardEdge_{s}", (0.06 * x, -0.49, z - 0.005), (0.31 * x, -0.23, z - 0.055), 0.01, 0.004, "M_PurpleGlow", verts=4)
    blade("DorsalFin", (0, 0.05, z + 0.08), (0, 0.48, z + 0.06), (0, 0.62, z + 0.42), 0.02, "M_PurpleDark")
    limb("DorsalEdge", (0, 0.05, z + 0.09), (0, 0.62, z + 0.43), 0.008, 0.004, "M_MagentaGlow", verts=4)
    blade("VentralSpike", (0, -0.12, z - 0.08), (0, 0.22, z - 0.08), (0, 0.16, 0.60), 0.02, "M_PurpleDark")


def build_physical_bolt():
    """Player projectile, ~0.16 m. Centred pivot, nose points -Y (Unity +Z)."""
    limb("Tail", (0, 0.08, 0), (0, 0.05, 0), 0.004, 0.018, "M_AmberGlow", verts=6)
    limb("Body", (0, 0.05, 0), (0, -0.04, 0), 0.018, 0.022, "M_AmberGlow", verts=6)
    limb("Tip", (0, -0.04, 0), (0, -0.08, 0), 0.022, 0.0, "M_WeaponGlow", verts=6)


def build_digital_shard():
    """Partner auto-attack projectile, ~0.23 m. Centred pivot, nose points -Y (Unity +Z)."""
    limb("Front", (0, 0, 0), (0, -0.115, 0), 0.035, 0.0, "M_CyanGlow", verts=4)
    limb("Back", (0, 0, 0), (0, 0.07, 0), 0.035, 0.0, "M_CyanGlow", verts=4)
    limb("FragA", (0, 0.095, 0), (0, 0.075, 0), 0.015, 0.0, "M_CyanGlow", verts=4)
    limb("FragB", (0, 0.095, 0), (0, 0.115, 0), 0.015, 0.0, "M_CyanGlow", verts=4)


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
    "CHR_EnemyDigital_Fast": build_digital_fast,
    "WPN_Handgun": build_handgun,
    "VFX_PhysicalBolt": build_physical_bolt,
    "VFX_DigitalShard": build_digital_shard,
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

    box_uvs(obj, TILE_M.get(name, 1.0))
    blend_path, fbx_path = paths(name, repo)
    bpy.ops.wm.save_as_mainfile(filepath=blend_path, compress=True)
    export_fbx(fbx_path)
    d = obj.dimensions
    print(f"BUILT {name} dims=({d.x:.3f},{d.y:.3f},{d.z:.3f}) "
          f"tris={sum(len(p.vertices) - 2 for p in obj.data.polygons)} "
          f"mats={[m.name for m in obj.data.materials]}")


# metres covered by one UV tile (one texture repeat) per model; textures are tileable
TILE_M = {"CHR_Operative": 0.5, "CHR_EnemyRobot": 0.6, "WPN_Handgun": 0.25, "CHR_EnemyDigital_Fast": 0.5}


def box_uvs(obj, tile_m=1.0):
    """Replace all UVs with one clean world-space box projection (tileable textures).

    Each face is projected along its dominant normal axis, so texel density is the
    same everywhere (1 UV unit = tile_m metres) and panels/stripes stay straight.
    """
    import bmesh
    me = obj.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bm = bmesh.new()
    bm.from_mesh(me)
    uv = bm.loops.layers.uv.active
    mw = obj.matrix_world
    for f in bm.faces:
        nrm = mw.to_3x3() @ f.normal
        a = [abs(c) for c in nrm]
        for lp in f.loops:
            p = mw @ lp.vert.co
            if a[2] >= a[0] and a[2] >= a[1]:
                u, v = p.x * (1 if nrm.z >= 0 else -1), p.y
            elif a[0] >= a[1]:
                u, v = p.y * (-1 if nrm.x >= 0 else 1), p.z
            else:
                u, v = p.x * (1 if nrm.y < 0 else -1), p.z
            lp[uv].uv = (u / tile_m, v / tile_m)
    bm.to_mesh(me)
    bm.free()


def paths(name, repo):
    blend_dir = os.path.join(repo, "ArtSource", "Blender", "Characters")
    fbx_dir = os.path.join(repo, "Assets", "Models", "Characters")
    os.makedirs(blend_dir, exist_ok=True)
    os.makedirs(fbx_dir, exist_ok=True)
    return os.path.join(blend_dir, name + ".blend"), os.path.join(fbx_dir, name + ".fbx")


def uv_only(name, repo):
    """Open the saved .blend, add box UVs, save and re-export. Geometry is untouched."""
    blend_path, fbx_path = paths(name, repo)
    bpy.ops.wm.open_mainfile(filepath=blend_path)
    obj = bpy.data.objects[name]
    box_uvs(obj, TILE_M.get(name, 1.0))
    bpy.ops.wm.save_mainfile(compress=True)
    export_fbx(fbx_path)
    d = obj.dimensions
    print(f"UV {name} dims=({d.x:.4f},{d.y:.4f},{d.z:.4f}) uv_layers={[l.name for l in obj.data.uv_layers]} "
          f"mats={[m.name for m in obj.data.materials]}")


def export_fbx(fbx_path):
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


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    repo = argv[0]
    rest = argv[1:]
    if rest and rest[0] == "--uv-only":
        for n in rest[1:]:
            uv_only(n, repo)
        return
    for n in rest or list(CHARACTERS):
        build_one(n, repo)


if __name__ == "__main__":
    main()
