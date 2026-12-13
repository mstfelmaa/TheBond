# STILL ME

> *"Two halves of one mind. One way out of the tower that split you."*

**STILL ME** is a 3D isometric neo-noir action roguelite developed for **Kingdom Jam 2026** ([itch.io Jam Page](https://itch.io/jam/gdnd-x-emu-acm-kingdom-jam)) around the theme **"The Bond"** by **No Knights Yet**.

### Submission Documents
- [Game Design Document (GDD)](Docs/STILL_ME_GDD.pdf)
- [AI Usage & Transparency Report](Docs/STILL_ME_AI_REPORT.pdf)
- [Ready / External Asset & License Report](Docs/STILL_ME_READY_ASSET_REPORT.pdf)
- [Narrative & Dialogue Specification](Docs/NARRATIVE.md)

---

## High Concept — "Split Self"

A shadowy corporation tore **Subject Zero**'s mind in two:
- The **Operative** wakes inside their oppressive tower as the hardened physical half.
- Her **Digital Partner** is the carved-off empathy and memory surviving inside the tower's systems.

A glowing neural tether still links them. Neither half can clear the tower alone—physical bullets bounce harmlessly off digital constructs while the Partner's beam, **Soul Dash**, and **Bond Sync** bridge both realities.

---

## Core Gameplay & Mechanics

- **Dual-Realm Combat (Physical vs. Digital):** Physical enemies fall to firearms and blades; digital entities display `IMMUNE` against kinetic shots and must be broken by the Partner, **Soul Dash**, or **Bond Sync (`Q`)**.
- **Tether & Soul Energy:** Staying close to your Digital Partner accelerates Soul Energy regeneration (`3.0/s` near vs. `0.8/s` far). Emptying Soul Energy or pausing fire for `3.0 s` initiates an active reload cycle.
- **Soul Dash (`SPACE` / `SHIFT`):** Dash directly *through* your Digital Partner to trigger an overcharged omni-realm shockwave.
- **Perfect Reload (`R`):** Time `R` inside the gold sweet-spot window on the world-space bar above the Operative to reload instantly with **+30% DMG for 3 s** (zero penalty on miss).
- **Katana Deflect (`LMB` / `RMB`):** Slash (`140°`) or Whirlwind (`360°`, `4.2 m`) with the Melee Blade to parry incoming enemy projectiles back at **2.2× damage**, earning **+0.10 Bond Sync**.
- **3 Weapons × 5 Armory Levels:** Switch mid-combat via `1 / 2 / 3` or Mouse Scroll Wheel (**Handgun** / **Shotgun** / **Katana**), permanently unlocking and upgrading (`Lv.1`–`Lv.5`) using persistent **CPU**.
- **15 Tarot Build Cards (3 Tiers):** Draft from custom-illustrated Offense, Mobility, and Partner cards up to `Lv.3 MAX` over a URP Gaussian-blurred terminal backdrop with missclick protection. Dying in a sector rolls back only buffs earned in that sector, preserving prior sector builds.
- **5 Sectors, 5 Bosses & 3 Endings:** Ascend through `StartCorridor` and Sectors `01`–`05` (*Sand Worm*, *Cyber Spider*, *Twin Vanguard*, *Iron Warden Mecha*, *Replica*), uncover 8 Memory Fragments, and shape one of **3 Bond endings** (High / Mid / Low).

---

## Controls

| Input | Action |
| :--- | :--- |
| `W A S D` | Move |
| `Mouse Cursor` | Aim |
| `Left Click (LMB)` | Primary Fire / Katana 2-Hit Slash & Deflect |
| `Right Click (RMB)` | Weapon Skill (Piercing Rail / Kinetic Blast / 360° Whirlwind) |
| `SPACE / SHIFT` | Dash / **Soul Dash** (through Partner) |
| `Q` | **Bond Sync** (Dual-Realm Shockwave) |
| `R` | **Perfect Reload** (hit gold sweet spot for +30% DMG) |
| `1 / 2 / 3` or `Scroll` | Switch Weapon (Handgun / Shotgun / Katana) |
| `ESC` | Pause, Active Buffs Overview, Volume & Fullscreen Toggle |

> **Evaluator Tip:** Open **Main Menu → Settings → RESET PROGRESS** (two-click confirmation) at any time to clear saved CPU, weapon unlocks, and weapon levels for a fresh `Lv.1` run while keeping audio/display settings intact.

---

## Technical Architecture & Build Info

- **Engine:** Unity `6000.3.30f1` (Universal Render Pipeline · Input System · AI Navigation · uGUI)
- **Target Platform:** Windows 64-bit Standalone (`STILL ME.exe`)
- **Scene Progression:** `MainMenu` → `StartCorridor` → `FirstArena` → `SecondArena` → `ThirdArena` → `FourthArena` → `FifthArena`
- **Codebase & Verification:**
  - `126` C# scripts under `Assets/Scripts/` (`Bond`, `Combat`, `Enemies`, `Managers`, `Narrative`, `Partner`, `Player`, `Shared`)
  - `61` automated Edit Mode & Play Mode test scripts under `Assets/Tests/`
  - `100%` runtime C# procedural audio synthesis (`CombatAudio.cs`, `ArenaAudio.cs`, `BossMusicController.cs`, `PlayerAudio.cs`) — zero external audio files

### Project Structure
```text
├── ArtSource/          # Procedural Blender 5.3 / NumPy pipelines & provenance docs
├── Assets/
│   ├── Models/         # Characters, Weapons, Bosses, Sector Environments & Hazards
│   ├── Resources/      # Electrolize font (+ OFL.txt) & Tarot Card Art (Resources)
│   ├── Scenes/Game/    # Playable campaign scenes (MainMenu, StartCorridor, First-FifthArena)
│   ├── Scripts/        # Modular gameplay, combat, narrative, audio, UI & shared contracts
│   ├── Tests/          # Automated Edit Mode & Play Mode test suites
│   └── UI/CardArt/     # Tarot Buff Card illustrations (512x768)
├── Docs/NARRATIVE.md   # Full Split Self narrative, comms, memories & Bond endings spec
└── Packages/           # Official Unity 6 package manifest
```

---

## Assets & AI Transparency

- **3D Base Characters & Animations:** **Quaternius** packs licensed under **CC0 1.0 Universal** (*Universal Base Characters*, *Universal Animation Library*, *Ultimate Animated Character Pack*, *Sci-Fi Essentials Kit*). All other 3D meshes, environments, weapons, bosses, hazards, and PBR textures were generated procedurally via original Blender Python / NumPy scripts committed in `ArtSource/`.
- **Typography:** **Electrolize** by Cyreal via Google Fonts under **SIL Open Font License 1.1** (`Assets/Resources/Fonts/OFL.txt`).
- **Audio:** `0` external audio files — synthesized mathematically in real time by C# audio scripts.
- **AI Disclosure:** AI coding, procedural scripting, and Tarot card image generation assistants (**Claude / Claude Code**, **OpenAI ChatGPT Image Gen / Codex**, **Google Antigravity**) were used transparently under human team direction, review, and QA across `106` pull requests. Zero runtime generative AI or LLM calls run in the compiled game. Full provenance is documented under `ArtSource/`.

---

## Team — No Knights Yet

| Member | GitHub | Role |
| :--- | :--- | :--- |
| **Mahmutalp Çetin** | [@mahmutalpcetin](https://github.com/mahmutalpcetin) | Game Director, Producer, Integration Lead, QA & Packaging |
| **Ahmet Mustafa Elma** | [@mstfelmaa](https://github.com/mstfelmaa) | Combat Systems, Boss Mechanics & Procedural Audio |
| **İsmet** | [@ifcGAZ](https://github.com/ifcGAZ) | Core Gameplay Systems, Progression & Automated Tests |
| **Mert Şen** | [@merttt20](https://github.com/merttt20) | 3D Art Direction, Procedural Pipelines & Tarot Card Art |
| **Berfin Genç** | [@gencb](https://github.com/gencb) | Narrative Conception & Worldbuilding |
