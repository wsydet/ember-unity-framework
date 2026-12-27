using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.Basic.LitJson;
using Ember.Core;
using Game.Module;
using Game.PlayerData;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public sealed class HiddenObjectRecord
    {
        public string levelId;
        public int completions;
        public double bestSeconds;
        public int fewestMisclicks;
    }

    [Serializable]
    public sealed class HiddenObjectProgress
    {
        public int version = 1;
        public List<HiddenObjectRecord> records = new();
        public List<string> recentCompletions = new();
        public HiddenObjectRecord Find(string levelId) => records.Find(r => r.levelId == levelId);
        public HiddenObjectProgress Clone() => JsonMapper.ToObject<HiddenObjectProgress>(JsonMapper.ToJson(this));
        public HiddenObjectProgress WithWin(HiddenObjectSession session)
        {
            if (session.Outcome != HiddenObjectOutcome.Won) throw new InvalidOperationException("只保存实际成功结果");
            var result = Clone();
            if (result.recentCompletions.Contains(session.CompletionId)) return result;
            var record = result.Find(session.Plan.LevelId);
            if (record == null) { record = new HiddenObjectRecord { levelId = session.Plan.LevelId, bestSeconds = session.ActiveElapsedSeconds, fewestMisclicks = session.Misclicks }; result.records.Add(record); }
            record.completions = checked(record.completions + 1);
            record.bestSeconds = Math.Min(record.bestSeconds, session.ActiveElapsedSeconds);
            record.fewestMisclicks = Math.Min(record.fewestMisclicks, session.Misclicks);
            result.recentCompletions.Add(session.CompletionId);
            if (result.recentCompletions.Count > 64) result.recentCompletions.RemoveAt(0);
            return result;
        }
    }

    public sealed class HiddenObjectProgressCodec : IProgressCodec<HiddenObjectProgress>
    {
        #region 内部参数
        public string DataTypeId => "ember.hidden-object.progress";
        private readonly UTF8Encoding _utf8 = new(false, true);
        #endregion
        #region 内部方法
        private void Validate(HiddenObjectProgress progress)
        {
            if (progress == null || progress.version != 1 || progress.records == null || progress.recentCompletions == null
                || progress.records.Count > 10000 || progress.recentCompletions.Count > 64) throw new ArgumentException("进度字段/版本/容量无效");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var record in progress.records)
                if (record == null || string.IsNullOrWhiteSpace(record.levelId) || record.levelId.Length > 128 || !ids.Add(record.levelId)
                    || record.completions <= 0 || record.fewestMisclicks < 0 || !double.IsFinite(record.bestSeconds) || record.bestSeconds < 0)
                    throw new ArgumentException("进度中存在非法ID/统计或重复记录");
            if (progress.recentCompletions.Any(id => !Guid.TryParseExact(id, "N", out _)) || progress.recentCompletions.Distinct().Count() != progress.recentCompletions.Count)
                throw new ArgumentException("完成事务ID无效或重复");
        }
        #endregion
        #region 外部方法
        public EncodedProgress Encode(HiddenObjectProgress progress)
        { Validate(progress); return new EncodedProgress(_utf8.GetBytes(JsonMapper.ToJson(progress)), 1); }
        public DecodeResult<HiddenObjectProgress> Decode(ReadOnlyMemory<byte> payload, int dataVersion)
        {
            if (dataVersion != 1) return new DecodeResult<HiddenObjectProgress>(DecodeStatus.DataVersionUnsupported);
            try
            {
                var data = JsonMapper.ToObject(_utf8.GetString(payload.ToArray()));
                if (!data.IsObject || !data.ContainsKey("version") || !data["version"].IsInt || (int)data["version"] != dataVersion
                    || !data.ContainsKey("records") || !data["records"].IsArray || !data.ContainsKey("recentCompletions") || !data["recentCompletions"].IsArray)
                    throw new ArgumentException("缺少完整字段或类型错误");
                foreach (JsonData record in data["records"])
                    if (!record.IsObject || !record.ContainsKey("levelId") || !record["levelId"].IsString || !record.ContainsKey("completions") || !record["completions"].IsInt
                        || !record.ContainsKey("bestSeconds") || !(record["bestSeconds"].IsDouble || record["bestSeconds"].IsInt || record["bestSeconds"].IsLong)
                        || !record.ContainsKey("fewestMisclicks") || !record["fewestMisclicks"].IsInt) throw new ArgumentException("统计记录字段不完整");
                var result = JsonMapper.ToObject<HiddenObjectProgress>(_utf8.GetString(payload.ToArray())); Validate(result);
                return new DecodeResult<HiddenObjectProgress>(DecodeStatus.Decoded, result);
            }
            catch (Exception e) { return new DecodeResult<HiddenObjectProgress>(DecodeStatus.DecodeFailed, error: e.Message); }
        }
        #endregion
    }

    public interface IHiddenObjectUnlockPolicy
    { bool CanEnter(HiddenObjectChapters chapters, HiddenObjectProgress progress, string levelId, out string reason); }

    public sealed class HiddenObjectSequentialUnlockPolicy : IHiddenObjectUnlockPolicy
    {
        public bool CanEnter(HiddenObjectChapters chapters, HiddenObjectProgress progress, string levelId, out string reason)
        {
            bool previousComplete = true;
            foreach (var chapter in chapters.Chapters)
                foreach (var level in chapter.Levels)
                {
                    var record = progress.Find(level.Id);
                    if (level.Id == levelId) { reason = previousComplete || record != null ? "" : "先完成前一关"; return reason.Length == 0; }
                    previousComplete &= record != null;
                }
            reason = "未知关卡ID"; return false;
        }
    }

    [EmberModule(ModulePhase.Global, Enabled = true)]
    public sealed class HiddenObjectProgressModule : EmberSingleton<HiddenObjectProgressModule>, IEmberModule
    {
        #region 内部参数
        private static HiddenObjectChapters _nextChapterSource;
        private static bool _initialized;
        /// <summary>消费项目可在模块初始化之前选择自有章节；不热换当前进度/解锁链，也不改默认Resources。</summary>
        public static void ConfigureChaptersForNextInitialization(HiddenObjectChapters chapters)
        {
            if(_initialized)throw new InvalidOperationException("当前章节服务已经初始化；请在下次启动前配置");
            if(chapters!=null)chapters.Validate();_nextChapterSource=chapters;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetChapterSource(){_nextChapterSource=null;_initialized=false;}
        private readonly HiddenObjectProgressCodec _codec = new();
        private long _epoch;
        private bool _active;
        private bool _loading;
        private bool _saving;
        private bool _uncertain;
        private HiddenObjectProgress _progress;
        private HiddenObjectProgress _pending;
        private string _pendingId;
        public HiddenObjectChapters Chapters { get; private set; }
        public IHiddenObjectUnlockPolicy UnlockPolicy { get; set; } = new HiddenObjectSequentialUnlockPolicy();
        public bool IsReady => _active && _progress != null && Error.Length == 0;
        public bool IsSaving => _saving;
        public bool HasPending => _pending != null;
        public string Error { get; private set; } = "";
        public string SaveMessage { get; private set; } = "";
        public event Action Changed;
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        protected override void OnDestroy() { _initialized=false; _active = false; _epoch++; Changed = null; base.OnDestroy(); }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void OnInit()
        {
            _epoch++; _initialized=true; _active = true; _progress = null; _pending = null; _pendingId = null; Error = ""; _loading = false; _saving = false; _uncertain = false;
            Chapters = _nextChapterSource!=null?_nextChapterSource:Resources.Load<HiddenObjectChapters>("Config/HiddenObject/Chapters");_nextChapterSource=null;
            try { if (Chapters == null) throw new ArgumentException("缺少 Config/HiddenObject/Chapters"); Chapters.Validate(); }
            catch (Exception e) { Error = e.Message; }
        }
        void IEmberModule.OnDestroy() => OnDestroy();
        public void ResetModuleData() { OnDestroy(); OnInit(); }
        public HiddenObjectRecord GetRecord(string level) => _progress?.Find(level);
        public bool CanEnter(string level, out string reason)
        {
            if (!IsReady) { reason = Error.Length > 0 ? Error : "正在读取进度"; return false; }
            if (HasPending) { reason = "先保存本次结果"; return false; }
            return UnlockPolicy.CanEnter(Chapters, _progress, level, out reason);
        }
        public async UniTask LoadAsync()
        {
            if (!_active || _loading || _progress != null || Chapters == null) return;
            long epoch = _epoch; var storage = PlayerDataModule.Instance; long storageEpoch = storage.ServiceEpoch;
            _loading = true; Error = ""; Changed?.Invoke();
            try
            {
                var ready = await storage.WhenReady; await UniTask.SwitchToMainThread();
                if (!_active || epoch != _epoch || storageEpoch != storage.ServiceEpoch) return;
                if (!ready.Succeeded) throw new InvalidOperationException("存档准备失败：" + ready.Status + " " + ready.Error);
                var read = await storage.ReadAsync(0, _codec).Completion; await UniTask.SwitchToMainThread();
                if (!_active || epoch != _epoch || storageEpoch != storage.ServiceEpoch) return;
                if (read.Status == ReadStatus.NotFound) _progress = new HiddenObjectProgress();
                else if (read.Succeeded) _progress = read.Progress;
                else throw new InvalidOperationException("读取失败，未重置旧档：" + read.Status + " " + read.Error);
                EmberDebug.LogData("Game.HiddenObject", "progress loaded " + read.Status + " records=" + _progress.records.Count);
            }
            catch (Exception e) { if (_active && epoch == _epoch) Error = e.Message; }
            finally { if (_active && epoch == _epoch) { _loading = false; Changed?.Invoke(); } }
        }
        public async UniTask SaveWinAsync(HiddenObjectSession session)
        {
            if (!_active || _progress == null || _saving || _uncertain || session.Outcome != HiddenObjectOutcome.Won) return;
            if (_pending == null && _progress.recentCompletions.Contains(session.CompletionId)) { SaveMessage = "已保存"; Changed?.Invoke(); return; }
            if (_pending != null && _pendingId != session.CompletionId) return;
            _pending ??= _progress.WithWin(session); _pendingId = session.CompletionId;
            _saving = true; SaveMessage = "保存中…"; Changed?.Invoke();
            long epoch = _epoch; var storage = PlayerDataModule.Instance; long storageEpoch = storage.ServiceEpoch;
            try
            {
                var operation = storage.SaveAsync(0, _pending, new SaveSummary("寻物进度", session.Plan.LevelId), _codec);
                var saved = await operation.Completion; await UniTask.SwitchToMainThread();
                if (!_active || epoch != _epoch || storageEpoch != storage.ServiceEpoch) return;
                storage.AcknowledgeResults(new[] { operation.Context.RequestId });
                if (saved.Succeeded)
                {
                    _progress = _pending; _pending = null; _pendingId = null; SaveMessage = "已保存";
                    EmberDebug.LogData("Game.HiddenObject", "save committed level=" + session.Plan.LevelId + " completion=" + session.CompletionId + " commit=" + saved.CommitId
                        + " activeSeconds=" + session.ActiveElapsedSeconds.ToString("F3") + " misclicks=" + session.Misclicks + " count=" + _progress.Find(session.Plan.LevelId).completions);
                }
                else { _uncertain = saved.Status == SaveStatus.CommitUncertain; SaveMessage = "保存失败：" + saved.Status + (_uncertain ? "；提交状态不明，请重启后核对" : "，请重试"); }
            }
            catch (Exception e) { if (_active && epoch == _epoch) SaveMessage = "保存失败：" + e.Message; }
            finally { if (_active && epoch == _epoch) { _saving = false; Changed?.Invoke(); } }
        }
        public async UniTask QuitAsync()
        {
            if (_saving || HasPending) return;
            var storage = PlayerDataModule.Instance;
            if (storage.State == SaveServiceState.Ready)
            {
                var ticket = storage.BeginDrain(); var drain = await storage.DrainAsync(ticket); await UniTask.SwitchToMainThread();
                var results = storage.GetUnacknowledgedSaveResults();
                if (results.Count > 0) storage.AcknowledgeResults(results.Select(r => r.Context.RequestId).ToArray());
                await storage.StopAsync(); await UniTask.SwitchToMainThread();
            }
            GameLauncher.Instance.Quit();
        }
        #endregion
    }

    public static class HiddenObjectProfile
    {
        #region 内部方法
        public static bool Example { get; private set; }
        public static string SettingsKey(string key) => (Example ? "Example." : "") + "HiddenObject.Settings." + key;

        public static void Initialize(bool example, Action initialize)
        {
            var args = UnityEngine.Debug.isDebugBuild || Application.isEditor
                ? Environment.GetCommandLineArgs() : Array.Empty<string>();
            InitializeStorage(PlayerDataModule.Instance, example, Application.persistentDataPath, args, initialize);
        }

        private static void InitializeStorage(PlayerDataModule storage, bool example, string persistentRoot,
            string[] args, Action initialize)
        {
            var root = ResolveRoot(example, persistentRoot, args);
            bool previous = Example;
            Example = example;
            try
            {
                if (root == null) initialize();
                else storage.WithDefaultConfiguration(root, initialize);
            }
            catch
            {
                Example = previous;
                throw;
            }
        }

        private static string ResolveRoot(bool example, string persistentRoot, string[] args)
        {
            string dataRoot = example ? Path.Combine(persistentRoot, "HiddenObjectExample") : persistentRoot;
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] != "-hiddenObjectProfile") continue;
                string profile = args[i + 1];
                if (profile.Length is < 1 or > 48 || profile.Any(c => !((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')))
                    throw new ArgumentException("hiddenObjectProfile只接受1~48个小写字母/数字/横线");
                string root = Path.Combine(dataRoot, "Profiles", profile);
                EmberDebug.LogInit("Game.HiddenObject", "profile=" + profile + " persistentRoot=" + root);
                return root;
            }
            return example ? dataRoot : null;
        }
        #endregion
    }
}
