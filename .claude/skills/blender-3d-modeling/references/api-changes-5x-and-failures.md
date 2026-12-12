# Blender 5.2+ API Changes & Failure Catalog

## 1. Blender 5.x API Changes (Breaks 3.x/4.x Memory)

| Old (3.x / 4.x) | Blender 5.2 LTS / 5.3+ |
|---|---|
| `mat.use_nodes = True` | Deprecated (removed in 6.0); new materials already have `mat.node_tree`. Check `if mat.node_tree:` directly. |
| `BLENDER_EEVEE_NEXT` | `BLENDER_EEVEE` |
| `Boolean.solver = 'FAST'` | `Boolean.solver = 'FLOAT'` (or `'EXACT'`) |
| `scene.node_tree` (compositor) | `scene.compositing_node_group` |
| `mod["Socket_2"]` (GeoNodes) | `mod.properties.inputs.Socket_2.value` |
| `action.fcurves` | Channelbags API |
| `armature.layers` | `armature.collections` (Bone Collections) |
| `bgl` module | Removed; use `gpu` module (call `gpu.init()` in background) |
| `scene["cycles"]` dict access | Use attribute access (`scene.cycles.samples`) |
| `mesh.use_auto_smooth = True` | Removed in 4.1+; use Smooth by Angle modifier (`NODES` / `Smooth by Angle`) or `mesh.shade_flat()` / `bm.edges` `smooth=False` + `WeightedNormal` |

## 2. Failure Catalog (Symptom → Root Cause → Fix)

| Symptom | Root Cause | Fix |
|---|---|---|
| Blender UI freezes during scripted detail pass | Hundreds of `bpy.ops.mesh.*` calls causing context switches & depsgraph churn | Build repeated geometry with `bmesh` or `mesh.from_pydata(verts, [], faces)` and link once to collection |
| `ReferenceError: StructRNA of type Object has been removed` | Holding Python object/modifier reference after delete or `modifier_apply` | Collect names (`[m.name for m in ob.modifiers]`) first; re-fetch via `bpy.data.objects[name]` |
| Normals look inverted in Unity | Negative object scale (`-1` on an axis) or inconsistent face winding | `transform_apply(rotation=True, scale=True)` + `bmesh.ops.recalc_face_normals(bm, faces=bm.faces)` |
| Textures look overly glossy / flat in Unity | Normal or Roughness map left as `sRGB` instead of `Non-Color` | Set `img.colorspace_settings.name = 'Non-Color'` |
| Z-fighting / flickering faces | Overlapping coplanar faces within 1–2 mm | Delete hidden duplicate face, offset by ≥ 3–5 mm along normal, or boolean/merge |
| `ob.data` edits ignored | Reading `ob.data` while object is in `EDIT` mode | Switch to `OBJECT` mode or use `bmesh.from_edit_mesh` + `bmesh.update_edit_mesh` |
| `matrix_world` is stale after moving object | Depsgraph not updated | Call `bpy.context.view_layer.update()` before reading `matrix_world` |
| Render blocks live MCP session | Rendering high-sample Cycles/EEVEE inside the interactive Blender GUI | Run background render: `blender -b file.blend --python render.py` |
| GLB/FBX missing Curves or Fonts | Non-mesh objects not converted on export | Create evaluated mesh copies (`bpy.data.meshes.new_from_object(o.evaluated_get(deps))`), export selection, delete temp copies |
| AI texture looks like a photo/scene instead of a material | Prompt asked for an object/landscape | Prompt: *"seamless tileable PBR base-color texture, flat orthographic surface scan, even neutral diffuse lighting, no shadows, no perspective, no borders"* |

## 3. Fast `from_pydata` + Checkpoint Pattern

```python
import bpy

def create_mesh_obj(name: str, verts, faces, collection_name: str = "PROPS", mat_name: str | None = None):
    mesh = bpy.data.meshes.new(name + "_Mesh")
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    col = bpy.data.collections.get(collection_name) or bpy.data.collections.new(collection_name)
    if col.name not in bpy.context.scene.collection.children:
        bpy.context.scene.collection.children.link(col)
    col.objects.link(obj)
    if mat_name and mat_name in bpy.data.materials:
        obj.data.materials.append(bpy.data.materials[mat_name])
    return obj

def save_checkpoint(filepath: str):
    bpy.ops.wm.save_as_mainfile(filepath=filepath, copy=True)
```
