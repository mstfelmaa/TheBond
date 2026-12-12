# Weapons and Bots: high-poly procedural set

Branch `feat/art-weapons-robots` (CHARACTER/WEAPON ART). Everything here is generated from scratch by the scripts in `WeaponsAndBots/`. That covers geometry, skeletons, keyframe animation and PBR textures.

## Provenance: 100 % original

- **Geometry, rigs and animation:** written procedurally with Blender 5.3 `bmesh` and `bpy` (boxes, cylinders, hulls, lofts, bevels). The rigs are built bone by bone, and the SecurityRobot clips are keyframed from math curves.
- **Textures:** seeded numpy FFT noise, line and pattern functions in `generate_wb_textures.py`. No photos and no image sources.
- **No third-party assets.** No mesh, rig, texture or animation from any external file was imported, copied, converted or committed.
- **Reference material:**
  - Six downloaded packs (a sci-fi revolver, a stylized shotgun, a katana, a mannequin, a biped robot and a quadruped robot) were used only locally, as visual silhouette and proportion references.
  - They were viewed as flat grey temporary renders outside the repository.
  - All extracted files and reference renders were deleted afterwards. None of their data is in this branch.
- **AI assistance:** the scripts were written by Claude (Anthropic) under the CHARACTER ART role.

## Outputs

Blender axes: forward is −Y and up is +Z. These export as Unity forward +Z and up +Y. Scale is 1, 1 unit = 1 m. Tri counts below are as imported in Unity.

| Asset | Type | Tris | Unity size (m) | Pivot | Notes |
| --- | --- | --- | --- | --- | --- |
| `Assets/Models/Characters/WPN_Handgun.fbx` | Static, upgraded in place (same GUID) | 11 688 | 0.064 W × 0.214 H × 0.328 L | Grip | Heavy sci-fi revolver. Single mesh object `WPN_Handgun`, so `PlayerHitFlash.renderers` still resolves. Muzzle +Z. |
| `Assets/Models/Characters/WPN_Shotgun.fbx` | Static, new | 9 760 | 0.069 × 0.24 × 0.82 | Grip | Retro-futuristic pump shotgun with heat shield, holo sight and amber accents. |
| `Assets/Models/Characters/WPN_MeleeBlade.fbx` | Static, new | 12 557 | 0.078 × 0.103 × 1.06 | Grip | Cyber mono-blade with a wrapped tsuka, hex tsuba with cyan ring, a platinum mirror edge and a cyan fuller line. Blade +Z. |
| `Assets/Models/Characters/Animated/CHR_Anim_RangedEnemy.fbx` | Skinned, upgraded in place (same GUID) | 20 642 | 1.75 × **1.90** H × 0.47 | Feet at Y 0, facing +Z | Armoured enforcer with red visor, amber core and a right forearm cannon. Original 28-bone `CharacterArmature` reusing the previous bone and mesh names (`CHR_Anim_RangedEnemy_Mesh`), so prefab references and the Humanoid mapping hold. Humanoid avatar is valid. |
| `Assets/Models/Characters/Animated/CHR_Anim_SecurityRobot.fbx` | Skinned and animated, upgraded in place (same GUID) | 15 868 | 1.77 × **1.99** H × 0.46 | Feet at Y 0, facing +Z | Lean security droid with an amber optic, exposed pistons and an antenna. 23-bone Unity-standard humanoid `Rig`, meshes `QuadShell_Body` and `QuadShell_Legs` (names kept for prefab fileIDs). Importer switched Generic → **Humanoid**; avatar is valid and compatible with `AnimationLibrary_Unity_Standard.fbx` retargeting. |
| `Assets/Models/Characters/CHR_HeavyMech.fbx` | Static, new | 18 504 | 2.62 × **2.20** H × 2.42 | Ground centre, facing +Z | Four-legged heavy enforcer with twin shoulder cannon pods, a red sensor slit, a rear reactor and hydraulic rams. |

**SecurityRobot embedded clips.** The clips are original keyframes. Take names `Rig|<Action>` and the clip `internalID`s in the `.meta` are unchanged, so `AC_SecurityRobot` binds as before:

| Clip | Take | Loop | Length (s) |
| --- | --- | --- | --- |
| Idle | `Rig\|Idle` | yes | 2.50 |
| Walk | `Rig\|Walk` | yes | 1.25 |
| Run | `Rig\|Run` | yes | 0.83 |
| Attack | `Rig\|Attack` | no | 0.42 |
| Hit | `Rig\|Hit` | no | 0.29 |
| Death | `Rig\|TurnOff` | no | 0.58 |
| Charge | `Rig\|Charge` | no | 0.42 |
| Look | `Rig\|Look` | yes | 2.50 |

Each clip was sampled through the Humanoid avatar. The lowest point ranges from −0.075 to 0.00 m and the head faces +Z.

## Materials and textures (URP Lit)

**Weapons** live in `Assets/Models/Characters/Weapons/`. Textures are 1024 px; each set has Albedo, Normal and MetallicSmoothness (R = metallic, A = smoothness).

| Material | Texture set | Emission |
| --- | --- | --- |
| `M_Wpn_Gunmetal` | `T_Wpn_Gunmetal` | — |
| `M_Wpn_Polymer` | `T_Wpn_Polymer` | — |
| `M_Wpn_Steel` | `T_Wpn_Steel` | — |
| `M_Wpn_GripWrap` | `T_Wpn_GripWrap` | — |
| `M_Wpn_BladeEdge` | `T_Wpn_Steel` | Faint cyan |
| `M_Wpn_GlowCyan` | — | Cyan |
| `M_Wpn_GlowAmber` | — | Amber |

**Robots** live in `Assets/Models/Characters/Robots/`. Textures are 2048 px.

| Material | Texture set | Emission |
| --- | --- | --- |
| `M_Bot_Armor` | `T_Bot_Armor`: panel lines, bolts, chipped paint, hazard bands | — |
| `M_Bot_Graphite` | `T_Bot_Graphite` | — |
| `M_Bot_Joint` | `T_Bot_Joint` | — |
| `M_Bot_Steel` | Uses `T_Wpn_Steel` | — |
| `M_Bot_AmberGlow` | — | Amber |
| `M_Bot_RedGlow` | — | Red |

Palette: graphite and gunmetal bodies, amber/red emissives for physical threats, and cyan only on the player's weapons.

The old `M_Chr_*` remaps on the handgun and the `M_Anim_Ranged_*` and `M_Anim_SecurityRobot` remaps on the robots were replaced. Those old material assets were left untouched on disk.

## Rebuild

```
blender -b --factory-startup --python WeaponsAndBots/generate_wb_textures.py -- <repo>
blender -b --factory-startup --python WeaponsAndBots/build_weapons.py -- <repo> [WPN_Handgun WPN_Shotgun WPN_MeleeBlade]
blender -b --factory-startup --python WeaponsAndBots/build_robots.py  -- <repo> [CHR_Anim_RangedEnemy CHR_Anim_SecurityRobot CHR_HeavyMech]
```

Each build also saves a `.blend` file next to the scripts in `WeaponsAndBots/`. The older `ArtSource/Blender/Characters/WPN_Handgun.blend` is the previous low-poly handgun and is left unchanged.

For Unity, copy `WeaponsAndBots/UnityTools/WBSetup.cs.txt` into a temporary `Editor` folder under `Assets/Models/Characters/`, then run:

```
Unity.exe -batchmode -nographics -projectPath <repo> -executeMethod WBSetup.Run -quit
```

Delete the temporary folder afterwards. The script does the following:
- Sets up the texture importers.
- Creates the materials.
- Remaps the FBX slots.
- Rebuilds both Humanoid avatars from the new rest skeleton.
- Verifies every scene.

## Verification (Unity 6000.3.30f1, batch mode)

- **Compile:** 0 compile errors.
- **Avatars:** `CHR_Anim_RangedEnemyAvatar` and `CHR_Anim_SecurityRobotAvatar` both report isHuman = true and isValid = true.
- **Materials:** 0 missing or pink material slots on all 6 FBX and across every scene in `Assets/Scenes`:
  - Game: MainMenu, FirstArena, SecondArena, ThirdArena, FourthArena, FifthArena.
  - Development: CombatTest, PlayerTest.
  - SampleScene.
- **GUIDs:** 0 existing `.meta` GUID changes.
- **Play Mode tests:** 203/207 passed.
  - The 4 failures are CORE tests that yield `WaitForEndOfFrame`, which is not supported in batch mode. This failure is unrelated to these assets and was seen on earlier branches too.
