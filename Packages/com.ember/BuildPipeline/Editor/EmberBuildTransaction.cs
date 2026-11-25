using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Ember.BuildPipeline.Editor
{
    [Serializable]
    internal sealed class EmberBuildField
    {
        public string name, original, applied;
        public bool restored;
    }

    [Serializable]
    internal sealed class EmberBuildJournal
    {
        public int schemaVersion = 1;
        public string project, attemptId, profileGuid, profilePath, target, phase, owner;
        public string profileContentHash, platformContentHash, profileFileFingerprint;
        public bool profileWasDirty, platformWasDirty;
        public int profilePersistenceVersion;
        public string profileInvariantHash;
        public string profileRawInvariantHash;
        public bool profileHasPlayerOverride, profilePlayerWasDirty;
        public List<EmberBuildField> fields = new();
        public EmberBuildResult result;
    }

    internal interface IEmberBuildFields
    {
        string Read(string name);
        void Write(string name, string value);
    }

    internal sealed class EmberUnityBuildFields : IEmberBuildFields
    {
        public string Read(string name)
        {
            return name switch
            {
                "bundleVersion" => PlayerSettings.bundleVersion,
                "androidCode" => PlayerSettings.Android.bundleVersionCode.ToString(CultureInfo.InvariantCulture),
                "appBundle" => EditorUserBuildSettings.buildAppBundle.ToString(),
                "development" => EditorUserBuildSettings.development.ToString(),
                "debugging" => EditorUserBuildSettings.allowDebugging.ToString(),
                "profiler" => EditorUserBuildSettings.connectProfiler.ToString(),
                "deep" => EditorUserBuildSettings.buildWithDeepProfilingSupport.ToString(),
                "waitDebugger" => EditorUserBuildSettings.waitForManagedDebugger.ToString(),
                _ => throw new ArgumentException("未知恢复字段：" + name)
            };
        }

        public void Write(string name, string value)
        {
            switch (name)
            {
                case "bundleVersion": PlayerSettings.bundleVersion = value; break;
                case "androidCode": PlayerSettings.Android.bundleVersionCode = int.Parse(value, CultureInfo.InvariantCulture); break;
                case "appBundle": EditorUserBuildSettings.buildAppBundle = bool.Parse(value); break;
                case "development": EditorUserBuildSettings.development = bool.Parse(value); break;
                case "debugging": EditorUserBuildSettings.allowDebugging = bool.Parse(value); break;
                case "profiler": EditorUserBuildSettings.connectProfiler = bool.Parse(value); break;
                case "deep": EditorUserBuildSettings.buildWithDeepProfilingSupport = bool.Parse(value); break;
                case "waitDebugger": EditorUserBuildSettings.waitForManagedDebugger = bool.Parse(value); break;
                default: throw new ArgumentException("未知恢复字段：" + name);
            }
        }
    }

    /// <summary>每个字段独立恢复；未知第三值保持现场。日志写失败阻止下一次 mutation。</summary>
    internal sealed class EmberBuildTransaction
    {
        #region 内部参数
        private readonly string _path;
        private readonly IEmberBuildFields _fields;
        private string _fingerprint;
        internal readonly EmberBuildJournal Journal;
        #endregion

        #region 外部方法
        internal EmberBuildTransaction(string path, EmberBuildJournal journal, IEmberBuildFields fields, bool existing = false)
        {
            _path = path; Journal = journal; _fields = fields;
            _fingerprint = EmberBuildStateStore.Fingerprint(path);
            if (!existing && _fingerprint != "missing") throw new IOException("恢复日志已存在。");
        }

        internal static EmberBuildTransaction Snapshot(EmberBuildRequest request, EmberBuildResult result)
        {
            var journal = new EmberBuildJournal
            {
                project = EmberBuildStateStore.ProjectRoot, attemptId = request.attemptId, profileGuid = request.profileGuid,
                profilePath = request.profilePath, target = request.target.ToString(), phase = "Snapshot",
                owner = System.Diagnostics.Process.GetCurrentProcess().Id + "/" + Guid.NewGuid().ToString("N"), result = result
            };
            var transaction = new EmberBuildTransaction(Path.Combine(request.workDirectory, "journal.json"), journal, new EmberUnityBuildFields());
            transaction.Add("bundleVersion", request.info.appVersion);
            transaction.Add("development", (request.info.buildType == EmberBuildType.Dev).ToString());
            transaction.Add("debugging", request.scriptDebugging.ToString());
            transaction.Add("profiler", request.profiler.ToString());
            transaction.Add("deep", request.deepProfiling.ToString());
            transaction.Add("waitDebugger", false.ToString());
            if (request.target == BuildTarget.Android)
            { transaction.Add("androidCode", request.info.buildNo.ToString(CultureInfo.InvariantCulture)); transaction.Add("appBundle", request.appBundle.ToString()); }
            var profile = BuildProfile.GetActiveBuildProfile();
            if (profile) EmberBuildProfilePersistence.Snapshot(profile, journal);
            transaction.Save();
            return transaction;
        }

        internal void Add(string name, string applied) => Journal.fields.Add(new EmberBuildField { name = name, original = _fields.Read(name), applied = applied });

        internal void Save()
        {
            EmberBuildStateStore.Write(_path, Journal, _fingerprint);
            _fingerprint = EmberBuildStateStore.Fingerprint(_path);
        }

        internal void Apply()
        {
            Journal.phase = "Applying"; Save();
            if (!string.IsNullOrEmpty(Journal.profilePath)) EmberBuildProfilePersistence.Validate(Journal);
            foreach (var field in Journal.fields)
            {
                if (_fields.Read(field.name) != field.original) throw new InvalidOperationException("应用前字段变化：" + field.name);
                _fields.Write(field.name, field.applied);
                if (_fields.Read(field.name) != field.applied) throw new InvalidOperationException("公开 API 无法投影 Profile 字段：" + field.name + "，请先在 Unity 对齐此值。");
                Save();
            }
            Journal.phase = "Applied"; Save();
        }

        internal string[] Restore(bool validateContext = true)
        {
            var errors = new List<string>();
            if (validateContext)
            {
                var profile = BuildProfile.GetActiveBuildProfile();
                string path = profile ? AssetDatabase.GetAssetPath(profile) : "";
                if (Journal.project != EmberBuildStateStore.ProjectRoot || path != Journal.profilePath ||
                    (!string.IsNullOrEmpty(path) && AssetDatabase.AssetPathToGUID(path) != Journal.profileGuid) ||
                    EditorUserBuildSettings.activeBuildTarget.ToString() != Journal.target)
                    return new[] { "恢复上下文的项目/Profile/目标不同；不自动切换，请先回到原活动配置。" };
                try { EmberBuildProfilePersistence.Validate(Journal); }
                catch (Exception error) { return new[] { error.ToString() }; }
            }
            // 保持快照顺序：development 先于附属调试位恢复，避免 Unity 的联动设置覆盖。
            foreach (var field in Journal.fields)
            {
                try
                {
                    string current = _fields.Read(field.name);
                    if (current != field.original)
                    {
                        if (current != field.applied) throw new InvalidOperationException("第三值冲突，保留现场：" + field.name + " = " + current);
                        _fields.Write(field.name, field.original);
                    }
                    if (_fields.Read(field.name) != field.original) throw new InvalidOperationException("恢复回读失败：" + field.name);
                    field.restored = true;
                    Save();
                }
                catch (Exception error) { errors.Add(error.ToString()); }
            }
            if (validateContext && errors.Count == 0 && !string.IsNullOrEmpty(Journal.profilePath))
            {
                try
                {
                    EmberBuildProfilePersistence.Finish(Journal, Save);
                }
                catch (Exception error) { errors.Add(error.ToString()); }
            }
            Journal.phase = errors.Count == 0 ? "Restored" : "RecoveryRequired";
            try { Save(); } catch (Exception error) { errors.Add(error.ToString()); }
            return errors.ToArray();
        }

        internal void Complete()
        {
            if (Journal.fields.Exists(f => !f.restored)) throw new InvalidOperationException("仍有字段未恢复。");
            if (EmberBuildStateStore.Fingerprint(_path) != _fingerprint) throw new IOException("日志外部漂移，保留恢复记录。");
            File.Delete(_path);
        }

        internal static string[] PendingPaths()
        {
            string root = Path.Combine(EmberBuildStateStore.WorkRoot, "attempts");
            return Directory.Exists(root) ? Directory.GetDirectories(root).SelectJournalPaths() : Array.Empty<string>();
        }

        internal static void Recover(string path)
        {
            if (UnityEditor.BuildPipeline.isBuildingPlayer || EmberBuildRunner.IsRunning) throw new InvalidOperationException("构建 owner 仍活动。");
            using var projectLock = EmberBuildStateStore.AcquireLock();
            if (Array.IndexOf(PendingPaths(), path) < 0) throw new IOException("只允许恢复本系统精确目录内的日志。");
            var journal = EmberBuildStateStore.Read<EmberBuildJournal>(path);
            if (journal.schemaVersion != 1 || journal.fields == null || journal.result == null) throw new FormatException("恢复日志损坏，保留现场：" + path);
            var transaction = new EmberBuildTransaction(path, journal, new EmberUnityBuildFields(), true);
            string[] errors = transaction.Restore();
            journal.result.restorationErrors = errors;
            journal.result.recoveryRequired = errors.Length != 0;
            if (errors.Length != 0) { transaction.Save(); throw new InvalidOperationException(string.Join("\n", errors)); }
            var state = EmberBuildStateStore.LoadState(EmberBuildStateStore.StatePath);
            var result = state.lastSuccessfulAttemptId == journal.attemptId ? state.lastSuccessfulResult : journal.result;
            if (state.lastSuccessfulAttemptId != journal.attemptId)
            { result.status = "Failed"; result.errors = new[] { "构建中断后恢复完成；不自动重放/补提交。" }; result.endedUtc = DateTime.UtcNow.ToString("O"); }
            EmberBuildRunner.Mirror(result);
            transaction.Complete();
        }
        #endregion
    }

    internal static class EmberBuildJournalPaths
    {
        internal static string[] SelectJournalPaths(this string[] directories)
        {
            var paths = new List<string>();
            foreach (string directory in directories)
                if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(directory), "^[0-9a-f]{32}$"))
                { string path = Path.Combine(directory, "journal.json"); if (File.Exists(path)) paths.Add(path); }
            return paths.ToArray();
        }
    }
}
