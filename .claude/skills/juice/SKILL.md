---
name: juice
description: Game feel for KUT's UI role - hover lift and tilt, squash and stretch, staggered deal, score count-up with pitch ramp, multiplier punch, scaled shake, hit-stop, particle bursts, foil/shine on special cards, candles reacting to big plays. Use when adding or tuning any animation, effect, timing or "feel" in a view, when a moment feels flat or cheap, or when placeholder art needs to land. Builds on Juice / JuiceSettings / Anim / Fx; no new packages.
---

# Juice for KUT

Goal: the table feels alive and expensive before final art exists. Reference is Balatro: few effects, each one exact, escalating with what the play *means*. Not mobile-game feel: no confetti on every click, no bounce on everything, no reward noise for nothing.

## What already exists (build on it, never beside it)
There is **no tween package** (no DOTween, PrimeTween, LeanTween). Animation is in-house coroutines. Do not add a package; if you think one is needed, write an `ask` to Bora with the reason.

| Piece | Where | What it gives you |
|---|---|---|
| `Anim.Dt`, `Anim.Wait(s)` | `Game/Prefs.cs:136` (Mechanics, read-only) | animation time: unscaled × player's anim speed × capture slow-mo; 0 while paused. **Every effect steps with `Anim.Dt` / `Anim.Wait`, never `Time.deltaTime` or `WaitForSeconds`.** |
| `Anim.SlowMotion(s, f)` | same | the Elden slow-mo; a click ends it |
| `Juice.Intensity`, `Juice.Count(n)` | `Game/Juice.cs` | the "Efekt yoğunluğu" multiplier (Sakin / Normal / Coşkulu) and particle counts scaled by it |
| `Juice.Big.Claim()` | `Juice.cs`, `Core/Layout/Escalation.cs` (`BigMoments`) | one big moment per round; a first discovery and Elden override it |
| `Juice.MayFlash()` | `Escalation.cs` (`FlashLimiter`) | max 3 flashes per second (photosensitivity) |
| `Juice.SkipMark` / `Juice.Skipped(mark)` | `Juice.cs` | a click skips whatever plays; every effect longer than ~0.3 s checks it |
| `ScorePitch.Step(i)`, `ScoreShake.ForPer`, `BarajFire.Stage` | `Core/Layout/Escalation.cs` (yours, tested) | semitone ramp, shake tier by share of the baraj, fire stages |
| `JuiceSettings.Active` | `Game/JuiceSettings.cs`, asset `Assets/Data/Juice.asset` | **every** timing and strength. New numbers go here as fields with a default and a tooltip. The asset is Mechanics' (`Assets/Data/**`); the field default is what ships until Bora tunes the asset |
| `Fx.Popup / Burst / Shake / Glow / Punch` | `Game/Fx.cs` | the shared effect verbs. Add a new verb here (e.g. `Squash`), not inside a view |
| `Prefs.ScreenShake` | `Prefs.cs` | the player's shake toggle, read by `ShakeFor` |
| `CaptureMode` (H hides HUD, J half speed) | `Game/CaptureMode.cs` | for watching motion slowly |
| `LookCapture.Run(folder, w, h, states)` | `Editor/LookCapture.cs` | fixed-seed stills of menu, c1, score, god, round end, lesson |
| `Theme` | `Game/Ui.cs:13`, values in Core `Palette` | colours. Effects use Brass (candle gold), Ember / StampRed (danger), StampGreen / VioletInk (good news). Never pure white, never a new hex inline |
| `BubbleAvoid.Register` | `Game/BubbleAvoid.cs` | rects nothing may cover |

## Rules
1. **One reduce-motion switch.** Every effect reads `Juice.ReduceMotion` and nothing else for that decision. If the property is not in `Juice.cs` yet, the first change that needs it adds exactly `public static bool ReduceMotion => Level == EffectsLevel.Calm;` (Sakin = reduce motion until Bora decides otherwise). Under it: no shake, no hit-stop, no slow-mo, no tilt, no squash, no screen-space flash; flights become a short fade-in at the destination; count-ups take ≤ 0.25 s; the information (number, state, colour) still appears. `Prefs.ScreenShake` stays as an extra opt-out for shake only.
2. **Escalate with significance, never frequency** (`ui.md`). Small plays get a tick and a hop; a per over the baraj gets the punch; the round's one big moment gets the shake, the candles and the burst, through `Juice.Big.Claim()`. If two effects compete, the bigger one claims and the smaller one does not play.
3. **Budget per frame.** At most 1 screen shake live (`ShakeFor` keeps the stronger), at most 3 flashes/s (`MayFlash`), particle counts always through `Juice.Count`, ≤ 120 live particles on screen, ≤ 2 coroutines animating the same transform. No allocation inside an effect's per-frame loop (`Fx.Burst` creates its GameObjects once at start; never call it per frame). Check with the perf probe (`BuildPerfProbe`, `-kutperf`) when an effect touches the scoring moment: the scoring frame must not get slower than the last recorded `perf_build_*.txt`.
4. **No effect hides game info.** Lesson from playtest 31 Oct: Erlik's bubble sat on the soul contract. Before shipping, list what the effect covers at its largest frame. It may never cover anything registered in `BubbleAvoid`, the score / mult numbers while they are being read, the hand, or a button the player needs next. Popups and bursts start beside the thing, not on it; a punch scales from its pivot and stays inside its own `TableLayout` zone.
5. **Skippable.** Anything ≥ 0.3 s takes `Juice.SkipMark` at start and jumps to its end state on `Juice.Skipped(mark)`; the end state is always the correct game state.
6. **Numbers in `JuiceSettings`, curves in code.** Default timings below are starting points; Bora tunes feel. Write what to look at in the handoff `Look` line.
7. **Before / after captures for every change.** Same state, same seed, both sizes and languages: 1920×1080 **TR** and 1280×720 **EN**. Use `LookCapture.Run("Captures/juice/<change>/before", 1920, 1080, "<states>")`, then again at 1280×720 after switching the language (the language is read once at start: change it in Settings and re-enter Play Mode). Leave H (HUD hidden) **off** for these: the point is to see what the effect covers. For motion, press J (half speed) and take 3 frames: start, peak, settle. Look at each image once against the Feel checklist below and name the files in the handoff entry. You drive the Editor for this yourself through the visual loop in `ui.md` (ui lock held, the capture statements only); if you cannot capture, say "captures NOT PERFORMED" and why.

## Feel checklist
Run against the captures of every visual / feel change (`ui.md`, Visual loop): both sizes, the strip for motion. Each point is pass / fail with the file it was judged on.
1. **Readability**: every number and label reads at a glance at 1280×720 EN; nothing clipped, wrapped mid-word or overlapping.
2. **Contrast**: body text ≥ 4.5:1, large numbers ≥ 3:1 against what is actually behind them (for a colour change, the `contrast` LookCapture state).
3. **Juice feedback**: every player action gets a visible answer within ~0.1 s, sized by what it means (rule 2), never by how often it happens.
4. **Info hierarchy**: score, mult, baraj, then everything else, in that order of weight; the last turn's result (what just happened) stays readable until the next action.
5. **No overlay over interactables**: at the effect's largest frame nothing covers a `BubbleAvoid` rect, the hand, a number being read or the button needed next (rule 4).
6. **Frame time under budget**: ≤ 1 shake, ≤ 3 flashes/s, ≤ 120 particles; a change at the scoring moment is not slower than the last `perf_build_*.txt` (rule 3).
7. **Teaching-flow brevity**: one idea per lesson step, ≤ 2 short lines, the thing it names visible and pointed at; skippable.
8. **Hover / press feedback**: every clickable has hover and press states distinct from rest; a disabled control reads disabled.
9. **Uncluttered play space**: table centre and hand free of standing decoration; transient effects gone within their settle time.
10. **Tone cohesion**: colours from `Theme`, motion from the shared `Fx` curves; nothing reads mobile-game (confetti, bounce on everything, reward noise).

## Pattern catalogue
Default timings are at Normal intensity and anim speed 1. "Where" is the KUT spot to put it or the code that already does it.

| Pattern | When | Default | Where in KUT |
|---|---|---|---|
| **Hover lift + tilt** | card or table object under the pointer | lift 12 u, tilt 7° toward pointer, exponential follow (`1 - exp(-speed·dt)`, tilt rate 10/s); shadow 4 → 13 u | exists: `CardView.cs:252-259` (`HoverLift`, `HoverTilt`, `ShadowHover`). Mirror it on `AbilityObject`, `MaddeSlipView` before inventing another |
| **Squash & stretch on play** | a card leaves the hand for the table, a stamp lands | leave: 0.94×1.08 for 0.06 s; land: 1.10×0.92 → 1 over 0.12 s, volume kept (x·y ≈ 1) | new `Fx.Squash(t, amount, seconds)` beside `Fx.Punch` (`Fx.cs:128`); call from the card's flight end in `CardView` / `TableView` |
| **Staggered deal** | several cards arrive together | 0.045 s between cards, 0.45 s flight, arc 170 u | exists: `HandView.cs:159` (`DealStagger`, `DrawFlight`, `DrawArc`). Stagger stays < 0.06 s or the deal reads as slow |
| **Score count-up + pitch ramp** | a per is scored | 0.2 s per card, hop 34 u, pop 1.25, tick +1 semitone per card from the base note, counter climbs when each meld total lands | exists: `TableView.PlayScores` (`TableView.cs:192`), tick at `AudioManager.cs:387` with `ScorePitch.Step`. Ramp resets each per; never above +12 semitones |
| **Multiplier punch** | ×mult appears / grows | scale 1 → 1.7 → 1 in 0.18 s (overshoot then settle), StampRed; from `MultLayerAt` the second layer | exists: `TableView.cs:237` (`MultPop`). The punch never moves the number's centre |
| **Scaled screen shake** | a per against the baraj; the round crossing 3× baraj | tier from `ScoreShake.ForPer`: small 0.2 / 0.2 s, medium 0.5 / 0.35 s, large 1.0 / 0.5 s, max 16 u, × `Juice.Intensity` | exists: `GameController.Scoring.cs:206` (`Shake`, `ShakeFor`). Shake the table root, never the HUD canvas: numbers stay readable |
| **Hit-stop** | the contract opens (AÇ), a stamp slams | 0.1 s freeze, then the slam 0.14 s | exists: `GameController.Melds.cs:178` (Mechanics' file: ask there for changes). Only on the one heaviest beat of a play; never two in a row |
| **Particle burst** | ink splash, sparkles on scoring, embers, coins | ink 18, sparkles 6, embers burst 30, coins 44, all through `Juice.Count` | `Fx.Burst` (`Fx.cs:56`); colours from `Theme`; spawn beside the number, drift away from it |
| **Foil / shine on special cards** | Nadir / Efsane offers, a card carrying maddeler | a diagonal band 0.6 s every 4-6 s (random), 15-25 % brightness, angle follows hover tilt; Efsane gets a slow hue shift on `RevealNadirColor` | new UI shader beside `Assets/Resources/Look/KUT-UI-Glow.shader` (e.g. `KUT-UI-Foil.shader`), driven from `CardLook.cs` / `OfferRitual.cs`. Off under reduce motion (static sheen instead). Needs Test's refresh for its `.meta` |
| **Candles react to big plays** | the round's big moment, Elden, a rune | flare 0.6-0.8 s; under ledger pressure burn `TensionCandleDim` lower | exists: `Candle.Flare` (`Candle.cs:77`), called from `GameController.Scoring.cs:153,193`, `GameController.Runes.cs:111`; dimming in `TensionView`. Only on a claimed big moment |
| **Anticipation** | Efsane reveal, a long count about to finish | 1.1 s build, back trembles 3° | exists: `OfferRitual` (`RevealEfsaneBuild`, `RevealEfsaneTremble`). Use the same build-then-release shape elsewhere instead of a longer effect |
| **Settle** | anything that moved comes to rest | ease-out-back with ≤ 8 % overshoot, ≤ 0.15 s | everywhere: a bare linear stop reads cheap |

Easing in code: things that follow a moving goal (hover, hand fan) use the exponential follow `CardView` already uses; one-shot moves use ease-out (`1 - (1-t)^3`) for arrivals, ease-in for departures, ease-out-back for punches. Write the curve as a small static in `Fx`, not a new curve per view.

## Placeholder art
Placeholders are real PNGs at their **final** path and name from `ArtManifest` (`Assets/Art/<Folder>/<key>.png`, list in `docs/SANAT_LISTESI.md`), made once, at the final size and aspect. Flow: UI drops the PNG → `ask` to Test to refresh so Unity imports it and writes the `.meta` (and `KUT > Art > Import & Assign` binds it) → UI commits PNG + `.meta` together through `scripts/roles/gitc.sh`. Never write or edit a texture `.meta` yourself. The artist later overwrites the PNG in place and keeps the `.meta`, so the GUID and every reference survive. Full hand-off: `docs/art-handoff.md`.

## Done means
Every effect reads `Juice.ReduceMotion`, steps on `Anim.Dt`, is skippable when ≥ 0.3 s, has its numbers in `JuiceSettings`, covers nothing in `BubbleAvoid`; before/after captures at 1920×1080 TR and 1280×720 EN named in the handoff entry; `Look` line says what to watch and at which speed.
