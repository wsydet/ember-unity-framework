using System;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public interface IEmberMakingLocalSlots
    {
        bool AllowsLocalSlot(RoomKey key,string slot);
    }

    /// <summary>隔离在业务读档之前必须已生效。移交票据由适配器验证和消费，失效时禁止回落正式存储。</summary>
    public interface IEmberMakingResume
    {
        EmberMakingIsolation FreezeTransfer(string requestId,string generation);
    }

    /// <summary>一次性所有权凭据。必须使用临时对象，不可写入资产或 SessionState。</summary>
    public abstract class EmberMakingIsolation : ScriptableObject
    {
        public abstract IEmberMakingStore ResumeIsolation(IEmberMakingSource source,string requestId,string generation);
        public abstract void AbortTransfer();
    }

    /// <summary>只在原生窗口存活且已走正常进场沿时移交一次。返回阶段仅保留工作台视图。</summary>
    internal sealed class EmberMakingTransfer : ScriptableObject
    {
        [Serializable]
        internal sealed class Room
        {
            public RoomKey key;
            public string slot,page,stamp;
            public Scope scope;
            public EmberCanvasMode mode;
            public EmberResizeIntent intent;
            public bool left,right,white,overlay;
            public EmberGuides guides;
            public float snap;
            internal void Apply(EmberRoomCanvas c)
            {
                c.Session.SetScope(scope);
                c.RestoreTool(mode);
                c.Left=left;
                c.Right=right;
                c.ResizeCandidate=intent;
                c.Overlay=overlay;
                c.Guides=guides;
                c.Snap=snap;
                c.SetWhite(white);
            }
        }

        [SerializeField] internal string template,workspaceScope;
        [SerializeField] internal EmberMakingIsolation ticket;
        [SerializeField] internal Room[] rooms;
        [SerializeField] internal EmberLevelTrialRequest request;
        [SerializeField] internal EmberMakingStart start;
        [SerializeField] internal string generation,signature,scope,trialScope,adapter,storage,stamp,source,host;
        [SerializeField] internal bool independent,enabledOptions,armed,departed,claimed,returning;
        [SerializeField] internal EnterPlayModeOptions options;
        [SerializeField] internal double deadline;
        [SerializeField] internal string transferId;
        internal Room Current => rooms.Last();
        internal bool Bound => this && GetEntityId().ToString()==transferId && hideFlags==HideFlags.HideAndDontSave && !EditorUtility.IsPersistent(this) && Find(request)==this;

        internal static EmberMakingTransfer Find(EmberLevelTrialRequest request) =>
            request==null?null:Resources.FindObjectsOfTypeAll<EmberMakingTransfer>().SingleOrDefault(x=>Codec.Equal(request,x.request));

        internal void Return(EmberRoomCanvas canvas,EmberLevelEditSession edit)
        {
            if (returning) return;
            returning=true;
            armed=false;
            generation=null;
            try
            {
                if (canvas!=null) Current.intent=canvas.ResizeCandidate;
                if (edit!=null) stamp=edit.MakingStamp();
            }
            finally
            {
                if (ticket)
                {
                    try { ticket.AbortTransfer(); }
                    finally { DestroyImmediate(ticket); }
                }
            }
        }

        internal void Restore()
        {
            try
            {
                Return(null,null);
                if (Bound && departed) EmberWorkbenchSession.Shared.RestoreRooms(this);
            }
            finally
            {
                DestroyImmediate(this);
            }
        }
    }

    public sealed partial class EmberMakingSession
    {
        private readonly bool _enabled=EditorSettings.enterPlayModeOptionsEnabled;
        private EmberMakingTransfer _transfer;
        internal bool Reload => !_enabled || (_options & EnterPlayModeOptions.DisableDomainReload)==0;
        internal string Title => Phase switch
        {
            EmberMakingPhase.Running=>"试玩中",
            EmberMakingPhase.Editing=>"暂停编辑",
            EmberMakingPhase.Publishing=>"提交复核",
            EmberMakingPhase.Retrying=>"重试中",
            EmberMakingPhase.Faulted=>"故障",
            EmberMakingPhase.Returning=>"退出中",
            _=>"准备中"
        };

        internal static void ResolveSlot(IEmberMakingSource source,RoomKey key,string slot)
        {
            var entries=source.Rooms.Where(r=>r!=null && Codec.Equal(r.key,key)).ToArray();
            int count=entries.Count(r=>string.Equals(r.slot,slot,StringComparison.Ordinal));
            Require(!string.IsNullOrWhiteSpace(slot) && entries.Length>0 && (count==1 || count==0 &&
                source is IEmberMakingLocalSlots local && local.AllowsLocalSlot(Codec.Copy(key),slot)),
                "房间或槽位未授权、已撤销或重复登记");
        }

        internal void RequireTransfer()
        {
            if (Reload) Require(_source is IEmberMakingResume && _graph==null && !Resources.FindObjectsOfTypeAll<EmberMakingTransfer>().Any(),
                "当前适配器或图入口不能安全跨域恢复，请使用支持移交的房间入口");
        }

        private void FreezeTransfer()
        {
            RequireTransfer();
            var t=_transfer=ScriptableObject.CreateInstance<EmberMakingTransfer>();
            t.hideFlags=HideFlags.HideAndDontSave;
            t.transferId=t.GetEntityId().ToString();
            t.request=Codec.Copy(_request);
            t.adapter=_source.GetType().AssemblyQualifiedName;
            Canvas.Workspace.Freeze(t);
            t.start=Start;
            t.independent=Independent;
            t.source=_sourceStamp;
            t.stamp=_stamp;
            t.scope=_scope;
            t.trialScope=_trialScope;
            t.signature=_signature;
            t.storage=_storage;
            t.enabledOptions=_enabled;
            t.options=_options;
            t.deadline=_deadline;
            t.generation=Guid.NewGuid().ToString("N");
            t.ticket=((IEmberMakingResume)_source).FreezeTransfer(RequestId,t.generation);
            Require(t.ticket && !EditorUtility.IsPersistent(t.ticket) && t.ticket.hideFlags==HideFlags.HideAndDontSave,
                "移交凭据必须是临时对象");
            Check();
        }

        internal EmberMakingSession(EmberMakingTransfer t)
        {
            Require(t && t.Bound && t.armed && t.departed && !t.claimed && !t.returning && t.ticket &&
                Reload && t.enabledOptions==_enabled && t.options==_options && EditorApplication.isPlaying &&
                t.deadline>EditorApplication.timeSinceStartup && !string.IsNullOrEmpty(t.generation) &&
                !string.IsNullOrEmpty(t.signature),"移交已失效或被消费");
            t.claimed=true;
            Independent=t.independent;
            _transfer=t;
            _entered=_leaving=true;
            _request=Codec.Copy(t.request);
            _start=t.start;
            _sourceStamp=t.source;
            _stamp=t.stamp;
            _scope=t.scope;
            _trialScope=t.trialScope;
            _storage=t.storage;
            _signature=t.signature;
            _key=t.Current.key;
            _mode=t.Current.mode;
            _left=t.Current.left;
            _right=t.Current.right;
            _page=t.Current.page;
            _original=t.Current.scope;
            _deadline=t.deadline;
            _source=EmberLevelAdapters.Get(_key.adapterId) as IEmberMakingSource;
            Require(!Independent || _source is IEmberIndependentMakingSource,"移交来源不再支持独立制作");
            Require(_source is IEmberMakingResume && _source.GetType().AssemblyQualifiedName==t.adapter &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,_scope) &&
                EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelTrial,_trialScope),"移交来源或授权变更");
            Level=_source.Discover().Single(l=>l.id==_key.levelId && l.adapterId==_key.adapterId);
        }

        internal void Resume()
        {
            var t=_transfer;
            string slot=t.Current.slot;
            Require(Owns(_request),"制作恢复请求不匹配");
            ResolveSlot(_source,_key,slot);
            _store=t.ticket.ResumeIsolation(_source,RequestId,t.generation);
            _begun=true;
            t.generation=null;
            UnityEngine.Object.DestroyImmediate(t.ticket);
            Require(_store?.RequestId==RequestId && _store.Identity==_storage && _store.IsIsolated &&
                _signature==EmberTrialSceneAccess.Capture(_request,"",
                    (r,p)=>_source.Authorize(r,p,Codec.Copy(_key),slot,Start,_store),this),"制作凭据复核失败");
            _edit=EmberLevelEditSession.Resume(_key,slot,this);
            using var host=Host();
            Canvas=EmberWorkbenchSession.Shared.ResumeCanvas(_edit,_source);
            _current=_edit.ResumeDocument();
            Check();
            ValidatePoint(_current);
            t.Current.Apply(Canvas);
            AssemblyReloadEvents.beforeAssemblyReload+=OnReload;
        }
    }
}
