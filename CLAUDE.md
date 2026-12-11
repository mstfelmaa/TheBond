# TheBond — Game Jam Agent Rules

These rules apply to every human-operated AI agent (Codex, Claude, GPT, Gemini) and all Unity/Blender MCP actions. The game director (Alp) owns scope, cross-system decisions and integration approval. Follow the assigned role, not the full game backlog.

## 1. Locked prototype scope

- Unity 6.3, editor 6000.3.30f1; preserve the repository's existing URP, Input System and dependencies. Windows PC, single player.
- 3D XZ-plane arena shooter, fixed orthographic camera (approximately 45-degree elevation), camera-relative WASD, mouse aim, left-click shoot, Space dash. No camera rotation or jumping.
- A female corporate operative fights physical enemies; her male partner's copied digital consciousness follows her and automatically attacks digital enemies. They are trying to rescue his physical body from the corporation that copied him.
- One playable arena first, approximately 20 x 20 m; three arenas maximum if the first is complete. Graybox first, assets second, polish last.
- Bond is a later minimal 0–100 narrative-driven value (start 50), not a full morality simulation. No Bond implementation before the director assigns it.
- No open world, multiplayer, procedural generation, inventory, crafting, skill trees, boss, elaborate cinematics or additional mechanics without director approval. Do not invent names or final plot decisions.

## 2. Start safely — required for every session

1. Read this file and the task. Inspect only relevant files, `git status --short`, `git branch --show-current`, `git remote -v` and `git fetch origin`. Verify the Unity/Blender MCP target points to YOUR working copy and editor instance before any write.
2. One human/active writing agent per assigned branch and local checkout/editor instance. Never run two writing agents on the same checkout, Unity editor, scene, or .blend file. A shared remote repository is NOT a shared writable editor. Parallel agents must use separate clones/worktrees and local MCP targets. If isolation is unavailable, serialize writes; read-only investigation can continue.
3. Begin on the assigned `feat/...` branch, based on the latest approved `origin/main`. Reuse an existing assigned branch only with its owner's authorization. Never switch branches over another person's uncommitted changes. If unexpected changes exist, preserve them and report the conflict; do not stash, overwrite or clean them automatically.
4. Check the task's write allowlist below before creating or modifying files, including MCP-generated assets. Reading other systems is allowed. Editing them is not. A task may narrow the allowlist but cannot expand it without the director's explicit approval.
5. Never touch `main` directly. No force pushes, hard resets, destructive cleans, blanket reformatting, folder moves, global asset reimports or edits to other people's work. Do not commit credentials, MCP configs containing secrets, or generated caches.

## 3. Ownership and write allowlists

All paths are relative to the repository root. Existing equivalents can be used only after the director confirms the mapping. Each owner controls descendants, including their associated Unity `.meta` files. Shared parent folder `.meta` files are reserved for the director's bootstrap; do not independently create competing GUIDs. If shared roots are missing, request the director's one-time scaffold and continue with non-conflicting work.

| Role / branch | Allowed write paths | Exclusive responsibility |
| --- | --- | --- |
| CORE / `feat/shared-contract` then `feat/player-core` | `Assets/Scripts/Player/`, `Assets/Scripts/Shared/`, `Assets/Prefabs/Player/`, `Assets/Scenes/Development/PlayerTest.unity`, `Assets/Tests/Core/` | Player movement, camera, aiming, shooting, dash, shared Health contract |
| COMBAT / `feat/combat-partner` | `Assets/Scripts/Combat/`, `Assets/Scripts/Enemies/`, `Assets/Scripts/Partner/`, `Assets/Prefabs/Combat/`, `Assets/Prefabs/Enemies/`, `Assets/Prefabs/Partner/`, `Assets/Scenes/Development/CombatTest.unity`, `Assets/Tests/Combat/` | Enemies, digital partner, auto-attacks and enemy/partner behavior |
| CHARACTER ART / `feat/art-characters` | `ArtSource/Blender/Characters/`, `Assets/Models/Characters/` | Female operative, male digital partner, physical and digital enemy models; optional weapon model |
| ENVIRONMENT ART / `feat/art-environment` | `ArtSource/Blender/Environment/`, `Assets/Models/Environment/` | Modular facility models; no Unity level editing |
| DIRECTOR / `feat/narrative` | `Docs/`, `Assets/Scripts/Narrative/`, `Assets/Scripts/Bond/`, `Assets/Scripts/Managers/`, `Assets/Prefabs/Narrative/`, `Assets/Prefabs/UI/`, `Assets/Scenes/Game/`, `Assets/UI/` | Story, scope, UI/game flow when assigned, integration and final build |

Only director-approved integration work may touch main game scenes, shared parent folders, `ProjectSettings/`, `Packages/`, existing input assets, render pipeline assets, tags/layers, `.gitignore`, `.gitattributes`, `AGENTS.md` or `CLAUDE.md`. Do not modify these to make a local test pass. The director alone can authorize handoffs, integration edits and merges. No one edits another role's scene or prefab in place. If needed, create a temporary fixture within your own area; never ship a second production implementation.

## 4. Shared combat contract — coordinate before coding

CORE owns the only production Health implementation. First deliver the contract on `feat/shared-contract` (only `Assets/Scripts/Shared/` and its owned metadata), as a small separately reviewable PR. Do not add player changes to that branch. CORE may start `feat/player-core` from the contract branch in its own checkout and later sync approved main. The director merges the contract early; COMBAT then syncs the approved main into its own branch (after saving its own work). COMBAT can prepare isolated graybox fixtures and non-dependent work in parallel, but must not duplicate shared types while waiting. If equivalent types already exist, CORE and the director agree on their mapping before either role changes them.

Contract for new code (namespace `TheBond.Shared`):

```csharp
public enum DamageDomain { Physical, Digital }
// Health : MonoBehaviour, Inspector-configurable max health and domain
// public DamageDomain Domain { get; }
// public float CurrentHealth { get; }
// public float MaxHealth { get; }
// public bool IsDead { get; }
// public bool TryDamage(float amount, DamageDomain sourceDomain);
// public event System.Action<Health> Died;
```

`TryDamage` returns true only for positive damage accepted by a living target with matching domain; clamp health, invoke Died once. Health does not destroy objects, perform spawning, change scenes or implement faction/target selection. Player/physical enemies use Physical; partner/digital enemies use Digital. Attacks must target opposing actors, not allies. Use serialized references and component checks rather than inventing tags/layers or global singletons. CORE owns player projectile or raycast shooting. COMBAT owns enemy and partner attacks and reacts to Died for their objects. CORE exposes a player prefab with Health; COMBAT uses a configurable Transform/Health target so test fixtures can be used before player integration. Do not depend on CORE private members. If a contract change is needed, ask the owner/director; do not edit the other system.

The first integration uses physical enemy death and digital enemy death to clear the arena. Only the player dying triggers game over; partner damage/knockout behavior is a later task unless explicitly assigned. In the first demo, digital enemies may pursue the partner without dealing damage to it. This avoids unwinnable arenas when the only digital attacker is lost.

## 5. Unity and art conventions

- Unity: preserve existing project settings and package versions. Use the existing Input System setup where possible without editing shared assets. Keep scripts modular and Inspector-configurable; avoid framework work. Use primitives in independent test scenes, save reusable prefabs under the owning role's folder, and keep scene references explicit.
- Art: stylized low-poly cyberpunk, readable at a distant camera, graphite/gunmetal with restrained neon. Physical threats amber/red, digital threats purple, partner cyan. 1 Unity unit = 1 meter, human height ~1.8 m. Character pivot at feet; consistent orientation, applied transforms, individual FBX exports; avoid expensive rigs/textures. Unity handles hologram effects. Raw `.blend` files go outside `Assets`, in the assigned `ArtSource/Blender/` folder. Importable models go in assigned `Assets/Models/` folders. No proprietary or unlicensed external assets; record asset/AI provenance in the handoff.
- Preserve every Unity asset/folder `.meta` with its corresponding asset. Never regenerate existing GUIDs. If an art-only contributor cannot generate Unity `.meta` files locally, report this explicitly; director generates and commits them once on integration, before another scene references the asset. Do not invent `.meta` files or commit `.blend1`, Library, Temp, Logs, obj, builds or editor caches.
- Respect the existing Git LFS configuration. Run `git lfs pull` when needed, verify binary assets are real locally and tracked through LFS, and include corresponding LFS objects in pushes. Do not change `.gitattributes` or bypass LFS.

## 6. Testing and handoff

- Prioritize a small working implementation over broad architecture. No unrequested cleanup, upgrades, duplicate systems or polishing before the graybox works. Use MCP to inspect and test the actual editor state; never claim an action or test succeeded without evidence.
- Before committing, inspect `git status --short`, `git diff --stat`, and staged paths (`git diff --cached --name-only`). Stage only files you own, explicitly by path; avoid `git add .` and `git add -A`. If an MCP action changed an out-of-scope file, stop and report it; do not discard someone else's work.
- Test Unity compilation and Play Mode in your own scene; test Blender files open and FBX exports import/scale correctly if a suitable Unity instance is available. If validation is blocked, report exactly what was not tested.
- Commit small functional changes on your own branch, push that branch, and open a PR to `main` (e.g. `gh pr create`). Do not merge it yourself. Report the branch, commit SHA, PR link, files/outputs, tests, integration instructions and blockers. Keep PRs small; only the director/authorized integrator merges after review.
- Conflicts: do not automatically resolve Unity YAML/binary conflicts using ours/theirs or overwrite another owner's assets. Coordinate ownership and preserve original GUIDs. For shared parent `.meta` collisions use the director-approved canonical GUID, with references checked before merge.
- Integration order: shared contract/scaffold -> CORE and COMBAT graybox -> playable arena -> art -> narrative/Bond/UI -> Windows build. A working first arena is the release fallback. The director owns the final acceptance test.

## 7. AI efficiency

Use the task and this file as the source of truth. Read scoped files only; do not repeatedly audit the entire repo. Keep plans short, execute directly, and report concise results. Ask only for ownership/safety blockers that cannot be resolved from the repo. Continue safe independent work if another role is blocked. Do not delegate subagents outside your own write allowlist.
