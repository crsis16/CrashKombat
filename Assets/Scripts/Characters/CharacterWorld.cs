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
        private float accumulator;
        private float hitstopRemaining;
        private CombatCoordinator combat;
        private BCombatConfig runtimeCombatConfig;
        public const float FixedStep = 0.02f;
        public float SimulationSpeed { get => simulationSpeed; set => simulationSpeed = Mathf.Clamp(value, 0.1f, 2); }
        public bool EnableHitstop { get => enableHitstop; set { enableHitstop = value; if (!value) hitstopRemaining = 0; } }
        public float HitstopRemaining => hitstopRemaining;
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
            realDeltaTime = Mathf.Max(0f, realDeltaTime);
            if (hitstopRemaining > 0f)
            {
                float paused = Mathf.Min(hitstopRemaining, realDeltaTime);
                hitstopRemaining -= paused;
                realDeltaTime -= paused;
                if (realDeltaTime <= 0f) return;
            }

            accumulator += Mathf.Min(realDeltaTime, 0.1f) * simulationSpeed;
            while (accumulator >= FixedStep && hitstopRemaining <= 0f)
            { SimulateOnce(); accumulator -= FixedStep; }
            // A freeze must not create a backlog of catch-up simulation on resume.
            if (hitstopRemaining > 0f) accumulator = 0f;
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
            accumulator = 0;
            hitstopRemaining = 0f;
            combat?.Reset();
            if (actors != null) foreach (var actor in actors) if (actor) actor.ResetCharacter();
        }

        public void ResetPlayer(int index)
        {
            if (actors == null || index < 0 || index >= actors.Length || !actors[index]) return;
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

        private void OnCombatEvent(BCombatEvent value) => CombatEvent?.Invoke(value);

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
