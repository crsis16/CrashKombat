using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

public static class SetupMatchResultUI
{
    [MenuItem("Tools/CrashKombat/Create Match Result UI")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode before creating the match result UI.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        MatchIntegrationManager manager = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (MatchIntegrationManager candidate in root.GetComponentsInChildren<MatchIntegrationManager>(true))
            {
                if (manager) { Debug.LogError("Expected one match manager in the active scene."); return; }
                manager = candidate;
            }

        Canvas canvas = manager && manager.timerText
            ? manager.timerText.GetComponentInParent<Canvas>() : null;
        if (!canvas)
        {
            Debug.LogError("Open MatchIntegration and assign its Timer Text before creating result UI.");
            return;
        }

        bool hasInputModule = false;
        foreach (GameObject root in scene.GetRootGameObjects())
            foreach (EventSystem eventSystem in root.GetComponentsInChildren<EventSystem>(true))
                if (eventSystem.isActiveAndEnabled)
                    foreach (BaseInputModule module in eventSystem.GetComponents<BaseInputModule>())
                        hasInputModule |= module.isActiveAndEnabled;
        if (!hasInputModule)
        {
            Debug.LogError("Enable the scene's EventSystem and UI input module before creating the rematch button.");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Create match result UI");
        RectTransform panel = GetRect(canvas.transform, "MatchResultPanel");
        Undo.RecordObject(panel, "Position result panel");
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, 90f);
        panel.sizeDelta = new Vector2(340f, 110f);
        panel.localScale = Vector3.one;
        Undo.SetTransformParent(panel, canvas.transform, "Place result panel on Canvas");
        panel.SetAsLastSibling();

        UnityEngine.UI.Image background = GetOrAdd<UnityEngine.UI.Image>(panel.gameObject);
        Undo.RecordObject(background, "Configure result background");
        background.color = new Color(0.04f, 0.05f, 0.08f, 0.9f);
        background.raycastTarget = false;
        CanvasGroup group = GetOrAdd<CanvasGroup>(panel.gameObject);
        Undo.RecordObject(group, "Hide result panel until a round ends");
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        RectTransform label = GetRect(panel, "ResultText");
        Undo.RecordObject(label, "Position result text");
        label.anchorMin = Vector2.zero;
        label.anchorMax = Vector2.one;
        label.pivot = new Vector2(0.5f, 0.5f);
        label.offsetMin = new Vector2(12f, 10f);
        label.offsetMax = new Vector2(-12f, -10f);
        label.localScale = Vector3.one;
        TextMeshProUGUI text = GetOrAdd<TextMeshProUGUI>(label.gameObject);
        Undo.RecordObject(text, "Configure result text");
        text.font = manager.timerText.font;
        text.fontSize = 28f;
        text.enableAutoSizing = false;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = string.Empty;
        text.enabled = false;

        UnityEngine.UI.GraphicRaycaster raycaster = GetOrAdd<UnityEngine.UI.GraphicRaycaster>(canvas.gameObject);
        Undo.RecordObject(raycaster, "Enable UI clicks");
        raycaster.enabled = true;

        RectTransform restart = GetRect(canvas.transform, "RestartMatchButton");
        Undo.RecordObject(restart, "Position rematch button");
        restart.anchorMin = restart.anchorMax = restart.pivot = new Vector2(0.5f, 0.5f);
        restart.anchoredPosition = Vector2.zero;
        restart.sizeDelta = new Vector2(180f, 44f);
        restart.localScale = Vector3.one;
        restart.SetAsLastSibling();
        UnityEngine.UI.Image buttonImage = GetOrAdd<UnityEngine.UI.Image>(restart.gameObject);
        Undo.RecordObject(buttonImage, "Configure rematch background");
        buttonImage.color = new Color(0.18f, 0.3f, 0.46f, 1f);
        buttonImage.raycastTarget = true;
        UnityEngine.UI.Button button = GetOrAdd<UnityEngine.UI.Button>(restart.gameObject);
        Undo.RecordObject(button, "Connect rematch button");
        button.targetGraphic = buttonImage;
        button.interactable = true;
        button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
        bool alreadyConnected = false;
        for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            alreadyConnected |= button.onClick.GetPersistentTarget(i) == manager
                && button.onClick.GetPersistentMethodName(i) == nameof(MatchIntegrationManager.RestartMatchFromUI);
        if (!alreadyConnected)
            UnityEventTools.AddPersistentListener(button.onClick, manager.RestartMatchFromUI);

        RectTransform buttonLabel = GetRect(restart, "Label");
        Undo.RecordObject(buttonLabel, "Position rematch label");
        buttonLabel.anchorMin = Vector2.zero;
        buttonLabel.anchorMax = Vector2.one;
        buttonLabel.offsetMin = buttonLabel.offsetMax = Vector2.zero;
        buttonLabel.localScale = Vector3.one;
        TextMeshProUGUI buttonText = GetOrAdd<TextMeshProUGUI>(buttonLabel.gameObject);
        Undo.RecordObject(buttonText, "Configure rematch label");
        buttonText.font = manager.timerText.font;
        buttonText.fontSize = 24f;
        buttonText.enableAutoSizing = false;
        buttonText.fontStyle = FontStyles.Bold;
        buttonText.alignment = TextAlignmentOptions.Center;
        buttonText.color = Color.white;
        buttonText.raycastTarget = false;
        buttonText.text = "REMATCH";
        Undo.RecordObject(restart.gameObject, "Hide rematch button until the match ends");
        restart.gameObject.SetActive(false);

        RectTransform countdownLabel = GetRect(canvas.transform, "RoundCountdownText");
        Undo.RecordObject(countdownLabel, "Position round countdown");
        countdownLabel.anchorMin = countdownLabel.anchorMax = countdownLabel.pivot = new Vector2(0.5f, 0.5f);
        countdownLabel.anchoredPosition = Vector2.zero;
        countdownLabel.sizeDelta = new Vector2(240f, 140f);
        countdownLabel.localScale = Vector3.one;
        countdownLabel.SetAsLastSibling();
        TextMeshProUGUI countdownText = GetOrAdd<TextMeshProUGUI>(countdownLabel.gameObject);
        Undo.RecordObject(countdownText, "Configure round countdown");
        countdownText.font = manager.timerText.font;
        countdownText.fontSize = 80f;
        countdownText.enableAutoSizing = false;
        countdownText.fontStyle = FontStyles.Bold;
        countdownText.alignment = TextAlignmentOptions.Center;
        countdownText.color = new Color(1f, 0.85f, 0.4f, 1f);
        countdownText.raycastTarget = false;
        countdownText.text = string.Empty;
        countdownText.enabled = false;

        var serialized = new SerializedObject(manager);
        serialized.FindProperty("resultText").objectReferenceValue = text;
        serialized.FindProperty("resultGroup").objectReferenceValue = group;
        serialized.FindProperty("restartButton").objectReferenceValue = button;
        serialized.FindProperty("roundCountdownText").objectReferenceValue = countdownText;
        serialized.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = manager.gameObject;
        Debug.Log("Result UI, REMATCH and round countdown connected. Save the scene, then test the opening countdown, next round and rematch.");
    }

    private static RectTransform GetRect(Transform parent, string objectName)
    {
        Transform existing = parent.Find(objectName);
        if (existing) return (RectTransform)existing;
        var child = new GameObject(objectName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(child, "Create result UI");
        child.layer = parent.gameObject.layer;
        child.transform.SetParent(parent, false);
        return (RectTransform)child.transform;
    }

    private static T GetOrAdd<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing ? existing : Undo.AddComponent<T>(target);
    }
}
