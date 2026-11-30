using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectWindowCoverage
    {
        public Rect View {get;internal set;}
        public float Coverage {get;internal set;}
        public float ThickEmptyFraction {get;internal set;}
        public Rect ThickEmptyRect {get;internal set;}
    }
    public sealed class HiddenObjectContinuityReport
    {
        public HiddenObjectViewportSpec Viewport {get;internal set;}
        public IReadOnlyList<HiddenObjectWindowCoverage> Windows {get;internal set;}
        public float GlobalCoverage {get;internal set;}
        public float MinimumWindowCoverage {get;internal set;}
        public float MeanWindowCoverage {get;internal set;}
        public float WindowCoverageCV {get;internal set;}
        public float WindowCoverageRatio {get;internal set;}
        public float MaxThickEmptyRectFraction {get;internal set;}
        public Rect WorstEmptyRect {get;internal set;}
        public Rect WorstWindow {get;internal set;}
        public int Columns {get;internal set;}
        public int Rows {get;internal set;}
        public Vector2 QuantizationLogicalPixels {get;internal set;}
        public long GridVisits {get;internal set;}
        public long NativePixels {get;internal set;}
        public long ProjectedRunPolygons {get;internal set;}
        public double ElapsedMilliseconds {get;internal set;}
        public float MaximumDeficit {get;internal set;}
        public float SumDeficit {get;internal set;}
        public bool Passed=>MaximumDeficit<=1e-5f;
    }

    /// <summary>真实alpha逐行run与Sprite mesh相交，再保守max-pool像素足迹。几何碰撞仍由精确轮廓独立校验。</summary>
    internal sealed partial class HiddenObjectContinuity
    {
        #region 内部参数
        private readonly HiddenObjectPlan _plan;
        private readonly int _columns,_rows;
        private readonly Rect _region;
        private readonly IReadOnlyList<HiddenObjectItem> _sourceItems;
        private HiddenObjectSpawn?[] _installed;
        private readonly float _dx,_dy;
        private ushort[] _counts;
        private int[] _stamps,_prefix;
        private List<int>[] _instanceCells;
        private readonly Dictionary<int,List<Vector2[]>> _native=new();
        private readonly Dictionary<string,List<Vector2[]>> _nativeBySignature=new(StringComparer.Ordinal);
        private readonly Dictionary<int,float> _nativeAreaProxy=new();
        private readonly Dictionary<string,float> _nativeAreaBySignature=new(StringComparer.Ordinal);
        private readonly Dictionary<(int item,float scale,float angle,float dx,float dy),ProjectionBound> _projectionCostCache=new();
        private long _work,_nativePixels,_projectedPolygons;
        private readonly long _budget;
        private readonly HiddenObjectLayoutLedger _layoutLedger;
        private bool _nativeSealed;
        private bool _workspacePending,_workspaceStarted;
        private readonly int _workspaceCount;
        internal string WorkspaceStage {get;private set;}
        private int _stamp;
        private readonly List<Rect> _changedBounds=new();
        internal HiddenObjectContinuityReport Report {get;private set;}
        internal long Work=>_layoutLedger?.Used??_work;
        #endregion
        #region 内部方法
        private void Visit()
        {_layoutLedger?.Visit(1,"native/cell");if(++_work>_budget)throw new HiddenObjectDiagnostic("ContinuityBudgetExhausted",_plan.LevelId,"continuity/cellBudget","格访问="+_work+" / "+_budget+"；未提交部分世界");}
        private static void Clip(List<Vector2> input,List<Vector2> output,int axis,float edge,bool minimum,HiddenObjectLayoutLedger ledger=null)
        {
            ledger?.Visit(input.Count,"native/mesh-clip-vertex");output.Clear();if(input.Count==0)return;var previous=input[input.Count-1];bool last=minimum?previous[axis]>=edge:previous[axis]<=edge;
            foreach(var current in input)
            {
                bool inside=minimum?current[axis]>=edge:current[axis]<=edge;
                if(inside!=last){float t=(edge-previous[axis])/(current[axis]-previous[axis]);output.Add(Vector2.LerpUnclamped(previous,current,t));}
                if(inside)output.Add(current);previous=current;last=inside;
            }
        }
        private IEnumerable<bool> BuildNative(int itemIndex)
        {
            if(_native.ContainsKey(itemIndex))yield break;
            if(_nativeSealed)throw new InvalidOperationException("Frozen native cache has no item entry");
            string signature=_plan.Items[itemIndex].ResourceSignature;if(_nativeBySignature.TryGetValue(signature,out var cached)){_native[itemIndex]=cached;_nativeAreaProxy[itemIndex]=_nativeAreaBySignature[signature];yield break;}
            var hit=_plan.Items[itemIndex].HitShape;var polygons=new List<Vector2[]>();var a=new List<Vector2>(8);var b=new List<Vector2>(8);float halo=hit.Bilinear?.5f:0;long visiblePixels=0;
            for(int y=0;y<hit.Height;y++)
            {
                int x=0;
                while(x<hit.Width)
                {
                    _nativePixels++;NativeCost(1,"native/pixel");if(!hit.NativeVisible(x,y)){x++;continue;}int first=x++;
                    while(x<hit.Width){_nativePixels++;NativeCost(1,"native/pixel");if(!hit.NativeVisible(x,y))break;x++;}
                    visiblePixels+=x-first;var minimum=hit.Origin+Vector2.Scale(hit.Step,new Vector2(first-halo,y-halo));
                    var maximum=hit.Origin+Vector2.Scale(hit.Step,new Vector2(x+halo,y+1+halo));
                    for(int tri=0;tri<hit.MeshTriangles.Length;tri+=3)
                    {
                        NativeCost(3,"native/mesh-triangle");a.Clear();a.Add(hit.MeshVertices[hit.MeshTriangles[tri]]);a.Add(hit.MeshVertices[hit.MeshTriangles[tri+1]]);a.Add(hit.MeshVertices[hit.MeshTriangles[tri+2]]);
                        Clip(a,b,0,minimum.x,true,_layoutLedger);Clip(b,a,0,maximum.x,false,_layoutLedger);Clip(a,b,1,minimum.y,true,_layoutLedger);Clip(b,a,1,maximum.y,false,_layoutLedger);
                        NativeCost(a.Count*2L,"native/polygon-area-copy");
                        if(a.Count>=3&&Mathf.Abs(HiddenObjectGeometry.Area(a))>1e-10f)polygons.Add(a.ToArray());
                    }
                }
                if((y&1)==1)yield return false;
            }
            _native[itemIndex]=polygons;_nativeBySignature[signature]=polygons;_nativeAreaProxy[itemIndex]=visiblePixels*hit.Step.x*hit.Step.y;_nativeAreaBySignature[signature]=_nativeAreaProxy[itemIndex];
        }
        private static bool OverlapsCell(Vector2[] polygon,int count,Vector2 center,Vector2 half)
        {
            for(int i=0;i<count;i++)
            {
                var edge=polygon[(i+1)%count]-polygon[i];var axis=new Vector2(-edge.y,edge.x);float low=float.MaxValue,high=float.MinValue;
                for(int j=0;j<count;j++){float p=Vector2.Dot(polygon[j],axis);low=Mathf.Min(low,p);high=Mathf.Max(high,p);}
                float c=Vector2.Dot(center,axis),radius=Mathf.Abs(axis.x)*half.x+Mathf.Abs(axis.y)*half.y;
                if(high<c-radius-1e-7f||low>c+radius+1e-7f)return false;
            }
            return true;
        }
        private int Sum(int x0,int y0,int x1,int y1)
        {int stride=_columns+1;return _prefix[(y1+1)*stride+x1+1]-_prefix[y0*stride+x1+1]-_prefix[(y1+1)*stride+x0]+_prefix[y0*stride+x0];}
        private static Rect Intersection(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
        #endregion
        #region 外部方法
        internal HiddenObjectContinuity(HiddenObjectPlan plan,int count,HiddenObjectLayoutLedger ledger=null,HiddenObjectContinuity nativeCache=null,bool nativeOnly=false,bool deferWorkspace=false)
        {
            _plan=plan;_region=plan.Region;_sourceItems=plan.Items;_layoutLedger=ledger;NativeCost(2,"native/resource-cache-key");plan.Require(nativeCache==null||ReferenceEquals(_sourceItems,nativeCache._sourceItems),"NativeCacheSourceMismatch","native/cache","Frozen resource list changed; rebuild native cache before sharing projection entries");float cross=plan.ScrollMode==HiddenObjectScrollMode.Vertical?plan.Region.width:plan.ScrollMode==HiddenObjectScrollMode.Horizontal?plan.Region.height:Mathf.Min(plan.Viewport.VisibleWorldWidth,plan.Viewport.VisibleWorldHeight);
            float cell=Mathf.Min(cross/96,2.5f/plan.Viewport.LogicalPixelsPerWorld);
            _columns=Mathf.CeilToInt(plan.Region.width/cell);_rows=Mathf.CeilToInt(plan.Region.height/cell);
            plan.Require(_columns>0&&_rows>0&&_columns<=4096&&_rows<=4096&&(long)_columns*_rows<=1048576,"ContinuityResolutionBudget","continuity/grid","columns="+_columns+", rows="+_rows+"；不能静默降精度");
            _dx=plan.Region.width/_columns;_dy=plan.Region.height/_rows;
            _budget=(long)plan.Settings[HiddenObjectSetting.ContinuityCellBudget];NativeCost((nativeOnly?0:2L*_columns*_rows+(long)(_columns+1)*(_rows+1))+count*2L,"native/array-zero");
            _workspaceCount=count;_workspacePending=deferWorkspace&&!nativeOnly;
            if(!_workspacePending){_counts=new ushort[nativeOnly?0:_columns*_rows];_stamps=new int[_counts.Length];_prefix=new int[nativeOnly?0:(_columns+1)*(_rows+1)];_instanceCells=new List<int>[count];_installed=new HiddenObjectSpawn?[count];}
            if(nativeCache!=null){_native=nativeCache._native;_nativeBySignature=nativeCache._nativeBySignature;_nativeAreaProxy=nativeCache._nativeAreaProxy;_nativeAreaBySignature=nativeCache._nativeAreaBySignature;_nativePixels=nativeCache._nativePixels;_projectionCostCache=nativeCache._projectionCostCache;_nativeSealed=true;}
        }
        // Capacity/zero work is paid by the constructor before any allocation. A cancelled
        // partial workspace is unusable and cannot be initialized twice; it is never published.
        internal IEnumerable<bool> InitializeWorkspace()
        {
            if(!_workspacePending)yield break;
            _plan.Require(!_workspaceStarted,"NativeWorkspaceCancelled","native/workspace","Create a new paid grid after cancelling initialization");_workspaceStarted=true;
            WorkspaceStage="counts";yield return false;_counts=new ushort[_columns*_rows];yield return false;
            WorkspaceStage="stamps";yield return false;_stamps=new int[_counts.Length];yield return false;
            WorkspaceStage="prefix";yield return false;_prefix=new int[(_columns+1)*(_rows+1)];yield return false;
            WorkspaceStage="instances";yield return false;_instanceCells=new List<int>[_workspaceCount];_installed=new HiddenObjectSpawn?[_workspaceCount];
            _workspacePending=false;yield return false;
        }
        // Published occupancy is immutable. Each runtime validation owns its prefix,
        // report, counters and iterator, so cancellation/interleaving cannot corrupt
        // either another window request or the frozen generation report.
        private HiddenObjectContinuity(HiddenObjectContinuity published)
        {
            _plan=published._plan;_region=published._region;_sourceItems=published._sourceItems;_columns=published._columns;_rows=published._rows;
            _dx=published._dx;_dy=published._dy;_counts=published._counts;
            _prefix=new int[(_columns+1)*(_rows+1)];_budget=published._budget;
            _nativePixels=published._nativePixels;_projectedPolygons=published._projectedPolygons;
        }
        internal HiddenObjectContinuity CreateMeasurement()=>new(this);
        internal IEnumerable<bool> SetItem(int id,HiddenObjectSpawn spawn)
        {
            _plan.Require(!_workspacePending,"NativeWorkspaceNotReady","native/workspace","Initialize the complete paid grid before use");
            NativeCost(8,"native/installed-pose-key");
            // Instance occupancy belongs to this exact immutable resource set, region/grid and pose.
            // Only a mutable, job-owned measurement has installed entries; final certification creates a fresh one.
            var prior=_installed[id];
            if(prior.HasValue&&prior.Value.ItemIndex==spawn.ItemIndex&&prior.Value.Position==spawn.Position&&prior.Value.Rotation==spawn.Rotation&&prior.Value.Scale==spawn.Scale)yield break;
            foreach(var step in BuildNative(spawn.ItemIndex))yield return step;
            var next=new List<int>();int stamp=++_stamp;var matrix=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);var world=new Vector2[8];NativeCost(8,"native/world-array-zero");int work=0;
            foreach(var polygon in _native[spawn.ItemIndex])
            {
                _projectedPolygons++;NativeCost(polygon.Length+1,"native/project-run");Vector2 minimum=new(float.MaxValue,float.MaxValue),maximum=new(float.MinValue,float.MinValue);
                for(int i=0;i<polygon.Length;i++){world[i]=matrix.MultiplyPoint3x4(polygon[i]);minimum=Vector2.Min(minimum,world[i]);maximum=Vector2.Max(maximum,world[i]);}
                int x0=Mathf.Clamp(Mathf.FloorToInt((minimum.x-_region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((maximum.x-_region.xMin)/_dx),0,_columns-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt((minimum.y-_region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((maximum.y-_region.yMin)/_dy),0,_rows-1);
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    Visit();int index=y*_columns+x;
                    if(_stamps[index]!=stamp&&OverlapsCell(world,polygon.Length,new Vector2(_region.xMin+(x+.5f)*_dx,_region.yMin+(y+.5f)*_dy),new Vector2(_dx,_dy)*.5f)){_stamps[index]=stamp;next.Add(index);}
                    if((++work&255)==0)yield return false;
                }
                if((++work&15)==0)yield return false;
            }
            if(_instanceCells[id]!=null){TrackChanged(_instanceCells[id]);foreach(int cell in _instanceCells[id]){NativeCost(1,"native/remove-cell");_counts[cell]--;}}
            TrackChanged(next);
            foreach(int cell in next){NativeCost(1,"native/add-cell");_counts[cell]++;}_instanceCells[id]=next;_installed[id]=spawn;NativeCost(2,"native/instance-reference");
        }
        internal IEnumerable<bool> RemoveItem(int id)
        {
            _plan.Require(!_workspacePending,"NativeWorkspaceNotReady","native/workspace","Incomplete grid cannot remove installed cells");
            var cells=_instanceCells[id];NativeCost(2,"native/remove-key");if(cells==null)yield break;
            TrackChanged(cells);int work=0;
            foreach(int cell in cells){NativeCost(1,"native/remove-cell");_counts[cell]--;if((++work&255)==0)yield return false;}
            _instanceCells[id]=null;_installed[id]=null;NativeCost(2,"native/remove-reference");
        }
        private void TrackChanged(List<int> cells)
        {
            if(cells.Count==0)return;int minX=_columns,maxX=0,minY=_rows,maxY=0;
            foreach(int c in cells){NativeCost(1,"native/changed-cell");int x=c%_columns,y=c/_columns;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}
            NativeCost(1,"native/changed-bounds");_changedBounds.Add(new Rect(_region.xMin+minX*_dx,_region.yMin+minY*_dy,(maxX-minX+1)*_dx,(maxY-minY+1)*_dy));
        }
        internal IEnumerable<bool> RestoreReport(HiddenObjectContinuityReport report)
        {
            foreach(var step in RefreshPrefix())yield return step;
            Report=report;_changedBounds.Clear();Report.GridVisits=_work;Report.NativePixels=_nativePixels;Report.ProjectedRunPolygons=_projectedPolygons;
        }
        private IEnumerable<bool> RefreshPrefix()
        {
            int stride=_columns+1;NativeCost(_prefix.Length,"native/prefix-clear");Array.Clear(_prefix,0,_prefix.Length);
            for(int y=0;y<_rows;y++)
            {int row=0;for(int x=0;x<_columns;x++){Visit();row+=_counts[y*_columns+x]>0?1:0;_prefix[(y+1)*stride+x+1]=_prefix[y*stride+x+1]+row;}if((y&1)==1)yield return false;}
        }
        internal IEnumerable<bool> Measure(HiddenObjectViewportSpec spec,bool resetBudget=false)
        {
            _plan.Require(!_workspacePending,"NativeWorkspaceNotReady","native/workspace","Incomplete grid cannot be measured or published");
            if(resetBudget){if(_layoutLedger!=null)throw new InvalidOperationException("Generation ledger cannot reset");_work=0;}var watch=Stopwatch.StartNew();int stride=_columns+1,occupied=0;
            NativeCost(_prefix.Length,"native/prefix-clear");Array.Clear(_prefix,0,_prefix.Length);
            for(int y=0;y<_rows;y++)
            {
                int row=0;for(int x=0;x<_columns;x++){Visit();int value=_counts[y*_columns+x]>0?1:0;row+=value;occupied+=value;_prefix[(y+1)*stride+x+1]=_prefix[y*stride+x+1]+row;}
                if((y&1)==1)yield return false;
            }
            _plan.Require(_dx*spec.LogicalPixelsPerWorld<=2.5f+1e-5f&&_dy*spec.LogicalPixelsPerWorld<=2.5f+1e-5f,"ContinuityResolutionBudget","viewport/grid","当前窗口需要更细初态网格；不能复用不足精度的占用");
            float width=Mathf.Min(_region.width,spec.VisibleWorldWidth),height=Mathf.Min(_region.height,spec.VisibleWorldHeight);
            var views=WindowViews(spec.Frame(_region),_plan.LevelId);NativeCost(views.Count*4L,"native/window-resolve");
            var prior=Report;bool reuse=prior!=null&&ReferenceEquals(prior.Viewport,spec)&&prior.Windows.Count==views.Count;
            NativeCost(_columns*2L+1,"native/histogram-init");var windows=new List<HiddenObjectWindowCoverage>();int[] heights=new int[_columns],stack=new int[_columns+1];float maxEmpty=0;Rect worstEmpty=default,worstWindow=default;
            float cross=spec.Mode==HiddenObjectScrollMode.Horizontal?height:spec.Mode==HiddenObjectScrollMode.Vertical?width:Mathf.Min(width,height);
            float q=_plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*cross;
            foreach(var view in views)
            {
                if(reuse&&!_changedBounds.Any(b=>b.Overlaps(view)))
                {
                    var previous=prior.Windows[windows.Count];windows.Add(previous);
                    if(previous.ThickEmptyFraction>maxEmpty){maxEmpty=previous.ThickEmptyFraction;worstEmpty=previous.ThickEmptyRect;worstWindow=view;}
                    yield return false;continue;
                }
                int x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-_region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-_region.xMin)/_dx)-1,0,_columns-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-_region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-_region.yMin)/_dy)-1,0,_rows-1);
                int count=Sum(x0,y0,x1,y1);float coverage=(float)count/((x1-x0+1)*(y1-y0+1));NativeCost(heights.Length,"native/heights-clear");Array.Clear(heights,0,heights.Length);float largest=0;Rect largestRect=default;
                for(int y=y0;y<=y1;y++)
                {
                    for(int x=x0;x<=x1;x++){Visit();heights[x]=_counts[y*_columns+x]==0?heights[x]+1:0;}
                    int top=-1;
                    for(int x=x0;x<=x1+1;x++)
                    {
                        int current=x<=x1?heights[x]:0;
                        while(top>=0&&heights[stack[top]]>current)
                        {
                            Visit();int h=heights[stack[top--]],left=top<0?x0:stack[top]+1;
                            var rectangle=Intersection(new Rect(_region.xMin+left*_dx,_region.yMin+(y-h+1)*_dy,(x-left)*_dx,h*_dy),view);
                            if(rectangle.width+1e-6f<q||rectangle.height+1e-6f<q)continue;
                            float fraction=rectangle.width*rectangle.height/(width*height);if(fraction>largest){largest=fraction;largestRect=rectangle;}
                        }
                        NativeCost(1,"native/histogram-push");stack[++top]=x;
                    }
                    if((y&1)==1)yield return false;
                }
                windows.Add(new HiddenObjectWindowCoverage{View=view,Coverage=coverage,ThickEmptyFraction=largest,ThickEmptyRect=largestRect});
                if(largest>maxEmpty){maxEmpty=largest;worstEmpty=largestRect;worstWindow=view;}
                yield return false;
            }
            NativeCost(windows.Count,"native/window-summary");float global=(float)occupied/_counts.Length,minimum=windows.Min(w=>w.Coverage),mean=windows.Average(w=>w.Coverage),ratio=global>0?minimum/global:0;
            float emptyDeficit=Mathf.Max(0,maxEmpty/Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction])-1),coverageDeficit=Mathf.Max(0,_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio]/Mathf.Max(1e-6f,ratio)-1);
            Report=new HiddenObjectContinuityReport{Viewport=spec,Windows=windows.AsReadOnly(),Columns=_columns,Rows=_rows,QuantizationLogicalPixels=new Vector2(_dx,_dy)*spec.LogicalPixelsPerWorld,GlobalCoverage=global,MinimumWindowCoverage=minimum,MeanWindowCoverage=mean,WindowCoverageRatio=ratio,WindowCoverageCV=Mathf.Sqrt(windows.Sum(w=>(w.Coverage-mean)*(w.Coverage-mean))/windows.Count)/Mathf.Max(1e-6f,mean),MaxThickEmptyRectFraction=maxEmpty,WorstEmptyRect=worstEmpty,WorstWindow=worstWindow,MaximumDeficit=Mathf.Max(emptyDeficit,coverageDeficit),SumDeficit=windows.Sum(window=>Mathf.Max(0,window.ThickEmptyFraction/Mathf.Max(1e-6f,_plan.Settings[HiddenObjectSetting.MaxThickEmptyRectFraction])-1)+Mathf.Max(0,_plan.Settings[HiddenObjectSetting.MinWindowCoverageRatio]/Mathf.Max(1e-6f,window.Coverage/Mathf.Max(1e-6f,global))-1)),GridVisits=Work,NativePixels=_nativePixels,ProjectedRunPolygons=_projectedPolygons,ElapsedMilliseconds=watch.Elapsed.TotalMilliseconds};
            _changedBounds.Clear();
        }
        internal static IReadOnlyList<Rect> WindowViews(HiddenObjectScrollFrame frame,string levelId="?")
        {
            var bounds=frame.CenterBounds;var size=frame.VisibleWorldSize;
            int nx=bounds.width<=1e-4f?1:Mathf.CeilToInt(bounds.width/(size.x*.25f))+1;
            int ny=bounds.height<=1e-4f?1:Mathf.CeilToInt(bounds.height/(size.y*.25f))+1;
            if(nx<=0||ny<=0||(long)nx*ny>512)throw new HiddenObjectDiagnostic("ContinuityWindowBudget",levelId,"continuity/windows","窗口="+nx+"×"+ny+"；上限512，不抽样跳窗");
            var result=new List<Rect>(nx*ny);
            for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
            {
                // Endpoints and <=quarter-view strides include every Cartesian edge/corner.
                float cx=Mathf.Min(bounds.xMax,bounds.xMin+x*size.x*.25f),cy=Mathf.Max(bounds.yMin,bounds.yMax-y*size.y*.25f);
                result.Add(Intersection(frame.View(new Vector2(cx,cy)),frame.Region));
            }
            return result.AsReadOnly();
        }
        internal float SourceCoverageExcluding(int id,Vector2 point,float radius)
        {
            int x0=Mathf.Clamp(Mathf.FloorToInt((point.x-radius-_region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((point.x+radius-_region.xMin)/_dx),0,_columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((point.y-radius-_region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((point.y+radius-_region.yMin)/_dy),0,_rows-1);
            int occupied=Sum(x0,y0,x1,y1);var cells=_instanceCells[id];
            if(cells!=null)foreach(int cell in cells)
            {Visit();int x=cell%_columns,y=cell/_columns;if(x>=x0&&x<=x1&&y>=y0&&y<=y1&&_counts[cell]==1)occupied--;}
            return (float)occupied/((x1-x0+1)*(y1-y0+1));
        }
        internal void ChargeExternalWork(long visits)
        {if(visits<0||visits>_budget-_work)throw new HiddenObjectDiagnostic("ContinuityBudgetExhausted",_plan.LevelId,"continuity/cellBudget","初放粗提示与最终检查共用格预算");_work+=visits;}
        internal void CoarseSampleVisit()=>Visit();
        internal float Vacancy(Vector2 point,float radius)
        {
            int x0=Mathf.Clamp(Mathf.FloorToInt((point.x-radius-_region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((point.x+radius-_region.xMin)/_dx),0,_columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((point.y-radius-_region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((point.y+radius-_region.yMin)/_dy),0,_rows-1);
            return 1-(float)Sum(x0,y0,x1,y1)/((x1-x0+1)*(y1-y0+1));
        }
        internal void Freeze(){_plan.Require(!_workspacePending,"NativeWorkspaceNotReady","native/workspace","Incomplete grid cannot be published");NativeCost(_native.Count+_nativeBySignature.Count+_instanceCells.Length*2L,"native/freeze");_native.Clear();_nativeBySignature.Clear();for(int i=0;i<_instanceCells.Length;i++){_instanceCells[i]=null;_installed[i]=null;}}
        #endregion
    }
}

