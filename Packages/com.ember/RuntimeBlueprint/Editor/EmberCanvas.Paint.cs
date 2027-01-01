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
        private GUIStyle _label;
        private double _stateUntil;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private static Color Rgb(int n) => new Color32((byte)(n >> 16), (byte)(n >> 8), (byte)n, 255);
        private Vector2 At(Vector2 v) => _origin + v * _scale;
        private static void Fill(Rect r, Color c) => EditorGUI.DrawRect(r, c);
        private void Text(Rect r, string text, Color c, int size = 13, bool bold = false, bool left = false)
        {
            _label ??= new GUIStyle(EditorStyles.label) { padding = new RectOffset(), clipping = TextClipping.Clip };
            _label.fontSize = size;
            _label.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            _label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _label.normal.textColor = c;
            GUI.Label(r, text, _label);
        }

        private void Caption(Vector2 p, string s, Color c, int size = 14, bool bold = false)
        {
            var q = At(p);
            Text(new Rect(q.x - 140, q.y - 24, 280, 48), s, c, Mathf.Clamp(Mathf.RoundToInt(size * _scale), 10, 24), bold);
        }

        private bool ActionRect(Rect r, string title, bool on = false, bool enabled = true)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            Fill(r, on ? Rgb(0x24534f) : hover ? LINE : BG);
            Text(r, title, !enabled ? Rgb(0x647283) : on ? MINT : WHITE, 13, on);
            if (enabled) EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
            return enabled && GUI.Button(r, new GUIContent("", title), GUIStyle.none);
        }

        private void Stroke(Color color, float width, params Vector2[] points)
        {
            for (int i = 0; i < points.Length; i++) points[i] = At(points[i]);
            Handles.color = color;
            Handles.DrawAAPolyLine(width, Array.ConvertAll(points, v => (Vector3)v));
        }

        private void Shape(Color fill, Color edge, float width, params Vector2[] points)
        {
            var v = new Vector3[points.Length + 1];
            for (int i = 0; i < points.Length; i++) v[i] = At(points[i]);
            v[^1] = v[0];
            Handles.color = fill;
            Handles.DrawAAConvexPolygon(v);
            Handles.color = edge;
            Handles.DrawAAPolyLine(width, v);
        }

        private static Vector2 Unit(float a) => new(Mathf.Sin(a), -Mathf.Cos(a));
        private void Orbit(Vector2 p, float r, int sides, Color fill, Color edge, float width)
        {
            var v = new Vector2[sides];
            for (int i = 0; i < sides; i++) v[i] = p + Unit(i * 2 * Mathf.PI / sides) * r;
            Shape(fill, edge, width, v);
        }

        private void GridText(Vector2 p, float width, string title, Color ink, int size, bool bold=false)
        {
            var q=At(p);
            float pixels=width*_scale;
            int font=Mathf.Clamp(Mathf.RoundToInt(size*_scale),10,22);
            _label.fontSize=font;
            _label.fontStyle=bold ? FontStyle.Bold : FontStyle.Normal;
            if (_label.CalcSize(new GUIContent(title)).x>pixels)
            {
                int length=Math.Min(title.Length, Mathf.CeilToInt(pixels));
                while (length>0 && _label.CalcSize(new GUIContent(title.Substring(0,length)+"…")).x>pixels) length--;
                title=title.Substring(0,length)+"…";
            }
            Text(new Rect(q.x-pixels/2,q.y-font,pixels,font*2),title,ink,font,bold);
        }

        private void Manager(Item node)
        {
            float s = _managers.Scale;
            var p = node.Center;
            if (node.Node.Id != 0 && node.Node.Equals(_data.ScenePublisher))
                Orbit(p + new Vector2(24,-22)*s, 5*s, 12, MINT, BG, 1);
            Orbit(p,35*s,6,node.Ready ? Rgb(0x1a3548) : PANEL,node.Ready ? BLUE : AMBER,1.5f);
            GridText(p-Vector2.up*10*s,51*s,node.Order.ToString("00"),node.Ready ? BLUE : AMBER,11);
            GridText(p+Vector2.up*10*s,55*s,ShortName(node.Title),WHITE,12,true);
        }

        private void Cube(Item node)
        {
            var c = node.Ready ? MINT : node.Status == "失败" ? AMBER : MUTED;
            var p=node.Center;
            float s=_modules.Scale;
            float factor=s;
            var a=new Vector2(31,-16)*factor;
            var b=new Vector2(-31,-16)*factor;
            var d=new Vector2(0,34)*factor;
            Shape(Color.Lerp(BG,c,.43f),c,1.6f,p,p+a,p+a+b,p+b);
            Shape(Color.Lerp(BG,c,.24f),c,1.6f,p,p+a,p+a+d,p+d);
            Shape(Color.Lerp(BG,c,.12f),c,1.6f,p,p+b,p+b+d,p+d);
            Stroke(c,2,p+b*.8f+d*.3f,p+b*.21f+d*.3f);
            Stroke(c,2,p+b*.8f+d*.46f,p+b*.4f+d*.46f);
            float width = _modules.Dense ? 101 : 125;
            GridText(p+Vector2.up*47*s,width*s,ShortName(node.Title),WHITE,13,true);
            GridText(p+Vector2.up*69*s,width*s,$"P{node.Phase} · {node.Status}",c,11);
        }

        private void State(Vector2 p, float r, string title, string label, bool active, bool paused)
        {
            var c = active ? AMBER : MUTED;
            Orbit(p,r,72,active ? Rgb(0x3c3533) : PANEL,active && Now<_stateUntil ? WHITE : c,active ? 3 : 1);
            Orbit(p,r-6,72,active ? Rgb(0x3c3533) : PANEL,Color.Lerp(BG,c,.36f),1);
            for (int k=0;k<48;k++)
            {
                var d=Unit(k*Mathf.PI/24);
                Stroke(k%6==0 ? c : LINE,k%6==0 ? 3 : 1,p+d*(r+4),p+d*(r+(k%6==0 ? 11 : 7)));
            }
            if (paused)
                for (int k=0;k<32;k++)
                    Stroke(VIOLET,2,p+Unit(k*Mathf.PI/16)*(r+14),p+Unit((k+.6f)*Mathf.PI/16)*(r+14));
            if (active)
            {
                var q=p-Vector2.up*32;
                if (paused) for (int k=-1;k<=1;k+=2) Stroke(VIOLET,4,q+new Vector2(5*k,-9),q+new Vector2(5*k,9));
                else Shape(c,c,1,q+new Vector2(-6,-10),q+new Vector2(10,0),q+new Vector2(-6,10));
            }
            GridText(p-Vector2.up*(active ? 0 : 8),r*1.72f,ShortName(title),WHITE,active ? 19 : 14,true);
            GridText(p+Vector2.up*(active ? 29 : 14),r*1.75f,label,c,12);
        }

        private void States()
        {
            var d=_data;
            bool pause=d.EditorPaused || d.ClockPaused==true || d.Reasons?.Count>0;
            Caption(new Vector2(152,21),"顶层状态机",AMBER,15,true);
            State(CurrentPoint,78,d.Current.Type,pause ? "暂停" : "当前",d.Current.Id!=0,pause);
            State(PreviousPoint,54,d.Previous.Type ?? "无记录","前态",false,false);
            State(OverlayPoint,47,d.Overlays.Count==0 ? "无" : d.Overlays[0].Node.Type,
                $"覆盖 {d.Overlays.Count}",false,d.Overlays.Count>0);
            string reasons=d.Reasons==null ? "来源未知" : d.Reasons.Count==0 ? "无来源" :
                string.Join(" / ",d.Reasons.Select(x=>(x.Source==EmberPauseSource.User ? "用户" :
                    x.Source==EmberPauseSource.Internal ? "内部" : "未知")+" "+x.Owner+" "+x.Code));
            GridText(new Vector2(157,_board.y-47),300,$"暂停  编辑器 {Flag(d.EditorPaused)}   逻辑 {Flag(d.ClockPaused)}   {reasons}",pause ? VIOLET : MUTED,12);
            string last=d.LastResult.HasValue ? $"#{d.LastResult.Value.Request}  {d.LastResult.Value.Status}" : "未知";
            GridText(new Vector2(157,_board.y-22),300,$"转场 {d.ActiveRequest?.ToString() ?? "无进行中"}    最近 {last}",AMBER,12);
            var rect=new Rect(At(new Vector2(4,40)),new Vector2(300,_board.y-40)*_scale);
            GUI.Label(rect,new GUIContent("",$"{d.Previous.Type} → {d.Current.Type}\n覆盖栈（顶向下）\n"+
                string.Join("\n",d.Overlays.Select(o=>o.Node.Type+" · "+o.Scene))+
                $"\n暂停  {reasons}\nUnity ×{d.UnityScale}  逻辑 ×{d.ClockScale}"),GUIStyle.none);
        }

        private void Page(Item item)
        {
            var p=item.Center;
            var h=item.Bounds.height*.5f-1;
            bool top=item.Top;
            var c=item.Row.Cached ? AMBER : top ? VIOLET : MUTED;
            Shape(top ? Rgb(0x493a66) : item.Ready ? Rgb(0x324054) : PANEL,c,1,
                p+new Vector2(-124,-h),p+new Vector2(134,-h),p+new Vector2(124,h),p+new Vector2(-134,h));
            GridText(p-Vector2.up*10,238,item.Level,item.Ready ? WHITE : MUTED,12,true);
            p+=Vector2.up*10;
            GridText(p+Vector2.left*101,46,top ? "栈顶" : item.Role,c,11);
            GridText(p+Vector2.left*26,99,ShortName(item.Title),WHITE,12,true);
            GridText(p+Vector2.right*47,44,$"#{item.Node.Id}",VIOLET,11);
            GridText(p+Vector2.right*98,54,item.Status,item.Ready && !item.Row.Blocked ? MINT : AMBER,11);
        }

        private void Legend(Section group,string title,Color color)
        {
            var p=new Vector2(group.Area.center.x,group.Area.y+20);
            GridText(p,group.Area.width,title,color,15,true);
            if (group.Hidden>0) GridText(p+Vector2.up*19,group.Area.width,$"分页隐藏 {group.Hidden}   ·   {group.Page+1}/{group.Pages}",MUTED,11);
        }

        private void Graph()
        {
            float grid = Mathf.Max(14,19*_scale);
            for (float y=_origin.y%grid;y<_view.height;y+=grid)
                for (float x=_origin.x%grid;x<_view.width;x+=grid) Fill(new Rect(x,y,1,1),Rgb(0x2a3543));
            States();
            PaintFlows();
            Legend(_managers,$"管理器   /   {_managers.Items.Count(n=>n.Ready)} 就绪 · {_managers.Items.Count} 个   批次 {Flag(_data.BatchInitialized)}",BLUE);
            Legend(_modules,$"业务模块   /   {_modules.Items.Count(n=>n.Ready)} 激活 · {_modules.Items.Count} 声明",MINT);
            Legend(_pages,_layerSummary,VIOLET);
            Legend(_cache,$"已关闭 · 等待复用   /   {_cache.Items.Count}",AMBER);
            var q=new Vector2(_pages.Area.center.x,_pages.Area.yMax+16);
            GridText(q,280,$"显示 {_pages.Items.Count(n=>n.Ready)}   模态锁 {_pages.Items.Count(n=>n.Row.Blocked)}   遮挡 {_pages.Items.Count(n=>n.Row.Covered)}",MINT,13,true);
            GridText(q+Vector2.up*21,280,$"组间不排序 · 同层并列 · 双击定位",MUTED,11);
            foreach (var n in _draw)
            {
                if (n.Type==Kind.Manager) Manager(n);
                else if (n.Type==Kind.Module) Cube(n);
                else Page(n);
                bool flash=n.Id==_flashId && Now<_flashEnd;
                if (n.Id!=_selected && n.Id!=_hover && !flash && n.Glow<=Now) continue;
                var r=n.Bounds;
                var color=flash || n.Glow>Now ? AMBER : WHITE;
                foreach (int x in new[]{-1,1})
                foreach (int y in new[]{-1,1})
                {
                    var v=r.center+Vector2.Scale(r.size*.5f,new Vector2(x,y));
                    Stroke(color,2,v-Vector2.right*(x*7),v,v-Vector2.up*(y*7));
                }
            }
        }

        private void Hover(float w,float h)
        {
            if (!_items.TryGetValue(_hover,out var n) || !_draw.Contains(n)) return;
            var p=n.Row;
            string[] lines=n.Type!=Kind.Page ? new[]{n.Title,n.Node.Assembly,$"{Number(n)}    顺序 {n.Order}    {n.Info}"} :
                new[]{n.Title+"   "+Number(n)+"   ·   代次 "+Presentation(n.Node),n.Node.Type,
                $"{n.Role}    所属主页 #{p.Owner.Id}    在栈 {Flag(p.Index>=0)}    {p.State}    {p.OpenStage}",
                $"显示 {Flag(p.Visible)}   输入意图 {Flag(p.InteractionIntent)}   交互 {Flag(p.Interactable)}   射线 {Flag(p.Raycasts)}",
                $"模态阻断 {Flag(p.Blocked)}   遮挡 {Flag(p.Covered)}   弹窗覆盖 {Flag(p.PopupCover)}",
                $"视口接管 {Flag(p.Takeover)}   视口覆盖 {Flag(p.ViewportCover)}   退场 {Flag(p.Closing)}",
                $"{p.Context ?? "上下文未知"}   {p.SortSource}   ·   {n.Level}",
                $"层 {p.LayerValue}   排序 {p.Order}   渲染 {p.RenderOrder}   绑定 {p.Binding}   暂停 {Flag(p.State==Ember.UI.PageState.Paused)}",
                $"自动销毁 {Flag(p.AutoDestroy)}   延迟 {p.Delay:0.##} 秒   剩余 {p.Remaining?.ToString("0.0秒") ?? "—"}   缓存 {Flag(p.Cached)}"};
            var m=Event.current.mousePosition;
            float width=Mathf.Min(w-20,520),height=lines.Length*21+16;
            var r=new Rect(Mathf.Clamp(m.x+width+18>w ? m.x-width-12 : m.x+12,8,w-width-8),
                Mathf.Clamp(m.y+12,6,h-height-6),width,height);
            Fill(r,PANEL);
            Fill(new Rect(r.x,r.y,3,r.height),VIOLET);
            for(int i=0;i<lines.Length;i++) Text(new Rect(r.x+12,r.y+8+i*21,width-20,21),lines[i],i==0 ? WHITE : MUTED,12,i==0,true);
        }

        private void Offline()
        {
            var center = _view.size / 2;
            float scale = Mathf.Clamp(_view.height / 490, .68f, 1.25f);
            var origin = center - Vector2.up * (40 * scale);
            Vector3 Point(float x, float y) => origin + new Vector2(x, y) * scale;
            void Face(Color tint, params Vector3[] vertices)
            {
                Handles.color = tint;
                Handles.DrawAAConvexPolygon(vertices);
            }
            // 等距顶面与折回的三道棱，左面负空间切出 E。
            Face(Rgb(0xffd084), Point(-51,-31),Point(0,-59),Point(51,-31),Point(0,-4));
            Face(Rgb(0xda5826), Point(4,2),Point(54,-25),Point(54,30),Point(4,58));
            Face(AMBER, Point(-54,-25),Point(-41,-18),Point(-41,37),Point(-54,30));
            foreach (int y in new[] { 0, 21, 42 })
            {
                int x = y == 21 ? -13 : -4;
                float rise = (x + 41) * .55f;
                Face(AMBER, Point(-41,y-18),Point(x,y-18+rise),Point(x,y-5+rise),Point(-41,y-5));
            }
            float w = _view.width;
            Text(new Rect(0,origin.y+72*scale,w,36),"Ember   运行蓝图",WHITE,23,true);
            Text(new Rect(0,origin.y+72*scale+42,w,26),EditorApplication.isPlaying ?
                "等待框架就绪，随后自动连接" : "当前离线   ·   在 Unity 中开始播放后自动连接",MUTED,14);
        }

        private void Header(float w)
        {
            Fill(new Rect(0,0,w,88),PANEL);
            Fill(new Rect(0,0,4,44),AMBER);
            Text(new Rect(14,0,140,44),"Ember  运行蓝图",WHITE,16,true,true);
            Text(new Rect(158,0,170,44),Online ? $"实时 · 只读  #{_data.Generation}" :
                EditorApplication.isPlaying ? "等待会话" : "未运行 · 离线",Online ? MINT : MUTED,13,true,true);
            SearchBar(w);
            Text(new Rect(w-163,8,62,28),$"{_zoom:P0}",MUTED);
            if (ActionRect(new Rect(w-98,8,86,28),"适配视图")) { _pan=default; _zoom=1; }
            string SceneName(string id) => _data.Scenes.FirstOrDefault(s=>s.Handle==id).Name ?? "未知";
            string Loaded() => string.Join(" + ",_data.Scenes.Select(s=>s.Name+(s.Loaded ? "" : "（加载中）")));
            string scenes=$"框架常驻  {SceneName(_data.FrameworkScene)}      活动  {SceneName(_data.ActiveScene)}      加载  {Loaded()}";
            string state=$"FSM 承载  {_data.BackingScene ?? "未知"}      业务发布  {_data.BusinessScene ?? "未知"}      队列缺口  {_gap}";
            if (ActionRect(new Rect(w-99,51,87,26),_motion ? "动效开" : "动效关",_motion)) _motion=!_motion;
            float infoWidth = Mathf.Max(0, w - 430);
            Text(new Rect(14,41,infoWidth,22),scenes,WHITE,12,false,true);
            Text(new Rect(14,62,infoWidth,22),state,AMBER,12,false,true);
            GUI.Label(new Rect(14,42,infoWidth,46),new GUIContent("",scenes+"\n"+state),GUIStyle.none);
        }

        private void Pager(Section g, string title, float x,float y,float width,Color c)
        {
            bool create = !EditorApplication.isPlayingOrWillChangePlaymode &&
                (g == _modules || g == _managers && Ember.Core.Editor.EmberDevelopmentAccess.SourceVisible);
            Text(new Rect(x+8,y,width-(create ? 103 : 72),29),create ? title : $"{title}   {g.Page+1}/{g.Pages}",c,12,true,true);
            if (create && ActionRect(new Rect(x+width-94,y+2,28,25),"+",true,
                !EditorApplication.isCompiling && !EditorApplication.isUpdating))
            {
                try { EmberCreationWizard.Open(g == _managers); }
                catch (System.Exception ex) { _last = ex.Message; }
            }
            for(int j=0;j<2;j++)
            {
                int next=g.Page+(j==0 ? -1 : 1);
                if (!ActionRect(new Rect(x+width-64+j*30,y+2,28,25),j==0 ? "<" : ">",false,next>=0 && next<g.Pages)) continue;
                g.Page=next;
                g.Dirty=true;
                _hover=0;
                _repaint();
            }
        }

        private void Footer(float w,float h)
        {
            Fill(new Rect(0,h-90,w,90),PANEL);
            float step=w/4;
            Pager(_managers,"管理器",0,h-90,step,BLUE);
            Pager(_modules,"业务模块",step,h-90,step,MINT);
            Pager(_pages,"UI",step*2,h-90,step,VIOLET);
            Pager(_cache,"缓存",step*3,h-90,step,AMBER);
            Fill(new Rect(0,h-60,w,1),LINE);
            bool selected=_items.TryGetValue(_selected,out var n);
            Text(new Rect(12,h-56,w-365,25),selected ? $"{Number(n)}   {n.Title}   ·   {n.Node.Assembly}" : "未选择节点",WHITE,13,true,true);
            Text(new Rect(w-348,h-56,184,25),_last,AMBER,12);
            TraceControl(w,h,n);
            Text(new Rect(12,h-31,w-24,25),selected ? n.Info : "拖动画布平移    滚轮缩放    搜索 ↑ ↓ 选择、Enter 定位    右键源码    双击 UI 核验场景对象",MUTED,12,false,true);
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal void Draw(Vector2 size)
        {
            float w=size.x,h=size.y;
            _view=new Rect(0,88,w,Mathf.Max(1,h-178-(Tracing ? 108 : 0)));
            LayoutBoard();
            SearchInput(w);
            Header(w);
            Footer(w,h);
            if (Tracing) Timeline(w,h-198);
            if (Online) InputCanvas();
            GUI.BeginGroup(_view);
            var color=Handles.color;
            try
            {
                if (Event.current.type==EventType.Repaint)
                {
                    Fill(new Rect(Vector2.zero,_view.size),BG);
                    if (Online) Graph();
                    else
                    {
                        Offline();
                    }
                }
            }
            finally { Handles.color=color; GUI.EndGroup(); }
            if (_results) Results(w);
            else if (Online && Event.current.type==EventType.Repaint) Hover(w,h);
        }
        #endregion
    }
}
