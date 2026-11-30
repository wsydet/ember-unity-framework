using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>轮廓边的静态BVH。实例只移动查询原点，候选试放不重建几何或分配数组。</summary>
    internal sealed partial class HiddenObjectShape
    {
        private readonly struct Edge
        {
            internal readonly Vector2 A,B;
            internal readonly Rect Box;
            internal Edge(Vector2 a,Vector2 b){A=a;B=b;Box=Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));}
        }
        internal sealed class Node
        {
            internal Rect Box;
            internal Node Left,Right;
            internal int Start,Count;
        }
        private readonly Edge[] _edges;
        private readonly Vector2[][] _paths;
        private Vector2[] _hull;
        private Node _root;
        private Dictionary<HiddenObjectShape,PairProjection> _separations;
        private sealed class PairProjection
        {
            private readonly Vector2[] _axes;
            private readonly float[] _positive,_negative;
            internal PairProjection(Vector2[] a,Vector2[] b)
            {
                var axes=new List<Vector2>();
                for(int shape=0;shape<2;shape++)
                {
                    var hull=shape==0?a:b;
                    for(int i=0;i<hull.Length;i++)
                    {
                        var edge=hull[(i+1)%hull.Length]-hull[i];if(edge.sqrMagnitude<1e-10f)continue;var axis=new Vector2(-edge.y,edge.x).normalized;bool duplicate=false;
                        foreach(var prior in axes)if(Mathf.Abs(Vector2.Dot(axis,prior))>.999999f){duplicate=true;break;}if(!duplicate)axes.Add(axis);
                    }
                }
                _axes=axes.ToArray();_positive=new float[_axes.Length];_negative=new float[_axes.Length];
                for(int i=0;i<_axes.Length;i++){Project(a,Vector2.zero,_axes[i],out float a0,out float a1);Project(b,Vector2.zero,_axes[i],out float b0,out float b1);_positive[i]=b1-a0;_negative[i]=a1-b0;}
            }
            internal Vector2 Evaluate(Vector2 position,Vector2 otherPosition,float spacing)
            {
                float best=float.MaxValue;Vector2 result=Vector2.zero,offset=position-otherPosition;
                for(int i=0;i<_axes.Length;i++)
                {
                    float value=Vector2.Dot(offset,_axes[i]),positive=_positive[i]-value+spacing,negative=_negative[i]+value+spacing;
                    if(positive<=0||negative<=0)return Vector2.zero;
                    if(positive<best){best=positive;result=_axes[i]*(positive+.001f);}if(negative<best){best=negative;result=-_axes[i]*(negative+.001f);}
                }
                return result;
            }
        }
        internal HiddenObjectShape(Vector2[][] paths)
        {
            _paths=paths;int count=0;foreach(var path in paths)count+=path.Length;_edges=new Edge[count];int next=0;foreach(var path in paths)for(int i=0;i<path.Length;i++)_edges[next++]=new Edge(path[i],path[(i+1)%path.Length]);_root=Build(0,_edges.Length);
        }
        private static Vector2[] Hull(Vector2[][] paths)
        {
            var points=new List<Vector2>();foreach(var path in paths)points.AddRange(path);points.Sort((a,b)=>a.x==b.x?a.y.CompareTo(b.y):a.x.CompareTo(b.x));
            var hull=new List<Vector2>();foreach(var p in points){while(hull.Count>=2&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}int lower=hull.Count;
            for(int i=points.Count-2;i>=0;i--){var p=points[i];while(hull.Count>lower&&Cross(hull[hull.Count-2],hull[hull.Count-1],p)<=0)hull.RemoveAt(hull.Count-1);hull.Add(p);}if(hull.Count>1)hull.RemoveAt(hull.Count-1);return hull.ToArray();
        }
        private static void Project(Vector2[] hull,Vector2 position,Vector2 axis,out float min,out float max)
        {min=float.MaxValue;max=float.MinValue;foreach(var p in hull){float v=Vector2.Dot(p+position,axis);min=Mathf.Min(min,v);max=Mathf.Max(max,v);}}
        internal Vector2 Separation(HiddenObjectShape other,Vector2 position,Vector2 otherPosition,float spacing)
        {
            if(_separations!=null&&_separations.TryGetValue(other,out var existing))return existing.Evaluate(position,otherPosition,spacing);
            if(other._separations!=null&&other._separations.TryGetValue(this,out var reverse))return -reverse.Evaluate(otherPosition,position,spacing);
            _separations??=new Dictionary<HiddenObjectShape,PairProjection>();var projection=new PairProjection(_hull??=Hull(_paths),other._hull??=Hull(other._paths));_separations.Add(other,projection);return projection.Evaluate(position,otherPosition,spacing);
        }
        private Node Build(int start,int count)
        {
            var box=_edges[start].Box;float x0=box.xMin,x1=box.xMax,y0=box.yMin,y1=box.yMax;
            for(int i=start+1;i<start+count;i++){var b=_edges[i].Box;x0=Mathf.Min(x0,b.xMin);x1=Mathf.Max(x1,b.xMax);y0=Mathf.Min(y0,b.yMin);y1=Mathf.Max(y1,b.yMax);}
            var n=new Node{Box=Rect.MinMaxRect(x0,y0,x1,y1),Start=start,Count=count};if(count<=4)return n;
            bool x=x1-x0>y1-y0;Array.Sort(_edges,start,count,Comparer<Edge>.Create((a,b)=>(x?a.Box.center.x:a.Box.center.y).CompareTo(x?b.Box.center.x:b.Box.center.y)));
            int half=count/2;n.Left=Build(start,half);n.Right=Build(start+half,count-half);return n;
        }
        private static float PointSegment(Vector2 p,Vector2 a,Vector2 b)
        {var d=b-a;return (p-(a+d*Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(d.sqrMagnitude,1e-12f)))).sqrMagnitude;}
        private static float Cross(Vector2 a,Vector2 b,Vector2 p)=>(b.x-a.x)*(p.y-a.y)-(b.y-a.y)*(p.x-a.x);
        private static float EdgeDistance(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            if(Cross(a,b,c)*Cross(a,b,d)<0&&Cross(c,d,a)*Cross(c,d,b)<0)return 0;
            return Mathf.Min(Mathf.Min(PointSegment(a,c,d),PointSegment(b,c,d)),Mathf.Min(PointSegment(c,a,b),PointSegment(d,a,b)));
        }
        private static float BoxDistance(Rect a,Rect b)
        {float x=Mathf.Max(0,Mathf.Max(a.xMin-b.xMax,b.xMin-a.xMax)),y=Mathf.Max(0,Mathf.Max(a.yMin-b.yMax,b.yMin-a.yMax));return x*x+y*y;}
        private float Query(Node node,Vector2 a,Vector2 b,Rect box,float limit,ref long pairs,long budget)
        {
            if(BoxDistance(node.Box,box)>limit)return limit;
            if(node.Left!=null){limit=Query(node.Left,a,b,box,limit,ref pairs,budget);if(limit<0)return -1;return Query(node.Right,a,b,box,limit,ref pairs,budget);}
            for(int i=node.Start;i<node.Start+node.Count;i++)
            {
                var e=_edges[i];if(BoxDistance(e.Box,box)>limit)continue;
                if(++pairs>budget)return -1;limit=Mathf.Min(limit,EdgeDistance(a,b,e.A,e.B));if(limit==0)return 0;
            }
            return limit;
        }
        internal float Distance(HiddenObjectShape other,Vector2 position,Vector2 otherPosition,float cutoff,ref long pairs,long budget)
        {
            Vector2 offset=position-otherPosition;
            foreach(var a in _paths)foreach(var b in other._paths)
                if(HiddenObjectGeometry.Contains(b,a[0]+offset)||HiddenObjectGeometry.Contains(a,b[0]-offset))return 0;
            float min=cutoff*cutoff;
            foreach(var edge in _edges)
            {
                var a=edge.A+offset;var b=edge.B+offset;var box=edge.Box;box.position+=offset;min=other.Query(other._root,a,b,box,min,ref pairs,budget);
                if(min<=0)return min;
            }
            return Mathf.Sqrt(min);
        }
    }
}
