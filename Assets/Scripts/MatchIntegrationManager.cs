using System.Collections;
using CrashKombat.Characters;
using UnityEngine;

public class MatchIntegrationManager : MonoBehaviour
{
    public CharacterWorld characterWorld;
    public CharacterActor player1;
    public CharacterActor player2;
    public Transform leftBoundary;
    public Transform rightBoundary;

    public float roundDuration = 60f;

    private float timeRemaining;
    private int player1Wins;
    private int player2Wins;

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

        // 使用正式角色自身的身体碰撞范围。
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

    private bool IsOut(Bounds bodyBounds)
    {
        return bodyBounds.max.x < leftBoundary.position.x ||
               bodyBounds.min.x > rightBoundary.position.x;
    }

    private void FinishRound(string result, int winner)
    {
        roundFinished = true;
        SetPlayerControls(false);
        Debug.Log(result);

        if (winner == 1)
            player1Wins++;
        else if (winner == 2)
            player2Wins++;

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
        yield return new WaitForSeconds(2f);

        // 由组员的角色系统统一重置角色和战斗状态。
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
        GUI.Box(
            new Rect(20, 20, 200, 40),
            "Player 1  " + player1Wins + " : " + player2Wins + "  Player 2"
        );

        int displayedTime = Mathf.CeilToInt(timeRemaining);

        GUI.Box(
            new Rect((Screen.width - 100) / 2f, 20, 100, 40),
            "Time: " + displayedTime
        );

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
                RestartMatch();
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