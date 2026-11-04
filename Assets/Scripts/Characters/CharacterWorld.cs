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
        private float accumulator;
        private CombatCoordinator combat;
        private BCombatConfig runtimeCombatConfig;
        public const float FixedStep = 0.02f;
        public bool Paused { get; private set; }
        public float SimulationSpeed { get => simulationSpeed; set => simulationSpeed = Mathf.Clamp(value, 0.1f, 2); }
        public CharacterActor[] Actors => actors;
        public int GrapplePressesToLaunch => combatConfig
            ? Mathf.Max(1, combatConfig.grapplePressesToLaunch)
            : runtimeCombatConfig ? Mathf.Max(1, runtimeCombatConfig.grapplePressesToLaunch) : 50;
        public void Configure(CharacterActor[] values) => actors = values;

        private void Awake() => EnsureCombat();

        private void Update()
        {
            if (Paused) return;
            accumulator += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * simulationSpeed;
            while (accumulator >= FixedStep)
            { SimulateOnce(); accumulator -= FixedStep; }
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

        public void SetPaused(bool paused)
        {
            Paused = paused; accumulator = 0;
            if (actors == null) return;
            foreach (var actor in actors) if (actor) actor.SetInputSuspended(paused);
        }
        public void SingleStep() { if (Paused) SimulateOnce(); }
        public void ResetAll()
        { accumulator = 0; combat?.Reset(); if (actors != null) foreach (var actor in actors) if (actor) actor.ResetCharacter(); }

        public void ResetPlayer(int index)
        {
            if (actors == null || index < 0 || index >= actors.Length || !actors[index]) return;
            combat?.ResetPlayer(actors[index].Machine.PlayerId);
            actors[index].ResetCharacter();
        }

        public BCombatantState GetCombatState(int playerId) => combat?.GetState(playerId);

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
        }

        private void OnDestroy()
        {
            combat?.Dispose();
            if (runtimeCombatConfig) Destroy(runtimeCombatConfig);
        }
        private void OnApplicationFocus(bool focused)
        { if (!focused) SetPaused(true); }
    }
}
