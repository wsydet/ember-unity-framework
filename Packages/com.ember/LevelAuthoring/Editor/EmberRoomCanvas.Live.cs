using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Block=Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceBlock;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public sealed partial class EmberRoomCanvas
    {
        // 仅窗口持有。采样时借用确认稿，静态提供者只接收隔离副本。
        internal sealed class LiveView
        {
            #region 内部参数
            private sealed class Pose
            {
                internal EmberWorkspaceStamp stamp;
                internal object payload;
            }

            private readonly Dictionary<EmberWorkspace.Registration,Pose> _poses=new();
            private EmberWorkspaceStamp _sample;
            private Document _document;
            private bool _white,_running;
            private EmberCanvasDisplay.Item[] _owners;
            private readonly Dictionary<string,(Texture image,Rect uv)> _stills=new();
            private Ink[] _static,_dynamic;
            private EmberCanvasFrame _frame;
            private Color _wash;
            private Scope _camera,_visibility;
            private Rect _area;
            private bool _autoFit;
            private string _request;
            private long _game;
            internal Scope Camera => _camera;
            internal Rect Area => _area;
            internal int Count => _poses.Count;
            internal string SampleError { get; private set; }
            internal int Shapes(string owner,bool dynamic) =>
                (dynamic?_dynamic:_static)?.Count(i=>i.shape.ownerId==owner)??0;
            #endregion
            // --------------------------------------------------------
            #region 内部方法
            private void Reset()
            {
                _sample=null;
                SampleError=null;
                _owners=null;
                _stills.Clear();
                _dynamic=_static=null;
                _poses.Clear();
                _frame=null;
            }

            private void ReadStatic(EmberRoomCanvas c,Document doc)
            {
                var owners=c.Display.Entries.Select(x=>x.Value).ToArray();
                if (_static!=null && _owners.SequenceEqual(owners)) return;
                if (_owners!=null && !_owners.SequenceEqual(owners)) _stills.Clear();
                _static=null;
                _owners=owners;
                var copy=doc.CloneSnapshot();
                _frame=c.Frame(copy);
                _wash=!c.White && c.Source is IEmberCanvasWash effect?effect.Wash(c.Key,copy):Color.clear;
                _static=c.ReadInks(copy,null,onlyStatic:true);
            }

            // Essential 的首张纹理与裁切保持不变，仅跟随真实脚底、大小和水平朝向。
            private void FreezePlayer(Ink ink)
            {
                var style=ink.style;
                if (style.role!=EmberCanvasRole.Essential || !style.image) return;
                var id=ink.shape.ownerId;
                if (!_stills.TryGetValue(id,out var still) || !still.image)
                    _stills[id]=still=(style.image,style.uv);
                var uv=still.uv;
                if (Mathf.Sign(uv.width)!=Mathf.Sign(style.uv.width))
                    uv=new Rect(uv.x+uv.width,uv.y,-uv.width,uv.height);
                ink.style=new EmberCanvasStyle {image=still.image,uv=uv,role=style.role,bounds=style.bounds,
                    tint=style.tint,label=style.label};
            }

            private bool DrawPose(EmberWorkspace.Registration entry,EmberWorkspaceContext view,Block block)
            {
                if (!_poses.TryGetValue(entry,out var pose) || !pose.stamp.SameTarget(view.Stamp) ||
                    pose.stamp.Frame>view.Stamp.Frame) return false;
                var matrix=GUI.matrix;
                var color=GUI.color;
                var handles=Handles.color;
                try { return entry.Invoke<IEmberWorkspaceFrames>("Draw."+block,x=>x.Draw(view,block,pose.payload)); }
                finally { GUI.matrix=matrix; GUI.color=color; Handles.color=handles; }
            }
            #endregion
            // --------------------------------------------------------
            #region 外部方法
            internal void SetArea(EmberRoomCanvas canvas,Rect area,Document document)
            {
                var making=canvas.Making;
                if (_request!=making?.RequestId || _game!=(making?.GameBinding??0))
                {
                    if (making?.Following!=true || _request!=making.RequestId) _camera=null;
                    _request=making?.RequestId;
                    _game=making?.GameBinding??0;
                    Reset();
                }
                var scope=canvas.Scope;
                if (_document!=document || _white!=canvas.White || _visibility==null ||
                    _visibility.solo!=scope.solo || !_visibility.hidden.SequenceEqual(scope.hidden) ||
                    !_visibility.dimmed.SequenceEqual(scope.dimmed))
                {
                    Reset();
                    _document=document;
                    _white=canvas.White;
                    _visibility=scope;
                }
                bool fit=_camera==null || area!=_area && _autoFit;
                _area=area;
                _camera??=canvas.Scope;
                if (fit) Fit(document.size);
            }

            internal void Fit(Vector2 size)
            {
                _autoFit=true;
                _camera.pan=size*.5f;
                _camera.zoom=Mathf.Clamp(Mathf.Min((_area.width-32)/size.x,(_area.height-32)/size.y),.01f,512);
            }

            internal void Zoom(Vector2 point,float amount)
            {
                _autoFit=false;
                var offset=Vector2.Scale(point-_area.center,new Vector2(1,-1));
                var anchor=_camera.pan+offset/_camera.zoom;
                _camera.zoom=Mathf.Clamp(_camera.zoom*Mathf.Pow(1.12f,-amount),.01f,512);
                _camera.pan=anchor-offset/_camera.zoom;
            }

            internal void Pan(Vector2 delta)
            {
                _autoFit=false;
                _camera.pan-=Vector2.Scale(delta,new Vector2(1,-1))/_camera.zoom;
            }

            internal void Prune(bool bound)
            {
                if (!bound && (_document!=null || _sample?.Request!=null))
                {
                    Reset();
                    _document=null;
                    _camera=null;
                }
                if (_poses.Count!=0)
                    foreach (var entry in _poses.Keys.Where(e=>!e.Active).ToArray()) _poses.Remove(entry);
            }

            internal bool Ready(EmberWorkspaceContext view) =>
                _running && _dynamic!=null && view.Stamp.SameTarget(_sample) && _sample.Frame<=view.Stamp.Frame;

            internal bool Sample(EmberRoomCanvas canvas,EmberWorkspaceContext view,bool running)
            {
                using var timing=EmberWorkspaceTiming.Measure("Live.Sample",view?.Stamp.Request);
                if (view==null) { Reset(); return false; }
                Prune(true);
                var stamp=view.Stamp;
                if (_white!=view.White) { Reset(); _white=view.White; }
                if (stamp.SameTarget(_sample) && _running==running && stamp.Frame<=_sample.Frame) return false;
                if (!stamp.SameTarget(_sample) || _running!=running) Reset();
                _running=running;
                // 先登记本次尝试，避免 Repaint 在同帧再次读取失败来源。下一运行帧可以恢复。
                _sample=stamp;
                SampleError=null;
                if (running)
                {
                    _dynamic=null;
                    try
                    {
                        ReadStatic(canvas,view.Document);
                        var current=canvas.ReadInks(view.Document,null,onlyDynamic:true);
                        foreach (var ink in current) FreezePlayer(ink);
                        _dynamic=current;
                    }
                    catch (ExitGUIException) { throw; }
                    catch (Exception error)
                    {
                        _poses.Clear();
                        if (canvas.White && canvas.Making?.Following!=true) canvas.RestoreDisplay(false);
                        SampleError="房间实时采样失败 · "+error.Message;
                        return true;
                    }
                }
                foreach (var entry in EmberWorkspace.For(canvas.Source))
                {
                    if (!entry.Supports<IEmberWorkspaceFrames>()) continue;
                    object payload=null;
                    using var sample=EmberWorkspaceTiming.Measure("Provider.Sample");
                    if (entry.Invoke<IEmberWorkspaceFrames>("Sample",x=>stamp.Matches(x.Sample(view,out payload))))
                        _poses[entry]=new Pose {stamp=stamp,payload=payload};
                    else _poses.Remove(entry);
                }
                return true;
            }

            internal void Layer(EmberRoomCanvas c,EmberWorkspaceContext view,Block block,Action fallback)
            {
                // 附着白盒仍允许项目在 Background 补原房碰撞、在 Guides 绘制玩家。
                // 框架自己的网格和标注由各自的回退绘制函数过滤。
                if (c.GameWhite && block==Block.Foreground) return;
                if (_poses.Count==0 || view==null || !view.Stamp.SameTarget(_sample) || _sample.Frame>view.Stamp.Frame)
                {
                    fallback();
                    return;
                }
                bool replaced=false;
                var overlays=new List<EmberWorkspace.Registration>();
                foreach (var entry in EmberWorkspace.For(c.Source))
                {
                    if (!_poses.ContainsKey(entry)) continue;
                    // 单独实现 Frames 时 Draw 返回 true 取得该层。显式声明叠加的项目在基础层后画。
                    EmberWorkspaceItem item=default;
                    if (entry.Supports<IEmberWorkspacePanel>())
                    {
                        if (!entry.Invoke<IEmberWorkspacePanel>("Describe."+block,x=>(item=x.Describe(view,block)).Visible) ||
                            !string.IsNullOrEmpty(item.DisabledReason)) continue;
                        if (!item.Replace) { overlays.Add(entry); continue; }
                    }
                    if (!replaced) replaced=DrawPose(entry,view,block);
                }
                if (!replaced) fallback();
                foreach (var entry in overlays) DrawPose(entry,view,block);
            }

            internal void Draw(EmberRoomCanvas c,EmberWorkspaceContext view)
            {
                if (_document!=view.Document || !Ready(view)) return;
                c.Viewport=_area;
                c._drawing=c.Scope;
                c._drawing.pan=_camera.pan;
                c._drawing.zoom=_camera.zoom;
                var color=Handles.color;
                GUI.BeginClip(_area,-_area.position,Vector2.zero,false);
                try
                {
                    var drawn=new HashSet<string>();
                    var labels=new HashSet<string>();
                    void Render(Ink ink) => c.Render(ink,drawn,labels);
                    Layer(c,view,Block.Background,()=>
                    {
                        c.Background(_document,_frame);
                        foreach (var ink in _static.Where(i=>i.style.role==EmberCanvasRole.Decoration)) Render(ink);
                    });
                    Layer(c,view,Block.Terrain,()=>
                    {
                        foreach (var ink in _static.Where(i=>i.style.role is not (EmberCanvasRole.Decoration or EmberCanvasRole.Essential)))
                            Render(ink);
                    });
                    Layer(c,view,Block.Dynamic,()=>
                    {
                        foreach (var ink in _static.Where(i=>i.style.role==EmberCanvasRole.Essential)) Render(ink);
                        foreach (var ink in _dynamic) Render(ink);
                    });
                    Layer(c,view,Block.Foreground,()=>{ if (_wash.a>0) EditorGUI.DrawRect(_area,_wash); });
                    Layer(c,view,Block.Guides,()=>c.DrawMarkers(_document,_frame,running:true));
                }
                catch (ExitGUIException) { throw; }
                catch (Exception error)
                {
                    if (c.White && c.Making?.Following!=true) c.RestoreDisplay(false);
                    c.Notice("实时绘制失败 · "+error.Message,MessageType.Error);
                }
                finally { GUI.EndClip(); Handles.color=color; c._drawing=null; }
            }
            #endregion
        }

        internal static Matrix4x4 Projection(Rect area,Scope s)
        {
            var result=Matrix4x4.identity;
            result.m00=s.zoom;
            result.m11=-s.zoom;
            result.m03=area.center.x-s.pan.x*s.zoom;
            result.m13=area.center.y+s.pan.y*s.zoom;
            return result;
        }
    }
}
