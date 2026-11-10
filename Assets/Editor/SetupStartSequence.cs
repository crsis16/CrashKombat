using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SetupStartSequence
{
    [MenuItem("Tools/CrashKombat/Connect Start Sequence")]
    public static void Connect()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var driver = Object.FindFirstObjectByType<StartSceneController>();
        if (!driver) throw new System.InvalidOperationException("Open StartScene first.");
        var data = new SerializedObject(driver);
        string[] names = { "P1Image", "P2Image", "TitleImage", "CrashImage" };
        string[] fields = { "p1Image", "p2Image", "titleImage", "crashImage" };
        string[] clips = { "P1Dash", "P2Dash", "TitleShift" };
        var nodes = new Transform[4];
        foreach (var node in driver.GetComponentsInChildren<Transform>(true))
            for (int i = 0; i < names.Length; i++) if (node.name == names[i]) nodes[i] = node;
        for (int i = 0; i < nodes.Length; i++)
            if (!nodes[i]) throw new System.InvalidOperationException("Missing " + names[i]);
        for (int i = 0; i < 3; i++)
        {
            string folder = "Assets/Art/Animations/StartScene/";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(folder + clips[i] + ".anim");
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(folder + names[i] + ".controller");
            if (controller.layers.Length == 0) controller.AddLayer("Base Layer");
            var machine = controller.layers[0].stateMachine;
            AnimatorState state = null;
            foreach (var child in machine.states) if (child.state.name == clips[i]) state = child.state;
            if (!state) state = machine.AddState(clips[i]);
            state.motion = clip;
            machine.defaultState = state;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            var animator = nodes[i].GetComponent<Animator>();
            if (!animator) animator = Undo.AddComponent<Animator>(nodes[i].gameObject);
            Undo.RecordObject(animator, "Connect start animation");
            animator.runtimeAnimatorController = controller;
            animator.enabled = false;
            data.FindProperty(fields[i]).objectReferenceValue = animator;
            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(clip);
        }
        data.FindProperty("crashImage").objectReferenceValue = nodes[3].gameObject;
        Undo.RecordObject(nodes[3].gameObject, "Hide crash initially");
        nodes[3].gameObject.SetActive(false);
        var shake = driver.GetComponent<StartScreenShake>();
        if (!shake) shake = Undo.AddComponent<StartScreenShake>(driver.gameObject);
        var shakeData = new SerializedObject(shake);
        shakeData.FindProperty("cameraTransform").objectReferenceValue = Camera.main.transform;
        shakeData.FindProperty("artwork").objectReferenceValue = ((GameObject)data.FindProperty("startPanel").objectReferenceValue).transform;
        shakeData.ApplyModifiedProperties();
        data.FindProperty("cameraShake").objectReferenceValue = shake;
        data.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(driver.gameObject.scene);
        EditorSceneManager.SaveScene(driver.gameObject.scene);
        Debug.Log("Start sequence connected.");
    }
}
