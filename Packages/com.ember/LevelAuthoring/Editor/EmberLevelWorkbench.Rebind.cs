using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    public partial class EmberLevelWorkbench
    {
        #region 内部方法
        // 仅让空闲的停靠面板跟随正式加载。原房间、待恢复记录和同模板版本变化仍走人工复核。
        private void FollowEditingTemplate()
        {
            if (Role == EmberLevelPanelRole.Legacy || Binding != null ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed ||
                EmberLevelTrialSession.Active || !Workspace.CanFollowTemplate || !EmberProjectSetup.IsEmbeddedPackage()) return;
            var record = EmberProjectSetup.GetEditingTemplate();
            if (record == null || string.IsNullOrEmpty(record.editingGeneration) ||
                record.templateId == _templateScope || record.templateId != EmberFsmBlueprintAccess.CurrentTemplateId ||
                !EmberLevelAccess.Available) return;
            var scope = EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            if (!EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring, scope)) return;
            _templateScope = record.templateId;
            _extensionScope = scope;
            _reviewReboundDrafts = true;
            _graphId = null;
            _levels = Array.Empty<EmberLevelDescriptor>();
            _materials = Array.Empty<EmberLevelMaterial>();
            _diagnostics = Array.Empty<EmberLevelDiagnostic>();
            _sceneToolsReady = false;
            _entryIndex = _levelIndex = _category = 0;
            _material = null;
            _map = null;
            _style = null;
            _sizePreset = null;
            _placing = _erase = _rectangle = _messageError = false;
            _checkpoint = _message = _objectError = _objectAdapter = _search = "";
            _newName = "Level";
            _scroll = _cameraPreview = Vector2.zero;
            _rotation = 0;
            _placementScale = Vector3.one;
            _testPosition = Vector2.zero;
            Reenter();
            Repaint();
        }

        private void DrawRebind()
        {
            bool sameTemplate=_templateScope==(EmberFsmBlueprintAccess.CurrentTemplateId??"");
            string reason=!sameTemplate?"活动模板已改变。请先恢复原模板并核对扩展组合。":
                !EmberLevelAccess.Available?"关卡制作未启用或尚未签收。请在项目中心核对依赖和版本。":
                "原窗口绑定的关卡制作版本已失效。可将世界地图、房间画布和制作工具一起绑定到当前已签收版本。";
            EditorGUILayout.HelpBox(reason+" 原稿与历史保留。",MessageType.Info);
            if (EmberLevelTrialSession.Active && GUILayout.Button("停止试玩并恢复现场")) EmberLevelTrialSession.Stop();
            if (Role==EmberLevelPanelRole.Legacy) return;
            var live=Workspace.Room?.Session;
            if (live!=null)
                EditorGUILayout.HelpBox($"重新绑定将加入 {live.Key.adapterId} / {live.Key.roomId} / {live.Slot} · v{live.Version}，沿用当前历史。",
                    MessageType.Warning);
            if (!GUILayout.Button("重新绑定")) return;
            _messageError=!TryRebindWorkspace(out _message,live?.Key,live?.Slot,live?.Version??-1);
            GUIUtility.ExitGUI();
        }

        internal static EmberLevelWorkbench[] ExistingPanels()
        {
            var all=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>();
            var roles=new[]{EmberLevelPanelRole.World,EmberLevelPanelRole.Room,EmberLevelPanelRole.Tools};
            return roles.Select(role=>
            {
                var matches=all.Where(w=>w && w.GetType()==PanelType(role)).ToArray();
                if (matches.Length!=1)
                    throw new InvalidOperationException($"{PanelTitle(role)}需要恰好一个原窗口，当前找到 {matches.Length} 个。请核对原布局。");
                return matches[0];
            }).ToArray();
        }

        internal void ApplySignedBinding(string scope,EmberWorkbenchSession.Binding binding)
        {
            _extensionScope=scope;
            Binding=binding;
            _reviewReboundDrafts=true;
            _graphId=null;
            _summaryDocument=null;
            _summaryTarget=null;
            _frame=null;
            _directory=null;
            _renderer=null;
            _viewDrag=false;
            _blocked=null;
            _messageError=false;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>
        /// 仅原位恢复唯一一组三窗。已有活动房间时须明确传入完整房间身份、槽和版本。
        /// 没有活动房间时仅恢复工作区，后续打开已有磁盘稿需单独确认。
        /// </summary>
        public static bool TryRebindWorkspace(out string reason,RoomKey confirmedRoom=null,
            string confirmedSlot=null,long confirmedVersion=-1)
        {
            try
            {
                if (EmberLevelEditSession.Playing || EditorApplication.isUpdating || EditorApplication.isCompiling ||
                    EditorUtility.scriptCompilationFailed)
                    throw new InvalidOperationException("请先停止试玩并等待编译和导入成功完成。");
                EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
                var panels=ExistingPanels();
                string scope=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
                string template=EmberFsmBlueprintAccess.CurrentTemplateId??"";
                if (panels.Any(w=>w._templateScope!=template))
                    throw new InvalidOperationException("三窗所属模板与活动模板不一致，请恢复原模板。");
                if (panels.All(Workspace.Attached))
                    throw new InvalidOperationException("三窗均已绑定，无需重新绑定。");
                Workspace.RebindPanels(panels,scope,confirmedRoom,confirmedSlot,confirmedVersion);
                reason="";
                return true;
            }
            catch (Exception error)
            {
                reason="未重新绑定。"+error.GetBaseException().Message+" 请保留原窗和草稿，核对后重试。";
                return false;
            }
        }
        #endregion
    }

    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部方法
        private static void CheckReboundSlot(IEmberLevelEditProvider provider,RoomKey key,string slot)
        {
            if (provider is IEmberMakingSource making)
                EmberMakingSession.ResolveSlot(making,key,slot);
            else if (provider is not IEmberWorkbenchSource source ||
                source.Rooms.Count(r=>r!=null && r.slot==slot && Codec.Equal(r.key,key))!=1)
                throw new InvalidOperationException("房间和槽没有唯一登记。");
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void RebindPanels(EmberLevelWorkbench[] panels,string scope,RoomKey key,string slot,long version)
        {
            var active=Room;
            if (_closing || _rotationPending || _commandBusy || _drag!=null || _preview!=null ||
                _scope!=null && (!HasAccess || _scope!=scope) || _rooms.Values.Any(room=>room.IsInteracting || room.Making!=null))
                throw new InvalidOperationException("工作区正在切换、已失效或有未结束的操作。请先结束操作并核对工作区。");
            if (active==null ? key!=null || slot!=null || version!=-1 :
                key==null || !Codec.Equal(active.Key,key) || active.Session.Slot!=slot || active.Session.Version!=version)
                throw new InvalidOperationException("请确认当前来源、房间、槽和草稿版本后再加入。");
            var rooms=_rooms.Values.ToArray();
            EmberLevelEditSession.Serial(()=>
            {
                foreach (var room in rooms)
                {
                    var edit=room.Session;
                    if (!room.Alive || room.Source==null)
                        throw new InvalidOperationException("原房间来源已失效，请核对适配器。");
                    CheckReboundSlot(room.Source,edit.Key,edit.Slot);
                    edit.MakingSource();
                    edit.MakingStamp();
                }
                return true;
            });
            if (active!=Room || _closing || _rotationPending || _rooms.Count!=rooms.Length ||
                active!=null && active.Session.Version!=version ||
                !panels.SequenceEqual(EmberLevelWorkbench.ExistingPanels()) ||
                rooms.Any(r=>!r.Alive || r.IsInteracting) || EmberLevelEditSession.Playing ||
                !EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring,scope) ||
                panels.Any(w=>!w || !Attached(w) && _contexts.ContainsKey(w)))
                throw new InvalidOperationException("复核期间来源或窗口已变化，请等待旧绑定释放。");

            // 先分配全部新句柄。发布段只替换托管引用，不调用窗口、适配器或扩展回调。
            var next=new Dictionary<EditorWindow,Binding>(_windows);
            var bindings=new Binding[panels.Length];
            for (int i=0;i<panels.Length;i++)
            {
                var panel=panels[i];
                panel.Repaint();
                bindings[i]=next[panel]=panel.Binding?.Active==true?panel.Binding:new Binding(panel,()=>panel.HasAccess);
            }
            foreach (var room in rooms) room.Session.InvalidatePlans();
            for (int i=0;i<panels.Length;i++) panels[i].ApplySignedBinding(scope,bindings[i]);
            _windows=next;
            ForgetReload();
        }
        #endregion
    }
}
