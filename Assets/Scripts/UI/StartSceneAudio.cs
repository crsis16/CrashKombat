using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class StartSceneAudio : MonoBehaviour
{
    [Header("Button references")]
    [SerializeField] private Button startGameButton;
    [SerializeField] private Button enterTutorialButton;
    [SerializeField] private Button exitButton;
    [SerializeField] private Button exitTutorialButton;

    [Header("Button sounds")]
    [SerializeField] private AudioClip startGameClip;
    [SerializeField] private AudioClip enterTutorialClip;
    [Tooltip("Shared by the menu Exit button and the tutorial Back button.")]
    [SerializeField] private AudioClip exitClip;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    [Header("Background music / 背景音乐")]
    [Tooltip("场景开始运行时自动循环播放。")]
    [SerializeField, InspectorName("背景音乐 (BGM)")] private AudioClip backgroundMusicClip;
    [SerializeField, Range(0f, 1f)] private float backgroundMusicVolume = 0.5f;

    private AudioSource audioSource;
    private AudioSource backgroundMusicSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        audioSource.ignoreListenerPause = true;
    }

    private void OnEnable()
    {
        if (startGameButton) startGameButton.onClick.AddListener(PlayStartGame);
        if (enterTutorialButton) enterTutorialButton.onClick.AddListener(PlayEnterTutorial);
        if (exitButton) exitButton.onClick.AddListener(PlayExit);
        if (exitTutorialButton && exitTutorialButton != exitButton)
            exitTutorialButton.onClick.AddListener(PlayExit);
        PlayBackgroundMusic();
    }

    private void OnDisable()
    {
        if (startGameButton) startGameButton.onClick.RemoveListener(PlayStartGame);
        if (enterTutorialButton) enterTutorialButton.onClick.RemoveListener(PlayEnterTutorial);
        if (exitButton) exitButton.onClick.RemoveListener(PlayExit);
        if (exitTutorialButton && exitTutorialButton != exitButton)
            exitTutorialButton.onClick.RemoveListener(PlayExit);
        if (backgroundMusicSource) backgroundMusicSource.Stop();
    }

    public void PlayStartGame() => Play(startGameClip);
    public void PlayEnterTutorial() => Play(enterTutorialClip);
    public void PlayExit() => Play(exitClip);

    private void PlayBackgroundMusic()
    {
        if (!backgroundMusicClip) return;
        if (!backgroundMusicSource)
        {
            backgroundMusicSource = gameObject.AddComponent<AudioSource>();
            backgroundMusicSource.playOnAwake = false;
            backgroundMusicSource.loop = true;
            backgroundMusicSource.spatialBlend = 0f;
            backgroundMusicSource.ignoreListenerPause = true;
        }
        backgroundMusicSource.clip = backgroundMusicClip;
        backgroundMusicSource.volume = backgroundMusicVolume;
        backgroundMusicSource.Play();
    }

    private void Play(AudioClip clip)
    {
        // Unassigned sounds are optional; the menu continues to work without them.
        if (isActiveAndEnabled && clip && audioSource && audioSource.isActiveAndEnabled)
            audioSource.PlayOneShot(clip, volume);
    }
}
