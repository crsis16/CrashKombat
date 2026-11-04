using UnityEngine;

namespace CrashKombat.Characters
{
    [CreateAssetMenu(menuName = "CrashKombat/Character Tuning")]
    public sealed class CharacterTuning : ScriptableObject
    {
        [Min(0)] public float moveSpeed = 3;
        [Min(0.01f)] public float longPressThreshold = 0.2f;//按住多久算长按
        [Min(0.02f)] public float fullChargeTime = 1;//按住多久算满蓄力
        [Min(0.001f)] public float pushStartup = 0.08f;//推手前摇
        [Min(0.001f)] public float pushActive = 0.10f;//推手有效时间
        [Min(0.001f)] public float pushRecovery = 0.20f;//推手后摇
        [Min(0.001f)] public float cancelRecovery = 0.08f;//取消蓄力后的恢复时间
        [Min(0)] public float dashMinDistance = 0f;//最低蓄力时的冲撞距离
        [Min(0)] public float dashMaxDistance = 3f;//满蓄力时的冲撞距离
        [Min(0.01f)] public float dashMinDuration = 0.25f;//最低蓄力持续时间
        [Min(0.01f)] public float dashMaxDuration = 0.50f;//满蓄力冲撞持续时间
        [Min(0.001f)] public float dashRecovery = 0.20f;//冲撞后摇
        [Min(0.001f)] public float dashBrakeDuration = 0.12f;//冲撞被反向输入中止时的制动时间
        [Min(0.01f)] public float doubleTapWindow = 0.25f;//双击输入的时间窗口
        [Min(0)] public float backstepDistance = 1.20f;//后撤距离
        [Min(0.01f)] public float backstepDuration = 0.15f;//后撤持续时间
        [Min(0.001f)] public float backstepRecovery = 0.15f;//后撤后摇
        [Min(0)] public float backstepCooldown = 1;//后撤冷却时间
        [Min(0.01f)] public float debugHitDuration = 0.25f;//调试按钮注入受击的持续时间
        [Min(0.01f)] public float debugUnbalancedDuration = 0.60f;//	调试按钮注入失衡的持续时间
        [Min(0.01f)] public float knockdownDuration = 1.20f;//倒地持续时间
        [Min(0)] public float pushReach = 0.90f;

        public void Validate()
        {
            moveSpeed = Mathf.Max(0, moveSpeed);
            longPressThreshold = Mathf.Max(0.01f, longPressThreshold);
            fullChargeTime = Mathf.Max(longPressThreshold + 0.01f, fullChargeTime);
            pushStartup = Mathf.Max(0.001f, pushStartup);
            pushActive = Mathf.Max(0.001f, pushActive);
            pushRecovery = Mathf.Max(0.001f, pushRecovery);
            cancelRecovery = Mathf.Max(0.001f, cancelRecovery);
            dashMinDistance = Mathf.Max(0, dashMinDistance);
            dashMaxDistance = Mathf.Max(dashMinDistance, dashMaxDistance);
            dashMinDuration = Mathf.Max(0.01f, dashMinDuration);
            dashMaxDuration = Mathf.Max(dashMinDuration, dashMaxDuration);
            dashRecovery = Mathf.Max(0.001f, dashRecovery);
            dashBrakeDuration = Mathf.Max(0.001f, dashBrakeDuration);
            doubleTapWindow = Mathf.Max(0.01f, doubleTapWindow);
            backstepDistance = Mathf.Max(0, backstepDistance);
            backstepDuration = Mathf.Max(0.01f, backstepDuration);
            backstepRecovery = Mathf.Max(0.001f, backstepRecovery);
            backstepCooldown = Mathf.Max(0, backstepCooldown);
            debugHitDuration = Mathf.Max(0.01f, debugHitDuration);
            debugUnbalancedDuration = Mathf.Max(0.01f, debugUnbalancedDuration);
            knockdownDuration = Mathf.Max(0.01f, knockdownDuration);
            pushReach = Mathf.Max(0, pushReach);
        }

        private void OnValidate() => Validate();
    }
}
