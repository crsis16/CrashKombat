using UnityEngine;

namespace CrashKombat.UI
{
    [DisallowMultipleComponent]
    public sealed class RoundWinIndicators : MonoBehaviour
    {
        [SerializeField] private MatchIntegrationManager matchManager;
        [SerializeField] private UnityEngine.UI.Image[] playerOneBalls = new UnityEngine.UI.Image[2];
        [SerializeField] private UnityEngine.UI.Image[] playerTwoBalls = new UnityEngine.UI.Image[2];
        [Tooltip("Optional replacement for the circular placeholder sprite.")]
        [SerializeField] private Sprite ballSprite;
        [SerializeField] private Sprite emptyBallSprite;
        [SerializeField] private Sprite filledBallSprite;
        [SerializeField] private Color unlitColor = new Color(0.20f, 0.14f, 0.16f, 1f);
        [SerializeField] private Color playerOneLitColor = new Color(1f, 0.23f, 0.18f, 1f);
        [SerializeField] private Color playerTwoLitColor = new Color(0.08f, 0.75f, 1f, 1f);

        private int displayedPlayerOneWins = -1;
        private int displayedPlayerTwoWins = -1;

        private void OnEnable()
        {
            Refresh();
        }

        private void LateUpdate()
        {
            if (!matchManager) return;
            if (displayedPlayerOneWins != matchManager.Player1Wins ||
                displayedPlayerTwoWins != matchManager.Player2Wins)
                Refresh();
        }

        public void Refresh()
        {
            displayedPlayerOneWins = matchManager ? matchManager.Player1Wins : 0;
            displayedPlayerTwoWins = matchManager ? matchManager.Player2Wins : 0;
            RefreshGroup(playerOneBalls, displayedPlayerOneWins, playerOneLitColor);
            RefreshGroup(playerTwoBalls, displayedPlayerTwoWins, playerTwoLitColor);
        }

        private void RefreshGroup(UnityEngine.UI.Image[] balls, int wins, Color litColor)
        {
            if (balls == null) return;
            for (int i = 0; i < balls.Length; i++)
            {
                UnityEngine.UI.Image ball = balls[i];
                if (!ball) continue;
                bool lit = i < Mathf.Clamp(wins, 0, 2);
                if (emptyBallSprite && filledBallSprite)
                {
                    ball.sprite = lit ? filledBallSprite : emptyBallSprite;
                    ball.color = Color.white;
                }
                else
                {
                    if (ballSprite) ball.sprite = ballSprite;
                    ball.color = lit ? litColor : unlitColor;
                }
                ball.raycastTarget = false;
            }
        }
    }
}
