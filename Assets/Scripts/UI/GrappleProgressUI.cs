using CrashKombat.Characters;
using UnityEngine;
using UnityEngine.UI;

public class GrappleProgressUI : MonoBehaviour
{
    [SerializeField] private CharacterWorld world;
    [SerializeField] private Camera worldCamera;
    [SerializeField] private PlayerBar[] players;

    [System.Serializable]
    private class PlayerBar
    {
        public CharacterActor player;
        public RectTransform root;
        public Image fill;
        public Vector3 headOffset = new Vector3(0f, 2.5f, 0f);
    }

    private Canvas canvas;

    private void Awake()
    {
        canvas = GetComponentInParent<Canvas>();
        if (!worldCamera) worldCamera = Camera.main;
        Hide();
    }

    private void LateUpdate()
    {
        if (!world || !canvas || !worldCamera || players == null) { Hide(); return; }
        foreach (var bar in players)
        {
            if (!bar.root || !bar.fill) continue;
            var player = bar.player;
            var progress = player && player.Machine != null
                ? world.GetGrappleProgress(player.Machine.PlayerId) : default;
            bool visible = player && player.isActiveAndEnabled && progress.Active
                && player.Machine.State == CharacterState.Grappling;
            bar.fill.fillAmount = visible
                ? Mathf.Clamp01((float)progress.Presses / world.GrapplePressesToLaunch) : 0f;
            if (visible)
            {
                Vector3 screen = worldCamera.WorldToScreenPoint(player.transform.position + bar.headOffset);
                Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector3 position = default;
                visible = screen.z > 0f && RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    (RectTransform)bar.root.parent, screen, uiCamera, out position);
                if (visible) bar.root.position = position;
            }
            bar.root.gameObject.SetActive(visible);
        }
    }

    private void Hide()
    {
        if (players == null) return;
        foreach (var bar in players)
        {
            if (bar.fill) bar.fill.fillAmount = 0f;
            if (bar.root) bar.root.gameObject.SetActive(false);
        }
    }

    private void OnDisable() => Hide();
}
