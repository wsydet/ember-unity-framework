using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>The original two-dimensional windows on a private coarse occupancy grid.</summary>
    internal sealed class HiddenObjectWindowDemand
    {
        #region 内部参数
        internal sealed class Window
        {internal Rect view;internal int x0,x1,y0,y1;internal int Cells=>(x1-x0+1)*(y1-y0+1);}
        internal sealed class State
        {internal int occupied;internal float empty;internal Rect witness;}
        internal sealed class Summary
        {internal State[] windows;internal int occupied;internal float maximum,sum,debt;internal long epoch;}
        internal sealed class Patch
        {internal int[] cells;internal Summary summary;}
        private readonly HiddenObjectPlan _plan;
        private readonly HiddenObjectLayoutLedger _ledger;
        internal readonly int Columns,Rows;
        internal readonly float Dx,Dy;
        internal readonly Window[] Windows;
        private int[][] _members;
        private long _epoch;
        internal int MaximumMembership{get;private set;}
        #endregion
        #region 内部方法
        private static Rect Intersect(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
        private Rect CellRect(int cell)=>new(_plan.Region.xMin+(cell%Columns)*Dx,_plan.Region.yMin+(cell/Columns)*Dy,Dx,Dy);
        private float MinimumSide=>_plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*(_plan.ScrollMode==HiddenObjectScrollMode.Horizontal?_plan.Viewport.VisibleWorldHeight:_plan.ScrollMode==HiddenObjectScrollMode.Vertical?_plan.Viewport.VisibleWorldWidth:Mathf.Min(_plan.Viewport.VisibleWorldWidth,_plan.Viewport.VisibleWorldHeight));
        private void CompleteSummary(Summary summary)
        {
            summary.maximum=0;summary.sum=0;summary.debt=0;float global=(float)summary.occupied/(Columns*Rows);
            for(int w=0;w<Windows.Length;w++)
            {
                _ledger.Visit(1,"coarse/window-reduce",true);var state=summary.windows[w];summary.maximum=Mathf.Max(summary.maximum,state.empty);summary.sum+=state.empty;
                float coverage=(float)state.occupied/Windows[w].Cells;summary.debt+=Mathf.Max(0,global*_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio]-coverage);
            }
        }
        #endregion
        #region 外部方法
        internal HiddenObjectWindowDemand(HiddenObjectPlan plan,HiddenObjectLayoutLedger ledger)
        {
            _plan=plan;_ledger=ledger;float cell=Mathf.Min(plan.Viewport.VisibleWorldWidth,plan.Viewport.VisibleWorldHeight)/32;
            int cx=Mathf.Max(1,Mathf.CeilToInt(plan.Region.width/cell)),cy=Mathf.Max(1,Mathf.CeilToInt(plan.Region.height/cell));float reduction=Mathf.Max(1,Mathf.Sqrt((long)cx*cy/16384f));
            Columns=Mathf.Max(1,Mathf.FloorToInt(cx/reduction));Rows=Mathf.Max(1,Mathf.FloorToInt(cy/reduction));Dx=plan.Region.width/Columns;Dy=plan.Region.height/Rows;
            Windows=HiddenObjectContinuity.WindowViews(plan.ScrollFrame,plan.LevelId).Select(view=>new Window{view=view,x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-plan.Region.xMin)/Dx),0,Columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-plan.Region.xMin)/Dx)-1,0,Columns-1),y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-plan.Region.yMin)/Dy),0,Rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-plan.Region.yMin)/Dy)-1,0,Rows-1)}).ToArray();
            ledger.Visit(Windows.Length,"windowGraph/window");
        }
        internal IEnumerable<bool> BuildAssociations()
        {
            var lists=new List<int>[Columns*Rows];_ledger.Visit(lists.Length,"windowGraph/array-zero");
            for(int w=0;w<Windows.Length;w++)
            {
                var view=Windows[w];for(int y=view.y0;y<=view.y1;y++){for(int x=view.x0;x<=view.x1;x++){int cell=y*Columns+x;(lists[cell]??=new List<int>(6)).Add(w);_ledger.Visit(1,"windowGraph/cell-membership");}yield return false;}
            }
            _members=new int[lists.Length][];for(int c=0;c<lists.Length;c++){_members[c]=lists[c]?.ToArray()??Array.Empty<int>();_ledger.Visit(1+_members[c].Length,"windowGraph/freeze");if((c&255)==255)yield return false;}
        }
        internal IEnumerable<bool> CertifyMembership()
        {for(int c=0;c<_members.Length;c++){_ledger.Visit(1,"windowGraph/membership-max");MaximumMembership=Math.Max(MaximumMembership,_members[c].Length);if((c&255)==255)yield return false;}_ledger.Visit(1,"windowGraph/membership-record");}
        internal Summary Empty()
        {
            var result=new Summary{windows=new State[Windows.Length],epoch=++_epoch};for(int w=0;w<Windows.Length;w++){_ledger.Visit(1,"coarse/empty-window",true);result.windows[w]=new State{empty=1,witness=Windows[w].view};}CompleteSummary(result);return result;
        }
        internal Rect Target(Summary summary){int ignored;return Target(summary,out ignored);}
        internal Rect Target(Summary summary,out int index)
        {_ledger.Visit(Windows.Length,"coarse/target-window",true);int best=0;for(int w=1;w<Windows.Length;w++)if(summary.windows[w].empty>summary.windows[best].empty+1e-6f)best=w;index=best;return summary.windows[best].witness;}
        internal bool Occupied(HiddenObjectPrefixMask mask,Vector2 point)
        {int x=Mathf.Clamp(Mathf.FloorToInt((point.x-_plan.Region.xMin)/Dx),0,Columns-1),y=Mathf.Clamp(Mathf.FloorToInt((point.y-_plan.Region.yMin)/Dy),0,Rows-1);_ledger.Visit(1,"coarse/support-query",true);return mask.Contains(y*Columns+x);}
        internal long PatchUpper(Rect bounds,HiddenObjectItem item)
        {
            int x0=Mathf.Clamp(Mathf.FloorToInt((bounds.xMin-_plan.Region.xMin)/Dx),0,Columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((bounds.xMax-_plan.Region.xMin)/Dx),0,Columns-1),y0=Mathf.Clamp(Mathf.FloorToInt((bounds.yMin-_plan.Region.yMin)/Dy),0,Rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((bounds.yMax-_plan.Region.yMin)/Dy),0,Rows-1);
            long box=(long)(x1-x0+1)*(y1-y0+1),upper=box*(6+item.HitShape.MeshTriangles.Length/3)+4L*Windows.Length+2*Columns+1;
            foreach(var w in Windows)upper+=3L*w.Cells+(w.y1-w.y0+1)+Columns+1;
            // membership, sparse list, summary copy/reduction, detached-page header and eventual release.
            return upper+box*(Windows.Length+3L)+6L*Windows.Length+3L*((Columns*Rows+63)/64);
        }
        internal sealed class RasterDelta : IDisposable
        {
            internal readonly HiddenObjectWindowDemand owner;internal readonly HiddenObjectPrefixMask parent;internal readonly Summary before;internal readonly long epoch;internal readonly HiddenObjectSpawn spawn;internal readonly Rect bounds;
            internal int[] cells,added;internal bool[] touched;internal HashSet<int> set;internal bool released;
            internal RasterDelta(HiddenObjectWindowDemand owner,HiddenObjectPrefixMask parent,Summary before,HiddenObjectSpawn spawn,Rect bounds,int[] cells,HashSet<int> set,bool[] touched,int[] added)
            {this.owner=owner;this.parent=parent;this.before=before;epoch=before.epoch;this.spawn=spawn;this.bounds=bounds;this.cells=cells;this.set=set;this.touched=touched;this.added=added;}
            public void Dispose(){if(released)return;released=true;cells=null;set=null;touched=null;added=null;owner._ledger.CompleteCleanup(1,"coarse/delta-release");}
        }
        internal struct ServiceVector
        {internal bool known;internal float maximum,sum,debt;}
        private int RasterBox(Rect bounds)
        {
            int x0=Mathf.Clamp(Mathf.FloorToInt((bounds.xMin-_plan.Region.xMin)/Dx),0,Columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((bounds.xMax-_plan.Region.xMin)/Dx),0,Columns-1),y0=Mathf.Clamp(Mathf.FloorToInt((bounds.yMin-_plan.Region.yMin)/Dy),0,Rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((bounds.yMax-_plan.Region.yMin)/Dy),0,Rows-1);
            return (x1-x0+1)*(y1-y0+1);
        }
        internal long DeltaUpper(Rect bounds,HiddenObjectItem item)
        {long box=RasterBox(bounds);return box*(item.HitShape.MeshTriangles.Length/3+(item.HitShape.Bilinear?4:1)+(MaximumMembership==0?Windows.Length:MaximumMembership)+7L)+2L*Windows.Length+2;}
        internal void ValidateDelta(HiddenObjectPrefixMask parent,Summary before,HiddenObjectSpawn spawn,Rect bounds,RasterDelta delta)
        {
            if(delta==null||delta.released||!ReferenceEquals(delta.owner,this)||!ReferenceEquals(delta.parent,parent)||!ReferenceEquals(delta.before,before)||delta.epoch!=before.epoch||parent.Released||!delta.bounds.Equals(bounds)||delta.spawn.InstanceId!=spawn.InstanceId||delta.spawn.ItemIndex!=spawn.ItemIndex||delta.spawn.SelectedProposal!=spawn.SelectedProposal||delta.spawn.Position!=spawn.Position||delta.spawn.Rotation!=spawn.Rotation||delta.spawn.Scale!=spawn.Scale)
                throw new InvalidOperationException("Raster delta belongs to a different graph, parent, epoch or exact pose");
        }
        internal IEnumerable<bool> RasterizeDelta(HiddenObjectPrefixMask parent,Summary before,HiddenObjectItem item,HiddenObjectSpawn spawn,Rect bounds,Action<RasterDelta> complete)
        {
            if(!_ledger.CanSoft(DeltaUpper(bounds,item))){complete(null);yield break;}
            _ledger.OwnCleanup(1);bool handed=false;
            try
            {
            int box=RasterBox(bounds);_ledger.Visit(box,"coarse/delta-list-zero",true);var cells=new List<int>(box);var touched=new bool[Windows.Length];var added=new int[Windows.Length];_ledger.Visit(2L*Windows.Length,"coarse/patch-array-zero",true);
            int x0=Mathf.Clamp(Mathf.FloorToInt((bounds.xMin-_plan.Region.xMin)/Dx),0,Columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((bounds.xMax-_plan.Region.xMin)/Dx),0,Columns-1),y0=Mathf.Clamp(Mathf.FloorToInt((bounds.yMin-_plan.Region.yMin)/Dy),0,Rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((bounds.yMax-_plan.Region.yMin)/Dy),0,Rows-1);
            for(int y=y0;y<=y1;y++)
            {
                for(int x=x0;x<=x1;x++)
                {
                    int cell=y*Columns+x;_ledger.Visit(1,"coarse/patch-cell",true);if(parent.Contains(cell))continue;
                    var world=_plan.Region.min+new Vector2((x+.5f)*Dx,(y+.5f)*Dy);var local=HiddenObjectGeometry.Transform(world-spawn.Position,Vector2.zero,-spawn.Rotation,1/spawn.Scale);
                    if(!item.HitShape.ContainsForLayout(local,_ledger,true))continue;cells.Add(cell);_ledger.Visit(1,"coarse/sparse-append",true);
                    foreach(int w in _members[cell]){_ledger.Visit(1,"coarse/window-delta",true);added[w]++;if(CellRect(cell).Overlaps(before.windows[w].witness))touched[w]=true;}
                }
                yield return false;
            }
            var patch=cells.ToArray();var set=new HashSet<int>(patch);_ledger.Visit(patch.Length*2L,"coarse/sparse-freeze",true);
            var delta=new RasterDelta(this,parent,before,spawn,bounds,patch,set,touched,added);handed=true;
            try{complete(delta);}catch{delta.Dispose();throw;}
            }
            finally{if(!handed)_ledger.CompleteCleanup(1,"coarse/delta-release");}
        }
        internal long CompleteUpper(RasterDelta delta)
        {
            _ledger.Visit(Windows.Length,"coarse/complete-upper-scan",true);long upper=3L*Windows.Length+2L*Columns+1;
            for(int w=0;w<Windows.Length;w++)if(delta.touched[w])upper+=Columns+3L*Windows[w].Cells+(Windows[w].y1-Windows[w].y0+1);
            return upper;
        }
        internal IEnumerable<bool> CompletePatchFromDelta(HiddenObjectPrefixMask parent,Summary before,HiddenObjectSpawn spawn,Rect bounds,RasterDelta delta,Action<Patch> complete)
        {
            ValidateDelta(parent,before,spawn,bounds,delta);long upper=CompleteUpper(delta);if(!_ledger.CanSoft(upper)){complete(null);yield break;}long start=_ledger.Used;
            var summary=new Summary{windows=new State[Windows.Length],occupied=before.occupied+delta.cells.Length,epoch=++_epoch};var heights=new int[Columns];var stack=new int[Columns+1];_ledger.Visit(Windows.Length+2L*Columns+1,"coarse/summary-init",true);
            for(int w=0;w<Windows.Length;w++)
            {
                var previous=before.windows[w];var state=new State{occupied=previous.occupied+delta.added[w],empty=previous.empty,witness=previous.witness};summary.windows[w]=state;_ledger.Visit(1,"coarse/window-copy",true);
                // Adding cells cannot enlarge an empty rectangle. A surviving witness certifies reuse on THIS parent only.
                if(!delta.touched[w])continue;var window=Windows[w];Array.Clear(heights,0,heights.Length);_ledger.Visit(heights.Length,"coarse/heights-clear",true);float largest=0;Rect witness=default;
                for(int y=window.y0;y<=window.y1;y++)
                {
                    for(int x=window.x0;x<=window.x1;x++){_ledger.Visit(1,"coarse/histogram-cell",true);int c=y*Columns+x;heights[x]=parent.Contains(c)||delta.set.Contains(c)?0:heights[x]+1;}
                    int top=-1;for(int x=window.x0;x<=window.x1+1;x++)
                    {
                        int current=x<=window.x1?heights[x]:0;while(top>=0&&heights[stack[top]]>current){_ledger.Visit(1,"coarse/histogram-pop",true);int h=heights[stack[top--]],left=top<0?window.x0:stack[top]+1;var rect=Intersect(new Rect(_plan.Region.xMin+left*Dx,_plan.Region.yMin+(y-h+1)*Dy,(x-left)*Dx,h*Dy),window.view);if(rect.width+1e-6f<MinimumSide||rect.height+1e-6f<MinimumSide)continue;float fraction=rect.width*rect.height/(window.view.width*window.view.height);if(fraction>largest){largest=fraction;witness=rect;}}
                        _ledger.Visit(1,"coarse/histogram-push",true);stack[++top]=x;
                    }
                    yield return false;
                }
                state.empty=largest;state.witness=witness;
            }
            CompleteSummary(summary);if(_ledger.Used-start>upper)throw new HiddenObjectDiagnostic("CostCertificateViolation",_plan.LevelId,"coarse/complete","Complete patch exceeded its upper");complete(new Patch{cells=delta.cells,summary=summary});
        }
        internal IEnumerable<bool> BuildPatch(HiddenObjectPrefixMask parent,Summary before,HiddenObjectItem item,HiddenObjectSpawn spawn,Rect bounds,Action<Patch> complete)
        {
            if(!_ledger.CanSoft(PatchUpper(bounds,item)+DeltaUpper(bounds,item))){complete(null);yield break;}
            RasterDelta delta=null;
            try
            {
                foreach(var step in RasterizeDelta(parent,before,item,spawn,bounds,d=>delta=d))yield return step;
                if(delta==null){complete(null);yield break;}
                foreach(var step in CompletePatchFromDelta(parent,before,spawn,bounds,delta,complete))yield return step;
            }
            finally{delta?.Dispose();}
        }
        internal IEnumerable<bool> EvaluateService(RasterDelta delta,float[] targets,float[] remaining,bool terminal,Action<ServiceVector> complete)
        {
            ValidateDelta(delta.parent,delta.before,delta.spawn,delta.bounds,delta);var score=new ServiceVector{known=true};float global=(float)(delta.before.occupied+delta.cells.Length)/(Columns*Rows);
            for(int w=0;w<Windows.Length;w++)
            {
                _ledger.Visit(1,"coarse/preselect-service",true);int occupied=delta.before.windows[w].occupied+delta.added[w];
                if(!terminal){float served=occupied*Dx*Dy;float deficit=Mathf.Max(0,(targets[w]-served-remaining[w])/Mathf.Max(1e-6f,targets[w]));score.maximum=Mathf.Max(score.maximum,deficit);score.sum+=deficit;}
                score.debt+=Mathf.Max(0,global*_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio]-(float)occupied/Windows[w].Cells);if((w&31)==31)yield return false;
            }
            complete(score);
        }
        internal static int CompareService(ServiceVector a,ServiceVector b)
        {if(!a.known||!b.known)throw new InvalidOperationException("Unknown vector cannot rank as zero");int c=a.maximum.CompareTo(b.maximum);if(c!=0)return c;c=a.sum.CompareTo(b.sum);return c!=0?c:a.debt.CompareTo(b.debt);}

        #endregion
    }
}
