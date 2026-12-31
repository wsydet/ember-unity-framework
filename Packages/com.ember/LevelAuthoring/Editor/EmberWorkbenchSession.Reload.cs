using System;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部参数
        private const string RELOAD_KEY="Ember.LevelAuthoring.Workbench.Reload";
        private const string PLAY_KEY=RELOAD_KEY+".Game";
        private const string WHITE_KEY=PLAY_KEY+".White";
        internal bool GameWhite => SessionState.GetBool(WHITE_KEY,false);
        internal static bool PanelsHidden => EditorApplication.isPlayingOrWillChangePlaymode &&
            !EmberLevelTrialSession.Active;
        private const string WAITING="正在等待编译、原窗或房间适配器就绪。";
        private ReloadRoom _reload;
        private string[] _disablingPanels;
        private bool _disablingReview;
        private string _reloadMessage;
        private bool _openingReload;
        private int _reloadAttempts;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        // SessionState 仅在当前编辑器进程内交接值。不能跨域沿用制作票据或提供者实例。
        [Serializable]
        private sealed class ReloadRoom
        {
            public RoomKey key;
            public string slot,page,template,scope,provider,source,stamp,error;
            public string[] panels;
            public bool white,review,play,hasStart,autoFit,hideGuides;
            public Vector2 start;
            public EmberMakingTransfer.Room view;
            public string Path => EmberLevelDraftStore.DraftPath(key,slot);
        }

        private string[] OriginalPanels(bool disabling=false)
        {
            var panels=EmberLevelWorkbench.ExistingPanels();
            if (panels.Any(w=>!w.HasAccess || !disabling && !Attached(w)))
                throw new InvalidOperationException("请等待原三窗全部绑定并核对授权。");
            return panels.Select(w=>w.GetEntityId()+"|"+w.Role+"|"+w.ReviewReboundDrafts).ToArray();
        }

        private void ClearDisablingPanels()
        {
            EditorApplication.update-=ClearDisablingPanels;
            _disablingPanels=null;
            _disablingReview=false;
        }

        private bool ReloadIdle => !EmberLevelEditSession.Playing && CanSnapshot;
        private bool CanSnapshot => !_restoring && !_rotationPending && !_closing && !_commandBusy &&
            _drag==null && _preview==null &&
            !_rooms.Values.Any(c=>c.Making!=null || c.IsInteracting);

        private ReloadRoom SnapshotRoom(bool play=false)
        {
            if (_room==null || !(play?CanSnapshot:ReloadIdle) || !HasAccess ||
                _disablingPanels==null && !_windows.Keys.OfType<EmberLevelWorkbench>()
                    .Any(w=>w.Role==EmberLevelPanelRole.Room)) return null;
            var edit=_room.Session;
            var saved=new ReloadRoom {key=edit.Key,slot=edit.Slot,page=_room.Page,white=_room.White,
                template=_template,scope=_scope,review=_disablingReview || NeedsReview};
            try
            {
                if (play)
                {
                    saved.play=true;
                    saved.autoFit=_room.AutoFit;
                    saved.hideGuides=_room.HideGuides;
                    saved.view=FreezeRooms().Last();
                    saved.hasStart=_room.StartPoint.HasValue;
                    saved.start=_room.StartPoint.GetValueOrDefault();
                }
                saved.panels=OriginalPanels(_disablingPanels!=null);
                if (_disablingPanels!=null && !saved.panels.SequenceEqual(_disablingPanels))
                    throw new InvalidOperationException("原三窗在解绑时已变化。");
                var provider=_room.Source;
                if (!_room.Alive || provider==null) throw new InvalidOperationException("原房间来源已失效。");
                saved.provider=provider.GetType().AssemblyQualifiedName;
                EmberLevelEditSession.Serial(()=>
                {
                    CheckReboundSlot(provider,saved.key,saved.slot);
                    saved.source=edit.MakingSource();
                    saved.stamp=edit.MakingStamp();
                    return true;
                });
            }
            catch (Exception error) { saved.error="重载前未能核对原稿。"+error.GetBaseException().Message; }
            return saved;
        }

        private bool NeedsReview => _windows.Keys.OfType<EmberLevelWorkbench>()
            .Any(w=>w.ReviewReboundDrafts && Attached(w));

        private static void CheckSource(EmberLevelEditSession edit,ReloadRoom saved,IEmberWorkbenchSource provider)
        {
            EmberLevelEditSession.Serial(()=>
            {
                CheckReboundSlot(provider,saved.key,saved.slot);
                if (saved.source!=edit.MakingSource() || saved.stamp!=edit.MakingStamp())
                    throw new InvalidOperationException("原房间来源、草稿版本或历史已变化。");
                return true;
            });
        }

        private void CheckReload(ReloadRoom saved,IEmberWorkbenchSource provider)
        {
            if (_reload!=saved || !ReloadIdle || _rooms.Count!=0 || _room!=null ||
                EditorApplication.isUpdating || EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed ||
                saved.template!=(EmberFsmBlueprintAccess.CurrentTemplateId??"") ||
                !EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,saved.scope) ||
                !saved.panels.SequenceEqual(OriginalPanels()) || saved.review!=NeedsReview ||
                !ReferenceEquals(provider,EmberLevelAdapters.Get(saved.key.adapterId)) ||
                saved.provider!=provider.GetType().AssemblyQualifiedName)
                throw new InvalidOperationException("原窗、模板、扩展、提供者或工作区状态已变化。");
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 兼容 OnDisable 先于 beforeAssemblyReload。只保留同一编辑器更新内的面板身份，
        // 真正的来源和草稿复核仍在重载事件中完成，普通关窗不读取草稿或写入 SessionState。
        internal void BeforePanelDisable(EmberLevelWorkbench panel)
        {
            if (_disablingPanels!=null || _room==null || !ReloadIdle || !HasAccess ||
                panel.Role==EmberLevelPanelRole.Legacy || !Attached(panel)) return;
            try
            {
                var ids=OriginalPanels();
                _disablingReview=NeedsReview;
                _disablingPanels=ids;
                EditorApplication.update+=ClearDisablingPanels;
            }
            catch (InvalidOperationException) { ClearDisablingPanels(); } // 缺窗、重复或未授权时不建立候选。
        }

        internal void RecordGameDraft(EmberRoomCanvas canvas)
        {
            SessionState.SetBool(WHITE_KEY,canvas.White);
            RefreshGamePanels();
        }

        private void RefreshGamePanels()
        {
            foreach (var panel in _windows.Keys.OfType<EmberLevelWorkbench>())
            {
                if (!panel || panel.Role==EmberLevelPanelRole.Legacy) continue;
                panel.PrepareRoom();
                panel.Repaint();
            }
        }

        // 普通 Play 只移交编辑视图。游戏附着的隔离槽不能改变原稿核对值。
        internal void OnPlayChanged(PlayModeStateChange state)
        {
            if (state==PlayModeStateChange.ExitingEditMode && !EmberLevelTrialSession.Active)
            {
                var saved=SnapshotRoom(true)??_reload;
                SessionState.SetString(PLAY_KEY,saved==null?"":JsonUtility.ToJson(saved));
                SessionState.SetBool(WHITE_KEY,saved?.white==true);
                Close();
                RefreshGamePanels();
            }
            if (state!=PlayModeStateChange.EnteredEditMode) return;
            var json=SessionState.GetString(PLAY_KEY,"");
            SessionState.EraseString(PLAY_KEY);
            SessionState.EraseBool(WHITE_KEY);
            if (!string.IsNullOrEmpty(json)) ScheduleReload(json);
            Repaint();
        }

        internal void BeforeReload()
        {
            if (EmberLevelTrialSession.Making is {IsAttached:true} game)
                EmberLevelTrialSession.Stop(game.RequestId);
            SessionState.EraseString(RELOAD_KEY);
            ReloadRoom saved;
            try { saved=SnapshotRoom(); }
            finally { Close(); }
            if (saved!=null) SessionState.SetString(RELOAD_KEY,JsonUtility.ToJson(saved));
        }

        internal void ReadReload()
        {
            string json=SessionState.GetString(RELOAD_KEY,"");
            if (string.IsNullOrEmpty(json)) return;
            SessionState.EraseString(RELOAD_KEY);
            ScheduleReload(json);
        }

        private void ScheduleReload(string json)
        {
            EditorApplication.delayCall-=ResumeReload;
            _reload=JsonUtility.FromJson<ReloadRoom>(json);
            _reloadAttempts=0;
            EditorApplication.delayCall+=ResumeReload;
        }

        internal void ResumeReload()
        {
            EditorApplication.delayCall-=ResumeReload;
            if (_reload==null) return;
            if (EmberLevelEditSession.Playing || _room!=null) { ForgetReload(); return; }
            if (!TryReload(null) && _reload!=null && _reloadAttempts++<8 && _reloadMessage==WAITING)
                EditorApplication.delayCall+=ResumeReload;
        }

        internal void ForgetReload()
        {
            ClearDisablingPanels();
            EditorApplication.delayCall-=ResumeReload;
            _reload=null;
            _reloadMessage=null;
        }

        internal bool DrawReload()
        {
            if (_reload==null) return false;
            EditorGUILayout.Space(36);
            bool canRetry=string.IsNullOrEmpty(_reload.error);
            EditorGUILayout.HelpBox($"重载前房间 {_reload.key.roomId} / 槽 {_reload.slot}。恢复操作不会覆盖磁盘草稿。\n"+
                (canRetry?_reloadMessage??WAITING:_reload.error+" 请取消恢复后手动选房。"),MessageType.Info);
            if (canRetry && GUILayout.Button("核对并恢复原房间")) { TryReload(ConfirmDraft); GUIUtility.ExitGUI(); }
            if (GUILayout.Button("取消恢复，手动选房")) { ForgetReload(); Repaint(); GUIUtility.ExitGUI(); }
            return true;
        }

        internal bool TryReload(Func<RoomKey,string,bool> confirm)
        {
            var saved=_reload;
            if (saved==null || _openingReload) return false;
            EditorApplication.delayCall-=ResumeReload;
            _openingReload=true;
            EmberLevelEditSession edit=null;
            EmberRoomCanvas canvas=null;
            try
            {
                if (!string.IsNullOrEmpty(saved.error)) throw new InvalidOperationException(saved.error);
                if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                    _windows.Keys.OfType<EmberLevelWorkbench>().Count(Attached)<3)
                    throw new InvalidOperationException(WAITING);
                if (EmberLevelAdapters.Get(saved.key.adapterId) is not IEmberWorkbenchSource provider)
                    throw new InvalidOperationException(_reloadAttempts<8?WAITING:
                        $"请先登记原房间适配器 {saved.key.adapterId}，或取消恢复后手动选房。");
                CheckReload(saved,provider);
                string path=saved.Path;
                string raw=ApplyTransaction.Stamp(path);
                if (!saved.stamp.StartsWith(raw+"|",StringComparison.Ordinal))
                    throw new InvalidOperationException("原草稿已丢失或被替换，请核对磁盘原件。");
                CheckReboundSlot(provider,saved.key,saved.slot);
                if (saved.review && raw!=Codec.HashBytes(null))
                {
                    if (confirm==null) throw new InvalidOperationException("请主动核对重绑前的本地草稿。");
                    using (var check=EmberLevelEditSession.OpenExclusive(saved.key,saved.slot))
                        CheckSource(check,saved,provider);
                    CheckReload(saved,provider);
                    if (!confirm(saved.key.Clone(),saved.slot)) throw new InvalidOperationException("已取消沿用，可重新核对或手动选房。");
                    CheckReload(saved,provider);
                    CheckReboundSlot(provider,saved.key,saved.slot);
                }
                if (ApplyTransaction.Stamp(path)!=raw) throw new InvalidOperationException("核对期间原稿已变化。");
                edit=EmberLevelEditSession.OpenExclusive(saved.key,saved.slot);
                edit.SetScope(new Scope {linked=true});
                canvas=CreateCanvas(edit,provider);
                var page=string.IsNullOrEmpty(saved.page)?null:
                    canvas.Extensions.SingleOrDefault(x=>x.id==saved.page && EmberLevelWorkbench.IsPage(x))
                    ??throw new InvalidOperationException("原页面已不可用，请核对扩展。");
                CheckSource(edit,saved,provider);
                CheckReload(saved,provider);
                Capture();
                _rooms.Add(path,canvas);
                PublishRoom(canvas,saved.page,page,false,saved.white);
                if (saved.play)
                {
                    saved.view.Apply(canvas);
                    canvas.StartPoint=saved.hasStart?saved.start:null;
                    canvas.AutoFit=saved.autoFit;
                    canvas.HideGuides=saved.hideGuides;
                }
                ForgetReload();
                return true;
            }
            catch (Exception error)
            {
                if (canvas!=null)
                {
                    if (_room==canvas) { UnbindAll(); _room=null; }
                    if (_rooms.TryGetValue(saved.Path,out var current) && current==canvas) _rooms.Remove(saved.Path);
                    canvas.Close();
                }
                else edit?.Close();
                _reloadMessage=error.GetBaseException().Message;
                Repaint();
                return false;
            }
            finally { _openingReload=false; }
        }
        #endregion
    }
}
