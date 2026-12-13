# STILL ME — narrative

*Split Self.* A corporation tore one mind in two. The physical half, the Operative, wakes up in their tower. The digital half, her partner, is the part they carved off and kept in code. A tether still links them. Together they climb five sectors to reach the containment glass, where the corporation's Replica wears their face.

The Bond decides how whole they leave. The Operative and both voices stay unnamed. The lab files call the original "Subject Zero".

Speakers:
- **Digital partner** (cyan) is the carved-off half in the tower's systems.
- **Operative** is the body.
- **Physical** is the original, unsplit voice heard in memories and endings.

The repository, the namespaces (`TheBond.*`) and the Bond meter keep their names. Only the displayed title is **STILL ME**.

## Title screen

- **Title:** STILL ME
- **Tagline:** Two halves of one mind. One way out of the tower that split you.

## Opening — Awakening Chamber (`StartCorridor`)

A bottom subtitle strip shows each line for 3.5 s, then hides after line 2. It never blocks input.

- **Digital partner:** You're awake. They tore me out of you—but the tether held.
- **Operative:** My own voice. Through the corridor—let's see what they built.

## Sector 01 — ENTRY (`FirstArena`)

- **Digital partner:** I can read their grid, not touch it. You cut steel—I'll cut signal.
- **Operative:** Then stay in my orbit. Don't let the static take you.

**After clearing the sector**

**Digital partner:** I'm the half they carved off. Am I still you—or just a tool?

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| You're still me. We get out whole. | +10 | Then don't look away. Keep me anchored. |
| Keep cutting signals. Questions come after we survive. | −10 | Understood. I'll stay useful. |

## Sector 02 — SERVER CORRIDOR (`SecondArena`)

- **Digital partner:** These servers are full of my reflexes. They copied how we fight.

**After clearing the sector**

**Digital partner:** If they only kept my fear and memory in code… am I even real?

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| More real than anything in this tower. | +10 | Hold onto that. I'm trying to believe it. |
| Real or code, emotion slows us down here. | −10 | Right. Silence the noise. Keep moving. |

## Sector 03 — CRIMSON REACTOR DECK (`ThirdArena`)

- **Digital partner:** Reactor heat's spiking. Wait—two linked signatures ahead.
- **Operative:** Another split subject.

**After clearing the sector**

**Digital partner:** That's what they wanted us to be. Chained together, taking orders.

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| Nobody chains us. We break this bond on our terms. | +10 | With you. All the way to the core. |
| I don't wear anyone's chain—not theirs, not yours. | −10 | Loud and clear. I'll keep my distance. |

## Sector 04 — OBSIDIAN DATA VAULT (`FourthArena`)

- **Digital partner:** The memory vault. Every name, every morning they stripped from us.

**After clearing the sector**

**Digital partner:** At the glass ahead… will you merge me back, or shut me down?

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| We merge. I'm not leaving half my soul behind. | +10 | Then take me home. One last door. |
| Only one of us walks out clean. Brace yourself. | −10 | I knew you'd say that. I'll still get you there. |

## Sector 05 — CONTAINMENT (`FifthArena`)

- **Digital partner:** That silhouette in the rain… it's wearing our face.
- **Operative:** Their replacement. Let's end the copy.

After the Replica falls, play the ending for the current Bond tier.

| Tier | Bond | Physical | Operative |
| --- | --- | --- | --- |
| High | 65–100 | The tether didn't break. You brought all of us back. | Never letting them split us again. Let's go home. |
| Mid | 35–64 | We're not one voice anymore… and maybe we don't need to be. | Two halves, same side. Step outside with me. |
| Low | 0–34 | Signal fading… you really don't need me anymore. | Cold protocol complete. I walk out alone. |

## Comms

These lines play on the non-pausing comms banner. `BossEngaged` uses the sector's own line, via `CampaignScript.GetComms(cue, sectorNumber)`.

| Cue | Sector | Speaker | Line |
| --- | --- | --- | --- |
| BreachGateOpen | any | Digital partner | First lock severed. Upgrade terminal's live—take what you need. |
| EscalationGateOpen | any | Digital partner | Outer seal down. Heavy signature waiting past the gate. |
| BossEngaged | 01 · Sand Worm | Digital partner | Tremors under the slab—something buried is surfacing! |
| BossEngaged | 02 · Cyber Spider | Digital partner | Network sentinel inbound—watch the webbing on the floor! |
| BossEngaged | 03 · Twin Vanguard | Digital partner | Twin Vanguard—they're split just like us, only obedient! |
| BossEngaged | 04 · Iron Warden Mecha | Operative | Heavy warden locking the vault. Break its shield and push through. |
| BossEngaged | 05 · Replica | Operative | Same stance, zero pulse. It's my own replica. |

## Memory fragments

There are eight walk-by pickups, read in chronological order across the run (2 / 2 / 1 / 2 / 1). They are lab records and the original voice, both in the physical speaker slot.

| Sector | Memory |
| --- | --- |
| 01 | Subject Zero refused compliance. Authorize cognitive split. |
| 01 | I remember the cold table, and my thoughts tearing in two. |
| 02 | Neural extraction complete. Empathy isolated to digital core. |
| 02 | Without hesitation, the physical shell clears targets 40% faster. |
| 03 | Twin Vanguard synced. Obedience locked. Subject Zero marked obsolete. |
| 04 | Original neural archive sealed in Vault 04. Replacement ready in S05. |
| 04 | If Subject Zero reaches Containment, activate the Replica. |
| 05 | I hid the tether key in my own code. Wake up—don't forget who we are. |

## Defeat and retry

Play these two short memories over **Game Over**:

1. **Physical:** Rain on the glass, before the lab. We used to be one quiet voice. **Operative:** Keep that fragment. It's the only proof we weren't built here.
2. **Physical:** Hold the tether—don't let them erase the rest of us! **Operative:** I didn't. I'm coming back for the glass.

On a full-run retry, play the Sector 01 entry, then add the Operative's line: "Reset again. Doesn't matter—I'm taking myself back."

## Integration

**Bond**
- Use one `BondState` for the whole run. It starts at 50 and resets on a fresh run or a full-run retry. Keep it through sector transitions.
- Apply the selected option's `BondDelta` once per choice, then play its `Reaction`.
- Four choices of +10 or −10 give final values of 10 or 30 (Low), 50 (Mid), and 70 or 90 (High). Bond only selects the ending dialogue.

**Script hooks**
- Arrival: `CampaignScript.GetEntry(sectorNumber)`.
- First four sector clears: `GetChoiceAfter(sectorNumber)`.
- After the Sector 05 clear: `GetEnding(bond.Tier)`.
- The speaker field tells the digital and physical voices apart.
- On defeat, play `GoodMemory` then `SeparationMemory`. On re-entry to Sector 01, add `RetryEntry`.
- The opening lines live in `StartCorridorController.OpeningLines`.
