using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectContinuity
    {
        private sealed class SourceRankingSnapshot
        {
            internal HiddenObjectContinuityReport report;
            internal int stride,columns,rows;
            internal int[] occupiedFineCells;
            internal readonly Dictionary<int,SourceContribution> contributions=new();
            internal readonly Dictionary<HiddenObjectWindowCoverage,float> baselineEmpty=new();
        }
        private sealed class SourceContribution {internal Dictionary<int,int> cells;internal Rect bounds;}
        private SourceRankingSnapshot _sourceRanking;
        private long _sourceRankingWork;
        private int _sourceRankingStops;
        internal long SourceRankingWork=>_sourceRankingWork;
        internal int SourceRankingStops=>_sourceRankingStops;
        internal int SourceRankingCells=>_sourceRanking?.occupiedFineCells.Length??0;
        internal int SourceRankingStride=>_sourceRanking?.stride??0;
        private bool RankVisit()
        {
            // Ranking cannot consume the fine certification reserve. Both limits
            // are inside the existing ledger, not additional generation budgets.
            if(_sourceRankingWork>=Math.Min(4000000,_budget/8)||_work>=_budget-Math.Min(8000000,_budget/3))
            {_sourceRankingStops++;return false;}
            _sourceRankingWork++;Visit();return true;
        }
        private IEnumerable<bool> PrepareSourceRanking()
        {
            if(_sourceRanking!=null&&ReferenceEquals(_sourceRanking.report,Report))yield break;
            _sourceRanking=null;int stride=Mathf.Max(1,Mathf.CeilToInt(Mathf.Sqrt((long)_columns*_rows/4096f)));
            while((long)Mathf.CeilToInt((float)_columns/stride)*Mathf.CeilToInt((float)_rows/stride)>4096)stride++;
            var next=new SourceRankingSnapshot{report=Report,stride=stride,columns=Mathf.CeilToInt((float)_columns/stride),rows=Mathf.CeilToInt((float)_rows/stride)};
            next.occupiedFineCells=new int[next.columns*next.rows];int work=0;
            for(int y=0;y<_rows;y++)for(int x=0;x<_columns;x++)
            {
                if(!RankVisit())yield break;
                if(_counts[y*_columns+x]>0)next.occupiedFineCells[y/stride*next.columns+x/stride]++;
                if((++work&1023)==0)yield return false;
            }
            _sourceRanking=next;
        }
        // This virtual removal never edits counts, per-instance cells, prefix,
        // stamps, changed bounds or Report. Coarse cells retain shared fine cells.
        internal IEnumerable<bool> SourceLossExcluding(int id,Action<float> complete)
        {
            foreach(var step in PrepareSourceRanking())yield return step;
            var summary=_sourceRanking;if(summary==null){complete(-1);yield break;}
            var cells=_instanceCells[id];if(cells==null||cells.Count==0){complete(0);yield break;}
            var unique=new Dictionary<int,int>();int minX=_columns,minY=_rows,maxX=-1,maxY=-1,work=0;
            foreach(int cell in cells)
            {
                if(!RankVisit()){complete(-1);yield break;}
                if(_counts[cell]==1)
                {
                    int x=cell%_columns,y=cell/_columns,key=y/summary.stride*summary.columns+x/summary.stride;
                    unique.TryGetValue(key,out int count);unique[key]=count+1;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                }
                if((++work&255)==0)yield return false;
            }
            if(maxX<0){summary.contributions[id]=new SourceContribution{cells=unique,bounds=default};complete(0);yield break;}
            var bounds=new Rect(_plan.Region.xMin+minX*_dx,_plan.Region.yMin+minY*_dy,(maxX-minX+1)*_dx,(maxY-minY+1)*_dy);
            summary.contributions[id]=new SourceContribution{cells=unique,bounds=bounds};
            float dx=_dx*summary.stride,dy=_dy*summary.stride,loss=0;
            var current=new int[summary.columns];var removed=new int[summary.columns];var stack=new int[summary.columns+1];
            foreach(var window in Report.Windows)
            {
                var view=window.View;if(!view.Overlaps(bounds))continue;
                int x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-_plan.Region.xMin)/dx),0,summary.columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-_plan.Region.xMin)/dx)-1,0,summary.columns-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-_plan.Region.yMin)/dy),0,summary.rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-_plan.Region.yMin)/dy)-1,0,summary.rows-1);
                Array.Clear(current,0,current.Length);Array.Clear(removed,0,removed.Length);bool originalCached=summary.baselineEmpty.TryGetValue(window,out float originalLargest);float withoutLargest=0;
                float q=_plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*Mathf.Min(view.width,view.height);
                for(int y=y0;y<=y1;y++)
                {
                    for(int x=x0;x<=x1;x++)
                    {
                        if(!RankVisit()){complete(-1);yield break;}int cell=y*summary.columns+x;unique.TryGetValue(cell,out int contribution);
                        current[x]=summary.occupiedFineCells[cell]>0?0:current[x]+1;
                        removed[x]=summary.occupiedFineCells[cell]>contribution?0:removed[x]+1;
                    }
                    for(int pass=originalCached?1:0;pass<2;pass++)
                    {
                        var heights=pass==0?current:removed;int top=-1;float largest=0;
                        for(int x=x0;x<=x1+1;x++)
                        {
                            int height=x<=x1?heights[x]:0;
                            while(top>=0&&heights[stack[top]]>height)
                            {
                                if(!RankVisit()){complete(-1);yield break;}int h=heights[stack[top--]],left=top<0?x0:stack[top]+1;
                                var rectangle=Intersection(new Rect(_plan.Region.xMin+left*dx,_plan.Region.yMin+(y-h+1)*dy,(x-left)*dx,h*dy),view);
                                if(rectangle.width>=q&&rectangle.height>=q)largest=Mathf.Max(largest,rectangle.width*rectangle.height/(view.width*view.height));
                            }
                            stack[++top]=x;
                        }
                        if(pass==0)originalLargest=Mathf.Max(originalLargest,largest);else withoutLargest=Mathf.Max(withoutLargest,largest);
                    }
                    if((++work&3)==0)yield return false;
                }
                summary.baselineEmpty[window]=originalLargest;loss=Mathf.Max(loss,withoutLargest-originalLargest);yield return false;
            }
            complete(Mathf.Max(0,loss));
        }
        private IEnumerable<bool> RankWindow(SourceRankingSnapshot summary,Rect view,Dictionary<int,int> remove,HashSet<int> add,Action<float> complete)
        {
            float dx=_dx*summary.stride,dy=_dy*summary.stride;
            int x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-_plan.Region.xMin)/dx),0,summary.columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-_plan.Region.xMin)/dx)-1,0,summary.columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-_plan.Region.yMin)/dy),0,summary.rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-_plan.Region.yMin)/dy)-1,0,summary.rows-1);
            var heights=new int[summary.columns];var stack=new int[summary.columns+1];float largest=0,q=_plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*Mathf.Min(view.width,view.height);
            for(int y=y0;y<=y1;y++)
            {
                for(int x=x0;x<=x1;x++)
                {
                    if(!RankVisit()){complete(-1);yield break;}int cell=y*summary.columns+x,removed=0;remove?.TryGetValue(cell,out removed);
                    bool occupied=summary.occupiedFineCells[cell]>removed||add!=null&&add.Contains(cell);heights[x]=occupied?0:heights[x]+1;
                }
                int top=-1;
                for(int x=x0;x<=x1+1;x++)
                {
                    int height=x<=x1?heights[x]:0;
                    while(top>=0&&heights[stack[top]]>height)
                    {
                        if(!RankVisit()){complete(-1);yield break;}int h=heights[stack[top--]],left=top<0?x0:stack[top]+1;
                        var rectangle=Intersection(new Rect(_plan.Region.xMin+left*dx,_plan.Region.yMin+(y-h+1)*dy,(x-left)*dx,h*dy),view);
                        if(rectangle.width>=q&&rectangle.height>=q)largest=Mathf.Max(largest,rectangle.width*rectangle.height/(view.width*view.height));
                    }
                    stack[++top]=x;
                }
                if((y&3)==3)yield return false;
            }
            complete(largest);
        }
        // Joint coarse overlay: remove this source's exclusive contribution, add
        // only sampled true alpha from this frozen candidate, then rank all windows.
        // It is a soft estimate and consumes no extra fine Measure allowance.
        internal IEnumerable<bool> CandidateSourceObjective(int id,HiddenObjectSpawn spawn,Action<float,float,ulong> complete)
        {
            var summary=_sourceRanking;
            if(summary==null||!ReferenceEquals(summary.report,Report)||!summary.contributions.TryGetValue(id,out var source))
            {complete(-1,-1,0);yield break;}
            float dx=_dx*summary.stride,dy=_dy*summary.stride;var hit=_plan.Items[spawn.ItemIndex].HitShape;var native=hit.VisibleBounds;
            var p0=HiddenObjectGeometry.Transform(native.min,spawn.Position,spawn.Rotation,spawn.Scale);var p1=HiddenObjectGeometry.Transform(native.max,spawn.Position,spawn.Rotation,spawn.Scale);
            var p2=HiddenObjectGeometry.Transform(new Vector2(native.xMin,native.yMax),spawn.Position,spawn.Rotation,spawn.Scale);var p3=HiddenObjectGeometry.Transform(new Vector2(native.xMax,native.yMin),spawn.Position,spawn.Rotation,spawn.Scale);
            var minimum=Vector2.Min(Vector2.Min(p0,p1),Vector2.Min(p2,p3));var maximum=Vector2.Max(Vector2.Max(p0,p1),Vector2.Max(p2,p3));var destination=Rect.MinMaxRect(minimum.x-dx,minimum.y-dy,maximum.x+dx,maximum.y+dy);
            int x0=Mathf.Clamp(Mathf.FloorToInt((destination.xMin-_plan.Region.xMin)/dx),0,summary.columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((destination.xMax-_plan.Region.xMin)/dx),0,summary.columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((destination.yMin-_plan.Region.yMin)/dy),0,summary.rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((destination.yMax-_plan.Region.yMin)/dy),0,summary.rows-1);
            var added=new HashSet<int>();ulong key=1469598103934665603UL;int work=0;
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
            {
                bool visible=false;
                for(int sy=0;sy<3&&!visible;sy++)for(int sx=0;sx<3&&!visible;sx++)
                {
                    if(!RankVisit()){complete(-1,-1,0);yield break;}
                    var point=new Vector2(_plan.Region.xMin+(x+(sx+.5f)/3)*dx,_plan.Region.yMin+(y+(sy+.5f)/3)*dy);
                    visible=HiddenObjectGeometry.ContainsVisible(_plan.Items[spawn.ItemIndex],point,spawn.Position,spawn.Rotation,spawn.Scale);
                }
                if(visible){int cell=y*summary.columns+x;added.Add(cell);key=(key^(uint)cell)*1099511628211UL;}
                if((++work&15)==0)yield return false;
            }
            float max=0,sum=0;
            foreach(var window in Report.Windows)
            {
                if(!summary.baselineEmpty.TryGetValue(window,out float original))
                {
                    foreach(var step in RankWindow(summary,window.View,null,null,v=>original=v))yield return step;
                    if(original<0){complete(-1,-1,0);yield break;}summary.baselineEmpty[window]=original;
                }
                float next=original;
                if(source.cells.Count>0&&window.View.Overlaps(source.bounds)||window.View.Overlaps(destination))
                {foreach(var step in RankWindow(summary,window.View,source.cells,added,v=>next=v))yield return step;}
                if(next<0){complete(-1,-1,0);yield break;}max=Mathf.Max(max,next);sum+=next;
            }
            complete(max,sum,key);
        }
    }
}
