using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectContinuity
    {
        #region 内部参数
        private long _nativeSourceWork;private int _nativeSourceStops,_nativeSourceQueries,_nativeSourceCacheHits;
        private readonly Dictionary<(HiddenObjectContinuityReport report,int id),(float deficit,Rect empty,Rect view)> _nativeSourceCache=new();
        internal int NativeSourceQueries=>_nativeSourceQueries;
        internal int NativeSourceCacheHits=>_nativeSourceCacheHits;
        internal long NativeSourceWork=>_nativeSourceWork;
        internal int NativeSourceStops=>_nativeSourceStops;
        #endregion
        #region 内部方法
        private bool NativeSourceVisit()
        {
            if(_nativeSourceWork>=Math.Min(2000000,_budget/16)||_work>=_budget-Math.Min(8000000,_budget/3)){_nativeSourceStops++;return false;}
            _nativeSourceWork++;Visit();return true;
        }
        // One existing source-centred view is a lower bound, not a full global
        // candidate measurement. It ranks a finite shortlist and never accepts poses.
        internal IEnumerable<bool> NativeSourceDeficit(int id,Vector2 source,Action<float,Rect,Rect> complete)
        {
            complete(-1,default,default);var key=(Report,id);
            if(_nativeSourceCache.TryGetValue(key,out var cached)){_nativeSourceCacheHits++;complete(cached.deficit,cached.empty,cached.view);yield break;}
            var cells=_instanceCells[id];if(cells==null||Report==null)yield break;_nativeSourceQueries++;
            var view=Report.Windows.OrderBy(w=>(w.View.center-source).sqrMagnitude).First().View;
            var own=new HashSet<int>();int work=0;foreach(int cell in cells){if(!NativeSourceVisit()){_nativeSourceCache[key]=(-1,default,view);yield break;}own.Add(cell);if((++work&511)==0)yield return false;}
            int x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-_plan.Region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-_plan.Region.xMin)/_dx)-1,0,_columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-_plan.Region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-_plan.Region.yMin)/_dy)-1,0,_rows-1);
            float cross=_plan.ScrollMode==HiddenObjectScrollMode.Vertical?view.width:_plan.ScrollMode==HiddenObjectScrollMode.Horizontal?view.height:Mathf.Min(view.width,view.height);
            float q=_plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*cross,area=Mathf.Min(_plan.Region.width,_plan.Viewport.VisibleWorldWidth)*Mathf.Min(_plan.Region.height,_plan.Viewport.VisibleWorldHeight),largest=0;Rect rectangle=default;
            var heights=new int[_columns];var stack=new int[_columns+1];
            for(int y=y0;y<=y1;y++)
            {
                for(int x=x0;x<=x1;x++){if(!NativeSourceVisit()){_nativeSourceCache[key]=(-1,default,view);yield break;}int cell=y*_columns+x;heights[x]=_counts[cell]>(own.Contains(cell)?1:0)?0:heights[x]+1;}
                int top=-1;
                for(int x=x0;x<=x1+1;x++)
                {
                    int current=x<=x1?heights[x]:0;
                    while(top>=0&&heights[stack[top]]>current)
                    {
                        if(!NativeSourceVisit()){_nativeSourceCache[key]=(-1,default,view);yield break;}int h=heights[stack[top--]],left=top<0?x0:stack[top]+1;
                        var r=Intersection(new Rect(_plan.Region.xMin+left*_dx,_plan.Region.yMin+(y-h+1)*_dy,(x-left)*_dx,h*_dy),view);
                        if(r.width+1e-6f<q||r.height+1e-6f<q)continue;float value=r.width*r.height/area;if(value>largest){largest=value;rectangle=r;}
                    }
                    stack[++top]=x;
                }
                if((y&7)==7)yield return false;
            }
            float deficit=Mathf.Max(0,largest/Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction])-1);
            _nativeSourceCache[key]=(deficit,rectangle,view);complete(deficit,rectangle,view);
        }
        #endregion
    }
}
