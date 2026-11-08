using System;
using UnityEngine;

namespace CrashKombat.Characters
{
    /// <summary>Samples manually assigned action effects from character state and simulation time.</summary>
    [DisallowMultipleComponent]
    public sealed class CharacterActionEffects : MonoBehaviour
    {
        [SerializeField] private CharacterActor actor;
        [SerializeField] private LoopEffect chargeEffect = new LoopEffect();
        [SerializeField] private LoopEffect dashDust = new LoopEffect();
        [Tooltip("Plays once over the backstep action; hidden during its recovery.")]
        [SerializeField] private LoopEffect dodgeEffect = new LoopEffect();
        [Tooltip("Loops while Unbalanced or KnockedDown (Big Launch). Place this effect above the head.")]
        [SerializeField] private LoopEffect unbalancedEffect = new LoopEffect();

        [Serializable]
        private sealed class LoopEffect
        {
            [Tooltip("Animator on a dedicated child effect object. This object is enabled/disabled by the driver.")]
            public Animator animator;
            [Tooltip("Optional. Assign manually to mirror right-facing artwork for player 2.")]
            public SpriteRenderer spriteRenderer;
            [Tooltip("Empty uses the controller's default state. Otherwise enter its full path, e.g. Base Layer.ChargeEffects.")]
            public string stateName = "";
            [Tooltip("Loop speed for Dash Dust and Unbalanced Effect. Charge and Dodge follow action progress.")]
            [Min(0f)] public float playbackSpeed = 1f;
            public bool flipWithFacing = true;

            private bool playing, initialized, attempted, faulted, originalFlipX;
            private bool originalRootMotion;
            private float originalSpeed, startElapsed, previousElapsed, stateLength;
            private int stateHash, actionId;
            private AnimatorCullingMode originalCulling;

            public void Initialize(Transform owner)
            {
                if (attempted || !animator) return;
                attempted = true;
                // Never disable the driver itself, a parent, or another character's object.
                if (animator.transform == owner || !animator.transform.IsChildOf(owner))
                {
                    Debug.LogWarning("CharacterActionEffects: assign an Animator on a dedicated child of this driver.", owner);
                    return;
                }
                originalSpeed = animator.speed;
                originalRootMotion = animator.applyRootMotion;
                originalCulling = animator.cullingMode;
                if (spriteRenderer) originalFlipX = spriteRenderer.flipX;
                initialized = true;
                animator.speed = 0f;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.gameObject.SetActive(false);
            }

            public void Sample(bool visible, float elapsed, int facing, int currentActionId, float progress = -1f)
            {
                if (!initialized || !animator || faulted) return;
                if (!visible) { Hide(); return; }
                if (!playing || elapsed < previousElapsed || actionId != currentActionId)
                {
                    animator.gameObject.SetActive(true);
                    if (!animator.isActiveAndEnabled || !animator.runtimeAnimatorController || animator.layerCount == 0)
                    {
                        Debug.LogWarning("CharacterActionEffects: enable the effect Animator and assign a controller with a default animation state.", animator);
                        Hide();
                        faulted = true;
                        return;
                    }
                    animator.Rebind();
                    animator.speed = 0f;
                    animator.Update(0f);
                    stateHash = string.IsNullOrWhiteSpace(stateName)
                        ? animator.GetCurrentAnimatorStateInfo(0).fullPathHash : Animator.StringToHash(stateName);
                    if (!animator.HasState(0, stateHash))
                    {
                        Debug.LogWarning("CharacterActionEffects: animation state not found: " + stateName, animator);
                        Hide();
                        faulted = true;
                        return;
                    }
                    animator.Play(stateHash, 0, 0f);
                    animator.Update(0f);
                    var clips = animator.GetCurrentAnimatorClipInfo(0);
                    stateLength = clips.Length > 0 && clips[0].clip
                        ? Mathf.Max(0.001f, clips[0].clip.length)
                        : Mathf.Max(0.001f, animator.GetCurrentAnimatorStateInfo(0).length);
                    startElapsed = elapsed;
                    actionId = currentActionId;
                    playing = true;
                }
                previousElapsed = elapsed;
                float time = Mathf.Max(0f, elapsed - startElapsed) * Mathf.Max(0f, playbackSpeed);
                // Stay just below 1 so even a looping charge clip holds its final frame instead of wrapping.
                float normalized = progress >= 0f ? Mathf.Min(Mathf.Clamp01(progress), 0.999999f)
                    : Mathf.Repeat(time / stateLength, 1f);
                animator.speed = 0f;
                animator.Play(stateHash, 0, normalized);
                animator.Update(0f);
                if (spriteRenderer && flipWithFacing) spriteRenderer.flipX = originalFlipX ^ (facing < 0);
            }

            public void Hide()
            {
                playing = false;
                if (initialized && animator && animator.gameObject.activeSelf) animator.gameObject.SetActive(false);
            }

            public void Release()
            {
                Hide();
                attempted = faulted = false;
                if (!initialized) return;
                if (animator)
                {
                    animator.speed = originalSpeed;
                    animator.applyRootMotion = originalRootMotion;
                    animator.cullingMode = originalCulling;
                }
                if (spriteRenderer) spriteRenderer.flipX = originalFlipX;
                initialized = false;
            }
        }

        private void OnEnable()
        {
            chargeEffect.Initialize(transform);
            dashDust.Initialize(transform);
            dodgeEffect.Initialize(transform);
            unbalancedEffect.Initialize(transform);
        }

        private void LateUpdate()
        {
            // Children may start inactive; the driver itself must stay active.
            chargeEffect.Initialize(transform);
            dashDust.Initialize(transform);
            dodgeEffect.Initialize(transform);
            unbalancedEffect.Initialize(transform);
            if (!actor || !actor.isActiveAndEnabled || actor.Machine == null)
            {
                chargeEffect.Hide();
                dashDust.Hide();
                dodgeEffect.Hide();
                unbalancedEffect.Hide();
                return;
            }
            CharacterSnapshot snapshot = actor.Snapshot;
            float elapsed = actor.Machine.StateElapsed;
            float chargeStart = actor.Tuning ? actor.Tuning.longPressThreshold / actor.Tuning.fullChargeTime : 0f;
            float chargeProgress = Mathf.InverseLerp(chargeStart, 1f, snapshot.Charge01);
            chargeEffect.Sample(snapshot.State == CharacterState.Charging, elapsed, snapshot.Facing, snapshot.ActionId, chargeProgress);
            dashDust.Sample(snapshot.State == CharacterState.Dashing, elapsed, snapshot.Facing, snapshot.ActionId);
            float dodgeProgress = elapsed / Mathf.Max(0.001f, elapsed + snapshot.StateRemaining);
            dodgeEffect.Sample(snapshot.State == CharacterState.Backstepping,
                elapsed, snapshot.Facing, snapshot.ActionId, dodgeProgress);
            unbalancedEffect.Sample(snapshot.State == CharacterState.Unbalanced || snapshot.State == CharacterState.KnockedDown,
                elapsed, snapshot.Facing, (int)snapshot.State);
        }

        private void OnDisable()
        {
            chargeEffect.Release();
            dashDust.Release();
            dodgeEffect.Release();
            unbalancedEffect.Release();
        }
    }
}
