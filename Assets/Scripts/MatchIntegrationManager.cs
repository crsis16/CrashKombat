using System.Collections;
using CrashKombat.Characters;
using TMPro;
using UnityEngine;

public class MatchIntegrationManager : MonoBehaviour
{
    // 正式角色及角色管理器
    public CharacterWorld characterWorld;
    public CharacterActor player1;
    public CharacterActor player2;

    // 左右出界标记
    public Transform leftBoundary;
    public Transform rightBoundary;

    // 每局时间
    public float roundDuration = 60f;

    // 倒计时文字
    public TMP_Text timerText;

    private float timeRemaining;

    // 胜场
    private int player1Wins;
    private int player2Wins;

    // 对局状态
    private bool roundFinished;
    private bool matchFinished;
    private bool timeExpired;

    private void Start()
    {
        timeRemaining = roundDuration;

        if (characterWorld == null ||
            player1 == null ||
            player2 == null ||
            leftBoundary == null ||
            rightBoundary == null)
        {
            Debug.LogError("对局管理器缺少连接对象，请检查 Inspector。");
            enabled = false;
        }
    }

    private void Update()
    {
        if (roundFinished)
            return;

        // 使用正式角色的身体碰撞范围。
        if (player1.Motor == null || player2.Motor == null)
            return;

        bool player1Out = IsOut(player1.Motor.BodyBounds);
        bool player2Out = IsOut(player2.Motor.BodyBounds);

        if (player1Out && player2Out)
        {
            FinishRound("双方同时出界，本局重赛！", 0);
            return;
        }

        if (player1Out)
        {
            FinishRound("玩家 1 出界，玩家 2 获胜！", 2);
            return;
        }

        if (player2Out)
        {
            FinishRound("玩家 2 出界，玩家 1 获胜！", 1);
            return;
        }

        // 回合进行时递减时间。
        timeRemaining -= Time.deltaTime;

        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            timeExpired = true;
            roundFinished = true;

            SetPlayerControls(false);
            Debug.Log("时间到，等待接入平衡值判定。");
        }
    }

    private void LateUpdate()
    {
        // 将当前剩余秒数显示在倒计时框中。
        if (timerText != null)
        {
            timerText.text = Mathf.CeilToInt(timeRemaining).ToString();
        }
    }

    private bool IsOut(Bounds bodyBounds)
    {
        // 碰撞范围整个越过左右边界才算出界。
        return bodyBounds.max.x < leftBoundary.position.x ||
               bodyBounds.min.x > rightBoundary.position.x;
    }

    private void FinishRound(string result, int winner)
    {
        roundFinished = true;
        SetPlayerControls(false);
        Debug.Log(result);

        // winner 为 0 时代表重赛，双方不加分。
        if (winner == 1)
        {
            player1Wins++;
        }
        else if (winner == 2)
        {
            player2Wins++;
        }

        Debug.Log("当前比分：玩家 1 " + player1Wins +
                  " : " + player2Wins + " 玩家 2");

        if (player1Wins >= 2)
        {
            matchFinished = true;
            Debug.Log("整场比赛结束：玩家 1 获胜！");
            return;
        }

        if (player2Wins >= 2)
        {
            matchFinished = true;
            Debug.Log("整场比赛结束：玩家 2 获胜！");
            return;
        }

        StartCoroutine(ResetRound());
    }

    private IEnumerator ResetRound()
    {
        // 回合结束后等待两秒，再重置双方。
        yield return new WaitForSeconds(2f);

        // 由角色系统重置角色和战斗状态。
        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        timeExpired = false;
        roundFinished = false;

        SetPlayerControls(true);
        Debug.Log("新一局开始！");
    }

    private void SetPlayerControls(bool controlsEnabled)
    {
        player1.SetControlsEnabled(controlsEnabled);
        player2.SetControlsEnabled(controlsEnabled);
    }

    private void OnGUI()
    {
        // 临时比分显示；之后可以替换成正式 UI。
        GUI.Box(
            new Rect(20, 20, 200, 40),
            "Player 1  " + player1Wins + " : " + player2Wins + "  Player 2"
        );

        // 整场结束或时间到后显示临时按钮。
        if (matchFinished || timeExpired)
        {
            float width = 180f;
            float height = 50f;

            Rect buttonRect = new Rect(
                (Screen.width - width) / 2f,
                (Screen.height - height) / 2f,
                width,
                height
            );

            if (GUI.Button(buttonRect, "重新开始"))
            {
                RestartMatch();
            }
        }
    }

    private void RestartMatch()
    {
        player1Wins = 0;
        player2Wins = 0;

        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        matchFinished = false;
        timeExpired = false;
        roundFinished = false;

        SetPlayerControls(true);
        Debug.Log("整场比赛重新开始，比分 0 : 0");
    }
}