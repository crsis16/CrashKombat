using System;
using UnityEngine;
using CrashKombat.Combat;

namespace CrashKombat.Characters
{
    /// <summary>Small A-only simulation driver. C may replace this with its own fixed-step owner.</summary>
    public sealed class CharacterWorld : MonoBehaviour
    {
        [SerializeField] private CharacterActor[] actors;
        [SerializeField] private BCombatConfig combatConfig;
        [SerializeField, Range(0.1f, 2)] private float simulationSpeed = 1;
        [SerializeField] private bool enableHitstop = true;
        [Header("Big Launch opening slow motion")]
        [SerializeField] private bool enableBigLaunchSlowMotion = true;
        [Tooltip("Real-time duration after hitstop. Zero disables the effect.")]
        [SerializeField, Min(0f)] private float bigLaunchSlowMotionDuration = .18f;
        [Tooltip("Multiplier on Simulation Speed during the opening of Big Launch.")]
        [SerializeField, Range(.1f, 1f)] private float bigLaunchSlowMotionScale = .3f;
        private float bigLaunchSlowMotionRemaining;
        private float accumulator;
        private float hitstopRemaining;
        private CombatCoordinator combat;
        private BCombatConfig runtimeCombatConfig;
        private bool itemUsePaused;
        public const float FixedStep = 0.02f;
        public float SimulationSpeed { get => simulationSpeed; set => simulationSpeed = Mathf.Clamp(value, 0.1f, 2); }
        public bool ItemUsePaused { get => itemUsePaused; set { itemUsePaused = value; if (value) accumulator = 0f; } }
        public bool EnableHitstop { get => enableHitstop; set { enableHitstop = value; if (!value) hitstopRemaining = 0; } }
        public float HitstopRemaining => hitstopRemaining;
        public float BigLaunchSlowMotionRemaining => bigLaunchSlowMotionRemaining;
        public CharacterActor[] Actors => actors;
        public event Action<BCombatEvent> CombatEvent;
        public event Action<BCombatEvent, float> HitstopStarted;
        public float MaxBalance => combatConfig ? combatConfig.maxBalance : runtimeCombatConfig ? runtimeCombatConfig.maxBalance : 120f;
        public float DangerBalanceThreshold => combatConfig
            ? combatConfig.EffectiveDangerBalanceThreshold
            : runtimeCombatConfig ? runtimeCombatConfig.EffectiveDangerBalanceThreshold : 100f;
        public int GrapplePressesToLaunch => combatConfig
            ? Mathf.Max(1, combatConfig.grapplePressesToLaunch)
            : runtimeCombatConfig ? Mathf.Max(1, runtimeCombatConfig.grapplePressesToLaunch) : 10;
        public void Configure(CharacterActor[] values) => actors = values;

        private void Awake() => EnsureCombat();

        private void Update()
        {
            AdvanceFrame(Time.unscaledDeltaTime);
        }

        public void AdvanceFrame(float realDeltaTime)
        {
            if (itemUsePaused) return;
            realDeltaTime = Mathf.Max(0f, realDeltaTime);
            if (hitstopRemaining > 0f)
            {
                float paused = Mathf.Min(hitstopRemaining, realDeltaTime);
                hitstopRemaining -= paused;
                realDeltaTime -= paused;
                if (realDeltaTime <= 0f) return;
            }

            if (!enableBigLaunchSlowMotion) bigLaunchSlowMotionRemaining = 0f;
            float remaining = Mathf.Min(realDeltaTime, .1f);
            // Consume real time up to each fixed step and slow-motion boundary. A knockdown
            // raised inside SimulateOnce must affect the rest of this frame immediately.
            while (remaining > .000001f)
            {
                bool slow = bigLaunchSlowMotionRemaining > 0f;
                float speed = simulationSpeed * (slow ? Mathf.Clamp(bigLaunchSlowMotionScale, .1f, 1f) : 1f);
                float slice = Mathf.Min(remaining, Mathf.Max(0f, FixedStep - accumulator) / speed);
                if (slow) slice = Mathf.Min(slice, bigLaunchSlowMotionRemaining);
                accumulator += slice * speed;
                remaining -= slice;
                if (slow) bigLaunchSlowMotionRemaining = Mathf.Max(0f, bigLaunchSlowMotionRemaining - slice);
                if (accumulator + .000001f >= FixedStep)
                {
                    accumulator = Mathf.Max(0f, accumulator - FixedStep);
                    SimulateOnce();
                    // Discard the remainder instead of building catch-up work during hitstop.
                    if (hitstopRemaining > 0f) { accumulator = 0f; return; }
                }
            }
        }

        public void SimulateOnce()
        {
            if (actors == null) return;
            int activeCount = 0;
            foreach (var actor in actors) if (actor && actor.isActiveAndEnabled && actor.Machine != null) activeCount++;
            if (activeCount != 2 || actors.Length != 2)
            {
                foreach (var actor in actors) if (actor && actor.isActiveAndEnabled) actor.Simulate(FixedStep);
                return;
            }

            EnsureCombat();
            combat.BeginStep(FixedStep);
            foreach (var actor in actors) if (actor && actor.isActiveAndEnabled) actor.PrepareSimulation(FixedStep);
            Vector2[] positions = combat.ResolveStep(FixedStep);
            for (int i = 0; i < actors.Length; i++)
                if (actors[i] && actors[i].isActiveAndEnabled) actors[i].CommitSimulation(positions[i]);
        }

        public void ResetAll()
        {
            itemUsePaused = false;
            accumulator = 0;
            hitstopRemaining = 0f;
            bigLaunchSlowMotionRemaining = 0f;
            combat?.Reset();
            if (actors != null) foreach (var actor in actors) if (actor) actor.ResetCharacter();
        }

        public void ResetPlayer(int index)
        {
            if (actors == null || index < 0 || index >= actors.Length || !actors[index]) return;
            bigLaunchSlowMotionRemaining = 0f;
            combat?.ResetPlayer(actors[index].Machine.PlayerId);
            actors[index].ResetCharacter();
        }

        public BCombatantState GetCombatState(int playerId) => combat?.GetState(playerId);
        public GrappleProgress GetGrappleProgress(int playerId) => combat != null ? combat.GetGrappleProgress(playerId) : default;

        private void EnsureCombat()
        {
            if (combat != null || actors == null || actors.Length != 2) return;
            BCombatConfig config = combatConfig;
            if (!config)
            {
                runtimeCombatConfig = ScriptableObject.CreateInstance<BCombatConfig>();
                runtimeCombatConfig.hideFlags = HideFlags.HideAndDontSave;
                config = runtimeCombatConfig;
            }
            combat = new CombatCoordinator(config);
            combat.Bind(actors);
            combat.CombatEvent += OnCombatEvent;
            combat.HitstopRequested += OnHitstopRequested;
        }

        private void OnCombatEvent(BCombatEvent value)
        {
            if (value.type == BCombatEventType.Knockdown && enableBigLaunchSlowMotion)
                bigLaunchSlowMotionRemaining = Mathf.Max(bigLaunchSlowMotionRemaining, Mathf.Max(0f, bigLaunchSlowMotionDuration));
            CombatEvent?.Invoke(value);
        }

        private void OnDisable() => bigLaunchSlowMotionRemaining = 0f;

        private void OnHitstopRequested(BCombatEvent value, float duration)
        {
            if (!enableHitstop) return;
            hitstopRemaining = Mathf.Max(hitstopRemaining, Mathf.Max(0f, duration));
            HitstopStarted?.Invoke(value, duration);
        }

        private void OnDestroy()
        {
            if (combat != null)
            {
                combat.CombatEvent -= OnCombatEvent;
                combat.HitstopRequested -= OnHitstopRequested;
            }
            combat?.Dispose();
            if (runtimeCombatConfig) Destroy(runtimeCombatConfig);
        }
    }
}
