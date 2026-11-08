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

    [SerializeField] private TMP_Text resultText;
    [SerializeField] private CanvasGroup resultGroup;
    [SerializeField] private UnityEngine.UI.Button restartButton;
    [SerializeField] private TMP_Text roundCountdownText;
    [SerializeField, Range(0, 5)] private int countdownSeconds = 3;
    [SerializeField, Min(0f)] private float ringOutFallDistance = 3f;
    [SerializeField] private int ringOutSortingOrder = -11;
    private const float RingOutFallDuration = 2f;
    private bool isCountingDown;
    private bool ringOutInProgress;
    private int lastRoundWinner;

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
        StartCoroutine(RoundCountdown());
    }

    private void Update()
    {
        if (roundFinished || isCountingDown || ringOutInProgress)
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

        if (player1Out || player2Out)
        {
            StartCoroutine(ResolveRingOut(player1Out, player2Out));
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
        if (timerText != null)
        {
            timerText.text = isOvertime ? "OT"
                : Mathf.CeilToInt(timeRemaining).ToString();
        }
        UpdateResultDisplay();
    }

    private void UpdateResultDisplay()
    {
        bool showRestart = matchFinished || timeExpired;
        if (restartButton && restartButton.gameObject.activeSelf != showRestart)
            restartButton.gameObject.SetActive(showRestart);
        bool showResult = roundFinished;
        if (resultGroup) resultGroup.alpha = showResult ? 1f : 0f;
        if (!resultText) return;
        resultText.enabled = showResult;
        if (!showResult) return;

        if (timeExpired)
        {
            resultText.color = Color.white;
            resultText.text = "ROUND STOPPED\nPLEASE RESTART";
        }
        else if (lastRoundWinner == 0)
        {
            resultText.color = Color.white;
            resultText.text = "DRAW\nREPLAYING ROUND";
        }
        else
        {
            resultText.color = lastRoundWinner == 1
                ? new Color(1f, 0.45f, 0.35f, 1f)
                : new Color(0.25f, 0.8f, 1f, 1f);
            resultText.text = "PLAYER " + lastRoundWinner
                + (matchFinished ? "\nMATCH WINNER" : "\nROUND WINNER");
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
    private IEnumerator ResolveRingOut(bool player1Out, bool player2Out)
    {
        ringOutInProgress = true;
        CharacterActor[] actors = { player1, player2 };
        bool[] ringedOut = { player1Out, player2Out };
        Vector2[] fallStarts = new Vector2[actors.Length];
        CharacterPoseView[] poses = new CharacterPoseView[actors.Length];

        for (int i = 0; i < actors.Length; i++)
        {
            CharacterActor actor = actors[i];
            actor.Machine.SuspendInputGestures();
            actor.InputSource?.SetReceiving(false);
            if (ringedOut[i])
            {
                poses[i] = actor.GetComponentInChildren<CharacterPoseView>();
            }
        }

        while ((player1Out && HasTimedAction(player1.Machine)) ||
               (player2Out && HasTimedAction(player2.Machine)))
            yield return null;

        for (int i = 0; i < actors.Length; i++)
            if (ringedOut[i]) fallStarts[i] = actors[i].Motor.Position;

        float elapsed = 0f;
        while (elapsed < RingOutFallDuration)
        {
            elapsed = Mathf.Min(RingOutFallDuration, elapsed + Time.deltaTime);
            float progress = elapsed / RingOutFallDuration;
            for (int i = 0; i < actors.Length; i++)
            {
                if (!ringedOut[i]) continue;
                Vector2 position = fallStarts[i] + Vector2.down * (ringOutFallDistance * progress);
                actors[i].CommitSimulation(position);
                poses[i]?.SetRingOutProgress(progress, ringOutSortingOrder);
            }
            yield return null;
        }



        ringOutInProgress = false;
        if (player1Out && player2Out)
            FinishRound("Both players ringed out; draw.", 0);
        else if (player1Out)
            FinishRound("Player 1 ringed out.", 2);
        else
            FinishRound("Player 2 ringed out.", 1);
    }

    private static bool HasTimedAction(CharacterMachine machine)
    {
        if (machine == null || machine.StateRemaining <= 0f) return false;
        return machine.State == CharacterState.Dashing ||
               machine.State == CharacterState.Backstepping ||
               machine.State == CharacterState.Pushing ||
               machine.State == CharacterState.Recovering ||
               machine.State == CharacterState.Hit ||
               machine.State == CharacterState.Unbalanced ||
               machine.State == CharacterState.KnockedDown;
    }

    private void ClearRingOutViews()
    {
        if (player1)
            player1.GetComponentInChildren<CharacterPoseView>()?.ClearRingOut();
        if (player2)
            player2.GetComponentInChildren<CharacterPoseView>()?.ClearRingOut();
    }
    // winner 0 means draw; 1 or 2 awards the round.
    private void FinishRound(string result, int winner)
    {
        lastRoundWinner = winner;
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
        ClearRingOutViews();
        ResetBoundaries();
        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        timeExpired = false;
        isOvertime = false;
        roundFinished = false;
        lastRoundWinner = 0;

        StartCoroutine(RoundCountdown());

        Debug.Log("新一局开始！");
    }

    private IEnumerator RoundCountdown()
    {
        isCountingDown = true;
        SetPlayerControls(false);

        // Initialization can finish after the match manager's Start callback.
        while (player1.Machine == null || player2.Machine == null
            || player1.Motor == null || player2.Motor == null)
            yield return null;
        SetPlayerControls(false);

        for (int count = Mathf.Clamp(countdownSeconds, 0, 5); count > 0; count--)
        {
            if (roundCountdownText)
            {
                roundCountdownText.text = count.ToString();
                roundCountdownText.enabled = true;
            }
            yield return new WaitForSeconds(1f);
        }

        if (roundCountdownText)
        {
            roundCountdownText.enabled = false;
            roundCountdownText.text = string.Empty;
        }
        SetPlayerControls(true);
        isCountingDown = false;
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
        if ((matchFinished || timeExpired) && !restartButton)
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

    public void RestartMatchFromUI()
    {
        if (matchFinished || timeExpired)
        {
            RestartMatch();
            UpdateResultDisplay();
        }
    }

    private void RestartMatch()
    {
        player1Wins = 0;
        player2Wins = 0;

        ClearRingOutViews();
        ResetBoundaries();
        characterWorld.ResetAll();
        Physics2D.SyncTransforms();

        timeRemaining = roundDuration;
        matchFinished = false;
        timeExpired = false;
        isOvertime = false;
        roundFinished = false;
        lastRoundWinner = 0;

        StartCoroutine(RoundCountdown());

        Debug.Log("整场比赛重新开始，比分 0 : 0");
    }
}