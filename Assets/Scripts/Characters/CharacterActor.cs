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
        [Header("Device assignment")]
        [SerializeField] private bool useKeyboard = true;
        [Tooltip("-1 disables gamepad. Assign different indices to the two players (0 = first connected pad).")]
        [SerializeField, Min(-1)] private int gamepadIndex = -1;
        [SerializeField, InspectorName("Spawn Position")]
        [Tooltip("World-space position used when the character initializes or resets.")]
        private Vector2 spawn;
        private CharacterInputSource input;
        private readonly List<CharacterInputEvent> events = new List<CharacterInputEvent>();
        private bool focused = true;

        public CharacterMachine Machine { get; private set; }
        public CharacterMotor Motor { get; private set; }
        public CharacterTuning Tuning => tuning;
        public CharacterInputSource InputSource => input;
        public float OutgoingPushDistanceMultiplier { get; set; } = 1f;
        public float IncomingPushDistanceMultiplier { get; set; } = 1f;
        public CharacterSnapshot Snapshot => new CharacterSnapshot(Machine);
        public event Action<CharacterSnapshot> SnapshotUpdated;
        public event Action<CharacterActor, double> GrappleAttackPressed;
        public event Action<CharacterActor> GrappleBackstepRequested;
        public event Action<int> AttackStarted;
        public event Action<int> AttackEnded;

        private void Awake() { if (tuning && controls) Initialize(playerId, tuning, controls); }

        public void Initialize(int id, CharacterTuning settings, InputActionAsset actionAsset)
        {
            input?.Dispose();
            if (tuning && Machine != null) Destroy(tuning);
            playerId = id; tuning = Instantiate(settings); tuning.name = settings.name + " (Runtime)";
            controls = actionAsset; Motor = GetComponent<CharacterMotor>();
            Motor.Teleport(spawn);
            Machine = new CharacterMachine(id, tuning, spawn);
            Machine.GrappleAttackPressed += time => GrappleAttackPressed?.Invoke(this, time);
            Machine.GrappleBackstepRequested += () => GrappleBackstepRequested?.Invoke(this);
            Machine.AttackStarted += idValue => AttackStarted?.Invoke(idValue);
            Machine.AttackEnded += idValue => AttackEnded?.Invoke(idValue);
            input = new CharacterInputSource(actionAsset, id);
            RefreshDevices();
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

        public void SetControlsEnabled(bool enabled)
        { Machine?.SetControlsEnabled(enabled); UpdateReception(); }

        public void BeginItemUsePause() => input?.BeginItemUsePause();

        public void EndItemUsePause()
        {
            if (Machine == null || input == null) return;
            input.EndItemUsePause(InputState.currentTime);
            input.DrainTo(events);
            Machine.Step(0f, events, InputState.currentTime);
            SnapshotUpdated?.Invoke(Snapshot);
        }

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
        { Machine.ApplyReaction(state, displacement, seconds); }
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
        public void ConfirmAttackContact() => Machine.ConfirmAttackContact();

        private void RefreshDevices()
        {
            if (input == null) return;
            var devices = new List<InputDevice>();
            if (useKeyboard && Keyboard.current != null) devices.Add(Keyboard.current);
            if (gamepadIndex >= 0 && gamepadIndex < Gamepad.all.Count) devices.Add(Gamepad.all[gamepadIndex]);
            input.SetDevices(devices.ToArray());
        }

        public void SetInputDevices(bool keyboard, int padIndex)
        {
            useKeyboard = keyboard; gamepadIndex = Mathf.Max(-1, padIndex);
            Machine?.SuspendInputGestures(); RefreshDevices();
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Keyboard) && !(device is Gamepad)) return;
            if (change != InputDeviceChange.Added && change != InputDeviceChange.Removed &&
                change != InputDeviceChange.Disconnected && change != InputDeviceChange.Reconnected) return;
            Machine?.SuspendInputGestures(); RefreshDevices();
        }

        private void OnApplicationFocus(bool value)
        { focused = value; Machine?.SuspendInputGestures(); UpdateReception(); }
        private void OnEnable()
        { InputSystem.onDeviceChange += OnDeviceChange; RefreshDevices(); UpdateReception(); }
        private void OnDisable()
        { InputSystem.onDeviceChange -= OnDeviceChange; Machine?.SuspendInputGestures(); input?.SetReceiving(false); }
        private void UpdateReception()
        { input?.SetReceiving(isActiveAndEnabled && focused && Machine.ControlsEnabled); }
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
