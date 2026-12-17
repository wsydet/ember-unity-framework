using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    internal sealed partial class EmberCanvas
    {
        #region 内部参数
        // 结果是一次查询的身份快照。复用实例也必须重新匹配显示代次。
        private readonly List<Item> _matches = new();
        private string _query = "";
        private int _cursor, _flashId;
        private bool _results;
        private double _flashEnd;
        private const string FIND = "EmberBlueprintFind";
        private const int RESULT_ROWS = 5;

        private Item _previousClick;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private string Number(Item n) => n.Node.Id == 0 ? $"声明 {n.Order}" : $"#{n.Node.Id}";

        private int Hit(Vector2 p)
        {
            foreach (var n in _draw) if (n.Bounds.Contains(p)) return n.Id;
            return -1;
        }

        private void SelectNode(int id)
        {
            if (_selected != id) Stop();
            _selected = id;
            _last = "";
        }

        private void Locate(Item item, bool same)
        {
            if (!same || item.Node.Presentation < 0 || _session == null || !_session.TryLocate(item.Row, out var target))
            {
                _last = "无法定位 · 实例或显示已失效";
                return;
            }
            EditorGUIUtility.PingObject(target);
            _last = $"已在层级定位 #{item.Node.Id}";
        }

        private void SourceMenu(EmberNode node, Func<bool> current, bool trace = false)
        {
            if (node.Type == null) return;
            var session = _session;
            EmberSourceIndex.Show(node, () => Online && _session == session && !Invalid &&
                node.Generation == _data.Generation && current(), message =>
            {
                _last = message;
                _repaint();
                EditorUtility.DisplayDialog("源码定位", message, "确定");
            }, trace);
        }

        private void Context(Vector2 point)
        {
            int index = Hit(point);
            if (index > 0)
            {
                var item = _items[index];
                SourceMenu(item.Node, () => _items.TryGetValue(index, out var live) && live == item);
                return;
            }
            EmberNode State() => Vector2.Distance(point, CurrentPoint) <= 78 ? _data.Current :
                Vector2.Distance(point, PreviousPoint) <= 54 ? _data.Previous :
                Vector2.Distance(point, OverlayPoint) <= 47 && _data.Overlays.Count > 0 ? _data.Overlays[0].Node : default;
            var node = State();
            SourceMenu(node, () => node.Equals(State()));
        }

        private void InputCanvas()
        {
            var e = Event.current;
            var local = e.mousePosition - _view.position;
            if (e.type==EventType.MouseMove || e.type==EventType.MouseLeaveWindow || e.type==EventType.ScrollWheel)
            {
                int hit = e.type==EventType.MouseMove && _view.Contains(e.mousePosition) ? Hit((local-_origin)/_scale) : -1;
                int hover = hit>0 && _items[hit].Type!=Kind.State ? hit : -1;
                if (_hover!=hover) { _hover=hover; _repaint(); }
            }
            if (e.type==EventType.MouseDown) { _hover=-1; }
            if (e.rawType == EventType.MouseUp) _drag = false;
            if (_drag && e.type == EventType.MouseDrag)
            {
                _pan += e.delta;
                e.Use();
                _repaint();
            }
            else if (_view.Contains(e.mousePosition))
            {
                if (e.type == EventType.ContextClick)
                {
                    Context((local - _origin) / _scale);
                    e.Use();
                }
                else if (e.type == EventType.ScrollWheel)
                {
                    float next = Mathf.Clamp(_zoom * Mathf.Pow(1.09f,-e.delta.y), .8f, 2.8f);
                    Vector2 cursor = local - _view.size*.5f;
                    _pan = cursor - (cursor-_pan)*(next/_zoom);
                    _zoom = next;
                    e.Use();
                    _repaint();
                }
                else if (e.type == EventType.MouseDown && (e.button==0 || e.button==2))
                {
                    int index = Hit((local-_origin)/_scale);
                    if (index>0 && e.button==0)
                    {
                        bool same = _previousClick == _items[index];
                        _previousClick = _items[index];
                        SelectNode(index);
                        if (e.clickCount==2 && _items[index].Type==Kind.Page) Locate(_items[index], same);
                    }
                    else _drag=true;
                    e.Use();
                    _repaint();
                }
            }
        }
        private void FindNodes(string query)
        {
            _query=query;
            _matches.Clear();
            _cursor=0;
            string term=query.Trim();
            _results=term.Length>0;
            if (!_results) return;
            bool identity=term.StartsWith("#",StringComparison.Ordinal);
            long.TryParse(term.TrimStart('#'),out long number);
            foreach (var group in new[]{_managers,_modules,_pages,_cache})
            foreach (var n in group.Items)
                if (n.Node.Id==number && number>0 ||
                    !identity && (n.Order==number || n.Node.Type.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0 || n.Title.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0))
                    _matches.Add(n);
        }

        private void Reveal()
        {
            if (_matches.Count==0) return;
            var n=_matches[_cursor];
            _results=false;
            GUI.FocusControl(null);
            if (!_items.TryGetValue(n.Id,out var live) || live!=n ||
                n.Type==Kind.Page && (n.Node.Presentation<0 ||
                    n.Row.Visible==true && !n.Row.Closing && _session!=null && !_session.TryLocate(n.Row,out _)))
            {
                _last=n.Node.Presentation<0 ? "显示未确认 · 仅逻辑入栈" : "目标已失效 · 请重新搜索";
                _repaint();
                return;
            }
            LayoutBoard();
            var g=n.Type==Kind.Manager ? _managers : n.Type==Kind.Module ? _modules : n.Row.Cached ? _cache : _pages;
            if (!g.Visible.Contains(n))
            {
                int index=g.Type==Kind.Page ? n.Order-1 : g.Sorted.IndexOf(n);
                if (index<0 || g.Capacity<1) return;
                g.Page=index/g.Capacity;
                g.Dirty=true;
                LayoutBoard();
            }
            if (!g.Visible.Contains(n)) return;
            // 保留缩放与已可见轴的位置，只移动越界的部分。
            float Shift(float a,float b,float limit) =>
                b-a>limit-16 ? (limit-a-b)*.5f : a<8 ? 8-a : b>limit-8 ? limit-8-b : 0;
            var min=At(n.Bounds.min);
            var max=At(n.Bounds.max);
            _pan+=new Vector2(Shift(min.x,max.x,_view.width),Shift(min.y,max.y,_view.height));
            _hover=0;
            SelectNode(n.Id);
            _flashId=n.Id;
            _lit=true;
            _flashEnd=EditorApplication.timeSinceStartup+.85;
            _last="已定位节点";
            _repaint();
        }

        private Rect FindBox(float w) => new(w-224-Mathf.Clamp(w-510,130,270),14,Mathf.Clamp(w-510,130,270),17);
        private Rect ResultBox(float w) => new(Mathf.Min(FindBox(w).x,w-437),43,426,
            32+Math.Min(RESULT_ROWS,_matches.Count)*37);
        private int FirstMatch => _cursor/RESULT_ROWS*RESULT_ROWS;

        private void SearchInput(float w)
        {
            var e=Event.current;
            if (e.type==EventType.KeyDown && (_results || GUI.GetNameOfFocusedControl()==FIND))
            {
                if (e.keyCode==KeyCode.Escape) { _results=false; GUI.FocusControl(null); }
                else if (e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter) Reveal();
                else if ((e.keyCode==KeyCode.DownArrow || e.keyCode==KeyCode.UpArrow) && _matches.Count>0)
                {
                    _cursor=(_cursor+_matches.Count+(e.keyCode==KeyCode.DownArrow ? 1 : -1))%_matches.Count;
                    _results=true;
                }
                else return;
                e.Use();
                _repaint();
            }
            if (e.type!=EventType.MouseDown) return;
            if (FindBox(w).Contains(e.mousePosition))
            {
                if (!_results) FindNodes(_query);
                return;
            }
            var box=ResultBox(w);
            if (_results && box.Contains(e.mousePosition))
            {
                int i=FirstMatch+Mathf.FloorToInt((e.mousePosition.y-box.y-31)/37);
                if (e.button==0 && i>=FirstMatch && i<_matches.Count) { _cursor=i; Reveal(); }
                e.Use();
                return;
            }
            _results=false;
            GUI.FocusControl(null);
        }

        private void SearchBar(float w)
        {
            var box=FindBox(w);
            GUI.SetNextControlName(FIND);
            string value=GUI.TextField(box,_query,EditorStyles.toolbarSearchField);
            if (value!=_query) FindNodes(value);
            if (_query.Length==0 && GUI.GetNameOfFocusedControl()!=FIND)
                Text(new Rect(box.x+17,box.y,box.width-17,17),box.width<155 ? "搜索节点" : "搜索名称 / 编号",MUTED,11,false,true);
            for (int j=0;j<2;j++)
                if (ActionRect(new Rect(box.xMax+3+j*27,9,25,26),j==0 ? "↑" : "↓",false,_matches.Count>0))
                {
                    _cursor=(_cursor+_matches.Count+(j==0 ? -1 : 1))%_matches.Count;
                    _results=true;
                }
        }

        private void Results(float w)
        {
            var box=ResultBox(w);
            Fill(box,LINE);
            Fill(new Rect(box.x+1,box.y+1,box.width-2,box.height-2),PANEL);
            Text(new Rect(box.x+12,box.y,400,30),_matches.Count==0 ? "没有匹配的节点" :
                $"匹配  {_cursor+1} / {_matches.Count}       ↑ ↓ 选择     Enter 定位     Esc 收起",MUTED,12,false,true);
            for (int j=FirstMatch;j<Math.Min(FirstMatch+RESULT_ROWS,_matches.Count);j++)
            {
                var n=_matches[j];
                var row=new Rect(box.x+3,box.y+31+(j-FirstMatch)*37,420,36);
                bool page=n.Type==Kind.Page, module=n.Type==Kind.Module;
                bool valid=_items.ContainsKey(n.Id);
                Fill(row,row.Contains(Event.current.mousePosition) ? LINE : j==_cursor ? Rgb(0x244251) : BG);
                Text(new Rect(row.x+10,row.y,62,36),page ? "UI 栈" : module ? "业务模块" : "管理器",
                    page ? VIOLET : module ? MINT : BLUE,12,true,true);
                string info=$"{Number(n)}   {n.Info}";
                Text(new Rect(row.x+82,row.y,334,19),n.Title,WHITE,13,true,true);
                GUI.Label(row,new GUIContent("",n.Title),GUIStyle.none);
                Text(new Rect(row.x+82,row.y+18,334,17),valid ? info : "已失效",valid ? MUTED : AMBER,11,false,true);
            }
        }
        #endregion
    }
}
