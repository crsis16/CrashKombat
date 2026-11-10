using System.Collections.Generic;
using UnityEngine;

namespace CrashKombat.Characters
{
    public sealed class CharacterPoseView : MonoBehaviour
    {
        [SerializeField] private CharacterActor actor;
        [SerializeField] private Transform visual;
        [SerializeField] private Transform arrow;
        [SerializeField] private Transform chargeBar;
        [SerializeField] private Transform chargeFill;
        private SpriteRenderer chargeFillRenderer;
        [SerializeField] private Animator animator;
        [Header("Big Launch: flight, landing and bounce")]
        [SerializeField] private BigLaunchMotion bigLaunch = new BigLaunchMotion();
        public event System.Action<int> KnockdownLanded;
        private bool showingKnockdown;
        private float previousKnockdownElapsed;
        private int nextLanding;
        private SpriteRenderer spriteRenderer;
        private Vector3 baseScale, basePosition;
        private Quaternion baseRotation;
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
        private readonly Dictionary<string, int> states = new Dictionary<string, int>();
        private SpriteRenderer[] ringOutRenderers;
        private int[] originalSortingOrders;
        private float ringOutProgress = -1f;
        private int ringOutSortingOrder;
        private bool ringOutSortingActive;
        private bool itemUseOverride;
        private Sprite itemUseFrame;
        public void Configure(CharacterActor owner, Transform shape, Transform facingArrow, Transform bar)
        { actor = owner; visual = shape; arrow = facingArrow; chargeBar = bar; }

        private void Awake() => SetChargeBarVisible(false);

        private void SetChargeBarVisible(bool visible)
        {
            if (chargeBar) chargeBar.gameObject.SetActive(visible);
            if (chargeFill) chargeFill.gameObject.SetActive(visible);
        }

        public void SetRingOutProgress(float progress, int sortingOrder)
        {
            ringOutProgress = Mathf.Clamp01(progress);
            ringOutSortingOrder = sortingOrder;
            CacheRingOutRenderers();
            if (!ringOutSortingActive)
            {
                for (int i = 0; i < ringOutRenderers.Length; i++)
                    originalSortingOrders[i] = ringOutRenderers[i] ? ringOutRenderers[i].sortingOrder : 0;
                ringOutSortingActive = true;
            }
            ApplyRingOutSorting();
        }

        public void ClearRingOut()
        {
            ringOutProgress = -1f;
            RestoreRingOutSorting();
        }

        public void SetItemUseFrame(Sprite frame)
        {
            itemUseFrame = frame;
            itemUseOverride = frame;
        }

        public void ClearItemUseFrame()
        {
            itemUseOverride = false;
            itemUseFrame = null;
        }

        public void RestoreRingOutSorting()
        {
            if (!ringOutSortingActive) return;
            CacheRingOutRenderers();
            for (int i = 0; i < ringOutRenderers.Length; i++)
                if (ringOutRenderers[i]) ringOutRenderers[i].sortingOrder = originalSortingOrders[i];
            ringOutSortingActive = false;
        }

        private void CacheRingOutRenderers()
        {
            if (ringOutRenderers != null) return;
            ringOutRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            originalSortingOrders = new int[ringOutRenderers.Length];
            for (int i = 0; i < ringOutRenderers.Length; i++)
                originalSortingOrders[i] = ringOutRenderers[i] ? ringOutRenderers[i].sortingOrder : 0;
        }

        private void ApplyRingOutSorting()
        {
            for (int i = 0; i < ringOutRenderers.Length; i++)
                if (ringOutRenderers[i]) ringOutRenderers[i].sortingOrder = ringOutSortingOrder;
        }

        private void Start()
        {
            CacheRingOutRenderers();
            if (!visual) return;
            baseScale = visual.localScale; basePosition = visual.localPosition; baseRotation = visual.localRotation;
            spriteRenderer = visual.GetComponent<SpriteRenderer>();
            if (!animator) animator = visual.GetComponent<Animator>();
            if (!animator || !animator.runtimeAnimatorController) return;
            // The simulation owns animation time so poses stay synchronized with character state.
            animator.speed = 0;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                clips[clip.name] = clip;
                states[clip.name] = Animator.StringToHash("Base Layer." + clip.name);
            }
        }

        public static string SelectAnimation(CharacterSnapshot snapshot)
        {
            switch (snapshot.State)
            {
                case CharacterState.Moving:
                    int direction = snapshot.LeftHeld == snapshot.RightHeld ? 0 : snapshot.LeftHeld ? -1 : 1;
                    return direction == 0 ? "Idle" : direction == snapshot.Facing ? "WalkForward" : "WalkBackward";
                case CharacterState.Pushing: return "Push";
                case CharacterState.Recovering: return snapshot.PushAnimationProgress >= 0f ? "Push" : "Idle";
                case CharacterState.Charging: return "Charge";
                case CharacterState.Dashing: return "Dash";
                case CharacterState.Backstepping: return "DodgeBack";
                case CharacterState.Hit: return "SmallLaunch";
                case CharacterState.Unbalanced: return "Unbalanced";
                case CharacterState.KnockedDown: return "BigLaunch";
                case CharacterState.Grappling: return "Grapple";
                default: return "Idle";
            }
        }

        private bool UpdateAnimation(CharacterSnapshot snapshot)
        {
            if (!animator || !animator.isActiveAndEnabled || !animator.runtimeAnimatorController) return false;
            float elapsed = actor.Machine.StateElapsed;
            float launchTime = bigLaunch.TimelineTime(elapsed, elapsed + snapshot.StateRemaining);
            string prefix = "P" + snapshot.PlayerId + "_";
            string name = prefix + SelectAnimation(snapshot);
            if (snapshot.State == CharacterState.KnockedDown && launchTime >= bigLaunch.FlightDuration &&
                clips.ContainsKey(prefix + "Down") && animator.HasState(0, states[prefix + "Down"]))
                name = prefix + "Down";
            if (!clips.TryGetValue(name, out var clip) || !animator.HasState(0, states[name])) return false;
            float normalized;
            if (snapshot.PushAnimationProgress >= 0f)
                normalized = Mathf.Min(snapshot.PushAnimationProgress, 0.999999f);
            else switch (snapshot.State)
            {
                case CharacterState.Charging:
                    normalized = Mathf.Min(snapshot.Charge01, 0.999999f); break;
                case CharacterState.Pushing:
                case CharacterState.Dashing:
                case CharacterState.Backstepping:
                    normalized = Mathf.Min(elapsed / Mathf.Max(0.001f, elapsed + snapshot.StateRemaining), 0.999999f); break;
                case CharacterState.KnockedDown:
                    normalized = Mathf.Min(name == prefix + "Down" ? bigLaunch.DownProgress(launchTime)
                        : Mathf.Clamp01(launchTime / bigLaunch.FlightDuration), .999999f); break;
                default:
                    normalized = Mathf.Repeat(elapsed / Mathf.Max(0.001f, clip.length), 1); break;
            }
            animator.speed = 0;
            animator.Play(states[name], 0, normalized);
            animator.Update(0);
            return true;
        }

        private void LateUpdate()
        {
            SetChargeBarVisible(actor && actor.isActiveAndEnabled && actor.Machine != null
                && visual && ringOutProgress < 0f && actor.Machine.State == CharacterState.Charging);
            if (!actor || !actor.isActiveAndEnabled || actor.Machine == null || !visual)
            { showingKnockdown = false; return; }
            if (itemUseOverride)
            {
                if (spriteRenderer) spriteRenderer.sprite = itemUseFrame;
                return;
            }
            if (ringOutProgress >= 0f)
            {
                showingKnockdown = false;
                visual.localPosition = basePosition;
                visual.localRotation = baseRotation;
                visual.localScale = baseScale;
                string ringOutName = "P" + actor.Machine.PlayerId + "_RingOut";
                if (animator && animator.isActiveAndEnabled &&
                    states.TryGetValue(ringOutName, out int ringOutState) && animator.HasState(0, ringOutState))
                {
                    animator.speed = 0;
                    animator.Play(ringOutState, 0, Mathf.Min(ringOutProgress, 0.999999f));
                    animator.Update(0);
                }
                if (ringOutSortingActive) ApplyRingOutSorting();
                return;
            }

            var s = actor.Snapshot;
            bool animated = UpdateAnimation(s);
            Vector3 scale = baseScale; float angle = 0, shift = 0;
            switch (s.State)
            {
                case CharacterState.AttackPending:
                case CharacterState.Charging:
                    if (!animated) { scale.y *= 1 - 0.25f * s.Charge01; scale.x *= 1 + 0.2f * s.Charge01; } break;
                case CharacterState.Dashing: if (!animated) angle = -25 * s.Facing; break;
                case CharacterState.Backstepping: if (!animated) angle = 18 * s.Facing; break;
                case CharacterState.Pushing:
                case CharacterState.Recovering when s.PushAnimationProgress >= 0f:
                    if (!animated) { shift = s.AttackPhase == AttackPhase.Active ? 0.25f * s.Facing : 0; angle = -12 * s.Facing; } break;
                case CharacterState.Hit: shift = -0.15f * s.Facing; angle = 20 * s.Facing; break;
                case CharacterState.Unbalanced: angle = 25 * s.Facing + Mathf.Sin(actor.Machine.StateElapsed * 15) * 8; break;
                case CharacterState.KnockedDown:
                    if (!animated) angle = 90 * s.Facing * Mathf.Clamp01(
                        bigLaunch.TimelineTime(actor.Machine.StateElapsed, actor.Machine.StateElapsed + s.StateRemaining) / bigLaunch.FlightDuration);
                    break;
                case CharacterState.Grappling: angle = -15 * s.Facing; scale.x *= 1.1f; break;
            }
            // Use one mirror operation; Player2 may already have Flip X enabled in its prefab.
            if (spriteRenderer)
            {
                // Grapple sheets are authored from opposing sides; other P2 sheets share P1's orientation.
                spriteRenderer.flipX = s.State != CharacterState.Grappling && s.Facing < 0;
                scale.x = Mathf.Abs(scale.x);
            }
            else scale.x *= s.Facing;
            visual.localScale = scale;
            visual.localRotation = baseRotation * Quaternion.Euler(0, 0, angle);
            float launchTime = bigLaunch.TimelineTime(actor.Machine.StateElapsed, actor.Machine.StateElapsed + s.StateRemaining);
            visual.localPosition = basePosition + new Vector3(shift,
                s.State == CharacterState.KnockedDown ? bigLaunch.HeightAt(launchTime) : 0, 0);
            UpdateLandings(s, launchTime);
            if (arrow) arrow.localScale = new Vector3(s.Facing * 0.5f, 0.18f, 1);
            if (chargeFill)
            {
                float amount = Mathf.Clamp01(s.Charge01);
                if (!chargeFillRenderer) chargeFillRenderer = chargeFill.GetComponent<SpriteRenderer>();
                if (chargeFillRenderer) chargeFillRenderer.enabled = amount > 0f;
                // Keep the frame fixed and grow the yellow fill from its left edge.
                chargeFill.localScale = new Vector3(0.9f * amount, 0.56f, 1f);
                chargeFill.localPosition = new Vector3(-7.8795f * (1f - amount), 0f, 0f);
            }
            else if (chargeBar) chargeBar.localScale = new Vector3(Mathf.Max(0.01f, s.Charge01), 0.08f, 1);
        }

        private void UpdateLandings(CharacterSnapshot snapshot, float time)
        {
            if (snapshot.State != CharacterState.KnockedDown) { showingKnockdown = false; return; }
            float elapsed = actor.Machine.StateElapsed;
            if (!showingKnockdown || elapsed < previousKnockdownElapsed) nextLanding = 0;
            showingKnockdown = true;
            previousKnockdownElapsed = elapsed;
            // Catch crossed contacts once even when one rendered frame spans multiple fixed steps.
            while (nextLanding <= bigLaunch.BounceCount && time + .00001f >= bigLaunch.LandingTime(nextLanding))
            {
                int landing = nextLanding++;
                KnockdownLanded?.Invoke(landing);
            }
        }

        private void OnDisable()
        {
            showingKnockdown = false;
            SetChargeBarVisible(false);
        }

        private void OnDrawGizmos()
        {
            if (!actor || actor.Machine == null) return;
            var s = actor.Snapshot;
            Gizmos.color = Color.white; Gizmos.DrawWireCube(actor.Motor.Position, actor.Motor.BodyBounds.size);
            Gizmos.color = Color.yellow;
            var start = (Vector3)actor.Motor.Position;
            Gizmos.DrawLine(start, start + Vector3.right * s.Facing * actor.Tuning.pushReach);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(start + Vector3.up * 0.1f, start + Vector3.up * 0.1f +
                Vector3.right * s.Facing * Mathf.Lerp(actor.Tuning.dashMinDistance, actor.Tuning.dashMaxDistance, s.Charge01));
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(start - Vector3.up * 0.1f, start - Vector3.up * 0.1f -
                Vector3.right * s.Facing * actor.Tuning.backstepDistance);
        }
    }
}
