using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class Stage01ReleaseBuild
{
    public static void Run()
    {
        // Deliberately publish only the supported milestone scene, not SampleScene.
        const string folder = "Builds/Stage01-Playtest";
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory("Logs");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { DaidatsugokuSceneBuilder.ScenePath },
            locationPathName = folder + "/TOKAI2.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        string result = $"{report.summary.result}: errors={report.summary.totalErrors}, warnings={report.summary.totalWarnings}, bytes={report.summary.totalSize}, time={report.summary.totalTime}";
        File.WriteAllText("Logs/Stage01-Playtest-build.txt", result);
        Debug.Log(result);
        if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException(result);
    }
}
