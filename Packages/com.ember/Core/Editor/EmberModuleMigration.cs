using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ember.Core.Editor
{
    internal static class EmberModuleMigration
    {
        private static readonly HashSet<string> Special = new(StringComparer.OrdinalIgnoreCase)
        {
            "Editor", "Editors", "Test", "Tests", "EditorTests", "PlayModeTests", "EditModeTests",
            "Resources", "Editor Default Resources", "Gizmos", "Plugins", "Standard Assets",
            "Pro Standard Assets", "StreamingAssets", "WebPlayerTemplates", "EditorResources",
            "Editor Default Assets", "TestAssemblies", "PlayMode", "EditMode", "WebGLTemplates"
        };

        // 只投影已证明的移动。保留实际 treeHash 以及其余差异，交由原校验处理。
        internal static void Restore(EmberTemplateBaselineManifest seal, EmberTemplateBaselineManifest candidate,
            string source)
        {
            var current = candidate.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            var missing = seal.files.Where(f => f.path.StartsWith("Game/Module/", StringComparison.Ordinal)
                && f.path.EndsWith(".cs", StringComparison.Ordinal) && f.path.Count(c => c == '/') == 3
                && !current.ContainsKey(f.path)).ToDictionary(f => f.path);
            if (missing.Count == 0) return;

            var prior = seal.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            var moves = new Dictionary<string, string>();
            foreach (var file in candidate.files)
            {
                var parts = file.path.Split('/');
                if (parts.Length != 5 || parts[0] != "Game" || parts[1] != "Module") continue;
                string old = "Game/Module/" + parts[2] + "/" + parts[4];
                if (missing.ContainsKey(old) && !prior.ContainsKey(file.path)) moves.Add(file.path, old);
            }
            if (moves.Count == 0) return;

            var before = Paths(seal);
            var after = Paths(candidate);
            var folders = new HashSet<string>();
            var restored = new HashSet<string>();
            foreach (var move in moves)
            {
                string path = move.Key, old = move.Value;
                string folder = Parent(path), module = Parent(old);
                var script = missing[old];
                if (!restored.Add(old) || after.Contains(old) || after.Contains(old + ".meta") ||
                    !seal.directories.Contains(module) || !candidate.directories.Contains(module) ||
                    !Ordinary(module.Split('/')[2]) || !Ordinary(folder.Split('/')[3]) ||
                    !candidate.directories.Contains(folder) || !ValidGuid(script.guid) ||
                    !prior.TryGetValue(old + ".meta", out var meta) || meta.guid != script.guid ||
                    !current.TryGetValue(path + ".meta", out var nextMeta) ||
                    !Same(script, current[path]) || !Same(meta, nextMeta) ||
                    CountGuid(seal, script.guid) != 2 || CountGuid(candidate, script.guid) != 2)
                    throw Invalid(path);

                if (before.Contains(folder) || before.Contains(folder + ".meta"))
                {
                    if (!seal.directories.Contains(folder) ||
                        !prior.TryGetValue(folder + ".meta", out var priorFolder) ||
                        !current.TryGetValue(folder + ".meta", out var currentFolder) || !Same(priorFolder, currentFolder) ||
                        prior.Keys.Concat(current.Keys).Any(p => p.LastIndexOf('/') >= 0 && Parent(p) == folder &&
                            (p.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase) ||
                             p.EndsWith(".asmref", StringComparison.OrdinalIgnoreCase)))) throw Invalid(folder);
                    CheckAssembly(module, prior, current);
                    CheckAssembly(module, current, prior);
                    continue;
                }
                if (!folders.Add(folder)) continue;
                string prefix = folder + "/";
                if (candidate.directories.Any(d => d.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) ||
                    candidate.files.Any(f => f.path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                        !moves.ContainsKey(f.path.EndsWith(".meta", StringComparison.Ordinal) ? f.path[..^5] : f.path)) ||
                    !current.TryGetValue(folder + ".meta", out var asset) || !ValidGuid(asset.guid) ||
                    CountGuid(seal, asset.guid) != 0 || CountGuid(candidate, asset.guid) != 1)
                    throw Invalid(folder);

                CheckFolder(source, asset, candidate.hashVersion);
                CheckAssembly(module, prior, current);
                CheckAssembly(module, current, prior);
            }

            candidate.files.RemoveAll(f => f.path.EndsWith(".meta", StringComparison.Ordinal) &&
                folders.Contains(f.path[..^5]));
            candidate.directories.RemoveAll(folders.Contains);
            foreach (var move in moves)
            {
                current[move.Key].path = move.Value;
                current[move.Key + ".meta"].path = move.Value + ".meta";
            }
            candidate.files.Sort((a, b) => StringComparer.Ordinal.Compare(a.path, b.path));
        }

        private static HashSet<string> Paths(EmberTemplateBaselineManifest manifest)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in manifest.directories.Concat(manifest.files.Select(f => f.path)))
                if (!paths.Add(path)) throw Invalid(path);
            return paths;
        }

        private static string Parent(string path) => path[..path.LastIndexOf('/')];

        private static bool Ordinary(string name) =>
            Regex.IsMatch(name, @"\A[\p{L}_][\p{L}\p{Nd}_-]*\z") && !Special.Contains(name);

        private static bool ValidGuid(string value) =>
            Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty;

        private static int CountGuid(EmberTemplateBaselineManifest manifest, string guid) =>
            manifest.files.Count(f => string.Equals(f.guid, guid, StringComparison.OrdinalIgnoreCase));

        private static bool Same(EmberTemplateBaselineFile a, EmberTemplateBaselineFile b) =>
            !string.IsNullOrEmpty(a.hash) && a.hash == b.hash && a.guid == b.guid;

        private static void CheckFolder(string source, EmberTemplateBaselineFile asset, int version)
        {
            string file = Path.Combine(source, asset.path);
            EmberTemplateTransaction.ValidatePathLinks(file);
            byte[] bytes = File.ReadAllBytes(file);
            string pattern = @"\AfileFormatVersion: 2\nguid: " + asset.guid +
                @"\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: \{\}\n  userData: *\n  assetBundleName: *\n  assetBundleVariant: *\n?\z";
            if (EmberContentHash.ComputeFile(asset.path, bytes, version) != asset.hash ||
                !Regex.IsMatch(Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n"), pattern))
                throw Invalid(asset.path);
        }

        private static void CheckAssembly(string module, Dictionary<string, EmberTemplateBaselineFile> from,
            Dictionary<string, EmberTemplateBaselineFile> to)
        {
            foreach (var pair in from)
            {
                string path = pair.Key;
                string asset = path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ? path[..^5] : path;
                if (!asset.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase) &&
                    !asset.EndsWith(".asmref", StringComparison.OrdinalIgnoreCase)) continue;
                string prefix = asset[..(asset.LastIndexOf('/') + 1)];
                if ((module + "/").StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    (!to.TryGetValue(path, out var other) || !Same(pair.Value, other)))
                    throw Invalid(path);
            }
        }

        private static InvalidDataException Invalid(string path) =>
            new InvalidDataException("模块结构迁移校验失败：" + path);
    }
}
