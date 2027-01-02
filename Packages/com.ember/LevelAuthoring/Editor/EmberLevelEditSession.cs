using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>工作台与制作 Game 共享。所有输入在预览时冻结，拒绝操作抛出可供界面展示的异常。</summary>
    public sealed class EmberLevelEditSession : IDisposable
    {
        #region 内部参数
        private enum ActionKind { Edit, Import, Apply, History, Copy, Discard }
        private sealed class Pending
        {
            internal ActionKind kind;
            internal Command command;
            internal string digest, slot, draftBody, editJson, commandHash;
            internal Draft basis;
            internal bool unchanged;
            internal byte[] exchange;
            internal ImportMode mode;
            internal int direction;
            internal Draft next;
            internal Impact impact;
            internal SourceSnapshot source;
            internal IApplyBatch batch;
            internal List<ApplyTransaction.Item> items = new();
        }

        private static readonly Dictionary<string,EmberLevelEditSession> Sessions = new();
        private static bool _busy;
        internal static bool InTransaction => _busy;
        private static Action _afterSerial;
        private readonly IEmberLevelEditProvider _provider;
        private readonly RoomKey _key;
        private readonly string _path;
        private Dictionary<Plan,Pending> _pending = new();
        private object _ticketOwner = new();
        private Draft _draft;
        private Scope _scope = new();
        private string _stamp;
        private int _savedBytes;
        private long _expandedBytes;
        public string CapacityWarning => _savedBytes>=18*1024*1024 || _expandedBytes>=EmberDraftBlock.EXPANDED_LIMIT*3/4
            ? $"草稿容量预警 · 文件 {_savedBytes/1048576f:F1}/32 MiB · 历史展开 {_expandedBytes/1048576f:F1}/128 MiB。建议先导出含历史副本。"
            : "";
        private string _publishedFileId;
        private bool _disposed;
        // 只复用私有规范化副本。每轮仍读取提供者全文并对全部文件独立取戳。
        private string _makingJson, _makingHash;
        private SourceSnapshot _makingSnapshot, _makingInput;
        // 编辑读取独立于制作周期。缓存不交给规则、适配器或悬停回调。
        private SourceSnapshot _editSnapshot, _editInput;

        // 只在同步 Game 主机调用栈内传递。跨帧回调、其他窗口和普通 Play 无法自行建立。
        [ThreadStatic] private static EmberLevelEditSession _host;
        internal static bool Playing => UnityEditor.EditorApplication.isPlaying ||
            UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active;
        internal bool HasHost => !Playing || ReferenceEquals(_host,this);
        internal readonly struct HostScope : IDisposable
        {
            private readonly EmberLevelEditSession _previous;
            internal HostScope(EmberLevelEditSession edit) { _previous=_host; _host=edit; }
            public void Dispose() => _host=_previous;
        }

        internal void RequireHost()
        {
            if (_disposed) throw new InvalidOperationException("编辑会话已关闭或窗口已重建");
            if (!HasHost) throw new InvalidOperationException("仅当前制作 Game 可访问此草稿");
        }
        private ITrialReplica _replica;
        private Func<bool> _lease;
        /// <summary>订阅仅随本代编辑引用存活。面板重绑后需从 Current.Edit 重新订阅。</summary>
        public event Action<Impact> Changed;
        public long Version => _draft.version;
        public int Cursor => _draft.cursor;
        public int HistoryCount => _draft.history.Length;
        public RoomKey Key => Codec.Copy(_key);
        public string Slot => _draft.slot;
        public Scope CurrentScope { get { RequireHost(); return Codec.Copy(_scope); } }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static T Serial<T>(Func<T> work)
        {
            if (_busy) throw new InvalidOperationException("关卡编辑回调不可重入");
            _busy = true;
            try { return work(); }
            finally
            {
                _busy = false;
                var pending=_afterSerial;
                _afterSerial=null;
                pending?.Invoke();
            }
        }

        internal static bool DeferWhileBusy(Action action)
        {
            if (!_busy) return false;
            _afterSerial-=action;
            _afterSerial+=action;
            return true;
        }

        private static IEmberLevelEditProvider Resolve(RoomKey key)
        {
            if (typeof(RoomKey).GetFields().Any(f => string.IsNullOrWhiteSpace((string)f.GetValue(key))))
                throw new InvalidDataException("房间身份不完整");
            string content = key.contentGuidOrPath;
            if (!Guid.TryParseExact(content,"N",out _))
            {
                ApplyTransaction.CheckPath(content);
                if (!content.StartsWith("Assets/",StringComparison.Ordinal) || content.Contains('\\'))
                    throw new InvalidDataException("需要完整内容路径或 GUID");
            }
            return EmberLevelAdapters.Get(key.adapterId) as IEmberLevelEditProvider
                ?? throw new InvalidOperationException("当前适配器不支持编辑或已停用 " + key.adapterId);
        }

        private SourceSnapshot Read(RoomKey key,bool making=false,bool editing=false)
        {
            using (EmberWorkspaceTiming.Measure("Read.Resolve"))
                if (_disposed || Resolve(key) != _provider) throw new InvalidOperationException("会话或适配器已失效");
            using var timing=EmberWorkspaceTiming.Measure("Session.Read");
            SourceSnapshot supplied;
            RoomKey input;
            using (EmberWorkspaceTiming.Measure("Source.Key")) input=Codec.Copy(key);
            using (EmberWorkspaceTiming.Measure("Provider.Read")) supplied=_provider.Read(input);
            SourceSnapshot reused=null;
            if (editing && _editSnapshot!=null)
                using (EmberWorkspaceTiming.Measure("Edit.SourceMatch"))
                    if (Codec.ExactSource(supplied,_editInput)) reused=_editSnapshot.ComparisonCopy();
            bool exact=false;
            if (making && _makingInput!=null)
                using (EmberWorkspaceTiming.Measure("Source.Exact")) exact=Codec.ExactSource(supplied,_makingInput);
            string json=_makingJson;
            if (!exact && reused==null)
                using (EmberWorkspaceTiming.Measure("Source.Serialize")) json=Codec.Json(supplied);
            bool same=making && _makingSnapshot!=null && json==_makingJson;
            SourceSnapshot source;
            using (EmberWorkspaceTiming.Measure("Source.Copy")) source=reused??(same?_makingSnapshot:Codec.Parse<SourceSnapshot>(json));
            if (source == null || !Codec.Equal(source.key,key) || string.IsNullOrWhiteSpace(source.fingerprint)
                || string.IsNullOrWhiteSpace(source.lineage) || string.IsNullOrWhiteSpace(source.dependencies)
                || string.IsNullOrWhiteSpace(source.geometryVersion)) throw new InvalidDataException("来源身份或依赖不符");
            if (!same) Changes.Validate(source.document);
            foreach (var file in source.files)
                if (ApplyTransaction.Stamp(file.path) != file.rawHash || string.IsNullOrEmpty(file.memoryHash))
                    throw new IOException("文件或内存摘要失效 " + file.path);
            if (editing && reused==null)
            {
                using var freeze=EmberWorkspaceTiming.Measure("Edit.SourceFreeze");
                var raw=supplied.ComparisonCopy();
                _editSnapshot=raw==null?null:source.ComparisonCopy();
                _editInput=raw;
            }
            if (making && !exact)
            {
                // 仅当原始值逐字段与解析值一致时共用私有副本。JSON 可将 null 规范化成空串。
                SourceSnapshot comparison;
                using (EmberWorkspaceTiming.Measure("Source.Freeze"))
                    comparison=Codec.ExactSource(supplied,source)?source:supplied.ComparisonCopy();
                if (!same)
                    using (EmberWorkspaceTiming.Measure("Source.Hash")) _makingHash=Codec.Hash(source);
                _makingInput=comparison;
                _makingSnapshot=source;
                _makingJson=json;
            }
            return source;
        }

        private EmberLevelEditSession(RoomKey key, string slot, string path)
        {
            _key = Codec.Copy(key);
            _provider = Resolve(_key);
            _path = path;
            var live = Read(_key);
            var raw = ApplyTransaction.Read(path);
            _stamp = Codec.HashBytes(raw);
            _draft = raw == null ? Draft.Start(live,slot) : Codec.Unpack<Draft>(raw);
            _draft.Validate(_key);
            _savedBytes = raw?.Length ?? 0;
            _expandedBytes = _draft.ExpandedBytes;
            if (Slot != slot) throw new InvalidDataException("槽身份不同");
            Compatible(_draft,live);
        }

        private static void Compatible(Draft draft, SourceSnapshot source)
        {
            if (draft.lineage != source.lineage || draft.dependencies != source.dependencies ||
                draft.geometryVersion != source.geometryVersion) throw new InvalidDataException("共同祖先或依赖版本不同，保留原件");
        }

        private void Gate(bool formal)
        {
            using var timing=EmberWorkspaceTiming.Measure("Session.Gate");
            RequireHost();
            using (EmberWorkspaceTiming.Measure("Gate.Ready")) ApplyTransaction.Ready();
            using (EmberWorkspaceTiming.Measure("Gate.Resolve"))
                if (_disposed || Resolve(_key) != _provider) throw new InvalidOperationException("会话或适配器已失效");
            if (Playing)
            {
                if (formal || _replica == null || _lease?.Invoke() != true) throw new InvalidOperationException("没有有效制作授权");
            }
            else using (EmberWorkspaceTiming.Measure("Gate.Write")) EmberLevelAccess.RequireWrite();
            if (_stamp != ApplyTransaction.Stamp(_path)) throw new IOException("本地草稿原文已变化，请重开");
        }

        private static void RequireFree(RoomKey key, string slot)
        {
            string path = EmberLevelDraftStore.DraftPath(key,slot);
            ApplyTransaction.CheckPath(path);
            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(slot) || File.Exists(directory)
                || Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
                throw new IOException("目标槽已有草稿、备份或临时件");
        }

        internal EmberObjectContext FragmentContext(bool save=true)
        {
            Gate(save);
            var context=new EmberObjectContext(_provider,_key,Slot);
            if (context.Fragments==null) throw new InvalidOperationException("未登记蓝图能力");
            return context;
        }

        internal IEmberAppearanceSource AppearanceSource()
        {
            Gate(true);
            return _provider as IEmberAppearanceSource ?? throw new InvalidOperationException("未提供表现映射");
        }

        internal Dictionary<string,Document> AppearanceDocuments(RoomKey room,RoomKey[] rooms,out Scope scope,out string stamp)
        {
            var source=Read(room);
            if (source.references.Any(k=>!rooms.Any(r=>Codec.Equal(k,r)))) throw new IOException("缺少关联放置 "+room.roomId);
            if (source.files.Any(x=>x.dirty)) throw new IOException("来源未保存 "+room.roomId);
            string path=EmberLevelDraftStore.DraftPath(room,Slot);
            var raw=ApplyTransaction.Read(path);
            var draft=raw==null?Draft.Start(source,Slot):Codec.Unpack<Draft>(raw);
            draft.Validate(room);
            Compatible(draft,source);
            if (draft.slot!=Slot) throw new InvalidDataException("槽身份不符");
            scope=new Scope();
            if (Sessions.TryGetValue(path,out var open))
            {
                open.Gate(true);
                scope=open.CurrentScope;
                draft=open._draft;
            }
            stamp=Codec.Hash(source)+Codec.HashBytes(raw)+Codec.Hash(draft);
            return new Dictionary<string,Document> {["来源"]=source.document,["已应用"]=draft.applied,["工作稿"]=draft.current};
        }

        private Document Edit(Command command)
        {
            if (command.expectedVersion != Version) throw new InvalidOperationException("过期版本 " + Version);
            if (!(command.snap >= 0 && command.snap <= 1000000)) throw new InvalidDataException("吸附步长无效");
            using var timing=EmberWorkspaceTiming.Measure("Session.Edit");
            var candidate = command.kind == "replace" ? command.candidate?.CloneSnapshot() : _draft.current.CloneSnapshot();
            if (candidate == null) throw new InvalidDataException("缺少候选");
            if (command.kind == "move") Selection.Move(candidate,command,_scope);
            var rules = new EmberObjectContext(_provider,_key,Slot).Rules();
            foreach (var rule in rules) rule.Expand(_draft.current.CloneSnapshot(),command.CloneFrozen(),candidate);
            foreach (var rule in rules) rule.Resolve(candidate);
            if (rules.Any(r=>r is EmberFragmentPlacement))
                EmberFragmentPlacement.CheckCommand(_draft.current,candidate,command);
            return candidate.Copy();
        }

        private void PrepareTargets(Pending p, Document after)
        {
            p.batch = _provider.Prepare(Codec.Copy(p.source),after.Copy(),Codec.Copy(p.impact))
                ?? throw new InvalidOperationException("适配器不支持可恢复应用");
            var targets = p.batch.Targets;
            if (targets.Count(t => Codec.Equal(t.key,_key)) != 1 ||
                targets.GroupBy(t => Codec.Hash(t.key)).Any(g => g.Count() != 1)) throw new InvalidDataException("应用目标重复或缺失");
            var stamps = new List<string>();
            foreach (var target in targets)
            {
                var source = Read(target.key);
                if (Codec.Equal(target.key,_key) && (!Codec.Equal(after,target.after) || !Codec.Equal(source,p.source)))
                    throw new InvalidOperationException("提供者目标已变化");
                if (target.paths.Length == 0 || source.files.Any(f => f.dirty)) throw new IOException("空目标或内存未保存 " + target.key.roomId);
                if (!(_provider is IEmberLevelRecovery recovery) || target.paths.Any(path => !recovery.Owns(Codec.Copy(target.key),path)))
                    throw new IOException("缺少受影响文件的恢复登记 " + target.key.roomId);
                var impact = Changes.Inspect(_provider,target.key,_scope,source.document,source.document,target.after,true,slot:Slot);
                stamps.Add(Codec.Hash(source) + Codec.Hash(target.after) + Codec.Hash(impact) + new EmberObjectContext(_provider,target.key,Slot).Stamp);
                foreach (string path in target.paths.OrderBy(x => x,StringComparer.Ordinal))
                {
                    var file = source.files.Single(f => f.path == path);
                    var item = ApplyTransaction.Stage(target.key,path,file.rawHash,p.batch.Stage(path));
                    p.items.Add(item);
                    stamps.Add(item.after);
                }
            }
            p.impact.files = p.items.Select(i => i.path).ToArray();
            p.impact.affectedRooms = targets.Select(t => Codec.Copy(t.key)).ToArray();
            p.digest = string.Concat(stamps);
        }

        private void Inspect(Pending p,Document before,Document after)
        {
            bool apply=p.kind==ActionKind.Apply;
            var live=p.source.document;
            if (!apply && p.kind != ActionKind.Discard)
            {
                // 提前定位现场同字段外改或删除，保留双方值。
                // 来源逐字段相同则三方合并结果就是候选，紧接着由 Inspect 校验。
                if (!Codec.Equal(_draft.applied,live)) Merge.Three(_draft.applied,after,live);
            }
            var restored = p.kind==ActionKind.History ? after : p.kind==ActionKind.Copy ? _draft.current : null;
            p.impact = Changes.Inspect(_provider,_key,_scope,live,before,after,apply,p.command?.visualOnly == true,Slot,restored,
                external:p.kind==ActionKind.Import);
            if (p.command?.kind==EmberTerrainProjection.COMMAND)
            {
                var terrain=new EmberObjectContext(_provider,_key,Slot).Terrain;
                if (terrain==null || Playing && !terrain.Policy.Making) throw new InvalidOperationException("地形工具不可用");
                terrain.Verify(before,after,p.command,p.impact);
            }
        }

        // 悬停和确认重跑规则、保护与冲突检查。仅签发票据时构建完整历史。
        private Document CheckEdit(Pending p,Func<SourceSnapshot,bool> matches=null)
        {
            Gate(false);
            p.source=Read(_key,editing:true);
            Compatible(_draft,p.source);
            if (matches!=null && !matches(p.source)) throw new InvalidOperationException("蓝图目标来源已改变");
            var after=Edit(p.command);
            Inspect(p,_draft.current,after);
            return after;
        }

        private string Digest(Pending p,string body,string slot) =>
            Codec.Hash(p.digest + Codec.Hash(p.source) + Codec.Hash(body) + Codec.Hash(p.impact)
                + Codec.Hash(_scope) + Version + new EmberObjectContext(_provider,_key,Slot).Stamp
                + new EmberObjectContext(_provider,_key,slot).Stamp);

        private Pending Recheck(Pending original)
        {
            using var timing=EmberWorkspaceTiming.Measure("Session.Recheck");
            if (original.basis!=_draft || original.commandHash!=Codec.Hash(original.command))
                throw new InvalidOperationException("草稿或命令已变化，请重新预览");
            var p=new Pending {kind=ActionKind.Edit,command=original.command,draftBody=original.draftBody};
            var after=CheckEdit(p);
            if (Codec.Json(after)!=original.editJson || Codec.Hash(p.command)!=original.commandHash)
                throw new InvalidOperationException("候选已变化，请重新预览");
            p.digest=Digest(p,p.draftBody,Slot);
            return p;
        }

        private Pending Build(Pending input)
        {
            RequireHost();
            using var timing=EmberWorkspaceTiming.Measure("Session.Build");
            var p = new Pending {kind=input.kind,command=input.command,exchange=input.exchange,
                mode=input.mode,direction=input.direction,slot=input.slot};
            bool apply = p.kind == ActionKind.Apply;
            Gate(p.kind != ActionKind.Edit && p.kind != ActionKind.History);
            p.source = Read(_key,editing:p.kind==ActionKind.Edit);
            Compatible(_draft,p.source);
            var live = p.source.document;
            var before = _draft.current;
            var next = p.next = _draft.Fork();
            Document after;
            bool record = false;
            switch (p.kind)
            {
                case ActionKind.Edit:
                    after = Edit(p.command);
                    record = true;
                    break;
                case ActionKind.History:
                    int index = p.direction < 0 ? Cursor - 1 : Cursor;
                    if (index < 0 || index >= HistoryCount) throw new InvalidOperationException("无可用历史");
                    after = Codec.Parse<Document>(next.SnapshotAt(Cursor+p.direction));
                    next.cursor += p.direction;
                    next.version = checked(Version + 1);
                    break;
                case ActionKind.Copy:
                    RequireFree(_key,p.slot);
                    if (Sessions.ContainsKey(EmberLevelDraftStore.DraftPath(_key,p.slot))) throw new IOException("槽已打开");
                    before = live;
                    next.slot = p.slot;
                    after = Merge.Three(_draft.applied,_draft.current,live);
                    next.Rebase(_draft.applied,live);
                    next.applied = live;
                    break;
                case ActionKind.Discard:
                    after = live;
                    next = p.next = Draft.Start(p.source,Slot);
                    next.version = checked(Version + 1);
                    break;
                case ActionKind.Import:
                    var incoming = Codec.Unpack<Draft>(p.exchange);
                    incoming.Validate(_key);
                    Compatible(incoming,p.source);
                    incoming = incoming.Fork();
                    Changes.RequireInside(incoming.current);
                    Changes.RequireInside(incoming.ancestor);
                    Changes.RequireInside(incoming.applied);
                    // 未执行的重做分支也不能经新槽变成可信历史。
                    for (int i=0; incoming.history.Length>0 && i<=incoming.history.Length; i++)
                        Changes.RequireInside(Codec.Parse<Document>(incoming.SnapshotAt(i)));
                    if (p.mode == ImportMode.NewSlot)
                    {
                        RequireFree(_key,Slot);
                        incoming.Rebase(incoming.ancestor,live);
                        next = p.next = incoming;
                        next.version = checked(Version + 1);
                        next.slot = Slot;
                        next.applied = before = live;
                        after = next.current;
                        Document prior = null;
                        for (int i=0; next.history.Length>0 && i<=next.history.Length; i++)
                        {
                            var target = Codec.Parse<Document>(next.SnapshotAt(i));
                            Changes.RequireInside(target);
                            if (prior==null)
                            {
                                // 首帧也可能通过撤销成为目标，适配器必须先校验实际占格。
                                prior = target.Copy();
                                prior.parts = Array.Empty<Part>();
                                prior.groups = Array.Empty<Group>();
                            }
                            Changes.Inspect(_provider,_key,_scope,live,prior,target,false,slot:Slot,external:true);
                            prior = target;
                        }
                    }
                    else
                    {
                        after = Merge.Three(incoming.ancestor,incoming.current,before);
                        record = true;
                    }
                    Changes.RequireInside(after);
                    next.imports = next.imports.Append(EmberDraftBlock.Encode(p.exchange)).ToArray();
                    break;
                default:
                    before = live;
                    next.Rebase(_draft.applied,live);
                    after = next.current;
                    next.applied = after;
                    next.version = checked(Version + 1);
                    break;
            }
            Inspect(p,before,after);
            if (p.kind == ActionKind.Copy || p.kind == ActionKind.Import && p.mode == ImportMode.NewSlot)
            {
                var restored=p.kind==ActionKind.Copy?_draft.current:null;
                // 另存既要核对旧新差异，也要保护新槽内每一个实际落位。
                var empty = after.Copy();
                empty.parts = Array.Empty<Part>();
                empty.groups = Array.Empty<Group>();
                var placed = Changes.Inspect(_provider,_key,_scope,live,empty,after,false,slot:next.slot,restored:restored);
                if (p.kind==ActionKind.Copy)
                    Changes.Inspect(_provider,_key,_scope,live,empty,_draft.current,false,slot:Slot,restored:restored);
                p.impact.writes = p.impact.writes.Union(placed.writes).ToArray();
            }
            bool noChange = Codec.Equal(before,after);
            if (apply && noChange)
            {
                if (Codec.Equal(next.applied,_draft.applied) && Codec.Equal(next.current,_draft.current))
                    next.version = Version;
                else if (p.source.files.Any(f => f.dirty)) throw new IOException("不能采用未保存的内存基准");
            }
            if (apply && !noChange) PrepareTargets(p,after);
            string beforeJson=null;
            if (p.kind==ActionKind.Edit)
            {
                using var comparison=EmberWorkspaceTiming.Measure("Edit.Compare");
                p.basis=_draft;
                p.editJson=Codec.Json(after);
                if (next.cursor==0 || before.parts.Length==after.parts.Length) beforeJson=Codec.Json(before);
                p.unchanged=p.editJson==beforeJson;
                p.commandHash=Codec.Hash(p.command);
            }
            if (record && !noChange)
            {
                using var history=EmberWorkspaceTiming.Measure("History.Record");
                next.RecordCandidate(p.command.operationId,p.commandHash??Codec.Hash(p.command),after,p.impact,null,p.editJson,beforeJson);
            }
            next.current = after;
            using (EmberWorkspaceTiming.Measure("Draft.Validate"))
                next.Validate(_key,p.kind==ActionKind.Edit || p.kind==ActionKind.History);
            using var hashing=EmberWorkspaceTiming.Measure("Session.Digest");
            string body=Codec.Json(next);
            if (input.next!=null || p.kind==ActionKind.Edit) p.draftBody=body;
            p.digest=Digest(p,body,next.slot);
            return p;
        }

        private Plan Issue(Pending request)
        {
            using var timing=EmberWorkspaceTiming.Measure("Session.Issue");
            var built = Build(request);
            var plan = new Plan {Digest=built.digest,Version=Version,After=built.next.current.CloneSnapshot(),
                Impact=Codec.Copy(built.impact), NoChange=built.kind == ActionKind.Apply
                    ? built.next.version == Version : built.kind==ActionKind.Edit ? built.unchanged : Codec.Equal(built.next.current,_draft.current),
                LocalSyncOnly=built.kind == ActionKind.Apply && built.batch == null && built.next.version != Version};
            plan.EditTicket = built.kind == ActionKind.Edit;
            plan.Owner = _ticketOwner;
            // 只保存私有命令和不可变正文，不依赖可由回调持有的对象。
            if (plan.EditTicket)
            {
                built.next=null;
                built.impact=null;
                built.source=null;
            }
            _pending.Add(plan,built);
            return plan;
        }

        private Receipt Finish(Plan plan, string digest, bool edit)
        {
            using var timing=EmberWorkspaceTiming.Measure("Session.Finish");
            if (plan == null || digest != plan.Digest) throw new InvalidOperationException("确认摘要不符");
            Gate(!edit && (!_pending.TryGetValue(plan,out var ticket) || ticket.kind != ActionKind.History));
            if (plan.Owner != _ticketOwner || edit != plan.EditTicket) throw new InvalidOperationException("票据类型或会话错误");
            if (plan.Completed != null)
                return new Receipt {Version=plan.Completed.Version,Cursor=plan.Completed.Cursor,Duplicate=true};
            if (!_pending.TryGetValue(plan,out var original) || edit != (original.kind == ActionKind.Edit))
                throw new InvalidOperationException("无效、已取消或类型错误的票据");
            if (original.command != null)
            {
                var prior = _draft.receipts.FirstOrDefault(r => r.id == original.command.operationId);
                if (prior != null)
                {
                    if (prior.digest != Codec.Hash(original.command)) throw new InvalidOperationException("操作 ID 冲突");
                    return new Receipt {Version=prior.version,Cursor=prior.cursor,Duplicate=true};
                }
            }
            if (plan.Version != Version) throw new InvalidOperationException("过期预览 " + Version);
            var p = edit ? Recheck(original) : Build(original);
            if (p.digest != digest) throw new InvalidOperationException("来源、目标或影响已变化，请重新预览");
            bool copy = p.kind == ActionKind.Copy;
            if (plan.NoChange && (edit || p.kind == ActionKind.Apply || p.kind == ActionKind.Import && p.mode == ImportMode.Merge))
                return new Receipt {Version=Version,Cursor=Cursor};
            var bytes = Codec.PackDraftBody(p.draftBody,out var verified);
            if (edit) p.next=verified;
            if (!copy && _draft.schema==1 && _stamp!="absent")
            {
                string legacy = Codec.LegacyBackup(_stamp);
                string existing = ApplyTransaction.Stamp(legacy);
                if (existing=="absent")
                {
                    var originalBytes = ApplyTransaction.Read(_path);
                    if (Codec.HashBytes(originalBytes)!=_stamp) throw new IOException("旧稿原文已变化");
                    p.items.Add(ApplyTransaction.Stage(_key,legacy,"absent",originalBytes,true));
                }
                else if (existing!=_stamp) throw new IOException("旧稿备份不一致，保留原件 " + legacy);
            }
            string path = copy ? EmberLevelDraftStore.DraftPath(_key,p.slot) : _path;
            if (p.kind == ActionKind.Discard && _stamp != "absent")
            {
                string backup = Path.Combine(Path.GetDirectoryName(_path),"discard-" + Guid.NewGuid().ToString("N") + ".json");
                p.items.Add(ApplyTransaction.Stage(_key,backup,"absent",ApplyTransaction.Read(_path),true));
            }
            p.items.Add(ApplyTransaction.Stage(_key,path,copy ? "absent" : _stamp,bytes,true));
            var replica = UnityEditor.EditorApplication.isPlaying ? _replica : null;
            Gate(!edit && p.kind != ActionKind.History);
            var currentSource=Read(_key,editing:edit);
            if ((!edit || !Codec.ExactSource(currentSource,p.source)) && !Codec.Equal(currentSource,p.source))
                throw new IOException("现场已变化");
            try
            {
                replica?.Stage(p.next.current.CloneSnapshot(),Codec.Copy(p.impact));
                ApplyTransaction.Write(_key,p.next.slot,p.items,() =>
                {
                    p.batch?.Verify();
                    if (p.batch != null)
                        foreach (var target in p.batch.Targets)
                            if (!Codec.Equal(Read(target.key).document,target.after)) throw new IOException("应用后复核失败 " + target.key.roomId);
                    replica?.Publish();
                },() => p.batch?.Restore());
            }
            catch
            {
                try { replica?.Rollback(); }
                catch { _replica = null; _lease = null; throw; }
                throw;
            }
            if (!copy)
            {
                _stamp = Codec.HashBytes(bytes);
                _publishedFileId=p.items.Last().candidateId;
                _draft = p.next;
                _savedBytes = bytes.Length;
                _expandedBytes = _draft.ExpandedBytes;
            }
            if (replica is IEmberMakingCommit making) making.Committed();
            var result = new Receipt {Version=Version,Cursor=Cursor};
            plan.Completed = result;
            _pending.Remove(plan);
            if (!copy)
            {
                try { using var notify=EmberWorkspaceTiming.Measure("Session.Notify"); Changed?.Invoke(Codec.Copy(p.impact)); }
                catch { result.RefreshPending = true; }
            }
            return result;
        }

        private Receipt History(long version, int direction) => Serial(() =>
        {
            if (version != Version) throw new InvalidOperationException("过期历史");
            var plan = Issue(new Pending {kind=ActionKind.History,direction=direction});
            return Finish(plan,plan.Digest,false);
        });
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberLevelEditSession Open(RoomKey key, string localSlotId) => Open(key,localSlotId,false);

        internal static EmberLevelEditSession OpenExclusive(RoomKey key,string slot) => Open(key,slot,true);

        private static EmberLevelEditSession Open(RoomKey key,string localSlotId,bool exclusive) => Serial(() =>
        {
            if (Playing) throw new InvalidOperationException("运行或切换期间不能打开草稿");
            ApplyTransaction.Ready();
            if (string.IsNullOrWhiteSpace(localSlotId)) throw new ArgumentException("缺少槽 ID");
            string path = EmberLevelDraftStore.DraftPath(key,localSlotId);
            if (Sessions.TryGetValue(path,out var value))
            {
                if (exclusive) throw new InvalidOperationException("原槽已由其他编辑会话打开，请核对后重试。");
                value.Read(key);
                return value;
            }
            value = new EmberLevelEditSession(key,localSlotId,path);
            Sessions.Add(path,value);
            return value;
        });

        public static void Recover(RoomKey key) => Serial(() =>
        {
            if (Playing) throw new InvalidOperationException("运行期间不能恢复草稿");
            EmberLevelAccess.RequireWrite();
            ApplyTransaction.Recover(key,Resolve(key));
            return true;
        });

        internal object Generation { get; private set; } = new();

        internal byte[] CheckSaved()
        {
            Gate(false);
            return Codec.Pack(_draft);
        }

        internal static EmberLevelEditSession Resume(RoomKey key,string slot,EmberMakingSession owner)
        {
            if (!owner.Owns(EmberLevelTrialSession.Request)) throw new InvalidOperationException("无恢复权限");
            ApplyTransaction.Ready();
            string path=EmberLevelDraftStore.DraftPath(key,slot);
            var edit=new EmberLevelEditSession(key,slot,path);
            Sessions.Add(path,edit);
            return edit;
        }

        internal Document ResumeDocument() { RequireHost(); return _draft.current.CloneSnapshot(); }

        // 预读副本不进 Sessions，不暴露给面板。制作命令用新 Draft 替换旧稿，
        // 每次挂接另建票据、输入和订阅，旧引用永远不能重新取得主机权限。
        internal static EmberLevelEditSession Preload(RoomKey key,string slot)
        {
            ApplyTransaction.Ready();
            return new EmberLevelEditSession(key,slot,EmberLevelDraftStore.DraftPath(key,slot));
        }

        internal EmberLevelEditSession OpenPrepared(bool presentation=false)
        {
            ApplyTransaction.Ready();
            var edit=(EmberLevelEditSession)MemberwiseClone();
            edit._pending=new();
            edit._scope=new Scope();
            edit.InvalidatePlans();
            // 挂起展示没有编辑租约，也不占用原接线的草稿会话。
            if (!presentation) Sessions.Add(_path,edit);
            return edit;
        }

        internal string MakingSource()
        {
            using var timing=EmberWorkspaceTiming.Measure("MakingSource");
            var source=Read(_key,true);
            using (EmberWorkspaceTiming.Measure("Source.Compare"))
            {
                Compatible(_draft,source);
                if (source.files.Any(f=>f.dirty) || !Codec.Equal(_draft.applied,source.document))
                    throw new InvalidOperationException("来源存在未保存或未合并的变化，请先审阅差异");
            }
            using var context=EmberWorkspaceTiming.Measure("Source.Context");
            return _makingHash+new EmberObjectContext(_provider,_key,Slot).Stamp;
        }

        internal sealed class Checkpoint
        {
            internal byte[] raw;
            internal Draft draft;
        }

        internal Checkpoint CaptureMaking()
        {
            var raw=ApplyTransaction.Read(_path);
            if (Codec.HashBytes(raw)!=_stamp) throw new IOException("草稿原文已变化");
            return new Checkpoint {raw=raw,draft=_draft};
        }

        internal void RestoreMaking(Checkpoint saved)
        {
            Serial(() =>
            {
                if (saved==null || saved.draft.slot!=Slot) throw new InvalidOperationException("缺少本槽恢复前像");
                try { ApplyTransaction.RestoreMaking(_key,Slot,_path,_stamp,saved.raw,Codec.Pack(_draft),_publishedFileId); }
                finally
                {
                    // 外部原文失配时，旧内存与摘要仍配套，后续写入会被 Gate 拒绝。
                    _draft=saved.draft;
                    _savedBytes=saved.raw?.Length ?? 0;
                    _expandedBytes=_draft.ExpandedBytes;
                    _stamp=Codec.HashBytes(saved.raw);
                    _publishedFileId=null;
                    _pending.Clear();
                }
                return true;
            });
        }

        internal string MakingStamp()
        {
            using var timing=EmberWorkspaceTiming.Measure("MakingStamp");
            if (_disposed || ApplyTransaction.Stamp(_path)!=_stamp)
                throw new InvalidOperationException("草稿已关闭或原文已变化");
            return _stamp+"|"+Version+"|"+Cursor;
        }

        internal bool Closed => _disposed;
        internal void InvalidatePlans()
        {
            Generation=new object();
            _ticketOwner=new object();
            _pending.Clear();
        }

        // 在同一域内转移草稿所有权，旧引用不再能取消、提交或释放新一代票据。
        internal EmberLevelEditSession Rebind()
        {
            if (_busy || _disposed || Playing || _replica!=null || Sessions[_path]!=this)
                throw new InvalidOperationException("编辑会话不可转移");
            var next=(EmberLevelEditSession)MemberwiseClone();
            next._pending=new();
            next.Changed=null;
            next.InvalidatePlans();
            _disposed=true;
            _pending.Clear();
            Changed=null;
            return Sessions[_path]=next;
        }

        internal void AttachTrial(Func<bool> validateLease, ITrialReplica replica)
        {
            if (_busy) throw new InvalidOperationException();
            InvalidatePlans();
            _lease = validateLease;
            _replica = replica;
        }

        private void RequireReadable()
        {
            RequireHost();
            if (_disposed || Resolve(_key) != _provider || Playing &&
                (_replica == null || _lease?.Invoke() != true)) throw new InvalidOperationException("编辑会话不可用");
        }

        public Document Snapshot() { RequireReadable(); return _draft.current.CloneSnapshot(); }
        public Document AppliedSnapshot() { RequireReadable(); return _draft.applied.Copy(); }
        // 平移只改视口，避免拖动每帧重新读取来源和计算占格。
        internal void Pan(Vector2 position)
        {
            RequireHost();
            if (_busy) throw new InvalidOperationException();
            _scope.pan=position;
            _pending.Clear();
        }

        public void SetScope(Scope scope) => SetCanvasScope(scope,null);

        internal void SetCanvasScope(Scope scope,Func<Document,Part,Scope,HashSet<Address>,bool> visibleAndUnlocked) => Serial(() =>
        {
            RequireHost();
            var next=Codec.Copy(scope);
            if (next.mode==SelectionMode.Single) next.linked=false;
            if (next.selection.Length!=0)
            {
                // 制作切换和恢复视图时没有编辑租约，不能向适配器传递草稿。
                bool readable=!Playing || _replica!=null && _lease?.Invoke()==true;
                var doc=_draft.current.CloneSnapshot();
                var live=readable?Read(_key).document:doc;
                var context=readable?new EmberObjectContext(_provider,_key,Slot):null;
                var protection=context?.Protection() ?? new Protection();
                var locks=next.cells.Concat(protection.cells).ToHashSet();
                var shapes=locks.Count==0?null:context?.Shapes(doc.CloneSnapshot(),new ViewContext()).ToLookup(h=>h.ownerId);
                var owners=doc.parts.ToDictionary(p=>p.id);
                bool Eligible(string id)
                {
                    if (!owners.TryGetValue(id,out var p) || Selection.Reason(doc,p,next,protection)!=null ||
                        Selection.Reason(live,p,next,protection)!=null || context?.Error(p,doc)!=null) return false;
                    if (readable && visibleAndUnlocked?.Invoke(doc,p,next,locks)==false) return false;
                    if (locks.Count==0) return true;
                    bool Locked(Vector2Int cell) => locks.Contains(new Address(p.layerId,cell));
                    return !Locked(p.SelectionCell) && !p.cells.Any(c=>Locked(c.position)) &&
                        shapes?[id].SelectMany(Selection.Footprint).Any(Locked)!=true;
                }
                next.selection=next.selection.Where(Eligible).ToArray();
            }
            _scope=next;
            _pending.Clear();
            return true;
        });

        public Hit[] Query(Rect local, ViewContext view) => Serial(() =>
        {
            if (_disposed || Resolve(_key) != _provider) throw new InvalidOperationException("会话失效");
            var doc = Snapshot();
            var live = Read(_key).document;
            var context = new EmberObjectContext(_provider,_key,Slot);
            var protection = context.Protection();
            var shapes=view.query==ShapeQuery.Inspect ? context.Components(doc.Copy(),view) : context.Shapes(doc.Copy(),view);
            var primary=Selection.PrimaryOwners(shapes);
            var owners=doc.parts.ToDictionary(p=>p.id);
            var layers=doc.layers.ToDictionary(l=>l.id);
            return shapes.Where(s => Selection.Matches(s,view,primary) && Selection.Hits(s,local,view.tolerance)
                    && Selection.Visible(s.DisplayLayer(owners[s.ownerId],doc),_scope))
                .Select(s =>
                {
                    var owner = owners[s.ownerId];
                    var reason = Selection.Reason(live,owner,_scope,protection) ?? Selection.Reason(doc,owner,_scope,protection)
                        ?? context.Error(owner,doc);
                    if (reason == null && (_scope.cells.Length!=0 || protection.cells.Length!=0))
                        foreach (var cell in Selection.Footprint(s))
                        {
                            var address = new Address(owner.layerId,cell);
                            if (!_scope.cells.Contains(address) && !protection.cells.Contains(address)) continue;
                            reason = "锁格 " + address;
                            break;
                        }
                    return new Hit {shape=s,displayWarning=s.DisplayWarning(owner,doc),
                        reason=reason ?? (view.query==ShapeQuery.Inspect ? "仅观察" : null)};
                })
                .OrderByDescending(h => layers[h.shape.DisplayLayer(owners[h.shape.ownerId],doc)].order)
                .ThenByDescending(h => owners[h.shape.ownerId].order)
                .ThenBy(h => h.shape.ownerId,StringComparer.Ordinal).ThenBy(h => h.shape.id,StringComparer.Ordinal).ToArray();
        });

        internal void CheckPlacement(Command command,Func<SourceSnapshot,bool> matches) => Serial(() =>
        {
            RequireHost();
            using var timing=EmberWorkspaceTiming.Measure("Session.CheckPlacement");
            if (command?.Origin!=this || command.Generation!=Generation || string.IsNullOrWhiteSpace(command.operationId)
                || _draft.receipts.Any(r=>r.id==command.operationId))
                throw new InvalidOperationException("蓝图命令无效或已使用");
            return CheckEdit(new Pending {kind=ActionKind.Edit,command=Codec.Copy(command)},matches);
        });

        public Plan Preview(Command command) => Serial(() =>
        {
            RequireHost();
            using var timing=EmberWorkspaceTiming.Measure("Session.Preview");
            if (command?.Origin != this || command.Generation!=Generation) throw new InvalidOperationException("命令来自其他房间、槽或已关闭的会话");
            if (string.IsNullOrWhiteSpace(command.operationId)) throw new ArgumentException("缺少操作 ID");
            var frozen = Codec.Copy(command);
            var prior = _draft.receipts.FirstOrDefault(r => r.id == frozen.operationId);
            if (prior != null)
            {
                Gate(false);
                if (prior.digest != Codec.Hash(frozen)) throw new InvalidOperationException("操作 ID 冲突");
                var duplicate = new Plan {Digest=prior.digest,Version=Version,After=Snapshot(),Impact=new Impact(),NoChange=true};
                duplicate.EditTicket = true;
                duplicate.Owner = _ticketOwner;
                _pending.Add(duplicate,new Pending {command=frozen});
                return duplicate;
            }
            return Issue(new Pending {kind=ActionKind.Edit,command=frozen});
        });

        public void Cancel(Plan plan = null)
        {
            RequireHost();
            if (_busy) throw new InvalidOperationException();
            if (plan == null) _pending.Clear(); else _pending.Remove(plan);
        }

        public Receipt Commit(Plan plan) => Serial(() => Finish(plan,plan.Digest,true));
        public Receipt Undo(long version) => History(version,-1);
        public Receipt Redo(long version) => History(version,1);
        public Plan PreviewApply() => Serial(() => Issue(new Pending {kind=ActionKind.Apply}));
        public Plan PreviewDiscard() => Serial(() => Issue(new Pending {kind=ActionKind.Discard}));
        public Plan PreviewImport(byte[] bytes, ImportMode mode) => Serial(() =>
            Issue(new Pending {kind=ActionKind.Import,mode=mode,exchange=bytes!=null && bytes.Length<=Codec.LIMIT
                    ? bytes.ToArray() : throw new InvalidDataException("无效交换大小"),
                command=new Command(this) {operationId=Guid.NewGuid().ToString("N"),kind="import",payload=Codec.HashBytes(bytes)}}));
        public Receipt Confirm(Plan plan, string digest) => Serial(() => Finish(plan,digest,false));
        public Receipt SaveCopy(string slot) => Serial(() =>
        {
            var plan = Issue(new Pending {kind=ActionKind.Copy,slot=slot});
            return Finish(plan,plan.Digest,false);
        });

        public byte[] Export(bool includeHistory = true) => Serial(() =>
        {
            Gate(true);
            var draft = Codec.Copy(_draft);
            if (!includeHistory)
            {
                draft.current = draft.applied;
                draft.history = draft.receipts = Array.Empty<Step>();
                draft.cursor = 0;
                draft.imports = Array.Empty<string>();
            }
            return Codec.Pack(draft);
        });

        public void Dispose()
        {
            if (Playing) throw new InvalidOperationException("运行期间不能关闭工作台草稿");
            Close();
        }

        internal void Close()
        {
            if (_busy) throw new InvalidOperationException();
            if (_disposed) return;
            _disposed = true;
            _pending.Clear();
            if (Sessions.TryGetValue(_path,out var active) && active==this) Sessions.Remove(_path);
            Changed = null;
            _replica = null;
            _lease = null;
        }
        #endregion
    }
}
