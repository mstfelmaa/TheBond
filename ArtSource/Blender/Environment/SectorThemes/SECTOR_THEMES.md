# Sector Themes and Quad Missile Mech

Branch `feat/art-missilemech-sector-themes`, owned by 3D/ENVIRONMENT ART. Everything lives in four new folders and nothing else in the repo is edited:

- `ArtSource/Blender/Characters/MissileMech/`
- `Assets/Models/Characters/MissileMech/`
- `ArtSource/Blender/Environment/SectorThemes/`
- `Assets/Models/Environment/SectorThemes/`

**Parent folder metas.** `Assets/Models/Characters/MissileMech.meta` and `Assets/Models/Environment/SectorThemes.meta` are not committed. The director commits them during integration. Every asset and subfolder `.meta` inside the two folders is Unity-generated and committed.

## Provenance: 100 % original

- **Geometry:** written procedurally with Blender 5.3 `bmesh`. The scripts reuse the bmesh helpers in `ArtSource/Blender/Characters/WeaponsAndBots/wb_common.py` (imported read-only, not modified).
- **Textures:** seeded numpy FFT noise and pattern math. No photos, no external images.
- **Third-party assets and references:** none.
- **AI assistance:** the scripts were written by Claude (Anthropic) for the art role.

## 1. Quad missile mech: `Assets/Models/Characters/MissileMech/CHR_QuadMissileMech.fbx`

**Size:** 13 440 tris. Footprint 2.28 m wide × 2.32 m deep, 2.00 m tall. Root pivot at ground centre, faces +Z.

**Hierarchy.** Every node has identity rotation and scale. Each child is pivoted on its joint so COMBAT can animate a four-leg gait procedurally.

| Node | Parent | Local position (m) | Pivot | Tris |
| --- | --- | --- | --- | --- |
| `Chassis` | root | (0, 1.15, 0) | Body centre; use for bob, pitch and roll | 2 336 |
| `Leg_FL` | Chassis | (−0.55, −0.10, 0.50) | Front-left hip | 664 |
| `Leg_FR` | Chassis | (0.55, −0.10, 0.50) | Front-right hip | 664 |
| `Leg_BL` | Chassis | (−0.55, −0.10, −0.50) | Back-left hip | 664 |
| `Leg_BR` | Chassis | (0.55, −0.10, −0.50) | Back-right hip | 664 |
| `Leg_XX_Lower` (one per leg) | `Leg_XX` | (∓0.33, 0.23, ±0.32) | Knee; rotate for the step lift | 1 336 each |
| `Pod_L` | Chassis | (−0.40, 0.37, −0.02) | Launcher mount; yaw/pitch to aim | 2 044 |
| `Pod_R` | Chassis | (0.40, 0.37, −0.02) | Launcher mount; yaw/pitch to aim | 2 044 |

Left is Unity −X. Each lower leg ends in a foot pad resting on Y = 0.

**Missile pods.** Each pod has a 3 × 2 grid of missile tubes opening toward +Z, with red glowing warhead tips. There is a red targeting eye and an amber rangefinder on top, and amber stripe lights along the side.

**Materials** are in `MissileMech/Materials/`:

| Material | Source |
| --- | --- |
| `M_QMM_Armor` | `T_QMM_Armor`, 2048 px: panel seams, bolts, chipped edges, amber chevrons |
| `M_QMM_Frame` | `T_QMM_Frame`, 1024 px |
| `M_QMM_Joint` | `T_QMM_Frame` |
| `M_QMM_Steel` | `T_QMM_Frame` |
| `M_QMM_RedGlow` | Emissive |
| `M_QMM_AmberGlow` | Emissive |

**Export note.** Blender's own *Apply Transform* (`bake_space_transform`) mis-converts the grandchildren of a converted parent. In testing, the legs came out rotated 90° with wrong pivots. `build_quad_missile_mech.py` therefore does the following:
- Pre-converts the meshes and pivot offsets to FBX Y-up itself.
- Writes the file with an identity global matrix, still declaring Y-up / −Z forward.
- Restores Blender space before saving the `.blend`.

Unity's `bakeAxisConversion` stays off.

## 2. Sector floor and wall materials: `Assets/Models/Environment/SectorThemes/Materials/`

All are URP Lit. Each texture set in `Textures/` is seamless 1024 px: `T_Theme_<Set>_Albedo` (sRGB), `_Normal` (OpenGL) and `_MetallicSmoothness` (R = metallic, A = smoothness). Some sets also have an `_Emission` map.

| Sector | Floor | Wall |
| --- | --- | --- |
| S1 Golden Haze | `M_Theme_S1_Floor`: warm dusty sandstone/bronze-concrete slabs with hairline cracks | `M_Theme_S1_Wall`: sun-baked board-formed concrete with tie holes and a metallic bronze trim band |
| S2 Neon Magenta | `M_Theme_S2_Floor`: wet dark basalt-asphalt with glossy puddles and a faint magenta/cyan sheen | `M_Theme_S2_Wall`: dark brushed chrome storefront panels |
| S3 Crimson Reactor | `M_Theme_S3_Floor`: red-painted diamond-plate walkway with worn steel highlights and black frames | `M_Theme_S3_Wall`: riveted bulkhead plates with an amber-black hazard band |
| S4 Obsidian Data Vault | `M_Theme_S4_Floor`: polished obsidian tile with silver seams and indigo-silver circuit inlays | `M_Theme_S4_Wall`: vertical server-blade paneling; cyan/violet LED grid in the emission map |
| S5 Rainy Teal Containment | `M_Theme_S5_Floor`: wet cold clinic concrete-slate with rain-slick patches | `M_Theme_S5_Wall`: frosted brushed lab steel with teal glass framing; faint teal emission |

**Prop-only materials:**
- `M_Theme_Bronze` and `M_Theme_DarkMetal`, each with its own texture set.
- Emissive `M_Theme_Glow_Magenta`, `_Cyan`, `_Crimson`, `_Amber`, `_Violet` and `_Teal`.
- `M_Theme_TealGlass`, transparent.

Unity handles any blinking or animated effects.

## 3. Sector setpiece props: `Assets/Models/Environment/SectorThemes/`

Each prop is a single mesh with ground-centre pivot, +Z front, identity transform and box-projected UVs.

| FBX | Tris | Size W × D × H (m) | Materials |
| --- | --- | --- | --- |
| `ENV_S1_RuinedPillar.fbx` | 4 944 | 1.40 × 1.40 × 3.21 | S1_Wall, S1_Floor, Bronze |
| `ENV_S2_NeonKiosk.fbx` | 6 188 | 2.43 × 1.42 × 2.60 | S2_Wall, S2_Floor, DarkMetal, Glow_Magenta, Glow_Cyan |
| `ENV_S3_ReactorTank.fbx` | 5 896 | 1.80 × 1.80 × 3.00 | S3_Wall, S3_Floor, DarkMetal, Glow_Crimson, Glow_Amber |
| `ENV_S4_ServerMonolith.fbx` | 5 408 | 1.40 × 1.40 × 3.40 | S4_Floor (glossy shell), S4_Wall, Glow_Cyan, Glow_Violet |
| `ENV_S5_CryoConsole.fbx` | 5 146 | 1.99 × 0.99 × 1.82 | S5_Wall, DarkMetal, TealGlass, Glow_Teal |

What each prop shows:
- **S1 RuinedPillar:** a fractured chamfered column on a stepped plinth, with bronze bands, exposed rebar and a rubble ring.
- **S2 NeonKiosk:** a counter booth with a slanted awning edged in magenta, an angled cyan terminal, poster light boxes and shelves of glowing cans.
- **S3 ReactorTank:** a domed tank with crimson sight-glasses, three-way pipe manifolds with crimson valve wheels, amber gauges and a hazard plinth on a grate skid.
- **S4 ServerMonolith:** a tapered glossy monolith with recessed server panels, alternating cyan/violet blade strips, side cooling fins and a violet crown light.
- **S5 CryoConsole:** a curved desk with teal readout keys, a curved holo-glass panel showing vitals bars and a heartbeat trace, and a rear pump cabinet with teal vents.

## Rebuild

```
blender -b --factory-startup --python ArtSource/Blender/Environment/SectorThemes/generate_sector_textures.py -- <repo>
blender -b --factory-startup --python ArtSource/Blender/Environment/SectorThemes/build_sector_props.py -- <repo> [ENV_S1_RuinedPillar ...]
blender -b --factory-startup --python ArtSource/Blender/Characters/MissileMech/generate_qmm_textures.py -- <repo>
blender -b --factory-startup --python ArtSource/Blender/Characters/MissileMech/build_quad_missile_mech.py -- <repo>
```

For Unity, copy `UnityTools/SectorThemesSetup.cs.txt` to `Assets/Models/Environment/SectorThemes/TmpEditor/Editor/SectorThemesSetup.cs`, then run:

```
Unity.exe -batchmode -nographics -projectPath <repo> -executeMethod SectorThemesSetup.Run -quit
```

Delete `TmpEditor/` and its `.meta` afterwards.

## Verification (Unity 6000.3.30f1, batch mode)

- **Compile:** 0 compile errors.
- **Materials:** 0 missing or pink slots on all 6 FBX. Every scene in `Assets/Scenes` was opened read-only, not saved, and also showed 0:
  - Game: MainMenu, FirstArena through FifthArena.
  - Development: CombatTest, PlayerTest.
  - SampleScene.
- **UVs:** present and finite on every mesh.
- **Transforms:** identity rotation and scale on every node.
- **Prop roots:** at the origin, with bounds starting at Y 0.
- **Existing `.meta` files:** no GUID or content changes.
- **Not done:** no scene or prefab placement; the director owns level integration. There is no gait animation; COMBAT owns that.
