# Shared helpers for TheBond weapons and robots. 100 % original procedural geometry (Blender 5.3 bmesh), no external assets.
import bpy, bmesh, math, os
from mathutils import Vector, Matrix, Quaternion

DETAIL = {"bevel_bonus": 2, "cyl_scale": 1.6}   # global high-poly detail level

MAT_COLORS = {  # viewport stand-ins only; Unity URP materials of the same name replace them via externalObjects remap
    "M_Wpn_Gunmetal": (0.10, 0.11, 0.12), "M_Wpn_Polymer": (0.05, 0.05, 0.055), "M_Wpn_Steel": (0.62, 0.64, 0.66),
    "M_Wpn_GlowCyan": (0.2, 0.9, 1.0), "M_Wpn_GlowAmber": (1.0, 0.55, 0.1), "M_Wpn_BladeEdge": (0.85, 0.9, 0.95),
    "M_Wpn_GripWrap": (0.06, 0.06, 0.07),
    "M_Bot_Armor": (0.12, 0.13, 0.14), "M_Bot_Graphite": (0.06, 0.065, 0.07), "M_Bot_Joint": (0.03, 0.03, 0.035),
    "M_Bot_AmberGlow": (1.0, 0.5, 0.08), "M_Bot_RedGlow": (1.0, 0.12, 0.05), "M_Bot_Steel": (0.55, 0.57, 0.6),
}

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene; s.unit_settings.system = 'METRIC'; s.unit_settings.scale_length = 1.0

def mat(name):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); c = MAT_COLORS[name]; m.diffuse_color = (*c, 1); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (*c, 1)
    if "Glow" in name: b.inputs["Emission Color"].default_value = (*c, 1); b.inputs["Emission Strength"].default_value = 3.0
    return m

# ---------- bmesh primitives: each returns a BMesh in final position ----------
def b_box(mn, mx):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(mx) - Vector(mn), verts=bm.verts)
    bmesh.ops.translate(bm, vec=(Vector(mx) + Vector(mn)) / 2, verts=bm.verts); return bm

def b_cyl(p0, p1, r0, r1=None, seg=24, cap=True):
    """Cylinder/cone from p0 to p1."""
    p0, p1 = Vector(p0), Vector(p1); d = p1 - p0; seg = max(8, int(seg * DETAIL["cyl_scale"]))
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=cap, segments=seg, radius1=r0, radius2=r0 if r1 is None else r1, depth=d.length)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    bmesh.ops.transform(bm, matrix=Matrix.Translation((p0 + p1) / 2) @ q.to_matrix().to_4x4(), verts=bm.verts); return bm

def b_sphere(c, r, u=24, v=14):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    r = (r, r, r) if isinstance(r, (int, float)) else r
    bmesh.ops.scale(bm, vec=r, verts=bm.verts); bmesh.ops.translate(bm, vec=c, verts=bm.verts); return bm

def b_hull(pts):
    bm = bmesh.new(); vs = [bm.verts.new(p) for p in pts]; res = bmesh.ops.convex_hull(bm, input=vs)
    bmesh.ops.delete(bm, geom=list({g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)}), context="VERTS")
    return bm

def b_loft(sections, cap=True):
    """Loft closed polygon sections (lists of equal-length point lists)."""
    bm = bmesh.new(); rings = [[bm.verts.new(p) for p in s] for s in sections]; n = len(sections[0])
    for a, b in zip(rings, rings[1:]):
        for i in range(n): bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    if cap: bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm

def xf(bm, M):
    bmesh.ops.transform(bm, matrix=M, verts=bm.verts); return bm

def bevel(bm, w, seg=2, angle=30):
    """Bevel sharp edges for a smooth high-poly hard-surface look."""
    edges = [e for e in bm.edges if e.is_manifold and e.calc_face_angle(0) > math.radians(angle)]
    if edges: bmesh.ops.bevel(bm, geom=edges, offset=w, segments=seg, profile=0.5, affect='EDGES', clamp_overlap=True)
    return bm

class Part:
    """Accumulates bmesh pieces per material (and optional bone) into one object."""
    def __init__(self): self.pieces = []           # (bm, material, bone)
    def add(self, bm, material, bone=None, bev=0.0, seg=2):
        if bev > 0: bevel(bm, bev, seg + DETAIL["bevel_bonus"])
        self.pieces.append((bm, material, bone)); return bm

def box_uv(bm, tile):
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal; a = [abs(c) for c in n]
        for l in f.loops:
            p = l.vert.co
            if a[2] >= a[0] and a[2] >= a[1]: u, v = p.x * (1 if n.z >= 0 else -1), p.y
            elif a[0] >= a[1]: u, v = p.y * (-1 if n.x >= 0 else 1), p.z
            else: u, v = p.x * (1 if n.y < 0 else -1), p.z
            l[uv].uv = (u / tile, v / tile)

def build_object(name, part, col, tile, smooth_angle=35.0):
    """Join all pieces of a Part into one mesh object with material slots, box UVs and bone vertex groups."""
    mats = []; groups = []
    me = bpy.data.meshes.new(name); acc = bmesh.new()
    tmp = bpy.data.meshes.new("tmp")
    deform = acc.verts.layers.deform.verify()
    for bm, m, bone in part.pieces:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if m not in mats: mats.append(m)
        mi = mats.index(m)
        for f in bm.faces: f.material_index = mi
        bm.normal_update(); box_uv(bm, tile)
        bm.to_mesh(tmp); bm.free()
        start = len(acc.verts); acc.from_mesh(tmp)
        acc.verts.ensure_lookup_table()
        if bone is not None:
            if bone not in groups: groups.append(bone)
            gi = groups.index(bone)
            for v in acc.verts[start:]: v[deform][gi] = 1.0
    bpy.data.meshes.remove(tmp)
    acc.to_mesh(me); acc.free()
    for m in mats: me.materials.append(mat(m))
    o = bpy.data.objects.new(name, me); col.objects.link(o)
    for g in groups: o.vertex_groups.new(name=g)
    for p in me.polygons: p.use_smooth = True
    # sharp edges above angle keep hard-surface creases; weighted normals give smooth bevel shading
    bpy.context.view_layer.objects.active = o
    wn = o.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL"); wn.keep_sharp = True
    with bpy.context.temp_override(object=o, active_object=o):
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth_angle))
        bpy.ops.object.modifier_apply(modifier="WeightedNormal")
    return o

def tri_count(objs):
    return sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs if o.type == 'MESH')

def bounds(objs):
    ws = [o.matrix_world @ v.co for o in objs if o.type == 'MESH' for v in o.data.vertices]
    return [round(min(w[i] for w in ws), 4) for i in range(3)], [round(max(w[i] for w in ws), 4) for i in range(3)]

def export_fbx(path, objs, anim=False, rig=False):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'ARMATURE'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=not rig,
        use_mesh_modifiers=True, mesh_smooth_type='OFF', use_tspace=False, add_leaf_bones=False, primary_bone_axis='Y',
        secondary_bone_axis='X', use_armature_deform_only=True, armature_nodetype='NULL',
        bake_anim=anim, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=anim,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, embed_textures=False, use_custom_props=False)
