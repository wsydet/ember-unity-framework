using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberToneOperation { Room, Chapter, Create, UndoChapter, RedoChapter }

    /// <summary>项目原工作图的只读投影。切章、改配置或撤销须更新版本。</summary>
    public sealed class EmberToneChapter
    {
        public readonly string Id,Revision;
        private readonly EmberToneSettings _settings;
        public EmberToneSettings Settings => _settings.Copy();
        public EmberToneChapter(string id,string revision,EmberToneSettings settings)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(revision))
                throw new ArgumentException("缺少章节身份或版本");
            EmberTone.Validate(settings);
            Id=id; Revision=revision; _settings=settings.Copy();
        }
    }

    public interface IEmberToneWorld
    {
        EmberToneCatalog Catalog { get; }
        EmberToneChapter Chapter(EmberWorkspaceContext view);
        // 只接收章节、创建和章节历史操作。由项目复核图版本，提交并回读，失败撤销并抛错。
        void Change(EmberWorkspaceContext view,EmberToneChapter expected,EmberToneOperation operation,EmberToneSettings value);
    }

    public sealed partial class EmberWorkspaceCommands
    {
        internal Func<EmberToneOperation,EmberToneSettings,EmberToneChapter,IEmberToneWorld,EmberWorkspaceResult> tone;
        public EmberWorkspaceResult SetRoomTone(EmberToneSettings value) =>
            tone?.Invoke(EmberToneOperation.Room,value,null,null)??Expired();
    }

    /// <summary>放在项目 Navigation 回调内。每个窗口持有自己的实例，未点击应用的设置只用于预览。</summary>
    public sealed class EmberTonePanel
    {
        #region 内部参数
        private EmberWorkspaceStamp _stamp;
        private EmberToneCatalog _catalog;
        private EmberToneChapter _chapter;
        private EmberToneSettings _room,_defaults,_newRoom;
        private int _tab;
        private string _message;
        private string[] _labels,_ids,_backgrounds,_effects;
        private static readonly string[] Tabs={"章节","当前房间","新建房间"};
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string Pick(string label,string value,string[] options)
        {
            int index=string.IsNullOrEmpty(value)?0:value==EmberTone.OFF?1:Array.IndexOf(options,value,2);
            if (index<0)
            {
                index=options.Length;
                options=options.Append("缺失 · "+value).ToArray();
            }
            using var row=new EditorGUILayout.HorizontalScope();
            GUILayout.Label(label,GUILayout.Width(54));
            int next=EditorGUILayout.Popup(index,options);
            if (GUILayout.Button("恢复",GUILayout.Width(42))) return "";
            if (index==next || next<0) return value;
            return next==0?"":next==1?EmberTone.OFF:options[next];
        }

        private void Edit(EmberToneSettings value)
        {
            int index=value.mode==EmberToneMode.Inherit?0:value.mode==EmberToneMode.None?1:
                Array.FindIndex(_ids,2,id=>id==value.toneId);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("基调",GUILayout.Width(54));
                var labels=_labels;
                if (index<0)
                {
                    index=labels.Length;
                    labels=labels.Append("缺失 · "+value.toneId).ToArray();
                }
                int next=EditorGUILayout.Popup(index,labels);
                if (next!=index && next>=0)
                {
                    value.mode=next==0?EmberToneMode.Inherit:next==1?EmberToneMode.None:EmberToneMode.Explicit;
                    value.toneId=_ids[next];
                }
            }
            value.background=Pick("背景",value.background,_backgrounds);
            value.effect=Pick("后处理",value.effect,_effects);
        }

        private void Reset(EmberWorkspaceContext view,EmberToneChapter chapter,EmberToneCatalog catalog)
        {
            _stamp=view.Stamp;
            _chapter=chapter;
            _catalog=catalog;
            _defaults=chapter.Settings;
            _room=EmberTone.Read(view);
            _newRoom=new EmberToneSettings();
            _labels=new[]{"继承","无基调"}.Concat(catalog.Tones.Select(t=>t.Label+(t.Missing?"（缺失）":""))).ToArray();
            _ids=new[]{"",""}.Concat(catalog.Tones.Select(t=>t.Id)).ToArray();
            _backgrounds=new[]{"跟随上级","关闭"}.Concat(catalog.Backgrounds).ToArray();
            _effects=new[]{"跟随上级","关闭"}.Concat(catalog.Effects).ToArray();
            _message=null;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Draw(EmberWorkspaceContext view,EmberWorkspaceCommands commands,IEmberToneWorld world,
            Action<EmberToneResult> preview=null)
        {
            if (view.Role!=EmberWorkspaceRole.World || world?.Catalog==null) return;
            var chapter=world.Chapter(view);
            if (_stamp?.SameTarget(view.Stamp)!=true || _chapter.Id!=chapter.Id ||
                _chapter.Revision!=chapter.Revision || _catalog!=world.Catalog)
                Reset(view,chapter,world.Catalog);
            GUILayout.Label("章节 "+chapter.Id+"  ·  "+view.Stamp.Room,EditorStyles.boldLabel);
            _tab=GUILayout.Toolbar(_tab,Tabs);
            var value=_tab==0?_defaults:_tab==1?_room:_newRoom;
            using var readOnly=new EditorGUI.DisabledScope(view.Phase!=null || EditorApplication.isPlayingOrWillChangePlaymode);
            if (value==null)
            {
                GUILayout.Label("旧房保留原画面，启用后点击应用才会写入。");
                if (GUILayout.Button("启用房间基调")) _room=new EmberToneSettings();
                return;
            }
            Edit(value);
            var resolved=_catalog.Resolve(_tab==0?_defaults:chapter.Settings,_tab==0?new EmberToneSettings():value);
            preview?.Invoke(resolved);
            GUILayout.Label($"背景 {resolved.Background??"默认"} ({resolved.BackgroundSource}) · 后处理 {resolved.Effect??"默认"} ({resolved.EffectSource})",
                EditorStyles.wordWrappedMiniLabel);
            if (!string.IsNullOrEmpty(resolved.Warning)) EditorGUILayout.HelpBox(resolved.Warning,MessageType.Warning);
            void Submit(EmberToneOperation op)
            {
                var result=commands.tone?.Invoke(op,value,_chapter,world)??new EmberWorkspaceResult("Tone","命令已失效");
                _message=result.Reason??"已完成";
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(_tab==2?"创建房间":"应用"))
                    Submit(_tab==2?EmberToneOperation.Create:_tab==0?EmberToneOperation.Chapter:EmberToneOperation.Room);
                if (_tab==0)
                {
                    if (GUILayout.Button("撤销章节")) Submit(EmberToneOperation.UndoChapter);
                    if (GUILayout.Button("重做章节")) Submit(EmberToneOperation.RedoChapter);
                }
                if (GUILayout.Button("放弃")) _stamp=null;
            }
            if (!string.IsNullOrEmpty(_message)) GUILayout.Label(_message,EditorStyles.wordWrappedMiniLabel);
        }
        #endregion
    }
}

namespace Ember.LevelAuthoring.Editor
{
    using Editing;

    internal sealed partial class EmberWorkbenchSession
    {
        private void BindTone(EmberWorkspaceCommands commands,EmberLevelWorkbench window,
            EmberWorkspaceContext view,EmberWorkspace.Registration entry)
        {
            commands.tone=(operation,value,expected,world)=>
            {
                try
                {
                    // 使用已有世界窗导航输入门禁。运行及暂停状态一律拒绝，不扩展通用写权限。
                    string reason=Denied(window,view,entry,EmberWorkspaceAction.Jump);
                    if (reason!=null || view.Role!=EmberWorkspaceRole.World || _drag!=null ||
                        Room.Making!=null || EditorApplication.isPlayingOrWillChangePlaymode)
                        return new EmberWorkspaceResult("Permission",reason??"请在世界窗结束拖动及制作试玩后操作");
                    EmberTone.Validate(value);
                    _commandBusy=true;
                    try
                    {
                        if (world!=null)
                        {
                            var current=world.Chapter(view);
                            if (current.Id!=expected.Id || current.Revision!=expected.Revision)
                                throw new InvalidOperationException("章节已变化，请重试");
                        }
                        if (operation==EmberToneOperation.Room)
                        {
                            using var host=new EmberLevelEditSession.HostScope(Room.Session);
                            var doc=view.Snapshot();
                            EmberTone.Write(doc,value);
                            Propose(Room,view,doc);
                            Room.Confirm();
                        }
                        else
                        {
                            world.Change(view,expected,operation,value.Copy());
                            EmberTone.Notify(entry.Source);
                        }
                        Repaint();
                        return new EmberWorkspaceResult("Tone");
                    }
                    finally { _commandBusy=false; }
                }
                catch (ExitGUIException) { throw; }
                catch (Exception ex) { return new EmberWorkspaceResult("Tone",ex.Message); }
            };
        }
    }
}
