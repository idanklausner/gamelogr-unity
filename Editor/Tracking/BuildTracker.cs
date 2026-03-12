using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace GameLogr.Editor.Core
{
    public class BuildTracker : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (!PluginConfig.IsConnected || !PluginConfig.CollectBuildInfo) return;

            EventTracker.Instance.RecordEvent("build_started", null, new Dictionary<string, object>
            {
                { "target", report.summary.platform.ToString() },
                { "outputPath", report.summary.outputPath }
            });
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (!PluginConfig.IsConnected || !PluginConfig.CollectBuildInfo) return;

            var type = report.summary.result == BuildResult.Succeeded
                ? "build_succeeded"
                : "build_failed";

            EventTracker.Instance.RecordEvent(type, null, new Dictionary<string, object>
            {
                { "target", report.summary.platform.ToString() },
                { "result", report.summary.result.ToString() },
                { "totalTime", report.summary.totalTime.TotalSeconds },
                { "totalSize", report.summary.totalSize },
                { "errors", report.summary.totalErrors },
                { "warnings", report.summary.totalWarnings }
            });
        }
    }
}
