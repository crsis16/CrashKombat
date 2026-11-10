using System.Collections;
using UnityEngine;

public class StartScreenShake : MonoBehaviour
{
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private RectTransform artwork;
    [SerializeField, Min(0f)] private float duration = 0.25f;
    [SerializeField, Min(0f)] private float cameraAmplitude = 0.08f;
    [SerializeField, Min(0f)] private float uiAmplitude = 8f;
    private Vector3 cameraStart, artworkStart;
    private bool shaking;

    public void Play()
    {
        if (!shaking) StartCoroutine(Shake());
    }

    private IEnumerator Shake()
    {
        shaking = true;
        if (cameraTransform) cameraStart = cameraTransform.localPosition;
        if (artwork) artworkStart = artwork.localPosition;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            Vector3 offset = Random.insideUnitCircle * (1f - elapsed / duration);
            if (cameraTransform) cameraTransform.localPosition = cameraStart + offset * cameraAmplitude;
            if (artwork) artwork.localPosition = artworkStart + offset * uiAmplitude;
            yield return null;
        }
        Restore();
    }

    private void Restore()
    {
        if (!shaking) return;
        if (cameraTransform) cameraTransform.localPosition = cameraStart;
        if (artwork) artwork.localPosition = artworkStart;
        shaking = false;
    }

    private void OnDisable() { StopAllCoroutines(); Restore(); }
}
