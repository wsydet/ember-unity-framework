using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectShape
    {
        internal bool HullCreated=>_hull!=null;
        internal int EdgeCount=>_edges.Length;
        private HiddenObjectShape(Vector2[][] paths,int count){_paths=paths;_edges=new Edge[count];}
        internal sealed class BuildFrame
        {
            internal int start,count,index;internal Node parent;internal bool right;
            internal float x0,x1,y0,y1;
        }
        internal sealed class BuildWorkspace
        {
            internal readonly BuildFrame[] _frames;private bool _busy;
            internal BuildWorkspace(Action<long> visit){visit?.Invoke(8192);_frames=new BuildFrame[64];for(int i=0;i<64;i++)_frames[i]=new BuildFrame();}
            internal void Enter(Action<long> visit){if(_busy)throw new InvalidOperationException("Shape build workspace reentry");visit?.Invoke(128);_busy=true;}
            internal void Exit(){for(int i=0;i<64;i++)_frames[i].parent=null;_busy=false;}
        }
        internal static long BuildSourceUpper(int vertices)
        {
            long cost=1024+vertices*10L;
            var pending=new Stack<int>();pending.Push(vertices);
            while(pending.Count>0){int n=pending.Pop();cost+=n+1;if(n<=4)continue;int log=0;for(int k=n;k>1;k=(k+1)/2)log++;cost+=4L*n*log+n;pending.Push(n-n/2);pending.Push(n/2);}
            return cost;
        }
        // The key is the complete input of BuildSourceUpper, never a shape identity.
        internal sealed class BuildSourceUpperCache : IDisposable
        {
            internal const int MaximumVertices=512;
            internal const long CapacityBytesUpper=128+(MaximumVertices+1)*8L;
            private long[] _values;private readonly Action<long> _visit;
            internal int Hits {get;private set;} internal int Misses {get;private set;}
            internal BuildSourceUpperCache(Action<long> visit)
            {_visit=visit;visit(128+(MaximumVertices+1)*2L);_values=new long[MaximumVertices+1];}
            internal long Get(int vertices)
            {
                if(_values==null)throw new ObjectDisposedException(nameof(BuildSourceUpperCache));
                if(vertices<1||vertices>MaximumVertices)throw new ArgumentOutOfRangeException(nameof(vertices));
                _visit(4);long value=_values[vertices];if(value!=0){Hits++;return value;}
                // Stack capacity <=64; <=2v-1 nodes, each <=9 log steps. Allocation,
                // zero/growth-copy, traversal and store are paid before the original call.
                _visit(128+64*4L+(2L*vertices-1)*32L);
                value=BuildSourceUpper(vertices);_values[vertices]=value;Misses++;return value;
            }
            public void Dispose(){_values=null;}
        }
        internal static IEnumerable<bool> CertifyDistanceSource(HiddenObjectShape a,HiddenObjectShape b,Vector2 position,Vector2 otherPosition,float cutoff,DistanceCursor workspace,Action<long> visit,Action<long> complete)
        {
            var stack=workspace.CertificateStack(visit);try{long upper=256+(long)a._paths.Length*b._edges.Length+(long)b._paths.Length*a._edges.Length;var offset=position-otherPosition;int work=0;
            foreach(var edge in a._edges)
            {
                var box=edge.Box;box.position+=offset;int top=1;stack[0]=b._root;
                while(top>0)
                {
                    visit(1);upper++;var node=stack[--top];stack[top]=null;
                    if(BoxDistance(node.Box,box)>cutoff*cutoff)continue;
                    if(node.Left!=null){stack[top++]=node.Right;stack[top++]=node.Left;}
                    else{upper+=node.Count;visit(node.Count);}
                    if((++work&31)==0)yield return false;
                }
                if((++work&31)==0)yield return false;
            }
            complete(upper);}finally{workspace.Dispose();}
        }
        internal static IEnumerable<bool> CreateSteps(HiddenObjectItem item,float rotation,float scale,BuildWorkspace workspace,Action<long> visit,Action<HiddenObjectShape,Rect> complete)
        {
            int count=0;foreach(var contour in item.Contours)count+=contour.Points.Count;
            visit?.Invoke(512+item.Contours.Count+count*4L);
            workspace.Enter(visit);
            try
            {
                var paths=new Vector2[item.Contours.Count][];var low=new Vector2(float.MaxValue,float.MaxValue);var high=new Vector2(float.MinValue,float.MinValue);int work=0;
                for(int c=0;c<paths.Length;c++)
                {
                    var source=item.Contours[c].Points;paths[c]=new Vector2[source.Count];
                    for(int i=0;i<source.Count;i++){visit?.Invoke(2);var p=HiddenObjectGeometry.Transform(source[i],Vector2.zero,rotation,scale);paths[c][i]=p;low=Vector2.Min(low,p);high=Vector2.Max(high,p);if((++work&31)==0)yield return false;}
                }
                var shape=new HiddenObjectShape(paths,count);int edge=0;
                foreach(var path in paths)for(int i=0;i<path.Length;i++){visit?.Invoke(1);shape._edges[edge++]=new Edge(path[i],path[(i+1)%path.Length]);if((++work&31)==0)yield return false;}
                int top=1;var first=workspace._frames[0];first.start=0;first.count=count;first.index=-1;first.parent=null;
                while(top>0)
                {
                    var f=workspace._frames[top-1];
                    if(f.index<0){var b=shape._edges[f.start].Box;f.x0=b.xMin;f.x1=b.xMax;f.y0=b.yMin;f.y1=b.yMax;f.index=1;visit?.Invoke(1);}
                    while(f.index<f.count)
                    {
                        visit?.Invoke(1);var b=shape._edges[f.start+f.index++].Box;f.x0=Mathf.Min(f.x0,b.xMin);f.x1=Mathf.Max(f.x1,b.xMax);f.y0=Mathf.Min(f.y0,b.yMin);f.y1=Mathf.Max(f.y1,b.yMax);if((++work&31)==0)yield return false;
                    }
                    visit?.Invoke(1);var node=new Node{Box=Rect.MinMaxRect(f.x0,f.y0,f.x1,f.y1),Start=f.start,Count=f.count};
                    if(f.parent==null)shape._root=node;else if(f.right)f.parent.Right=node;else f.parent.Left=node;
                    int start=f.start,n=f.count;bool x=f.x1-f.x0>f.y1-f.y0;top--;
                    if(n>4)
                    {
                        int log=0;for(int k=n;k>1;k=(k+1)/2)log++;visit?.Invoke(4L*n*log+n);
                        yield return false;
                        Array.Sort(shape._edges,start,n,Comparer<Edge>.Create((a,b)=>(x?a.Box.center.x:a.Box.center.y).CompareTo(x?b.Box.center.x:b.Box.center.y)));
                        int half=n/2;if(top+2>workspace._frames.Length)throw new InvalidOperationException("Shape build stack capacity");
                        var right=workspace._frames[top++];right.start=start+half;right.count=n-half;right.index=-1;right.parent=node;right.right=true;
                        var left=workspace._frames[top++];left.start=start;left.count=half;left.index=-1;left.parent=node;left.right=false;
                    }
                    if((++work&31)==0)yield return false;
                }
                complete(shape,Rect.MinMaxRect(low.x,low.y,high.x,high.y));
            }
            finally{workspace.Exit();}
        }
        // One job-owned cursor; no query results or shapes retain the mutable stack.
        internal sealed class DistanceCursor : IDisposable
        {
            private readonly Node[] _stack;private HiddenObjectShape _a,_b;private Action<long> _visit,_pairsChanged;
            private Vector2 _offset;private int _ca,_cb,_direction,_pointEdge,_sourceEdge,_top,_leafEdge;private bool _inside,_active;private Node _leaf;
            private float _min,_result;private long _pairs,_budget;
            internal DistanceCursor(Action<long> visit){visit?.Invoke(1024);_stack=new Node[64];}
            internal Node[] CertificateStack(Action<long> visit){if(_active)throw new InvalidOperationException("Distance certificate reentry");visit(128);_active=true;return _stack;}
            internal float Result=>!_active?_result:throw new InvalidOperationException("Distance still active");
            internal long Pairs=>_pairs;
            internal DistanceCursor Begin(HiddenObjectShape a,HiddenObjectShape b,Vector2 position,Vector2 otherPosition,float cutoff,long pairs,long budget,Action<long> visit,Action<long> pairsChanged)
            {
                if(_active)throw new InvalidOperationException("Distance workspace reentry");visit?.Invoke(128);
                _a=a;_b=b;_offset=position-otherPosition;_min=cutoff*cutoff;_pairs=pairs;_budget=budget;_visit=visit;_pairsChanged=pairsChanged;
                _ca=_cb=_direction=_pointEdge=_sourceEdge=_top=_leafEdge=0;_inside=false;_leaf=null;_result=float.NaN;_active=true;return this;
            }
            private bool Finish(float value){_result=value;Dispose();return true;}
            internal bool Advance(int operations=32)
            {
                if(!_active)return true;
                for(int work=0;work<Math.Max(1,operations);work++)
                {
                    if(_ca<_a._paths.Length)
                    {
                        var a=_a._paths[_ca];var b=_b._paths[_cb];var polygon=_direction==0?b:a;var point=_direction==0?a[0]+_offset:b[0]-_offset;
                        int i=_pointEdge,j=i==0?polygon.Length-1:i-1;_visit?.Invoke(1);var p=polygon[j];var q=polygon[i];
                        if(PointSegment(point,p,q)<=HiddenObjectGeometry.EPSILON*HiddenObjectGeometry.EPSILON)return Finish(0);
                        if((p.y>point.y)!=(q.y>point.y)&&point.x<(q.x-p.x)*(point.y-p.y)/(q.y-p.y)+p.x)_inside=!_inside;
                        if(++_pointEdge==polygon.Length)
                        {
                            if(_inside)return Finish(0);_pointEdge=0;_inside=false;
                            if(_direction==0)_direction=1;else{_direction=0;if(++_cb==_b._paths.Length){_cb=0;_ca++;}}
                        }
                        continue;
                    }
                    if(_sourceEdge==_a._edges.Length)return Finish(Mathf.Sqrt(_min));
                    var source=_a._edges[_sourceEdge];var av=source.A+_offset;var bv=source.B+_offset;var box=source.Box;box.position+=_offset;
                    if(_leaf!=null)
                    {
                        if(_leafEdge>=_leaf.Start+_leaf.Count){_leaf=null;continue;}
                        _visit?.Invoke(1);var e=_b._edges[_leafEdge++];if(BoxDistance(e.Box,box)>_min)continue;
                        _pairsChanged?.Invoke(++_pairs);if(_pairs>_budget)return Finish(-1);
                        _min=Mathf.Min(_min,EdgeDistance(av,bv,e.A,e.B));if(_min==0)_leaf=null;
                        continue;
                    }
                    if(_top==0)
                    {
                        // After a complete root traversal, Distance's source-edge early-out applies.
                        if(_direction==2){if(_min<=0)return Finish(_min);_sourceEdge++;_direction=0;continue;}
                        _stack[_top++]=_b._root;_direction=2;
                    }
                    _visit?.Invoke(1);var node=_stack[--_top];_stack[_top]=null;if(BoxDistance(node.Box,box)>_min)continue;
                    if(node.Left!=null){if(_top+2>_stack.Length)throw new InvalidOperationException("Distance stack capacity");_stack[_top++]=node.Right;_stack[_top++]=node.Left;}
                    else{_leaf=node;_leafEdge=node.Start;}
                }
                return false;
            }
            public void Dispose(){Array.Clear(_stack,0,_stack.Length);_a=_b=null;_leaf=null;_visit=_pairsChanged=null;_active=false;_top=0;}
        }
    }
}
