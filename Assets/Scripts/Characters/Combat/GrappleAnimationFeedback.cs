using CrashKombat.Characters;
using UnityEngine;

namespace CrashKombat.Combat
{
    /// <summary>Shared grapple effect, sampled from both players' simulation state.</summary>
    [DisallowMultipleComponent]
    public sealed class GrappleAnimationFeedback : MonoBehaviour
    {
        [Header("Manual scene references")]
        [SerializeField] private CharacterActor player1;
        [SerializeField] private CharacterActor player2;
        [Tooltip("Animator on a dedicated child effect object. Keep this driver on its active parent.")]
        [SerializeField] private Animator animator;
        [Tooltip("Empty uses the default state. Otherwise use a full path, e.g. Base Layer.GrapplePressure.")]
        [SerializeField] private string stateName = "";

        [Header("Presentation")]
        [Tooltip("World-space offset from the midpoint between the players.")]
        [SerializeField] private Vector3 positionOffset;
        [SerializeField, Min(0f)] private float playbackSpeed = 1f;

        private bool initialized, attempted, playing, faulted;
        private bool originalRootMotion;
        private float originalSpeed, startElapsed, previousElapsed, clipLength;
        private int stateHash;
        private AnimatorCullingMode originalCulling;

        private void OnEnable() => Initialize();

        private void Initialize()
        {
            if (attempted || !animator) return;
            attempted = true;
            if (animator.transform == transform || !animator.transform.IsChildOf(transform) ||
                (player1 && player1.transform.IsChildOf(animator.transform)) ||
                (player2 && player2.transform.IsChildOf(animator.transform)))
            {
                Debug.LogWarning("GrappleAnimationFeedback: assign an Animator on a dedicated effect child, not on the driver or a player parent.", this);
                return;
            }
            originalSpeed = animator.speed;
            originalRootMotion = animator.applyRootMotion;
            originalCulling = animator.cullingMode;
            initialized = true;
            animator.speed = 0f;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Hide();
        }

        private void LateUpdate()
        {
            Initialize();
            if (!initialized || !animator || faulted) return;
            if (!player1 || !player2 || player1 == player2 ||
                !player1.isActiveAndEnabled || !player2.isActiveAndEnabled ||
                player1.Machine == null || player2.Machine == null ||
                player1.Machine.State != CharacterState.Grappling ||
                player2.Machine.State != CharacterState.Grappling)
            {
                Hide();
                return;
            }

            float elapsed = Mathf.Min(player1.Machine.StateElapsed, player2.Machine.StateElapsed);
            if (!playing || elapsed < previousElapsed)
            {
                animator.gameObject.SetActive(true);
                if (!animator.isActiveAndEnabled || !animator.runtimeAnimatorController || animator.layerCount == 0)
                {
                    Fail("enable the effect Animator and assign a controller with a default animation state.");
                    return;
                }
                animator.Rebind();
                animator.speed = 0f;
                animator.Update(0f);
                stateHash = string.IsNullOrWhiteSpace(stateName)
                    ? animator.GetCurrentAnimatorStateInfo(0).fullPathHash : Animator.StringToHash(stateName);
                if (!animator.HasState(0, stateHash))
                {
                    Fail("animation state not found: " + stateName);
                    return;
                }
                animator.Play(stateHash, 0, 0f);
                animator.Update(0f);
                var clips = animator.GetCurrentAnimatorClipInfo(0);
                clipLength = clips.Length > 0 && clips[0].clip
                    ? Mathf.Max(.001f, clips[0].clip.length)
                    : Mathf.Max(.001f, animator.GetCurrentAnimatorStateInfo(0).length);
                startElapsed = elapsed;
                playing = true;
            }

            previousElapsed = elapsed;
            float normalized = Mathf.Repeat((elapsed - startElapsed) * Mathf.Max(0f, playbackSpeed) / clipLength, 1f);
            animator.speed = 0f;
            animator.Play(stateHash, 0, normalized);
            animator.Update(0f);
            // Apply after sampling so animation keys cannot overwrite the shared effect position.
            animator.transform.position = (player1.transform.position + player2.transform.position) * .5f + positionOffset;
        }

        private void Fail(string message)
        {
            Debug.LogWarning("GrappleAnimationFeedback: " + message, this);
            Hide();
            faulted = true;
        }

        private void Hide()
        {
            playing = false;
            if (initialized && animator && animator.gameObject.activeSelf) animator.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            Hide();
            if (initialized && animator)
            {
                animator.speed = originalSpeed;
                animator.applyRootMotion = originalRootMotion;
                animator.cullingMode = originalCulling;
            }
            initialized = attempted = faulted = false;
        }
    }
}
