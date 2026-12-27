using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Ember.Core
{
    [Serializable]
    public struct EmberLegacyGameplay
    {
        public string id, guid, definitionGuid, referenceGuid;
        public EmberSceneScope scope;
    }

    /// <summary>由编辑器预检或构建清单提供。顺序为启动、示例三槽、正式三槽、额外项。</summary>
    public sealed class EmberSceneProof
    {
        public int Schema;
        public string ProjectId, ConfigGuid, Fingerprint, Token, LegacyBusinessId;
        public EmberSceneMode Mode;
        public EmberSettingsPresentation Example, Production;
        public EmberSceneModeConfig Config;
        public GameLauncher Launcher;
        public (string Key, string Guid, string Path)[] Entries;
        public string[] BuildPaths;
        public EmberLegacyGameplay[] LegacyGameplay;

        public bool IncludesLegacy(EmberSceneMode mode, string key, string guid) =>
            mode == EmberSceneMode.Production && !string.IsNullOrEmpty(LegacyBusinessId) &&
            LegacyGameplay != null && LegacyGameplay.Any(p => p.guid == guid && p.scope == EmberSceneScope.Example &&
                key == "Example.Gameplay." + p.id);
    }

    public readonly struct EmberExtraIdentity
    {
        public string Id { get; }
        public EmberSceneScope Scope { get; }
        public EmberExtraUsage Usage { get; }
        public string Path { get; }
        public string Guid { get; }
        public string Name { get; }

        internal EmberExtraIdentity(EmberSceneExtra extra, string path, string guid)
        {
            Id = extra.Id;
            Scope = extra.Scope;
            Usage = extra.Usage;
            Path = path;
            Guid = guid;
            Name = extra.Scene.SceneName;
        }

        public bool Matches(string path, string guid) =>
            (path != null || guid != null) && (path == null || Path == path) && (guid == null || Guid == guid);
    }

    public sealed class EmberSceneModeSnapshot
    {
        private readonly Dictionary<string, EmberExtraIdentity> _extras = new();
        private readonly HashSet<string> _ambiguous = new(StringComparer.OrdinalIgnoreCase);
        public EmberSceneMode Mode { get; }
        public string Fingerprint { get; }
        public string LegacyBusinessId { get; }
        public bool UsesLegacyBusiness => Mode == EmberSceneMode.Production && !string.IsNullOrEmpty(LegacyBusinessId);
        public string Main { get; }
        public string Gameplay { get; }
        public string Settings { get; }
        public EmberSettingsPresentation Presentation { get; }

        private EmberSceneModeSnapshot(EmberSceneModeConfig config, EmberSceneProof proof, HashSet<string> included)
        {
            Mode = config.Mode;
            Fingerprint = proof.Fingerprint;
            LegacyBusinessId = proof.LegacyBusinessId;
            var group = Mode == EmberSceneMode.Example ? config.Example : config.Production;
            Main = group.Main.SceneName;
            Gameplay = group.Gameplay.SceneName;
            Presentation = group.Presentation;
            Settings = Presentation == EmberSettingsPresentation.Popup ? "" : group.Settings.SceneName;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < config.Extras.Length; i++)
            {
                var extra = config.Extras[i];
                var row = proof.Entries[i + 7];
                if (!names.Add(extra.Scene.SceneName)) _ambiguous.Add(extra.Scene.SceneName);
                if (included.Contains(extra.Id))
                    _extras.Add(extra.Id, new EmberExtraIdentity(extra, row.Path, row.Guid));
            }
        }

        public bool TryResolveExtraIdentity(string id, EmberExtraUsage usage, out EmberExtraIdentity identity)
        {
            if (id != null && _extras.TryGetValue(id, out identity) && identity.Usage == usage) return true;
            identity = default;
            return false;
        }

        public bool TryGetExtra(string id, EmberExtraUsage usage, out string scene)
        {
            scene = null;
            if (!TryResolveExtraIdentity(id, usage, out var item) || _ambiguous.Contains(item.Name)) return false;
            scene = item.Name;
            return true;
        }

        internal bool Allows(EmberGameState state, string path) =>
            state is MainState ? path == Main : state is GameplayState &&
            (path == Gameplay || _extras.Values.Any(x => x.Usage == EmberExtraUsage.Gameplay && x.Name == path));

        private static bool ValidGuid(string id) => Guid.TryParseExact(id, "N", out var value) && value != Guid.Empty;
        private static bool ValidPath(string path) => path != null &&
            (path.StartsWith("Assets/", StringComparison.Ordinal) || path.StartsWith("Packages/", StringComparison.Ordinal)) &&
            path.EndsWith(".unity", StringComparison.Ordinal) && !path.Contains('\\') &&
            !path.Split('/').Any(x => x == "." || x == ".." || string.IsNullOrWhiteSpace(x)) &&
            !string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path));

        /// <summary>纯值验证。Player 传实际启用路径。编辑器真实资产与指纹由证明生产者独立核验。</summary>
        public static bool TryFreeze(EmberSceneModeConfig config, EmberSceneProof proof, string startup,
            string[] enabled, out EmberSceneModeSnapshot snapshot, out string diagnostic)
        {
            snapshot = null;
            diagnostic = "场景模式声明、版本或证明不匹配，请重新预检。";
            if (!config || proof == null || config != proof.Config || config.Schema != 1 || proof.Schema != 1 ||
                string.IsNullOrWhiteSpace(config.ProjectId) || config.ProjectId != proof.ProjectId ||
                !ValidGuid(proof.ConfigGuid) || string.IsNullOrWhiteSpace(proof.Token) ||
                string.IsNullOrWhiteSpace(proof.Fingerprint) || config.Mode != proof.Mode ||
                !Enum.IsDefined(typeof(EmberSceneMode), config.Mode) || config.Example == null || config.Production == null ||
                config.Example.Presentation != proof.Example || config.Production.Presentation != proof.Production ||
                config.Extras == null || proof.Entries?.Length != 7 + config.Extras.Length ||
                proof.Entries[0].Path != startup) return false;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var auxiliaryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { proof.ConfigGuid };
            var required = new HashSet<string>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int index = 0;
            string error = "";
            bool Check(string key, string cache, bool include, bool auxiliary = false)
            {
                var item = proof.Entries[index++];
                error = $"请重绑 {key} ({cache})，实际证明 {item.Key} {item.Path} {item.Guid}";
                if (item.Key != key || !ValidPath(item.Path) || !ValidGuid(item.Guid) || !guids.Add(item.Guid)) return false;
                var name = Path.GetFileNameWithoutExtension(item.Path);
                if ((index > 1 && name != cache) || !paths.Add(item.Path)) return false;
                if (!names.Add(name) && !(auxiliary && auxiliaryNames.Contains(name))) return false;
                if (auxiliary) auxiliaryNames.Add(name);
                if (include) required.Add(item.Path);
                return true;
            }

            bool Group(EmberSceneMode mode, EmberSceneGroup group)
            {
                error = $"{mode} 设置展示方式无效";
                bool selected = config.Mode == mode;
                return (group.Presentation == EmberSettingsPresentation.Popup ||
                        group.Presentation == EmberSettingsPresentation.Additive) &&
                    Check(mode + ".Main", group.Main.SceneName, selected) &&
                    Check(mode + ".Gameplay", group.Gameplay.SceneName, selected) &&
                    Check(mode + ".Settings", group.Settings.SceneName,
                        selected && group.Presentation == EmberSettingsPresentation.Additive);
            }

            if (!Check("Startup", null, true) || !Group(EmberSceneMode.Example, config.Example) ||
                !Group(EmberSceneMode.Production, config.Production))
            {
                diagnostic = error;
                return false;
            }
            var permissions = new Dictionary<string, EmberLegacyGameplay>(StringComparer.Ordinal);
            foreach (var item in proof.LegacyGameplay ?? Array.Empty<EmberLegacyGameplay>())
            {
                diagnostic = "旧业务关卡凭据无效：" + item.id;
                if (string.IsNullOrWhiteSpace(item.id) || !ValidGuid(item.guid) || !ValidGuid(item.definitionGuid) ||
                    !ValidGuid(item.referenceGuid) || !permissions.TryAdd(item.id, item) ||
                    string.IsNullOrEmpty(proof.LegacyBusinessId) ||
                    !proof.LegacyBusinessId.StartsWith(config.ProjectId + "/", StringComparison.Ordinal)) return false;
            }
            var included = new HashSet<string>(StringComparer.Ordinal);
            foreach (var extra in config.Extras)
            {
                diagnostic = "额外场景 ID、用途或归属无效：" + extra?.Id;
                if (extra == null || string.IsNullOrWhiteSpace(extra.Id) || extra.Id != extra.Id.Trim() ||
                    !ids.Add(extra.Id) || !Enum.IsDefined(typeof(EmberSceneScope), extra.Scope) ||
                    (extra.Usage != EmberExtraUsage.Gameplay && extra.Usage != EmberExtraUsage.Auxiliary)) return false;
                string key = $"{extra.Scope}.{extra.Usage}.{extra.Id}";
                string guid = proof.Entries[index].Guid;
                if (permissions.Remove(extra.Id, out var permit) &&
                    (permit.guid != guid || extra.Usage != EmberExtraUsage.Gameplay || permit.scope != extra.Scope)) return false;
                bool include = extra.Scope == EmberSceneScope.Shared || extra.Scope == (EmberSceneScope)config.Mode ||
                    proof.IncludesLegacy(config.Mode, key, guid);
                if (include) included.Add(extra.Id);
                if (!Check(key, extra.Scene.SceneName, include, extra.Usage == EmberExtraUsage.Auxiliary))
                {
                    diagnostic = error;
                    return false;
                }
            }
            if (permissions.Count > 0) { diagnostic = "旧业务关卡已缺失：" + permissions.Keys.First(); return false; }
            if (enabled != null || proof.BuildPaths != null)
            {
                diagnostic = "构建清单顺序、范围或短名冲突";
                if (enabled == null || proof.BuildPaths == null || !enabled.SequenceEqual(proof.BuildPaths) ||
                    enabled.FirstOrDefault() != startup) return false;
                foreach (var path in enabled)
                    if (!required.Remove(path))
                        return false;
                if (required.Count != 0) return false;
            }
            snapshot = new EmberSceneModeSnapshot(config, proof, included);
            diagnostic = null;
            return true;
        }
    }
}
