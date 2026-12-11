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
