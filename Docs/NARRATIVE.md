# TheBond narrative

A corporate operative breaches the facility that copied her lover's mind. His digital copy fights beside her as they break through three sectors to rescue his physical body. The operative and both versions of her partner remain unnamed.

## Sector 01 — ENTRY (`FirstArena`)

- **Digital partner:** Same as last time? I go first.
- **Operative:** Last time you said that, you kissed me.

**After clearing the sector**

**Digital partner:** Was I wrong to ask you to stay away?

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| It hurt. I thought you’d given up on us. | +10 | I hadn’t. I was scared you’d get hurt coming after me. |
| You don’t get to ask me that now. | −10 | Okay. I’m still with you. |

## Sector 02 — SERVER CORRIDOR (`SecondArena`)

- **Digital partner:** They copied me here. I remember hoping you wouldn’t come where they could get you, too.

**After clearing the sector**

**Digital partner:** When you get him out… is there still room for me?

| Operative reply | Bond | Digital partner reaction |
| --- | ---: | --- |
| Yes. And you get to decide if you want to stay. | +10 | Then I’m staying. Come on. |
| I need to get him out. Ask me again when he’s safe. | −10 | I can wait. I’ll get you to him. |

## Sector 03 — CONTAINMENT (`ThirdArena`)

- **Digital partner:** That’s my hand on the glass. Why is it bleeding?
- **Operative:** Look at me, love. I’m getting you out.

After the sector is clear, she opens the pod, presses her sleeve to his wounded hand, and gets him out alive. Play the ending for the current Bond tier.

| Tier | Bond | Physical partner | Operative |
| --- | --- | --- | --- |
| High | 65–100 | I never got to ask you to stay. | Then ask me. I’m staying anyway. |
| Mid | 35–64 | Can we start over? | Finish that date with me first. We’ll see. |
| Low | 0–34 | Will you stay? | Until you’re safe. |

## Defeat and retry

Play these two short memories over **Game Over**.

1. **Physical partner:** You could just ask me to kiss you. **Operative:** And make it easy for you?
2. **Physical partner:** They’re at the door. Please, love. Stay away. **Operative:** You said you’d come back.

On a full-run retry, use the Sector 01 entry and add the operative's line: “I’m bringing you home. Stay close.”

## Integration

Use one `BondState` for the whole run. Start at 50 and reset on a fresh run or full-run retry. Keep the same state through sector transitions. Apply the selected option's `BondDelta` once per choice, then play its `Reaction`. Two positive replies reach 70, mixed replies reach 50, and two negative replies reach 30. Bond only selects ending dialogue.

Use `NarrativeScript.GetEntry(sectorNumber)` for arrival, `GetChoiceAfter(sectorNumber)` for the first two sector clears, and `GetEnding(bond.Tier)` after the Sector 03 rescue. The speaker field distinguishes the digital and physical partner. Use `GoodMemory` followed by `SeparationMemory` on defeat and `RetryEntry` on re-entry to Sector 01. Health, dialogue, and Clear/Game Over are the only required UI.
