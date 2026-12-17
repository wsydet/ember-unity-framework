using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    internal sealed class HiddenObjectAssistBaker
    {
        private readonly HiddenObjectHitShape _hit;
        private readonly int _w,_h,_stride,_border;
        private readonly byte[] _cells;
        private readonly bool[] _extra;
        private readonly Queue<int> _queue=new();
        private readonly Vector2 _pivot;
        private readonly float _radius,_unit;
        private int _clipped;
        private const byte STRONG=1, OUTSIDE=2, FILL=3, PROTECT=4, EDGE=5, INSIDE=6;

        private HiddenObjectAssistBaker(HiddenObjectItem item)
        {
            _hit=item.HitShape;
            _w=_hit.Width;_h=_hit.Height;
            _border=Math.Min(64,(Math.Min(_w,_h)+3)/4);
            _stride=_w+2*_border;
            _cells=new byte[_w*_h];
            _extra=new bool[_stride*(_h+2*_border)];
            _pivot=HiddenObjectMotionEnvelope.Pivot(item);
            _radius=HiddenObjectMotionEnvelope.Radius(item,_pivot,1);
            _unit=Mathf.Min(_hit.Step.x,_hit.Step.y);
        }

        internal static HiddenObjectAssistBaker Build(HiddenObjectItem item,HiddenObjectAssistSettings settings)
        {
            if(settings.Empty){item.SetAssist(default,default);return null;}
            if(!item.VerifyGeometry()||item.Sprite==null||!item.BakeMaxScale.Equals(item.Size*item.ScaleRange.y))
                throw new ArgumentException("GeometryNeedsBake 请先认证原始几何和缩放");
            settings=settings.Copy();
            var baker=new HiddenObjectAssistBaker(item);
            baker.Select(settings);
            baker.Extend(settings);
            var data=baker.Pack();
            data.sprite=item.Sprite;
            baker.FindCore(ref data);
            item.SetAssist(settings,data);
            return baker;
        }

        private int Index(int x,int y)=>(y+_border)*_stride+x+_border;
        private Vector2 Local(float x,float y)=>_hit.Origin+Vector2.Scale(new Vector2(x,y),_hit.Step);
        private bool Source(int x,int y)=>(uint)x<_w&&(uint)y<_h;
        internal bool Protected(int x,int y)=>Source(x,y)&&_protection!=null&&_protection[y*_w+x];
        private bool[] _protection;
        internal bool Clipped(int x,int y)=>_clips.Contains(Index(x,y));
        private readonly HashSet<int> _clips=new();

        // 选孔按八邻域，mesh 内外分区按四邻域。
        private void Flood(int start,byte value,bool diagonal)
        {
            if(_cells[start]!=0)return;
            _cells[start]=value;_queue.Enqueue(start);
            while(_queue.Count>0)
            {
                int i=_queue.Dequeue(),x=i%_w,y=i/_w;
                for(int v=y-1;v<=y+1;v++)for(int u=x-1;u<=x+1;u++)
                {
                    if(!Source(u,v)||!diagonal&&x!=u&&y!=v)continue;
                    int j=v*_w+u;
                    if(_cells[j]!=0)continue;
                    _cells[j]=value;_queue.Enqueue(j);
                }
            }
        }

        private void Select(HiddenObjectAssistSettings s)
        {
            for(int i=0;i<_cells.Length;i++)if(_hit.AlphaByte(i)>=16)_cells[i]=STRONG;
            for(int i=0;i<_cells.Length;i++)
                if(i<_w||i>=_cells.Length-_w||i%_w==0||i%_w==_w-1)Flood(i,OUTSIDE,true);
            void Seeds(Vector2Int[] seeds,byte value)
            {
                foreach(var p in seeds??Array.Empty<Vector2Int>())
                {
                    int i=p.y*_w+p.x;
                    if(!Source(p.x,p.y)||_cells[i]!=0||_hit.AlphaByte(i)!=0)
                        throw new ArgumentException($"AssistSeedInvalid {p} 须为未选择的封闭透明孔");
                    Flood(i,value,true);
                }
            }
            Seeds(s.fill,FILL);Seeds(s.protect,PROTECT);
            _protection=new bool[_cells.Length];
            for(int i=0;i<_cells.Length;i++)
            {
                _protection[i]=_cells[i]==PROTECT;
                if(_cells[i]==FILL)Add(i%_w,i/_w);
            }
        }

        private bool Safe(int x,int y)
        {
            var d=Local(x+.5f,y+.5f)-_pivot;
            return new Vector2(Mathf.Abs(d.x)+_hit.Step.x*.5f,Mathf.Abs(d.y)+_hit.Step.y*.5f).sqrMagnitude<=_radius*_radius;
        }

        private void Add(int x,int y)
        {
            if(Protected(x,y)||Source(x,y)&&_cells[y*_w+x]==STRONG)return;
            int i=Index(x,y);
            if(!Safe(x,y)){if(_clips.Add(i))_clipped++;return;}
            _extra[i]=true;
        }

        private void Extend(HiddenObjectAssistSettings s)
        {
            float cap=Mathf.Min(64,Math.Min(_w,_h)*.25f);
            if(!(s.angle>=0&&s.angle<180&&s.width>=0&&s.width<=cap))
                throw new ArgumentException($"AssistAxisInvalid 角度 [0,180)，宽度 [0,{cap}]");
            if(s.width>0)Sweep(s.angle,s.width);
            bool Legal(Vector2 p)=>p.x>=0&&p.x<_w&&p.y>=0&&p.y<_h;
            foreach(var c in s.capsules??Array.Empty<HiddenObjectCapsule>())
            {
                if(!Legal(c.start)||!Legal(c.end)||!(c.radius>0&&c.radius<=cap))
                    throw new ArgumentException($"AssistCapsuleInvalid 端点须在源图内，半径 (0,{cap}]");
                var lo=Vector2Int.FloorToInt(Vector2.Min(c.start,c.end)-Vector2.one*c.radius);
                var hi=Vector2Int.FloorToInt(Vector2.Max(c.start,c.end)+Vector2.one*c.radius);
                Vector2 ab=Vector2.Scale(c.end-c.start,_hit.Step);
                bool touches=false;
                for(int y=lo.y;y<=hi.y;y++)for(int x=lo.x;x<=hi.x;x++)
                {
                    var ap=Vector2.Scale(new Vector2(x+.5f,y+.5f)-c.start,_hit.Step);
                    float t=ab.sqrMagnitude==0?0:Mathf.Clamp01(Vector2.Dot(ap,ab)/ab.sqrMagnitude);
                    if((ap-ab*t).sqrMagnitude>c.radius*c.radius*_unit*_unit)continue;
                    if(!touches&&Source(x,y)&&_hit.NativeVisible(x,y)&&_hit.Contains(Local(x+.5f,y+.5f)))touches=true;
                    Add(x,y);
                }
                if(!touches)throw new ArgumentException("AssistCapsuleDetached 每段必须接触真实可见格");
            }
        }

        private void Sweep(float angle,float width)
        {
            double a=angle*Math.PI/180,dx=Math.Cos(a),dy=Math.Sin(a);
            double Dot(int x,int y)=>x*_hit.Step.x*dx+y*_hit.Step.y*dy;
            double min=double.MaxValue,max=double.MinValue;
            for(int i=0;i<_cells.Length;i++)if(_cells[i]==STRONG)
            {
                var p=Dot(i%_w,i/_w);
                min=Math.Min(min,p);max=Math.Max(max,p);
            }
            // 格子尺寸相同，投影两端各抵消同一半格支撑量。DDA 同时过角时只取对角格。
            double vx=Math.Abs(dy)*_unit/_hit.Step.x,vy=Math.Abs(dx)*_unit/_hit.Step.y;
            for(int sign=-1;sign<=1;sign+=2)
            {
                int x=0,y=0;
                while(true)
                {
                    double tx=(x+.5)/vx,ty=(y+.5)/vy;
                    if(Math.Min(tx,ty)>width)break;
                    if(tx<=ty+1e-10)x++;
                    if(ty<=tx+1e-10)y++;
                    for(int i=0;i<_cells.Length;i++)if(_cells[i]==STRONG)
                    {
                        int u=i%_w-sign*x,v=i/_w+sign*Math.Sign(dx)*y;
                        double p=Dot(u,v);
                        if(p>=min-1e-9*_unit&&p<=max+1e-9*_unit)Add(u,v);
                    }
                }
            }
        }

        private HiddenObjectAssist Pack()
        {
            int left=int.MaxValue,bottom=int.MaxValue,right=int.MinValue,top=int.MinValue,count=0;
            for(int i=0;i<_extra.Length;i++)if(_extra[i])
            {
                int x=i%_stride-_border,y=i/_stride-_border;
                left=Math.Min(left,x);bottom=Math.Min(bottom,y);
                right=Math.Max(right,x);top=Math.Max(top,y);count++;
            }
            if(count==0||count>_cells.Length)throw new ArgumentException($"AssistAreaInvalid 新增 {count} 格，须为 1–{_cells.Length}，裁切 {_clipped}");
            var data=new HiddenObjectAssist{version=HiddenObjectAssist.VERSION,x=left,y=bottom,w=right-left+1,h=top-bottom+1,clipped=_clipped};
            data.bits=new byte[data.Stride*data.h];
            for(int y=0;y<data.h;y++)for(int x=0;x<data.w;x++)if(_extra[Index(x+left,y+bottom)])
                data.bits[y*data.Stride+(x>>3)]|=(byte)(1<<(x&7));
            return data;
        }

        private void MarkMesh()
        {
            Array.Clear(_cells,0,_cells.Length);
            // 仅消去共享且位于边两侧的内部边。其余线段接触的格保守剔除。
            var edges=new Dictionary<(int,int),int>();
            var vertices=_hit.MeshVertices;
            var indices=_hit.MeshTriangles;
            for(int i=0;i<indices.Length;i+=3)for(int j=0;j<3;j++)
            {
                int u=indices[i+j],v=indices[i+(j+1)%3],other=indices[i+(j+2)%3];
                if(u>v)(u,v)=(v,u);
                var a=vertices[v]-vertices[u];var b=vertices[other]-vertices[u];
                int sign=Math.Sign((double)a.x*b.y-(double)a.y*b.x);
                if(sign==0)throw new ArgumentException("AssistMeshInvalid 退化三角形");
                edges.TryGetValue((u,v),out int sum);
                edges[(u,v)]=sum+sign;
            }
            Vector2 Grid(Vector2 p)=>new((p.x-_hit.Origin.x)/_hit.Step.x,(p.y-_hit.Origin.y)/_hit.Step.y);
            foreach(var e in edges)
            {
                if(e.Value==0)continue;
                var a=Grid(vertices[e.Key.Item1]);var b=Grid(vertices[e.Key.Item2]);
                if(a.y>b.y)(a,b)=(b,a);
                const float margin=.001f;
                for(int y=Math.Max(0,Mathf.FloorToInt(a.y-margin));y<_h&&y<=b.y+margin;y++)
                {
                    float X(float v)=>Mathf.Lerp(a.x,b.x,(v-a.y)/(b.y-a.y));
                    float x0=b.y==a.y?a.x:X(y-margin),x1=b.y==a.y?b.x:X(y+1+margin);
                    for(int x=Math.Max(0,Mathf.FloorToInt(Math.Min(x0,x1)-margin));x<_w&&x<=Math.Max(x0,x1)+margin;x++)_cells[y*_w+x]=EDGE;
                }
            }
            for(int i=0;i<_cells.Length;i++)if(_cells[i]==0)
            {
                var p=Local(i%_w+.5f,i/_w+.5f);
                bool inside=false;
                for(int j=0;j<indices.Length&&!inside;j+=3)
                {
                    var a=vertices[indices[j]];var b=vertices[indices[j+1]];var c=vertices[indices[j+2]];
                    double Cross(Vector2 u,Vector2 v)=>(double)(u.x-p.x)*(v.y-p.y)-(double)(u.y-p.y)*(v.x-p.x);
                    double ab=Cross(a,b),bc=Cross(b,c),ca=Cross(c,a);
                    inside=ab>=0&&bc>=0&&ca>=0||ab<=0&&bc<=0&&ca<=0;
                }
                Flood(i,inside?INSIDE:OUTSIDE,false);
            }
        }

        private void FindCore(ref HiddenObjectAssist data)
        {
            MarkMesh();
            var row=new int[_stride+1];
            int best=0;
            for(int y=-_border;y<_h+_border;y++)
            {
                int diagonal=0;
                for(int x=-_border;x<_w+_border;x++)
                {
                    int j=x+_border+1,below=row[j];
                    bool full=_extra[Index(x,y)]||Source(x,y)&&_cells[y*_w+x]==INSIDE&&_hit.NativeVisible(x,y)&&Safe(x,y);
                    row[j]=full?1+Math.Min(diagonal,Math.Min(below,row[j-1])):0;
                    diagonal=below;
                    if(row[j]<=best)continue;
                    best=row[j];
                    data.center=Local(x+1-best*.5f,y+1-best*.5f);
                }
            }
            data.side=Mathf.Max(0,best-.002f)*_unit;
        }
    }
}
