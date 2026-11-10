using System.Collections;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class CountDownPanel : MonoBehaviour
{
    [SerializeField] private Animator number3;
    [SerializeField] private Animator number2;
    [SerializeField] private Animator number1;
    [SerializeField] private Animator fight;
    [Header("Countdown audio (starts with number 3)")]
    [SerializeField] private AudioClip countDownAudio;
    [SerializeField, Range(0f, 1f)] private float countDownVolume = 1f;
    private AudioSource audioSource;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }
        foreach (Animator animator in new[] { number3, number2, number1, fight })
            if (animator) animator.gameObject.SetActive(false);
    }

    public IEnumerator Play()
    {
        if (audioSource) audioSource.Stop();
        foreach (Animator animator in new[] { number3, number2, number1, fight })
        {
            if (!animator || !animator.runtimeAnimatorController)
            {
                Debug.LogError("Assign all four countdown Animators on CountDownPanel.", this);
                yield break;
            }

            animator.gameObject.SetActive(true);
            animator.Rebind();
            animator.Play(0, 0, 0f);
            if (animator == number3 && countDownAudio && audioSource)
            {
                audioSource.clip = countDownAudio;
                audioSource.volume = countDownVolume;
                audioSource.Play();
            }
            animator.Update(0f);
            while (animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
                yield return null;
            animator.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        if (audioSource) audioSource.Stop();
    }
}
