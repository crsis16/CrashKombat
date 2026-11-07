using System.Collections;
using CrashKombat.Characters;
using CrashKombat.Combat;
using TMPro;
using UnityEngine;

public class MatchIntegrationManager : MonoBehaviour
{
    // 角色系统和双方角色
    public CharacterWorld characterWorld;
    public CharacterActor player1;
    public CharacterActor player2;

    // 左右判定边界
    public Transform leftBoundary;
    public Transform rightBoundary;

    // 每局常规时间
    public float roundDuration = 60f;

    // 倒计时文字
    public TMP_Text timerText;

    // 加时缩圈速度：每侧每秒移动的距离
    public float overtimeShrinkSpeed = 0.5f;

    private float timeRemaining;

    // 保存每局开始前的边界位置
    private Vector3 originalLeftBoundaryPosition;
    private Vector3 originalRightBoundaryPosition;
    private float arenaCenterX;

    // 双方获胜局数
    private int player1Wins;
    private int player2Wins;

    public int Player1Wins => player1Wins;
    public int Player2Wins => player2Wins;
    [SerializeField] private bool showDebugScore = true;

    // 对局状态
    private bool roundFinished;
    private bool matchFinished;
    private bool timeExpired;
    private bool isOvertime;

    private void Start()
    {
        if (characterWorld == null ||
            player1 == null ||
            player2 == null ||
            leftBoundary == null ||
            rightBoundary == null)
        {
            Debug.LogError(
                "对局管理器缺少引用，请检查 Inspector。"
            );

            enabled = false;
            return;
        }

        // 记录原始边界位置，用于每局结束后恢复
        originalLeftBoundaryPosition = leftBoundary.position;
        originalRightBoundaryPosition = rightBoundary.position;

        arenaCenterX = (
            originalLeftBoundaryPosition.x +
            originalRightBoundaryPosition.x
        ) / 2f;

        if (originalLeftBoundaryPosition.x >=
            originalRightBoundaryPosition.x)
        {
            Debug.LogError(
                "边界位置有误：左边界必须在右边界的左侧。"
            );

            enabled = false;
            return;
        }

        timeRemaining = roundDuration;
    }

    private void Update()
    {
        if (roundFinished)
        {
            return;
        }

        // 等待正式角色初始化
        if (player1.Motor == null ||
            player2.Motor == null ||
            player1.Machine == null ||
            player2.Machine == null)
        {
            return;
        }

        // 加时阶段向场地中心收缩边界
        if (isOvertime)
        {
            ShrinkBoundaries();
        }

        // 判断双方是否整个身体越过边界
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

        // 加时阶段不再进行常规倒计时
        if (isOvertime)
        {
            return;
        }

        timeRemaining -= Time.deltaTime;

        if (timeRemaining <= 0f)
        {
            timeRemaining = 0f;
            JudgeTimeUp();
        }
    }

    private void LateUpdate()
    {
        if (timerText == null)
        {
            return;
        }

        if (isOvertime)
        {
            timerText.text = "OT";
        }
        else
        {
            timerText.text =
                Mathf.CeilToInt(timeRemaining).ToString();
        }
    }

    // 让左右边界向初始场地中心移动
    private void ShrinkBoundaries()
    {
        float distance = Mathf.Max(0f, overtimeShrinkSpeed)
                         * Time.deltaTime;

        Vector3 leftPosition = leftBoundary.position;
        Vector3 rightPosition = rightBoundary.position;

        leftPosition.x = Mathf.MoveTowards(
            leftPosition.x,
            arenaCenterX,
            distance
        );

        rightPosition.x = Mathf.MoveTowards(
            rightPosition.x,
            arenaCenterX,
            distance
        );

        leftBoundary.position = leftPosition;
        rightBoundary.position = rightPosition;
    }

    // 将边界恢复到本场比赛开始时的位置
    private void ResetBoundaries()
    {
        leftBoundary.position = originalLeftBoundaryPosition;
        rightBoundary.position = originalRightBoundaryPosition;
    }

    // 常规时间结束时比较双方失衡值
    private void JudgeTimeUp()
    {
        int player1Id = player1.Machine.PlayerId;
        int player2Id = player2.Machine.PlayerId;

        BCombatantState player1State =
            characterWorld.GetCombatState(player1Id);

        BCombatantState player2State =
            characterWorld.GetCombatState(player2Id);

        if (player1State == null || player2State == null)
        {
            timeExpired = true;
            roundFinished = true;
            SetPlayerControls(false);

            Debug.LogError(
                "时间到，但无法读取双方战斗状态。"
                + "请检查 CharacterWorld 的角色配置。"
            );

            return;
        }

        float player1Balance = player1State.Balance;
        float player2Balance = player2State.Balance;

        Debug.Log(
            "时间到！玩家 1 失衡值："
            + player1Balance.ToString("F2")
            + "；玩家 2 失衡值："
            + player2Balance.ToString("F2")
        );

        // 失衡值相等：进入加时
        if (Mathf.Approximately(
            player1Balance,
            player2Balance
        ))
        {
            isOvertime = true;

            Debug.Log("双方失衡值相同，进入加时并开始缩圈！");

            return;
        }

        // 失衡值较低的一方获胜
        if (player1Balance < player2Balance)
        {
            FinishRound(
                "时间到，玩家 1 失衡值更低，玩家 1 获胜！",
                1
            );
        }
        else
        {
            FinishRound(
                "时间到，玩家 2 失衡值更低，玩家 2 获胜！",
                2
            );
        }
    }

    private bool IsOut(Bounds bodyBounds)
    {
        return bodyBounds.max.x < leftBoundary.position.x ||
               bodyBounds.min.x > rightBoundary.position.x;
    }

    // winner：0 表示重赛，1 或 2 表示对应玩家获胜
    private void FinishRound(string result, int winner)
    {
        roundFinished = true;

        SetPlayerControls(false);
        Debug.Log(result);

        if (winner == 1)
        {
            player1Wins++;
        }
        else if (winner == 2)
        {
            player2Wins++;
        }

        Debug.Log(
            "当前比分：玩家 1 " + player1Wins
            + " : " + player2Wins + " 玩家 2"
        );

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

        // 先恢复边界，再重置角色和战斗状态
        ResetBoundaries();
        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        timeExpired = false;
        isOvertime = false;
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
        // 临时比分显示
        if (showDebugScore)
        {
            GUI.Box(
                new Rect(20, 20, 200, 40),
                "Player 1  " + player1Wins
                + " : " + player2Wins + "  Player 2"
            );
        }

        // 整场结束或战斗状态读取失败时显示按钮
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

        ResetBoundaries();
        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        matchFinished = false;
        timeExpired = false;
        isOvertime = false;
        roundFinished = false;

        SetPlayerControls(true);

        Debug.Log("整场比赛重新开始，比分 0 : 0");
    }
}