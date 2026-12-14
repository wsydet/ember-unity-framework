using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HiddenObject.Editor
{
    /// <summary>从实际导入网格和UV取得alpha；不修改源导入设置。</summary>
    public static class HiddenObjectOutlineBaker
    {
        #region 内部参数
        private const int MAX_CONSERVATIVE_GRID = 320;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static Exception Error(string code,Sprite s,string reason)=>new HiddenObjectDiagnostic(code,"catalog","sprite/"+s.name,reason);
        private static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
        {var d=b-a;return Vector2.Distance(p,a+d*Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(d.sqrMagnitude,1e-12f)));}
        private static Vector2[] Simplify(List<Vector2> points,float tolerance)
        {
            var closed=new List<Vector2>(points);closed.Add(points[0]);
            int split=1;float far=0;for(int i=1;i<points.Count;i++){float d=(points[i]-points[0]).sqrMagnitude;if(d>far){far=d;split=i;}}
            var keep=new bool[closed.Count];keep[0]=keep[split]=keep[closed.Count-1]=true;
            var stack=new Stack<(int a,int b)>();stack.Push((0,split));stack.Push((split,closed.Count-1));
            while(stack.Count>0)
            {
                var segment=stack.Pop();int best=-1;float distance=tolerance;
                for(int i=segment.a+1;i<segment.b;i++){float d=SegmentDistance(closed[i],closed[segment.a],closed[segment.b]);if(d>distance){best=i;distance=d;}}
                if(best>=0){keep[best]=true;stack.Push((segment.a,best));stack.Push((best,segment.b));}
            }
            return Enumerable.Range(0,points.Count).Where(i=>keep[i]).Select(i=>points[i]).ToArray();
        }
        private static List<Vector2[]> Trace(bool[] occupied,int width,int height,Vector2 origin,Vector2 step)
        {
            var edges=new SortedDictionary<int,List<int>>();
            bool At(int x,int y)=>x>=0&&y>=0&&x<width&&y<height&&occupied[y*width+x];
            int Key(int x,int y)=>y*(width+1)+x;
            void Edge(int ax,int ay,int bx,int by){int k=Key(ax,ay);if(!edges.TryGetValue(k,out var list))edges[k]=list=new List<int>();list.Add(Key(bx,by));}
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(At(x,y))
            {if(!At(x,y-1))Edge(x,y,x+1,y);if(!At(x+1,y))Edge(x+1,y,x+1,y+1);if(!At(x,y+1))Edge(x+1,y+1,x,y+1);if(!At(x-1,y))Edge(x,y+1,x,y);}
            var paths=new List<Vector2[]>();int budget=4*width*height;
            while(edges.Count>0)
            {
                int start=edges.First().Key,current=start;var path=new List<Vector2>();
                do
                {
                    if(--budget<0||!edges.TryGetValue(current,out var next)||next.Count!=1)throw new InvalidOperationException("GeometryComplexityExceeded: 对角接触或不闭合边界");
                    path.Add(origin+Vector2.Scale(new Vector2(current%(width+1),current/(width+1)),step));int following=next[0];edges.Remove(current);current=following;
                }while(current!=start);
                if(HiddenObjectGeometry.Area(path)>0)paths.Add(Simplify(path,Mathf.Min(step.x,step.y)*.8f)); // clockwise holes are conservatively filled
            }
            return paths;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static string Signature(Sprite sprite)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long local);
            var b=new StringBuilder(guid).Append('|').Append(local).Append('|').Append(AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(sprite)));
            void F(float v)=>b.Append(v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            F(sprite.pixelsPerUnit);F(sprite.pivot.x);F(sprite.pivot.y);F(sprite.rect.x);F(sprite.rect.y);F(sprite.rect.width);F(sprite.rect.height);
            foreach(var v in sprite.vertices){F(v.x);F(v.y);}foreach(var v in sprite.uv){F(v.x);F(v.y);}foreach(var t in sprite.triangles)b.Append(t).Append(',');
            b.Append(sprite.texture.filterMode).Append('|').Append("bake2");return CryptographyUtils.GetMD5(b.ToString());
        }
        /// <summary>在编辑器主线程为可写物品草稿认证摆放包络与点击几何。不会保存资产或修改导入设置。</summary>
        /// <param name="item">已指定导入 Sprite、尺寸和缩放范围的物品。资源、尺寸或最大缩放变化后须重新烘焙。</param>
        /// <param name="logicalPixelsPerWorld">每世界单位的逻辑像素数，非正值使用 PLAYFIELD_LOGICAL_HEIGHT / 5.5，与 Sprite PPU 无关。</param>
        /// <remarks>失败抛出异常，旧认证数据可能仍在。丢弃失败草稿，不要仅凭 GeometryCertified 保存。</remarks>
        public static void Bake(HiddenObjectItem item,float logicalPixelsPerWorld=0)
        {
            if(item==null)throw new ArgumentNullException(nameof(item));
            var sprite=item.Sprite;if(sprite==null)throw new ArgumentException("Sprite缺失");var texture=sprite.texture;
            if(!float.IsFinite(item.Size)||item.Size<=0||!float.IsFinite(item.ScaleRange.x)||!float.IsFinite(item.ScaleRange.y)||item.ScaleRange.x<=0||item.ScaleRange.y<item.ScaleRange.x)throw Error("TransformRangeInvalid",sprite,"请设置有限正尺寸与合法缩放范围");
            if(texture.mipmapCount>1||texture.filterMode==FilterMode.Trilinear)throw Error("GeometryUnsupportedImport",sprite,"请使用无mipmap的Point/Bilinear普通alpha Sprite");
            var bounds=sprite.bounds;int w=Mathf.CeilToInt(bounds.size.x*sprite.pixelsPerUnit),h=Mathf.CeilToInt(bounds.size.y*sprite.pixelsPerUnit);
            if(w<1||h<1||w>2048||h>2048)throw Error("HitShapeSamplingUnsupported",sprite,"原生采样大小须1–2048");
            var step=new Vector2(bounds.size.x/w,bounds.size.y/h);var origin=(Vector2)bounds.min;
            var shader=Shader.Find("Hidden/Ember/HiddenObjectSpritePreview");if(shader==null)throw Error("GeometryUnsupportedImport",sprite,"缺少Sprite采样shader");
            var mesh=new Mesh{vertices=Array.ConvertAll(sprite.vertices,p=>(Vector3)p),uv=sprite.uv,triangles=Array.ConvertAll(sprite.triangles,t=>(int)t)};
            var material=new Material(shader);var rt=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var read=new Texture2D(w,h,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;byte[] alpha;
            try
            {
                rt.Create();material.SetTexture("_MainTex",texture);material.SetTexture("_AlphaTex",sprite.associatedAlphaSplitTexture);material.SetFloat("_UseExternalAlpha",sprite.associatedAlphaSplitTexture!=null?1:0);
                material.SetMatrix("_PreviewProjection",GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(bounds.min.x,bounds.max.x,bounds.min.y,bounds.max.y,-1,1),true));
                using(var cmd=new CommandBuffer()){cmd.SetRenderTarget(rt);cmd.ClearRenderTarget(true,true,Color.clear);cmd.DrawMesh(mesh,Matrix4x4.identity,material,0,0);Graphics.ExecuteCommandBuffer(cmd);}
                RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,w,h),0,0);read.Apply();alpha=Array.ConvertAll(read.GetPixels32(),p=>p.a);
            }
            finally{RenderTexture.active=previous;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(read);UnityEngine.Object.DestroyImmediate(mesh);UnityEngine.Object.DestroyImmediate(material);}
            // Native alpha, mesh clipping, and the largest fully opaque square are independent of placement fill.
            var dp=new int[w*h];int best=0,bx=0,by=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(alpha[y*w+x]>0)
            {int n=1;if(x>0&&y>0)n+=Math.Min(dp[y*w+x-1],Math.Min(dp[(y-1)*w+x],dp[(y-1)*w+x-1]));dp[y*w+x]=n;if(n>best){best=n;bx=x;by=y;}}
            if(best==0)throw Error("GeometryEmpty",sprite,"没有可见alpha");
            var core=origin+Vector2.Scale(new Vector2(bx+1-best*.5f,by+1-best*.5f),step);
            var hit=new HiddenObjectHitShape(w,h,origin,step,alpha,texture.filterMode!=FilterMode.Point,sprite.vertices,Array.ConvertAll(sprite.triangles,t=>(int)t),core,best*Mathf.Min(step.x,step.y));
            float maxScale=item.Size*item.ScaleRange.y;
            float ppw=logicalPixelsPerWorld>0?logicalPixelsPerWorld:HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT/5.5f;
            float maxStep=.4f/(ppw*maxScale);
            int gw=Mathf.CeilToInt(bounds.size.x/Mathf.Min(step.x,maxStep)),gh=Mathf.CeilToInt(bounds.size.y/Mathf.Min(step.y,maxStep));
            if(gw+6>MAX_CONSERVATIVE_GRID||gh+6>MAX_CONSERVATIVE_GRID)throw Error("GeometryComplexityExceeded",sprite,"保守网格超过"+MAX_CONSERVATIVE_GRID+"；请调整尺寸或简化资源");
            var gs=new Vector2(bounds.size.x/gw,bounds.size.y/gh);int pad=3;gw+=pad*2;gh+=pad*2;var go=origin-gs*pad;
            var occupied=new bool[gw*gh];float nativePad=Mathf.Max(step.x,step.y); // whole native texel plus one filtering texel
            var support=new List<Rect>();
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(alpha[y*w+x]>0)
            {
                var lo=origin+Vector2.Scale(new Vector2(x,y),step)-Vector2.one*nativePad;
                var hi=origin+Vector2.Scale(new Vector2(x+1,y+1),step)+Vector2.one*nativePad;support.Add(Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y));
                for(int yy=Math.Max(0,Mathf.FloorToInt((lo.y-go.y)/gs.y)-1);yy<Math.Min(gh,Mathf.CeilToInt((hi.y-go.y)/gs.y)+1);yy++)
                    for(int xx=Math.Max(0,Mathf.FloorToInt((lo.x-go.x)/gs.x)-1);xx<Math.Min(gw,Mathf.CeilToInt((hi.x-go.x)/gs.x)+1);xx++)occupied[yy*gw+xx]=true;
            }
            var paths=Trace(occupied,gw,gh,go,gs);
            if(paths.Count==0||paths.Count>16||paths.Sum(p=>p.Length)>512||paths.Any(p=>!HiddenObjectGeometry.IsSimple(p)))throw Error("GeometryComplexityExceeded",sprite,"外环超过16或512顶点");
            // Test every full-support cell corner and center; never accept a smaller physics outline.
            foreach(var cell in support)foreach(var p in new[]{cell.min,cell.max,new Vector2(cell.xMin,cell.yMax),new Vector2(cell.xMax,cell.yMin),cell.center})
                if(!paths.Any(path=>HiddenObjectGeometry.Contains(path,p)))throw Error("GeometryCoverageFailed",sprite,"简化后的轮廓漏出支持集；保留失败，不能用小Collider放行");
            float error=(nativePad+2*gs.magnitude)*maxScale*ppw;
            if(error>2)throw Error("GeometryErrorExceeded",sprite,"最大scale下保守外扩超过2逻辑px："+error);
            float area=paths.Sum(p=>Mathf.Abs(HiddenObjectGeometry.Area(p))),visible=alpha.Count(a=>a>0)*step.x*step.y;
            item.SetGeometry(paths.Select(p=>new HiddenObjectContour(p)).ToArray(),hit,Signature(sprite),error,Mathf.Max(0,area-visible),logicalPixelsPerWorld);
        }
        #endregion
    }
}
