using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class StartSceneController : MonoBehaviour
{
    [SerializeField] private GameObject startPanel1;
    [SerializeField] private GameObject startPanel2;
    [SerializeField] private GameObject buttons;
    [SerializeField] private Button startButton;
    [SerializeField] private Image imageOverlay;
    [SerializeField] private string matchScene = "MatchIntegration";
    [SerializeField, Min(0f)] private float flashInDuration = 0.08f;
    [SerializeField, Min(0f)] private float flashOutDuration = 0.15f;
    [SerializeField, Min(0f)] private float panel2Duration = 1.2f;
    [SerializeField, Min(0f)] private float fadeOutDuration = 0.6f;
    private bool transitioning;

    private void Awake()
    {
        startPanel1.SetActive(true);
        startPanel2.SetActive(false);
        buttons.SetActive(true);
        imageOverlay.gameObject.SetActive(true);
        imageOverlay.transform.SetAsLastSibling();
        imageOverlay.raycastTarget = false;
        SetBlack(0f);
        startButton.onClick.AddListener(StartGame);
    }

    public void StartGame()
    {
        if (transitioning) return;
        if (!Application.CanStreamedLevelBeLoaded(matchScene))
        {
            Debug.LogError("Add " + matchScene + " to the build scene list.", this);
            return;
        }
        transitioning = true;
        startButton.interactable = false;
        imageOverlay.raycastTarget = true;
        StartCoroutine(Transition());
    }

    private IEnumerator Transition()
    {
        yield return Fade(1f, flashInDuration);
        startPanel1.SetActive(false);
        startPanel2.SetActive(true);
        buttons.SetActive(false);
        yield return Fade(0f, flashOutDuration);
        yield return new WaitForSecondsRealtime(panel2Duration);
        yield return Fade(1f, fadeOutDuration);
        // Render the fully black frame before loading the match.
        yield return null;
        Time.timeScale = 1f;
        yield return SceneManager.LoadSceneAsync(matchScene);
    }

    private IEnumerator Fade(float target, float duration)
    {
        float from = imageOverlay.color.a;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            SetBlack(Mathf.Lerp(from, target, elapsed / duration));
            yield return null;
        }
        SetBlack(target);
    }

    private void SetBlack(float alpha) => imageOverlay.color = new Color(0f, 0f, 0f, alpha);

    private void OnDestroy()
    {
        if (startButton) startButton.onClick.RemoveListener(StartGame);
    }
}
