using System.Collections;
using System;
using CrashKombat.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace CrashKombat.Combat
{
    /// <summary>
    /// Optional presentation bridge for combat events. Every scene reference is assigned in the Inspector.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class CombatFeelFeedback : MonoBehaviour
    {
        [Header("Manual scene references")]
        [SerializeField] private CharacterWorld world;
        [Tooltip("Dedicated shake pivot. Parent it under a camera rig, and place the Camera beneath it.")]
        [SerializeField] private Transform shakeRoot;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private Image flashOverlay;
        [SerializeField] private Transform particleAnchor;
        [SerializeField] private PlayerAnchor[] playerAnchors;
        [Tooltip("Particles for a normal push hit.")]
        [SerializeField] private ParticleSystem hitParticles;
        [Tooltip("Particles for a charged dash hit. Uses Hit Particles if unassigned.")]
        [SerializeField] private ParticleSystem chargedHitParticles;
        [SerializeField] private ParticleSystem clashParticles;
        [SerializeField] private ParticleSystem knockdownParticles;
        [SerializeField] private ParticleSystem grappleParticles;

        [Header("Hit effect positions (manual references)")]
        [Tooltip("Position used when player 1 is hit. Assign a child Transform on player 1.")]
        [SerializeField] private Transform player1HitAnchor;
        [Tooltip("Position used when player 2 is hit. Assign a child Transform on player 2.")]
        [SerializeField] private Transform player2HitAnchor;

        [Header("Audio")]
        [SerializeField] private AudioClip hitClip;
        [SerializeField] private AudioClip clashClip;
        [SerializeField] private AudioClip knockdownClip;
        [SerializeField] private AudioClip grappleClip;
        [SerializeField] private AudioClip grapplePressClip;
        [SerializeField] private AudioClip whiffClip;
        [SerializeField, Range(0f, 1f)] private float audioVolume = 1f;

        [Header("Flash and camera")]
        [SerializeField] private Color flashColor = new Color(1f, 1f, 1f, 0.18f);
        [SerializeField, Min(0f)] private float flashDuration = 0.05f;
        [SerializeField, Min(0f)] private float shakeDuration = 0.07f;
        [SerializeField, Min(0f)] private float shakeDistance = 0.06f;
        [SerializeField, Min(0f)] private float normalPushShakeStrength = 0.35f;
        [SerializeField, Min(0f)] private float chargedPushShakeStrength = 0.9f;

        [Header("Big Launch landing (manual pose references)")]
        [SerializeField] private CharacterPoseView player1PoseView;
        [SerializeField] private CharacterPoseView player2PoseView;
        [SerializeField, Min(0f)] private float knockdownHitShakeStrength = .45f;
        [SerializeField, Min(0f)] private float landingShakeStrength = 1.25f;
        [SerializeField, Range(0f, 1f)] private float landingShakeDecay = .4f;
        private CharacterPoseView subscribedPose1, subscribedPose2;
        private float pendingLandingShake;
        private float pendingImpactShake;

        private Coroutine flashRoutine;
        private Coroutine shakeRoutine;
        private Vector3 cameraBaseLocalPosition;
        private Color originalOverlayColor;
        private CharacterWorld subscribedWorld;
        private BCombatEvent pendingImpact;
        private int pendingPriority;
        private bool pendingPress, pendingWhiff;

        [Serializable]
        private struct PlayerAnchor
        {
            public int playerId;
            public Transform anchor;
        }

        private void OnEnable()
        {
            ResetImpactParticles(hitParticles);
            ResetImpactParticles(chargedHitParticles);
            ResetImpactParticles(clashParticles);
            ResetImpactParticles(knockdownParticles);
            ResetImpactParticles(grappleParticles);
            subscribedWorld = world;
            if (subscribedWorld) subscribedWorld.CombatEvent += OnCombatEvent;
            subscribedPose1 = player1PoseView;
            subscribedPose2 = player2PoseView != player1PoseView ? player2PoseView : null;
            if (subscribedPose1) subscribedPose1.KnockdownLanded += OnKnockdownLanded;
            if (subscribedPose2) subscribedPose2.KnockdownLanded += OnKnockdownLanded;
            if (flashOverlay) originalOverlayColor = flashOverlay.color;
        }

        private void OnDisable()
        {
            ResetImpactParticles(hitParticles);
            ResetImpactParticles(chargedHitParticles);
            ResetImpactParticles(clashParticles);
            ResetImpactParticles(knockdownParticles);
            ResetImpactParticles(grappleParticles);
            if (subscribedWorld) subscribedWorld.CombatEvent -= OnCombatEvent;
            subscribedWorld = null;
            if (subscribedPose1) subscribedPose1.KnockdownLanded -= OnKnockdownLanded;
            if (subscribedPose2) subscribedPose2.KnockdownLanded -= OnKnockdownLanded;
            subscribedPose1 = subscribedPose2 = null;
            pendingLandingShake = pendingImpactShake = 0f;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            if (flashOverlay) flashOverlay.color = originalOverlayColor;
            if (shakeRoot && shakeRoutine != null) shakeRoot.localPosition = cameraBaseLocalPosition;
            shakeRoutine = flashRoutine = null;
            pendingPriority = 0; pendingPress = pendingWhiff = false;
        }

        private void OnCombatEvent(BCombatEvent value)
        {
            if (value.type == BCombatEventType.GrapplePress) pendingPress = true;
            if (value.type == BCombatEventType.Whiff) pendingWhiff = true;
            int priority = value.type == BCombatEventType.Knockdown ? 4 :
                value.type == BCombatEventType.ClashEven || value.type == BCombatEventType.ClashOverpowered ? 3 :
                value.type == BCombatEventType.Hit || value.type == BCombatEventType.ProtectedContact ? 2 : 0;
            if (priority > pendingPriority) { pendingPriority = priority; pendingImpact = value; }
        }

        private void LateUpdate()
        {
            if (pendingPriority > 0) PresentImpact(pendingImpact);
            else if (pendingWhiff) Play(whiffClip, null);
            if (pendingPress) Play(grapplePressClip, null);
            float strength = Mathf.Max(pendingImpactShake, pendingLandingShake);
            if (strength > 0f) TriggerShake(strength);
            pendingLandingShake = pendingImpactShake = 0f;
            pendingPriority = 0; pendingPress = pendingWhiff = false;
        }

        private void OnKnockdownLanded(int bounceIndex) => pendingLandingShake = Mathf.Max(pendingLandingShake,
            landingShakeStrength * Mathf.Pow(landingShakeDecay, bounceIndex));

        private void PresentImpact(BCombatEvent value)
        {
            Transform anchor = particleAnchor;
            if (playerAnchors != null)
                foreach (var player in playerAnchors)
                    if (player.playerId == value.targetId && player.anchor) { anchor = player.anchor; break; }
            if (value.type == BCombatEventType.Hit || value.type == BCombatEventType.ProtectedContact)
            {
                Transform hitAnchor = value.targetId == 1 ? player1HitAnchor :
                    value.targetId == 2 ? player2HitAnchor : null;
                if (hitAnchor) anchor = hitAnchor;
            }
            ParticleSystem particles = value.type == BCombatEventType.Knockdown ? knockdownParticles :
                value.type == BCombatEventType.ClashEven || value.type == BCombatEventType.ClashOverpowered ? clashParticles :
                value.type == BCombatEventType.GrapplePush ? grappleParticles :
                value.isChargedAttack && chargedHitParticles ? chargedHitParticles : hitParticles;
            if (particles && anchor) particles.transform.position = anchor.position;
            switch (value.type)
            {
                case BCombatEventType.Hit:
                case BCombatEventType.ProtectedContact:
                    Play(hitClip, particles);
                    TriggerFlash();
                    QueueShake(value.isChargedAttack ? chargedPushShakeStrength : normalPushShakeStrength);
                    break;
                case BCombatEventType.ClashEven:
                case BCombatEventType.ClashOverpowered:
                    Play(clashClip, clashParticles);
                    TriggerFlash();
                    QueueShake(1f);
                    break;
                case BCombatEventType.Knockdown:
                    Play(knockdownClip, knockdownParticles);
                    TriggerFlash();
                    QueueShake(knockdownHitShakeStrength);
                    break;
                case BCombatEventType.GrapplePush:
                    Play(grappleClip, grappleParticles);
                    QueueShake(0.45f);
                    break;
            }
        }

        private void Play(AudioClip clip, ParticleSystem particles)
        {
            if (audioSource && clip) audioSource.PlayOneShot(clip, audioVolume);
            if (particles)
            {
                ResetImpactParticles(particles);
                particles.Play(true);
            }
        }

        // Impact systems are event-driven bursts. Never inherit an old emission cycle.
        private static void ResetImpactParticles(ParticleSystem particles)
        {
            if (!particles) return;
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
        }

        private void TriggerFlash()
        {
            if (!flashOverlay || flashDuration <= 0f) return;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(Flash());
        }

        private IEnumerator Flash()
        {
            float elapsed = 0f;
            while (elapsed < flashDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float alpha = 1f - Mathf.Clamp01(elapsed / flashDuration);
                flashOverlay.color = new Color(flashColor.r, flashColor.g, flashColor.b, flashColor.a * alpha);
                yield return null;
            }
            flashOverlay.color = originalOverlayColor;
            flashRoutine = null;
        }

        private void QueueShake(float strength) => pendingImpactShake = Mathf.Max(pendingImpactShake, strength);

        private void TriggerShake(float strength)
        {
            if (!shakeRoot || shakeDuration <= 0f || shakeDistance <= 0f) return;
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            else cameraBaseLocalPosition = shakeRoot.localPosition;
            shakeRoutine = StartCoroutine(Shake(Mathf.Max(0f, strength)));
        }

        private IEnumerator Shake(float strength)
        {
            float elapsed = 0f;
            while (elapsed < shakeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float fade = 1f - Mathf.Clamp01(elapsed / shakeDuration);
                Vector2 offset = UnityEngine.Random.insideUnitCircle * (shakeDistance * strength * fade);
                if (!shakeRoot) yield break;
                shakeRoot.localPosition = cameraBaseLocalPosition + new Vector3(offset.x, offset.y, 0f);
                yield return null;
            }
            if (shakeRoot) shakeRoot.localPosition = cameraBaseLocalPosition;
            shakeRoutine = null;
        }
    }
}
