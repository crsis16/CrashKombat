using CrashKombat.Characters;
using UnityEngine;
using UnityEngine.UI;

namespace CrashKombat.UI
{
    public sealed class BalanceBarUI : MonoBehaviour
    {
        [SerializeField] private CharacterWorld world;
        [SerializeField] private Image playerOneFill;
        [SerializeField] private Image playerTwoFill;
        [SerializeField] private Color playerOneColor = new Color(0.2f, 0.75f, 0.95f);
        [SerializeField] private Color playerTwoColor = new Color(1f, 0.58f, 0.25f);
        [SerializeField] private Color dangerColor = new Color(0.95f, 0.2f, 0.18f);

        private void Start()
        {
            ConfigureFill(playerOneFill, false);
            ConfigureFill(playerTwoFill, true);
        }

        private void Update()
        {
            if (!world || world.Actors == null || world.Actors.Length < 2)
                return;

            UpdateFill(world.Actors[0], playerOneFill, playerOneColor);
            UpdateFill(world.Actors[1], playerTwoFill, playerTwoColor);
        }

        private static void ConfigureFill(Image fillImage, bool fillFromRight)
        {
            if (!fillImage)
                return;

            fillImage.type = Image.Type.Filled;
            fillImage.fillMethod = Image.FillMethod.Horizontal;
            fillImage.fillOrigin = fillFromRight
                ? (int)Image.OriginHorizontal.Right
                : (int)Image.OriginHorizontal.Left;
            fillImage.fillAmount = 0f;
        }

        private void UpdateFill(CharacterActor actor, Image fillImage, Color playerColor)
        {
            if (!actor || !fillImage || actor.Machine == null)
                return;

            var state = world.GetCombatState(actor.Machine.PlayerId);
            if (state == null)
                return;

            float maxBalance = Mathf.Max(0f, world.MaxBalance);
            float fillRatio = maxBalance > 0f ? Mathf.Clamp01(state.Balance / maxBalance) : 0f;
            fillImage.fillAmount = fillRatio;

            fillImage.color = state.IsDangerous ? dangerColor : playerColor;
        }
    }
}
