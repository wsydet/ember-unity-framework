using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>可选。静态轮廓、样式、资源、保护或规则变化时同步换版。空值禁止复用。
    /// 提供者不得在返回后修改已交给画布的轮廓或样式。仅作用于绘制，不影响命中与提交。</summary>
    public interface IEmberCanvasRevision
    {
        string CanvasRevision(RoomKey room,string slot);
    }

    public sealed partial class EmberRoomCanvas
    {
        #region 内部参数
        private readonly struct Edge
        {
            internal readonly Vector2 a,b;
            internal Edge(Vector2 a,Vector2 b) { this.a=a; this.b=b; }
            internal float X(float y) => Mathf.Lerp(a.x,b.x,(y-a.y)/(b.y-a.y));
        }

        private sealed class Surface
        {
            internal string owner,id;
            internal int contour,index;
            internal bool right;
            internal Edge edge;
            internal Vector2 Point => right?edge.b:edge.a;
            internal bool Same(Surface s) => s!=null && owner==s.owner && id==s.id && contour==s.contour && index==s.index;
        }

        private sealed class Ink
        {
            internal Shape shape;
            internal EmberCanvasStyle style;
            internal bool dim,dynamic;
            internal (bool essential,int layer,long order) sortKey;
        }

        private sealed class StaticDrawing
        {
            internal EmberWorkspaceStamp stamp;
            internal string revision,scope,phase;
            internal Rect viewport;
            internal bool white,overlay,hold,hide;
            internal EmberCanvasMode mode;
            internal EmberGuides guides;
            internal HashSet<string> owners;
            internal Ink[] inks;
        }

        private StaticDrawing _staticDrawing;
        private Surface _first,_second;
        private Scope _drawing;
        internal bool ShowComponents;
        internal readonly HashSet<(string owner,string id)> HiddenComponents=new();
        private bool GameWhite => White && Making?.IsAttached==true;
        private bool DrawArt => Making==null || Making.Independent;
        private static readonly Color Mint=new(.54f,1,.66f);
        private static readonly Color Lilac=new(.82f,.72f,1);
        private static readonly Color Gold=new(1,.78f,.26f);
        private const float MEASURE_EPSILON=.0001f;
        public string Measurement { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Guide(EmberGuides flag) => !HideGuides && (Guides&flag)!=0;
        private static Rect Bounds(Vector2 a,Vector2 b) => new(Vector2.Min(a,b),Vector2.Max(a,b)-Vector2.Min(a,b));
        private Rect Box(Rect r) => Bounds(ToScreen(r.min),ToScreen(r.max));
        private static void Line(Vector2 a,Vector2 b,Color color,bool dotted=false,float width=1)
        {
            Handles.color=color;
            if (dotted) Handles.DrawDottedLine(a,b,4);
            else Handles.DrawAAPolyLine(width,a,b);
        }

        private static void Border(Rect r,Color color,bool dotted=false)
        {
            Vector2 lt=r.min,rb=r.max,rt=new(r.xMax,r.yMin),lb=new(r.xMin,r.yMax);
            Line(lt,rt,color,dotted); Line(rt,rb,color,dotted); Line(rb,lb,color,dotted); Line(lb,lt,color,dotted);
        }

        private static void Tag(Vector2 pos,string title,Color color)
        {
            if (string.IsNullOrEmpty(title)) return;
            var style=new GUIStyle(EditorStyles.miniBoldLabel){normal={textColor=color}};
            var size=style.CalcSize(new GUIContent(title))+new Vector2(8,3);
            var r=new Rect(pos,size);
            EditorGUI.DrawRect(r,new Color(.04f,.08f,.07f,.88f));
            GUI.Label(new Rect(pos+new Vector2(4,1),size),title,style);
        }

        private static void Arrow(Vector2 a,Vector2 direction,Color color)
        {
            if (direction==Vector2.zero) return;
            Vector2 v=direction.normalized,b=a+v*24,side=Vector2.Perpendicular(v)*4;
            Line(a,b,color,false,2);
            Line(b,b-v*7+side,color); Line(b,b-v*7-side,color);
        }

        private Ink[] Inks(Document doc,List<Shape> dynamicShapes=null)
        {
            try { return ReadInks(doc,dynamicShapes); }
            catch { _staticDrawing=null; FallbackArt(); throw; }
        }

        private void FallbackArt()
        {
            _hold=false;
            if (White && Making?.Following!=true) RestoreDisplay(false);
        }

        internal static Color FillColor(EmberCanvasRole role,Color tint,bool white)
        {
            var color=white && role==EmberCanvasRole.Hazard?tint:
                role==EmberCanvasRole.Action?Lilac:role==EmberCanvasRole.Essential?Gold:
                white?new Color(.9f,.96f,.93f):new Color(.24f,.57f,.42f);
            color.a=tint.a;
            return color;
        }

        private bool Visible(Ink ink)
        {
            if (GameWhite) return ink.style.role==EmberCanvasRole.Essential ||
                !ink.shape.visual && !ink.shape.inactive && !EmberObjectContext.IsPlaceholder(ink.shape) &&
                ink.style.role is EmberCanvasRole.Solid or EmberCanvasRole.Surface or EmberCanvasRole.Action or EmberCanvasRole.Hazard;
            if (White && ink.style.role==EmberCanvasRole.Decoration) return false;
            if (!White && ink.style.role==EmberCanvasRole.Action && !Guide(EmberGuides.Actions) && !Overlay && !_hold)
                return false;
            return !White || !ink.shape.visual || EmberObjectContext.IsPlaceholder(ink.shape) ||
                ink.style.role==EmberCanvasRole.Essential;
        }

        private Ink[] Drawing(Document doc,EmberWorkspaceContext view)
        {
            try { return ReadDrawing(doc,view); }
            catch { _staticDrawing=null; FallbackArt(); throw; }
        }

        private Ink[] ReadDrawing(Document doc,EmberWorkspaceContext view)
        {
            if (view!=null && view.Visible && view.DraftVersion==view.Stamp.ConfirmedVersion &&
                Preview==null && AppearancePreview==null && Making==null &&
                HiddenComponents.Count==0 && Source is IEmberCanvasRevision source)
            {
                var revision=source.CanvasRevision(Key,Edit.Slot);
                if (!string.IsNullOrWhiteSpace(revision))
                {
                    var scope=Codec.Json(Scope);
                    // 一次绘制只取一次登记快照。缓存只保留遮挡静态轮廓的 owner，不持有旧回调。
                    var entries=Display.Entries.ToDictionary(x=>x.Key,x=>x.Value);
                    var cached=_staticDrawing;
                    if (cached==null || !view.Stamp.SameTarget(cached.stamp) || cached.revision!=revision ||
                        cached.scope!=scope || cached.phase!=Phase || !cached.viewport.Equals(Viewport) ||
                        cached.white!=White || cached.overlay!=Overlay || cached.hold!=_hold ||
                        cached.hide!=HideGuides || cached.mode!=Mode || cached.guides!=Guides ||
                        !cached.owners.SetEquals(entries.Keys))
                    {
                        cached=new StaticDrawing {stamp=view.Stamp,revision=revision,scope=scope,phase=Phase,
                            viewport=Viewport,white=White,overlay=Overlay,hold=_hold,hide=HideGuides,mode=Mode,
                            guides=Guides,owners=new HashSet<string>(entries.Keys),
                            inks=ReadInks(doc,null,onlyStatic:true,dynamic:entries)};
                    }
                    var result=entries.Count==0?cached.inks:
                        Merge(cached.inks,ReadInks(doc,null,onlyDynamic:true,dynamic:entries));
                    _staticDrawing=cached;
                    return result;
                }
            }
            _staticDrawing=null;
            return ReadInks(doc,null);
        }

        // 与完整读取的稳定排序一致，同键时文档项在登记项之前。
        private static Ink[] Merge(Ink[] document,Ink[] display)
        {
            if (display.Length==0) return document;
            if (document.Length==0) return display;
            var result=new Ink[document.Length+display.Length];
            int i=0,j=0;
            while (i<document.Length && j<display.Length)
                result[i+j]=document[i].sortKey.CompareTo(display[j].sortKey)<=0?document[i++]:display[j++];
            Array.Copy(document,i,result,i+j,document.Length-i);
            Array.Copy(display,j,result,i+j,display.Length-j);
            return result;
        }

        private Ink[] ReadInks(Document doc,List<Shape> dynamicShapes,bool onlyStatic=false,bool onlyDynamic=false,
            Dictionary<string,EmberCanvasDisplay.Item> dynamic=null)
        {
            using var timing=EmberWorkspaceTiming.Measure(onlyDynamic?"ReadInks.Dynamic":"ReadInks");
            var list=new List<Ink>();
            dynamic??=Display.Entries.ToDictionary(x=>x.Key,x=>x.Value);
            var byId=doc.parts.Where(p=>!onlyDynamic || dynamic.ContainsKey(p.id)).ToDictionary(x=>x.id);
            var layers=doc.layers.ToDictionary(x=>x.id);
            var seen=new HashSet<(string,string)>();
            var view=View;
            var s=_drawing??Scope;
            void Add(Shape h,EmberCanvasStyle style)
            {
                if (h.marker && !EmberObjectContext.IsPlaceholder(h) || !seen.Add((h.ownerId,h.id)) ||
                    HiddenComponents.Contains((h.ownerId,h.id)) && !dynamic.ContainsKey(h.ownerId)) return;
                var layer=byId.TryGetValue(h.ownerId,out var p)?h.DisplayLayer(p,doc):null;
                if (layer!=null && !Selection.Visible(layer,s)) return;
                var ink=new Ink {shape=h,style=style,dynamic=dynamic.ContainsKey(h.ownerId),dim=s.Dimmed(layer)};
                if (!Visible(ink)) return;
                ink.sortKey=(style.role==EmberCanvasRole.Essential,p==null?int.MaxValue:layers[layer].order,
                    p==null?0:(long)p.order+style.orderOffset);
                list.Add(ink);
            }
            if (!onlyDynamic)
            {
                var context=Objects;
                var snapshot=Preview==null?doc.CloneSnapshot():doc.Copy();
                foreach (var h in context.Components(snapshot,view))
                    if (!dynamic.ContainsKey(h.ownerId)) Add(h,context.Style(byId[h.ownerId],h) ??
                        new EmberCanvasStyle {role=h.visual?EmberCanvasRole.Decoration:EmberCanvasRole.Solid});
            }
            if (!onlyStatic)
            foreach (var item in dynamic)
            foreach (var h in item.Value.read())
                if (h.ownerId==item.Key)
                {
                    // 动态提供者只读取一次。隐藏层和关闭辅助线只影响显示，不改变主段及保护范围。
                    dynamicShapes?.Add(h);
                    Add(h,item.Value.style(h));
                }
            return list.OrderBy(i=>i.sortKey).ToArray();
        }

        // 每条水平带对所有闭环同时按奇偶配对，孔与离岛共享同一规则，不描瓦片内边。
        private void Fill(Shape h,Color color)
        {
            var edges=new List<Edge>();
            foreach (var path in h.paths.Where(p=>!p.open))
            {
                var a=path.points.Last();
                foreach (var b in path.points)
                {
                    if (a.y!=b.y) edges.Add(new Edge(a,b));
                    a=b;
                }
            }
            var levels=edges.SelectMany(e=>new[]{e.a.y,e.b.y}).Distinct().OrderBy(y=>y).ToArray();
            Handles.color=color;
            for (int i=1;i<levels.Length;i++)
            {
                float lo=levels[i-1],hi=levels[i],mid=(lo+hi)/2;
                var band=edges.Where(e=>(e.a.y>mid)!=(e.b.y>mid)).OrderBy(e=>e.X(mid)).ToArray();
                for (int j=1;j<band.Length;j+=2)
                {
                    var a=band[j-1]; var b=band[j];
                    if (a.a.x==a.b.x && b.a.x==b.b.x)
                    {
                        var rect=Box(Rect.MinMaxRect(a.a.x,lo,b.a.x,hi));
                        EditorGUI.DrawRect(Rect.MinMaxRect(Mathf.Round(rect.xMin),Mathf.Round(rect.yMin),
                            Mathf.Round(rect.xMax),Mathf.Round(rect.yMax)),color);
                        continue;
                    }
                    var points=new Vector3[]{ToScreen(new Vector2(a.X(lo),lo)),ToScreen(new Vector2(b.X(lo),lo)),
                        ToScreen(new Vector2(b.X(hi),hi)),ToScreen(new Vector2(a.X(hi),hi))};
                    if (White) Handles.DrawSolidRectangleWithOutline(points,color,Color.clear);
                    else Handles.DrawAAConvexPolygon(points);
                }
            }
        }

        private static IEnumerable<Surface> Supports(Ink[] inks)
        {
            foreach (var ink in inks)
            {
                var h=ink.shape;
                if (h.inactive || h.observation || h.visual || ink.style.role is not (EmberCanvasRole.Solid or EmberCanvasRole.Surface)) continue;
                for (int k=0;k<h.paths.Length;k++)
                {
                    var path=h.paths[k];
                    var ps=path.points;
                    for (int i=path.open?1:0;i<ps.Length;i++)
                    {
                        var a=ps[(i+ps.Length-1)%ps.Length]; var b=ps[i];
                        // 同时限制绝对高度误差和短边坡度，仅影响量尺，不投平原始轮廓。
                        var span=Mathf.Abs(a.x-b.x);
                        if (span==0 || Mathf.Abs(a.y-b.y)>MEASURE_EPSILON*Mathf.Min(1,span)) continue;
                        var middle=(a+b)*.5f;
                        if (path.open?h.normal.y<0:!Selection.Hits(h,new Rect(middle-Vector2.up*.0001f,Vector2.zero),0)) continue;
                        if (inks.Any(other=>!other.shape.inactive && !other.shape.observation && !other.shape.visual && other.style.role==EmberCanvasRole.Solid &&
                            Selection.Hits(other.shape,new Rect(middle+Vector2.up*.0001f,Vector2.zero),0))) continue;
                        yield return new Surface {owner=h.ownerId,id=h.id,contour=k,index=i,edge=a.x<b.x?new Edge(a,b):new Edge(b,a)};
                    }
                }
            }
        }

        private void Measure(Vector2 p)
        {
            var hit=Supports(Inks(Edit.Snapshot())).OrderBy(s=>Mathf.Min(Vector2.Distance(s.edge.a,p),Vector2.Distance(s.edge.b,p))).FirstOrDefault();
            if (hit==null) throw new InvalidOperationException("没有可测的支撑边");
            hit.right=p.x>(hit.edge.a.x+hit.edge.b.x)/2;
            if (_first==null || _second!=null) { _first=hit; _second=null; Status="已选起点，请点第二条边"; }
            else _second=hit;
        }

        private void Ruler(Ink[] inks)
        {
            Measurement="";
            if (_first==null) return;
            var surfaces=Supports(inks).ToArray();
            Surface Find(Surface old)
            {
                var s=surfaces.FirstOrDefault(x=>x.Same(old));
                if (s!=null) s.right=old.right;
                return s;
            }
            var start=Find(_first); var end=Find(_second);
            if (start==null) return;
            var a=ToScreen(start.Point);
            Line(ToScreen(start.edge.a),ToScreen(start.edge.b),Gold,false,3);
            if (end==null) return;
            var b=ToScreen(end.Point);
            Line(a,new Vector2(b.x,a.y),Gold,true); Line(new Vector2(b.x,a.y),b,Gold,true);
            float lo=start.edge.a.x,hi=start.edge.b.x;
            foreach (var edge in surfaces.Select(x=>x.edge).Where(e=>Mathf.Abs(e.a.y-start.Point.y)<=MEASURE_EPSILON &&
                Mathf.Abs(e.b.y-start.Point.y)<=MEASURE_EPSILON)
                .OrderBy(e=>start.right?-e.b.x:e.a.x))
                if (edge.a.x<=hi && edge.b.x>=lo) { lo=Mathf.Min(lo,edge.a.x); hi=Mathf.Max(hi,edge.b.x); }
            var delta=end.Point-start.Point;
            Measurement=$"净距 {Mathf.Abs(delta.x):0.##}   高差 {delta.y:+0.##;-0.##;0}   连续 {(start.right?start.Point.x-lo:hi-start.Point.x):0.##}";
            Tag((a+b)*.5f-new Vector2(65,23),Measurement,Gold);
        }

        private void Background(Document doc,EmberCanvasFrame frame)
        {
            if (DrawArt) EditorGUI.DrawRect(Viewport,new Color(.055f,.101f,.088f));
            var room=Box(new Rect(Vector2.zero,doc.size));
            if (DrawArt) EditorGUI.DrawRect(room,new Color(.017f,.036f,.031f));
            if (GameWhite) return;
            if (Guide(EmberGuides.Grid))
            {
                var r=Bounds(ToLocal(Viewport.min),ToLocal(Viewport.max));
                var color=new Color(.52f,.7f,.6f,.16f);
                float step=Mathf.Max(1,Mathf.NextPowerOfTwo(Mathf.CeilToInt(9/_drawing.zoom)));
                for (int axis=0;axis<2;axis++)
                for (int i=0;i<2048;i++)
                {
                    var a=r.min; var b=r.max;
                    var v=(Mathf.Ceil(a[axis]/step)+i)*step;
                    if (v>b[axis]) break;
                    a[axis]=b[axis]=v;
                    Line(ToScreen(a),ToScreen(b),color);
                }
            }
            if (Guide(EmberGuides.Room))
                foreach (var rect in frame.protection) EditorGUI.DrawRect(Box(rect),new Color(.9f,.6f,.3f,.13f));
        }

        // 在物理像素上确定四边和虚线相位。先求可见区间，再跳到与原边起点同相的第一段。
        internal static void LiveBorder(Rect box,Rect clip,float dpi,bool dotted,Color color,Action<Rect,Color> draw)
        {
            if (!(dpi>0) || float.IsInfinity(dpi) || clip.width<=0 || clip.height<=0) return;
            double Pixel(float point) => Math.Round((double)point*dpi);
            double left=Pixel(box.xMin),top=Pixel(box.yMin);
            double right=Pixel(box.xMax),bottom=Pixel(box.yMax);
            double x0=Math.Ceiling((double)clip.xMin*dpi),y0=Math.Ceiling((double)clip.yMin*dpi);
            double x1=Math.Floor((double)clip.xMax*dpi),y1=Math.Floor((double)clip.yMax*dpi);
            if (!(left<right && top<bottom && left<x1 && top<y1 && right>x0 && bottom>y0)) return;
            double dash=Math.Max(1,Pixel(4)),period=2*dash;
            void Edge(bool horizontal,double fixedPixel)
            {
                if (fixedPixel<(horizontal?y0:x0) || fixedPixel>=(horizontal?y1:x1)) return;
                double origin=horizontal?left:top;
                double start=horizontal?Math.Max(left,x0):Math.Max(top+1,y0);
                double end=horizontal?Math.Min(right,x1):Math.Min(bottom-1,y1);
                if (end<=start) return;
                void Strip(double a,double b)
                {
                    if (b<=a) return;
                    float along=(float)(a/dpi),across=(float)(fixedPixel/dpi),length=(float)((b-a)/dpi);
                    draw(horizontal?new Rect(along,across,length,1/dpi):new Rect(across,along,1/dpi,length),color);
                }
                if (!dotted) { Strip(start,end); return; }
                double first=start-(start-origin)%period;
                for (double p=first;p<end;p+=period)
                {
                    Strip(Math.Max(p,start),Math.Min(p+dash,end));
                    if (p+period<=p) break;
                }
            }
            Edge(true,top);
            if (bottom-top>1) Edge(true,bottom-1);
            Edge(false,left);
            if (right-left>1) Edge(false,right-1);
        }

        private void DrawGuides(Document doc,EmberCanvasFrame frame,bool running)
        {
            void Outline(Rect rect,Color tint,bool dotted=false)
            {
                if (running) LiveBorder(rect,Viewport,EditorGUIUtility.pixelsPerPoint,dotted,tint,EditorGUI.DrawRect);
                else Border(rect,tint,dotted);
            }
            if (Guide(EmberGuides.Grid))
                foreach (var screen in frame.screens) Outline(Box(screen),new Color(.55f,.8f,.65f,.36f));
            if (Guide(EmberGuides.Room))
            {
                var room=Box(new Rect(Vector2.zero,doc.size));
                Outline(room,Mint);
                if (doc.core.width>0) Outline(Box(doc.core),new Color(.57f,.77f,.64f),true);
                string screens=frame.screens.Length==0?"":$"  ·  {frame.screens.Length} 屏";
                Tag(room.min+Vector2.one*4,$"{doc.size.x} × {doc.size.y} 格"+screens,Mint);
            }
            if (Guide(EmberGuides.Camera) && frame.camera.width>0) Outline(Box(frame.camera),Gold,true);
            if (Guide(EmberGuides.Ports))
            foreach (var port in frame.ports)
            {
                var a=ToScreen(port.start); var b=ToScreen(port.end);
                if (!Viewport.Overlaps(Bounds(Vector2.Min(a,b)-Vector2.one,Vector2.Max(a,b)+Vector2.one))) continue;
                var c=string.IsNullOrEmpty(port.error)?Mint:Color.red;
                bool focus=Page==EmberRoomPanels.PAGE && !string.IsNullOrEmpty(port.id) && PanelState.port==port.id;
                if (focus) c=Gold;
                Line(a,b,c,false,focus?9:5);
                Arrow((a+b)/2,ToScreen(port.start+port.direction)-a,c);
                if (port.protection.width>0) Outline(Box(port.protection),c,true);
                Tag(new Vector2(Mathf.Clamp(a.x-60,Viewport.x,Mathf.Max(Viewport.x,Viewport.xMax-140)),
                    Mathf.Clamp(Mathf.Min(a.y,b.y)-20,Viewport.y,Mathf.Max(Viewport.y,Viewport.yMax-20))),
                    port.label+" "+port.target+" "+port.error,c);
            }
        }

        private void Render(Ink ink,HashSet<string> drawn,HashSet<string> labels)
        {
            var h=ink.shape;
            var style=ink.style;
            bool essential=style.role==EmberCanvasRole.Essential;
            bool action=style.role==EmberCanvasRole.Action;
            bool show=Overlay || _hold;
            bool selected=_drawing.selection.Contains(h.ownerId) || _drawing.tool==_terrain.Tool.id && _terrain.Selected(h);
            if (EmberObjectContext.IsPlaceholder(h))
            {
                var rect=Box(style.bounds);
                EditorGUI.DrawRect(rect,new Color(1,.5f,.15f,ink.dim?.12f:.36f));
                Border(rect,Gold,true);
                Tag(rect.min+Vector2.up*18,style.label,Gold);
                return;
            }
            var tint=style.tint;
            if (ink.dim || h.inactive) tint.a*=.3f;
            if (DrawArt && !White && style.terrainQuad is { } quad)
            {
                if (!style.image)
                {
                    Fill(h,new Color(1,0,.55f,tint.a));
                    Tag(ToScreen(quad[3]),style.label,Gold);
                }
                else
                {
                    var saved=GUI.matrix;
                    var prior=GUI.color;
                    try
                    {
                        var origin=ToScreen(quad[3]);
                        // 以可见屏幕矩形为基准，避免 IMGUI 在矩阵变换前裁掉原点处的单位矩形。
                        var bounds=Box(style.bounds);
                        var x=(ToScreen(quad[2])-origin)/bounds.width;
                        var y=(ToScreen(quad[0])-origin)/bounds.height;
                        var delta=origin-x*bounds.x-y*bounds.y;
                        var matrix=Matrix4x4.identity;
                        matrix.m00=x.x; matrix.m01=y.x; matrix.m03=delta.x;
                        matrix.m10=x.y; matrix.m11=y.y; matrix.m13=delta.y;
                        GUI.matrix=saved*matrix;
                        GUI.color=tint;
                        GUI.DrawTextureWithTexCoords(bounds,style.image,style.uv,true);
                    }
                    finally { GUI.matrix=saved; GUI.color=prior; }
                }
            }
            else if (DrawArt && (!White || essential) && style.image!=null && drawn.Add(h.ownerId))
            {
                var prior=GUI.color;
                try { GUI.color=tint; GUI.DrawTextureWithTexCoords(Box(style.bounds),style.image,style.uv,true); }
                finally { GUI.color=prior; }
            }
            var color=FillColor(style.role,tint,White);
            if (!DrawArt && Preview!=null && Preview.Impact.members.Contains(h.ownerId))
                Fill(h,new Color(.15f,1,.8f,.42f));
            if (DrawArt && !essential && !action && !h.inactive && style.role!=EmberCanvasRole.Boundary &&
                (White && !h.visual || !White && style.image==null && style.terrainQuad==null)) Fill(h,color);
            if (DrawArt && White && action && !h.visual && !h.inactive) Fill(h,new Color(color.r,color.g,color.b,.52f*tint.a));
            if (GameWhite) return;
            if (show && !h.visual && !h.inactive && !essential) Fill(h,new Color(.18f,.87f,.98f,.32f*tint.a));
            foreach (var path in h.paths)
            {
                if (!path.open && !action && !selected && !essential && !h.inactive && style.role!=EmberCanvasRole.Boundary) continue;
                if (essential && !show && !selected) continue;
                var points=path.points;
                for (int i=path.open?1:0;i<points.Length;i++)
                    Line(ToScreen(points[(i+points.Length-1)%points.Length]),ToScreen(points[i]),
                        selected?EmberWorkbenchGUI.Accent:color,action || h.inactive,path.open?3:1.5f);
            }
            if (action || h.inactive || show && essential)
            {
                var p=h.paths.First().points;
                var center=(p.Aggregate(Vector2.Min)+p.Aggregate(Vector2.Max))*.5f;
                var anchor=ToScreen(center);
                Arrow(anchor,ToScreen(center+h.normal)-anchor,color);
                if ((_drawing.zoom>=12 || selected) && labels.Add(h.ownerId+"|"+h.condition+"|"+h.referencePoint))
                    Tag(anchor+new Vector2(9,-23),style.label+" "+h.condition+" "+h.referencePoint,color);
            }
        }

        private void Highlights(Document doc,Ink[] inks)
        {
            if (_gesture=="box") Border(Bounds(ToScreen(_start),ToScreen(_last)),Mint);
            foreach (var part in doc.parts.Where(p=>_drawing.selection.Contains(p.id) && inks.Any(i=>i.shape.ownerId==p.id && !i.shape.inactive && !i.shape.observation)))
            {
                EditorGUI.DrawRect(new Rect(ToScreen(part.anchor)-Vector2.one*3,Vector2.one*6),EmberWorkbenchGUI.Accent);
                if (_drawing.selection.Length==1 && CanResize(doc,part.id))
                    EditorGUI.DrawRect(new Rect(ToScreen(part.anchor+part.size)-Vector2.one*5,Vector2.one*10),EmberWorkbenchGUI.Accent);
                if (Preview==null || !Guide(EmberGuides.Align)) continue;
                foreach (var other in doc.parts.Where(x=>!Preview.Impact.members.Contains(x.id) && _drawing.Visible(x.layerId)))
                foreach (var a in new[]{part.anchor,part.anchor+part.size})
                foreach (var b in new[]{other.anchor,other.anchor+other.size})
                    if (Mathf.Approximately(a.x,b.x) || Mathf.Approximately(a.y,b.y)) Line(ToScreen(a),ToScreen(b),Gold,true);
                Tag(ToScreen(part.anchor)+new Vector2(6,6),part.anchor.ToString("F2"),Gold);
            }
            if (Preview==null) return;
            if (_tool==_fragments.Tool)
                foreach (var rect in _fragments.Clearance)
                {
                    Border(Box(rect),Color.cyan,true);
                    Tag(ToScreen(rect.min),"净空",Color.cyan);
                }
            foreach (var address in Preview.Impact.writes)
                Border(Box(new Rect(address.cell,Vector2.one)),Gold,true);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberCanvasFrame Frame(Document doc)
        {
            using var timing=EmberWorkspaceTiming.Measure("Provider.Frame");
            return Source?.Frame(Key,doc) ?? new EmberCanvasFrame();
        }

        private void DrawMarkers(Document doc,EmberCanvasFrame frame,bool running=false)
        {
            if (GameWhite) return;
            DrawGuides(doc,frame,running);
            if (!StartPoint.HasValue) return;
            var point=ToScreen(StartPoint.Value);
            Arrow(point,Vector2.down,Gold);
            Tag(point+new Vector2(6,-19),"试跳点",Gold);
        }

        public void Draw() => Draw(null);

        internal void Draw(EmberLevelWorkbench panel)
        {
            Require();
            if (Event.current.type!=EventType.Repaint) return;
            _drawing=Scope;
            bool wasWhite=White;
            var color=Handles.color;
            GUI.BeginClip(Viewport,-Viewport.position,Vector2.zero,false);
            try
            {
                var doc=Preview?.After ?? Edit.Snapshot();
                var old=Page==EmberRoomPanels.PAGE && Review==null && Preview!=null?Edit.Snapshot():null;
                Vector2 delta=Vector2.zero;
                if (old!=null)
                {
                    delta=Vector2.up*(doc.size.y-old.size.y);
                    var union=Vector2.Max(old.size,doc.size);
                    _drawing.pan=new Vector2(union.x*.5f,doc.size.y-union.y*.5f);
                    _drawing.zoom=Mathf.Max(.01f,Mathf.Min((Viewport.width-48)/union.x,(Viewport.height-48)/union.y));
                }
                using var timing=EmberWorkspaceTiming.Measure("Canvas.Paint",Making?.RequestId);
                var view=panel && EmberWorkspace.Active?Workspace.Context(panel,Viewport,Viewport,Projection(Viewport,_drawing),true):null;
                var inks=Drawing(doc,view);
                var currentFrame=Frame(doc);
                var live=panel?panel.Live:null;
                if (view!=null) live.Sample(this,view,false);
                void Layer(EmberWorkspaceBlock block,Action draw)
                {
                    if (view==null) draw();
                    else live.Layer(this,view,block,draw);
                }
                Layer(EmberWorkspaceBlock.Background,()=>Background(doc,currentFrame));
                var drawn=new HashSet<string>();
                var labels=new HashSet<string>();
                void RenderGroup(bool dynamic)
                {
                    foreach (var ink in inks)
                        if ((ink.dynamic || ink.style.role==EmberCanvasRole.Essential)==dynamic) Render(ink,drawn,labels);
                }
                if (view==null)
                {
                    foreach (var ink in inks) Render(ink,drawn,labels);
                }
                else
                {
                    Layer(EmberWorkspaceBlock.Terrain,()=>RenderGroup(false));
                    Layer(EmberWorkspaceBlock.Dynamic,()=>RenderGroup(true));
                }
                Layer(EmberWorkspaceBlock.Foreground,()=>
                {
                    if (!White && Source is IEmberCanvasWash effect)
                        EditorGUI.DrawRect(Viewport,effect.Wash(Key,doc.Copy()));
                });
                Layer(EmberWorkspaceBlock.Guides,()=>DrawMarkers(doc,currentFrame));
                if (GameWhite) { Measurement=""; return; }
                if (Guide(EmberGuides.Measure)) Ruler(inks); else Measurement="";
                if (old!=null)
                {
                    var frame=Frame(old);
                    Rect Map(Rect r) => Box(new Rect(r.min+delta,r.size));
                    if (Guide(EmberGuides.Room))
                    {
                        var orange=new Color(1,.51f,.26f);
                        Border(Map(new Rect(Vector2.zero,old.size)),orange,true);
                        Border(Map(old.core),orange,true);
                        foreach (var band in frame.protection) Border(Map(band),orange);
                    }
                    if (Guide(EmberGuides.Camera)) Border(Map(frame.camera),Lilac,true);
                }
                else Highlights(doc,inks);
                _tool?.draw?.Invoke(this,Viewport);
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                FallbackArt();
                if (!wasWhite) throw;
                Cancel();
                Notice("显示异常，已退回美术 · "+error.Message,MessageType.Warning);
                _paint();
            }
            finally { Handles.color=color; GUI.EndClip(); _drawing=null; }
        }
        #endregion
    }
}
