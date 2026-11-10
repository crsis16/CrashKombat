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
        private float pushRecoveryStart01 = -1f;
        private Vector2 forcedVelocity, grappleMotion;
        private double inputNow, attackDownAt, lastBackTap = double.NegativeInfinity;
        private double bufferedAttackAt = double.NegativeInfinity;
        private double bufferedAttackReleaseAt = double.NaN;
        private double bufferedDirectionAt = double.NegativeInfinity;
        private double bufferedBackstepAt = double.NegativeInfinity;
        private int actionDirection = 1, tapDirection;
        private bool requireAttackRelease, grappleAttackReady, grappleRequestPending;
        private int bufferedDirection, transientMoveDirection;
        private bool bufferedAttackReleased;
        private bool backstepHeld, recoveryCanCancel;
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
        public float PushCooldownRemaining { get; private set; }
        public bool ControlsEnabled { get; private set; } = true;
        public bool IsHoldingKnockdownPose { get; private set; }
        private bool holdKnockdownAtEnd;
        public bool LeftHeld { get; private set; }
        public bool RightHeld { get; private set; }
        public bool AttackHeld { get; private set; }
        public int MoveDirection => LeftHeld == RightHeld ? 0 : LeftHeld ? -1 : 1;
        public float StateRemaining => Mathf.Max(0, duration - age);
        public float StateElapsed => age;
        // Presentation continues the push through contact recovery without extending input lockout.
        public float PushAnimationProgress => State == CharacterState.Pushing
            ? Mathf.Clamp01(age / Mathf.Max(0.001f, duration))
            : State == CharacterState.Recovering && pushRecoveryStart01 >= 0f
                ? Mathf.Lerp(pushRecoveryStart01, 1f, Mathf.Clamp01(age / Mathf.Max(0.001f, duration)))
                : -1f;
        public bool IsEvading => State == CharacterState.Backstepping && age < tuning.backstepEvadeDuration;
        public float AttackBufferRemaining => BufferRemaining(bufferedAttackAt, tuning.attackBufferTime);
        public float DirectionBufferRemaining => Mathf.Max(BufferRemaining(bufferedDirectionAt, tuning.directionBufferTime),
            BufferRemaining(bufferedBackstepAt, tuning.directionBufferTime));
        public float LastInputLatency { get; private set; }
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
            if (IsHoldingKnockdownPose) { Velocity = Vector2.zero; return; }
            inputNow = double.IsNaN(now) ? inputNow + dt : now;
            if (!ControlsEnabled) { Velocity = Vector2.zero; return; }
            BackstepCooldown = Mathf.Max(0, BackstepCooldown - dt);
            transientMoveDirection = 0;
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
            ConsumeInputBuffer();
            TryCancelAtTail();
            if (State == CharacterState.Idle || State == CharacterState.Moving)
                ChangeState(MoveDirection == 0 && transientMoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);

            Vector2 before = Position;
            float remaining = dt;
            int guard = 0;
            while (remaining > 0.000001f && guard++ < 16)
            {
                bool timed = IsTimed(State);
                float slice = timed ? Mathf.Min(remaining, Mathf.Max(0, duration - age)) : remaining;
                // Split at the cancel boundary so held/buffered input works independently of step size.
                if (CanCancelTail && StateRemaining > CancelWindow + 0.000001f)
                    slice = Mathf.Min(slice, StateRemaining - CancelWindow);
                Integrate(slice);
                age += slice; remaining -= slice;
                if (timed && age >= duration - 0.000001f)
                {
                    CompleteTimedState();
                    if (IsHoldingKnockdownPose) { remaining = 0f; break; }
                }
                else if (!TryCancelAtTail() && remaining <= 0.000001f) break;
            }
            if (State == CharacterState.Grappling) Position += grappleMotion;
            grappleMotion = Vector2.zero;
            Velocity = dt > 0 ? (Position - before) / dt : Vector2.zero;
        }

        private void HandleGroup(IReadOnlyList<CharacterInputEvent> events, int start, int end)
        {
            bool attackDown = false, attackUp = false, leftDown = false, rightDown = false, backstepDown = false;
            double time = events[start].Time;
            for (int i = start; i < end; i++)
            {
                var e = events[i];
                if (e.Pressed) LastInputLatency = Mathf.Max(0f, (float)(inputNow - e.Time));
                if (e.Button == CharacterButton.Left) { leftDown |= e.Pressed && !LeftHeld; LeftHeld = e.Pressed; }
                if (e.Button == CharacterButton.Right) { rightDown |= e.Pressed && !RightHeld; RightHeld = e.Pressed; }
                if (e.Button == CharacterButton.Attack)
                {
                    attackDown |= e.Pressed && !AttackHeld; attackUp |= !e.Pressed && AttackHeld;
                    AttackHeld = e.Pressed;
                    if (!e.Pressed) { requireAttackRelease = false; grappleAttackReady = true; }
                }
                if (e.Button == CharacterButton.Backstep)
                { backstepDown |= e.Pressed && !backstepHeld; backstepHeld = e.Pressed; }
            }
            int direction = MoveDirection;
            bool directionDown = direction == -1 ? leftDown : direction == 1 && rightDown;
            if (LeftHeld && RightHeld) ClearTaps();

            if (State == CharacterState.Grappling)
            {
                if (attackDown && grappleAttackReady && !requireAttackRelease)
                    GrappleAttackPressed?.Invoke(time);
                if ((backstepDown || directionDown && direction == -Facing && RegisterBackTap(time, direction)) &&
                    BackstepCooldown <= 0 && !grappleRequestPending)
                {
                    grappleRequestPending = true;
                    GrappleBackstepRequested?.Invoke();
                }
                return;
            }
            if (State == CharacterState.Dashing)
            {
                if (attackDown && !requireAttackRelease)
                    BufferAttack(time);
                if (attackUp) BufferAttackRelease(time);
                if (backstepDown || directionDown && direction == -actionDirection)
                {
                    recoveryCanCancel = true;
                    brakeSpeed = dashSpeed; brakeTime = tuning.dashBrakeDuration;
                    ChangeState(CharacterState.Recovering, brakeTime + tuning.dashRecovery);
                    ClearTaps(); DecisionLogged?.Invoke("Dash aborted; double tap history cleared");
                }
                return;
            }
            if (!CanStartAction(State))
            {
                if (attackDown && !requireAttackRelease)
                    BufferAttack(time);
                if (attackUp)
                    BufferAttackRelease(time);
                if (directionDown)
                    BufferDirection(time, direction);
                if (backstepDown && tuning.directionBufferTime > 0f) bufferedBackstepAt = time;
                TryCancelAtTail();
                ClearTaps(); return;
            }

            // An initial attack press wins over a simultaneous movement/retreat press.
            if (attackDown && !requireAttackRelease && (State == CharacterState.Idle || State == CharacterState.Moving))
            {
                ClearAttackBuffer(); ClearDirectionBuffer(); bufferedBackstepAt = double.NegativeInfinity;
                attackDownAt = time; ClearTaps(); ChangeState(CharacterState.AttackPending);
                return;
            }
            bool charging = State == CharacterState.AttackPending || State == CharacterState.Charging;
            if (backstepDown || charging && directionDown && direction == -Facing && RegisterBackTap(time, direction))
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
            ClearAttackBuffer();
            if (PushCooldownRemaining > 0f)
            {
                // Reject this tap instead of storing a delayed attack. Charging remains available.
                if (State == CharacterState.AttackPending || State == CharacterState.Charging)
                    ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);
                DecisionLogged?.Invoke("Push rejected: cooldown");
                return;
            }
            ClearDirectionBuffer(); bufferedBackstepAt = double.NegativeInfinity;
            actionDirection = Facing; AttackStrength = 0;
            // Contact recovery and tail cancels must not shorten the minimum repeat interval.
            PushCooldownRemaining = tuning.pushCooldown > 0f
                ? tuning.pushStartup + tuning.pushActive + tuning.pushRecovery + tuning.pushCooldown : 0f;
            ChangeState(CharacterState.Pushing, tuning.pushStartup + tuning.pushActive + tuning.pushRecovery);
            ActionId = ++nextActionId; AttackStarted?.Invoke(ActionId); ClearTaps();
        }

        private void BeginDash(float charge)
        {
            ClearAttackBuffer(); ClearDirectionBuffer(); bufferedBackstepAt = double.NegativeInfinity;
            actionDirection = Facing; AttackStrength = charge;
            float time = Mathf.Lerp(tuning.dashMinDuration, tuning.dashMaxDuration, charge);
            dashSpeed = Mathf.Lerp(tuning.dashMinDistance, tuning.dashMaxDistance, charge) / time;
            requireAttackRelease = AttackHeld;
            ChangeState(CharacterState.Dashing, time);
            ActionId = ++nextActionId; AttackStarted?.Invoke(ActionId); ClearTaps();
        }

        private void BeginBackstep()
        {
            ClearAttackBuffer(); ClearDirectionBuffer(); bufferedBackstepAt = double.NegativeInfinity;
            actionDirection = -Facing; BackstepCooldown = tuning.backstepCooldown;
            requireAttackRelease = AttackHeld;
            ChangeState(CharacterState.Backstepping, tuning.backstepDuration); ClearTaps();
        }

        private void Integrate(float dt)
        {
            // Use simulation slices: input timestamps and hitstop cannot spend cooldown time.
            PushCooldownRemaining = Mathf.Max(0f, PushCooldownRemaining - dt);
            if (State == CharacterState.Moving) Position += Vector2.right * ((MoveDirection != 0 ? MoveDirection : transientMoveDirection) * tuning.moveSpeed * dt);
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
            if (State == CharacterState.KnockedDown && holdKnockdownAtEnd)
            {
                IsHoldingKnockdownPose = true;
                Velocity = Vector2.zero;
                return;
            }
            if (State == CharacterState.Dashing)
            {
                recoveryCanCancel = false; // A whiff keeps its complete recovery.
                ChangeState(CharacterState.Recovering, tuning.dashRecovery);
            }
            else if (State == CharacterState.Backstepping)
            {
                recoveryCanCancel = true;
                ChangeState(CharacterState.Recovering, tuning.backstepRecovery);
            }
            else
                ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);

            ConsumeInputBuffer();
        }

        private void BufferAttack(double time)
        {
            if (tuning.attackBufferTime <= 0f || State == CharacterState.KnockedDown) return;
            bufferedAttackAt = time;
            bufferedAttackReleased = false;
            bufferedAttackReleaseAt = double.NaN;
        }

        private void BufferAttackRelease(double time)
        {
            if (double.IsNegativeInfinity(bufferedAttackAt)) return;
            if (time < bufferedAttackAt) return;
            bufferedAttackReleased = true;
            bufferedAttackReleaseAt = time;
        }

        private void BufferDirection(double time, int direction)
        {
            if (tuning.directionBufferTime <= 0f || direction == 0) return;
            bufferedDirection = direction;
            bufferedDirectionAt = time;
        }

        private void ConsumeInputBuffer()
        {
            if (State != CharacterState.Idle && State != CharacterState.Moving)
                return;

            if (!double.IsNegativeInfinity(bufferedAttackAt))
            {
                double pressTime = bufferedAttackAt;
                bool valid = inputNow - pressTime <= tuning.attackBufferTime + 0.000001f;
                bool released = bufferedAttackReleased;
                double releaseTime = bufferedAttackReleaseAt;
                ClearAttackBuffer();
                bool shortTap = released && releaseTime - pressTime < tuning.longPressThreshold - 0.000001;
                if (valid && !requireAttackRelease && (!shortTap || PushCooldownRemaining <= 0f))
                {
                    attackDownAt = inputNow; // Recovery time never grants free charge.
                    ClearTaps();
                    ClearDirectionBuffer(); bufferedBackstepAt = double.NegativeInfinity;
                    if (released)
                    {
                        double held = Math.Max(0d, releaseTime - pressTime);
                        if (held < tuning.longPressThreshold - 0.000001)
                            BeginPush();
                        else
                            BeginDash(Mathf.Clamp01((float)(held / tuning.fullChargeTime)));
                    }
                    else
                    {
                        ChangeState(CharacterState.AttackPending);
                    }
                    return;
                }
            }

            if (BufferRemaining(bufferedBackstepAt, tuning.directionBufferTime) > 0f && BackstepCooldown <= 0f)
            { BeginBackstep(); return; }
            bufferedBackstepAt = double.NegativeInfinity;

            if (bufferedDirection != 0)
            {
                bool valid = inputNow - bufferedDirectionAt <= tuning.directionBufferTime + 0.000001f;
                int direction = bufferedDirection;
                ClearDirectionBuffer();
                if (valid && !(LeftHeld && RightHeld) && (MoveDirection == 0 || MoveDirection == direction))
                {
                    transientMoveDirection = direction;
                    ChangeState(CharacterState.Moving);
                }
            }
        }

        private void ClearAttackBuffer()
        {
            bufferedAttackAt = double.NegativeInfinity;
            bufferedAttackReleaseAt = double.NaN;
            bufferedAttackReleased = false;
        }

        private void ClearDirectionBuffer()
        {
            bufferedDirection = 0;
            bufferedDirectionAt = double.NegativeInfinity;
        }

        private float BufferRemaining(double timestamp, float window)
        {
            return Mathf.Max(0f, window - (float)Math.Max(0d, inputNow - timestamp));
        }

        private float CancelWindow => Mathf.Min(tuning.actionCancelWindow,
            State == CharacterState.Pushing ? tuning.pushRecovery : duration);

        private bool CanCancelTail => tuning.actionCancelWindow > 0f &&
            (State == CharacterState.Pushing ||
             State == CharacterState.Recovering && recoveryCanCancel && age >= brakeTime);

        private bool TryCancelAtTail()
        {
            if (!CanCancelTail || StateRemaining > CancelWindow + 0.000001f) return false;
            bool hasAttack = AttackBufferRemaining > 0f && !requireAttackRelease;
            if (hasAttack && bufferedAttackReleased &&
                bufferedAttackReleaseAt - bufferedAttackAt < tuning.longPressThreshold - 0.000001 &&
                PushCooldownRemaining > 0f)
                hasAttack = false;
            bool hasDirection = MoveDirection != 0 || BufferRemaining(bufferedDirectionAt, tuning.directionBufferTime) > 0f ||
                BackstepCooldown <= 0f && BufferRemaining(bufferedBackstepAt, tuning.directionBufferTime) > 0f;
            if (!hasAttack && !hasDirection) return false;
            ChangeState(MoveDirection == 0 ? CharacterState.Idle : CharacterState.Moving);
            ConsumeInputBuffer();
            return true;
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
            pushRecoveryStart01 = old == CharacterState.Pushing && next == CharacterState.Recovering
                ? Mathf.Clamp01(age / Mathf.Max(0.001f, duration)) : -1f;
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
            LeftHeld = RightHeld = AttackHeld = backstepHeld = false;
            ClearTaps(); ClearAttackBuffer(); ClearDirectionBuffer();
            bufferedBackstepAt = double.NegativeInfinity; transientMoveDirection = 0;
            grappleRequestPending = false;
        }

        public void SuspendInputGestures()
        {
            ClearInput();
            if (State == CharacterState.AttackPending || State == CharacterState.Charging)
                ChangeState(CharacterState.Recovering, tuning.cancelRecovery);
            else if (State == CharacterState.Moving) ChangeState(CharacterState.Idle);
        }

        public void HoldKnockdownAtEnd()
        {
            if (State == CharacterState.KnockedDown)
                holdKnockdownAtEnd = true;
        }

        public void ForceHoldKnockdownPose()
        {
            if (State != CharacterState.KnockedDown)
                ChangeState(CharacterState.KnockedDown, Mathf.Max(0.01f, tuning.knockdownDuration));
            age = duration;
            holdKnockdownAtEnd = true;
            IsHoldingKnockdownPose = true;
            Velocity = Vector2.zero;
        }

        public void SetControlsEnabled(bool enabled)
        {
            ClearInput(); ControlsEnabled = enabled; Velocity = Vector2.zero;
            if (!enabled) { grappleMotion = Vector2.zero; if (!IsHoldingKnockdownPose) ChangeState(CharacterState.Idle); }
        }

        public void Reset(Vector2 spawn)
        {
            ClearInput(); requireAttackRelease = false;
            holdKnockdownAtEnd = IsHoldingKnockdownPose = false;
            ControlsEnabled = true;
            BackstepCooldown = PushCooldownRemaining = 0; Position = spawn; Velocity = Vector2.zero;
            forcedVelocity = grappleMotion = Vector2.zero;
            AttackStrength = 0; LastInputLatency = 0; ChangeState(CharacterState.Idle); ActionId = 0;
            // Reset the presentation clock even if the character was already idle.
            age = duration = 0;
            // Keep the sequence monotonic: stale combat results cannot target a new action after reset.
        }

        public void ApplyReaction(CharacterState reaction, Vector2 displacement, float seconds)
        {
            if (reaction != CharacterState.Hit && reaction != CharacterState.Unbalanced && reaction != CharacterState.KnockedDown)
                throw new ArgumentException("Expected Hit, Unbalanced or KnockedDown", nameof(reaction));
            if (!ControlsEnabled) return;
            bool left = LeftHeld, right = RightHeld, attack = AttackHeld;
            ClearInput();
            LeftHeld = left; RightHeld = right; AttackHeld = attack;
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
            { ClearTaps(); brakeTime = 0; recoveryCanCancel = false; ChangeState(CharacterState.Recovering, tuning.dashRecovery); }
        }

        public void ConfirmAttackContact()
        {
            // Clash can call this more than once before all reactions have been delivered.
            if (State != CharacterState.Pushing && State != CharacterState.Dashing) return;
            float recovery = State == CharacterState.Dashing ? tuning.dashHitRecovery : tuning.pushRecovery;
            recoveryCanCancel = true;
            brakeTime = 0;
            ChangeState(CharacterState.Recovering, recovery);
        }
    }
}
