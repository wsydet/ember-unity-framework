using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>同一张图共用一个实例。节点与房间、槽的对应由登记适配器提供。</summary>
    public sealed class EmberGraphPanel
    {
        #region 内部参数
        private readonly string _adapter;
        private readonly UnityEngine.Object _graph;
        private Vector2 _pan;
        private float _scale=1;
        private EmberRoomGraphConnection _edge;
        private EmberGraphTicket _ticket;
        internal bool Previewing => _ticket!=null && !_ticket.closed;
        public EmberWorkbenchExtension Extension { get; }
        public string Selected { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Available() => _graph && EmberRoomGraphService.FindAdapters(_graph).Contains(_adapter);

        private void Draw(EmberRoomCanvas c,Rect viewport)
        {
            var source=EmberRoomGraphService.ResolveCandidates(_adapter,_graph,c);
            var snapshot=source.Read(_graph);
            if (_ticket?.closed==true || _ticket?.canvas!=c) _ticket=null;
            var shown=_ticket?.After ?? snapshot;
            var ev=Event.current;
            if (viewport.Contains(ev.mousePosition))
            {
                if (ev.type==EventType.MouseDrag && ev.button==2) { _pan+=ev.delta; ev.Use(); c.Repaint(); }
                if (ev.type==EventType.ScrollWheel)
                {
                    var cursor=ev.mousePosition-viewport.position;
                    float scale=Mathf.Clamp(_scale*Mathf.Pow(1.1f,-ev.delta.y),.1f,3);
                    _pan=cursor-(cursor-_pan)*(scale/_scale);
                    _scale=scale;
                    ev.Use();
                    c.Repaint();
                }
            }
            var prior=Handles.color;
            GUI.BeginGroup(viewport);
            try
            {
                EditorGUI.DrawRect(new Rect(Vector2.zero,viewport.size),new Color(.06f,.095f,.09f));
                Vector2 Endpoint(string room,string port)
                {
                    var node=shown.Nodes.Single(n=>n.Id==room);
                    return _pan+_scale*(node.GraphPosition+Vector2.Scale(node.GraphSize,node.Ports.Single(p=>p.Id==port).Anchor));
                }
                foreach (var line in shown.Connections)
                {
                    var a=Endpoint(line.FromRoom,line.FromPort);
                    var b=Endpoint(line.ToRoom,line.ToPort);
                    if (ev.type==EventType.Repaint)
                    {
                        Handles.color=_ticket==null?new Color(.54f,.98f,.75f):new Color(1,.75f,.25f);
                        Handles.DrawAAPolyLine(3,a,b);
                    }
                    var center=(a+b)/2;
                    if (_ticket==null && GUI.Button(new Rect(center-new Vector2(18,12),new Vector2(36,24)),line.Bidirectional?"↔":"→"))
                    {
                        _edge=line;
                        c.Right=true;
                        c.RightScroll=Vector2.zero;
                        GUIUtility.ExitGUI();
                    }
                }
                Selected=null;
                foreach (var node in shown.Nodes)
                {
                    var rect=new Rect(_pan+node.GraphPosition*_scale,node.GraphSize*_scale);
                    var entry=source.Room(_graph,node.Id);
                    bool current=Codec.Equal(entry?.key,c.Key);
                    if (current) Selected=node.Id;
                    EditorGUI.DrawRect(rect,current?new Color(.17f,.46f,.35f):new Color(.17f,.24f,.26f));
                    var inner=new Rect(rect.x+5,rect.y+23,rect.width-10,rect.height-28);
                    var doc=entry==null?null:c.RoomSnapshot(entry);
                    if (doc==null && entry!=null && entry.key.adapterId==c.Source.Id && !node.Preview)
                        doc=c.Source.Read(Codec.Copy(entry.key)).document;
                    GUI.Label(new Rect(rect.x+4,rect.y+1,rect.width-8,20),node.Title+(doc==null?"":"  "+doc.size.x+"×"+doc.size.y),EditorStyles.boldLabel);
                    if (inner.width>0 && inner.height>0)
                    {
                        if (doc!=null)
                        {
                            float k=Mathf.Min(inner.width/doc.size.x,inner.height/doc.size.y);
                            var thumb=new Rect(inner.center-doc.size*k/2,doc.size*k);
                            EditorGUI.DrawRect(thumb,new Color(.04f,.08f,.075f));
                            foreach (var part in doc.parts)
                                EditorGUI.DrawRect(new Rect(thumb.x+part.anchor.x*k,thumb.yMax-(part.anchor.y+part.size.y)*k,
                                    Mathf.Max(2,part.size.x*k),Mathf.Max(2,part.size.y*k)),new Color(.52f,.83f,.64f));
                        }
                        else if (node.Preview) GUI.DrawTexture(inner,node.Preview,ScaleMode.ScaleToFit);
                    }
                    if (entry!=null && ev.type==EventType.MouseDown && ev.button==0 && ev.clickCount==2 && rect.Contains(ev.mousePosition))
                    {
                        ev.Use();
                        var workspace=c.Workspace;
                        string nodeId=node.Id;
                        var expected=Codec.Copy(entry.key);
                        c.Jump(entry.key,current?c.Edit.Slot:entry.slot);
                        if (workspace?.Room is { } target && Codec.Equal(target.Key,expected))
                            target.TrialGraph=level=>EmberRoomGraphService.MakingRevision(_adapter,_graph,nodeId,expected,level);
                        GUIUtility.ExitGUI();
                    }
                }
                GUI.Label(new Rect(6,2,viewport.width-12,20),_ticket==null?"双击进入房间 · 点连线选候选 · 中键平移 · 滚轮缩放":"双端候选预览 · 尚未写入");
            }
            finally { Handles.color=prior; GUI.EndGroup(); }
        }

        private void Inspector(EmberRoomCanvas c)
        {
            var source=EmberRoomGraphService.ResolveCandidates(_adapter,_graph,c);
            if (_ticket?.closed==true || _ticket?.canvas!=c) _ticket=null;
            // 窄窗属性页不会绘制拼接图，按当前房间身份独立解析选中节点。
            var shown=_ticket?.After ?? source.Read(_graph);
            Selected=shown.Nodes.LastOrDefault(node=>Codec.Equal(source.Room(_graph,node.Id)?.key,c.Key))?.Id;
            GUILayout.Label("房间图  /  "+(Selected??"当前房间未在图中"),EditorStyles.boldLabel);
            var dirty=source.Targets(_graph).Append(_graph).Any(t=>EditorUtility.IsDirty(t));
            EmberRoomPanels.Label((dirty?"有未保存修改":"已保存")+" · 未实跑");
            if (_ticket!=null)
            {
                EmberRoomPanels.Label(_ticket.Impact);
                if (GUILayout.Button("确认双端写入"))
                {
                    EmberRoomGraphService.ConfirmInsertion(_ticket);
                    _edge=null;
                    c.Status="已写入 · 使用 Unity 撤销整组，保存后再实跑";
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("取消候选")) { c.Cancel(); GUIUtility.ExitGUI(); }
                return;
            }
            var lines=shown.Connections;
            if (_edge!=null && !lines.Any(e=>e.FromRoom==_edge.FromRoom && e.ToRoom==_edge.ToRoom &&
                e.FromPort==_edge.FromPort && e.ToPort==_edge.ToPort && e.Bidirectional==_edge.Bidirectional)) _edge=null;
            foreach (var line in lines)
                if (GUILayout.Button(line.FromRoom+"/"+line.FromPort+" → "+line.ToRoom+"/"+line.ToPort))
                { _edge=line; GUIUtility.ExitGUI(); }
            if (_edge==null) return;
            EmberRoomPanels.Label("选中 "+_edge.FromRoom+" → "+_edge.ToRoom);
            foreach (var item in source.Candidates(_graph,_edge,c.Key,c.Edit.Slot,c.Edit.Snapshot()))
            {
                if (!string.IsNullOrEmpty(item.leftError) || !string.IsNullOrEmpty(item.rightError))
                    EmberRoomPanels.Label(item.id+" · "+item.leftError+" "+item.rightError);
                else if (GUILayout.Button("预览 "+item.id))
                {
                    _ticket=EmberRoomGraphService.PreviewInsertion(_adapter,_graph,c,_edge,item.id);
                    GUIUtility.ExitGUI();
                }
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberGraphPanel(string adapter,UnityEngine.Object graph)
        {
            _adapter=adapter;
            _graph=graph;
            Extension=new EmberWorkbenchExtension {id="ember.room.graph",title="房间图",panel=EmberPanel.Graph,
                available=Available,draw=Draw,inspector=Inspector};
        }
        #endregion
    }
}
