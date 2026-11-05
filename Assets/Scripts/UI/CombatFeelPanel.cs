using CrashKombat.Characters;
using CrashKombat.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace CrashKombat.UI
{
    /// <summary>One panel per player. All scene/UI references are assigned manually.</summary>
    public sealed class CombatFeelPanel : MonoBehaviour
    {
        [SerializeField] private CharacterWorld world;
        [SerializeField] private CharacterActor actor;
        [SerializeField] private GameObject grappleGroup;
        [SerializeField] private Image ownProgress;
        [SerializeField] private Image opponentProgress;
        [SerializeField] private Image pressPulse;
        [SerializeField] private Text grappleLabel;
        [Tooltip("Optional developer diagnostics; leave empty for the player HUD.")]
        [SerializeField] private Text debugLabel;
        [SerializeField] private Color normalColor = new Color(0.2f, 0.75f, 0.95f);
        [SerializeField] private Color leadingColor = new Color(1f, 0.8f, 0.2f);
        [SerializeField] private Color warningColor = new Color(0.95f, 0.2f, 0.18f);
        [SerializeField, Min(0.01f)] private float pulseDuration = 0.12f;
        private float pulseRemaining;
        private CharacterWorld subscribedWorld;

        private void OnEnable()
        {
            subscribedWorld = world;
            if (subscribedWorld) subscribedWorld.CombatEvent += OnCombatEvent;
        }

        private void OnDisable()
        {
            if (subscribedWorld) subscribedWorld.CombatEvent -= OnCombatEvent;
            subscribedWorld = null;
            if (pressPulse) pressPulse.color = Color.clear;
        }

        private void OnCombatEvent(BCombatEvent value)
        {
            if (actor && actor.Machine != null && value.type == BCombatEventType.GrapplePress &&
                value.sourceId == actor.Machine.PlayerId) pulseRemaining = pulseDuration;
        }

        private void Update()
        {
            if (!world || !actor || actor.Machine == null) return;
            var state = actor.Snapshot;
            var grapple = world.GetGrappleProgress(state.PlayerId);
            if (grappleGroup && grappleGroup.activeSelf != grapple.Active) grappleGroup.SetActive(grapple.Active);
            float threshold = Mathf.Max(1, world.GrapplePressesToLaunch);
            if (ownProgress)
            {
                ownProgress.fillAmount = Mathf.Clamp01(grapple.Presses / threshold);
                ownProgress.color = grapple.LeaderId == state.PlayerId ? leadingColor : normalColor;
            }
            if (opponentProgress)
            {
                opponentProgress.fillAmount = Mathf.Clamp01(grapple.OpponentPresses / threshold);
                opponentProgress.color = grapple.OpponentPresses >= threshold * 0.75f ? warningColor : normalColor;
            }
            pulseRemaining = Mathf.Max(0f, pulseRemaining - Time.unscaledDeltaTime);
            if (pressPulse) pressPulse.color = new Color(normalColor.r, normalColor.g, normalColor.b,
                Mathf.Clamp01(pulseRemaining / Mathf.Max(0.01f, pulseDuration)));

            if (grappleLabel)
            {
                var combatState = world.GetCombatState(state.PlayerId);
                bool danger = combatState != null && combatState.IsDangerous || grapple.OpponentPresses >= threshold * 0.75f;
                string leader = grapple.LeaderId == 0 ? "Even" : grapple.LeaderId == state.PlayerId ? "Leading" : "Opponent leads";
                string escape = state.BackstepCooldown > 0f ? $"Retreat {state.BackstepCooldown:0.0}s" : "Retreat ready";
                if (grapple.EscapeResponseRemaining > 0f) escape = $"Escape response {grapple.EscapeResponseRemaining:0.00}s";
                grappleLabel.text = grapple.Active ? $"{grapple.Presses}/{threshold:0}   Opponent {grapple.OpponentPresses}/{threshold:0}\n" +
                    $"{leader}   Speed streak {grapple.SpeedWinStreak}\n{escape}" + (danger ? "\nLaunch danger!" : "") : "";
                grappleLabel.color = danger ? warningColor : normalColor;
            }

            if (debugLabel)
                debugLabel.text = $"P{state.PlayerId} {state.State} / {state.AttackPhase}\n" +
                    $"Input to simulation {state.LastInputLatency * 1000f:0.0}ms | Speed {state.Velocity.x:0.00}\n" +
                    $"Buffer attack {state.AttackBufferRemaining:0.000}s / direction {state.DirectionBufferRemaining:0.000}s\n" +
                    $"Hitstop {world.HitstopRemaining:0.000}s | Retreat {state.BackstepCooldown:0.00}s";
        }
    }
}
