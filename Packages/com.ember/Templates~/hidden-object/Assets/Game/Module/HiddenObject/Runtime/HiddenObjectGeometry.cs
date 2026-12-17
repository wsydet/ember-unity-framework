using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public sealed class HiddenObjectContour
    {
        [SerializeField] private Vector2[] _points = Array.Empty<Vector2>();
        [NonSerialized] private IReadOnlyList<Vector2> _view;
        [NonSerialized] private Vector2[] _viewSource;
        public IReadOnlyList<Vector2> Points => _view != null && ReferenceEquals(_viewSource,_points) ? _view : (_view=Array.AsReadOnly(_viewSource=_points));
        public HiddenObjectContour(Vector2[] points) { _points = (Vector2[])points.Clone(); }
        internal Vector2[] Copy() => (Vector2[])_points.Clone();
    }

    /// <summary>原生分辨率可见采样，与摆放包络独立；洞与岛间空白保持透明。</summary>
    [Serializable]
    public sealed class HiddenObjectHitShape
    {
        [SerializeField] private int _width, _height;
        [SerializeField] private Vector2 _origin, _step;
        [SerializeField] private byte[] _alpha = Array.Empty<byte>();
        [SerializeField] private bool _bilinear;
        [SerializeField] private Vector2[] _vertices = Array.Empty<Vector2>();
        [SerializeField] private int[] _triangles = Array.Empty<int>();
        [SerializeField] private Vector2 _core;
        [SerializeField] private float _coreSide;
        internal byte AlphaByte(int i)=>_alpha[i];
        internal bool SameSource(HiddenObjectHitShape other)=>_width==other._width&&_height==other._height&&
            _origin.Equals(other._origin)&&_step.Equals(other._step)&&_bilinear==other._bilinear&&
            _core.Equals(other._core)&&_coreSide==other._coreSide&&_alpha.SequenceEqual(other._alpha)&&
            _vertices.SequenceEqual(other._vertices)&&_triangles.SequenceEqual(other._triangles);
        internal bool NativeVisible(int x,int y)=>_alpha[y*_width+x]>0;
        internal bool Bilinear=>_bilinear;
        internal Vector2[] MeshVertices=>_vertices;
        internal int[] MeshTriangles=>_triangles;
        public int Width => _width;
        public int Height => _height;
        public Vector2 Origin => _origin;
        public Vector2 Step => _step;
        public Vector2 Core => _core;
        public float CoreSide => _coreSide;
        public int ByteCount => _alpha.Length;
        [NonSerialized] private Rect? _visibleBounds;
        public Rect VisibleBounds
        {
            get
            {
                if(_visibleBounds.HasValue)return _visibleBounds.Value;
                int minX=_width,minY=_height,maxX=-1,maxY=-1;
                for(int y=0;y<_height;y++)for(int x=0;x<_width;x++)if(_alpha[y*_width+x]>0){minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);}
                _visibleBounds=maxX<0?default:Rect.MinMaxRect(_origin.x+minX*_step.x,_origin.y+minY*_step.y,_origin.x+(maxX+1)*_step.x,_origin.y+(maxY+1)*_step.y);
                return _visibleBounds.Value;
            }
        }
        internal Rect VisibleBoundsForLayout(HiddenObjectLayoutLedger ledger)
        {if(!_visibleBounds.HasValue)ledger?.Visit((long)_width*_height,"initialize/visible-bounds-pixel");return VisibleBounds;}
        public bool Valid => _width > 0 && _height > 0 && _width <= 2048 && _height <= 2048 && _alpha.Length == _width * _height && _step.x > 0 && _step.y > 0 && _triangles.Length >= 3;
        public HiddenObjectHitShape(int width, int height, Vector2 origin, Vector2 step, byte[] alpha, bool bilinear,
            Vector2[] vertices, int[] triangles, Vector2 core, float coreSide)
        { _width=width; _height=height; _origin=origin; _step=step; _alpha=(byte[])alpha.Clone(); _bilinear=bilinear;
            _vertices=(Vector2[])vertices.Clone(); _triangles=(int[])triangles.Clone(); _core=core; _coreSide=coreSide; }
        internal HiddenObjectHitShape Freeze() => new(_width,_height,_origin,_step,_alpha,_bilinear,_vertices,_triangles,_core,_coreSide);
        private float Alpha(int x,int y) => x<0 || y<0 || x>=_width || y>=_height ? 0 : _alpha[y*_width+x];
        public bool Contains(Vector2 local)=>ContainsCore(local,null,false);
        internal bool ContainsForLayout(Vector2 local,HiddenObjectLayoutLedger ledger,bool soft)=>ContainsCore(local,ledger,soft);
        private float LayoutAlpha(int x,int y,HiddenObjectLayoutLedger ledger,bool soft)
        {ledger?.Visit(1,"coarse/alpha-pixel",soft);return Alpha(x,y);}
        private bool ContainsCore(Vector2 local,HiddenObjectLayoutLedger ledger,bool soft)
        {
            if(!Valid || !float.IsFinite(local.x) || !float.IsFinite(local.y))return false;
            bool mesh=false;
            for(int i=0;i<_triangles.Length;i+=3)
                {ledger?.Visit(1,"coarse/alpha-triangle",soft);if(HiddenObjectGeometry.InTriangle(local,_vertices[_triangles[i]],_vertices[_triangles[i+1]],_vertices[_triangles[i+2]])){mesh=true;break;}}
            if(!mesh)return false;
            float x=(local.x-_origin.x)/_step.x-.5f,y=(local.y-_origin.y)/_step.y-.5f;
            if(!_bilinear)return LayoutAlpha(Mathf.FloorToInt(x+.5f),Mathf.FloorToInt(y+.5f),ledger,soft)>0;
            int ix=Mathf.FloorToInt(x),iy=Mathf.FloorToInt(y);float fx=x-ix,fy=y-iy;
            return Mathf.Lerp(Mathf.Lerp(LayoutAlpha(ix,iy,ledger,soft),LayoutAlpha(ix+1,iy,ledger,soft),fx),Mathf.Lerp(LayoutAlpha(ix,iy+1,ledger,soft),LayoutAlpha(ix+1,iy+1,ledger,soft),fx),fy)>0;
        }
        internal void AppendCanonical(System.Text.StringBuilder b)
        {
            b.Append(_width).Append(',').Append(_height).Append(',').Append(_bilinear).Append('|');
            HiddenObjectGeometry.Append(b,_origin);HiddenObjectGeometry.Append(b,_step);HiddenObjectGeometry.Append(b,_core);HiddenObjectGeometry.Append(b,_coreSide);
            b.Append(Convert.ToBase64String(_alpha));foreach(var p in _vertices)HiddenObjectGeometry.Append(b,p);foreach(int t in _triangles)b.Append(t).Append(',');
        }
    }

    public static class HiddenObjectGeometry
    {
        #region 内部参数
        public const float EPSILON = .00001f;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static float Cross(Vector2 a,Vector2 b,Vector2 c)=>(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);
        private static float PointSegment(Vector2 p,Vector2 a,Vector2 b)
        {var d=b-a;return (p-(a+d*Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(d.sqrMagnitude,1e-12f)))).sqrMagnitude;}
        private static bool Intersects(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
        {
            float ab1=Cross(a,b,c),ab2=Cross(a,b,d),cd1=Cross(c,d,a),cd2=Cross(c,d,b);
            if((ab1>EPSILON&&ab2 < -EPSILON||ab1 < -EPSILON&&ab2>EPSILON)&&(cd1>EPSILON&&cd2 < -EPSILON||cd1 < -EPSILON&&cd2>EPSILON))return true;
            return PointSegment(a,c,d)<=EPSILON*EPSILON||PointSegment(b,c,d)<=EPSILON*EPSILON||PointSegment(c,a,b)<=EPSILON*EPSILON||PointSegment(d,a,b)<=EPSILON*EPSILON;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [NoGC] public static bool InTriangle(Vector2 p,Vector2 a,Vector2 b,Vector2 c)
        {float x=Cross(a,b,p),y=Cross(b,c,p),z=Cross(c,a,p);return !(x < -EPSILON||y < -EPSILON||z < -EPSILON)||!(x>EPSILON||y>EPSILON||z>EPSILON);}
        [NoGC] public static float Area(IReadOnlyList<Vector2> points)
        {float a=0;for(int i=0;i<points.Count;i++){var p=points[i];var q=points[(i+1)%points.Count];a+=p.x*q.y-q.x*p.y;}return a*.5f;}
        [NoGC] public static bool IsSimple(IReadOnlyList<Vector2> points)
        {
            if(points==null||points.Count<3)return false;
            for(int i=0;i<points.Count;i++)
            {
                var a=points[i];var b=points[(i+1)%points.Count];if((b-a).sqrMagnitude<1e-12f)return false;
                for(int j=i+2;j<points.Count;j++){if((j+1)%points.Count==i)continue;if(Intersects(a,b,points[j],points[(j+1)%points.Count]))return false;}
            }
            return true;
        }
        [NoGC] public static bool Contains(IReadOnlyList<Vector2> points,Vector2 p)
        {
            bool inside=false;
            for(int i=0,j=points.Count-1;i<points.Count;j=i++)
            {var a=points[j];var b=points[i];if(PointSegment(p,a,b)<=EPSILON*EPSILON)return true;
                if((a.y>p.y)!=(b.y>p.y)&&p.x<(b.x-a.x)*(p.y-a.y)/(b.y-a.y)+a.x)inside=!inside;}
            return inside;
        }
        [NoGC] public static Vector2 Transform(Vector2 p,Vector2 position,float rotation,float scale)
        {float rad=rotation*Mathf.Deg2Rad,c=Mathf.Cos(rad),s=Mathf.Sin(rad);return position+new Vector2(c*p.x-s*p.y,s*p.x+c*p.y)*scale;}
        [NoGC] public static bool ContainsVisible(HiddenObjectItem item,Vector2 world,Vector2 position,float rotation,float scale)
        {return scale>0&&item.HitShape!=null&&item.HitShape.Contains(Transform(world-position,Vector2.zero,-rotation,1/scale));}
        [HasGC] public static Vector2[][] Transform(HiddenObjectItem item,Vector2 position,float rotation,float scale)
            => item.Contours.Select(c=>c.Points.Select(p=>Transform(p,position,rotation,scale)).ToArray()).ToArray();
        [NoGC] public static Rect Bounds(Vector2[][] contours)
        {var min=new Vector2(float.MaxValue,float.MaxValue);var max=new Vector2(float.MinValue,float.MinValue);foreach(var c in contours)foreach(var p in c){min=Vector2.Min(min,p);max=Vector2.Max(max,p);}return Rect.MinMaxRect(min.x,min.y,max.x,max.y);}
        [NoGC] public static bool BoundsNear(Rect a,Rect b,float spacing) => a.xMin<=b.xMax+spacing&&a.xMax>=b.xMin-spacing&&a.yMin<=b.yMax+spacing&&a.yMax>=b.yMin-spacing;
        /// <summary>矩形内的真实保守轮廓面积；凹形裁剪的桥边按有向面积抵消。</summary>
        internal static float ClippedArea(Vector2[][] contours,Rect rectangle,List<Vector2> first,List<Vector2> second,HiddenObjectLayoutLedger ledger=null)
        {
            float area=0;
            foreach(var contour in contours)
            {
                ledger?.Visit(contour.Length,"final/clip-copy");first.Clear();first.AddRange(contour);var input=first;var output=second;
                for(int side=0;side<4&&input.Count>0;side++)
                {
                    output.Clear();float limit=side==0?rectangle.xMin:side==1?rectangle.xMax:side==2?rectangle.yMin:rectangle.yMax;
                    var prior=input[input.Count-1];float previous=(side<2?prior.x:prior.y)-limit;bool wasInside=side%2==0?previous>=0:previous<=0;
                    foreach(var point in input)
                    {
                        ledger?.Visit(1,"final/clip-vertex");
                        float value=(side<2?point.x:point.y)-limit;bool inside=side%2==0?value>=0:value<=0;
                        if(inside!=wasInside)output.Add(Vector2.LerpUnclamped(prior,point,previous/(previous-value)));
                        if(inside)output.Add(point);prior=point;previous=value;wasInside=inside;
                    }
                    (input,output)=(output,input);
                }
                if(input.Count>=3){ledger?.Visit(input.Count,"final/clip-area");area+=Mathf.Abs(Area(input));}
            }
            return area;
        }
        [NoGC] public static float Distance(Vector2[][] a,Vector2[][] b,ref long edgePairs,long budget=20000000)
        {
            float min=float.MaxValue;
            foreach(var x in a)foreach(var y in b)
            {
                if(Contains(x,y[0])||Contains(y,x[0]))return 0;
                for(int i=0;i<x.Length;i++)for(int j=0;j<y.Length;j++)
                {
                    if(++edgePairs>budget)return -1;
                    var p=x[i];var q=x[(i+1)%x.Length];var r=y[j];var s=y[(j+1)%y.Length];
                    if(Intersects(p,q,r,s))return 0;
                    min=Mathf.Min(min,Mathf.Min(Mathf.Min(PointSegment(p,r,s),PointSegment(q,r,s)),Mathf.Min(PointSegment(r,p,q),PointSegment(s,p,q))));
                }
            }
            return Mathf.Sqrt(min);
        }
        internal static void Append(System.Text.StringBuilder b,float f)=>b.Append(f.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append(',');
        internal static void Append(System.Text.StringBuilder b,Vector2 p){Append(b,p.x);Append(b,p.y);}
        #endregion
    }
}
