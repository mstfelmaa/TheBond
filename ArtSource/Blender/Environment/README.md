# TheBond modular research facility kit

> Blender versions: `Facility_Kit.blend` and the crate/rack props were authored in Blender 4.3.2. `ENV_Terminal.blend`, `ENV_ContainmentCapsule.blend` and the kit 2 props (barricade, data pillar, detail floor) were built in Blender 5.3 and do not open in 4.3; see `PROPS.md`.

AI-assisted procedural mesh construction in Blender 4.3.2; no external assets or textures. Source: `Facility_Kit.blend`. One FBX per collection in `Assets/Models/Environment/`.

Metric units, scale 1. X is width/right, Y is depth, Z is height/up in Blender. All mesh transforms are applied (location 0, rotation 0, scale 1). Geometry is authored in world coordinates relative to the **local grid pivot (0,0,0)** for each exported collection, and every kit object's origin sits on that pivot. Place the imported FBX model root at the desired grid position.

| Model | Nominal grid footprint (m) | Height (m) | Grid pivot |
| --- | --- | --- | --- |
| ENV_Floor_2x2 | X 0–2, Y 0–2 | Z -0.18–0 | nominal top-surface southwest corner, Z 0 |
| ENV_Wall_2x3 | X 0–2, Y 0–0.21 | Z 0–3 | lower left end, front face Y 0 |
| ENV_Corner_2x2x3 | X -0.03–2, Y -0.03–2 | Z 0–3 | outside corner intersection at X/Y 0 |
| ENV_SecurityDoor_2x3 | X 0–2, Y 0–0.24 | Z 0–3 | lower left end, front face Y 0 |

Wall and door use the same 2 m bay and 3 m height. Wall thickness is 0.18 m; additional surface details extend beyond it. Door is a static closed prop with frame and leaf, no animation or collision setup. Floor's slab occupies -0.18 to 0 m so adjacent floor tiles share a flat top; the graphite perimeter strips sit in 3 mm grooves cut into the slab (strip top at Z -0.003), so nothing rises above Z 0. Corner combines two perpendicular 2 m wall bays; overlap at its intersection is intentional. The floor is quiet grey with recessed seams; muted cyan denotes service/status, amber denotes security.

For Unity: FBX export uses `-Z forward, Y up`, Apply Scalings = FBX All, Apply Transform (bake space transform) on, unit scale 1, mesh modifiers applied. In Unity every child imports with local position 0, rotation 0, scale 1 under a root at the origin; Blender (x, y, z) maps to Unity (-x, z, -y), so a 2x2 floor tile covers Unity X -2–0, Z -2–0 from its root. Use the imported model root as the placement anchor. Unity level placement, colliders, door interaction, and material remapping belong to integration. The canonical `.meta` files (GUIDs) are committed; keep object names unchanged, since Unity derives child fileIDs from them.

Cleanup history: `facility_kit_cleanup.py` (run headless in Blender 5.3 on the 4.3-authored file) sank the floor strips, cut the grooves, moved kit origins to the grid pivot and re-exported the four kit FBX files. Since then `Facility_Kit.blend` is saved in Blender 5.3 format.

