using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace CrashKombat.Characters
{
    [RequireComponent(typeof(CharacterMotor))]
    public sealed class CharacterActor : MonoBehaviour
    {
        [SerializeField] private int playerId = 1;
        [SerializeField] private CharacterTuning tuning;
        [SerializeField] private InputActionAsset controls;
        [SerializeField, InspectorName("Spawn Position")]
        [Tooltip("World-space position used when the character initializes or resets.")]
        private Vector2 spawn;
        private CharacterInputSource input;
        private readonly List<CharacterInputEvent> events = new List<CharacterInputEvent>();
        private bool suspended, focused = true;

        public CharacterMachine Machine { get; private set; }
        public CharacterMotor Motor { get; private set; }
        public CharacterTuning Tuning => tuning;
        public CharacterInputSource InputSource => input;
        public CharacterSnapshot Snapshot => new CharacterSnapshot(Machine);
        public event Action<CharacterSnapshot> SnapshotUpdated;
        public event Action<CharacterActor, double> GrappleAttackPressed;
        public event Action<CharacterActor> GrappleBackstepRequested;
        public event Action<string> DebugEvent;

        private void Awake() { if (tuning && controls) Initialize(playerId, tuning, controls); }

        public void Initialize(int id, CharacterTuning settings, InputActionAsset actionAsset)
        {
            input?.Dispose();
            if (tuning && Machine != null) Destroy(tuning);
            playerId = id; tuning = Instantiate(settings); tuning.name = settings.name + " (Runtime)";
            controls = actionAsset; Motor = GetComponent<CharacterMotor>();
            Motor.Teleport(spawn);
            Machine = new CharacterMachine(id, tuning, spawn);
            Machine.StateChanged += (from, to) => DebugEvent?.Invoke($"P{id} {from} -> {to}");
            Machine.AttackStarted += action => DebugEvent?.Invoke($"P{id} attack #{action} started");
            Machine.AttackEnded += action => DebugEvent?.Invoke($"P{id} attack #{action} ended");
            Machine.DecisionLogged += message => DebugEvent?.Invoke($"P{id} {message}");
            Machine.GrappleAttackPressed += time => GrappleAttackPressed?.Invoke(this, time);
            Machine.GrappleBackstepRequested += () => GrappleBackstepRequested?.Invoke(this);
            input = new CharacterInputSource(actionAsset, id);
            UpdateReception();
        }

        public void Simulate(float dt)
        {
            if (Machine == null) return;
            PrepareSimulation(dt);
            CommitSimulation(Machine.Position);
        }

        public void PrepareSimulation(float dt)
        {
            if (Machine == null) return;
            input.DrainTo(events);
            Machine.Step(dt, events, InputState.currentTime);
        }

        public Vector2 CommitSimulation(Vector2 position)
        {
            if (Machine == null) return position;
            Machine.CommitPosition(Motor.Apply(this, position));
            SnapshotUpdated?.Invoke(Snapshot);
            return Machine.Position;
        }

        public void LogCombatEvent(string message) => DebugEvent?.Invoke(message);

        public void SetInputSuspended(bool value)
        {
            if (suspended == value) return;
            suspended = value; Machine?.SuspendInputGestures(); UpdateReception();
        }

        public void SetControlsEnabled(bool enabled)
        { Machine?.SetControlsEnabled(enabled); UpdateReception(); }

        public void ResetCharacter()
        {
            Machine.Reset(spawn); Motor.Teleport(spawn); UpdateReception();
            SnapshotUpdated?.Invoke(Snapshot);
        }

        public void ResetCharacter(Vector2 position)
        {
            spawn = position;
            ResetCharacter();
        }

        // B integration: duration/displacement are decisions made by the combat module.
        public void ApplyReaction(CharacterState state, Vector2 displacement, float seconds)
        { Machine.ApplyReaction(state, displacement, seconds); UpdateReception(); }
        public void EnterGrapple() { Machine.EnterGrapple(); UpdateReception(); }
        public void ExitGrapple()
        {
            Machine.ExitGrapple();
            if (input != null) Machine.SynchronizeMovement(input.LeftPressed, input.RightPressed);
            UpdateReception();
        }
        public void QueueGrappleMotion(Vector2 displacement) => Machine.QueueGrappleMotion(displacement);
        public void ResolveGrappleBackstep(bool approved) => Machine.ResolveGrappleBackstep(approved);
        public void EndAttack() => Machine.EndAttack();

        private void OnApplicationFocus(bool value)
        { focused = value; Machine?.SuspendInputGestures(); UpdateReception(); }
        private void OnEnable() => UpdateReception();
        private void OnDisable() { Machine?.SuspendInputGestures(); input?.SetReceiving(false); }
        private void UpdateReception()
        { input?.SetReceiving(isActiveAndEnabled && focused && !suspended && Machine.ControlsEnabled); }
        private void OnDestroy()
        {
            input?.Dispose();
            if (tuning && tuning.name.EndsWith(" (Runtime)")) Destroy(tuning);
        }

        // Called only by the editor scene builder, before play mode.
        public void Configure(int id, CharacterTuning settings, InputActionAsset actionAsset)
        { playerId = id; tuning = settings; controls = actionAsset; spawn = transform.position; }

        private void Reset() => spawn = transform.position;
    }
}
