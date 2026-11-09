using System.Collections;
using UnityEngine;

public class CountDownPanel : MonoBehaviour
{
    [SerializeField] private Animator number3;
    [SerializeField] private Animator number2;
    [SerializeField] private Animator number1;
    [SerializeField] private Animator fight;

    private void Awake()
    {
        foreach (Animator animator in new[] { number3, number2, number1, fight })
            if (animator) animator.gameObject.SetActive(false);
    }

    public IEnumerator Play()
    {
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
            animator.Update(0f);
            while (animator.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
                yield return null;
            animator.gameObject.SetActive(false);
        }
    }
}
