using CrashKombat.Characters;
using TMPro;
using System;
using UnityEngine;

namespace CrashKombat.UI
{
    public sealed class BalanceBarUI : MonoBehaviour
    {
        [SerializeField] private CharacterWorld world;
        [SerializeField] private UnityEngine.UI.Image playerOneFill;
        [SerializeField] private UnityEngine.UI.Image playerTwoFill;
        [SerializeField] private Color playerOneColor = new Color(0.2f, 0.75f, 0.95f);
        [SerializeField] private Color playerTwoColor = new Color(1f, 0.58f, 0.25f);
        [SerializeField] private Color dangerColor = new Color(0.95f, 0.2f, 0.18f);
        [SerializeField, Min(1f)] private float dangerFlameFramesPerSecond = 10f;

        private TMP_Text playerOneValueText;
        private TMP_Text playerTwoValueText;

        private static Sprite[] playerOneDangerFrames;
        private static Sprite[] playerTwoDangerFrames;

        private void Awake()
        {
            playerOneValueText = FindValueText(playerOneFill);
            playerTwoValueText = FindValueText(playerTwoFill);
            if (playerOneValueText) playerOneValueText.text = "--/--";
            if (playerTwoValueText) playerTwoValueText.text = "--/--";
        }

        private void Start()
        {
            ConfigureFill(playerOneFill, false);
            ConfigureFill(playerTwoFill, true);
        }

        private void Update()
        {
            if (!world || world.Actors == null || world.Actors.Length < 2)
                return;

            UpdateFill(world.Actors[0], playerOneFill, playerOneColor, playerOneValueText);
            UpdateFill(world.Actors[1], playerTwoFill, playerTwoColor, playerTwoValueText);
        }

        private static TMP_Text FindValueText(UnityEngine.UI.Image fillImage)
        {
            if (!fillImage || !fillImage.transform.parent)
                return null;

            // The fill and bar are siblings in the existing condition UI prefab.
            foreach (TMP_Text text in fillImage.transform.parent.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.name == "ValueText" && text.transform.parent &&
                    text.transform.parent.name == "NumberBadge")
                    return text;
            }

            return null;
        }

        private static void ConfigureFill(UnityEngine.UI.Image fillImage, bool fillFromRight)
        {
            if (!fillImage)
                return;

            fillImage.type = UnityEngine.UI.Image.Type.Filled;
            fillImage.fillMethod = UnityEngine.UI.Image.FillMethod.Horizontal;
            fillImage.fillOrigin = fillFromRight
                ? (int)UnityEngine.UI.Image.OriginHorizontal.Right
                : (int)UnityEngine.UI.Image.OriginHorizontal.Left;
            fillImage.fillAmount = 0f;
        }

        private void UpdateFill(
            CharacterActor actor,
            UnityEngine.UI.Image fillImage,
            Color playerColor,
            TMP_Text valueText)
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
            UpdateDangerFlame(actor, fillImage, state.Balance);

            if (valueText)
            {
                int current = Mathf.RoundToInt(Mathf.Clamp(state.Balance, 0f, maxBalance));
                int maximum = Mathf.RoundToInt(maxBalance);
                valueText.SetText("{0}/{1}", current, maximum);
            }
        }

        private void UpdateDangerFlame(
            CharacterActor actor,
            UnityEngine.UI.Image fillImage,
            float balance)
        {
            Transform parent = fillImage.transform.parent;
            UnityEngine.UI.Image flame = parent
                ? parent.Find("DangerFlame")?.GetComponent<UnityEngine.UI.Image>()
                : null;
            if (!flame)
                return;

            if (balance <= world.DangerBalanceThreshold)
            {
                flame.enabled = false;
                return;
            }

            Sprite[] frames = actor.Machine.PlayerId == 1
                ? GetPlayerOneDangerFrames()
                : GetPlayerTwoDangerFrames();
            if (frames == null || frames.Length == 0)
                return;

            int frameIndex = Mathf.FloorToInt(Time.unscaledTime * dangerFlameFramesPerSecond)
                             % frames.Length;
            flame.enabled = true;
            flame.sprite = frames[frameIndex];
        }

        private static Sprite[] GetPlayerOneDangerFrames()
        {
            if (playerOneDangerFrames == null)
                playerOneDangerFrames = LoadDangerFrames("BalanceFlames/RedFlame");
            return playerOneDangerFrames;
        }

        private static Sprite[] GetPlayerTwoDangerFrames()
        {
            if (playerTwoDangerFrames == null)
                playerTwoDangerFrames = LoadDangerFrames("BalanceFlames/BlueFlame");
            return playerTwoDangerFrames;
        }

        private static Sprite[] LoadDangerFrames(string resourcePrefix)
        {
            var frames = new Sprite[4];
            for (int i = 0; i < frames.Length; i++)
            {
                frames[i] = Resources.Load<Sprite>(resourcePrefix + "_" + i);
                if (!frames[i])
                {
                    Debug.LogError("Could not load danger flame frame: " + resourcePrefix + "_" + i);
                    return Array.Empty<Sprite>();
                }
            }
            return frames;
        }
    }
}
