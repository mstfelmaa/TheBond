"""Automated Geometry, Material & Spatial QA Gate for Blender 5.2+ assets.

Usage (inside Blender MCP execute_blender_code):
    import sys, importlib
    sys.path.insert(0, r"<repo-root>\\.claude\\skills\\blender-3d-modeling\\scripts")  # <repo-root> = your local clone
    import qa_check; importlib.reload(qa_check)
    print(qa_check.run(objects=["PROP_CardTable"], profile="game"))

Usage (headless CLI):
    blender -b scene.blend --python qa_check.py -- --objects PROP_CardTable --profile game
"""

from __future__ import annotations

import argparse
import json
import math
import sys
from typing import Iterable

import bmesh
import bpy
from mathutils import Vector


PROFILES = {
    "game": {"max_tris_per_obj": 15000, "allow_ngons": True, "require_uv": True, "require_watertight": False},
    "lowpoly": {"max_tris_per_obj": 4000, "allow_ngons": False, "require_uv": True, "require_watertight": False},
    "render": {"max_tris_per_obj": 200000, "allow_ngons": True, "require_uv": False, "require_watertight": False},
    "print": {"max_tris_per_obj": 500000, "allow_ngons": False, "require_uv": False, "require_watertight": True},
}


def _world_bbox(obj: bpy.types.Object) -> tuple[Vector, Vector]:
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    xs = [c.x for c in corners]
    ys = [c.y for c in corners]
    zs = [c.z for c in corners]
    return Vector((min(xs), min(ys), min(zs))), Vector((max(xs), max(ys), max(zs)))


def _bbox_gap(a_min: Vector, a_max: Vector, b_min: Vector, b_max: Vector) -> float:
    dx = max(0.0, max(a_min.x - b_max.x, b_min.x - a_max.x))
    dy = max(0.0, max(a_min.y - b_max.y, b_min.y - a_max.y))
    dz = max(0.0, max(a_min.z - b_max.z, b_min.z - a_max.z))
    return math.sqrt(dx * dx + dy * dy + dz * dz)


def _check_materials(obj: bpy.types.Object, mesh: bpy.types.Mesh, errors: list[str], warnings: list[str]) -> None:
    if len(obj.data.materials) == 0:
        warnings.append(f"{obj.name}: no material assigned")
        return

    used_indices = {p.material_index for p in mesh.polygons}
    for idx in used_indices:
        if idx >= len(obj.data.materials) or obj.data.materials[idx] is None:
            errors.append(f"{obj.name}: faces reference empty/missing material slot {idx}")

    for slot_idx, mat in enumerate(obj.data.materials):
        if mat is None:
            warnings.append(f"{obj.name}: empty material slot {slot_idx}")
            continue
        if not mat.node_tree:
            continue
        for node in mat.node_tree.nodes:
            if node.type != "TEX_IMAGE" or not node.image:
                continue
            img = node.image
            # Check if image feeds Non-Color sockets (Normal, Roughness, Metallic)
            feeds_data = False
            for out in node.outputs:
                for link in out.links:
                    to_node = link.to_node
                    to_sock = link.to_socket.name.lower()
                    if to_node.type == "NORMAL_MAP" or any(k in to_sock for k in ("roughness", "metallic", "normal", "bump", "ao", "displacement")):
                        feeds_data = True
            cs = img.colorspace_settings.name
            if feeds_data and cs.lower() in ("srgb", ""):
                errors.append(f"{obj.name}/{mat.name}: texture '{img.name}' feeds data socket but colorspace is '{cs}' (should be Non-Color)")
            if img.source == "FILE" and not img.packed_file:
                abs_path = bpy.path.abspath(img.filepath)
                import os
                if not abs_path or not os.path.exists(abs_path):
                    warnings.append(f"{obj.name}/{mat.name}: missing external texture '{img.filepath}'")


def run(
    objects: Iterable[str] | None = None,
    profile: str = "game",
    contact_tol: float = 0.02,
    check_ground_z: bool = False,
) -> dict:
    cfg = PROFILES.get(profile, PROFILES["game"])
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()

    if objects:
        targets = [bpy.data.objects[n] for n in objects if n in bpy.data.objects and bpy.data.objects[n].type == "MESH"]
        missing = [n for n in objects if n not in bpy.data.objects]
    else:
        targets = [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.hide_viewport]
        missing = []

    errors: list[str] = []
    warnings: list[str] = []
    if missing:
        errors.append(f"Missing objects: {missing}")

    per_object = []
    total_tris = 0
    bboxes: dict[str, tuple[Vector, Vector]] = {}

    for obj in targets:
        eval_obj = obj.evaluated_get(depsgraph)
        mesh = eval_obj.to_mesh()
        try:
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bm.verts.ensure_lookup_table()
            bm.edges.ensure_lookup_table()
            bm.faces.ensure_lookup_table()

            tris = sum(max(0, len(f.verts) - 2) for f in bm.faces)
            total_tris += tris
            ngons = sum(1 for f in bm.faces if len(f.verts) > 4)
            non_manifold = sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary)
            boundary = sum(1 for e in bm.edges if e.is_boundary)
            wire_edges = sum(1 for e in bm.edges if len(e.link_faces) == 0)
            loose_verts = sum(1 for v in bm.verts if len(v.link_edges) == 0)
            degen_faces = sum(1 for f in bm.faces if f.calc_area() < 1e-8)

            # Check duplicate verts via KDTree
            kd = bpy.types.Mesh  # unused; use mathutils.kdtree
            from mathutils.kdtree import KDTree
            tree = KDTree(len(bm.verts))
            for i, v in enumerate(bm.verts):
                tree.insert(v.co, i)
            tree.balance()
            dup_verts = 0
            for i, v in enumerate(bm.verts):
                found = tree.find_range(v.co, 1e-4)
                if len(found) > 1:
                    dup_verts += 1

            # Check inconsistent winding across manifold edges
            inconsistent_edges = 0
            for e in bm.edges:
                if len(e.link_faces) == 2:
                    f0, f1 = e.link_faces
                    # If both loops traverse the edge in the same direction, winding is inconsistent
                    l0 = [l for l in f0.loops if l.edge == e][0]
                    l1 = [l for l in f1.loops if l.edge == e][0]
                    if l0.vert == l1.vert:
                        inconsistent_edges += 1

            # Scale & transform checks
            sx, sy, sz = obj.scale
            if sx < 0 or sy < 0 or sz < 0:
                errors.append(f"{obj.name}: negative scale {tuple(round(s, 3) for s in obj.scale)} (flips normals on export)")
            elif any(abs(s - 1.0) > 1e-3 for s in (sx, sy, sz)):
                warnings.append(f"{obj.name}: unapplied scale {tuple(round(s, 3) for s in obj.scale)}")

            if non_manifold > 0:
                errors.append(f"{obj.name}: {non_manifold} non-manifold edges")
            if inconsistent_edges > 0:
                errors.append(f"{obj.name}: {inconsistent_edges} edges with inconsistent face normals")
            if wire_edges > 0 or loose_verts > 0:
                warnings.append(f"{obj.name}: loose geometry (wire_edges={wire_edges}, loose_verts={loose_verts})")
            if degen_faces > 0:
                warnings.append(f"{obj.name}: {degen_faces} degenerate zero-area faces")
            if dup_verts > 0:
                warnings.append(f"{obj.name}: {dup_verts} coincident/duplicate verts (within 0.1mm)")
            if cfg["require_watertight"] and boundary > 0:
                errors.append(f"{obj.name}: {boundary} open boundary edges (watertight required)")
            if not cfg["allow_ngons"] and ngons > 0:
                warnings.append(f"{obj.name}: {ngons} n-gons (>4 verts)")
            if tris > cfg["max_tris_per_obj"]:
                warnings.append(f"{obj.name}: {tris} tris exceeds '{profile}' budget ({cfg['max_tris_per_obj']})")
            if cfg["require_uv"] and len(mesh.uv_layers) == 0:
                errors.append(f"{obj.name}: missing UV map")

            _check_materials(obj, mesh, errors, warnings)

            bmin, bmax = _world_bbox(obj)
            bboxes[obj.name] = (bmin, bmax)
            if check_ground_z and abs(bmin.z) > 0.01:
                warnings.append(f"{obj.name}: bottom Z is {round(bmin.z, 3)}m (expected ~0.0m)")

            per_object.append({
                "name": obj.name,
                "tris": tris,
                "dims_m": [round(d, 3) for d in obj.dimensions],
                "uv_layers": len(mesh.uv_layers),
                "materials": [m.name for m in obj.data.materials if m],
                "ngons": ngons,
                "non_manifold": non_manifold,
                "inconsistent_normals": inconsistent_edges,
                "boundary_edges": boundary,
            })
            bm.free()
        finally:
            eval_obj.to_mesh_clear()

    # Spatial floating-part check (when inspecting a multi-object asset)
    if len(targets) > 1 and len(targets) <= 50:
        names = list(bboxes.keys())
        for n in names:
            a_min, a_max = bboxes[n]
            nearest = min(_bbox_gap(a_min, a_max, *bboxes[m]) for m in names if m != n)
            if nearest > contact_tol:
                warnings.append(f"{n}: detached/floating ({round(nearest, 3)}m from nearest checked object)")

    return {
        "pass": len(errors) == 0,
        "profile": profile,
        "object_count": len(targets),
        "total_tris": total_tris,
        "errors": errors,
        "warnings": warnings,
        "objects": per_object,
    }


def _cli() -> None:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--objects", nargs="*", default=None)
    parser.add_argument("--profile", default="game", choices=list(PROFILES.keys()))
    parser.add_argument("--tol", type=float, default=0.02)
    parser.add_argument("--ground-z", action="store_true")
    args = parser.parse_args(argv)
    res = run(objects=args.objects, profile=args.profile, contact_tol=args.tol, check_ground_z=args.ground_z)
    print(json.dumps(res, indent=2))


if __name__ == "__main__":
    _cli()
