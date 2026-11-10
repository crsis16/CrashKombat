using UnityEngine;

namespace CrashKombat.Characters
{
    [CreateAssetMenu(menuName = "CrashKombat/Character Tuning")]
    public sealed class CharacterTuning : ScriptableObject
    {
        [Min(0)] public float moveSpeed = 3;
        [Min(0.01f)] public float longPressThreshold = 0.17f;//按住多久算长按
        [Min(0.02f)] public float fullChargeTime = 0.85f;//按住多久算满蓄力
        [Min(0.001f)] public float pushStartup = 0.07f;//推手前摇
        [Min(0.001f)] public float pushActive = 0.10f;//推手有效时间
        [Min(0.001f)] public float pushRecovery = 0.16f;//推手后摇
        [Tooltip("普通推手的额外出招间隔。两次推手起手至少间隔前摇+有效时间+后摇+此值；0关闭限制。不锁移动、闪避或蓄力冲撞。")]
        [Min(0f)] public float pushCooldown = 0.12f;
        [Min(0.001f)] public float cancelRecovery = 0.08f;//取消蓄力后的恢复时间
        [Min(0)] public float dashMinDistance = 0.6f;//最低蓄力时的冲撞距离
        [Min(0)] public float dashMaxDistance = 3f;//满蓄力时的冲撞距离
        [Min(0.01f)] public float dashMinDuration = 0.20f;//最低蓄力持续时间
        [Min(0.01f)] public float dashMaxDuration = 0.42f;//满蓄力冲撞持续时间
        [Min(0.001f)] public float dashRecovery = 0.14f;//落空后的完整后摇
        [Min(0.001f)] public float dashHitRecovery = 0.10f;//命中后的恢复时间
        [Min(0.001f)] public float dashBrakeDuration = 0.10f;//冲撞被反向输入中止时的制动时间
        [Min(0.01f)] public float doubleTapWindow = 0.20f;//双击输入的时间窗口
        [Min(0)] public float backstepDistance = 1f;//后撤距离
        [Min(0.01f)] public float backstepDuration = 0.13f;//后撤持续时间
        [Min(0.001f)] public float backstepRecovery = 0.12f;//后撤后摇
        [Min(0)] public float backstepCooldown = 0.7f;//后撤冷却时间
        [Min(0)] public float backstepEvadeDuration = 0.10f;//撤步起始闪避攻击窗口，0关闭
        [Header("Input buffering and cancel windows")]
        [Min(0f)] public float attackBufferTime = 0.12f;//攻击预输入缓存
        [Min(0f)] public float directionBufferTime = 0.08f;//方向预输入缓存
        [Min(0f)] public float actionCancelWindow = 0.06f;//动作后段可取消窗口
        [Min(0.01f)] public float debugHitDuration = 0.25f;//调试按钮注入受击的持续时间
        [Min(0.01f)] public float knockdownDuration = 1.20f;//倒地持续时间
        [Tooltip("普通推手从角色中心到伸出手掌的世界距离；手掌碰到对方身体边缘即可命中。冲撞仍需身体接触。")]
        [Min(0)] public float pushReach = 0.90f;

        public void Validate()
        {
            moveSpeed = Mathf.Max(0, moveSpeed);
            longPressThreshold = Mathf.Max(0.01f, longPressThreshold);
            fullChargeTime = Mathf.Max(longPressThreshold + 0.01f, fullChargeTime);
            pushStartup = Mathf.Max(0.001f, pushStartup);
            pushActive = Mathf.Max(0.001f, pushActive);
            pushRecovery = Mathf.Max(0.001f, pushRecovery);
            pushCooldown = Mathf.Max(0f, pushCooldown);
            cancelRecovery = Mathf.Max(0.001f, cancelRecovery);
            dashMinDistance = Mathf.Max(0, dashMinDistance);
            dashMaxDistance = Mathf.Max(dashMinDistance, dashMaxDistance);
            dashMinDuration = Mathf.Max(0.01f, dashMinDuration);
            dashMaxDuration = Mathf.Max(dashMinDuration, dashMaxDuration);
            dashRecovery = Mathf.Max(0.001f, dashRecovery);
            dashHitRecovery = Mathf.Max(0.001f, dashHitRecovery);
            dashBrakeDuration = Mathf.Max(0.001f, dashBrakeDuration);
            doubleTapWindow = Mathf.Max(0.01f, doubleTapWindow);
            backstepDistance = Mathf.Max(0, backstepDistance);
            backstepDuration = Mathf.Max(0.01f, backstepDuration);
            backstepRecovery = Mathf.Max(0.001f, backstepRecovery);
            backstepCooldown = Mathf.Max(0, backstepCooldown);
            backstepEvadeDuration = Mathf.Clamp(backstepEvadeDuration, 0, backstepDuration);
            attackBufferTime = Mathf.Max(0, attackBufferTime);
            directionBufferTime = Mathf.Max(0, directionBufferTime);
            actionCancelWindow = Mathf.Max(0, actionCancelWindow);
            debugHitDuration = Mathf.Max(0.01f, debugHitDuration);
            knockdownDuration = Mathf.Max(0.01f, knockdownDuration);
            pushReach = Mathf.Max(0, pushReach);
        }

        private void OnValidate() => Validate();
    }
}
