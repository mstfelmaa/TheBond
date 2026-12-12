# Characters (pass 2)

Four stylized low-poly characters. Each one is a single joined, flat-shaded mesh with simple Principled materials. They have no rig, textures or animation. Pass 2 sharpened the silhouettes; filenames, mesh names and Unity .meta GUIDs did not change.

| Model | Source | Export | Size X × Depth × Height (m) | Tris | Materials |
| --- | --- | --- | --- | --- | --- |
| Female corporate operative | `CHR_Operative.blend` | `Assets/Models/Characters/CHR_Operative.fbx` | 0.62 × 0.71 × 1.765 | 552 | M_Graphite, M_Gunmetal, M_SteelTrim, M_Skin, M_Hair, M_WeaponGlow |
| Male digital companion | `CHR_Companion.blend` | `Assets/Models/Characters/CHR_Companion.fbx` | 0.77 × 0.28 × 1.88 | 528 | M_CompanionShell, M_Graphite, M_CyanGlow |
| Physical security robot | `CHR_EnemyRobot.blend` | `Assets/Models/Characters/CHR_EnemyRobot.fbx` | 1.41 × 0.64 × 2.00 | 424 | M_Gunmetal, M_Graphite, M_AmberPaint, M_RedGlow |
| Digital security entity | `CHR_EnemyDigital.blend` | `Assets/Models/Characters/CHR_EnemyDigital.fbx` | 1.60 × 1.82 × 2.10 | 728 | M_PurpleDark, M_PurpleGlow |

- **Operative:** sharp 6-sided long coat, high collar, angled shoulder pads, glowing visor. The right arm is in a one-handed aim pose. The operative is 0.71 m deep because the arm reaches forward.
- **Companion:** square tapered limbs, a V-shaped torso outlined in cyan, floating shoulder plates and a vertical cyan halo behind the head.
- **Robot:** wide diamond torso, big tilted amber pauldrons with red lights, wide red visor, amber forearm bands and twin back exhaust stacks.
- **Digital entity:** tall crown spike, two swept horns, three orbit rings, six shards, a large glowing eye and a double ground glyph. The body floats from 0.35 m.

## Weapon socket on the operative

The right hand is at Unity (0.19, 1.27, 0.45), which is Blender (−0.19, −0.45, 1.27). Put the WPN_Handgun pivot there with zero rotation. The muzzle then points +Z along the aim.

## Weapon

| Model | Source | Export | X × Depth × Height (m) | Tris | Materials |
| --- | --- | --- | --- | --- | --- |
| Operative handgun | `WPN_Handgun.blend` | `Assets/Models/Characters/WPN_Handgun.fbx` | 0.045 × 0.226 × 0.169 | 192 | M_Gunmetal, M_Graphite, M_SteelTrim, M_WeaponGlow |

- Pivot: centre of the grip, where the palm sits. Parent the gun to a hand socket at (0, 0, 0) with no offset.
- Forward: the muzzle points along Unity +Z (Blender −Y). The muzzle tip is at Unity (0, 0.05, 0.185). Up is Unity +Y (Blender +Z).
- Unity bounds: min (−0.027, −0.086, −0.041) and max (0.018, 0.083, 0.185). Rotation 0, scale 1.

## Projectiles

| Model | Export | X × Depth × Height (m) | Tris | Materials |
| --- | --- | --- | --- | --- |
| Player round | `Assets/Models/Characters/VFX_PhysicalBolt.fbx` | 0.038 × 0.16 × 0.044 | 42 | M_AmberGlow, M_WeaponGlow (tip) |
| Partner digital shard | `Assets/Models/Characters/VFX_DigitalShard.fbx` | 0.07 × 0.23 × 0.07 | 20 | M_CyanGlow |

Both projectiles have their pivot at the centre of their bounds. The nose points along Unity +Z.

## Conventions

- Metric units: 1 Blender unit = 1 m = 1 Unity unit.
- The pivot sits at the feet (0, 0, 0). The digital entity floats, so its pivot is the ground point under it.
- Location, rotation and scale are applied, so every model has an identity transform.
- In Blender the characters face −Y. After export they face +Z (Unity forward).
- FBX settings: Forward −Z, Up Y, Apply Transform (bake space transform), FBX_SCALE_ALL, mesh only, no leaf bones, no animation.
- Unity 6000.3.30f1 import check: root rotation is 0 and scale is 1, file scale is 1, and bounds start at Y = 0.
- `*Glow` materials carry emission in Blender. Unity will handle the final hologram and emissive look.

## Rebuild

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" -b --factory-startup --python ArtSource/Blender/Characters/build_characters.py -- <repo_root> [CHR_Name ...]
```

The script overwrites the .blend files and FBX exports of the models you name (CHR_*, WPN_Handgun, VFX_*), or of every model if you name none. Name models explicitly so that untouched assets are not re-exported.

## Provenance

Claude (an AI assistant) generated these models procedurally from Blender primitives with `build_characters.py`. The work was done on Mert's machine in Blender 5.3.1. No external, purchased or third-party assets were used.

`Previews/` holds Workbench renders made from the re-imported FBX files: an orthographic view at about 45°, a front view, the operative holding the handgun, and the projectiles.

## PBR textures and URP materials (pass 3)

**Provenance / licence:** `generate_character_textures.py` generates every texture procedurally from seeded numpy noise in Blender 5.3.1's bundled Python. No CC0 or other external images, scans or assets were used, so no third-party licence applies. Claude (an AI assistant) authored the textures. To regenerate them:
`blender -b --factory-startup --python generate_character_textures.py -- <repo>/Assets/Models/Characters/Textures`

**Textures** are in `Assets/Models/Characters/Textures/`. All of them are seamlessly tileable PNGs that follow the environment kit's conventions:
- `T_Chr_<Set>_Albedo` (sRGB)
- `_Normal` (tangent space, OpenGL +Y, imported as a normal map)
- `_MetallicSmoothness` (R holds metallic, A holds smoothness, linear)
- `_Emission`, only for the Glow set

| Set | Size | Look |
| --- | --- | --- |
| CoatFabric | 1024 | Light cool-silver tactical twill with quilted seams and stitching |
| LightPlate | 1024 | Brushed light gunmetal with crisp panel seams, inset lines and corner rivets |
| ArmorPlate | 1024 | Brushed gunmetal with seams, rivet rows beside the seams, scratches and worn edges |
| Hazard | 512 | Crisp amber/black 45° industrial stripes with chipped paint |
| Glow | 512 | Segmented diffuser with scanlines, used as an emission mask |

Metallic is moderate (LightPlate 0.55, ArmorPlate 0.45). Fully metallic armour turned near-black in the dark, low-reflection arena, and the moderate value keeps a readable diffuse value.

**Materials** are in `Assets/Models/Characters/Materials/`. All of them use URP Lit:

| Material | Texture set | Used by FBX slot |
| --- | --- | --- |
| M_Chr_OperativeCoat | CoatFabric | Operative `M_Graphite` |
| M_Chr_OperativePlate | LightPlate (tint 0.88–0.95) | Operative `M_Gunmetal` |
| M_Chr_SteelTrim | LightPlate | Operative + Handgun `M_SteelTrim` |
| M_Chr_Skin / M_Chr_Hair | flat colour | Operative `M_Skin` / `M_Hair` |
| M_Chr_Gunmetal | ArmorPlate | Robot + Handgun `M_Gunmetal` |
| M_Chr_Graphite | ArmorPlate (tint 0.72–0.78) | Robot + Handgun `M_Graphite` |
| M_Chr_AmberPaint | Hazard | Robot `M_AmberPaint` |
| M_Chr_RedGlow | Glow, HDR red emission (+3 stops) | Robot `M_RedGlow` |
| M_Chr_WeaponGlow | Glow, HDR cyan-white emission (+3 stops) | Operative + Handgun `M_WeaponGlow` |

**Remap:** `CHR_Operative`, `CHR_EnemyRobot` and `WPN_Handgun` `.fbx.meta` list these materials under `externalObjects`. Nothing else in those files changed, and every top-level `guid:` is unchanged. Companion, Digital entity and VFX keep their imported materials, because COMBAT/PLAYER override them on the prefabs. The reference editor script is `UnityTools/ChrMaterialSetup.cs.txt`; it is kept outside `Assets`, so it never compiles.

**UVs:** Operative, Robot and Handgun now have one clean world-space box-projected `UVMap`, applied with `build_characters.py -- <repo> --uv-only <names>`. One UV tile covers 0.5 m on the Operative, 0.6 m on the Robot and 0.25 m on the Handgun. Geometry, object names, mesh names, material slot order, dimensions, pivots and the handgun socket did not change.

## Animated characters (Option A, CC0)

These are rigged, animated third-party models in `Assets/Models/Characters/Animated/`. They are additive: the static `CHR_*` blockouts, their GUIDs and every prefab and scene stay unchanged. `CHR_EnemyDigital.fbx` stays the digital enemy.

### Sources and licence

All four sources are by **Quaternius** ([quaternius.com](https://quaternius.com), [Patreon](https://www.patreon.com/quaternius)). Each is licensed **CC0 1.0 Universal** (public domain, [creativecommons.org/publicdomain/zero/1.0](https://creativecommons.org/publicdomain/zero/1.0/)). I verified the licence on each OpenGameArt page and in the `License.txt` inside each download. No sign-in was needed and Mixamo was not used. Credit is optional under CC0, and we give it here.

| Pack (download, date read) | Exact source file | Used as |
| --- | --- | --- |
| Ultimate Animated Character Pack, Nov 2019, [OGA](https://opengameart.org/content/animated-characters-pack) (`ultimate_animated_character_pack_by_quaternius.zip`, 2026-12-12) | `FBX/Soldier_Female.fbx` | `CHR_Anim_Operative.fbx` |
| (same pack) | `FBX/Suit_Male.fbx` | `CHR_Anim_Partner.fbx` |
| Sci-Fi Essentials Kit, Standard, [OGA](https://opengameart.org/content/sci-fi-essentials-kit) (`sci-fi_essentials_kit_models.zip` + `_textures.zip`, 2026-12-12) | `FBX (Unity)/Enemy_QuadShell.fbx`; `Textures/T_Enemies_BaseColor.png`, `T_Enemies_Normal.png`, `T_Enemies_Emissive.png` | `CHR_Anim_SecurityRobot.fbx` + `Textures/` |
| Universal Animation Library, Standard, [OGA](https://opengameart.org/content/universal-animation-library) (`universal_animation_librarystandard.zip`, 2026-12-12) | `Unity/AnimationLibrary_Unity_Standard.fbx` | the same file name, used **unmodified** |

### What was changed

- **Operative and Partner** (Blender 5.3, script kept outside the repo):
  - Removed the UACP takes. They had no run or death clip, and the shared library below replaces them.
  - Reset the armature to its rest T-pose.
  - Moved `Foot.L/R` (IK controls under the root bone) under `LowerLeg.L/R`.
  - Deleted the unweighted `PoleTarget.*` bones.
  - Renamed the mesh object `Body` to `<file>_Mesh`, because Unity Humanoid needs unique names and the hip bone is also called `Body`.
  - Scaled to 1.80 m (Operative) and 1.85 m (Partner), and set the soles to 0.
  - Applied transforms and exported mesh and armature only, with Forward -Z and Up Y.
  - Geometry, UVs, weights and the six flat-colour materials of each model are untouched.
- **Security Robot, textures and Animation Library:** the files are byte-for-byte as downloaded. Only the robot FBX was renamed.
- **Not imported:** the `ORM` maps (not used by URP Lit), demo scenes, Blend sources, scripts and every other model.

### Unity setup (stored in the `.meta` files)

| Asset | Rig | Scale and pivot | Facing | Materials |
| --- | --- | --- | --- | --- |
| `CHR_Anim_Operative.fbx` | Humanoid, own avatar; map: Hips=`Body`, Spine=`Hips`, Chest=`Abdomen`, UpperChest=`Torso`, Neck, Head, Shoulder/UpperArm/LowerArm/`Fist` (hand), UpperLeg/LowerLeg/Foot | 1.800 m, soles at Y = 0, scale 1 | +Z | 6 embedded, URP Lit |
| `CHR_Anim_Partner.fbx` | same map | 1.850 m, soles at Y = 0 | +Z | 7 embedded, URP Lit (COMBAT applies the cyan hologram) |
| `CHR_Anim_SecurityRobot.fbx` | Generic, own avatar | 2.01 × 1.37 × 1.97 m quadruped, feet at Y = 0 | +Z (sensor head) | `MI_Enemies` remapped to `Materials/M_Anim_SecurityRobot.mat` (URP Lit: BaseColor, Normal, Emission) |
| `AnimationLibrary_Unity_Standard.fbx` | Humanoid, Unity automatic mapping | grey mannequin, unused in game | — | `M_Main`, `M_Joints` URP Lit |

Library clips are in place: root rotation, Y and XZ are baked into the pose, rotation is based on body orientation, and Y stays original. The library holds 45 takes; only the 11 below are imported as clips.

### Clip names (exact)

| Character | Clips to use |
| --- | --- |
| Operative | `Idle`, `Run`, `Walk`, `Sprint`, `Pistol_Idle`, `Shoot`, `Hit`, `Death` from `AnimationLibrary_Unity_Standard.fbx`, retargeted on the Operative avatar |
| Partner | `Idle`, `Run`, `Walk`, `Cast_Idle`, `Attack_Cast`, `Attack_Punch`, `Hit` from the same library |
| Security Robot | in `CHR_Anim_SecurityRobot.fbx`: `Idle`, `Walk`, `Run`, `Attack`, `Hit`, `Death`, `Charge`, `Look` |

| Library clip | UAL take | Loop |
| --- | --- | --- |
| Idle | Idle_Loop | yes |
| Walk | Walk_Loop | yes |
| Run | Jog_Fwd_Loop | yes |
| Sprint | Sprint_Loop | yes |
| Pistol_Idle | Pistol_Idle_Loop | yes |
| Shoot | Pistol_Shoot | no |
| Hit | Hit_Chest | no |
| Death | Death01 | no |
| Cast_Idle | Spell_Simple_Idle_Loop | yes |
| Attack_Cast | Spell_Simple_Shoot | no |
| Attack_Punch | Punch_Jab | no |

The robot's `Death` is the source take `TurnOff`. Its other clips keep their take names.

### Verified in Unity 6000.3.30f1 (batch mode)

- All three characters and the library: 0 compile errors, avatars valid, both humanoid avatars `isHuman`, and every material URP Lit (0 pink).
- Bind-pose heights: Operative 1.800 m, Partner 1.850 m, Robot 1.367 m. Lowest vertex at Y = 0.000, and left and right arms on -X and +X, so each model faces +Z.
- I sampled Idle, Run, Walk, Sprint, Pistol_Idle, Shoot, Hit, Attack_Cast and Cast_Idle on both humanoids through an Animator playable graph. Every clip faced +Z with feet near the ground, and I checked them on rendered previews.
- **Known limit:** at the end of `Death`, the big head of these stylised characters dips about 0.33 m below the floor. The UAL `Roll` clip had the same issue, so it is not imported.
- No scene, prefab or ProjectSettings file was touched. Wiring Animator Controllers and prefabs is a COMBAT/CORE task.
## Enemy variety and operative lookdev (neo-noir pass)

Visual direction: dark, high-contrast neo-noir cyberpunk (an original look; the film reference is mood only).

### Ranged physical enemy — `Animated/CHR_Anim_RangedEnemy.fbx`

* **Source:** Quaternius, *Ultimate Animated Character Pack* (Nov 2019), file `FBX/BlueSoldier_Male.fbx`.
  The pack is downloaded from Quaternius' own OpenGameArt upload: https://opengameart.org/content/animated-characters-pack.
  Its licence is **CC0 1.0**, which is stated on the OGA page and in the pack's `License.txt`. Downloaded 2026-12-12.
* **Blender prep:** the prep script is `Animated/prep_uacp_character.py`, the same one used for the operative and the partner. It does the following:
  * reparents Foot.L/R under LowerLeg.L/R
  * deletes the PoleTarget bones
  * renames the mesh to `<name>_Mesh`
  * scales the model to **1.90 m**, with the soles at Y = 0 and the pose reset to rest
  * exports the mesh and armature only

  Command: `blender -b --factory-startup --python Animated/prep_uacp_character.py -- BlueSoldier_Male.fbx CHR_Anim_RangedEnemy.fbx 1.90`
* **Unity:**
  * Humanoid avatar, using the same bone map as the operative: Hips=Body, Spine=Hips, Chest=Abdomen, UpperChest=Torso, …, Hand=Fist.
  * No clips of its own (`importAnimation` is off). It uses the shared `AnimationLibrary_Unity_Standard.fbx` clips: `Idle`, `Walk`, `Run`, `Sprint`, `Pistol_Idle`, `Shoot`, `Hit`, `Death` (plus `Cast_Idle`, `Attack_Cast`, `Attack_Punch`).
* **Materials** (`Animated/Materials/`, URP Lit, remapped through `externalObjects`):

  | FBX slot | Material |
  | --- | --- |
  | Skin | `M_Anim_Ranged_Undersuit` |
  | Main | `M_Anim_Ranged_Armor` |
  | Black | `M_Anim_Ranged_Gear` |
  | Grey | `M_Anim_Ranged_Plate` |
  | Helmet | `M_Anim_Ranged_AmberShell` |
  | Face | `M_Anim_Ranged_VisorRed` (HDR amber-red emission) |

  The amber helmet shell and the dark gunmetal armour follow the "physical threats amber/red" rule.

### Fast digital enemy — `CHR_EnemyDigital_Fast.fbx`

* **Origin:** built procedurally in Blender by `build_characters.py` (`build_digital_fast`), so it is original work with no external assets. The source file is `CHR_EnemyDigital_Fast.blend`.
  Rebuild with: `blender -b --factory-startup --python build_characters.py -- <repo> CHR_EnemyDigital_Fast`
* **Shape:** a narrow dart with a long nose and a magenta eye slit. It has swept razor wings with glowing leading edges, forward canards, a dorsal blade, a ventral spike and a thruster.
  It is a static mesh. Unity animates the hover, bank and spin.
* **Size:** 1.33 m span, 1.48 m long, 172 tris.
* **Placement:**
  * The pivot is at the ground. A small magenta chevron glyph at Y ≈ 0.02 shows its heading from the camera.
  * The lowest point of the body is at **0.60 m**, and it faces **+Z**.
  * It uses box-projected UV0 at 0.5 m tiling.
* **Materials** (`Materials/`, URP Lit):

  | Material | Look |
  | --- | --- |
  | `M_Chr_DigitalFast_Shell` | dark violet shell using `T_Chr_ArmorPlate_Albedo` and `_Normal` |
  | `M_Chr_DigitalFast_Magenta` | HDR magenta emission (×8) |
  | `M_Chr_DigitalFast_Violet` | HDR violet emission (×8) |

### Operative neo-noir lookdev — `Animated/CHR_Anim_Operative.fbx`

* **What changed:** only the `externalObjects` material remap in `CHR_Anim_Operative.fbx.meta`. The top-level `guid`, the Humanoid avatar, and the bone and mesh names are unchanged.
  `Assets/Prefabs/Player/Player.prefab` picks up the new materials without any edit; I verified this in batch mode.
* **Materials** (`Animated/Materials/`, URP Lit):

  | FBX slot | Material | Look |
  | --- | --- | --- |
  | Main | `M_Anim_Op_Coat` | near-black warm-brown tactical coat, semi-matte |
  | Black | `M_Anim_Op_Gear` | glossy black belt and gear for contrast |
  | DarkGreen | `M_Anim_Op_SteelTrim` | light silver-steel shoulder and knee trim |
  | Skin | `M_Anim_Op_Undersuit` | dark undersuit |
  | Face | `M_Anim_Op_VisorCyan` | HDR cyan glowing visor |
  | Hair | `M_Anim_Op_Hair` | dark auburn |

### Verified in Unity 6000.3.30f1 (batch mode, temporary editor script removed afterwards)

* 0 compile errors.
* Every material is URP Lit.
* 0 missing or pink material slots in all 6 scenes: CombatTest, PlayerTest, FirstArena, SecondArena, ThirdArena and SampleScene.
* Every existing top-level `.meta` guid under `Assets/Models/Characters/` is unchanged.

| Model | Avatar | Height | Bind min Y | Facing | Notes |
| --- | --- | --- | --- | --- | --- |
| Ranged enemy | valid Humanoid | 1.900 | 0.000 | +Z | Idle, Run, Pistol_Idle, Shoot, Hit and Death all face +Z, with feet within ±0.03 m of the floor (Run is airborne at about 0.10 m) |
| Operative | valid Humanoid | 1.800 | 0.000 | +Z | same clip results as the ranged enemy |
| Fast digital enemy | — | — | 0.008 (glyph) | +Z | body lowest point 0.600, uv0 present, no root rotation |

## High-Tech Corpo operative and SurrealCore partner (director art direction, replaces the cyberpunk lookdev)

### Operative: `Animated/CHR_Anim_Operative.fbx` (upgraded in place)

**What stayed the same**
* File name and top-level `.meta` guid (`b66ef9e7…`) are unchanged.
* The single skinned mesh is still named `CHR_Anim_Operative_Mesh` and keeps fileID `-7210481515279417887`, which `Player.prefab` (PlayerHitFlash) references. The armature object is still `CharacterArmature`.

**What changed**
* New realistic base, rig and clothing, with a regenerated Humanoid avatar.
* Height is **1.87 m**, feet at Y = 0, facing +Z, 27.9k tris, 65 bones.

**Base (provenance)**
* Quaternius, *Universal Base Characters* (Aug 2025), the free **Standard** version: https://quaternius.com/packs/universalbasecharacters.html. It is downloaded from https://quaternius.itch.io/universal-base-characters (`Universal Base Characters[Standard].zip`, 122 MB, 2026-12-12).
* Licence: **CC0 1.0**. This is stated on both pages and in the zip's `License_Standard.txt`.
* Used files:
  * `Base Characters/Unity/Superhero_Female_FullBody.fbx` (body, eyes, eyebrows, Humanoid rig compatible with the Universal Animation Library)
  * `Hairstyles/Rigged to Head Bone/FBX (Unity)/Hair_Buns.fbx`
  * the textures `T_Superhero_Female_Light_BaseColor`, `Normals Unity - Godot/T_Superhero_Female_Normal`, `T_Hair_2_BaseColor`, `Normals Unity - Godot/T_Hair_2_Normal` and `T_Eye_Brown`. These are copied as `Animated/Textures/T_Anim_Op_Skin_*`, `T_Anim_Op_Hair_*` and `T_Anim_Op_Eye_BaseColor`.

**Build**
* Command: `blender -b --factory-startup --python Animated/build_corpo_operative.py -- <ubc_standard_dir> <CHR_Anim_Operative.fbx> Animated/CHR_Anim_Operative_Corpo.blend`
* It turns the base to face -Y (= Unity +Z), scales it to 1.87 m and grounds the soles.
* It then tailors original clothing on top, skinned with the base's weights:
  * Inner suit, gloves and boot shafts are material regions of the body.
  * Closed-toe boots are a convex hull of each foot.
  * The coat body and sleeves are an offset shell: structured shoulders, a front drape from the bust line, 14 smoothing passes, and never below the body surface.
  * The long A-line skirt is fitted to the body's polar profile. It has a wrap front (left over right) that opens below 0.86 m, a back vent, and soft folds. It is skinned to the pelvis at the waist, blending to the thighs at the knee.
  * The high stand collar is lower at the front and skinned to spine_03 and neck_01.
  * Also built: belt and belt top, buckle, three chest clasps, and sleeve cuffs.
* Everything is joined into one mesh with 7 material slots.

**Unity Humanoid map** (set by `Animated/UnityEditor/CorpoSetup.cs`)

| Human bone | Rig bone |
| --- | --- |
| Hips | `pelvis` |
| Spine, Chest, UpperChest | `spine_01`, `spine_02`, `spine_03` |
| Neck, Head | `neck_01`, `Head` |
| Shoulder, UpperArm, LowerArm, Hand | `clavicle_*`, `upperarm_*`, `lowerarm_*`, **`hand_r` = RightHand** (first child `index_01_r` = grip tip for `PlayerWeaponMount`) |
| UpperLeg, LowerLeg, Foot, Toes | `thigh_*`, `calf_*`, `foot_*`, `ball_*` |
| Fingers | `thumb/index/middle/ring/pinky_01..03_*` |

**Materials and textures**

* Materials are remapped through `externalObjects` on the FBX slots `OpCoat`, `OpUndersuit`, `OpGear`, `OpTrim`, `OpSkin`, `OpHair` and `OpEyes`.
* All are URP Lit, with no emission anywhere.
* The coat, suit and gear UVs are in metres, so each material's tiling sets the repeat.

| Material | Look | Maps |
| --- | --- | --- |
| `M_Anim_Op_Coat` | warm pearl-ivory satin twill coat | `T_Anim_Op_Coat_BaseColor` (2048), `_Normal` (2048, weave plus rain-damp ripples, 0.6), `_MetalSmooth` (1024, A = smoothness 0.46–0.88 damp streaks); tiling 4 (0.25 m) |
| `M_Anim_Op_Undersuit` | deep obsidian/charcoal inner suit | `T_Anim_Op_Knit_Normal` (1024), tiling 10 |
| `M_Anim_Op_Gear` | obsidian leather boots, gloves and belt | `T_Anim_Op_Leather_Normal` (1024), tiling 8 |
| `M_Anim_Op_SteelTrim` | brushed champagne-platinum (metallic 1, smoothness 0.72) | `../Textures/T_Chr_BrushedMetal_Normal` (1024) |
| `M_Anim_Op_Skin` | natural shaded face and skin; replaces the glowing visor | CC0 base colour and normal |
| `M_Anim_Op_Hair` | dark espresso sleek buns | CC0 hair textures with a dark tint |
| `M_Anim_Op_Eyes` | brown eyes | `T_Anim_Op_Eye_BaseColor` |

* The coat, knit, leather and brushed-metal textures are generated by `Animated/gen_corpo_textures.py` from seeded noise. They are original work.
* `M_Anim_Op_VisorCyan` is no longer used by any model. I kept it so that no existing guid disappears.

### Partner: `CHR_Partner_SurrealCore.fbx` (new, standalone)

* `Animated/CHR_Anim_Partner.fbx` is untouched, so COMBAT's Animator tests keep working until the prefab swap.
* This is an original procedural model: `build_surreal_core.py` → `CHR_Partner_SurrealCore.blend`.
  * Command: `blender -b --factory-startup --python build_surreal_core.py -- <repo>`
* It is an abstract digital consciousness:
  * a layered, faceted luminous neural core inside three nested astrolabe rings, with prismatic shards in orbit
  * framed by a pair of swept, ridged, Capricorn-style horn arcs (a lyre or crescent crest)
  * a crescent cradle and a curling sea-goat tail with fins
* Dimensions:
  * the root pivot is on the ground (0, 0, 0), facing +Z
  * bounds X ±0.54, Z ±0.53, Y **0.70–2.01**; core centre at **Y = 1.35**
  * 8.4k tris in total

**Hierarchy** (all direct children of the FBX root)

* Every child has local position (0, 1.35, 0), zero rotation and scale 1. Ring tilts are baked into the meshes.
* This lets code spin the rings, tilt the crest and pulse the core.

| Child | Contents | Tris |
| --- | --- | --- |
| `Core` | pearl inner core, ice-cyan faceted plates, platinum lattice | 720 |
| `Ring_Inner` | r 0.30 | 1312 |
| `Ring_Mid` | r 0.40 | 1456 |
| `Ring_Outer` | r 0.505 | 1600 |
| `Capricorn_Crest` | horns, crescent, tail | 3200 |
| `Orbit_Shards` | 9 shards | 72 |

All six meshes have UV0 from smart UV project.

**Materials** (`Materials/`, URP Lit)

| Material | Look |
| --- | --- |
| `M_Chr_SurrealCore_Obsidian` | glossy dark obsidian-ceramic |
| `M_Chr_SurrealCore_Platinum` | brushed champagne-platinum, with `T_Chr_BrushedMetal_Normal` |
| `M_Chr_SurrealCore_IceCyan` | HDR emission (0.55, 0.92, 1) × 4.0 |
| `M_Chr_SurrealCore_Pearl` | HDR emission (1, 0.95, 0.88) × 3.5 |

The palette is ice-cyan and warm pearl, with no purple or magenta, so it is never confused with digital enemies.

### Verified in Unity 6000.3.30f1 (batch mode; helper `Animated/UnityEditor/CorpoSetup.cs`, removed from `Assets/` after the run)

General checks:
* 0 compile errors.
* 0 missing or pink material slots in all 7 scenes: CombatTest, PlayerTest, FirstArena, MainMenu, SecondArena, ThirdArena and SampleScene.
* No tracked top-level `.meta` guid changed.

Operative:
* The avatar is valid and Humanoid, and `RightHand` = `hand_r`.
* The SkinnedMeshRenderer fileID is unchanged.
* `Player.prefab` resolves its Humanoid animator, its RightHand and both PlayerHitFlash renderers, and shows the seven `M_Anim_Op_*` materials (all URP Lit).
* Library clips sampled:

  | Clip | Time | Facing | Mesh min Y |
  | --- | --- | --- | --- |
  | `Idle` | 0.5 s | +Z | -0.02 (boot soles) |
  | `Run` | 0.2 s | +Z | +0.06 |
  | `Pistol_Idle` | 0.5 s | +Z | -0.03 |
  | `Shoot` (the library's name for the `Pistol_Shoot` take) | 0.15 s | +Z | -0.03 |
  | `Hit` | 0.15 s | +Z | -0.03 |
  | `Death` | 2.3 s | lying down | -0.075 |

Partner:
* The root and all six children have the expected identity transforms and pivots.
* The core bounds centre is (0, 1.35, 0).

### Previews (`Previews/`, rendered in Unity URP with a filmic tonemap)

| File | What it shows |
| --- | --- |
| `CHR_Anim_Operative_Corpo_45deg.png` | 45° top-down view on a dark floor, Pistol_Idle |
| `CHR_Anim_Operative_Corpo_closeup.png` | close-up |
| `CHR_Anim_Operative_Corpo_front.png` | front view |
| `CHR_Anim_Operative_Corpo_45deg_S1_GoldenAmber.png`, `_S2_NeonMagenta.png`, `_S3_RainyTeal.png` | corridor light tests |
| `CHR_Partner_SurrealCore_45deg.png` | 45° view, rendered at exposure 0.45 so the HDR core keeps its hue |
| `CHR_Partner_SurrealCore_closeup.png` | close-up |

### Known limits

* The coat is skinned geometry, not cloth simulation. In wide strides and the Death fall, the skirt panels follow the thighs and can intersect the legs or the floor.
* The fast enemy, robot and partner Animator wiring is unchanged. Swapping the partner prefab to SurrealCore and animating its parts belongs to COMBAT.

## High-poly and realism pass: operative hardware, digital enemies, 2048 px maps

Everything here is original procedural work: seeded noise and math, with no external images or models. File names, object, mesh and bone names, and every existing `.meta` guid are unchanged. The new textures got new `.meta` files from Unity on import.

### Triangle counts

| Model | Before | After | Notes |
| --- | --- | --- | --- |
| `Animated/CHR_Anim_Operative.fbx` | 27,888 | **30,860** | The body, face, hair buns, coat, skirt, collar and boots were already a smooth high-poly CC0 base plus a tailored shell, above the 8k–15k target. They were **not** decimated or re-subdivided. This pass rebuilt the blocky hardware and raised the maps to 2048. |
| `CHR_EnemyDigital.fbx` | 728 | **10,100** | Rebuilt: 4,256 glow + 5,844 shell. |
| `CHR_EnemyDigital_Fast.fbx` | 172 | **4,080** | Rebuilt: 322 magenta + 3,154 shell + 604 violet. |

### Operative: `Animated/polish_operative_hp.py`

The script runs once on the `.blend` built by `build_corpo_operative.py`:

```
blender -b --factory-startup Animated/CHR_Anim_Operative_Corpo.blend --python Animated/polish_operative_hp.py -- <CHR_Anim_Operative.fbx>
```

It replaces the six old `OpTrim` islands:
* **Sleeve cuffs:** were thin floating rings. Now each is a 48-segment chamfered platinum band with a raised centre bead, fitted per angle to the sleeve end.
* **Chest clasps:** were flat boxes. Now each is a rounded-rectangle plate with a chamfered face and a raised centre bar.
* **Belt buckle:** was a box. Now it is a rounded frame with a hole, chamfered edges and a centre prong.

Each new vertex copies the skin weights of the nearest coat or belt vertex. Only edges sharper than 60° are hard, so the chamfers catch soft highlights.

The script keeps:
* the same export settings
* height 1.870 m, soles at Y = 0, facing +Z
* 65 bones and the 7 material slots
* the Humanoid avatar
* the SkinnedMeshRenderer fileID `-7210481515279417887`

### Digital enemies: `build_digital_hp.py`

```
blender -b --factory-startup --python build_digital_hp.py -- <repo> [CHR_EnemyDigital] [CHR_EnemyDigital_Fast]
```

This replaces `build_characters.py` for these two models only.

**How it is built**
* Every part is a bmesh with an applied, angle-limited Bevel modifier (hardened normals).
* Rings are built with chamfered profiles and split normals.
* All parts are joined into one mesh.

**What stays the same, so prefabs keep working**
* Object `<name>`, mesh `<name>_Mesh`.
* Pivot on the ground, facing +Z.
* Box-projected UV0, tiling 1 m for the digital enemy and 0.5 m for the fast enemy.
* The material slot order, because prefabs map materials by slot index:
  * `CHR_EnemyDigital`: 0 `M_PurpleGlow`, 1 `M_PurpleDark`
  * `CHR_EnemyDigital_Fast`: 0 `M_MagentaGlow`, 1 `M_PurpleDark`, 2 `M_PurpleGlow`

**Digital sentinel** (1.60 × 1.82 × 2.05 m)
* A geodesic shell of 80 separate chamfered plates around a glowing icosphere core; the glow shows through the seams.
* A lens eye with a chamfered rim.
* A six-sided crown crystal with two side crystals and a glowing seam band.
* A keel cluster of four downward crystals.
* Swept, tapered hex horns with two glowing bands each.
* Three chamfered orbital rings. Each has a violet channel on its rim and node blocks.
* Six chamfered crystal shards with collars.
* A ground glyph: two rings and 12 ticks.

**Fast hunter** (1.32 × 1.46 × 1.36 m)
* A lofted, chamfered 12-sided fuselage with three overlapping dorsal armour plates and a magenta spine channel.
* A magenta eye slit under a visor plate.
* Double-layer swept wings: magenta leading edges and violet slits.
* Canards with violet edges.
* A dorsal blade with a magenta edge, and a ventral spike.
* A chamfered thruster ring with a magenta core.
* A violet-channel orbital ring around the tail.
* A chamfered chevron ground glyph.

### Maps: `Animated/gen_hp_textures.py` (all 2048², tileable)

| Texture | Use |
| --- | --- |
| `T_Anim_Op_Coat_MetalSmooth` (was 1024) | coat smoothness (satin, damp streaks) |
| `T_Anim_Op_Knit_Normal` (was 1024) | inner suit rib knit |
| `T_Anim_Op_Leather_Normal` (was 1024) | pebbled leather and creases |
| `T_Anim_Op_Leather_MetalSmooth` (new) | gloves, boots and belt; `M_Anim_Op_Gear` smoothness = 0.8 × alpha, about 0.24–0.44, instead of a flat 0.62 that looked plastic |
| `T_Anim_Op_Platinum_Normal` (new) | brushed platinum with fine scratches; `M_Anim_Op_SteelTrim` only, replacing the shared 1024 `T_Chr_BrushedMetal_Normal`, which the partner still uses |
| `T_Chr_DigitalFast_Shell_Normal` (new) | hex micro-facets and engraved panel lines; `M_Chr_DigitalFast_Shell` only, replacing the shared ArmorPlate normal |

The texture import settings and material assignments were set by `Animated/UnityEditor/HpSetup.cs` in one batch run.

The digital enemy's own materials (`M_DigitalEnemy_*`, `M_Disruptor_*`, `M_DigitalBoss_*`) belong to COMBAT and were **not** changed. Their detail comes from the geometry.

### Verified in Unity 6000.3.30f1 (batch mode)

The helper `Animated/UnityEditor/HpSetup.cs` was copied into `Assets/Models/Characters/Editor/` for the run, then removed.

General checks:
* 0 compile errors.
* No tracked `.meta` guid changed (all 417 compared before and after).
* 0 missing or pink material slots in all 9 scenes: CombatTest, PlayerTest, MainMenu, the First to Fifth arenas, and SampleScene.

Operative:
* The avatar is valid and Humanoid.
* RightHand = `hand_r`, and its first child is `index_01_r`.
* The SMR fileID is unchanged; 65 bones, 7 submeshes.
* Height 1.870 m, min Y 0.000, facing +Z.
* `Player.prefab` resolves its Humanoid animator, `hand_r`, and both PlayerHitFlash renderers.
* `AnimationLibrary_Unity_Standard.fbx` clips retargeted and sampled: Idle, Run, Walk, Sprint, Pistol_Idle, Shoot, Hit and Death. All face +Z (Death lies down). Mesh min Y stays between −0.03 and +0.12, and −0.075 for Death.

Digital enemies:
* `CHR_EnemyDigital` has 2 submeshes, bounds Y 0.012–2.066, and is centred.
* `DigitalEnemy`, `DigitalDisruptorEnemy` and `DigitalBossEnemy` still render it with their own 2 materials.
* `CHR_EnemyDigital_Fast` has 3 submeshes, bounds Y 0.014–1.374.
* `FastDigitalEnemy` renders it with its 3 materials.

### Previews (`Previews/`)

| File | What it shows |
| --- | --- |
| `CHR_Anim_Operative_HP_hardware.png` | the new cuffs, clasps and buckle in the Pistol_Idle pose |
| `CHR_Anim_Operative_Corpo_*.png` | re-rendered with the new maps |
| `CHR_EnemyDigital_HP_45deg.png`, `_front.png` | the digital enemy. The offline camera cannot draw COMBAT's transparent hologram pass, so the shell slot uses an opaque stand-in of the same colour. |
| `CHR_EnemyDigital_Fast_HP_45deg.png`, `_front.png` | the fast enemy with its game materials |

### Known limits

* The operative's tri count is above the 8k–15k target, because the base was already high-poly. Lowering it would mean decimating the face and coat.
* The coat has no lapels; it keeps the director-approved high stand collar.
* The coat is still skinned geometry, not cloth simulation.
* The sleeve ends are wide, so in the aim pose the cuffs read as broad bracelets around the slim gloves.
* The digital enemy has 10.1k tris, slightly above the ~8k guide. The three orbit rings carry most of it.
