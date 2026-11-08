using UnityEngine;

namespace CrashKombat.Combat
{
    [CreateAssetMenu(fileName = "BCombatConfig", menuName = "Aplus/B Combat Config")]
    public sealed class BCombatConfig : ScriptableObject
    {
        [Header("Charge and strength")]
        [Min(0f)] public float shortChargeThreshold = 0.17f;
        [Min(0.01f)] public float maxChargeTime = 0.85f;
        [Range(0f, 1f)] public float clashTolerance = 0.10f;
        [Min(0f)] public float shortBalanceDamage = 15f;
        [Min(0f)] public float fullChargeBalanceDamage = 35f;

        [Header("Collision")]
        [Min(0f)] public float shortReach = 0f;
        [Min(0f)] public float fullChargeReach = 0f;
        [Min(0f)] public float baseKnockback = 0.35f;
        [Min(0f)] public float fullChargeKnockback = 1f;
        [Range(0f, 1f)] public float evenClashDamageMultiplier = 0.5f;
        [Range(0f, 1f)] public float strongSideRecoilMultiplier = 0.2f;

        [Header("Protection")]
        [Min(0f)] public float protectionDuration = 0.25f;
        [Range(0f, 1f)] public float protectedKnockbackMultiplier = 0.5f;
        [Min(0f)] public float evadePunishBalanceDamage = 10f;

        [Header("Grapple (D forward movement)")]
        public bool enableGrapple = true;
        [Min(0.01f)] public float grappleResponseWindow = 0.20f;
        [Min(0f)] public float grapplePushDistance = 0.8f;
        [Min(0f)] public float grappleMaxDuration = 0f;
        [Min(0.001f)] public float grappleSpeedTolerance = 0.04f;
        [Min(1)] public int grappleSpeedWinsRequired = 2;
        [Min(1)] public int grapplePressesToLaunch = 10;
        [Min(0f)] public float singleMoverPushDistance = 0.35f;
        [Min(0f)] public float grappleBalancePerSecond = 3f;
        [Min(0f)] public float grapplePushedBalanceBonusPerSecond = 4f;
        [Min(0f)] public float grappleLaunchBalanceDelta = 20f;
        [Min(0f)] public float grappleSimultaneousRetreatWindow = 0.12f;
        [Min(0f)] public float grappleEscapeBalanceDelta = 10f;
        [Min(0f)] public float grappleStaggerBalanceDelta = 15f;
        [Min(0f)] public float grappleFullLaunchDistance = 3f;
        [Min(0f)] public float fullBalanceLaunchDistance = 3f;

        [Header("Hit feel")]
        [Min(0f)] public float hitstopHitDuration = 0.035f;
        [Min(0f)] public float hitstopChargeDuration = 0.060f;
        [Min(0f)] public float hitstopClashDuration = 0.060f;
        [Min(0f)] public float hitstopKnockdownDuration = 0.075f;
        [Min(0f)] public float hitstopGrapplePushDuration = 0.020f;

        [Header("Recovery")]
        [Min(0f)] public float recoveryLockDuration = 0.18f;
        [Min(0f)] public float balanceRecoveryDelay = 1f;
        [Min(0f)] public float balanceRecoverySpeed = 12f;
        [Min(0f)] public float dangerBalanceThreshold = 100f;
        [Min(0f)] public float maxBalance = 120f;

        public float EffectiveDangerBalanceThreshold => Mathf.Clamp(dangerBalanceThreshold, 0f, maxBalance);

        public float StrengthToBalanceDamage(float strength)
        {
            return Mathf.Lerp(shortBalanceDamage, fullChargeBalanceDamage, Mathf.Clamp01(strength));
        }

        public float StrengthToReach(float strength)
        {
            return Mathf.Lerp(shortReach, fullChargeReach, Mathf.Clamp01(strength));
        }

        public float StrengthToKnockback(float strength)
        {
            return Mathf.Lerp(baseKnockback, fullChargeKnockback, Mathf.Clamp01(strength));
        }

        public float ChargeTimeToStrength(float heldSeconds)
        {
            if (heldSeconds <= shortChargeThreshold)
                return 0f;

            return Mathf.Clamp01(
                (heldSeconds - shortChargeThreshold) /
                Mathf.Max(0.0001f, maxChargeTime - shortChargeThreshold));
        }

        public float HitstopDurationFor(BCombatEventType type)
        {
            switch (type)
            {
                case BCombatEventType.Hit:
                case BCombatEventType.ProtectedContact:
                    return hitstopHitDuration;
                case BCombatEventType.ClashEven:
                case BCombatEventType.ClashOverpowered:
                    return hitstopClashDuration;
                case BCombatEventType.Knockdown:
                    return hitstopKnockdownDuration;
                case BCombatEventType.GrapplePush:
                    return hitstopGrapplePushDuration;
                default:
                    return 0f;
            }
        }
    }
}
