using System.Collections;
using UnityEngine;

public class ArenaBoundaryTest : MonoBehaviour
{
    // 两个测试角色的碰撞组件
    public Collider2D playerCollider;
    public Collider2D player2Collider;

    // 左右边界
    public Transform leftBoundary;
    public Transform rightBoundary;

    // 双方出生点
    public Transform player1Spawn;
    public Transform player2Spawn;

    // 每局时间，单位：秒
    public float roundDuration = 60f;

    private float timeRemaining;

    // 当前回合和整场比赛的状态
    private bool roundFinished = false;
    private bool matchFinished = false;
    private bool timeExpired = false;

    // 双方胜场
    private int player1Wins = 0;
    private int player2Wins = 0;

    private void Start()
    {
        timeRemaining = roundDuration;
    }

    private void Update()
    {
        // 回合结束或必要对象尚未连接时，暂停检测和计时。
        if (roundFinished ||
            playerCollider == null ||
            player2Collider == null ||
            leftBoundary == null ||
            rightBoundary == null ||
            player1Spawn == null ||
            player2Spawn == null)
        {
            return;
        }

        // 先检测出界。
        bool player1Out = IsOutOfBounds(playerCollider);
        bool player2Out = IsOutOfBounds(player2Collider);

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

        // 比赛进行时倒计时。
        timeRemaining -= Time.deltaTime;

        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            roundFinished = true;
            timeExpired = true;

            Debug.Log("时间到！暂时等待接入平衡值判定。");
        }
    }

    private bool IsOutOfBounds(Collider2D player)
    {
        // 整个碰撞范围越过边界，才算出界。
        bool exitedLeft = player.bounds.max.x < leftBoundary.position.x;
        bool exitedRight = player.bounds.min.x > rightBoundary.position.x;

        return exitedLeft || exitedRight;
    }

    private void FinishRound(string result, int winner)
    {
        roundFinished = true;
        Debug.Log(result);

        // winner 为 0 表示重赛，双方不加分。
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
        // 暂时等待两秒，再开始下一局或重赛。
        yield return new WaitForSeconds(2f);

        ResetPlayer(playerCollider, player1Spawn);
        ResetPlayer(player2Collider, player2Spawn);

        Physics2D.SyncTransforms();

        // 每一局重新开始计时。
        timeRemaining = roundDuration;
        timeExpired = false;
        roundFinished = false;

        Debug.Log("新一局开始！");
    }

    private void ResetPlayer(Collider2D player, Transform spawn)
    {
        Rigidbody2D body = player.attachedRigidbody;

        if (body != null)
        {
            body.velocity = Vector2.zero;
            body.angularVelocity = 0f;
            body.position = spawn.position;
            body.rotation = 0f;
        }
        else
        {
            player.transform.position = spawn.position;
        }
    }

    private void OnGUI()
    {
        // 临时显示比分。
        GUI.Box(
            new Rect(20, 20, 200, 40),
            "Player 1  " + player1Wins + " : " + player2Wins + "  Player 2"
        );

        // 向上取整，倒计时初始显示 60。
        int displayedTime = Mathf.CeilToInt(timeRemaining);
        GUI.Box(
            new Rect((Screen.width - 100) / 2f, 20, 100, 40),
            "Time: " + displayedTime
        );

        // 整场结束或时间到时显示临时按钮。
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
        // 临时重开整场比赛，比分归零。
        player1Wins = 0;
        player2Wins = 0;

        ResetPlayer(playerCollider, player1Spawn);
        ResetPlayer(player2Collider, player2Spawn);

        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        timeExpired = false;
        matchFinished = false;
        roundFinished = false;

        Debug.Log("整场比赛重新开始，比分 0 : 0");
    }
}