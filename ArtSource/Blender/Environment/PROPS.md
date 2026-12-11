# Research facility props

These two static low-poly props are separate from `Facility_Kit.blend` and its four modular exports. They were built with AI-assisted Blender Python in Blender 4.3.2, using original primitives and simple reusable materials; no external assets or textures.

| Prop | Source | FBX | Exact imported bounds in Blender (m) | Placement pivot |
| --- | --- | --- | --- | --- |
| Server rack | `ENV_ServerRack_1x0p7x2p2.blend` | `ENV_ServerRack_1x0p7x2p2.fbx` | X -0.5–0.5, Y -0.35–0.35, Z 0–2.2 | Empty `PIVOT_floor_center` at (0,0,0) |
| Industrial crate | `ENV_IndustrialCrate_1x1x0p8.blend` | `ENV_IndustrialCrate_1x1x0p8.fbx` | X -0.5–0.5, Y -0.5–0.5, Z 0–0.8 | Empty `PIVOT_floor_center` at (0,0,0) |

Metric units, scale 1. X = width, Y = depth, Z = up in Blender. All mesh rotation/scale transforms applied. Both FBX files include the floor-center Empty and export with `-Z forward, Y up`, unit scale 1. Place by that Empty/root. The server rack is a solid noninteractive shell with face modules and restrained cyan/amber status accents; the crate is a solid stackable prop with a muted amber front marking. Neither has a collider, animated door, or gameplay wiring. Unity import, material remapping and generated `.meta` files are pending integration-owner verification.

Verification: each `.blend` reopened in Blender 4.3.2; each FBX reimported, with exact bounds, upright orientation (Z 0 at floor) and floor-center Empty inspected. Unity was not connected to this isolated checkout.
