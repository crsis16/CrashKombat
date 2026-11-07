using UnityEngine;

public class ShrinkingGroundVisual : MonoBehaviour
{
    // 对局中的左右判定边界
    public Transform leftBoundary;
    public Transform rightBoundary;

    private SpriteRenderer groundRenderer;

    private void Awake()
    {
        groundRenderer = GetComponent<SpriteRenderer>();

        if (groundRenderer == null ||
            groundRenderer.sprite == null ||
            leftBoundary == null ||
            rightBoundary == null)
        {
            Debug.LogError(
                "地面显示缺少 Sprite Renderer 或左右边界引用。"
            );

            enabled = false;
        }
    }

    private void LateUpdate()
    {
        float leftX = leftBoundary.position.x;
        float rightX = rightBoundary.position.x;

        // 让地面中心始终位于两条边界中间
        Vector3 position = transform.position;
        position.x = (leftX + rightX) / 2f;
        transform.position = position;

        // 让地面两端与两条判定边界对齐
        float worldWidth = Mathf.Max(0f, rightX - leftX);
        float spriteWidth = groundRenderer.sprite.bounds.size.x;

        float parentScaleX = transform.parent != null
            ? Mathf.Abs(transform.parent.lossyScale.x)
            : 1f;

        if (spriteWidth <= 0f || parentScaleX <= 0f)
        {
            return;
        }

        Vector3 scale = transform.localScale;
        scale.x = worldWidth / (spriteWidth * parentScaleX);
        transform.localScale = scale;
    }
}