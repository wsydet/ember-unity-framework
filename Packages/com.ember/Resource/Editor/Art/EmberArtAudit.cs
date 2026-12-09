// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace Ember.Resource.Editor
{
    [Serializable]
    public sealed class EmberArtResourceEntry
    {
        public string path;
        public string package;
        public string guid;
        public string address;
        public string delivery;
        public string playerInclusion;
    }

    [Serializable]
    public sealed class EmberArtConsumerHit
    {
        public string path;
        public string token;
        public int line;
        public string review;
    }

    /// <summary>当前 UPM 解析包和 Assets 的只读清单；出包结论须与具体 BuildReport 合并。</summary>
    public static class EmberArtAudit
    {
        #region 外部方法
        public static List<EmberArtResourceEntry> ResourcesInventory()
        {
            var roots = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Select(p => new { name = p.name, root = p.resolvedPath })
                .Append(new { name = "project", root = UnityEngine.Application.dataPath });
            var result = new List<EmberArtResourceEntry>();
            foreach (var root in roots)
            {
                if (!Directory.Exists(root.root)) continue;
                foreach (string file in Directory.GetFiles(root.root, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Substring(root.root.Length).Replace('\\', '/');
                    if (!relative.Contains("/Resources/") || file.EndsWith(".meta", StringComparison.Ordinal) || relative.Split('/').Any(s => s.EndsWith("~", StringComparison.Ordinal) || s.StartsWith(".", StringComparison.Ordinal))) continue;
                    string path = root.name == "project" ? "Assets" + relative : "Packages/" + root.name + relative;
                    bool editor = relative.Contains("/Editor/");
                    result.Add(new EmberArtResourceEntry { path = path, package = root.name, guid = AssetDatabase.AssetPathToGUID(path), address = EmberArtRules.ResourcesAddress(path),
                        delivery = editor ? "Editor" : "ReviewRequired", playerInclusion = editor ? "Editor-excluded; runtime references must still be checked" : "Resources candidate; verify BuildReport and dependencies" });
                }
            }
            return result.OrderBy(r => r.path, StringComparer.Ordinal).ToList();
        }

        /// <summary>精确地址/GUID/路径命中只说明消费者候选，无法证明拼接、存档、服务器和外部包没有消费者。</summary>
        public static List<EmberArtConsumerHit> InspectConsumers(string assetPath)
        {
            if (!EmberArtRules.IsAssetsPath(assetPath)) throw new ArgumentException("Expected Assets path.");
            string[] tokens = new[] { assetPath, EmberArtRules.ResourcesAddress(assetPath), AssetDatabase.AssetPathToGUID(assetPath) }.Where(t => !string.IsNullOrEmpty(t)).Distinct().ToArray();
            var hits = new List<EmberArtConsumerHit>();
            string[] extensions = { ".cs", ".json", ".csv", ".tsv", ".txt", ".prefab", ".unity", ".asset", ".bui", ".bytes" };
            foreach (string path in AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/", StringComparison.Ordinal) && extensions.Contains(Path.GetExtension(p))))
            {
                string[] lines;
                try { lines = File.ReadAllLines(path, new System.Text.UTF8Encoding(false, true)); }
                catch (Exception exception) when (exception is IOException || exception is System.Text.DecoderFallbackException)
                { hits.Add(new EmberArtConsumerHit { path = path, review = "Binary/unreadable source: manual source-table and generator review required." }); continue; }
                for (int index = 0; index < lines.Length; ++index)
                    foreach (string token in tokens.Where(t => lines[index].Contains(t)))
                        hits.Add(new EmberArtConsumerHit { path = path, token = token, line = index + 1, review = "Review actual loader/field; regenerate Catalog/Binding/table data through its owner service." });
            }
            return hits;
        }
        #endregion
    }
}
