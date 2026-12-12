# KUT / Meyhane Project — 3D Art & Technical Style Guide

Reference scene: `Art3D/Meyhane/Meyhane.blend` in the KUT project (Blender 5.2 LTS, Metric `scale=1.0`, Unity target).

## 1. Visual Identity & Aesthetic
- **Theme:** Atmospheric dark-fantasy Turkish *Meyhane* card-game world (PSX / retro low-poly inspired, moody Inscryption-like tabletop intimacy).
- **Silhouettes:** Chunky, readable, faceted/low-poly forms with crisp bevels and clear structural weight — avoid hyper-smooth high-poly organic subdivision unless explicitly requested.
- **Lighting Mood:** Warm amber/orange candle & hearth light (`M_Flame`, `M_Ember`, `M_Wax`) contrasting against cool dark-violet/slate stone masonry (`M_StoneWall`) and aged dark timber (`M_WoodDark`, `M_WoodWorn`).
- **Camera Framing:** Designed to read clearly both in wide hall views (`_Genel.jpg`) and close-up tabletop/station views (`CAM_Masa.jpg`, `CAM_Bar.jpg`, `CAM_Ocak.jpg`) even under low-res / pixel-dithered post-processing in Unity.

## 2. Scene Collections & Naming Conventions
Always follow the existing hierarchy when adding assets to KUT scenes:

| Collection | Prefix | Purpose |
|---|---|---|
| `ARCH` | `ARCH_<Name>` | Walls, pillars, floors, stairs, railings, ceiling beams, bar counter |
| `PROPS` | `PROP_<Name>` | Tables, chairs, shelves, candles, chandeliers, mugs, bottles, stamps |
| `STATIONS` | `STN_<Name>` | Interactive gameplay stations (contract desk, hearth, shrines) |
| `FIGURES` | `FIG_<Name>` | Statues, deity busts, character silhouettes |
| `SLOTS` | `SLOT_<Name>` | Empty anchor points / placement markers for Unity |
| `LIGHTS` | `LGT_<Name>` | Scene lights (excluded from mesh-only exports) |
| `PREVIEW_ONLY` | `CAM_<Name>` | Review cameras & preview-only backdrops |

## 3. Polycount Budgets (Reference from `Meyhane.blend`)
- **Small tabletop props** (candles, mugs, bottles, stamps, daggers): **80 – 500 tris**
- **Medium furniture / hero props** (`PROP_CardTable`: 1,344 tris, `PROP_PitChandelier`: 1,404 tris, `PROP_MugRack`: 1,860 tris): **800 – 2,500 tris**
- **Complex multi-prop clusters** (`PROP_BackBar`: 5,500 – 6,800 tris): **2,500 – 7,000 tris**
- **Large architectural shells** (`ARCH_HallWall`: 2,064 tris, `ARCH_Drum`: 2,636 tris): **1,500 – 3,500 tris**
- **Modifiers:** Keep clean during authoring, apply before final save/export (`mods=[]` in `Meyhane.blend`).

## 4. Shared Material & Texture Palette
**Reuse existing `M_*` materials** instead of creating duplicates. Textures live under `//Textures/` using the `T_<Name>.png` convention (`_Normal.png` and `_Roughness.png` set to `Non-Color`):

- **Wood:** `M_WoodDark`, `M_WoodWorn`
- **Stone & Earth:** `M_StoneWall`, `M_Terracotta`, `M_Bone`, `M_Lapis`
- **Metals:** `M_Brass`, `M_Iron`
- **Fabrics & Leather:** `M_TableFelt`, `M_Felt`, `M_ClothRed`, `M_ClothPurple`, `M_Leather`, `M_Fur`
- **Paper & Cards:** `M_Paper`, `M_Contract`, `M_Ledger`, `M_CardBack`
- **Emissive / FX / Glass:** `M_Wax`, `M_Flame`, `M_Fire`, `M_Ember`, `M_LanternGlow`, `M_GhostGlow`, `M_Glass`, `M_Crystal`
- **Cultural Faction Banners/Friezes:** `M_BannerTurk`, `M_BannerGreek`, `M_BannerEgypt`, `M_FriezeEgypt`
