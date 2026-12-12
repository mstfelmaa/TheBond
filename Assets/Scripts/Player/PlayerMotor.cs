using System;
using TheBond.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheBond.Player
{
    /// <summary>
    /// Camera-relative WASD movement on the XZ plane plus a Space / Left Shift dash with cooldown.
    /// The dash grants brief i-frames through Health.IsInvulnerable. Movement stops when the attached Health dies.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Camera whose yaw defines 'forward' for WASD. Falls back to Camera.main.")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Health health;
        [Tooltip("Optional; multiplies move speed and dash cooldown. Leave empty to use one on this object.")]
        [SerializeField] private PlayerStats stats;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 4.5f;
        [SerializeField, Min(0f)] private float gravity = 20f;

        [Header("Dash")]
        [SerializeField, Min(0f)] private float dashSpeed = 16f;
        [SerializeField, Min(0.01f)] private float dashDuration = 0.15f;
        [SerializeField, Min(0f)] private float dashCooldown = 1.25f;
        [Tooltip("Seconds of invulnerability from dash start (Health.IsInvulnerable). 0 = none.")]
        [SerializeField, Min(0f)] private float dashIFrames = 0.22f;

        [Header("Input")]
        [SerializeField] private InputAction moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
        [SerializeField] private InputAction dashAction = new InputAction("Dash", InputActionType.Button, "<Keyboard>/space");

        private CharacterController controller;
        private Vector3 dashDirection;
        private float dashTimeRemaining;
        private float cooldownRemaining;
        private float verticalVelocity;
        private float iFramesRemaining;
        private bool grantedInvulnerability;
        private float lastCooldownTotal = 1f;
        private Vector3 dashStartPosition;
        private Vector3 lungeVelocity;
        private float lungeRemaining;

        public bool IsDashing => dashTimeRemaining > 0f;
        /// <summary>Nominal dash distance in meters (dashSpeed * dashDuration).</summary>
        public float DashDistance => dashSpeed * dashDuration;
        public float DashCooldownRemaining => cooldownRemaining;
        public float DashCooldown => dashCooldown;
        /// <summary>Move speed after PlayerStats.MoveSpeedMultiplier.</summary>
        public float EffectiveMoveSpeed => moveSpeed * (stats != null ? stats.MoveSpeedMultiplier : 1f);
        /// <summary>Dash cooldown after PlayerStats.DashCooldownMultiplier.</summary>
        public float EffectiveDashCooldown => dashCooldown * (stats != null ? stats.DashCooldownMultiplier : 1f);
        /// <summary>When set, used instead of the Move action (AI, cutscenes, tests). Null = player input.</summary>
        public Vector2? MoveInputOverride { get; set; }
        public bool CanDash => enabled && !IsDashing && cooldownRemaining <= 0f;
        /// <summary>HUD: remaining cooldown fraction, 1 right after a dash, 0 when the dash is ready.</summary>
        public float DashCooldownNormalized => cooldownRemaining > 0f ? Mathf.Clamp01(cooldownRemaining / lastCooldownTotal) : 0f;
        /// <summary>True while dash i-frames are active.</summary>
        public bool HasDashIFrames => iFramesRemaining > 0f;
        public float DashIFrames => dashIFrames;
        public Vector3 Velocity { get; private set; }

        /// <summary>Raised with the dash direction when a dash starts.</summary>
        public event Action<Vector3> DashStarted;
        /// <summary>Raised with (start, end) world positions when a dash finishes.</summary>
        public event Action<Vector3, Vector3> DashEnded;

        public Transform CameraTransform { get => cameraTransform; set => cameraTransform = value; }

        private void Reset()
        {
            health = GetComponent<Health>();
            EnsureDefaultBindings();
        }

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (health == null) health = GetComponent<Health>();
            if (stats == null) stats = GetComponent<PlayerStats>();
            EnsureDefaultBindings();
        }

        private void OnEnable()
        {
            moveAction.Enable();
            dashAction.Enable();
            if (health != null) health.Died += HandleDied;
        }

        private void OnDisable()
        {
            moveAction.Disable();
            dashAction.Disable();
            if (health != null) health.Died -= HandleDied;
            EndIFrames();
        }

        private void Update()
        {
            if (controller == null) return; // e.g. Update invoked via SendMessage before Awake (Edit Mode)
            float dt = Time.deltaTime;
            if (cooldownRemaining > 0f) cooldownRemaining = Mathf.Max(0f, cooldownRemaining - dt);
            if (iFramesRemaining > 0f)
            {
                iFramesRemaining -= dt;
                if (iFramesRemaining <= 0f) EndIFrames();
            }

            Vector3 moveDir = ToWorldDirection(MoveInputOverride ?? moveAction.ReadValue<Vector2>());

            if (dashAction.WasPressedThisFrame()) TryDash(moveDir);

            Vector3 displacement;
            if (IsDashing)
            {
                // Clamp to the remaining dash time so dash distance is dashSpeed * dashDuration regardless of frame rate.
                float dashDt = Mathf.Min(dt, dashTimeRemaining);
                dashTimeRemaining -= dashDt;
                if (dashTimeRemaining <= 0f) dashJustEnded = true;
                displacement = dashDirection * (dashSpeed * dashDt);
                Velocity = dashDirection * dashSpeed;
            }
            else
            {
                float speed = EffectiveMoveSpeed;
                displacement = moveDir * (speed * dt);
                Velocity = moveDir * speed;
            }
            if (lungeRemaining > 0f)
            {
                float lungeDt = Mathf.Min(dt, lungeRemaining);
                lungeRemaining -= lungeDt;
                displacement += lungeVelocity * lungeDt;
            }

            verticalVelocity = controller.isGrounded ? -1f : verticalVelocity - gravity * dt;
            controller.Move(displacement + Vector3.up * (verticalVelocity * dt));
            if (dashJustEnded)
            {
                dashJustEnded = false;
                DashEnded?.Invoke(dashStartPosition, transform.position);
            }
        }

        private bool dashJustEnded;

        /// <summary>
        /// Starts a dash in the given world direction (XZ). With no direction, dashes where the player faces.
        /// Returns false while dashing or on cooldown.
        /// </summary>
        public bool TryDash(Vector3 worldDirection)
        {
            if (!CanDash) return false;
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f) worldDirection = transform.forward;
            worldDirection.y = 0f;
            dashDirection = worldDirection.normalized;
            dashTimeRemaining = dashDuration;
            cooldownRemaining = EffectiveDashCooldown;
            lastCooldownTotal = Mathf.Max(0.0001f, cooldownRemaining);
            dashStartPosition = transform.position;
            if (dashIFrames > 0f && health != null)
            {
                iFramesRemaining = dashIFrames;
                if (!health.IsInvulnerable) { health.IsInvulnerable = true; grantedInvulnerability = true; }
            }
            DashStarted?.Invoke(dashDirection);
            return true;
        }

        /// <summary>
        /// Extends the current dash i-frames (or starts new ones) by seconds, through Health.IsInvulnerable, e.g. the
        /// Soul Dash bonus. Ignored when disabled, dead or for non-positive values.
        /// </summary>
        public void AddIFrames(float seconds)
        {
            if (!enabled || !(seconds > 0f) || health == null || health.IsDead) return;
            iFramesRemaining = Mathf.Max(0f, iFramesRemaining) + seconds;
            if (!health.IsInvulnerable) { health.IsInvulnerable = true; grantedInvulnerability = true; }
        }

        /// <summary>Seconds of dash i-frames left (0 when none).</summary>
        public float IFramesRemaining => Mathf.Max(0f, iFramesRemaining);

        /// <summary>True while a melee lunge is still pushing the player.</summary>
        public bool IsLunging => lungeRemaining > 0f;

        /// <summary>
        /// Short forward push (e.g. the blade slash): moves distance metres along worldDirection (XZ) over duration
        /// seconds, on top of normal movement and through the CharacterController, so walls still block it.
        /// Ignored while dashing or disabled.
        /// </summary>
        public void Lunge(Vector3 worldDirection, float distance, float duration)
        {
            worldDirection.y = 0f;
            if (!enabled || IsDashing || !(distance > 0f) || worldDirection.sqrMagnitude < 0.0001f) return;
            duration = Mathf.Max(0.01f, duration);
            lungeVelocity = worldDirection.normalized * (distance / duration);
            lungeRemaining = duration;
        }

        /// <summary>Converts a 2D input vector to a camera-relative world direction on XZ.</summary>
        public Vector3 ToWorldDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f) return Vector3.zero;
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            Vector3 forward = cam != null ? cam.forward : Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) forward = cam != null ? cam.up : Vector3.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            Vector3 dir = right * input.x + forward * input.y;
            return Vector3.ClampMagnitude(dir, 1f);
        }

        // Only clears invulnerability this motor granted, so other systems' IsInvulnerable is left alone.
        private void EndIFrames()
        {
            iFramesRemaining = 0f;
            if (grantedInvulnerability && health != null) health.IsInvulnerable = false;
            grantedInvulnerability = false;
        }

        private void HandleDied(Health _)
        {
            EndIFrames();
            dashTimeRemaining = 0f;
            lungeRemaining = 0f;
            Velocity = Vector3.zero;
            enabled = false;
        }

        private void EnsureDefaultBindings()
        {
            if (moveAction.bindings.Count == 0)
            {
                moveAction.AddCompositeBinding("2DVector")
                    .With("Up", "<Keyboard>/w")
                    .With("Down", "<Keyboard>/s")
                    .With("Left", "<Keyboard>/a")
                    .With("Right", "<Keyboard>/d");
            }
            if (dashAction.bindings.Count == 0) dashAction.AddBinding("<Keyboard>/space");
            bool hasShift = false;
            foreach (InputBinding b in dashAction.bindings) if (b.path == "<Keyboard>/leftShift") hasShift = true;
            if (!hasShift) dashAction.AddBinding("<Keyboard>/leftShift");
        }
    }
}
