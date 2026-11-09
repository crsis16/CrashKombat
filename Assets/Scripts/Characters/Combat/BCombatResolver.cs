using System;
using System.Collections.Generic;
using UnityEngine;

namespace CrashKombat.Combat
{
    public sealed class BCombatResolver
    {
        private readonly BCombatConfig config;
        private readonly Dictionary<int, BCombatantState> states = new Dictionary<int, BCombatantState>();
        private GrappleSession grapple;
        private bool bodyContactLatched;

        public event Action<BCombatEvent> EventRaised;
        public BCombatConfig Config => config;

        public GrappleProgress GetGrappleProgress(int playerId)
        {
            if (!IsGrappling(playerId)) return default;
            bool left = playerId == grapple.LeftId;
            int leader = grapple.CurrentLeaderId != 0 ? grapple.CurrentLeaderId : grapple.PendingLeaderId;
            float response = grapple.PendingLeaderId == 0 ? 0f :
                Mathf.Max(0f, config.grappleResponseWindow - (grapple.CurrentTime - grapple.PendingLeaderAt));
            float escape = grapple.PendingRetreatId == 0 ? 0f :
                Mathf.Max(0f, config.grappleSimultaneousRetreatWindow - (grapple.CurrentTime - grapple.PendingRetreatAt));
            return new GrappleProgress(true, left ? grapple.LeftPresses : grapple.RightPresses,
                left ? grapple.RightPresses : grapple.LeftPresses, leader,
                grapple.LastSpeedLeaderId == playerId ? grapple.SpeedLeaderStreak : 0, response, escape);
        }

        public BCombatResolver(BCombatConfig config)
        {
            this.config = config != null ? config : ScriptableObject.CreateInstance<BCombatConfig>();
        }

        public BCombatantState GetOrCreateState(int id)
        {
            if (!states.TryGetValue(id, out BCombatantState state))
            {
                state = new BCombatantState(id, 0f, config.EffectiveDangerBalanceThreshold);
                states.Add(id, state);
            }

            return state;
        }

        public bool TryGetState(int id, out BCombatantState state)
        {
            return states.TryGetValue(id, out state);
        }

        public void ResetCombatant(int id, float balance = 0f)
        {
            GetOrCreateState(id).Reset(balance, config.maxBalance, config.EffectiveDangerBalanceThreshold);
            bodyContactLatched = false;
            if (IsGrappling(id))
                EndGrapple(false);
        }

        public void ResetAll()
        {
            foreach (BCombatantState state in states.Values)
                state.Reset(0f, config.maxBalance, config.EffectiveDangerBalanceThreshold);

            EndGrapple(false);
            bodyContactLatched = false;
        }

        public void Tick(float deltaTime, BCombatantSnapshot snapshot)
        {
            BCombatantState state = GetOrCreateState(snapshot.id);
            deltaTime = Mathf.Max(0f, deltaTime);

            state.ProtectionRemaining = Mathf.Max(0f, state.ProtectionRemaining - deltaTime);
            state.RecoveryRemaining = Mathf.Max(0f, state.RecoveryRemaining - deltaTime);

            bool canRecover = snapshot.actionState != BActionState.Charging &&
                              snapshot.actionState != BActionState.Attacking &&
                              snapshot.actionState != BActionState.Defeated &&
                              !snapshot.attackActive &&
                              !snapshot.isRetreating &&
                              !IsGrappling(snapshot.id) &&
                              state.RecoveryRemaining <= 0f;

            if (canRecover)
                state.StandingStillTime += deltaTime;
            else
                state.StandingStillTime = 0f;

            if (state.StandingStillTime >= config.balanceRecoveryDelay && state.Balance > 0f)
            {
                float oldBalance = state.Balance;
                state.Balance = Mathf.Max(0f, state.Balance - config.balanceRecoverySpeed * deltaTime);
                UpdateDangerState(state, state.Id);

                if (!Mathf.Approximately(oldBalance, state.Balance))
                    Raise(new BCombatEvent(BCombatEventType.BalanceChanged, state.Id, state.Id, state.Balance - oldBalance));
            }

        }

        public IReadOnlyList<BCombatEvent> ResolveAttackPair(
            BCombatantSnapshot attacker,
            BCombatantSnapshot defender)
        {
            List<BCombatEvent> events = new List<BCombatEvent>();
            BCombatantState attackerState = GetOrCreateState(attacker.id);
            BCombatantState defenderState = GetOrCreateState(defender.id);

            if (!attacker.attackActive)
                return events;

            if (attacker.forwardMoveActive)
            {
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.AttackBlocked,
                    attacker.id,
                    attacker.id)));
                return events;
            }

            if (attackerState.IsDefeated || defenderState.IsDefeated)
                return events;

            if (IsGrappling(attacker.id) || IsGrappling(defender.id))
                return events;

            attackerState.BeginAttack(attacker.attackId);

            if (!IsInReach(attacker, defender))
                return events;

            if (defender.isEvading)
            {
                if (attackerState.TryRegisterHit(defender.id))
                    ResolveEvadedAttack(attackerState, attacker.id, defender.id, events);
                return events;
            }

            if (!attackerState.TryRegisterHit(defender.id))
                return events;

            if (defenderState.IsProtected)
            {
                float protectedKnockback = config.StrengthToKnockback(attacker.attackStrength) *
                                            config.protectedKnockbackMultiplier;
                events.Add(Raise(new BCombatEvent(
                    defenderState.IsDangerous ? BCombatEventType.Knockdown : BCombatEventType.Knockback,
                    attacker.id,
                    defender.id,
                    0f,
                    defenderState.IsDangerous ? config.fullBalanceLaunchDistance : protectedKnockback,
                    defenderState.IsDangerous)));
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.ProtectedContact,
                    attacker.id,
                    defender.id,
                    0f,
                    protectedKnockback,
                    false)));
                return events;
            }

            bool defenderAttacks = defender.attackActive;
            if (defenderAttacks)
            {
                defenderState.BeginAttack(defender.attackId);
                if (defenderState.TryRegisterHit(attacker.id))
                {
                    bool bothCharges = attacker.attackKind == BAttackKind.Charge &&
                                       defender.attackKind == BAttackKind.Charge;
                    if (bothCharges &&
                        !attacker.isRetreating &&
                        !defender.isRetreating &&
                        Mathf.Abs(attacker.attackStrength - defender.attackStrength) <= config.clashTolerance)
                    {
                        StartGrapple(attacker.id, defender.id);
                        return events;
                    }

                    ResolveClash(attacker, defender, attackerState, defenderState, events);
                    return events;
                }
            }

            float balanceDamage = config.StrengthToBalanceDamage(attacker.attackStrength);
            if (defender.actionState == BActionState.Charging)
                events.Add(Raise(new BCombatEvent(BCombatEventType.ChargeInterrupted, attacker.id, defender.id)));

            bool bigLaunch = ApplyHit(defenderState, attacker.id, balanceDamage, events);
            if (!bigLaunch)
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.Knockback,
                    attacker.id,
                    defender.id,
                    0f,
                    config.StrengthToKnockback(attacker.attackStrength),
                    false)));
            return events;
        }

        public void ResolveWhiff(BCombatantSnapshot attacker, BCombatantSnapshot defender)
        {
            Raise(new BCombatEvent(BCombatEventType.Whiff, attacker.id, defender.id));
        }

        public bool TryResolveBodyBlock(BCombatantSnapshot left, BCombatantSnapshot right, out float separation)
        {
            float minimumDistance = Mathf.Max(0f, left.bodyRadius) + Mathf.Max(0f, right.bodyRadius);
            float distance = Vector2.Distance(left.position, right.position);
            separation = Mathf.Max(0f, minimumDistance - distance);
            if (separation <= 0f)
            {
                bodyContactLatched = false;
                return false;
            }

            Raise(new BCombatEvent(
                BCombatEventType.BodyBlocked,
                left.id,
                right.id,
                0f,
                separation));

            if (bodyContactLatched)
                return true;

            bodyContactLatched = true;
            if (config.enableGrapple &&
                left.forwardMoveActive && right.forwardMoveActive &&
                !left.isRetreating && !right.isRetreating)
                StartGrapple(left.id, right.id);
            else if (left.forwardMoveActive != right.forwardMoveActive)
                ResolveSingleMoverPush(left, right);

            return true;
        }

        public bool IsGrappling(int playerId)
        {
            return grapple != null && grapple.IsActive &&
                   (grapple.LeftId == playerId || grapple.RightId == playerId);
        }

        public void EndGrappleIfSeparated(BCombatantSnapshot left, BCombatantSnapshot right)
        {
            if (grapple == null || !grapple.IsActive ||
                left.id != grapple.LeftId || right.id != grapple.RightId)
                return;

            float contactDistance = Mathf.Max(0f, left.bodyRadius) + Mathf.Max(0f, right.bodyRadius);
            if (Vector2.Distance(left.position, right.position) > contactDistance + 0.001f)
            {
                bodyContactLatched = false;
                EndGrapple(true);
            }
        }

        public bool SubmitGrapplePress(int playerId, float timestamp)
        {
            if (grapple == null || !grapple.IsActive || !IsGrappling(playerId))
                return false;

            grapple.CurrentTime = Mathf.Max(grapple.CurrentTime, timestamp);
            TickGrapple(grapple.CurrentTime);
            if (grapple == null || !grapple.IsActive)
                return false;

            bool isLeft = grapple.LeftId == playerId;
            float previousPressAt = isLeft ? grapple.LeftLastPressAt : grapple.RightLastPressAt;
            if (isLeft)
            {
                grapple.LeftPresses++;
                if (previousPressAt >= 0f)
                    grapple.LeftLastInterval = grapple.CurrentTime - previousPressAt;
                grapple.LeftLastPressAt = grapple.CurrentTime;
            }
            else
            {
                grapple.RightPresses++;
                if (previousPressAt >= 0f)
                    grapple.RightLastInterval = grapple.CurrentTime - previousPressAt;
                grapple.RightLastPressAt = grapple.CurrentTime;
            }

            Raise(new BCombatEvent(BCombatEventType.GrapplePress, playerId, GetOtherGrapplePlayer(playerId)));

            int pressCount = isLeft ? grapple.LeftPresses : grapple.RightPresses;
            if (pressCount >= Mathf.Max(1, config.grapplePressesToLaunch))
            {
                ResolveGrapplePressThreshold(playerId);
                return true;
            }

            if (grapple.PendingLeaderId != 0 && grapple.PendingLeaderId != playerId &&
                grapple.CurrentTime - grapple.PendingLeaderAt <= config.grappleResponseWindow)
            {
                grapple.PendingLeaderId = 0;
                grapple.PendingLeaderAt = grapple.CurrentTime;
            }
            else
            {
                grapple.PendingLeaderId = playerId;
                grapple.PendingLeaderAt = grapple.CurrentTime;
            }

            TryResolveGrappleBySpeed();

            return true;
        }

        public void TickGrapple(float timestamp)
        {
            if (grapple == null || !grapple.IsActive)
                return;

            grapple.CurrentTime = Mathf.Max(grapple.CurrentTime, timestamp);
            if (grapple.StartedAt < 0f)
                grapple.StartedAt = grapple.CurrentTime;

            float deltaTime = grapple.LastTickAt < 0f ? 0f : grapple.CurrentTime - grapple.LastTickAt;
            grapple.LastTickAt = grapple.CurrentTime;
            ApplyGrappleBalance(deltaTime);
            if (grapple == null || !grapple.IsActive)
                return;

            if (grapple.PendingRetreatId != 0 &&
                grapple.CurrentTime - grapple.PendingRetreatAt >= config.grappleSimultaneousRetreatWindow)
            {
                ResolveSingleGrappleRetreat(grapple.PendingRetreatId);
                return;
            }

            if (grapple.PendingLeaderId != 0 &&
                grapple.CurrentTime - grapple.PendingLeaderAt >= config.grappleResponseWindow)
            {
                int pendingWinner = grapple.PendingLeaderId;
                grapple.PendingLeaderId = 0;
                ResolveGrapplePush(pendingWinner);
            }
            else if (config.grappleMaxDuration > 0f &&
                     grapple.CurrentTime - grapple.StartedAt >= config.grappleMaxDuration)
            {
                EndGrapple(true);
            }
        }

        public bool SubmitGrappleRetreat(int playerId, float timestamp)
        {
            if (grapple == null || !grapple.IsActive || !IsGrappling(playerId))
                return false;

            grapple.CurrentTime = Mathf.Max(grapple.CurrentTime, timestamp);
            if (grapple.PendingRetreatId != 0 &&
                grapple.PendingRetreatId != playerId &&
                grapple.CurrentTime - grapple.PendingRetreatAt <= config.grappleSimultaneousRetreatWindow)
            {
                Raise(new BCombatEvent(BCombatEventType.GrappleEscape, playerId, grapple.PendingRetreatId));
                EndGrapple(true);
                return true;
            }

            grapple.PendingRetreatId = playerId;
            grapple.PendingRetreatAt = grapple.CurrentTime;
            return true;
        }

        private void StartGrapple(int leftId, int rightId)
        {
            if (grapple != null && grapple.IsActive)
                return;

            grapple = new GrappleSession(leftId, rightId, -1f);
            Raise(new BCombatEvent(BCombatEventType.GrappleStarted, leftId, rightId));
        }

        private void ResolveGrapplePush(int winnerId)
        {
            if (grapple == null || !grapple.IsActive)
                return;

            int loserId = GetOtherGrapplePlayer(winnerId);
            Raise(new BCombatEvent(
                BCombatEventType.GrapplePush,
                winnerId,
                loserId,
                config.grapplePushedBalanceBonusPerSecond,
                config.grapplePushDistance,
                false,
                grapple.GetPushDirectionSign(winnerId)));
            grapple.CurrentLeaderId = winnerId;
        }

        private void ResolveGrapplePressThreshold(int winnerId)
        {
            if (grapple == null || !grapple.IsActive)
                return;

            int loserId = GetOtherGrapplePlayer(winnerId);
            int directionSign = grapple.GetPushDirectionSign(winnerId);
            BCombatantState loser = GetOrCreateState(loserId);
            float oldBalance = loser.Balance;
            loser.Balance = Mathf.Clamp(loser.Balance + config.grappleLaunchBalanceDelta, 0f, config.maxBalance);
            loser.RecoveryRemaining = config.recoveryLockDuration;
            loser.StandingStillTime = 0f;
            UpdateDangerState(loser, winnerId);
            Raise(new BCombatEvent(BCombatEventType.BalanceChanged, winnerId, loserId, loser.Balance - oldBalance));
            Raise(new BCombatEvent(
                BCombatEventType.GrapplePush,
                winnerId,
                loserId,
                0f,
                config.grappleFullLaunchDistance,
                true,
                directionSign));
            Raise(new BCombatEvent(
                BCombatEventType.Knockdown,
                winnerId,
                loserId,
                0f,
                config.grappleFullLaunchDistance,
                true,
                directionSign));
            EndGrapple(true);
        }

        private void TryResolveGrappleBySpeed()
        {
            if (grapple == null || !grapple.IsActive ||
                grapple.LeftPresses < 2 || grapple.RightPresses < 2)
                return;

            float leftInterval = grapple.LeftLastInterval;
            float rightInterval = grapple.RightLastInterval;
            float difference = Mathf.Abs(leftInterval - rightInterval);
            if (difference < config.grappleSpeedTolerance)
            {
                grapple.SpeedLeaderStreak = 0;
                grapple.LastSpeedLeaderId = 0;
                grapple.CurrentLeaderId = 0;
                return;
            }

            int fasterId = leftInterval < rightInterval ? grapple.LeftId : grapple.RightId;
            if (grapple.LastSpeedLeaderId == fasterId)
                grapple.SpeedLeaderStreak++;
            else
            {
                grapple.LastSpeedLeaderId = fasterId;
                grapple.SpeedLeaderStreak = 1;
            }

            if (grapple.SpeedLeaderStreak >= config.grappleSpeedWinsRequired)
                ResolveGrapplePush(fasterId);
        }

        private void ApplyGrappleBalance(float deltaTime)
        {
            if (grapple == null || !grapple.IsActive || deltaTime <= 0f)
                return;

            BCombatantState left = GetOrCreateState(grapple.LeftId);
            BCombatantState right = GetOrCreateState(grapple.RightId);
            float baseDelta = config.grappleBalancePerSecond * deltaTime;
            float leftDelta = baseDelta;
            float rightDelta = baseDelta;
            if (grapple.CurrentLeaderId == grapple.LeftId)
                rightDelta += config.grapplePushedBalanceBonusPerSecond * deltaTime;
            else if (grapple.CurrentLeaderId == grapple.RightId)
                leftDelta += config.grapplePushedBalanceBonusPerSecond * deltaTime;

            float leftBefore = left.Balance;
            float rightBefore = right.Balance;
            left.Balance = Mathf.Clamp(left.Balance + leftDelta, 0f, config.maxBalance);
            right.Balance = Mathf.Clamp(right.Balance + rightDelta, 0f, config.maxBalance);
            UpdateDangerState(left, right.Id);
            UpdateDangerState(right, left.Id);
            Raise(new BCombatEvent(BCombatEventType.GrappleBalanceChanged, left.Id, right.Id, left.Balance - leftBefore));
            Raise(new BCombatEvent(BCombatEventType.GrappleBalanceChanged, right.Id, left.Id, right.Balance - rightBefore));

            bool leftFull = left.Balance >= config.maxBalance;
            bool rightFull = right.Balance >= config.maxBalance;
            if (!leftFull && !rightFull)
                return;

            Raise(new BCombatEvent(BCombatEventType.GrappleFull, left.Id, right.Id, left.Balance, config.grappleFullLaunchDistance, false));
            if (leftFull && rightFull)
            {
                Raise(new BCombatEvent(
                    BCombatEventType.Knockdown,
                    left.Id,
                    right.Id,
                    0f,
                    config.grappleFullLaunchDistance,
                    true,
                    1));
                Raise(new BCombatEvent(
                    BCombatEventType.Knockdown,
                    right.Id,
                    left.Id,
                    0f,
                    config.grappleFullLaunchDistance,
                    true,
                    -1));
                EndGrapple(true);
                return;
            }

            BCombatantState loser = leftFull ? left : right;
            BCombatantState winner = leftFull ? right : left;
            Raise(new BCombatEvent(BCombatEventType.Knockdown, winner.Id, loser.Id, 0f, config.grappleFullLaunchDistance, true));
            EndGrapple(true);
        }

        private void ResolveSingleMoverPush(BCombatantSnapshot left, BCombatantSnapshot right)
        {
            bool leftMoves = left.forwardMoveActive;
            BCombatantSnapshot mover = leftMoves ? left : right;
            BCombatantSnapshot blocker = leftMoves ? right : left;

            Raise(new BCombatEvent(
                BCombatEventType.BodyPush,
                mover.id,
                blocker.id,
                0f,
                config.singleMoverPushDistance,
                false,
                mover.facingSign));
        }

        private void ResolveSingleGrappleRetreat(int escapingId)
        {
            if (grapple == null || !grapple.IsActive)
                return;

            int opponentId = GetOtherGrapplePlayer(escapingId);
            BCombatantState escaping = GetOrCreateState(escapingId);
            BCombatantState opponent = GetOrCreateState(opponentId);
            escaping.Balance = Mathf.Max(0f, escaping.Balance - config.grappleEscapeBalanceDelta);
            UpdateDangerState(escaping, escapingId);
            opponent.Balance = Mathf.Min(config.maxBalance, opponent.Balance + config.grappleStaggerBalanceDelta);
            bool opponentDangerous = UpdateDangerState(opponent, escapingId);
            Raise(new BCombatEvent(BCombatEventType.GrappleEscape, escapingId, opponentId, -config.grappleEscapeBalanceDelta));
            if (opponentDangerous)
                Raise(new BCombatEvent(BCombatEventType.Knockdown, escapingId, opponentId, 0f, config.fullBalanceLaunchDistance, true));
            else
                Raise(new BCombatEvent(BCombatEventType.GrappleStagger, escapingId, opponentId, config.grappleStaggerBalanceDelta));
            EndGrapple(true);
        }

        private int GetOtherGrapplePlayer(int playerId)
        {
            return grapple.LeftId == playerId ? grapple.RightId : grapple.LeftId;
        }

        private void EndGrapple(bool emitEvent)
        {
            if (grapple == null || !grapple.IsActive)
                return;

            int leftId = grapple.LeftId;
            int rightId = grapple.RightId;
            grapple.IsActive = false;
            if (emitEvent)
                Raise(new BCombatEvent(BCombatEventType.GrappleEnded, leftId, rightId));
            grapple = null;
        }

        private void ResolveClash(
            BCombatantSnapshot attacker,
            BCombatantSnapshot defender,
            BCombatantState attackerState,
            BCombatantState defenderState,
            List<BCombatEvent> events)
        {
            if (attacker.attackKind != defender.attackKind)
            {
                BCombatantSnapshot strongCharge = attacker.attackKind == BAttackKind.Charge ? attacker : defender;
                BCombatantSnapshot weakPush = attacker.attackKind == BAttackKind.Charge ? defender : attacker;
                BCombatantState chargeWeakState = attacker.attackKind == BAttackKind.Charge ? defenderState : attackerState;
                float chargeDamage = config.StrengthToBalanceDamage(strongCharge.attackStrength);
                events.Add(Raise(new BCombatEvent(BCombatEventType.ClashOverpowered, strongCharge.id, weakPush.id, chargeDamage)));
                bool bigLaunch = ApplyHit(chargeWeakState, strongCharge.id, chargeDamage, events);
                if (!bigLaunch) events.Add(Raise(new BCombatEvent(
                    BCombatEventType.Knockback,
                    strongCharge.id,
                    weakPush.id,
                    0f,
                    config.StrengthToKnockback(strongCharge.attackStrength),
                    false)));
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.Knockback,
                    strongCharge.id,
                    strongCharge.id,
                    0f,
                    config.StrengthToKnockback(strongCharge.attackStrength) * config.strongSideRecoilMultiplier,
                    false)));
                return;
            }

            float difference = Mathf.Abs(attacker.attackStrength - defender.attackStrength);
            if (difference <= config.clashTolerance)
            {
                float attackerDamage = config.StrengthToBalanceDamage(defender.attackStrength) * config.evenClashDamageMultiplier;
                float defenderDamage = config.StrengthToBalanceDamage(attacker.attackStrength) * config.evenClashDamageMultiplier;

                events.Add(Raise(new BCombatEvent(BCombatEventType.ClashEven, attacker.id, defender.id)));
                bool attackerBigLaunch = ApplyHit(attackerState, defender.id, attackerDamage, events);
                bool defenderBigLaunch = ApplyHit(defenderState, attacker.id, defenderDamage, events);
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.Knockback,
                    defender.id,
                    attacker.id,
                    0f,
                    defenderBigLaunch ? 0f : config.StrengthToKnockback(defender.attackStrength) * 0.5f,
                    false)));
                events.Add(Raise(new BCombatEvent(
                    BCombatEventType.Knockback,
                    attacker.id,
                    defender.id,
                    0f,
                    attackerBigLaunch ? 0f : config.StrengthToKnockback(attacker.attackStrength) * 0.5f,
                    false)));
                return;
            }

            bool attackerIsStrong = attacker.attackStrength > defender.attackStrength;
            BCombatantSnapshot strong = attackerIsStrong ? attacker : defender;
            BCombatantSnapshot weak = attackerIsStrong ? defender : attacker;
            BCombatantState weakState = attackerIsStrong ? defenderState : attackerState;
            float damage = config.StrengthToBalanceDamage(strong.attackStrength);

            events.Add(Raise(new BCombatEvent(BCombatEventType.ClashOverpowered, strong.id, weak.id, damage)));
            bool weakBigLaunch = ApplyHit(weakState, strong.id, damage, events);
            if (!weakBigLaunch) events.Add(Raise(new BCombatEvent(
                BCombatEventType.Knockback,
                strong.id,
                weak.id,
                0f,
                config.StrengthToKnockback(strong.attackStrength),
                false)));
            events.Add(Raise(new BCombatEvent(
                BCombatEventType.Knockback,
                strong.id,
                strong.id,
                0f,
                config.StrengthToKnockback(strong.attackStrength) * config.strongSideRecoilMultiplier,
                false)));
        }

        private bool ApplyHit(
            BCombatantState target,
            int sourceId,
            float balanceDamage,
            List<BCombatEvent> events)
        {
            if (target.IsProtected || target.IsDefeated)
                return false;

            float oldBalance = target.Balance;
            target.Balance = Mathf.Clamp(target.Balance + balanceDamage, 0f, config.maxBalance);
            target.ProtectionRemaining = config.protectionDuration;
            target.RecoveryRemaining = config.recoveryLockDuration;
            target.StandingStillTime = 0f;

            bool dangerous = UpdateDangerState(target, sourceId);
            events.Add(Raise(new BCombatEvent(BCombatEventType.Hit, sourceId, target.Id, target.Balance - oldBalance, 0f, dangerous)));

            if (dangerous)
            {
                events.Add(Raise(new BCombatEvent(BCombatEventType.Knockdown, sourceId, target.Id, 0f, config.fullBalanceLaunchDistance, true)));
                return true;
            }

            return false;
        }

        private void ResolveEvadedAttack(
            BCombatantState attacker,
            int attackerId,
            int evaderId,
            List<BCombatEvent> events)
        {
            float oldBalance = attacker.Balance;
            attacker.Balance = Mathf.Clamp(attacker.Balance + config.evadePunishBalanceDamage, 0f, config.maxBalance);
            attacker.RecoveryRemaining = config.recoveryLockDuration;
            attacker.StandingStillTime = 0f;
            UpdateDangerState(attacker, evaderId);
            events.Add(Raise(new BCombatEvent(BCombatEventType.Whiff, attackerId, evaderId)));
            events.Add(Raise(new BCombatEvent(BCombatEventType.BalanceChanged, evaderId, attackerId, attacker.Balance - oldBalance)));
        }

        private bool UpdateDangerState(BCombatantState state, int sourceId)
        {
            bool dangerous = state.Balance >= config.EffectiveDangerBalanceThreshold;
            if (dangerous == state.IsDangerous)
                return dangerous;

            state.IsDangerous = dangerous;
            Raise(new BCombatEvent(
                dangerous ? BCombatEventType.DangerEntered : BCombatEventType.DangerExited,
                sourceId,
                state.Id));
            return dangerous;
        }

        private bool IsInReach(BCombatantSnapshot attacker, BCombatantSnapshot defender)
        {
            float horizontalOffset = defender.position.x - attacker.position.x;
            if (attacker.facingSign != 0 && Mathf.Sign(horizontalOffset) != attacker.facingSign)
                return false;

            float contactDistance = Mathf.Max(0f, attacker.bodyRadius) + Mathf.Max(0f, defender.bodyRadius);
            return Vector2.Distance(attacker.position, defender.position) <= contactDistance + 0.001f;
        }

        private BCombatEvent Raise(BCombatEvent combatEvent)
        {
            EventRaised?.Invoke(combatEvent);
            return combatEvent;
        }

        private sealed class GrappleSession
        {
            public readonly int LeftId;
            public readonly int RightId;
            public float StartedAt;
            public float CurrentTime;
            public float PendingLeaderAt;
            public int PendingLeaderId;
            public float PendingRetreatAt;
            public int PendingRetreatId;
            public int LeftPresses;
            public int RightPresses;
            public float LeftLastPressAt = -1f;
            public float RightLastPressAt = -1f;
            public float LeftLastInterval;
            public float RightLastInterval;
            public int LastSpeedLeaderId;
            public int SpeedLeaderStreak;
            public int CurrentLeaderId;
            public float LastTickAt = -1f;
            public bool IsActive = true;

            public int GetPushDirectionSign(int winnerId)
            {
                int loserId = winnerId == LeftId ? RightId : LeftId;
                return loserId == RightId ? 1 : -1;
            }

            public GrappleSession(int leftId, int rightId, float startedAt)
            {
                LeftId = leftId;
                RightId = rightId;
                StartedAt = startedAt;
                CurrentTime = startedAt;
                PendingLeaderAt = startedAt;
            }
        }
    }
}
