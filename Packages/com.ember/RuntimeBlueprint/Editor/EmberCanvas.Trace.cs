using System.Diagnostics;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    internal sealed partial class EmberCanvas
    {
        #region 内部参数
        private const int HISTORY = 256;
        private const int ROWS = 3;
        private EmberFact[] _history;
        private EmberNode _traced;
        private long _started, _received;
        private int _offset;
        private bool Tracing => _history != null && _session?.Tracing == true;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private bool Supported(Item n)
        {
            if (_session == null || !Online || Invalid || n == null || n.Node.Id == 0) return false;
            if (n.Type == Kind.Manager) return n.Ready && _data.ScenePublisher.Equals(n.Node);
            return n.Type == Kind.Page && !n.Row.Cached && !n.Row.Closing &&
                n.Row.State is Ember.UI.PageState.Opened or Ember.UI.PageState.Paused or Ember.UI.PageState.ViewHidden &&
                _session.LivePage(n.Row, false);
        }

        private void Stop()
        {
            _session?.StopTrace();
            _history = null;
            _traced = default;
            _started = _received = _offset = 0;
        }

        private void ToggleTrace()
        {
            if (Tracing)
            {
                Stop();
                _last = "追踪已停止";
            }
            else if (_items.TryGetValue(_selected, out var item) && Supported(item) &&
                _session.StartTrace(item.Node))
            {
                _started = Stopwatch.GetTimestamp();
                _traced = item.Node;
                _history = new EmberFact[HISTORY];
                _last = "";
            }
            else _last = "无法追踪 · 请重选有效来源";
            _repaint();
        }

        private bool ReadTrace()
        {
            if (_history == null) return false;
            if (!Tracing || !_items.TryGetValue(_selected, out var item) ||
                !item.Node.Equals(_traced) || !Supported(item))
            {
                Stop();
                _last = "追踪已失效 · 请重新开启";
                return true;
            }
            var rows = _session.DrainTrace();
            foreach (var row in rows)
            {
                if (row.Generation != _data.Generation || !row.From.Equals(_traced)) continue;
                _history[_received++ % HISTORY] = row;
                if (_offset > 0) _offset = Mathf.Min(HISTORY - 1, _offset + 1);
            }
            return rows.Count != 0;
        }

        private void TraceControl(float w, float h, Item n)
        {
            if (!Tracing && !Supported(n))
            {
                Text(new Rect(w-159,h-56,150,25),n == null ? "追踪关闭" : "当前节点不可追踪",MUTED,12);
                return;
            }
            if (ActionRect(new Rect(w-159,h-56,148,25),Tracing ? "停止追踪" :
                n.Type == Kind.Manager ? "追踪场景发布" : "追踪页面呈现",Tracing)) ToggleTrace();
        }

        private static string EndName(EmberNode node) => node.Id == 0 ? "未知" : $"#{node.Id}";

        private void Timeline(float w, float y)
        {
            Fill(new Rect(0,y,w,108),PANEL);
            Fill(new Rect(0,y,w,2),MINT);
            long count = System.Math.Min(HISTORY, _received);
            Text(new Rect(12,y+3,w-150,24),
                $"追踪中  #{_traced.Id}    合并 0    历史覆盖 {_received-count}    丢失 {_session.TraceLost}    待取 {_session.TracePending}    保留 {count}",
                MINT,12,true,true);
            if (ActionRect(new Rect(w-136,y+4,60,22),"更早",false,_offset+ROWS<count)) _offset+=ROWS;
            if (ActionRect(new Rect(w-72,y+4,60,22),"更新",false,_offset>0)) _offset=Mathf.Max(0,_offset-ROWS);
            if (count==0) Text(new Rect(12,y+38,w-24,28),"等待该节点的新事件 · 只记录开启后的回调",MUTED,12);
            for (int i=0; i<ROWS && i+_offset<count; i++)
            {
                var f = _history[(_received-1-i-_offset)%HISTORY];
                double ms = (f.Timestamp-_started)*1000d/Stopwatch.Frequency;
                var r = new Rect(12,y+28+i*25,w-24,24);
                string line = $"序 {f.Sequence}    +{ms:0.0} ms    帧 {f.Frame}    {f.Kind} · {f.Stage}    " +
                    $"{(_traced.Binding.HasValue ? "显示代次" : "请求")} {f.Request}    来源 {EndName(f.From)} → 去向 {EndName(f.To)}";
                Text(r,line,i==0 ? WHITE : MUTED,12,false,true);
                if (Event.current.type == EventType.ContextClick && r.Contains(Event.current.mousePosition))
                {
                    SourceMenu(f.From, () => Tracing && _traced.Equals(f.From) &&
                        System.Array.Exists(_history, row => row.Sequence == f.Sequence), true);
                    Event.current.Use();
                }
                GUI.Label(r,new GUIContent("",line),GUIStyle.none);
            }
        }
        #endregion
    }
}
