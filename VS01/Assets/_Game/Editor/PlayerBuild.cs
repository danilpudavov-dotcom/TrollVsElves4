using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Vs01
{
    internal static class PlayerBuild
    {
        [MenuItem("Tools/Troll vs Elves/Build Windows x64")]
        public static void Windows() => Build(BuildTarget.StandaloneWindows64,
            "Builds/VS06-Windows/TrollVsElves4.exe");

        [MenuItem("Tools/Troll vs Elves/Build WebGL")]
        public static void Web() => Build(BuildTarget.WebGL, "Builds/VS06-WebGL");

        private static void Build(BuildTarget target, string defaultPath)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-vs06Output");
            string targetOption = index >= 0 && index + 1 < args.Length ? args[index + 1] : defaultPath;
            string output = Path.GetFullPath(targetOption);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled && !scene.path.EndsWith("/TestArena.unity"))
                .Select(scene => scene.path).ToArray();
            var report = BuildPipeline.BuildPlayer(scenes, output, target, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Build failed: {report.summary.result}. Errors: {report.summary.totalErrors}");
        }
    }
}
