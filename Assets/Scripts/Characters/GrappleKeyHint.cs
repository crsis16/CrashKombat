using UnityEngine;

namespace CrashKombat.Characters
{
    public sealed class GrappleKeyHint : MonoBehaviour
    {
        [SerializeField] private CharacterActor player;
        [SerializeField] private Animator[] hints;
        private bool showing;

        private void Awake()
        {
            if (!player) player = GetComponentInParent<CharacterActor>();
            if (hints == null || hints.Length == 0)
                hints = GetComponentsInChildren<Animator>(true);
            SetVisible(false);
        }

        private void LateUpdate()
        {
            bool grappling = player && player.isActiveAndEnabled && player.Machine != null
                && player.Machine.State == CharacterState.Grappling;
            if (grappling != showing) SetVisible(grappling);
        }

        private void SetVisible(bool visible)
        {
            showing = visible;
            if (hints == null) return;
            foreach (Animator hint in hints)
            {
                if (!hint || hint.transform == transform) continue;
                hint.gameObject.SetActive(visible);
                if (!visible) continue;
                hint.Rebind();
                hint.Play(0, 0, 0f);
                hint.Update(0f);
            }
        }

        private void OnDisable() => SetVisible(false);
    }
}
