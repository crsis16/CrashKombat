using System.Collections;
using UnityEngine;

public sealed class OvertimeArenaCollapse : MonoBehaviour
{
    private const float FallDuration = 1.05f;
    private const float FallDistance = 3f;

    private readonly SpriteRenderer[] pieces = new SpriteRenderer[6];
    private SpriteRenderer arena;
    private Transform leftBoundary;
    private Transform rightBoundary;
    private Sprite originalArenaSprite;
    private Vector3 originalLeftPosition;
    private Vector3 originalRightPosition;
    private Sprite stage1Sprite;
    private Sprite stage2Sprite;
    private Sprite stage3Sprite;
    private Sprite dustSprite;
    private Sprite debrisSprite;
    private SpriteRenderer fossilRenderer;
    private Coroutine fallRoutine;
    private bool initialized;
    private bool paused;
    private int currentStage;

    public void SetPaused(bool value) => paused = value;

    public void PrepareForMatch(SpriteRenderer arenaRenderer)
    {
        arena = arenaRenderer;
        CacheFossilRenderer();
        if (fossilRenderer)
            fossilRenderer.enabled = false;
    }

    public void Begin(SpriteRenderer arenaRenderer, Transform left, Transform right)
    {
        if (!arenaRenderer || !left || !right)
        {
            Debug.LogError("Overtime collapse needs the arena renderer and both boundaries.");
            return;
        }

        arena = arenaRenderer;
        leftBoundary = left;
        rightBoundary = right;

        if (!LoadAssets())
            return;

        if (!initialized)
        {
            originalArenaSprite = arena.sprite;
            originalLeftPosition = leftBoundary.position;
            originalRightPosition = rightBoundary.position;
            initialized = true;
        }

        ResetCollapse();
        paused = false;
        currentStage = 1;
        arena.sprite = stage1Sprite;
        CreateFossilBackground();

        for (int i = 0; i < pieces.Length; i++)
        {
            if (!pieces[i])
                pieces[i] = CreateSpriteChild("OvertimePiece" + (i + 1), arena.transform, i + 1);

            pieces[i].sprite = Resources.Load<Sprite>("OvertimeStages/Piece" + (i + 1));
            pieces[i].enabled = false;
            pieces[i].sortingLayerID = arena.sortingLayerID;
            pieces[i].sortingOrder = arena.sortingOrder - 1;
            pieces[i].transform.localPosition = Vector3.zero;
            pieces[i].transform.localRotation = Quaternion.identity;
            pieces[i].transform.localScale = Vector3.one;
        }
    }

    public void UpdateOvertime(float elapsed)
    {
        if (!initialized || !arena)
            return;

        if (currentStage == 1 && elapsed >= 20f)
            BeginStage2();
        if (currentStage == 2 && elapsed >= 40f)
            BeginStage3();
    }

    public void ResetCollapse()
    {
        if (!initialized)
            return;

        paused = false;

        if (fallRoutine != null)
        {
            StopCoroutine(fallRoutine);
            fallRoutine = null;
        }

        if (arena)
            arena.sprite = originalArenaSprite;

        for (int i = 0; i < pieces.Length; i++)
        {
            if (!pieces[i])
                continue;

            pieces[i].enabled = false;
            pieces[i].transform.localPosition = Vector3.zero;
            pieces[i].transform.localRotation = Quaternion.identity;
        }

        CacheFossilRenderer();
        if (fossilRenderer)
            fossilRenderer.enabled = false;

        foreach (Transform child in arena ? arena.transform : transform)
        {
            if (child.name.StartsWith("CollapseEffect"))
                Destroy(child.gameObject);
        }

        if (leftBoundary) leftBoundary.position = originalLeftPosition;
        if (rightBoundary) rightBoundary.position = originalRightPosition;
        currentStage = 0;
    }

    private bool LoadAssets()
    {
        stage1Sprite = LoadSprite("ArenaStage1");
        stage2Sprite = LoadSprite("ArenaStage2");
        stage3Sprite = LoadSprite("ArenaStage3");
        dustSprite = LoadSprite("CollapseDust");
        debrisSprite = LoadSprite("CollapseDebris");

        for (int i = 0; i < pieces.Length; i++)
        {
            if (!LoadSprite("Piece" + (i + 1)))
                return false;
        }

        return stage1Sprite && stage2Sprite && stage3Sprite && dustSprite && debrisSprite;
    }

    private static Sprite LoadSprite(string assetName)
    {
        Sprite sprite = Resources.Load<Sprite>("OvertimeStages/" + assetName);
        if (!sprite)
            Debug.LogError("Missing overtime sprite: Assets/Resources/OvertimeStages/" + assetName + ".png");
        return sprite;
    }

    private void CreateFossilBackground()
    {
        CacheFossilRenderer();
        if (!fossilRenderer)
        {
            Debug.LogError("Add OvertimeFossilBackground under the arena in the MatchIntegration Hierarchy.");
            return;
        }

        fossilRenderer.enabled = true;
    }

    private void CacheFossilRenderer()
    {
        if (fossilRenderer || !arena)
            return;

        Transform background = arena.transform.Find("OvertimeFossilBackground");
        if (background)
            fossilRenderer = background.GetComponent<SpriteRenderer>();
    }

    private SpriteRenderer CreateSpriteChild(string objectName, Transform parent, int orderOffset)
    {
        var child = new GameObject(objectName);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;

        SpriteRenderer renderer = child.AddComponent<SpriteRenderer>();
        renderer.sortingLayerID = arena.sortingLayerID;
        renderer.sortingOrder = arena.sortingOrder + orderOffset;
        renderer.spriteSortPoint = SpriteSortPoint.Pivot;
        return renderer;
    }

    private void BeginStage2()
    {
        currentStage = 2;
        arena.sprite = stage2Sprite;
        SetBoundaryFraction(2f / 3f);
        SetPieceVisibility(false, false, false, false, false, false);
        fallRoutine = StartCoroutine(DropPieces(new[] { 0, 5 }, new[] { -6.5f, 6.5f }));
    }

    private void BeginStage3()
    {
        if (fallRoutine != null)
        {
            StopCoroutine(fallRoutine);
            fallRoutine = null;
        }

        currentStage = 3;
        arena.sprite = stage3Sprite;
        SetBoundaryFraction(1f / 3f);
        SetPieceVisibility(false, false, false, false, false, false);
        fallRoutine = StartCoroutine(DropPieces(new[] { 1, 4 }, new[] { -4f, 4f }));
    }

    private void SetPieceVisibility(bool p1, bool p2, bool p3, bool p4, bool p5, bool p6)
    {
        bool[] visibility = { p1, p2, p3, p4, p5, p6 };
        for (int i = 0; i < pieces.Length; i++)
            if (pieces[i]) pieces[i].enabled = visibility[i];
    }

    private void SetBoundaryFraction(float widthFraction)
    {
        float center = (originalLeftPosition.x + originalRightPosition.x) * 0.5f;
        float halfWidth = (originalRightPosition.x - originalLeftPosition.x) * 0.5f * widthFraction;

        Vector3 left = originalLeftPosition;
        Vector3 right = originalRightPosition;
        left.x = center - halfWidth;
        right.x = center + halfWidth;
        leftBoundary.position = left;
        rightBoundary.position = right;
    }

    private IEnumerator DropPieces(int[] pieceIndices, float[] effectOffsets)
    {
        Vector3[] starts = new Vector3[pieceIndices.Length];
        for (int i = 0; i < pieceIndices.Length; i++)
        {
            SpriteRenderer piece = pieces[pieceIndices[i]];
            piece.enabled = true;
            starts[i] = piece.transform.position;
            SpawnCollapseEffects(effectOffsets[i], i);
        }

        float elapsed = 0f;
        while (elapsed < FallDuration)
        {
            if (paused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / FallDuration));
            for (int i = 0; i < pieceIndices.Length; i++)
                pieces[pieceIndices[i]].transform.position =
                    starts[i] + Vector3.down * (FallDistance * progress);
            yield return null;
        }

        foreach (int index in pieceIndices)
        {
            pieces[index].enabled = false;
            pieces[index].transform.localPosition = Vector3.zero;
        }

        float cleanupDelay = 0f;
        while (cleanupDelay < 1.2f)
        {
            if (!paused)
                cleanupDelay += Time.unscaledDeltaTime;
            yield return null;
        }
        foreach (Transform child in arena.transform)
        {
            if (child.name.StartsWith("CollapseEffect"))
                Destroy(child.gameObject);
        }
        fallRoutine = null;
    }

    private void SpawnCollapseEffects(float localX, int index)
    {
        Vector3 origin = new Vector3(localX, 0.8f, 0f);

        for (int i = 0; i < 4; i++)
        {
            SpriteRenderer debris = CreateSpriteChild(
                "CollapseEffectDebris" + index + "_" + i, arena.transform, 0);
            debris.sprite = debrisSprite;
            debris.sortingLayerID = fossilRenderer ? fossilRenderer.sortingLayerID : arena.sortingLayerID;
            debris.sortingOrder = fossilRenderer ? fossilRenderer.sortingOrder + 5 : arena.sortingOrder - 2;
            debris.transform.localPosition = origin + new Vector3(
                Random.Range(-0.14f, 0.14f), Random.Range(-0.04f, 0.08f), 0f);
            debris.transform.localScale = Vector3.one * Random.Range(0.07f, 0.1f);
            debris.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

            Vector2 velocity = new Vector2(
                Random.Range(-1.8f, 1.8f), Random.Range(0.8f, 2.2f));
            StartCoroutine(AnimateCollapseEffect(
                debris, velocity, Random.Range(0.45f, 0.8f), Random.Range(-300f, 300f), 0.35f));
        }

        for (int i = 0; i < 3; i++)
        {
            SpriteRenderer dust = CreateSpriteChild(
                "CollapseEffectDust" + index + "_" + i, arena.transform, 0);
            dust.sprite = dustSprite;
            dust.sortingLayerID = fossilRenderer ? fossilRenderer.sortingLayerID : arena.sortingLayerID;
            dust.sortingOrder = fossilRenderer ? fossilRenderer.sortingOrder + 5 : arena.sortingOrder - 2;
            dust.transform.localPosition = origin + new Vector3(
                Random.Range(-0.18f, 0.18f), Random.Range(-0.08f, 0.06f), 0f);
            float size = Random.Range(0.07f, 0.13f);
            dust.transform.localScale = Vector3.one * size;

            Vector2 velocity = new Vector2(
                Random.Range(-0.45f, 0.45f), Random.Range(0.35f, 0.8f));
            StartCoroutine(AnimateCollapseEffect(
                dust, velocity, Random.Range(0.75f, 1.05f), Random.Range(-35f, 35f), 1.8f));
        }
    }

    private IEnumerator AnimateCollapseEffect(
        SpriteRenderer effect, Vector2 velocity, float duration, float rotationSpeed, float scaleGrowth)
    {
        Vector3 startPosition = effect.transform.localPosition;
        Vector3 startScale = effect.transform.localScale;
        Color color = effect.color;
        float elapsed = 0f;

        while (elapsed < duration && effect)
        {
            if (paused)
            {
                yield return null;
                continue;
            }
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            float fade = 1f - progress;
            effect.transform.localPosition = startPosition + new Vector3(
                velocity.x * elapsed, velocity.y * elapsed - 1.3f * elapsed * elapsed, 0f);
            effect.transform.localRotation *= Quaternion.Euler(0f, 0f, rotationSpeed * Time.unscaledDeltaTime);
            effect.transform.localScale = startScale * (1f + scaleGrowth * progress);
            color.a = fade * fade;
            effect.color = color;
            yield return null;
        }
    }
}
