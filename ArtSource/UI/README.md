# TheBond UI art: buff card illustrations

## Card art (`Assets/UI/CardArt/`)

There are ten upgrade (buff) card faces, one per upgrade. The roman numeral printed on the card is part of the art.

| File | Numeral | Accent |
| --- | --- | --- |
| `Card_RicochetRounds.png` | I | amber |
| `Card_PiercingRail.png` | II | amber |
| `Card_OverclockedCadence.png` | III | amber |
| `Card_VolatileImpact.png` | IV | amber |
| `Card_PhaseDash.png` | V | platinum |
| `Card_KineticPlating.png` | VI | graphite |
| `Card_AdrenalineLoop.png` | VII | platinum |
| `Card_TwinBeam.png` | VIII | cyan |
| `Card_ResonanceCapacitor.png` | IX | cyan |
| `Card_TetherSiphon.png` | X | cyan |

**Naming:** `Card_<UpgradeNameInPascalCase>.png`. Use this for any future card, with the same 2:3 portrait size.

**Dimensions:**
- Each card is **512 × 768 px**: 2:3 portrait, RGB, no alpha.
- The art is full-bleed with no tabletop margins.
- The source images were 1024 × 1536 and were downscaled once with high-quality bicubic resampling, so there is no cropping or aspect distortion.

**Unity import settings** (Unity 6000.3.30f1; every PNG has its Unity-generated `.meta`):
- Texture Type: Sprite (2D and UI), Sprite Mode: Single
- Mipmaps: off
- Filter: Bilinear
- Wrap: Clamp
- Max Size: 1024
- Alpha Is Transparency: off

**Verified in Unity batch mode:**
- Each texture imports at 512 × 768 with one full-rect sprite.
- 0 compile errors.
- 0 import warnings.

`Tools/CardArtImport.cs` is the editor helper that applied and checked these settings. It is kept outside `Assets/` and was only placed in the project temporarily.

**Provenance:**
- The cards were AI-generated with ChatGPT image generation from the director's style references.
- The director downloaded the PNGs.
- They were then resized and verified for Unity UI.
- No third-party or licensed artwork was used.
