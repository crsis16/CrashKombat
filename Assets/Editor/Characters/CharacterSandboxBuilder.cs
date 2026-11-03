using System.IO;
using CrashKombat.CharacterSandbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CrashKombat.Characters.Editor
{
    public static class CharacterSandboxBuilder
    {
        public const string ScenePath = "Assets/Scenes/CharacterSandbox_A.unity";
        public const string ControlsPath = "Assets/Input/CharacterControls.inputactions";
        public const string TuningPath = "Assets/Data/Characters/DefaultCharacterTuning.asset";

        [MenuItem("Tools/CrashKombat/Open Character Sandbox A")]
        public static void OpenSandbox()
        {
            if (EditorApplication.isPlaying) return;
            if (File.Exists(ScenePath))
            {
                if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
                return;
            }
            Build();
        }

        // Also usable as -executeMethod for an empty checkout; never overwrites an existing scene.
        public static void Build()
        {
            if (File.Exists(ScenePath)) { Debug.Log("Character sandbox already exists: " + ScenePath); return; }
            Directory.CreateDirectory("Assets/Data/Characters");
            Directory.CreateDirectory("Assets/Art/Graybox");
            Directory.CreateDirectory("Assets/Prefabs/Characters");
            AssetDatabase.Refresh();
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            if (!controls) throw new System.InvalidOperationException("Input Actions asset was not imported.");
            var tuning = AssetDatabase.LoadAssetAtPath<CharacterTuning>(TuningPath);
            if (!tuning) { tuning = ScriptableObject.CreateInstance<CharacterTuning>(); AssetDatabase.CreateAsset(tuning,TuningPath); }
            var settings = AssetDatabase.LoadAssetAtPath<InputSettings>("Assets/Input/CharacterInputSettings.asset");
            if (!settings) { settings = ScriptableObject.CreateInstance<InputSettings>(); AssetDatabase.CreateAsset(settings,"Assets/Input/CharacterInputSettings.asset"); }
            settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.ResetAndDisableAllDevices;
            InputSystem.settings = settings; EditorUtility.SetDirty(settings);
            var square = MakeSprite("Square",false); var arrowSprite = MakeSprite("Arrow",true);
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var camera = new GameObject("Main Camera",typeof(Camera),typeof(AudioListener)).GetComponent<Camera>();
            camera.tag = "MainCamera"; camera.transform.position = new Vector3(0,0,-10);
            camera.orthographic = true; camera.orthographicSize = 5;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.07f,.105f,.16f);
            var actors = new CharacterActor[2];
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Player " + (i+1),typeof(Rigidbody2D),typeof(BoxCollider2D),typeof(CharacterMotor),typeof(CharacterActor));
                go.transform.position = new Vector3(i == 0 ? -3 : 3,1.4f,0);
                var body = go.GetComponent<Rigidbody2D>(); body.bodyType = RigidbodyType2D.Kinematic; body.gravityScale = 0; body.freezeRotation = true;
                var collider = go.GetComponent<BoxCollider2D>(); collider.size = new Vector2(.8f,1.4f); collider.isTrigger = true;
                var actor = go.GetComponent<CharacterActor>(); actor.Configure(i+1,tuning,controls); actors[i] = actor;
                var color = i == 0 ? new Color(.25f,.85f,.95f) : new Color(1,.6f,.32f);
                var visual = Shape("Pose",go.transform,square,Vector2.zero,new Vector2(.8f,1.4f),color,1);
                Shape("Face",visual,square,new Vector2(.21f,.24f),new Vector2(.14f,.12f),new Color(.06f,.1f,.15f),2);
                var arrow = Shape("Facing",go.transform,arrowSprite,new Vector2(0,1.12f),new Vector2(.5f,.18f),color,2);
                var bar = Shape("Charge",go.transform,square,new Vector2(0,.88f),new Vector2(.01f,.08f),Color.yellow,2);
                go.AddComponent<CharacterPoseView>().Configure(actor,visual,arrow,bar);
                go.AddComponent<CharacterDebugGuides>();
                string prefabPath = "Assets/Prefabs/Characters/Player" + (i+1) + "_Graybox.prefab";
                if (!File.Exists(prefabPath)) PrefabUtility.SaveAsPrefabAssetAndConnect(go,prefabPath,InteractionMode.AutomatedAction);
            }
            var world = new GameObject("Character World",typeof(CharacterWorld)).GetComponent<CharacterWorld>(); world.Configure(actors);
            new GameObject("Character Debug Panel",typeof(CharacterDebugPanel)).GetComponent<CharacterDebugPanel>().Configure(world,controls);
            EditorSceneManager.SaveScene(scene,ScenePath);
            AssetDatabase.SaveAssets();
            // Keep existing unsaved scene state intact while generating the dedicated sandbox.
            EditorSceneManager.CloseScene(scene,true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            Debug.Log("Created " + ScenePath + ". Open with Tools > CrashKombat > Open Character Sandbox A.");
        }

        private static Transform Shape(string name, Transform parent, Sprite sprite, Vector2 position, Vector2 size, Color color, int order)
        {
            var go = new GameObject(name,typeof(SpriteRenderer)); go.transform.SetParent(parent,false);
            go.transform.localPosition = position; go.transform.localScale = new Vector3(size.x,size.y,1);
            var renderer = go.GetComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.color = color; renderer.sortingOrder = order;
            return go.transform;
        }
        private static Sprite MakeSprite(string name, bool arrow)
        {
            string path = "Assets/Art/Graybox/" + name + ".png";
            if (!File.Exists(path))
            {
                var texture = new Texture2D(32,32,TextureFormat.RGBA32,false);
                for (int y=0;y<32;y++) for(int x=0;x<32;x++)
                {
                    bool filled = !arrow || (x < 18 && y >= 11 && y <= 20) || (x >= 14 && Mathf.Abs(y-15.5f) <= (31-x));
                    texture.SetPixel(x,y,filled ? Color.white : Color.clear);
                }
                texture.Apply(); File.WriteAllBytes(path,texture.EncodeToPNG()); Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path);
            }
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite; importer.spritePixelsPerUnit = 32;
            importer.filterMode = FilterMode.Point; importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true; importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        [MenuItem("Tools/CrashKombat/Configure New Input Backend and Restart")]
        public static void ConfigureInputBackend()
        {
            if (!EditorSceneManager.SaveOpenScenes()) return;
            var serialized = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var handler = serialized.FindProperty("activeInputHandler");
            if (handler == null) throw new System.InvalidOperationException("activeInputHandler not found.");
            handler.intValue = 1; serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
            EditorApplication.delayCall += () => EditorApplication.OpenProject(Path.GetFullPath("."));
        }

        [MenuItem("Tools/CrashKombat/Capture Sandbox Screenshot")]
        private static void Screenshot()
        {
            if (!EditorApplication.isPlaying) return;
            Directory.CreateDirectory("Logs/CharacterSandbox");
            ScreenCapture.CaptureScreenshot("Logs/CharacterSandbox/sandbox.png");
        }
    }
}
