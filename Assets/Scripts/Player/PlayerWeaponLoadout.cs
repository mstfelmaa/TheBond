using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>
    /// Primary weapon loadout. On enable it equips <see cref="RunEconomy.EquippedWeapon"/>; keys 1 / 2 / 3 switch to the
    /// Handgun / Shotgun / Melee Blade if <see cref="RunEconomy"/> has it unlocked (locked weapons are ignored).
    /// Switching sets PlayerShooter's weapon, shows that weapon's model in the hand socket (one model active at a
    /// time), moves the muzzle to the model's barrel and hides the aim laser for the blade. The weapon also picks the
    /// right-click skill (PlayerAltFire): Handgun Rail Piercer, Shotgun Concussion Blast, Blade Whirlwind Plasma Slash.
    /// The mouse wheel cycles the unlocked weapons (up = next, down = previous, wrapping, locked ones skipped) with a
    /// short debounce so one notch moves exactly one weapon; it is ignored while paused (timeScale 0) or dead.
    /// </summary>
    [DefaultExecutionOrder(-10)] // before PlayerShooter/HUD read the weapon
    public class PlayerWeaponLoadout : MonoBehaviour
    {
        [SerializeField] private PlayerShooter shooter;
        [SerializeField] private Health health;

        [Header("Hand models (children of the weapon socket)")]
        [SerializeField] private GameObject handgunModel;
        [SerializeField] private GameObject shotgunModel;
        [SerializeField] private GameObject bladeModel;

        [Header("Muzzle per weapon (socket-local)")]
        [Tooltip("Muzzle transform moved to the equipped weapon's barrel tip. Usually PlayerShooter's muzzle.")]
        [SerializeField] private Transform muzzle;
        [SerializeField] private Vector3 handgunMuzzle = new Vector3(0f, 0.05f, 0.185f);
        [SerializeField] private Vector3 shotgunMuzzle = new Vector3(0f, 0.05f, 0.5f);
        [SerializeField] private Vector3 bladeMuzzle = new Vector3(0f, 0.05f, 0.185f);
        [Tooltip("Aim laser, hidden while the blade is equipped.")]
        [SerializeField] private PlayerAimLaser aimLaser;

        [Header("Input")]
        [SerializeField] private InputAction handgunAction = new InputAction("Weapon1", InputActionType.Button, "<Keyboard>/1");
        [SerializeField] private InputAction shotgunAction = new InputAction("Weapon2", InputActionType.Button, "<Keyboard>/2");
        [SerializeField] private InputAction bladeAction = new InputAction("Weapon3", InputActionType.Button, "<Keyboard>/3");
        [Tooltip("Mouse wheel (value, y): > 0 = next weapon, < 0 = previous.")]
        [SerializeField] private InputAction scrollAction = new InputAction("WeaponScroll", InputActionType.Value, "<Mouse>/scroll/y");
        [Tooltip("Minimum seconds (unscaled) between two wheel switches.")]
        [SerializeField, Min(0f)] private float scrollDebounce = 0.12f;
        [Tooltip("Wheel values smaller than this are ignored (trackpad jitter).")]
        [SerializeField, Min(0f)] private float scrollDeadZone = 0.01f;

        private static readonly WeaponId[] Order = { WeaponId.Handgun, WeaponId.Shotgun, WeaponId.MeleeBlade };
        private float nextScrollTime = float.NegativeInfinity;

        public WeaponId CurrentWeapon { get; private set; } = WeaponId.Handgun;
        /// <summary>The hand model shown for the current weapon (may be null if unassigned).</summary>
        public GameObject ActiveModel => ModelFor(CurrentWeapon);
        public int SwitchCount { get; private set; }
        /// <summary>Seconds (unscaled) between two wheel switches.</summary>
        public float ScrollDebounce => scrollDebounce;
        /// <summary>Right-click skill of the current weapon (Rail Piercer / Concussion Blast / Whirlwind Plasma Slash).</summary>
        public AltSkill CurrentAltSkill => PlayerAltFire.SkillFor(CurrentWeapon);
        /// <summary>HUD label for a weapon's right-click skill.</summary>
        public static string AltSkillName(WeaponId weapon) =>
            weapon == WeaponId.Shotgun ? "Concussion Blast" : weapon == WeaponId.MeleeBlade ? "Whirlwind Plasma Slash" : "Overcharged Rail Piercer";

        /// <summary>Raised after the loadout switched weapon (and model).</summary>
        public event Action<WeaponId> Switched;

        private void Awake()
        {
            if (shooter == null) shooter = GetComponent<PlayerShooter>();
            if (health == null) health = GetComponent<Health>();
            if (muzzle == null && shooter != null) muzzle = shooter.Muzzle;
            if (aimLaser == null) aimLaser = GetComponentInChildren<PlayerAimLaser>(true);
            if (handgunAction.bindings.Count == 0) handgunAction.AddBinding("<Keyboard>/1");
            if (shotgunAction.bindings.Count == 0) shotgunAction.AddBinding("<Keyboard>/2");
            if (bladeAction.bindings.Count == 0) bladeAction.AddBinding("<Keyboard>/3");
            if (scrollAction.bindings.Count == 0) scrollAction.AddBinding("<Mouse>/scroll/y");
        }

        private void OnEnable()
        {
            handgunAction.Enable(); shotgunAction.Enable(); bladeAction.Enable(); scrollAction.Enable();
            RunEconomy.WeaponChanged += HandleEconomyWeapon;
            Apply(RunEconomy.EquippedWeapon, force: true);
        }

        private void OnDisable()
        {
            handgunAction.Disable(); shotgunAction.Disable(); bladeAction.Disable(); scrollAction.Disable();
            RunEconomy.WeaponChanged -= HandleEconomyWeapon;
        }

        private void Update()
        {
            if (handgunAction.WasPressedThisFrame()) TrySelect(WeaponId.Handgun);
            else if (shotgunAction.WasPressedThisFrame()) TrySelect(WeaponId.Shotgun);
            else if (bladeAction.WasPressedThisFrame()) TrySelect(WeaponId.MeleeBlade);
            else
            {
                float wheel = scrollAction.ReadValue<float>();
                if (Mathf.Abs(wheel) > scrollDeadZone) TryCycleWeapon(wheel > 0f ? 1 : -1);
            }
        }

        /// <summary>
        /// Mouse-wheel step: moves <paramref name="step"/>'s sign one unlocked weapon forward (+) or back (-) in
        /// Handgun -> Shotgun -> Melee Blade order, wrapping and skipping locked weapons. False while paused
        /// (timeScale 0), dead, inside the debounce window, for step 0, or when no other weapon is unlocked.
        /// </summary>
        public bool TryCycleWeapon(int step)
        {
            if (step == 0 || Time.timeScale <= 0f) return false;
            if (health != null && health.IsDead) return false;
            float now = Time.unscaledTime;
            if (now < nextScrollTime) return false;
            int dir = step > 0 ? 1 : -1;
            int start = Array.IndexOf(Order, CurrentWeapon);
            if (start < 0) start = 0;
            for (int i = 1; i < Order.Length; i++)
            {
                WeaponId candidate = Order[((start + dir * i) % Order.Length + Order.Length) % Order.Length];
                if (!RunEconomy.IsWeaponUnlocked(candidate)) continue;
                if (!TrySelect(candidate)) return false;
                nextScrollTime = now + scrollDebounce;
                return true;
            }
            return false;
        }

        /// <summary>Clears the wheel debounce (tests / tools).</summary>
        public void ResetScrollDebounce() => nextScrollTime = float.NegativeInfinity;

        /// <summary>Quick switch (keys 1/2/3). Equips through RunEconomy; false if locked or the player is dead.</summary>
        public bool TrySelect(WeaponId weapon)
        {
            if (health != null && health.IsDead) return false;
            if (!RunEconomy.TryEquipWeapon(weapon)) return false;
            Apply(weapon, force: false); // RunEconomy raises no event when the weapon was already equipped
            return true;
        }

        private void HandleEconomyWeapon(WeaponId weapon)
        {
            if (health != null && health.IsDead) return;
            Apply(weapon, force: false);
        }

        private void Apply(WeaponId weapon, bool force)
        {
            bool changed = weapon != CurrentWeapon;
            if (!changed && !force) return;
            CurrentWeapon = weapon;
            if (shooter != null) shooter.SetWeapon(weapon);

            SetModel(handgunModel, weapon == WeaponId.Handgun);
            SetModel(shotgunModel, weapon == WeaponId.Shotgun);
            SetModel(bladeModel, weapon == WeaponId.MeleeBlade);

            if (muzzle != null)
                muzzle.localPosition = weapon == WeaponId.Shotgun ? shotgunMuzzle : weapon == WeaponId.MeleeBlade ? bladeMuzzle : handgunMuzzle;
            if (aimLaser != null)
            {
                bool gun = weapon != WeaponId.MeleeBlade;
                aimLaser.enabled = gun;
                var line = aimLaser.GetComponent<LineRenderer>();
                if (!gun && line != null) line.enabled = false;
            }

            if (changed) { SwitchCount++; Switched?.Invoke(weapon); }
        }

        private GameObject ModelFor(WeaponId weapon) =>
            weapon == WeaponId.Shotgun ? shotgunModel : weapon == WeaponId.MeleeBlade ? bladeModel : handgunModel;

        private static void SetModel(GameObject model, bool on)
        {
            if (model != null && model.activeSelf != on) model.SetActive(on);
        }
    }
}
