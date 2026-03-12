using UnityEditor;
using UnityEditor.Compilation;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;

namespace GameLogr.Editor.Core
{
    public class CompilationTracker
    {
        private Stopwatch _stopwatch;
        private int _assemblyCount;

        public void Initialize()
        {
            CompilationPipeline.compilationStarted += OnCompilationStarted;
            CompilationPipeline.compilationFinished += OnCompilationFinished;
        }

        public void Shutdown()
        {
            CompilationPipeline.compilationStarted -= OnCompilationStarted;
            CompilationPipeline.compilationFinished -= OnCompilationFinished;
        }

        private void OnCompilationStarted(object context)
        {
            _stopwatch = Stopwatch.StartNew();
            _assemblyCount = CompilationPipeline.GetAssemblies().Length;
        }

        private void OnCompilationFinished(object context)
        {
            if (_stopwatch == null) return;
            _stopwatch.Stop();

            var assemblies = CompilationPipeline.GetAssemblies();
            int errorCount = 0;
            var firstErrors = new List<string>();

            // We can't directly get errors from the callback, but we can check
            // the Unity console log for compilation errors
            var payload = new Dictionary<string, object>
            {
                { "durationMs", _stopwatch.ElapsedMilliseconds },
                { "assemblyCount", _assemblyCount },
                { "success", errorCount == 0 },
                { "errorCount", errorCount }
            };

            if (firstErrors.Count > 0)
            {
                payload["firstErrors"] = firstErrors.Take(3).ToArray();
            }

            EventTracker.Instance.RecordEvent("compilation_completed", null, payload);

            _stopwatch = null;
        }
    }
}
