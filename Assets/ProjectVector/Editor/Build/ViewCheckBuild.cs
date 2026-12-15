#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ViewCheckBuild
{
    public static void Build()
    {
        var args=Environment.GetCommandLineArgs();
        var index=Array.IndexOf(args,"-viewBuildDir");
        if(!Application.isBatchMode || index<0) throw new InvalidOperationException("Missing build destination");
        var path=Path.GetFullPath(args[index+1]);
        if(Directory.Exists(path)) throw new IOException("Use a fresh build directory");
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
            locationPathName=Path.Combine(path,"ProjectVector.exe"),
            target=BuildTarget.StandaloneWindows64,
            extraScriptingDefines=new[]{"VECTOR_VIEW_CHECK"},
            options=BuildOptions.None
        });
        Debug.Log($"VIEWS BUILD {report.summary.result} bytes={report.summary.totalSize} errors={report.summary.totalErrors}");
        if(report.summary.result!=BuildResult.Succeeded)throw new Exception("Player build failed");
    }
}
#endif
