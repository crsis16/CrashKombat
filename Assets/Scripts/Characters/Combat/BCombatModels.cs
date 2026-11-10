using System;
using UnityEngine;

namespace CrashKombat.Combat
{
    public enum BActionState
    {
        Standing,
        Charging,
        Attacking,
        Retreating,
        Recovery,
        Grappling,
        Defeated
    }

    public enum BAttackKind
    {
        Short,
        Charge
    }

    public enum BCombatEventType
    {
        BodyBlocked,
        BodyPush,
        Hit,
        ClashEven,
        ClashOverpowered,
        ProtectedContact,
        ChargeInterrupted,
        Whiff,
        Knockback,
        BalanceChanged,
        DangerEntered,
        DangerExited,
        Knockdown,
        GrappleStarted,
        GrapplePress,
        GrapplePush,
        GrappleEnded,
        AttackBlocked,
        GrappleBalanceChanged,
        GrappleEscape,
        GrappleStagger,
        GrappleFull
    }

    [Serializable]
    public struct BCombatantSnapshot
    {
        public int id;
        public Vector2 position;
        public float bodyRadius;
        public int facingSign;

        public BActionState actionState;
        public bool isStandingStill;
        public bool isRetreating;
        public bool isEvading;
        public bool retreatStartedThisFrame;
        public bool forwardMoveActive;

        public bool attackActive;
        public int attackId;
        public BAttackKind attackKind;
        public float attackStrength;
        public float attackReach;
    }

    public readonly struct BCombatEvent
    {
        public readonly BCombatEventType type;
        public readonly int sourceId;
        public readonly int targetId;
        public readonly float balanceDelta;
        public readonly float knockbackDistance;
        public readonly int directionSign;
        public readonly bool canKnockDown;
        public readonly bool isChargedAttack;

        public BCombatEvent(
            BCombatEventType type,
            int sourceId,
            int targetId,
            float balanceDelta = 0f,
            float knockbackDistance = 0f,
            bool canKnockDown = false,
            int directionSign = 0,
            bool isChargedAttack = false)
        {
            this.type = type;
            this.sourceId = sourceId;
            this.targetId = targetId;
            this.balanceDelta = balanceDelta;
            this.knockbackDistance = knockbackDistance;
            this.directionSign = directionSign;
            this.canKnockDown = canKnockDown;
            this.isChargedAttack = isChargedAttack;
        }

        public BCombatEvent WithChargedAttack(bool charged) =>
            new BCombatEvent(type, sourceId, targetId, balanceDelta, knockbackDistance, canKnockDown,
                directionSign, charged);

        public BCombatEvent WithKnockbackDistance(float distance) =>
            new BCombatEvent(type, sourceId, targetId, balanceDelta, distance, canKnockDown,
                directionSign, isChargedAttack);

        public override string ToString()
        {
            return $"{type}: {sourceId}->{targetId}, balance={balanceDelta:0.##}, knockback={knockbackDistance:0.##}, direction={directionSign}, knockdown={canKnockDown}";
        }
    }

    public readonly struct GrappleProgress
    {
        public readonly bool Active;
        public readonly int Presses, OpponentPresses, LeaderId, SpeedWinStreak;
        public readonly float ResponseRemaining, EscapeResponseRemaining;
        public GrappleProgress(bool active, int presses, int opponentPresses, int leaderId, int speedWinStreak,
            float responseRemaining, float escapeResponseRemaining)
        {
            Active = active; Presses = presses; OpponentPresses = opponentPresses; LeaderId = leaderId;
            SpeedWinStreak = speedWinStreak; ResponseRemaining = responseRemaining; EscapeResponseRemaining = escapeResponseRemaining;
        }
    }

    public sealed class BCombatantState
    {
        internal readonly System.Collections.Generic.HashSet<int> resolvedAttackTargets =
            new System.Collections.Generic.HashSet<int>();

        internal int trackedAttackId = -1;

        public int Id { get; }
        public float Balance { get; internal set; }
        public bool IsDangerous { get; internal set; }
        public bool IsDefeated { get; internal set; }
        public float ProtectionRemaining { get; internal set; }
        public float RecoveryRemaining { get; internal set; }
        public float StandingStillTime { get; internal set; }

        public bool IsProtected => ProtectionRemaining > 0f;
        public bool IsInRecovery => RecoveryRemaining > 0f;

        public BCombatantState(int id, float initialBalance = 0f, float dangerThreshold = 100f)
        {
            Id = id;
            Balance = Mathf.Clamp(initialBalance, 0f, 120f);
            IsDangerous = Balance >= dangerThreshold;
        }

        internal void BeginAttack(int attackId)
        {
            if (trackedAttackId == attackId)
                return;

            trackedAttackId = attackId;
            resolvedAttackTargets.Clear();
        }

        internal bool TryRegisterHit(int targetId)
        {
            return resolvedAttackTargets.Add(targetId);
        }

        public void Reset(float balance = 0f, float maxBalance = 120f, float dangerThreshold = 100f)
        {
            float clampedMax = Mathf.Max(0f, maxBalance);
            Balance = Mathf.Clamp(balance, 0f, clampedMax);
            IsDangerous = Balance >= Mathf.Clamp(dangerThreshold, 0f, clampedMax) && clampedMax > 0f;
            IsDefeated = false;
            ProtectionRemaining = 0f;
            RecoveryRemaining = 0f;
            StandingStillTime = 0f;
            trackedAttackId = -1;
            resolvedAttackTargets.Clear();
        }
    }
}
