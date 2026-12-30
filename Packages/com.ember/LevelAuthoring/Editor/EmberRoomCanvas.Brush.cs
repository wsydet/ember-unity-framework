using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>由来源持有稳定的 Tool 并在 Extensions 返回。按下时冻结笔宽、图层和素材回调。</summary>
    public sealed class EmberCanvasBrush
    {
        #region 内部参数
        private readonly Func<RoomKey,Settings> _configure;
        public EmberWorkbenchExtension Tool { get; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Pointer(EmberRoomCanvas canvas,EventType type,Vector2 local)
        {
            if (type==EventType.MouseUp) return;
            if (type==EventType.MouseDown) canvas.StartBrush(_configure(canvas.Key));
            canvas.PaintBrush(local);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public readonly struct Settings
        {
            public readonly string Layer;
            public readonly int Width;
            internal readonly Action<Document,Vector2Int[],bool> Apply;

            /// <summary>每次从笔画开始时的副本重算，传入全部去重格及是否擦除。偶数笔宽向正轴多一格。</summary>
            public Settings(string layer,int width,Action<Document,Vector2Int[],bool> apply)
            {
                if (width<1 || width>256) throw new ArgumentOutOfRangeException(nameof(width));
                Layer=layer;
                Width=width;
                Apply=apply??throw new ArgumentNullException(nameof(apply));
            }
        }

        public EmberCanvasBrush(string id,string title,Func<RoomKey,Settings> configure,bool allowInMaking=false)
        {
            _configure=configure??throw new ArgumentNullException(nameof(configure));
            Tool=new EmberWorkbenchExtension {id=id,title=title,panel=EmberPanel.Tools,
                pointer=Pointer,allowInMaking=allowInMaking};
        }
        #endregion
    }

    public sealed partial class EmberRoomCanvas
    {
        #region 内部参数
        private Stroke _stroke;
        private long _boxVersion;
        private Rect? _box;
        public Rect? SelectionBox => _boxVersion==_edit.Version?_box:null;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private sealed class Stroke
        {
            internal EmberCanvasBrush.Settings settings;
            internal readonly HashSet<Vector2Int> seen=new();
            internal readonly List<Vector2Int> points=new();
            internal Vector2Int last;

            internal bool Append(Vector2Int point)
            {
                int before=points.Count;
                if (before==0) last=point;
                if (before!=0 && point==last) return false;
                long span=Math.Max(Math.Abs((long)point.x-last.x),Math.Abs((long)point.y-last.y));
                int width=settings.Width;
                if (span>4096 || span*width>65536) throw new InvalidOperationException("单段笔画过长");
                int steps=(int)span;
                for (int i=before==0?0:1;i<=steps;i++)
                {
                    var center=i==steps?point:Vector2Int.RoundToInt(Vector2.Lerp(last,point,(float)i/steps));
                    int offset=(width-1)/2;
                    for (int x=0;x<width;x++)
                    for (int y=0;y<width;y++)
                    {
                        var cell=center+new Vector2Int(x-offset,y-offset);
                        if (!seen.Add(cell)) continue;
                        if (points.Count>=65536) throw new InvalidOperationException("单笔超过 65536 格");
                        points.Add(cell);
                    }
                }
                last=point;
                return before!=points.Count;
            }
        }

        private bool CanErase() => !_space && !PickStart && Mode!=EmberCanvasMode.Measure &&
            !string.IsNullOrEmpty(Scope.tool) && Extensions.Any(x=>x.id==Scope.tool && x.pointer?.Target is EmberCanvasBrush);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void StartBrush(EmberCanvasBrush.Settings settings)
        {
            var scope=Scope;
            var layer=_original.layers.SingleOrDefault(x=>x.id==settings.Layer);
            if (layer==null || !scope.Includes(layer.id)) throw new InvalidOperationException("笔刷目标层不可见或不在编辑范围");
            var blocked=EmberObjectPanels.LayerBlock(layer,scope,Objects.Protection());
            if (blocked!=null) throw new InvalidOperationException(blocked);
            if (_original.localToGrid.determinant==0) throw new InvalidOperationException("网格无效");
            _stroke=new Stroke {settings=settings};
        }

        internal void PaintBrush(Vector2 local)
        {
            var cell=Vector2Int.FloorToInt(_original.localToGrid.MultiplyPoint3x4(local));
            if (!_stroke.Append(cell)) return;
            var candidate=_original.Copy();
            _stroke.settings.Apply(candidate,_stroke.points.ToArray(),_button==1);
            _command.kind="replace";
            _command.candidate=candidate;
            Propose(_command);
        }
        #endregion
    }
}
