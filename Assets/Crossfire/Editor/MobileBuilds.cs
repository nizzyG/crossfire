using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Crossfire.Unity.Editor
{
    public static class MobileBuilds
    {
        private static readonly string[] Scenes =
        {
            "Assets/Crossfire/Scenes/Bootstrap.unity"
        };

        [MenuItem("Crossfire/Build/Android")]
        public static void BuildAndroid()
        {
            Build(
                NamedBuildTarget.Android,
                BuildTarget.Android,
                "Builds/Android/Crossfire.apk");
        }

        [MenuItem("Crossfire/Build/iOS")]
        public static void BuildIos()
        {
            Build(
                NamedBuildTarget.iOS,
                BuildTarget.iOS,
                "Builds/iOS");
        }

        private static void Build(
            NamedBuildTarget namedBuildTarget,
            BuildTarget target,
            string outputPath)
        {
            if (EditorUserBuildSettings.activeBuildTarget != target &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(
                    namedBuildTarget,
                    target))
            {
                throw new BuildFailedException(
                    $"Could not switch the active build target to {target}. " +
                    "In batch mode, launch Unity with the matching -buildTarget argument.");
            }

            PlayerSettings.SetScriptingBackend(
                namedBuildTarget,
                ScriptingImplementation.IL2CPP);

            var options = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = outputPath,
                target = target,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException(
                    $"{target} build failed with {report.summary.totalErrors} errors.");
            }
        }
    }
}
