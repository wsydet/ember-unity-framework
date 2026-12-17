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
        private static readonly Color BG = Rgb(0x111821), PANEL = Rgb(0x202733), LINE = Rgb(0x354455),
            WHITE = Rgb(0xeef5ff), MUTED = Rgb(0xa0b1c7), AMBER = Rgb(0xffac54), BLUE = Rgb(0x60ceff),
            MINT = Rgb(0x47e4bc), VIOLET = Rgb(0xc6a3ff);
        private enum Kind { State, Manager, Module, Page }
        private sealed class Section
        {
            internal readonly List<Item> Items = new();
            internal readonly List<Item> Visible = new();
            internal readonly Kind Type;
            internal Rect Area;
            internal int Page, Pages, Columns, Version;
            internal bool Dense, Fixed;
            internal Vector2 Cell, Pitch;
            internal float Scale, Minimum, Wanted, Floor, Ceiling;
            internal int MaxColumns, Capacity;
            internal readonly List<Item> Sorted = new();
            internal bool Dirty = true;
            internal int Hidden => Items.Count - Visible.Count;
            internal Section(Kind type) => Type = type;
        }
        private Vector2 _board, _origin, _pan;
        private Rect _view;
        private float _scale, _zoom = 1;
        private bool _drag;
        private const float TITLE_HEIGHT = 52;
        private float _fit, _split;
        private Vector2 _lastBoard;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private void Place(Item n, Vector2 p, float w, float h, float dy = 0)
        {
            n.Center = p;
            n.Bounds = new Rect(p.x-w, p.y-h+dy, 2*w, 2*h);
            _draw.Add(n);
        }
        // 用窗口适配比例换算文字下限。用户主动缩放只影响绘制，不改变分页或布局。
        private void Measure(Section g, float width)
        {
            bool honey = g==_managers;
            int count = g.Items.Count;
            g.Dense = !honey && count>2;
            g.Cell = honey ? new Vector2(80,78) : g.Dense ? new Vector2(108,132) : new Vector2(148,142);
            g.Floor = honey ? Mathf.Max(.58f,42/(_fit*80)) :
                g.Dense ? Mathf.Max(.58f,60/(_fit*108)) : .91f;
            g.Ceiling = honey && count>12 ? .91f : 1;
            g.Fixed = honey && count<=12;
            g.MaxColumns = g.Fixed ? 4 : Math.Max(1,Mathf.FloorToInt((width-4)/(g.Cell.x*g.Floor)-.5f));
            if (!honey && !g.Dense) g.MaxColumns=Math.Max(1,count);
            int preferred = g.Fixed ? 4 : Math.Max(1,Mathf.FloorToInt((width-4)/(g.Cell.x*g.Ceiling)-.5f));
            g.Minimum = count==0 ? 34 : Mathf.CeilToInt(count/(float)g.MaxColumns)*g.Cell.y*g.Floor;
            g.Wanted = count==0 ? 34 : Mathf.CeilToInt(count/(float)preferred)*g.Cell.y*g.Ceiling;
        }

        private float Divide(float width)
        {
            var a = _managers;
            var b = _modules;
            Measure(a,width);
            Measure(b,width);
            float room = _board.y-2*TITLE_HEIGHT;
            float minimum = a.Minimum+b.Minimum, wanted=a.Wanted+b.Wanted;
            if (wanted<=room)
                return TITLE_HEIGHT + room*a.Wanted/wanted;
            if (minimum<=room)
                return TITLE_HEIGHT + Mathf.Lerp(a.Minimum,a.Wanted,(room-minimum)/(wanted-minimum));

            // 两组不能同时完整显示时，先保留小组，再按最小行高分配剩余空间。
            float aBase = a.Fixed ? a.Minimum : a.Cell.y*a.Floor;
            float bBase = b.Items.Count<=2 ? b.Minimum : b.Cell.y*b.Floor;
            if (a.Minimum<=room*.45f) return TITLE_HEIGHT+a.Minimum;
            if (b.Minimum<=room*.45f) return TITLE_HEIGHT+room-b.Minimum;
            float share = Mathf.Clamp(room*a.Minimum/minimum,aBase,room-bBase);
            float row = a.Cell.y*a.Floor;
            float h = Mathf.Clamp(Mathf.Round(share/row)*row,aBase,room-bBase);
            return TITLE_HEIGHT+h;
        }

        private void ArrangeGrid(Section g,Rect area)
        {
            if (!g.Dirty && area==g.Area) { _draw.AddRange(g.Visible); return; }
            g.Area=area;
            g.Dirty=false;
            g.Version++;
            g.Visible.Clear();
            float available=area.height-TITLE_HEIGHT;
            int count=g.Items.Count;
            g.Scale=g.Floor;
            g.Columns=g.MaxColumns;
            // 逐列求完整展示的最大等比倍率，空间不足时才采用下限和局部翻页。
            for (int cols=g.Fixed ? 4 : 1; cols<=g.MaxColumns; cols++)
            {
                int lines=Math.Max(1,Mathf.CeilToInt(count/(float)cols));
                float factor=Mathf.Min(g.Ceiling,Mathf.Min((area.width-4)/((cols+.5f)*g.Cell.x),available/(lines*g.Cell.y)));
                if (factor>=g.Scale) { g.Scale=factor; g.Columns=cols; }
            }
            g.Pitch=g.Cell*g.Scale;
            int rows=Math.Max(1,Mathf.FloorToInt((available+.001f)/g.Pitch.y));
            int capacity=g.Columns*rows;
            g.Pages=Math.Max(1,Mathf.CeilToInt(count/(float)capacity));
            g.Page=Mathf.Clamp(g.Page,0,g.Pages-1);
            g.Capacity=capacity;
            var sorted=g.Sorted;
            sorted.Clear();
            sorted.AddRange(g.Items);
            if (g==_modules) sorted.Sort((a,b)=>a.Phase==b.Phase ? a.Order.CompareTo(b.Order) : a.Phase.CompareTo(b.Phase));
            int offset=g.Page*capacity;
            int used=Math.Min(rows,Mathf.CeilToInt(count/(float)g.Columns));
            // 整个网格一次居中，末行和末页继续使用同一行首，保留半格。
            float x=area.center.x-(g.Columns-.5f)*g.Pitch.x*.5f;
            float y=area.y+TITLE_HEIGHT+(available-(used-1)*g.Pitch.y)*.5f;
            for (int j=0;j<capacity && j+offset<count;j++)
            {
                int row=j/g.Columns;
                var n=sorted[offset+j];
                var p=new Vector2(x+(j%g.Columns+(row%2)*.5f)*g.Pitch.x,y+row*g.Pitch.y);
                if(g==_managers) Place(n,p,32*g.Scale,36*g.Scale);
                else if(g.Dense) Place(n,p-new Vector2(0,17*g.Scale),52*g.Scale,64*g.Scale,17*g.Scale);
                else Place(n,p-new Vector2(0,19*g.Scale),66*g.Scale,69*g.Scale,19*g.Scale);
                g.Visible.Add(n);
            }
        }

        private void ArrangePages(Section g, Rect area)
        {
            if (!g.Dirty && area==g.Area) { _draw.AddRange(g.Visible); return; }
            g.Area=area;
            g.Dirty=false;
            g.Version++;
            g.Visible.Clear();
            int count=g.Items.Count;
            g.Columns=1;
            float pitch=Mathf.Clamp((area.height-52)/Math.Max(1,count),Mathf.Max(46, 36 / _fit),60);
            int capacity=Math.Max(1,Mathf.FloorToInt((area.height-50)/pitch));
            g.Capacity=capacity;
            g.Pages=Math.Max(1,Mathf.CeilToInt(count/(float)capacity));
            g.Page=Mathf.Clamp(g.Page,0,g.Pages-1);
            int offset=g.Page*capacity;
            int shown=Math.Min(count-offset,capacity);
            float mid=area.center.y+24;
            for(int j=0;j<shown;j++)
            {
                var n=g.Items[offset+j];
                var p=new Vector2(area.center.x,mid+(j-(shown-1)*.5f)*pitch);
                Place(n,p,134,Mathf.Min(27,pitch*.5f-.2f));
                g.Visible.Add(n);
            }
        }

        private void LayoutBoard()
        {
            float fit = Mathf.Clamp(Mathf.Min(_view.width/1000,_view.height/510),.7f,1.12f);
            _board = new Vector2(Mathf.Max(1000,_view.width/fit),Mathf.Max(510,_view.height/fit));
            _scale = fit*_zoom;
            _origin = _view.size*.5f + _pan - _board*.5f*_scale;
            _draw.Clear();
            if (_lastBoard!=_board || _fit!=fit || _managers.Dirty || _modules.Dirty)
            {
                if (_fit!=fit) _managers.Dirty=_modules.Dirty=true;
                _fit=fit;
                _lastBoard=_board;
                _split=Divide(_board.x-620);
            }
            ArrangeGrid(_managers,new Rect(320,0,_board.x-620,_split));
            ArrangeGrid(_modules,new Rect(320,_split,_board.x-620,_board.y-_split));
            float cacheHeight = _cache.Items.Count == 0 ? 64 : Mathf.Min(180, 55 + 52 * _cache.Items.Count);
            float pageHeight = _board.y - cacheHeight - 52;
            ArrangePages(_pages,new Rect(_board.x-292,0,282,pageHeight));
            ArrangePages(_cache,new Rect(_board.x-292,pageHeight+52,282,cacheHeight));
        }

        #endregion
    }
}
