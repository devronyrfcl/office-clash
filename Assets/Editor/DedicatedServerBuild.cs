#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class DedicatedServerBuild
{
    [MenuItem("Office Clash/Build Linux Dedicated Server")]
    public static void BuildLinux()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64))
            throw new InvalidOperationException("Install the Linux build support module in Unity Hub first.");
        string output = Path.GetFullPath("Builds/DedicatedServer/OfficeClashServer.x86_64");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var options = new BuildPlayerOptions {
            scenes = new[] { "Assets/Scenes/Office.unity", "Assets/Scenes/MainMenu.unity" },
            locationPathName = output,
            target = BuildTarget.StandaloneLinux64,
            targetGroup = BuildTargetGroup.Standalone,
            subtarget = (int)StandaloneBuildSubtarget.Server,
            extraScriptingDefines = new[] { "ENABLE_PLAYFABSERVER_API" },
            options = BuildOptions.None
        };
        BuildReport result = BuildPipeline.BuildPlayer(options);
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Dedicated server build failed: " + result.summary.result);
        Debug.Log("Dedicated server built: " + output);
    }
}
#endif
