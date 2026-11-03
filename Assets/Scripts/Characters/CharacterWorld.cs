using UnityEngine;

namespace CrashKombat.Characters
{
    /// <summary>Small A-only simulation driver. C may replace this with its own fixed-step owner.</summary>
    public sealed class CharacterWorld : MonoBehaviour
    {
        [SerializeField] private CharacterActor[] actors;
        [SerializeField, Range(0.1f, 2)] private float simulationSpeed = 1;
        private float accumulator;
        public const float FixedStep = 0.02f;
        public bool Paused { get; private set; }
        public float SimulationSpeed { get => simulationSpeed; set => simulationSpeed = Mathf.Clamp(value, 0.1f, 2); }
        public CharacterActor[] Actors => actors;
        public void Configure(CharacterActor[] values) => actors = values;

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
            foreach (var actor in actors) if (actor && actor.isActiveAndEnabled) actor.Simulate(FixedStep);
        }

        public void SetPaused(bool paused)
        {
            Paused = paused; accumulator = 0;
            if (actors == null) return;
            foreach (var actor in actors) if (actor) actor.SetInputSuspended(paused);
        }
        public void SingleStep() { if (Paused) SimulateOnce(); }
        public void ResetAll()
        { accumulator = 0; if (actors != null) foreach (var actor in actors) if (actor) actor.ResetCharacter(); }
        private void OnApplicationFocus(bool focused)
        { if (!focused) SetPaused(true); }
    }
}
