"""TheBond - small procedural geometry kit shared by the boss and hazard builders (original code, no assets).

Every part is accumulated as plain vertex/face lists (data API only, no bpy.ops.mesh in loops) and turned
into one mesh object with `Part.build`. Conventions used by the callers:
  * 1 unit = 1 m, Z up, the model faces -Y in Blender (= +Z in Unity after the FBX axis conversion)
  * a model's left side is Blender +X (= Unity -X)
  * UVs are object-space box projections, 1 UV unit = 1 m, so tiled PBR maps keep one texel density
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def basis(side, fwd, up, origin):
    """4x4 matrix whose local X/Y/Z axes are side/fwd/up, placed at origin."""
    m = Matrix((side, fwd, up)).transposed().to_4x4()
    m.translation = origin
    return m


def look(origin, direction, roll_up=Z):
    """Matrix whose local +Z points along direction (for cylinders / cones)."""
    d = Vector(direction).normalized()
    side = d.cross(roll_up)
    if side.length < 1e-4:
        side = d.cross(X)
    side.normalize()
    up = side.cross(d).normalized()
    return basis(side, up, d, Vector(origin))


def bezier(p0, p1, p2, p3, n):
    pts = []
    for i in range(n):
        t = i / (n - 1)
        a = 1 - t
        pts.append(p0 * a ** 3 + p1 * 3 * a * a * t + p2 * 3 * a * t * t + p3 * t ** 3)
    return pts


def resample(pts, n):
    """Arc-length resample of a polyline to n points; returns (points, total length)."""
    d = [0.0]
    for a, b in zip(pts, pts[1:]):
        d.append(d[-1] + (b - a).length)
    total = d[-1]
    out, j = [], 0
    for i in range(n):
        s = total * i / (n - 1)
        while j < len(d) - 2 and d[j + 1] < s:
            j += 1
        seg = max(d[j + 1] - d[j], 1e-9)
        out.append(pts[j].lerp(pts[j + 1], (s - d[j]) / seg))
    return out, total


class Spine:
    """Planar (YZ) curve with frames: T tangent, S = +X side, U = T x S (dorsal)."""

    def __init__(self, pts):
        self.p, self.length = resample(pts, 400)

    def at(self, s):
        s = min(max(s, 0.0), self.length)
        f = s / self.length * (len(self.p) - 1)
        i = min(int(f), len(self.p) - 2)
        p = self.p[i].lerp(self.p[i + 1], f - i)
        t = (self.p[i + 1] - self.p[i]).normalized()
        u = t.cross(X).normalized()
        return p, t, X.copy(), u


def ring(p, s, u, rx, ry, n, a0=0.0, a1=2 * math.pi, closed=True, belly=1.0):
    pts = []
    cnt = n if closed else n
    for i in range(cnt):
        a = a0 + (a1 - a0) * i / (n if closed else n - 1)
        c, sn = math.cos(a), math.sin(a)
        k = belly if sn < 0 else 1.0
        pts.append(p + s * (c * rx) + u * (sn * ry * k))
    return pts


class Part:
    def __init__(self, name):
        self.name = name
        self.v, self.f, self.mi, self.mats = [], [], [], []

    # ------------------------------------------------------------------ raw
    def _m(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def add(self, verts, faces, mat):
        o, k = len(self.v), self._m(mat)
        self.v.extend(Vector(v) for v in verts)
        for fc in faces:
            self.f.append(tuple(i + o for i in fc))
            self.mi.append(k)

    def add_bm(self, bm, mat, M=None):
        bm.verts.index_update()
        vs = [(M @ v.co) if M is not None else v.co.copy() for v in bm.verts]
        self.add(vs, [[v.index for v in f.verts] for f in bm.faces], mat)
        bm.free()

    # ------------------------------------------------------------------ primitives
    def box(self, size, M, mat, bevel=0.0, segs=2):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        for v in bm.verts:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
        if bevel > 0:
            bmesh.ops.bevel(bm, geom=bm.verts[:] + bm.edges[:], offset=min(bevel, min(size) * 0.45),
                            offset_type="OFFSET", segments=segs, profile=0.5, affect="EDGES", clamp_overlap=True)
        self.add_bm(bm, mat, M)

    def cyl(self, r1, r2, depth, segs, M, mat, bevel=0.0, bsegs=1):
        """Capped cylinder / frustum along local Z, centred."""
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=depth)
        if bevel > 0:
            edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6]
            bmesh.ops.bevel(bm, geom=edges, offset=bevel, offset_type="OFFSET", segments=bsegs, profile=0.5,
                            affect="EDGES", clamp_overlap=True)
        self.add_bm(bm, mat, M)

    def cone(self, r, h, segs, M, mat):
        """Spike: base ring at local z=0, tip at z=h."""
        vs = [Vector((r * math.cos(2 * math.pi * i / segs), r * math.sin(2 * math.pi * i / segs), 0)) for i in range(segs)]
        vs += [Vector((0, 0, h))]
        faces = [(i, (i + 1) % segs, segs) for i in range(segs)] + [tuple(reversed(range(segs)))]
        self.add([M @ v for v in vs], faces, mat)

    def sphere(self, r, useg, vseg, M, mat, scale=(1, 1, 1)):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=useg, v_segments=vseg, radius=r)
        for v in bm.verts:
            v.co = Vector((v.co.x * scale[0], v.co.y * scale[1], v.co.z * scale[2]))
        self.add_bm(bm, mat, M)

    def loft(self, rings, mat, closed=True, cap0=True, cap1=True, strip_caps=False):
        """Quads between consecutive rings (all the same length). strip_caps: caps for a shell section
        whose ring is an outer arc followed by the inner arc reversed (concave cross-section)."""
        n = len(rings[0])
        verts = [p for r in rings for p in r]
        faces = []
        span = n if closed else n - 1
        for j in range(len(rings) - 1):
            for i in range(span):
                a, b = j * n + i, j * n + (i + 1) % n
                faces.append((a, b, b + n, a + n))
        for cap, base in ((cap0, 0), (cap1, (len(rings) - 1) * n)):
            if not cap:
                continue
            if strip_caps:
                h = n // 2
                for i in range(h - 1):
                    faces.append((base + i, base + i + 1, base + n - 2 - i, base + n - 1 - i))
            else:
                faces.append(tuple(base + i for i in range(n)))
        self.add(verts, faces, mat)

    def tube(self, pts, radii, n, mat, rx_scale=1.0, belly=1.0, cap0=True, cap1=True, up_hint=Z):
        """Sweep a ring along an arbitrary polyline (parallel-transport-free: frame from up_hint)."""
        rings = []
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            s = t.cross(up_hint)
            if s.length < 1e-4:
                s = t.cross(X)
            s.normalize()
            u = s.cross(t).normalized()
            rings.append(ring(p, s, u, radii[i] * rx_scale, radii[i], n, belly=belly))
        self.loft(rings, mat, cap0=cap0, cap1=cap1)

    def shell(self, frames, radii, a0, a1, thick, n, mat, rx_scale=1.0):
        """Thick curved armour plate: arc a0..a1 around each frame (p, s, u)."""
        rings = []
        for (p, s, u), r in zip(frames, radii):
            outer = ring(p, s, u, r * rx_scale, r, n, a0, a1, closed=False)
            ri = r - thick
            inner = ring(p, s, u, ri * rx_scale, ri, n, a0, a1, closed=False)
            rings.append(outer + list(reversed(inner)))
        self.loft(rings, mat, strip_caps=True)

    # ------------------------------------------------------------------ object
    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def build(self, materials, pivot=Vector((0, 0, 0)), clamp_ground=False, sharp_deg=38.0, collection=None):
        verts = [v - pivot for v in self.v]
        if clamp_ground:
            verts = [Vector((v.x, v.y, max(v.z, -pivot.z))) for v in verts]
        me = bpy.data.meshes.new(self.name + "_Mesh")
        me.from_pydata([tuple(v) for v in verts], [], self.f)
        for name in self.mats:
            me.materials.append(materials[name])
        for poly, k in zip(me.polygons, self.mi):
            poly.material_index = k
        me.validate(clean_customdata=False)
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=1e-5)
        bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=1e-6)
        ngons = [f for f in bm.faces if len(f.verts) > 4]
        if ngons:
            bmesh.ops.triangulate(bm, faces=ngons, quad_method="BEAUTY", ngon_method="BEAUTY")
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        uv = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            nrm = f.normal
            a = [abs(c) for c in nrm]
            for lp in f.loops:
                p = lp.vert.co + pivot  # world-space projection keeps texel density continuous across parts
                if a[2] >= a[0] and a[2] >= a[1]:
                    uvc = (p.x * (1 if nrm.z >= 0 else -1), p.y)
                elif a[0] >= a[1]:
                    uvc = (p.y * (-1 if nrm.x >= 0 else 1), p.z)
                else:
                    uvc = (p.x * (1 if nrm.y < 0 else -1), p.z)
                lp[uv].uv = uvc
        bm.to_mesh(me)
        bm.free()
        for poly in me.polygons:
            poly.use_smooth = True
        me.set_sharp_from_angle(angle=math.radians(sharp_deg))
        ob = bpy.data.objects.new(self.name, me)
        ob.location = pivot
        (collection or bpy.context.scene.collection).objects.link(ob)
        return ob


def make_materials(palette):
    """palette: name -> (rgb, metallic, roughness, emission strength). Flat Blender stand-ins; Unity remaps
    each slot by name to a textured URP Lit material."""
    out = {}
    for name, (rgb, metal, rough, emit) in palette.items():
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        b.inputs["Base Color"].default_value = (*rgb, 1)
        b.inputs["Metallic"].default_value = metal
        b.inputs["Roughness"].default_value = rough
        if emit:
            b.inputs["Emission Color"].default_value = (*rgb, 1)
            b.inputs["Emission Strength"].default_value = emit
        m.diffuse_color = (*rgb, 1)
        out[name] = m
    return out


def parent_keep(child, parent):
    """Parent without changing world placement; child local transform = pure offset."""
    world = child.matrix_world.copy()
    child.parent = parent
    child.matrix_parent_inverse = Matrix.Identity(4)
    child.matrix_world = world


def report(objs):
    lo = Vector((1e9,) * 3)
    hi = Vector((-1e9,) * 3)
    bpy.context.view_layer.update()
    total = 0
    lines = []
    for o in objs:
        for v in o.data.vertices:
            w = o.matrix_world @ v.co
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
        t = sum(len(p.vertices) - 2 for p in o.data.polygons)
        total += t
        lines.append("PART %s tris %d mats %s loc %s" % (o.name, t, [m.name for m in o.data.materials],
                                                         tuple(round(c, 3) for c in o.matrix_world.translation)))
    lines.append("TOTAL tris %d" % total)
    lines.append("BOUNDS x %.3f..%.3f y %.3f..%.3f z %.3f..%.3f  size %.3f x %.3f x %.3f" % (
        lo.x, hi.x, lo.y, hi.y, lo.z, hi.z, hi.x - lo.x, hi.y - lo.y, hi.z - lo.z))
    print("\n".join(lines))
    return total, lo, hi


def export(objs, blend, fbx):
    bpy.ops.wm.save_as_mainfile(filepath=blend, compress=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={"MESH"},
                             axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             bake_space_transform=True, mesh_smooth_type="FACE", use_tspace=False,
                             add_leaf_bones=False, bake_anim=False, embed_textures=False, use_custom_props=False)
