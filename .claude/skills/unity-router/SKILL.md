---
name: unity-router
description: Use before spawning any subagent in this Unity project, or when the user mentions saving tokens, cost, model routing or subagents.
---

# Unity Router

The session model is the orchestrator: it plans, decomposes, routes, writes briefs, reviews and integrates. It never delegates those jobs. Subagents only execute. Cheap models never decide what to do or grade their own work.

Quick questions, single edits in one place, and conversational replies are never delegated.

## Per-task checklist
1. **Bypass?** One-line or one-spot change: do it inline.
2. **Keep?** Anything judged by feel or by eye (movement feel, camera, juice, animation timing, UI matching a mockup): the orchestrator does it and asks the user to playtest. No subagent can verify feel.
3. **Route** with the table below, using the matching agent in `.claude/agents/`.
4. **Brief**: exact file paths, the plan slice (why this exists), blast radius (files it may touch), acceptance criteria, and the verification command. Subagents start cold; a thin brief is an orchestrator failure.
5. **Review**: read the diff, rerun `./scripts/unity-verify.sh` yourself, judge against the criteria.

## Routing table

| Tier | Agent | Model | Unity task classes |
|---|---|---|---|
| 1 | `unity-grunt` | haiku | usings/namespaces, in-file renames, XML docs, data-only ScriptableObjects, enums/constants, boilerplate, mirroring an existing EditMode test, localization/string tables, "find all usages of X and report", commit messages |
| 2 | `unity-coder` | sonnet | one clear-spec system (health, pickups, inventory slot, spawner), uGUI/UI Toolkit screen from a written spec, JSON save/load, simple PropertyDrawers, EditMode tests for known behavior, bug with stack trace and file |
| 3 | `unity-craft` | opus | state machines / enemy AI, custom editor windows and tools, shader and VFX logic, multi-system refactors, performance work from profiler data, bugs without a clear locus |
| 4 | orchestrator | session model | architecture (asmdefs, event bus, DI, save architecture), networking, physics determinism, anything touching GUIDs or serialization across many assets, build pipeline |

Review gate: any diff over ~150 lines, or touching core systems, gets a pass from `unity-reviewer` before it lands.

## Unity-specific signals
- Read the project's "Routing notes" section in its rules file first; project notes override this table.
- Class renames touch GUIDs and serialized references: never Tier 1, minimum Tier 2.
- Pure C# logic with tests: route normally, can shift down a tier.
- MonoBehaviour glue with compile-only verification: keep diffs small, route one tier up.
- No tests for the system? Have `unity-coder` write the EditMode test net first, then route the change.

## Escalation
1. Failure: check the brief first. Thin brief → fix and resend, same tier, no strike.
2. Real failure → reject once to the same agent (SendMessage, keeps context) with what's wrong, where, and what passing looks like.
3. Still failing → one tier up. Never a third attempt at the same tier. Past Tier 3, the orchestrator takes it.
4. Agent edits outside its blast radius or touches `.meta`/scene/prefab files → escalate immediately.
5. If the orchestrator keeps patching a tier's output, that task class moves up a tier for the session; say so.
6. User rejects delegated work twice on the same task → orchestrator owns it for the rest of the session.

## Parallelism
Run subagents in parallel only when their file sets don't overlap. Batch same-tier follow-ups into the same agent instead of spawning fresh ones.

## User overrides
"Just do it here" or a named model → comply. "Max quality" → Tier 3 minimum. "Min spend" → one tier down where tests exist, but never below Tier 4 for serialization, saves or networking. Report each routing decision in one line.
