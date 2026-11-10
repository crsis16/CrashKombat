using System.Collections;
using System.Collections.Generic;
using CrashKombat.Characters;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace CrashKombat.Combat
{
    /// <summary>
    /// Audio, flash and camera feedback for character actions and combat events.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class CombatFeelFeedback : MonoBehaviour
    {
        [Header("Manual scene references")]
        [SerializeField] private CharacterWorld world;
        [Tooltip("Dedicated shake pivot. Parent it under a camera rig, and place the Camera beneath it.")]
        [SerializeField] private Transform shakeRoot;
        [SerializeField] private Image flashOverlay;

        [Header("Hit particles / 命中特效")]
        [Tooltip("普通推命中时播放的粒子。")]
        [SerializeField] private ParticleSystem hitParticles;
        [Tooltip("蓄力冲撞命中时播放的粒子；未指定时使用 Hit Particles。")]
        [SerializeField] private ParticleSystem chargedHitParticles;
        [Tooltip("玩家 1 被命中时的粒子位置。")]
        [SerializeField] private Transform player1HitAnchor;
        [Tooltip("玩家 2 被命中时的粒子位置。")]
        [SerializeField] private Transform player2HitAnchor;

        [Header("Audio sources (created automatically if unassigned)")]
        [SerializeField] private AudioSource audioSource;
        [Tooltip("Dedicated source for looping background music; separate from action sounds.")]
        [SerializeField] private AudioSource backgroundMusicSource;

        [Header("Audio clips / 音频入口")]
        [Tooltip("背景音乐：组件启用时开始循环，禁用时停止。")]
        [SerializeField, InspectorName("背景音乐 (Background Music)")] private AudioClip backgroundMusicClip;
        [Tooltip("普通推：开始普通推动作时播放一次，包括未命中。")]
        [FormerlySerializedAs("hitClip")]
        [SerializeField, InspectorName("普通推 (Normal Push)")] private AudioClip normalPushClip;
        [Tooltip("冲撞：蓄力释放、开始冲撞动作时播放一次，包括未命中。")]
        [FormerlySerializedAs("clashClip")]
        [SerializeField, InspectorName("冲撞 (Dash)")] private AudioClip dashClip;
        [Tooltip("蓄力：按住攻击键时播放，松开或被打断时停止；最多播放一遍，不循环。")]
        [SerializeField, InspectorName("蓄力 (Charge)")] private AudioClip chargeClip;
        [Tooltip("后撤：开始后撤动作时播放一次。")]
        [SerializeField, InspectorName("后撤 (Backstep)")] private AudioClip backstepClip;
        [Tooltip("击飞：触发击飞事件时播放一次。")]
        [SerializeField, InspectorName("击飞 (Knockdown)")] private AudioClip knockdownClip;
        [SerializeField, Range(0f, 1f)] private float backgroundMusicVolume = 0.5f;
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
        private sealed class ActionAudioBinding
        {
            public CharacterMachine machine;
            public AudioSource chargeSource;
            public System.Action<CharacterState, CharacterState> handler;
        }

        private readonly List<ActionAudioBinding> audioBindings = new List<ActionAudioBinding>();

        private void OnEnable()
        {
            ResetImpactParticles(hitParticles);
            ResetImpactParticles(chargedHitParticles);
            RefreshAudioBindings();
            StartBackgroundMusic();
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
            foreach (var binding in audioBindings) ReleaseAudioBinding(binding);
            audioBindings.Clear();
            if (subscribedWorld) subscribedWorld.CombatEvent -= OnCombatEvent;
            subscribedWorld = null;
            if (backgroundMusicSource) backgroundMusicSource.Stop();
            if (audioSource) audioSource.Stop();
            if (subscribedPose1) subscribedPose1.KnockdownLanded -= OnKnockdownLanded;
            if (subscribedPose2) subscribedPose2.KnockdownLanded -= OnKnockdownLanded;
            subscribedPose1 = subscribedPose2 = null;
            pendingLandingShake = pendingImpactShake = 0f;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            if (flashOverlay) flashOverlay.color = originalOverlayColor;
            if (shakeRoot && shakeRoutine != null) shakeRoot.localPosition = cameraBaseLocalPosition;
            shakeRoutine = flashRoutine = null;
            pendingPriority = 0;
        }

        // All actors have finished Awake before Start; rebinding also supports actor reinitialization.
        private void Start() => RefreshAudioBindings();

        private void Update() => RefreshAudioBindings();

        private void RefreshAudioBindings()
        {
            if (subscribedWorld != world)
            {
                if (subscribedWorld) subscribedWorld.CombatEvent -= OnCombatEvent;
                subscribedWorld = world;
                if (subscribedWorld) subscribedWorld.CombatEvent += OnCombatEvent;
            }

            var actors = world ? world.Actors : null;
            for (int i = audioBindings.Count - 1; i >= 0; i--)
            {
                bool found = false;
                if (actors != null)
                    foreach (var actor in actors)
                        if (actor && actor.Machine == audioBindings[i].machine) { found = true; break; }
                if (found) continue;
                ReleaseAudioBinding(audioBindings[i]);
                audioBindings.RemoveAt(i);
            }
            if (actors == null) return;
            foreach (var actor in actors)
            {
                if (!actor || actor.Machine == null) continue;
                bool bound = false;
                foreach (var existing in audioBindings)
                    if (existing.machine == actor.Machine) { bound = true; break; }
                if (bound) continue;
                var binding = new ActionAudioBinding { machine = actor.Machine };
                binding.handler = (previous, next) => OnActionStateChanged(binding, previous, next);
                audioBindings.Add(binding);
                binding.machine.StateChanged += binding.handler;
            }
        }

        private static bool IsChargingState(CharacterState state) =>
            state == CharacterState.AttackPending || state == CharacterState.Charging;

        private void OnActionStateChanged(ActionAudioBinding binding, CharacterState previous, CharacterState next)
        {
            if (IsChargingState(previous) && !IsChargingState(next) && binding.chargeSource)
                binding.chargeSource.Stop();
            if (!IsChargingState(previous) && IsChargingState(next) && chargeClip)
            {
                // Each player owns a source so releasing one key cannot silence the other player.
                if (!binding.chargeSource) binding.chargeSource = CreateAudioSource();
                binding.chargeSource.clip = chargeClip;
                binding.chargeSource.loop = false;
                binding.chargeSource.volume = audioVolume;
                binding.chargeSource.Play();
            }
            switch (next)
            {
                case CharacterState.Pushing: Play(normalPushClip); break;
                case CharacterState.Dashing: Play(dashClip); break;
                case CharacterState.Backstepping: Play(backstepClip); break;
            }
        }

        private void ReleaseAudioBinding(ActionAudioBinding binding)
        {
            binding.machine.StateChanged -= binding.handler;
            if (!binding.chargeSource) return;
            binding.chargeSource.Stop();
            if (Application.isPlaying) Destroy(binding.chargeSource);
            else DestroyImmediate(binding.chargeSource);
        }

        private AudioSource CreateAudioSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }

        private void StartBackgroundMusic()
        {
            if (!backgroundMusicClip) return;
            // Never let assigning the same source to both fields interrupt the music.
            if (!backgroundMusicSource || backgroundMusicSource == audioSource)
                backgroundMusicSource = CreateAudioSource();
            backgroundMusicSource.clip = backgroundMusicClip;
            backgroundMusicSource.loop = true;
            backgroundMusicSource.volume = backgroundMusicVolume;
            backgroundMusicSource.Play();
        }

        private void OnCombatEvent(BCombatEvent value)
        {
            int priority = value.type == BCombatEventType.Knockdown ? 4 :
                value.type == BCombatEventType.ClashEven || value.type == BCombatEventType.ClashOverpowered ? 3 :
                value.type == BCombatEventType.Hit || value.type == BCombatEventType.ProtectedContact ? 2 : 0;
            if (priority > pendingPriority) { pendingPriority = priority; pendingImpact = value; }
        }

        private void LateUpdate()
        {
            if (pendingPriority > 0) PresentImpact(pendingImpact);
            float strength = Mathf.Max(pendingImpactShake, pendingLandingShake);
            if (strength > 0f) TriggerShake(strength);
            pendingLandingShake = pendingImpactShake = 0f;
            pendingPriority = 0;
        }

        private void OnKnockdownLanded(int bounceIndex) => pendingLandingShake = Mathf.Max(pendingLandingShake,
            landingShakeStrength * Mathf.Pow(landingShakeDecay, bounceIndex));

        private void PresentImpact(BCombatEvent value)
        {
            switch (value.type)
            {
                case BCombatEventType.Hit:
                case BCombatEventType.ProtectedContact:
                    PlayHitParticles(value);
                    TriggerFlash();
                    QueueShake(value.isChargedAttack ? chargedPushShakeStrength : normalPushShakeStrength);
                    break;
                case BCombatEventType.ClashEven:
                case BCombatEventType.ClashOverpowered:
                    TriggerFlash();
                    QueueShake(1f);
                    break;
                case BCombatEventType.Knockdown:
                    Play(knockdownClip);
                    TriggerFlash();
                    QueueShake(knockdownHitShakeStrength);
                    break;
                case BCombatEventType.GrapplePush:
                    QueueShake(0.45f);
                    break;
            }
        }

        private void Play(AudioClip clip)
        {
            if (!clip) return;
            if (!audioSource || audioSource == backgroundMusicSource) audioSource = CreateAudioSource();
            audioSource.PlayOneShot(clip, audioVolume);
        }

        private void PlayHitParticles(BCombatEvent value)
        {
            var particles = value.isChargedAttack && chargedHitParticles ? chargedHitParticles : hitParticles;
            if (!particles) return;
            var anchor = value.targetId == 1 ? player1HitAnchor : value.targetId == 2 ? player2HitAnchor : null;
            if (anchor) particles.transform.position = anchor.position;
            ResetImpactParticles(particles);
            particles.Play(true);
        }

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
