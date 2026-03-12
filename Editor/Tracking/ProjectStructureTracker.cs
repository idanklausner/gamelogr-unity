using UnityEditor;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GameLogr.Editor.Core
{
    public class ProjectStructureTracker
    {
        private bool _hasRun;
        private const int MaxFileScan = 5000;

        public void Initialize()
        {
            // Run once per session
            if (!_hasRun)
            {
                CaptureStructure();
                _hasRun = true;
            }
        }

        public void OnFileChanged(string path)
        {
            if (path.EndsWith(".asmdef") || (path.EndsWith(".cs") && !_hasRun))
            {
                CaptureStructure();
            }
        }

        private void CaptureStructure()
        {
            var assetsPath = "Assets";
            var asmDefs = new List<Dictionary<string, object>>();
            var scriptsByDir = new Dictionary<string, int>();
            int totalScripts = 0;
            int filesScanned = 0;

            // Find assembly definitions
            var asmDefGuids = AssetDatabase.FindAssets("t:AssemblyDefinitionAsset");
            foreach (var guid in asmDefGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                asmDefs.Add(new Dictionary<string, object>
                {
                    { "path", path },
                    { "name", Path.GetFileNameWithoutExtension(path) }
                });
            }

            // Count scripts by directory
            var csFiles = Directory.GetFiles(assetsPath, "*.cs", SearchOption.AllDirectories);
            foreach (var file in csFiles.Take(MaxFileScan))
            {
                filesScanned++;
                totalScripts++;
                var dir = Path.GetDirectoryName(file)?.Replace("\\", "/") ?? "";
                // Use top 2 levels
                var parts = dir.Split('/');
                var key = parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : parts[0];
                scriptsByDir.TryGetValue(key, out int c);
                scriptsByDir[key] = c + 1;
            }

            // Capture project settings info
            var projectSettings = new Dictionary<string, object>();
            if (File.Exists("ProjectSettings/ProjectSettings.asset"))
            {
                projectSettings["hasProjectSettings"] = true;
            }

            var payload = new Dictionary<string, object>
            {
                { "assemblyDefinitions", asmDefs },
                { "totalScriptCount", totalScripts },
                { "scriptsByDirectory", scriptsByDir.OrderByDescending(kv => kv.Value).Take(20).ToDictionary(kv => kv.Key, kv => (object)kv.Value) },
                { "filesScanned", filesScanned },
                { "projectSettings", projectSettings }
            };

            EventTracker.Instance.RecordEvent("assembly_info_captured", null, payload);
        }
    }
}
