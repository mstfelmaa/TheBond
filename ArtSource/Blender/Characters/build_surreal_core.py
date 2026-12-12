"""TheBond - partner "SurrealCore": abstract digital consciousness (original procedural model).

A layered, faceted luminous neural core inside three nested astrolabe rings, framed by a sculptural
pair of swept, ridged Capricorn-style horns, a crescent cradle and a curling sea-goat tail, with
prismatic shards in orbit. Not a human body.

blender -b --factory-startup --python build_surreal_core.py -- <repo_root>

Output
  ArtSource/Blender/Characters/CHR_Partner_SurrealCore.blend
  Assets/Models/Characters/CHR_Partner_SurrealCore.fbx
Conventions
  * 1 unit = 1 m, root pivot on the ground (0, 0, 0), faces -Y in Blender (= +Z in Unity)
  * six child meshes - Core, Ring_Inner, Ring_Mid, Ring_Outer, Capricorn_Crest, Orbit_Shards -
    each with its pivot at the core centre (Unity (0, 1.35, 0)), zero rotation and scale 1,
    so code can spin the rings, tilt the crest and pulse the core independently
  * body spans ~1.1 m x 1.1 m, Unity Y 0.70 .. 2.05
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

REPO = sys.argv[sys.argv.index("--") + 1]
CORE_Z = 1.35
FBX = os.path.join(REPO, "Assets", "Models", "Characters", "CHR_Partner_SurrealCore.fbx")
BLEND = os.path.join(REPO, "ArtSource", "Blender", "Characters", "CHR_Partner_SurrealCore.blend")

PALETTE = {  # name: (rgb, metallic, roughness, emission)
    "SC_Obsidian": ((0.02, 0.022, 0.026), 0.1, 0.15, 0.0),
    "SC_Platinum": ((0.86, 0.80, 0.68), 1.0, 0.32, 0.0),
    "SC_IceCyan": ((0.55, 0.92, 1.0), 0.0, 0.2, 4.0),
    "SC_Pearl": ((1.0, 0.95, 0.88), 0.0, 0.2, 3.5),
}


def mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    rgb, metal, rough, emit = PALETTE[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*rgb, 1)
        b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*rgb, 1)
    return m


class Builder:
    """Accumulates geometry for one object (local coordinates around the core centre)."""

    def __init__(self, name, mats):
        self.name = name
        self.bm = bmesh.new()
        self.mats = mats

    def mi(self, m):
        return self.mats.index(m)

    def add_bm(self, other, m, matrix=None):
        if matrix is not None:
            bmesh.ops.transform(other, matrix=matrix, verts=other.verts)
        me = bpy.data.meshes.new("tmp")
        other.to_mesh(me)
        other.free()
        for p in me.polygons:
            p.material_index = self.mi(m)
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)

    def finish(self, smooth=False):
        me = bpy.data.meshes.new(self.name + "_Mesh")
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(mat(m))
        for p in me.polygons:
            p.use_smooth = smooth
        o = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(o)
        o.location = (0, 0, CORE_Z)
        return o


def tube(path, radius_fn, sides=10, cap=True):
    """Tube along a list of points; radius_fn(t) with t in [0, 1]. Returns (bm, per-ring t)."""
    bm = bmesh.new()
    rings = []
    n = len(path)
    prev_nrm = None
    for i, p in enumerate(path):
        t = i / (n - 1)
        tan = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        ref = Vector((0, 0, 1)) if abs(tan.z) < 0.9 else Vector((1, 0, 0))
        nrm = tan.cross(ref).normalized() if prev_nrm is None else (prev_nrm - tan * prev_nrm.dot(tan)).normalized()
        prev_nrm = nrm
        bin_ = tan.cross(nrm)
        r = radius_fn(t)
        rings.append([bm.verts.new(p + (nrm * math.cos(a) + bin_ * math.sin(a)) * r)
                      for a in (2 * math.pi * k / sides for k in range(sides))])
    faces = []
    for i in range(n - 1):
        for k in range(sides):
            faces.append(bm.faces.new((rings[i][k], rings[i][(k + 1) % sides], rings[i + 1][(k + 1) % sides], rings[i + 1][k])))
    if cap:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm, faces, sides


def band_ring(R, width, height, segs=64):
    """Flat astrolabe band (rectangular section) around local Z."""
    bm = bmesh.new()
    prof = [(R - width / 2, -height / 2), (R + width / 2, -height / 2), (R + width / 2, height / 2), (R - width / 2, height / 2)]
    rings = []
    for k in range(segs):
        a = 2 * math.pi * k / segs
        c, s = math.cos(a), math.sin(a)
        rings.append([bm.verts.new((r * c, r * s, z)) for r, z in prof])
    for k in range(segs):
        A, B = rings[k], rings[(k + 1) % segs]
        for j in range(4):
            bm.faces.new((A[j], A[(j + 1) % 4], B[(j + 1) % 4], B[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def box_bm(size, center=(0, 0, 0), rot_z=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    m = Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, "Z") @ Matrix.Diagonal((*size, 1))
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
    return bm


def bipyramid(length, width, sides=4):
    bm = bmesh.new()
    top = bm.verts.new((0, 0, length / 2))
    bot = bm.verts.new((0, 0, -length / 2))
    mid = [bm.verts.new((width * math.cos(2 * math.pi * k / sides), width * math.sin(2 * math.pi * k / sides), length * 0.08))
           for k in range(sides)]
    for k in range(sides):
        a, b = mid[k], mid[(k + 1) % sides]
        bm.faces.new((a, b, top))
        bm.faces.new((b, a, bot))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


# ------------------------------------------------------------------ objects
def build_core():
    b = Builder("Core", ["SC_Pearl", "SC_IceCyan", "SC_Platinum"])
    inner = bmesh.new()
    bmesh.ops.create_icosphere(inner, subdivisions=2, radius=0.12)
    b.add_bm(inner, "SC_Pearl")
    # faceted luminous shell: separated, inset triangular plates
    shell = bmesh.new()
    bmesh.ops.create_icosphere(shell, subdivisions=1, radius=0.19)
    plates = bmesh.new()
    for f in shell.faces:
        c = f.calc_center_median()
        vs = [plates.verts.new(c + (v.co - c) * 0.80) for v in f.verts]
        n = c.normalized() * 0.012
        vs2 = [plates.verts.new(v.co - n) for v in vs]
        plates.faces.new(vs)
        plates.faces.new(list(reversed(vs2)))
        for i in range(3):
            j = (i + 1) % 3
            plates.faces.new((vs[j], vs[i], vs2[i], vs2[j]))
    shell.free()
    bmesh.ops.recalc_face_normals(plates, faces=plates.faces[:])
    b.add_bm(plates, "SC_IceCyan")
    # neural lattice: thin struts on a larger icosahedral cage
    cage = bmesh.new()
    bmesh.ops.create_icosphere(cage, subdivisions=1, radius=0.235)
    for e in cage.edges:
        p0, p1 = e.verts[0].co.copy(), e.verts[1].co.copy()
        st, _, _ = tube([p0, p1], lambda t: 0.0055, sides=5)
        b.add_bm(st, "SC_Platinum")
    cage.free()
    return b.finish(smooth=False)


def build_ring(name, R, width, height, tilt, ticks, marker_every):
    b = Builder(name, ["SC_Platinum", "SC_Obsidian", "SC_IceCyan"])
    b.add_bm(band_ring(R, width, height), "SC_Platinum")
    b.add_bm(band_ring(R - width / 2 - 0.004, 0.006, height * 0.55), "SC_Obsidian")  # engraved inner band
    for k in range(ticks):
        a = 2 * math.pi * k / ticks
        big = k % marker_every == 0
        size = (0.026 if big else 0.014, 0.010 if big else 0.006, height * (1.25 if big else 0.7))
        c = Vector((math.cos(a), math.sin(a), 0)) * (R + width / 2 + size[0] / 2 - 0.002)
        b.add_bm(box_bm(size, c, a), "SC_IceCyan" if big else "SC_Obsidian")
    o = b.finish()
    o.data.transform(tilt)  # tilt baked into the mesh: the object keeps a zero rotation
    return o


def build_crest():
    b = Builder("Capricorn_Crest", ["SC_Obsidian", "SC_Platinum"])
    # twin swept, ridged horns (sculptural Capricorn motif)
    for sx in (1, -1):
        path = []
        # a circular arc in a plane leaning back: rises from the core's side, sweeps out to
        # +-0.44 m, then curves back in over the core - together the horns frame it like a lyre
        c = Vector((sx * 0.10, 0.12, 0.30))
        u = Vector((sx, 0.0, 0.0))
        v = Vector((0.0, 0.45, 0.89)).normalized()
        for i in range(48):
            t = i / 47
            ph = math.radians(-60 + 170 * t)
            path.append(c + (u * math.cos(ph) + v * math.sin(ph)) * 0.38)

        def rad(t):
            ridge = max(0.0, math.sin(t * math.pi * 10)) ** 6
            return (0.052 * (1 - t) ** 0.8 + 0.006) * (1 + 0.16 * ridge)

        hb, faces, sides = tube(path, rad, sides=10)
        for fi, f in enumerate(faces):  # platinum ridge bands
            t = (fi // sides) / 47
            f.material_index = 1 if max(0.0, math.sin(t * math.pi * 10)) ** 6 > 0.35 else 0
        me = bpy.data.meshes.new("tmp")
        hb.to_mesh(me)
        hb.free()
        b.bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    # crescent cradle below the core (celestial arc), tapered at both ends
    path = []
    for i in range(40):
        t = i / 39
        a = math.radians(205 + 130 * t)
        path.append(Matrix.Rotation(math.radians(-28), 4, "X") @ Vector((0.36 * math.cos(a), 0.0, -0.04 + 0.36 * math.sin(a))))
    cb, _, _ = tube(path, lambda t: 0.004 + 0.030 * math.sin(t * math.pi) ** 0.9, sides=8)
    b.add_bm(cb, "SC_Platinum")
    # curling sea-goat tail sweeping down to the lowest point (~0.70 m)
    path = []
    for i in range(40):
        t = i / 39
        y = 0.04 + 0.20 * math.sin(t * math.pi) - 0.16 * t ** 3
        z = -0.20 - 0.44 * math.sin(t * math.pi * 0.5)
        path.append(Vector((0.0, y, z)))
    tb, _, _ = tube(path, lambda t: 0.042 * (1 - t) ** 0.7 + 0.005, sides=8)
    b.add_bm(tb, "SC_Obsidian")
    tip = path[-1]
    for sx in (1, -1):  # fish-tail fins
        fin = bmesh.new()
        v0 = fin.verts.new(tip)
        v1 = fin.verts.new(tip + Vector((sx * 0.11, -0.05, 0.02)))
        v2 = fin.verts.new(tip + Vector((sx * 0.05, -0.02, 0.07)))
        v0b = fin.verts.new(tip + Vector((0, 0.008, 0)))
        v1b = fin.verts.new(v1.co + Vector((0, 0.008, 0)))
        v2b = fin.verts.new(v2.co + Vector((0, 0.008, 0)))
        fin.faces.new((v0, v1, v2))
        fin.faces.new((v2b, v1b, v0b))
        for a, bb, c, d in ((v0, v1, v1b, v0b), (v1, v2, v2b, v1b), (v2, v0, v0b, v2b)):
            fin.faces.new((a, bb, c, d))
        bmesh.ops.recalc_face_normals(fin, faces=fin.faces[:])
        b.add_bm(fin, "SC_Platinum")
    return b.finish(smooth=True)


def build_shards():
    b = Builder("Orbit_Shards", ["SC_IceCyan", "SC_Pearl"])
    for k in range(9):
        a = 2 * math.pi * k / 9 + 0.2
        r = 0.44 + 0.05 * (k % 2)
        z = -0.28 + 0.56 * ((k * 5) % 9) / 8
        length = 0.13 + 0.05 * ((k * 7) % 3) / 2
        m = (Matrix.Translation((r * math.cos(a), r * math.sin(a), z)) @ Matrix.Rotation(a, 4, "Z")
             @ Matrix.Rotation(math.radians(18 * ((k % 3) - 1)), 4, "X"))
        b.add_bm(bipyramid(length, 0.032), "SC_Pearl" if k % 3 == 0 else "SC_IceCyan", m)
    return b.finish()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    objs = [
        build_core(),
        build_ring("Ring_Inner", 0.30, 0.020, 0.030, Matrix.Rotation(math.radians(20), 4, "Z") @ Matrix.Rotation(math.radians(64), 4, "X"), 24, 6),
        build_ring("Ring_Mid", 0.40, 0.022, 0.034, Matrix.Rotation(math.radians(-35), 4, "Z") @ Matrix.Rotation(math.radians(-52), 4, "Y"), 36, 9),
        build_ring("Ring_Outer", 0.505, 0.024, 0.036, Matrix.Rotation(math.radians(12), 4, "X"), 48, 12),
        build_crest(),
        build_shards(),
    ]
    for o in objs:  # clean UVs
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.02)
        bpy.ops.object.mode_set(mode="OBJECT")
    lo = Vector((1e9,) * 3)
    hi = Vector((-1e9,) * 3)
    for o in objs:
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
        print("PART", o.name, "tris", sum(len(p.vertices) - 2 for p in o.data.polygons), [m.name for m in o.data.materials])
    print("BOUNDS x %.3f..%.3f y %.3f..%.3f z %.3f..%.3f" % (lo.x, hi.x, lo.y, hi.y, lo.z, hi.z))
    bpy.ops.wm.save_as_mainfile(filepath=BLEND, compress=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=FBX, use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, mesh_smooth_type="FACE", bake_anim=False)
    print("SURREAL_OK", FBX)


main()
