---
name: blender-3d-modeling
description: >-
  Unified Blender 5.2+ 3D modeling, lookdev, automated geometry/spatial QA,
  visual verification, and Unity export workflow via Blender MCP or headless
  bpy. Use for any 3D modeling, prop/environment creation, blockout, UV/PBR
  material setup, mesh cleanup, or Unity FBX/GLB export task in Blender.
---

# Blender 3D Modeling (Unified Production Pipeline)

Synthesizes the strongest practices for Blender 5.2 LTS+ driven via **Blender MCP** (`execute_blender_code`, `get_viewport_screenshot`) or headless `blender --background`:
- **Data-API-first construction** (`bmesh`, `mesh.from_pydata`, `bpy.data`) — never `bpy.ops.mesh.*` inside loops.
- **Staged checkpoints** — save `.blend` backups before destructive operations.
- **Automated Geometry & Spatial QA** — verify meshes with numbers before finishing.
- **Visual Gate** — inspect viewport/preview renders before declaring done.
- **Unity-ready hygiene** — metric scale, applied transforms, shared `M_*` materials, clean FBX/GLB export.

## 1. Execution & Safety Rules

- **Live MCP (`blender`):** Each `execute_blender_code` call runs in a fresh namespace — re-`import bpy, bmesh, mathutils` every call. Work in small, verifiable stages.
- **Never destroy user work:** Never call `read_factory_settings`, never delete objects/materials you didn't create, and save a checkpoint copy (`bpy.ops.wm.save_as_mainfile(filepath=..., copy=True)`) before major edits.
- **Headless fallback (Windows):**
  ```powershell
  & "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background scene.blend --python script.py
  ```
- **Data API over `bpy.ops`:** Build geometry via `bmesh` or `mesh.from_pydata(verts, [], faces)`. If an operator is unavoidable, wrap it with `bpy.context.temp_override(...)` and verify `{'FINISHED'}`.
- **Locale-safe node lookup:** Find shader nodes by `n.type == "BSDF_PRINCIPLED"`, never by display name.
- **Never trust default names:** Rename every created object and mesh explicitly (`PROP_*`, `ARCH_*`, `FIG_*`, `CAM_*`) and look up via `bpy.data.objects[name]`.
- **Blender 5.2+ API pitfalls:** See [api-changes-5x-and-failures.md](./references/api-changes-5x-and-failures.md) whenever code hits `AttributeError`, `KeyError`, or deprecation warnings.

## 2. Standard 6-Stage Modeling Workflow

1. **Brief & Scale Lock**
   - Confirm units are Metric (`1.0` = 1 meter).
   - Establish target bounding box (`dimensions` in meters), polycount budget, and style reference (for KUT / Meyhane projects, load [kut-style-guide.md](./references/kut-style-guide.md)).
   - Place objects into clean collections (`ARCH`, `PROPS`, `STATIONS`, `FIGURES`, `SLOTS`, `LIGHTS`, `PREVIEW_ONLY` — or `COL_Blockout` / `COL_Geo` / `COL_Reference` for standalone assets).
2. **Blockout (Silhouette First)**
   - Build primary proportions and silhouette with clean primitives / `bmesh` before adding bevels or surface detail.
   - Verify silhouette and contact with ground (`z = 0` for standing props) before refining.
3. **Refinement & Non-Destructive Modifiers**
   - Standard modifier order: `Mirror → Array → Solidify → Boolean (solver='FLOAT' or 'EXACT') → Bevel → Weighted Normal`.
   - Always apply rotation & scale (`transform_apply`) before bevels, booleans, baking, or export.
   - Use **Linked Duplicates / instanced mesh data** (`bpy.data.objects.new(name, shared_mesh)`) for repeated props (candles, mugs, chairs, beams).
4. **UVs & PBR Materials**
   - Unwrap cleanly (box/cube projection or seam-based unwrap) with consistent texel density.
   - Reuse existing scene materials (`M_*`) whenever possible instead of creating duplicates.
   - Color spaces: **Base Color / Emission = `sRGB`**; **Normal / Roughness / Metallic / AO = `Non-Color`** (`img.colorspace_settings.name = 'Non-Color'`).
   - For AI-generated tileable textures, prompt for a flat orthographic seamless surface scan with even diffuse lighting and zero perspective/shadows.
5. **Automated QA Gate (Mandatory)**
   - Run [qa_check.py](./scripts/qa_check.py) on all created/edited objects:
     ```python
     import sys, importlib
     sys.path.insert(0, r"<repo-root>\.claude\skills\blender-3d-modeling\scripts")  # <repo-root> = your local clone
     import qa_check; importlib.reload(qa_check)
     print(qa_check.run(objects=["PROP_MyAsset"], profile="game"))
     ```
   - Fix all `errors` (non-manifold, inverted normals, negative/unapplied scale, duplicate verts, degenerate faces, missing UV/material slots, wrong color spaces, floating parts) and re-run until `"pass": true`.
6. **Visual Gate & Unity Export**
   - **Visual check:** Capture viewport screenshot via MCP (`get_viewport_screenshot`) or render a quick background preview (`blender -b ...`) from at least 2–3 angles. Inspect silhouette, proportions, shading, and material assignment honestly — geometry validity ≠ visual correctness.
   - **Export to Unity:**
     - Apply modifiers on export copies (keep editable sources in `.blend`).
     - Pivot at bottom-center (`z = 0`) for props; forward `-Y` / up `+Z` handled by Unity FBX/GLB importer.
     - Export with `export_cameras=False, export_lights=False` (GLB) or `use_selection=True, apply_scale_options='FBX_SCALE_ALL'` (FBX).
     - Verify exported file exists and is non-zero bytes.
   - **Report with numbers:** State exact triangle count, object count, dimensions `(X, Y, Z)` in meters, materials used, QA result, and exported file paths.

## 3. References & Scripts

- [scripts/qa_check.py](./scripts/qa_check.py) — Automated mesh, UV, material, and spatial QA gate (Blender 5.2+ compatible).
- [references/api-changes-5x-and-failures.md](./references/api-changes-5x-and-failures.md) — Blender 5.x API migration table, Failure Catalog, and `from_pydata` checkpoint pattern.
- [references/kut-style-guide.md](./references/kut-style-guide.md) — KUT / Meyhane art direction, naming conventions, poly budgets, and `M_*` / `T_*` material palette.
