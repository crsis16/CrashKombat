using CrashKombat.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SetupRoundWinIndicators
{
    [MenuItem("Tools/CrashKombat/Create Round Win Balls")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode before creating the round win UI.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        MatchIntegrationManager manager = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MatchIntegrationManager candidate in root.GetComponentsInChildren<MatchIntegrationManager>(true))
            {
                if (manager) { Debug.LogError("Expected one MatchIntegrationManager in the active scene."); return; }
                manager = candidate;
            }
        }
        if (!manager) { Debug.LogError("Open MatchIntegration first: no match manager in the active scene."); return; }

        RectTransform firstBar = FindRect(scene, "P1BalanceBar");
        RectTransform secondBar = FindRect(scene, "P2BalanceBar");
        if (!firstBar || !secondBar)
        {
            Debug.LogError("Cannot find P1BalanceBar and P2BalanceBar. The scene was not changed.");
            return;
        }

        Sprite circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        if (!circle) { Debug.LogError("Cannot load the built-in circular UI sprite."); return; }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Create round win balls");
        RoundWinIndicators ui = manager.GetComponent<RoundWinIndicators>();
        if (!ui) ui = Undo.AddComponent<RoundWinIndicators>(manager.gameObject);

        var serialized = new SerializedObject(ui);
        serialized.FindProperty("matchManager").objectReferenceValue = manager;
        SetBalls(serialized.FindProperty("playerOneBalls"), CreateGroup(firstBar, circle));
        SetBalls(serialized.FindProperty("playerTwoBalls"), CreateGroup(secondBar, circle));
        serialized.ApplyModifiedProperties();
        Undo.RecordObject(ui, "Refresh round win balls");
        ui.Refresh();

        var managerData = new SerializedObject(manager);
        managerData.FindProperty("showDebugScore").boolValue = false;
        managerData.ApplyModifiedProperties();

        // Keep the old text available for Undo while replacing its visible scoreboard.
        RectTransform oldScore = FindRect(scene, "ScoreText");
        if (oldScore)
        {
            Undo.RecordObject(oldScore.gameObject, "Hide old score text");
            oldScore.gameObject.SetActive(false);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = manager.gameObject;
        Debug.Log("Round win balls are ready. Save the scene (Ctrl+S), then test a win and a match restart.");
    }

    private static RectTransform FindRect(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (RectTransform rect in root.GetComponentsInChildren<RectTransform>(true))
                if (rect.name == objectName) return rect;
        return null;
    }

    private static UnityEngine.UI.Image[] CreateGroup(RectTransform bar, Sprite circle)
    {
        RectTransform group = GetRect(bar, "RoundWins");
        Undo.RecordObject(group, "Position round win balls");
        group.anchorMin = group.anchorMax = new Vector2(0.5f, 0f);
        group.pivot = new Vector2(0.5f, 1f);
        group.anchoredPosition = new Vector2(0f, -6f);
        group.sizeDelta = new Vector2(60f, 24f);
        var balls = new UnityEngine.UI.Image[2];
        for (int i = 0; i < 2; i++)
        {
            RectTransform frame = GetRect(group, "Win" + (i + 1));
            PositionCircle(frame, new Vector2(i == 0 ? -15f : 15f, 0f), 24f);
            UnityEngine.UI.Image rim = GetImage(frame);
            rim.sprite = circle;
            rim.color = new Color(0.85f, 0.65f, 0.34f, 1f);
            RectTransform light = GetRect(frame, "Light");
            PositionCircle(light, Vector2.zero, 18f);
            balls[i] = GetImage(light);
            balls[i].sprite = circle;
        }
        return balls;
    }

    private static RectTransform GetRect(Transform parent, string objectName)
    {
        Transform existing = parent.Find(objectName);
        if (existing) return (RectTransform)existing;
        var child = new GameObject(objectName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(child, "Create round win UI");
        child.layer = parent.gameObject.layer;
        child.transform.SetParent(parent, false);
        return (RectTransform)child.transform;
    }

    private static void PositionCircle(RectTransform rect, Vector2 position, float size)
    {
        Undo.RecordObject(rect, "Position round win ball");
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(size, size);
        rect.localScale = Vector3.one;
    }

    private static UnityEngine.UI.Image GetImage(RectTransform rect)
    {
        UnityEngine.UI.Image image = rect.GetComponent<UnityEngine.UI.Image>();
        if (!image) image = Undo.AddComponent<UnityEngine.UI.Image>(rect.gameObject);
        Undo.RecordObject(image, "Configure round win ball");
        image.raycastTarget = false;
        image.preserveAspect = true;
        return image;
    }

    private static void SetBalls(SerializedProperty field, UnityEngine.UI.Image[] balls)
    {
        field.arraySize = 2;
        for (int i = 0; i < 2; i++) field.GetArrayElementAtIndex(i).objectReferenceValue = balls[i];
    }
}
