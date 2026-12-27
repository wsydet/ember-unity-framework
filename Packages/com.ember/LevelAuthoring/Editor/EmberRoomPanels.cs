using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public static class EmberRoomPanels
    {
        #region 内部参数
        public const string PAGE = "ember.room.properties";
        internal sealed class State
        {
            internal EmberEnvironment environment;
            internal Vector2Int count;
            internal string port;
            internal long version=-1;
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Act(string title,Action action)
        {
            if (!GUILayout.Button(title)) return;
            action();
            GUI.FocusControl(null);
            GUIUtility.ExitGUI();
        }

        internal static void Label(string text) => GUILayout.Label(text,EditorStyles.wordWrappedLabel);

        internal static void References(IEnumerable<RoomKey> keys)
        {
            foreach (var k in keys)
                Label(k.graphGuid+"  /  "+k.roomId+"  /  "+k.placementId);
        }

        private static void Summary(EmberRoomCanvas c,Rect area)
        {
            var doc=c.Edit.Snapshot();
            var model=c.Source is IEmberRoomGeometry ? new EmberRoomGeometry(c.Source,c.Key).Options(doc).current:null;
            string kind=c.Source is IEmberEnvironmentSource source ? EmberEnvironment.Resolve(source,c.Key,doc).effective:"";
            string title="房间属性  "+(model==null?"":model.screens.x+"×"+model.screens.y+"  ")+kind;
            if (!GUI.Button(area,title)) return;
            c.Jump(c.Key,c.Edit.Slot,PAGE);
            GUIUtility.ExitGUI();
        }

        private static string Describe(Document doc, EmberRoomModel model) =>
            $"{model.id} · {model.screens.x}×{model.screens.y} 屏\n外框 {doc.size.x}×{doc.size.y}    核心 {doc.core.width}×{doc.core.height}";

        private static void Geometry(EmberRoomCanvas c, State state, Document doc)
        {
            var rule=new EmberRoomGeometry(c.Source,c.Key);
            var sizes=rule.Options(doc);
            GUILayout.Label("修改房形  /  左上固定",EditorStyles.boldLabel);
            if (!string.IsNullOrEmpty(sizes.unavailable)) { Label(sizes.unavailable); return; }
            Label(Describe(doc,sizes.current));
            if (c.ResizeCandidate!=null)
            {
                Label("试玩候选 "+c.ResizeCandidate.screens);
                if (c.Making==null) Act("重新预检候选",()=>c.Propose(rule.Resize(c.Edit,c.ResizeCandidate)));
                Act("移除候选",()=>c.ResizeCandidate=null);
            }
            if (c.Preview!=null)
            {
                var after=c.Preview.After;
                Label("橙色原框 → 绿色新框\n"+Describe(after,rule.Options(after).current));
                Act("确认房型 · 仅写草稿",()=>{
                    c.Confirm();
                    c.Fit(new Rect(Vector2.zero,after.size));
                });
                Act("取消房型",c.Cancel);
                foreach (var issue in c.Preview.Impact.applyBlocks) Label("禁止应用 · "+issue);
                return;
            }
            void Try(EmberRoomModel model)
            {
                c.Cancel();
                if (c.Making!=null) c.ResizeCandidate=rule.Remember(c.Edit,model.id,model.screens);
                else c.Propose(rule.Resize(c.Edit,model.id,model.screens));
            }
            if (state.version!=c.Edit.Version)
            {
                state.version=c.Edit.Version;
                state.count=sizes.current.screens;
            }
            for (int i=0;i<sizes.choices.Length;i+=2)
            {
                using var row=new EditorGUILayout.HorizontalScope();
                foreach (var item in sizes.choices.Skip(i).Take(2))
                {
                    if (!string.IsNullOrEmpty(item.unavailable)) Label(item.title+" · "+item.unavailable);
                    else Act(item.title,()=>Try(item));
                }
            }
            if (!string.IsNullOrEmpty(sizes.customId))
            {
                Label("自定义屏数  "+sizes.minimum+" 至 "+sizes.maximum);
                state.count=EditorGUILayout.Vector2IntField("",state.count);
                Act("预览自定义房型",()=>Try(new EmberRoomModel {id=sizes.customId,screens=state.count}));
            }
            var frame=c.Frame(doc);
            foreach (var port in frame.ports)
                Act(port.label+" → "+port.target,()=>{
                    state.port=port.id;
                    c.Locate((port.start+port.end)/2);
                });
            foreach (var issue in frame.issues)
                Act("定位 · "+issue.message,()=>c.Locate(issue.point,issue.member));
        }

        private static void Environment(EmberRoomCanvas c, State state, Document doc, IEmberEnvironmentSource source)
        {
            var env=state.environment ??= new EmberEnvironment(c);
            var view=EmberEnvironment.Resolve(source,c.Key,doc);
            GUILayout.Space(6);
            GUILayout.Label("关卡种类  /  环境",EditorStyles.boldLabel);
            var options=source.Categories(c.Key);
            var ids=options.Select(k=>k.id).Prepend("").ToArray();
            var labels=options.Select(k=>k.label+" · "+k.id).Prepend("继承").ToArray();
            int index=Array.IndexOf(ids,view.selected);
            if (index<0) { index=labels.Length; labels=labels.Append("缺失 "+view.selected).ToArray(); }
            int next=index;
            using (new EditorGUI.DisabledScope(c.Making!=null)) next=EditorGUILayout.Popup(index,labels);
            if (next>=0 && next<ids.Length && next!=index) { env.Select(ids[next]); GUIUtility.ExitGUI(); }
            if (!string.IsNullOrEmpty(view.warning)) EditorGUILayout.HelpBox(view.warning,MessageType.Warning);
            if (view.preset==null) return;
            Label("生效 "+view.effective+" · "+view.source+"\n共享预设 "+view.preset.id+" · "+view.preset.revision);
            if (c.White) Label("白盒已绕过环境效果");
            using (new EditorGUI.DisabledScope(c.White || !source.CanEditPreset(view.preset.id)))
            {
                if (env.PausedPreset!=null)
                {
                    Act("继续预览 · "+env.PausedPreset,env.Resume);
                    Act("放弃暂停的参数",env.Forget);
                }
                foreach (var p in view.preset.parameters)
                {
                    var current=env.Temporary?.parameters.Single(t=>t.id==p.id).value ?? p.value;
                    Label(p.label+"  "+p.value+" → "+current);
                    var value=EditorGUILayout.Slider(current,p.minimum,p.maximum);
                    if (current!=value) { env.Preview(p.id,value); GUIUtility.ExitGUI(); }
                }
                if (env.Active)
                {
                    GUILayout.Label("临时预览 · 不随房间保存",EditorStyles.boldLabel);
                    Act("取消临时预览",c.Cancel);
                }
                Label("共享引用 · "+view.preset.references.Length);
                References(view.preset.references);
                if (c.Making!=null) return;
                if (env.Active) Act("确认写入共享预设",env.Confirm);
                if (env.CanRestore) Act("恢复上次共享预设",env.Restore);
            }
        }

        private static void Inspector(EmberRoomCanvas c)
        {
            var state=c.PanelState;
            var doc=c.Edit.Snapshot();
            if (c.Source is IEmberRoomGeometry) Geometry(c,state,doc);
            if (c.Source is IEmberEnvironmentSource source && c.Preview==null) Environment(c,state,doc,source);
            Label("房间定义影响范围");
            References(c.Source.Read(c.Key).references.Prepend(c.Key).GroupBy(k=>Codec.Hash(k)).Select(g=>g.First()));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberWorkbenchExtension[] Properties() => new[] {
            new EmberWorkbenchExtension {allowInMaking=true,id=PAGE,panel=EmberPanel.Page,title="房间属性",
                draw=(c,r)=>c.Draw(),inspector=Inspector},
            new EmberWorkbenchExtension {id=PAGE+".summary",panel=EmberPanel.Properties,title="房间属性",draw=Summary}
        };
        #endregion
    }
}
