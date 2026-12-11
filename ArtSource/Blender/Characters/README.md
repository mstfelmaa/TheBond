# Characters: first-pass blockouts

Four simple stylized low-poly characters. Each one is a single joined, flat-shaded mesh with simple Principled materials. They have no rig, textures or animation yet.

| Model | Source | Export | Size X × Depth × Height (m) | Tris | Materials |
| --- | --- | --- | --- | --- | --- |
| Female corporate operative | `CHR_Operative.blend` | `Assets/Models/Characters/CHR_Operative.fbx` | 0.65 × 0.39 × 1.755 | 592 | M_Graphite, M_Gunmetal, M_SteelTrim, M_Skin, M_Hair |
| Male digital companion | `CHR_Companion.blend` | `Assets/Models/Characters/CHR_Companion.fbx` | 0.76 × 0.32 × 1.805 | 360 | M_CompanionShell, M_Graphite, M_CyanGlow |
| Physical security robot | `CHR_EnemyRobot.blend` | `Assets/Models/Characters/CHR_EnemyRobot.fbx` | 1.25 × 0.57 × 2.12 | 324 | M_Gunmetal, M_Graphite, M_AmberPaint, M_RedGlow |
| Digital security entity | `CHR_EnemyDigital.blend` | `Assets/Models/Characters/CHR_EnemyDigital.fbx` | 1.18 × 1.18 × 2.00 | 480 | M_PurpleDark, M_PurpleGlow |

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

The script overwrites the .blend files and FBX exports of the characters you name, or all four if you name none.

## Provenance

Claude (an AI assistant) generated these models procedurally from Blender primitives with `build_characters.py`. The work was done on Mert's machine in Blender 5.3.1. No external, purchased or third-party assets were used.

`Previews/` holds Workbench renders made from the re-imported FBX files: an orthographic view at about 45° and a front view.
