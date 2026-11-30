using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>初放软选点的低分辨率alpha空块提示；不认证布局或替代最终连续性检查。</summary>
    internal sealed partial class HiddenObjectPlacementGuide
    {
        private readonly HiddenObjectPlan _plan;
        private readonly int _columns,_rows,_capX,_capY;
        private readonly float _dx,_dy;
        private readonly bool[] _occupied;
        private readonly int[] _heights,_stack;
        private readonly long _budget;
        internal long Work {get;private set;}
        internal Rect EmptyRect {get;private set;}
        internal int Refreshes {get;private set;}
        internal HiddenObjectPlacementGuide(HiddenObjectPlan plan)
        {
            _plan=plan;float cell=Mathf.Min(plan.Viewport.VisibleWorldWidth,plan.Viewport.VisibleWorldHeight)/32;
            int columns=Mathf.Max(1,Mathf.CeilToInt(plan.Region.width/cell)),rows=Mathf.Max(1,Mathf.CeilToInt(plan.Region.height/cell));
            // Preserve aspect/resolution on long maps. The same 16K soft-cell ceiling
            // and shared visit ledger apply; the final fine grid remains unchanged.
            float reduction=Mathf.Max(1,Mathf.Sqrt((long)columns*rows/16384f));
            _columns=Mathf.Max(1,Mathf.FloorToInt(columns/reduction));_rows=Mathf.Max(1,Mathf.FloorToInt(rows/reduction));
            _dx=plan.Region.width/_columns;_dy=plan.Region.height/_rows;
            _capX=Mathf.Max(1,Mathf.FloorToInt(plan.Viewport.VisibleWorldWidth/_dx));_capY=Mathf.Max(1,Mathf.FloorToInt(plan.Viewport.VisibleWorldHeight/_dy));
            _occupied=new bool[_columns*_rows];_heights=new int[_columns];_stack=new int[_columns+1];
            _budget=(long)plan.Settings[HiddenObjectSetting.ContinuityCellBudget];
        }
        private void Visit()
        {if(++Work>_budget)throw new HiddenObjectDiagnostic("ContinuityBudgetExhausted",_plan.LevelId,"initialGuide/cellBudget","粗提示与最终检查共用格访问预算");}
        internal IEnumerable<bool> Refresh(HiddenObjectSpawn[] spawns,Rect[] bounds,bool[] placed)
        {
            Invalidate();Refreshes++;int work=0;
            for(int i=0;i<_occupied.Length;i++){Visit();_occupied[i]=false;if((++work&63)==0)yield return false;}
            for(int i=0;i<_heights.Length;i++){Visit();_heights[i]=0;if((++work&63)==0)yield return false;}
            for(int id=0;id<spawns.Length;id++)if(placed[id])
            {
                var b=bounds[id];var spawn=spawns[id];var item=_plan.Items[spawn.ItemIndex];
                int x0=Mathf.Clamp(Mathf.FloorToInt((b.xMin-_plan.Region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((b.xMax-_plan.Region.xMin)/_dx),0,_columns-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt((b.yMin-_plan.Region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((b.yMax-_plan.Region.yMin)/_dy),0,_rows-1);
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    Visit();var point=_plan.Region.min+new Vector2((x+.5f)*_dx,(y+.5f)*_dy);
                    if(HiddenObjectGeometry.ContainsVisible(item,point,spawn.Position,spawn.Rotation,spawn.Scale))_occupied[y*_columns+x]=true;
                    if((++work&63)==0)yield return false;
                }
            }
            float best=-1,thickBest=-1;uint tie=0,thickTie=0;Rect result=default,thickResult=default;float q=MinimumThickSide;
            for(int y=0;y<_rows;y++)
            {
                int top=0;
                for(int x=0;x<=_columns;x++)
                {
                    Visit();int height=x==_columns?0:(_occupied[y*_columns+x]?0:Mathf.Min(_capY,_heights[x]+1));if(x<_columns)_heights[x]=height;
                    while(top>0&&_heights[_stack[top-1]]>height)
                    {
                        int at=_stack[--top],h=_heights[at],left=top==0?0:_stack[top-1]+1,width=Mathf.Min(_capX,x-left);Visit();
                        float area=width*h*_dx*_dy;uint key=HiddenObjectRandom.Mix((uint)(left+_columns*y)^(uint)_plan.Seed);
                        if(area>best+1e-6f||Mathf.Abs(area-best)<=1e-6f&&key>tie)
                        {best=area;tie=key;result=new Rect(_plan.Region.xMin+(left+(x-left-width)*.5f)*_dx,_plan.Region.yMin+(y+1-h)*_dy,width*_dx,h*_dy);}
                        if(width*_dx+1e-5f>=q&&h*_dy+1e-5f>=q&&(area>thickBest+1e-6f||Mathf.Abs(area-thickBest)<=1e-6f&&key>thickTie))
                        {thickBest=area;thickTie=key;thickResult=new Rect(_plan.Region.xMin+(left+(x-left-width)*.5f)*_dx,_plan.Region.yMin+(y+1-h)*_dy,width*_dx,h*_dy);}
                    }
                    _stack[top++]=x;
                    if((++work&63)==0)yield return false;
                }
            }
            EmptyRect=result;ThickRect=thickResult;_valid=true;
        }
        internal bool TryPoint(Rect domain,Vector2 localCenter,ref HiddenObjectRandom random,out Vector2 point)
        {
            var r=ThickRect.width>0&&ThickRect.height>0?ThickRect:EmptyRect;if(!_valid||r.width<=0||r.height<=0){point=default;return false;}
            point=r.center-localCenter+new Vector2(random.Between(-.35f,.35f)*r.width,random.Between(-.35f,.35f)*r.height);
            point=new Vector2(Mathf.Clamp(point.x,domain.xMin,domain.xMax),Mathf.Clamp(point.y,domain.yMin,domain.yMax));return true;
        }
        internal float SplitScore(HiddenObjectSpawn spawn,Rect bounds)
        {
            var r=EmptyRect;float x0=Mathf.Max(bounds.xMin,r.xMin),x1=Mathf.Min(bounds.xMax,r.xMax),y0=Mathf.Max(bounds.yMin,r.yMin),y1=Mathf.Min(bounds.yMax,r.yMax);
            if(x1<=x0||y1<=y0)return 0;int hits=0;Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);
            for(int y=0;y<5;y++)for(int x=0;x<5;x++)
            {
                Visit();var p=new Vector2(Mathf.Lerp(x0,x1,(x+.5f)/5),Mathf.Lerp(y0,y1,(y+.5f)/5));
                if(!HiddenObjectGeometry.ContainsVisible(_plan.Items[spawn.ItemIndex],p,spawn.Position,spawn.Rotation,spawn.Scale))continue;
                hits++;min=Vector2.Min(min,p);max=Vector2.Max(max,p);
            }
            if(hits==0)return 0;
            float remainder=Mathf.Max(Mathf.Max((min.x-r.xMin)*r.height,(r.xMax-max.x)*r.height),Mathf.Max((min.y-r.yMin)*r.width,(r.yMax-max.y)*r.width));
            return 1-Mathf.Clamp01(remainder/(r.width*r.height));
        }
    }
}
