using System.Collections;
using UnityEngine.Serialization;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class StartSceneController : MonoBehaviour
{
    [FormerlySerializedAs("startPanel1")]
    [SerializeField] private GameObject startPanel;
    [SerializeField] private GameObject buttons;
    [SerializeField] private Button startButton;
    [SerializeField] private GameObject tutorialPanel;
    [SerializeField] private Button tutorialButton;
    [SerializeField] private Button quitTutorialButton;
    [SerializeField] private Image imageOverlay;
    [Header("Start sequence")]
    [SerializeField] private StartScreenShake cameraShake;
    [SerializeField] private Animator p1Image;
    [SerializeField] private Animator p2Image;
    [SerializeField] private Animator titleImage;
    [SerializeField] private GameObject crashImage;
    [SerializeField, Min(0f)] private float flashDuration = 0.2f;
    [SerializeField, Min(0f)] private float crashHoldDuration = 0.6f;
    [SerializeField] private string matchScene = "MatchIntegration";
    private bool transitioning;

    private void Awake()
    {
        ResolveSequenceReferences();
        startPanel.SetActive(true);
        if (tutorialPanel) tutorialPanel.SetActive(false);
        buttons.SetActive(true);
        if (imageOverlay)
        {
            imageOverlay.gameObject.SetActive(true);
            imageOverlay.transform.SetAsLastSibling();
            imageOverlay.raycastTarget = false;
            imageOverlay.color = new Color(0f, 0f, 0f, 0f);
        }
        if (crashImage) crashImage.SetActive(false);
        Prepare(p1Image);
        Prepare(p2Image);
        Prepare(titleImage);
        startButton.onClick.AddListener(StartGame);
        if (tutorialButton) tutorialButton.onClick.AddListener(OpenTutorial);
        if (quitTutorialButton) quitTutorialButton.onClick.AddListener(CloseTutorial);
    }

    public void OpenTutorial()
    {
        if (transitioning || !tutorialPanel) return;
        buttons.SetActive(false);
        tutorialPanel.SetActive(true);
        if (quitTutorialButton) quitTutorialButton.Select();
    }

    public void CloseTutorial()
    {
        if (transitioning || !tutorialPanel) return;
        tutorialPanel.SetActive(false);
        startPanel.SetActive(true);
        buttons.SetActive(true);
        if (tutorialButton) tutorialButton.Select();
    }

    public void StartGame()
    {
        if (transitioning) return;
        if (!Application.CanStreamedLevelBeLoaded(matchScene))
        {
            Debug.LogError("Add " + matchScene + " to the build scene list.", this);
            return;
        }
        ResolveSequenceReferences();
        if (!crashImage || !imageOverlay)
        {
            Debug.LogError("Start sequence is missing CrashImage or ImageOverlay.", this);
            return;
        }
        bool valid = ValidateAnimator(p1Image, "P1Dash");
        valid &= ValidateAnimator(p2Image, "P2Dash");
        valid &= ValidateAnimator(titleImage, "TitleShift");
        if (!valid) return;
        transitioning = true;
        startButton.interactable = false;
        buttons.SetActive(false);
        StartCoroutine(PlayStartSequence());
    }
    private void ResolveSequenceReferences()
    {
        // Resolve unassigned references once from this menu, including inactive artwork.
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (!p1Image && child.name == "P1Image") p1Image = child.GetComponent<Animator>();
            if (!p2Image && child.name == "P2Image") p2Image = child.GetComponent<Animator>();
            if (!titleImage && child.name == "TitleImage") titleImage = child.GetComponent<Animator>();
            if (!crashImage && child.name == "CrashImage") crashImage = child.gameObject;
        }
    }

    private bool ValidateAnimator(Animator animator, string state)
    {
        if (!animator || !animator.runtimeAnimatorController)
        {
            Debug.LogError("Start sequence: assign an Animator and controller for " + state, this);
            return false;
        }
        // Prepare disables the Animator to prevent autoplay. Initialize it before HasState.
        animator.gameObject.SetActive(true);
        animator.enabled = true;
        animator.Rebind();
        bool valid = animator.HasState(0, Animator.StringToHash("Base Layer." + state));
        animator.enabled = false;
        if (!valid) Debug.LogError(animator.name + " controller is missing Base Layer." + state, animator);
        return valid;
    }
    private static void Prepare(Animator animator)
    {
        if (!animator) return;
        animator.gameObject.SetActive(true);
        animator.enabled = false;
    }

    private static void Play(Animator animator, string state)
    {
        animator.enabled = true;
        animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        animator.Rebind();
        animator.Play(state, 0, 0f);
        animator.Update(0f);
    }

    private IEnumerator PlayStartSequence()
    {
        Play(p1Image, "P1Dash");
        Play(p2Image, "P2Dash");
        Play(titleImage, "TitleShift");
        while (p1Image.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f ||
               p2Image.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f ||
               titleImage.GetCurrentAnimatorStateInfo(0).normalizedTime < 1f)
            yield return null;

        imageOverlay.raycastTarget = true;
        imageOverlay.color = Color.white;
        if (cameraShake) cameraShake.Play();
        // Switch artwork while it is fully covered by the flash.
        p1Image.gameObject.SetActive(false);
        p2Image.gameObject.SetActive(false);
        crashImage.SetActive(true);
        yield return null;
        for (float elapsed = 0f; elapsed < flashDuration; elapsed += Time.unscaledDeltaTime)
        {
            imageOverlay.color = new Color(1f, 1f, 1f, 1f - elapsed / flashDuration);
            yield return null;
        }
        imageOverlay.color = Color.clear;
        yield return new WaitForSecondsRealtime(crashHoldDuration);
        Time.timeScale = 1f;
        yield return SceneManager.LoadSceneAsync(matchScene);
    }
    private void OnDestroy()
    {
        if (startButton) startButton.onClick.RemoveListener(StartGame);
        if (tutorialButton) tutorialButton.onClick.RemoveListener(OpenTutorial);
        if (quitTutorialButton) quitTutorialButton.onClick.RemoveListener(CloseTutorial);
    }
}
