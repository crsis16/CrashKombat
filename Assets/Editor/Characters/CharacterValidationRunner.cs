using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace CrashKombat.Characters.Editor
{
    /// <summary>Persists results across the PlayMode domain reload, including when the MCP request disconnects.</summary>
    [InitializeOnLoad]
    public static class CharacterValidationRunner
    {
        private const string SessionKey = "CrashKombat.CharacterValidation.Mode";
        private static readonly TestRunnerApi Api;
        static CharacterValidationRunner()
        {
            Api = ScriptableObject.CreateInstance<TestRunnerApi>();
            Api.RegisterCallbacks(new Results());
        }
        [MenuItem("Tools/CrashKombat/Tests/Run EditMode")]
        public static void RunEditMode() => Run(TestMode.EditMode,"CrashKombat.Characters.EditModeTests");
        [MenuItem("Tools/CrashKombat/Tests/Run PlayMode")]
        public static void RunPlayMode() => Run(TestMode.PlayMode,"CrashKombat.Characters.PlayModeTests");
        private static void Run(TestMode mode,string assembly)
        {
            Directory.CreateDirectory("Logs/CharacterSandbox");
            SessionState.SetString(SessionKey,mode.ToString());
            File.WriteAllText("Logs/CharacterSandbox/"+mode+".status","Running");
            Api.Execute(new ExecutionSettings(new Filter { testMode=mode, assemblyNames=new[]{assembly} }));
        }
        private sealed class Results : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }
            public void RunFinished(ITestResultAdaptor result)
            {
                string mode=SessionState.GetString(SessionKey,""); if(string.IsNullOrEmpty(mode)) return;
                Directory.CreateDirectory("Logs/CharacterSandbox");
                var report = new TestReport { passed=result.PassCount, failed=result.FailCount, skipped=result.SkipCount };
                Collect(result, report.cases);
                File.WriteAllText("Logs/CharacterSandbox/"+mode+".json",JsonUtility.ToJson(report,true));
                string summary=$"{result.ResultState}: passed={result.PassCount}, failed={result.FailCount}, skipped={result.SkipCount}";
                File.WriteAllText("Logs/CharacterSandbox/"+mode+".status",summary);
                SessionState.EraseString(SessionKey); Debug.Log("[Character validation] "+mode+" "+summary);
            }
            private static void Collect(ITestResultAdaptor result,List<TestCase> cases)
            {
                if(result.HasChildren) { foreach(var child in result.Children) Collect(child,cases); }
                else cases.Add(new TestCase { name=result.FullName, status=result.ResultState, message=result.Message, stack=result.StackTrace });
            }
        }
        [System.Serializable] private sealed class TestReport { public int passed,failed,skipped; public List<TestCase> cases=new List<TestCase>(); }
        [System.Serializable] private sealed class TestCase { public string name,status,message,stack; }
        [MenuItem("Tools/CrashKombat/Build Windows Character Sandbox")]
        public static void BuildWindows()
        {
            if(EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit PlayMode before building.");
            Directory.CreateDirectory("Build/CharacterSandbox"); Directory.CreateDirectory("Logs/CharacterSandbox");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes=new[]{CharacterSandboxBuilder.ScenePath},
                locationPathName="Build/CharacterSandbox/CrashKombat_A.exe",
                target=BuildTarget.StandaloneWindows64,
                options=BuildOptions.Development
            });
            File.WriteAllText("Logs/CharacterSandbox/Build.status",$"{report.summary.result}: errors={report.summary.totalErrors}, warnings={report.summary.totalWarnings}");
            if(report.summary.result!=BuildResult.Succeeded) throw new System.InvalidOperationException("Sandbox build failed: "+report.summary.result);
        }
    }
}
