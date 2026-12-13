using System;
using System.Collections.Generic;
using TheBond.Bond;
using TheBond.Narrative;
using TheBond.Player;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TheBond.Managers
{
    /// <summary>
    /// Arena win/lose state. The arena is clear when every listed enemy is dead or removed;
    /// the game is over when the player dies. Presentation lives in ArenaHud and ArenaAudio.
    /// </summary>
    public class ArenaFlow : MonoBehaviour
    {
        [SerializeField] Health player;
        [SerializeField] Health[] enemies;
        [Header("Sector")]
        [SerializeField] string sectorTitle = "";
        [Tooltip("Scene loaded by LoadNextSector (Build Settings name). The final sector points back to the first.")]
        [SerializeField] string nextScene = "";
        [Tooltip("Final sector: clearing it completes the mission.")]
        [SerializeField] bool finalSector;
        [Header("Narrative")]
        [Tooltip("1-based sector number (1-5) used by CampaignScript (arrival, choice and ending lines). 0 = no narrative.")]
        [SerializeField] int sectorNumber;
        [Tooltip("Scene a full-run retry loads (Build Settings name).")]
        [SerializeField] string firstScene = "FirstArena";
        bool gameOver;
        bool clear;
        IReadOnlyList<NarrativeLine> arrivalLines;
        NarrativeOption? choiceThisVisit;

        public bool IsGameOver => gameOver;
        public bool IsClear => clear;

        /// <summary>HP restored between sectors (no full heal: the operative carries her wounds forward).</summary>
        public const float SectorRecovery = 28f;
        /// <summary>True once this sector applied HP carried over from the previous one.</summary>
        public bool CarriedHealthApplied { get; private set; }
        /// <summary>Set when carried HP was applied; the HUD shows "+28 HP RECOVERY" and clears it.</summary>
        public bool RecoveryToastPending { get; set; }
        public Health Player => player;

        /// <summary>Below this height (m) the live operative has left the arena: she is snapped back onto the NavMesh.</summary>
        public const float FallLimit = -1.5f;
        /// <summary>True while a dialogue / choice card or the buff picker is up and her movement is held still.</summary>
        public bool OperativeMotionFrozen { get; private set; }
        /// <summary>Times the fall safety net put her back on the floor this visit.</summary>
        public int SafetySnaps { get; private set; }
        /// <summary>The last grounded spot on the NavMesh she stood on (fallback for the safety net).</summary>
        public Vector3 LastSafePosition => lastSafe;
        /// <summary>The fade that keeps her visible behind columns (on Camera.main).</summary>
        public CameraOccluderFade OccluderFade => occluderFade;
        /// <summary>Raised after the safety net moves her: the spot she was put on.</summary>
        public event Action<Vector3> SafetySnapped;

        ArenaHud hud;
        PlayerMotor frozenMotor;
        CameraOccluderFade occluderFade;
        Vector3 lastSafe;
        bool hasSafe;
        public string SectorTitle => sectorTitle;
        public string NextScene => nextScene;
        public bool IsFinalSector => finalSector;
        public int SectorNumber => sectorNumber;
        public string FirstScene => firstScene;

        /// <summary>The run's single Bond, kept across sector loads.</summary>
        public BondState Bond => NarrativeRun.Bond;

        /// <summary>Lines shown on arrival: the sector's entry, plus the retry line on Sector 01 after a full-run retry.</summary>
        public IReadOnlyList<NarrativeLine> ArrivalLines => arrivalLines ??= BuildArrivalLines();

        /// <summary>The prompt shown on this sector's clear card, or null (final sector / no narrative).</summary>
        public NarrativeChoice ClearChoice => !finalSector && CampaignScript.HasChoiceAfter(sectorNumber) ? CampaignScript.GetChoiceAfter(sectorNumber) : null;

        /// <summary>True once a reply was picked on this visit's clear card (or there is nothing to pick).</summary>
        public bool ChoiceResolved => ClearChoice == null || choiceThisVisit.HasValue;

        /// <summary>The reply picked on this visit, if any.</summary>
        public NarrativeOption? ChosenOption => choiceThisVisit;

        /// <summary>NEXT SECTOR is unlocked once the reply (where offered) is picked.</summary>
        public bool ReadyToAdvance => ChoiceResolved;

        /// <summary>The player's PlayerStats, when the player has one.</summary>
        public PlayerStats PlayerStats => player != null ? player.GetComponent<PlayerStats>() : null;

        /// <summary>Ending lines for the run's Bond tier (final sector only).</summary>
        public IReadOnlyList<NarrativeLine> EndingLines => finalSector ? CampaignScript.GetEnding(Bond.Tier) : null;

        /// <summary>The two memories shown over Game Over.</summary>
        public IReadOnlyList<NarrativeLine> DefeatLines
        {
            get
            {
                var lines = new List<NarrativeLine>(CampaignScript.GoodMemory);
                lines.AddRange(CampaignScript.SeparationMemory);
                return lines;
            }
        }

        /// <summary>Raised once when every enemy is down.</summary>
        public event Action Cleared;
        /// <summary>Raised once when the player dies.</summary>
        public event Action GameOver;

        public void Configure(Health playerHealth, Health[] enemyHealth)
        {
            player = playerHealth;
            enemies = enemyHealth;
        }

        public void ConfigureSector(string title, string next, bool isFinal)
        {
            sectorTitle = title;
            nextScene = next;
            finalSector = isFinal;
        }

        public void ConfigureNarrative(int number, string first)
        {
            sectorNumber = number;
            firstScene = first;
        }

        void Awake()
        {
            // Resolve now, so the retry flag is consumed by the sector that is actually being entered.
            arrivalLines = BuildArrivalLines();
        }

        void Start()
        {
            // Every sector starts with Last Stand available again (CORE: PlayerLastStand.ResetLastStand).
            if (player != null && player.TryGetComponent(out PlayerLastStand lastStand)) lastStand.ResetLastStand();
            ApplyCarriedHealth();
            // The buffs this sector was entered with: dying or restarting rolls back to them.
            if (!NarrativeRun.HasSectorBuffCheckpoint) NarrativeRun.SaveSectorBuffCheckpoint();
            hud = GetComponent<ArenaHud>();
            if (player != null)
            {
                lastSafe = player.transform.position;
                hasSafe = true;
            }
            WireOccluderFade();
        }

        /// <summary>Puts the occluder fade on the active camera, aimed at the operative.</summary>
        void WireOccluderFade()
        {
            Camera cam = Camera.main;
            if (cam == null || player == null) return;
            occluderFade = cam.GetComponent<CameraOccluderFade>();
            if (occluderFade == null) occluderFade = cam.gameObject.AddComponent<CameraOccluderFade>();
            occluderFade.Configure(player.transform);
        }

        void LateUpdate()
        {
            if (player == null) return;
            bool dialogue = hud != null && (hud.TerminalPickerVisible || hud.OverlayVisible);
            SetMotionFrozen(dialogue && !player.IsDead);
            if (player.IsDead) return;
            if (player.transform.position.y < FallLimit) SnapToSafeGround();
            else if (Time.frameCount % 6 == 0) RecordSafeGround();
        }

        /// <summary>Holds the operative still (PlayerMotor off, so no input, dash momentum or gravity moves her) while a
        /// dialogue card or the picker is up; hands control back once it closes. Controls the HUD's own pause holds are
        /// left to the HUD.</summary>
        void SetMotionFrozen(bool frozen)
        {
            if (frozen == OperativeMotionFrozen) return;
            OperativeMotionFrozen = frozen;
            if (frozen)
            {
                var motor = player.GetComponent<PlayerMotor>();
                if (motor != null && motor.enabled) { motor.enabled = false; frozenMotor = motor; }
                if (player.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
            else
            {
                if (frozenMotor != null && !frozenMotor.enabled && !(hud != null && hud.HoldsControl(frozenMotor))) frozenMotor.enabled = true;
                frozenMotor = null;
            }
        }

        void RecordSafeGround()
        {
            Vector3 p = player.transform.position;
            var controller = player.GetComponent<CharacterController>();
            if (controller != null && !controller.isGrounded) return;
            if (Mathf.Abs(p.y) > 0.5f) return;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 0.6f, NavMesh.AllAreas))
            {
                lastSafe = hit.position;
                hasSafe = true;
            }
        }

        /// <summary>Puts a fallen operative back on the nearest NavMesh floor (or her last safe spot) with no motion left.</summary>
        public bool SnapToSafeGround()
        {
            if (player == null || player.IsDead) return false;
            Vector3 p = player.transform.position;
            Vector3 destination;
            if (NavMesh.SamplePosition(new Vector3(p.x, 0f, p.z), out NavMeshHit hit, 8f, NavMesh.AllAreas)) destination = hit.position;
            else if (hasSafe) destination = lastSafe;
            else return false;
            destination.y = Mathf.Max(destination.y, 0f) + 0.05f;
            var controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.position = destination;
            if (controller != null) controller.enabled = true;
            if (player.TryGetComponent(out Rigidbody body) && !body.isKinematic) body.linearVelocity = Vector3.zero;
            lastSafe = destination;
            hasSafe = true;
            SafetySnaps++;
            SafetySnapped?.Invoke(destination);
            return true;
        }

        /// <summary>Brings the operative down to the HP she carried out of the previous sector (+ the recovery).
        /// Last Stand is switched off for the adjustment so it can never be spent here.</summary>
        void ApplyCarriedHealth()
        {
            if (player == null || !NarrativeRun.SavedOperativeHealth.HasValue) return;
            float target = Mathf.Clamp(NarrativeRun.SavedOperativeHealth.Value, 1f, player.MaxHealth);
            float loss = player.CurrentHealth - target;
            if (loss > 0f)
            {
                player.TryGetComponent(out PlayerLastStand lastStand);
                bool wasEnabled = lastStand != null && lastStand.enabled;
                if (lastStand != null) lastStand.enabled = false;
                bool invulnerable = player.IsInvulnerable;
                player.IsInvulnerable = false;
                player.TryDamage(loss, player.Domain);
                player.IsInvulnerable = invulnerable;
                if (lastStand != null) lastStand.enabled = wasEnabled;
            }
            CarriedHealthApplied = true;
            RecoveryToastPending = true;
        }

        IReadOnlyList<NarrativeLine> BuildArrivalLines()
        {
            if (sectorNumber < 1 || sectorNumber > CampaignScript.SectorCount) return Array.Empty<NarrativeLine>();
            var lines = new List<NarrativeLine>(CampaignScript.GetEntry(sectorNumber));
            if (sectorNumber == 1 && NarrativeRun.ConsumeRetry()) lines.Add(CampaignScript.RetryEntry);
            return lines;
        }

        /// <summary>
        /// Picks a reply on the clear card: applies its BondDelta once and returns it. Later calls on the same
        /// visit return the first pick. Returns null when there is no choice or the sector is not clear.
        /// </summary>
        public NarrativeOption? Choose(int optionIndex)
        {
            if (!clear || ClearChoice == null) return null;
            if (choiceThisVisit.HasValue) return choiceThisVisit;
            if (optionIndex < 0 || optionIndex >= ClearChoice.Options.Count) return null;
            choiceThisVisit = NarrativeRun.Choose(sectorNumber, optionIndex);
            return choiceThisVisit;
        }

        /// <summary>Living enemies of the given domain (destroyed enemies count as dead).</summary>
        public int RemainingEnemies(DamageDomain domain)
        {
            if (enemies == null) return 0;
            int count = 0;
            foreach (Health enemy in enemies)
                if (enemy != null && !enemy.IsDead && enemy.Domain == domain) count++;
            return count;
        }

        void Update()
        {
            if (gameOver || clear) return;
            if (player == null || player.IsDead)
            {
                gameOver = true;
                // Death strips only what this sector gave (picks and level-ups); earlier sectors' buffs stay.
                NarrativeRun.RestoreSectorBuffCheckpoint();
                GameOver?.Invoke();
                return;
            }
            if (enemies == null || enemies.Length == 0) return;
            foreach (Health enemy in enemies)
                if (enemy != null && !enemy.IsDead) return;
            clear = true;
            Cleared?.Invoke();
        }

        /// <summary>
        /// Loads the next sector. After the final sector this is PLAY AGAIN: a fresh run (Bond back to 50)
        /// starting at the first sector.
        /// </summary>
        public void LoadNextSector()
        {
            if (string.IsNullOrEmpty(nextScene)) return;
            if (finalSector) NarrativeRun.ResetRun();
            else
            {
                if (player != null && !player.IsDead)
                    NarrativeRun.SavedOperativeHealth = Mathf.Min(player.MaxHealth, player.CurrentHealth + SectorRecovery);
                // Bank this cleared sector's buffs for the rest of the run.
                NarrativeRun.SaveSectorBuffCheckpoint();
            }
            Time.timeScale = 1f;
            SceneManager.LoadScene(nextScene);
        }

        /// <summary>Title screen scene (Build Settings index 0).</summary>
        public const string MainMenuScene = "MainMenu";

        /// <summary>Ends the run and goes back to the title screen; with <paramref name="openArmory"/> the armory opens on arrival.
        /// Saved CPU, unlocks and the loadout are kept (RunEconomy saves them as they change).</summary>
        public void LoadMainMenu(bool openArmory = false)
        {
            NarrativeRun.ResetRun();
            MainMenu.OpenArmoryOnLoad = openArmory;
            Time.timeScale = 1f;
            SceneManager.LoadScene(MainMenuScene);
        }

        /// <summary>Full-run retry: Bond back to 50, back to the first sector with the retry line.</summary>
        public void RetryRun()
        {
            NarrativeRun.BeginRetry();
            Time.timeScale = 1f;
            SceneManager.LoadScene(firstScene);
        }

        /// <summary>
        /// Reloads the active scene. After a defeat in Sector 01 this is a full-run retry (the run has not
        /// progressed yet); in later sectors the run's Bond is kept.
        /// </summary>
        public void Restart()
        {
            if (gameOver && sectorNumber == 1) NarrativeRun.BeginRetry();
            else NarrativeRun.RestoreSectorBuffCheckpoint();   // replay the sector with the buffs it was entered with
            Time.timeScale = 1f;
            Scene active = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // Scenes outside Build Settings (FirstArena for now) can only be reloaded by path in the editor.
            if (active.buildIndex < 0)
            {
                UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(active.path, new LoadSceneParameters(LoadSceneMode.Single));
                return;
            }
#endif
            SceneManager.LoadScene(active.buildIndex);
        }
    }
}
