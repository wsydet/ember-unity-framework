using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    [Serializable]
    internal sealed class EmberBuildState
    {
        public int schemaVersion = 1, lastSuccessfulBuildNo;
        public string lastSuccessfulAttemptId;
        public EmberBuildResult lastSuccessfulResult;
    }

    /// <summary>关键状态使用内容 guard 与同目录原子替换，不经可吞错误的偏好存储。</summary>
    internal static class EmberBuildStateStore
    {
        internal const int MAX_BUILD_NO = 2100000000;
        internal static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        internal static string SettingsPath => Path.Combine(ProjectRoot, "ProjectSettings/EmberBuildPipeline.json");
        internal static string StatePath => Path.Combine(ProjectRoot, "ProjectSettings/EmberBuildState.json");
        internal static string WorkRoot => Path.Combine(ProjectRoot, "Library/EmberBuildPipeline");

        internal static string Fingerprint(string path)
        {
            if (!File.Exists(path)) return "missing";
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
        }

        internal static string HashText(string text)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        internal static T Read<T>(string path) where T : class
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            var json = Ember.Basic.LitJson.JsonMapper.ToObject(text);
            if (json == null || !json.IsObject || !json.ContainsKey("schemaVersion") || !json["schemaVersion"].IsInt || (int)json["schemaVersion"] != 1)
                throw new FormatException("缺少或不支持 schemaVersion；保留原文件：" + path);
            string[] required = typeof(T) == typeof(EmberBuildState) ? new[] { "lastSuccessfulBuildNo" } :
                typeof(T) == typeof(EmberBuildSettings) ? new[] { "environments", "appVersion", "resourceRevision", "defaultEnvironmentId", "defaultBuildType", "outputRoot" } :
                typeof(T) == typeof(EmberBuildJournal) ? new[] { "fields", "project", "attemptId", "target", "result" } : Array.Empty<string>();
            foreach (string key in required)
                if (!json.ContainsKey(key)) throw new FormatException("配置字段缺失（" + key + "），禁止默认值覆盖：" + path);
            if (typeof(T) == typeof(EmberBuildState) && !json["lastSuccessfulBuildNo"].IsInt)
                throw new FormatException("lastSuccessfulBuildNo 必须为 Int32：" + path);
            if (typeof(T) == typeof(EmberBuildSettings))
            {
                if (!json["environments"].IsArray || !json["appVersion"].IsString || !json["resourceRevision"].IsInt ||
                    !json["defaultEnvironmentId"].IsString || !json["defaultBuildType"].IsInt || !json["outputRoot"].IsString)
                    throw new FormatException("共享构建配置字段类型错误：" + path);
                foreach (Ember.Basic.LitJson.JsonData environment in json["environments"])
                    if (environment == null || !environment.IsObject || !environment.ContainsKey("id") || !environment["id"].IsString ||
                        !environment.ContainsKey("displayName") || !environment["displayName"].IsString ||
                        !environment.ContainsKey("parameters") || !environment["parameters"].IsArray)
                        throw new FormatException("环境必须显式声明 id/displayName/parameters：" + path);
            }
            var value = JsonUtility.FromJson<T>(text);
            return value ?? throw new FormatException("无效 JSON：" + path);
        }

        internal static void Write(string path, object data, string expected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string json = JsonUtility.ToJson(data, true);
            if (Fingerprint(path) != expected) throw new IOException("文件被外部修改，请重载/合并：" + path);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
                if (Fingerprint(path) != expected) throw new IOException("写入前文件指纹变化：" + path);
                ReplaceGuarded(temporary, path, expected, json);
                if (File.ReadAllText(path, Encoding.UTF8) != json) throw new IOException("原子写入回读不一致：" + path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private static void ReplaceGuarded(string temporary, string path, string expected, string json)
        {
            for (int attempt = 0; ; attempt++)
            {
                if (Fingerprint(path) != expected) throw new IOException("替换前文件指纹变化：" + path);
                try
                {
                    if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
                    return;
                }
                catch (IOException error)
                {
                    // Windows ReplaceFile may report 1175 during transient scanner/handle contention.
                    // Reconcile a completed rename first; only retry an intact candidate and unchanged destination.
                    if (File.Exists(path) && File.ReadAllText(path, Encoding.UTF8) == json) return;
                    int code = error.HResult & 0xffff;
                    if (attempt >= 4 || !File.Exists(temporary) || Fingerprint(path) != expected ||
                        (code != 32 && code != 33 && code != 1175 && code != 1176 && code != 1177)) throw;
                    System.Threading.Thread.Sleep(20 << attempt);
                }
            }
        }

        internal static EmberBuildState LoadState(string path)
        {
            var state = File.Exists(path) ? Read<EmberBuildState>(path) : new EmberBuildState();
            if (state.schemaVersion != 1 || state.lastSuccessfulBuildNo < 0 || state.lastSuccessfulBuildNo > MAX_BUILD_NO ||
                (!string.IsNullOrEmpty(state.lastSuccessfulAttemptId) && (state.lastSuccessfulResult == null ||
                state.lastSuccessfulResult.status != "Succeeded" || state.lastSuccessfulResult.request.attemptId != state.lastSuccessfulAttemptId ||
                state.lastSuccessfulResult.committedBuildNo > state.lastSuccessfulBuildNo))) throw new FormatException("流水状态损坏：" + path);
            return state;
        }

        internal static int Next(EmberBuildState state)
        {
            if (state.lastSuccessfulBuildNo >= MAX_BUILD_NO) throw new OverflowException("BuildNo 已达到 2100000000 上限。");
            return checked(state.lastSuccessfulBuildNo + 1);
        }

        internal static void RaiseHighWater(int value)
        {
            using var projectLock = AcquireLock();
            if (EmberBuildTransaction.PendingPaths().Length != 0) throw new InvalidOperationException("先恢复待处理构建。");
            string fingerprint = Fingerprint(StatePath);
            var state = LoadState(StatePath);
            if (value < state.lastSuccessfulBuildNo || value < 0 || value > MAX_BUILD_NO) throw new ArgumentOutOfRangeException(nameof(value), "只允许提高非负高水位。");
            // 高水位并非成功记录；保留最后成功结果及其实际编号。
            state.lastSuccessfulBuildNo = value;
            Write(StatePath, state, fingerprint);
        }

        internal static FileStream AcquireLock()
        {
            Directory.CreateDirectory(WorkRoot);
            return new FileStream(Path.Combine(WorkRoot, "project.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
    }
}
