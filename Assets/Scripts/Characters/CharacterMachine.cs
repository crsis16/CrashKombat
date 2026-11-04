using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrashKombat.Characters
{
    /// <summary>Device/scene-independent action execution. B owns combat decisions.</summary>
    public sealed class CharacterMachine
    {
        private readonly CharacterTuning tuning;
        private float age, duration, dashSpeed, brakeSpeed, brakeTime;
        private Vector2 forcedVelocity, grappleMotion;
        private double inputNow, attackDownAt, lastBackTap = double.NegativeInfinity;
        private int actionDirection = 1, tapDirection;
        private bool requireAttackRelease, grappleAttackReady, grappleRequestPending;
        private int nextActionId;

        public int PlayerId { get; }
        public CharacterState State { get; private set; }
        public Vector2 Position { get; private set; }
        public Vector2 Velocity { get; private set; }
        // Players keep their assigned side: P1 faces right, P2 faces left.
        public int Facing => PlayerId == 1 ? 1 : -1;
        public int ActionId { get; private set; }
        public float AttackStrength { get; private set; }
        public float BackstepCooldown { get; private set; }
        public bool ControlsEnabled { get; private set; } = true;
        public bool LeftHeld { get; private set; }
        public bool RightHeld { get; private set; }
        public bool AttackHeld { get; private set; }
        public int MoveDirection => LeftHeld == RightHeld ? 0 : LeftHeld ? -1 : 1;
        public float StateRemaining => Mathf.Max(0, duration - age);
        public float StateElapsed => age;
        public float Charge01 => State == CharacterState.AttackPending || State == CharacterState.Charging
            ? Mathf.Clamp01((float)(inputNow - attackDownAt) / tuning.fullChargeTime) : 0;
        public AttackPhase Phase => State == CharacterState.Dashing ? AttackPhase.Active :
            State != CharacterState.Pushing ? AttackPhase.None :
            age < tuning.pushStartup ? AttackPhase.Startup :
            age < tuning.pushStartup + tuning.pushActive ? AttackPhase.Active : AttackPhase.Recovery;

        public event Action<CharacterState, CharacterState> StateChanged;
        public event Action<int> AttackStarted;
        public event Action<int> AttackEnded;
        public event Action<double> GrappleAttackPressed;
        public event Action GrappleBackstepRequested;
        public event Action<string> DecisionLogged;

        public CharacterMachine(int playerId, CharacterTuning tuning, Vector2 spawn)
        {
            this.tuning = tuning ? tuning : throw new ArgumentNullException(nameof(tuning));
            tuning.Validate(); PlayerId = playerId; Position = spawn;
            State = CharacterState.Idle;
        }

        public void CommitPosition(Vector2 position) => Position = position;

        // Input timestamps are monotonic device time; dt is the simulation clock.
        // Thus slow motion does not make physical taps harder to perform.
        public void Step(float dt, IReadOnlyList<CharacterInputEvent> events = null, double now = double.NaN)
        {
            if (dt < 0 || float.IsNaN(dt) || float.IsInfinity(dt))
                throw new ArgumentOutOfRangeException(nameof(dt));
            inputNow = double.IsNaN(now) ? inputNow + dt : now;
            if (!ControlsEnabled) { Velocity = Vector2.zero; return; }
            BackstepCooldown = Mathf.Max(0, BackstepCooldown - dt);
            if (events != null)
            {
                int index = 0;
                while (index < events.Count)
                {
                    int end = index + 1;
                    int buttons = 1 << (int)events[index].Button;
                    while (end < events.Count && Math.Abs(events[end].Time - events[index].Time) < 0.000001)
                    {
                        int bit = 1 << (int)events[end].Button;
                        if ((buttons & bit) != 0) break; // Preserve a tap even if its edges share a timestamp.
                        buttons |= bit; end++;
                    }
                    HandleGroup(events, index, end);
                    index = end;
                }
            }
            if (State == CharacterState.AttackPending && AttackHeld &&
                inputNow - attackDownAt >= tuning.longPressThreshold - 0.000001)
                ChangeState(CharacterState.Charging);
            if (State == CharacterState.Idle || State == CharacterState.Moving)
                ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);

            Vector2 before = Position;
            float remaining = dt;
            int guard = 0;
            while (remaining > 0.000001f && guard++ < 16)
            {
                bool timed = IsTimed(State);
                float slice = timed ? Mathf.Min(remaining, Mathf.Max(0, duration - age)) : remaining;
                Integrate(slice);
                age += slice; remaining -= slice;
                if (timed && age >= duration - 0.000001f) CompleteTimedState();
                else break;
            }
            if (State == CharacterState.Grappling) Position += grappleMotion;
            grappleMotion = Vector2.zero;
            Velocity = dt > 0 ? (Position - before) / dt : Vector2.zero;
        }

        private void HandleGroup(IReadOnlyList<CharacterInputEvent> events, int start, int end)
        {
            bool attackDown = false, attackUp = false, leftDown = false, rightDown = false;
            double time = events[start].Time;
            for (int i = start; i < end; i++)
            {
                var e = events[i];
                if (e.Button == CharacterButton.Left) { leftDown |= e.Pressed && !LeftHeld; LeftHeld = e.Pressed; }
                if (e.Button == CharacterButton.Right) { rightDown |= e.Pressed && !RightHeld; RightHeld = e.Pressed; }
                if (e.Button == CharacterButton.Attack)
                {
                    attackDown |= e.Pressed && !AttackHeld; attackUp |= !e.Pressed && AttackHeld;
                    AttackHeld = e.Pressed;
                    if (!e.Pressed) { requireAttackRelease = false; grappleAttackReady = true; }
                }
            }
            int direction = MoveDirection;
            bool directionDown = direction == -1 ? leftDown : direction == 1 && rightDown;
            if (LeftHeld && RightHeld) ClearTaps();

            if (State == CharacterState.Grappling)
            {
                if (attackDown && grappleAttackReady && !requireAttackRelease)
                    GrappleAttackPressed?.Invoke(time);
                if (directionDown && direction == -Facing && RegisterBackTap(time, direction) &&
                    BackstepCooldown <= 0 && !grappleRequestPending)
                {
                    grappleRequestPending = true;
                    GrappleBackstepRequested?.Invoke();
                }
                return;
            }
            if (State == CharacterState.Dashing)
            {
                if (directionDown && direction == -actionDirection)
                {
                    brakeSpeed = dashSpeed; brakeTime = tuning.dashBrakeDuration;
                    ChangeState(CharacterState.Recovering, brakeTime + tuning.dashRecovery);
                    ClearTaps(); DecisionLogged?.Invoke("Dash aborted; double tap history cleared");
                }
                return;
            }
            if (!CanStartAction(State))
            {
                if (attackDown || directionDown) DecisionLogged?.Invoke("Input rejected: " + State);
                ClearTaps(); return;
            }

            // An initial attack press wins over a simultaneous movement/retreat press.
            if (attackDown && !requireAttackRelease && (State == CharacterState.Idle || State == CharacterState.Moving))
            {
                attackDownAt = time; ClearTaps(); ChangeState(CharacterState.AttackPending);
                return;
            }
            bool charging = State == CharacterState.AttackPending || State == CharacterState.Charging;
            if (charging && directionDown && direction == -Facing && RegisterBackTap(time, direction))
            {
                if (BackstepCooldown <= 0) { BeginBackstep(); return; }
                DecisionLogged?.Invoke("Backstep rejected: cooldown");
            }
            if (charging && attackUp)
            {
                if (time - attackDownAt < tuning.longPressThreshold - 0.000001) BeginPush();
                else
                {
                    float charge = Mathf.Clamp01((float)(time - attackDownAt) / tuning.fullChargeTime);
                    BeginDash(charge);
                }
                return;
            }
            if (!charging && directionDown)
            {
                if (direction == -Facing && RegisterBackTap(time, direction))
                {
                    if (BackstepCooldown <= 0) BeginBackstep();
                    else DecisionLogged?.Invoke("Backstep rejected: cooldown; normal movement only");
                }
                else if (direction == Facing) ClearTaps();
            }
        }

        private bool RegisterBackTap(double time, int direction)
        {
            bool doubleTap = tapDirection == direction && time >= lastBackTap &&
                time - lastBackTap <= tuning.doubleTapWindow + 0.000001;
            lastBackTap = doubleTap ? double.NegativeInfinity : time;
            tapDirection = direction;
            return doubleTap;
        }

        private void BeginPush()
        {
            actionDirection = Facing; AttackStrength = 0;
            ChangeState(CharacterState.Pushing, tuning.pushStartup + tuning.pushActive + tuning.pushRecovery);
            ActionId = ++nextActionId; AttackStarted?.Invoke(ActionId); ClearTaps();
        }

        private void BeginDash(float charge)
        {
            actionDirection = Facing; AttackStrength = charge;
            float time = Mathf.Lerp(tuning.dashMinDuration, tuning.dashMaxDuration, charge);
            dashSpeed = Mathf.Lerp(tuning.dashMinDistance, tuning.dashMaxDistance, charge) / time;
            requireAttackRelease = AttackHeld;
            ChangeState(CharacterState.Dashing, time);
            ActionId = ++nextActionId; AttackStarted?.Invoke(ActionId); ClearTaps();
        }

        private void BeginBackstep()
        {
            actionDirection = -Facing; BackstepCooldown = tuning.backstepCooldown;
            requireAttackRelease = AttackHeld;
            ChangeState(CharacterState.Backstepping, tuning.backstepDuration); ClearTaps();
        }

        private void Integrate(float dt)
        {
            if (State == CharacterState.Moving) Position += Vector2.right * (MoveDirection * tuning.moveSpeed * dt);
            else if (State == CharacterState.Dashing) Position += Vector2.right * (actionDirection * dashSpeed * dt);
            else if (State == CharacterState.Backstepping)
                Position += Vector2.right * (actionDirection * tuning.backstepDistance / tuning.backstepDuration * dt);
            else if (State == CharacterState.Hit || State == CharacterState.Unbalanced || State == CharacterState.KnockedDown)
                Position += forcedVelocity * dt;
            else if (State == CharacterState.Recovering && brakeTime > 0)
            {
                float from = Mathf.Min(age, brakeTime), to = Mathf.Min(age + dt, brakeTime);
                float integral = (to - from) - (to * to - from * from) / (2 * brakeTime);
                Position += Vector2.right * (actionDirection * brakeSpeed * integral);
            }
        }

        private void CompleteTimedState()
        {
            if (State == CharacterState.Dashing)
                ChangeState(CharacterState.Recovering, tuning.dashRecovery);
            else if (State == CharacterState.Backstepping)
                ChangeState(CharacterState.Recovering, tuning.backstepRecovery);
            else
                ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);
        }

        private static bool IsTimed(CharacterState state) => state == CharacterState.Pushing ||
            state == CharacterState.Dashing || state == CharacterState.Backstepping ||
            state == CharacterState.Recovering || state == CharacterState.Hit ||
            state == CharacterState.Unbalanced || state == CharacterState.KnockedDown;

        private static bool CanStartAction(CharacterState state) => state == CharacterState.Idle ||
            state == CharacterState.Moving || state == CharacterState.AttackPending || state == CharacterState.Charging;

        private void ChangeState(CharacterState next, float time = 0)
        {
            if (State == next && time == 0) return;
            var old = State;
            bool endingAttack = old == CharacterState.Pushing || old == CharacterState.Dashing;
            int endedId = ActionId;
            State = next; age = 0; duration = time;
            if (next != CharacterState.Recovering) { brakeSpeed = 0; brakeTime = 0; }
            if (endingAttack) { ActionId = 0; AttackEnded?.Invoke(endedId); }
            StateChanged?.Invoke(old, next);
        }

        private void ClearTaps() { lastBackTap = double.NegativeInfinity; tapDirection = 0; }

        public void ClearInput()
        {
            requireAttackRelease = AttackHeld;
            LeftHeld = RightHeld = AttackHeld = false;
            ClearTaps(); grappleRequestPending = false;
        }

        public void SuspendInputGestures()
        {
            ClearInput();
            if (State == CharacterState.AttackPending || State == CharacterState.Charging)
                ChangeState(CharacterState.Recovering, tuning.cancelRecovery);
            else if (State == CharacterState.Moving) ChangeState(CharacterState.Idle);
        }

        public void SetControlsEnabled(bool enabled)
        {
            ClearInput(); ControlsEnabled = enabled; Velocity = Vector2.zero;
            if (!enabled) { grappleMotion = Vector2.zero; ChangeState(CharacterState.Idle); }
        }

        public void Reset(Vector2 spawn)
        {
            ClearInput(); requireAttackRelease = false;
            ControlsEnabled = true;
            BackstepCooldown = 0; Position = spawn; Velocity = Vector2.zero;
            forcedVelocity = grappleMotion = Vector2.zero;
            AttackStrength = 0; ChangeState(CharacterState.Idle); ActionId = 0;
            // Reset the presentation clock even if the character was already idle.
            age = duration = 0;
            // Keep the sequence monotonic: stale combat results cannot target a new action after reset.
        }

        public void ApplyReaction(CharacterState reaction, Vector2 displacement, float seconds)
        {
            if (reaction != CharacterState.Hit && reaction != CharacterState.Unbalanced && reaction != CharacterState.KnockedDown)
                throw new ArgumentException("Expected Hit, Unbalanced or KnockedDown", nameof(reaction));
            if (!ControlsEnabled) return;
            ClearInput();
            seconds = Mathf.Max(0.01f, seconds);
            forcedVelocity = displacement / seconds;
            grappleMotion = Vector2.zero; Velocity = Vector2.zero;
            ChangeState(reaction, seconds);
        }

        public void EnterGrapple()
        {
            if (!ControlsEnabled) return;
            bool held = AttackHeld; ClearInput();
            grappleAttackReady = !held; requireAttackRelease = held;
            grappleMotion = Vector2.zero; Velocity = Vector2.zero;
            ChangeState(CharacterState.Grappling);
        }

        public void ExitGrapple()
        {
            if (State != CharacterState.Grappling) return;
            ClearInput(); grappleMotion = Vector2.zero; ChangeState(CharacterState.Idle);
        }

        public void SynchronizeMovement(bool leftHeld, bool rightHeld)
        {
            if (!ControlsEnabled || State != CharacterState.Idle && State != CharacterState.Moving) return;
            LeftHeld = leftHeld;
            RightHeld = rightHeld;
            if (LeftHeld && RightHeld) ClearTaps();
            ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);
        }

        public void QueueGrappleMotion(Vector2 displacement)
        { if (State == CharacterState.Grappling) grappleMotion += displacement; }

        public void ResolveGrappleBackstep(bool approved)
        {
            bool valid = grappleRequestPending && State == CharacterState.Grappling;
            grappleRequestPending = false;
            if (valid && approved && BackstepCooldown <= 0) { grappleMotion = Vector2.zero; BeginBackstep(); }
        }

        public void EndAttack()
        {
            if (State == CharacterState.Pushing || State == CharacterState.Dashing)
            { ClearTaps(); brakeTime = 0; ChangeState(CharacterState.Recovering, tuning.dashRecovery); }
        }
    }
}
