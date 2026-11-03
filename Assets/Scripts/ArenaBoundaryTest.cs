using System.Collections;
using UnityEngine;

public class ArenaBoundaryTest : MonoBehaviour
{
    public Collider2D playerCollider;
    public Collider2D player2Collider;
    public Transform leftBoundary;
    public Transform rightBoundary;

    // 两个角色的出生点
    public Transform player1Spawn;
    public Transform player2Spawn;

    private bool roundFinished = false;

    private void Update()
    {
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

        bool player1Out = IsOutOfBounds(playerCollider);
        bool player2Out = IsOutOfBounds(player2Collider);

        if (player1Out && player2Out)
        {
            FinishRound("双方同时出界，本局重赛！");
        }
        else if (player1Out)
        {
            FinishRound("玩家 1 出界，玩家 2 获胜！");
        }
        else if (player2Out)
        {
            FinishRound("玩家 2 出界，玩家 1 获胜！");
        }
    }

    private bool IsOutOfBounds(Collider2D player)
    {
        return player.bounds.max.x < leftBoundary.position.x ||
               player.bounds.min.x > rightBoundary.position.x;
    }

    private void FinishRound(string result)
    {
        roundFinished = true;
        Debug.Log(result);
        StartCoroutine(ResetRound());
    }

    private IEnumerator ResetRound()
    {
        // 暂时等待 2 秒，再重置角色。
        yield return new WaitForSeconds(2f);

        ResetPlayer(playerCollider, player1Spawn);
        ResetPlayer(player2Collider, player2Spawn);

        // 更新物理位置后，重新开放出界检测。
        Physics2D.SyncTransforms();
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
}