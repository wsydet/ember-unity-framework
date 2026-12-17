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
        private const int MAX_AXIS = 2048, MAX_CELLS = 1048576;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static Exception Error(string code,Sprite s,string reason)=>new HiddenObjectDiagnostic(code,"catalog","sprite/"+s.name,reason);
        private static double SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
        {
            double x=(double)b.x-a.x,y=(double)b.y-a.y;
            double u=(double)p.x-a.x,v=(double)p.y-a.y;
            double length=x*x+y*y;
            double t=length==0?0:Math.Min(1,Math.Max(0,(u*x+v*y)/length));
            u-=t*x;
            v-=t*y;
            return Math.Sqrt(u*u+v*v);
        }
        private static Vector2[] Simplify(List<Vector2> points,double tolerance,ref int work,ref int vertices)
        {
            vertices+=2;
            if(vertices>512)return null;
            var closed=new List<Vector2>(points);closed.Add(points[0]);
            int split=1;float far=0;for(int i=1;i<points.Count;i++){float d=(points[i]-points[0]).sqrMagnitude;if(d>far){far=d;split=i;}}
            var keep=new bool[closed.Count];keep[0]=keep[split]=keep[closed.Count-1]=true;
            var stack=new Stack<(int a,int b)>();stack.Push((0,split));stack.Push((split,closed.Count-1));
            while(stack.Count>0)
            {
                var segment=stack.Pop();int best=-1;double distance=tolerance;
                work-=segment.b-segment.a-1;
                if(work<0)throw new InvalidOperationException("简化比较超过8000000次");
                for(int i=segment.a+1;i<segment.b;i++){double d=SegmentDistance(closed[i],closed[segment.a],closed[segment.b]);if(d>distance){best=i;distance=d;}}
                if(best>=0){
                    if(++vertices>512)return null;
                    keep[best]=true;stack.Push((segment.a,best));stack.Push((best,segment.b));}
            }
            return Enumerable.Range(0,points.Count).Where(i=>keep[i]).Select(i=>points[i]).ToArray();
        }
        private static List<Vector2[]> Trace(bool[] occupied,int width,int height,Vector2 origin,Vector2 step,double tolerance)
            => TraceMeasured(occupied, width, height, origin, step, tolerance, out _);

        internal static List<Vector2[]> TraceMeasured(bool[] occupied, int width, int height, Vector2 origin,
            Vector2 step, double tolerance, out string report)
        {
            var rings = HiddenObjectBoundaryTracer.Trace(occupied, width, height);
            int stride = width + 1, work = 8000000;
            var attempts = new List<string>();
            // 先沿用原起点。仅顶点超限时尝试最右、最高起点，所有候选共用比较预算。
            for (int candidate = 0; candidate < 3; candidate++)
            {
                int vertices = 0;
                var paths = new List<Vector2[]>();
                foreach (var ring in rings)
                {
                    int start = 0;
                    if (candidate != 0)
                    {
                        int Axis(int key) => candidate == 1 ? key % stride : key / stride;
                        for (int i = 1; i < ring.Length; i++)
                        {
                            int d = Axis(ring[i]) - Axis(ring[start]);
                            if (d > 0 || d == 0 && ring[i] < ring[start]) start = i;
                        }
                    }
                    var points = new List<Vector2>(ring.Length);
                    for (int i = 0; i < ring.Length; i++)
                    {
                        int key = ring[(start + i) % ring.Length];
                        points.Add(origin + Vector2.Scale(new Vector2(key % stride - 3, key / stride - 3), step));
                    }
                    var simplified = Simplify(points, tolerance, ref work, ref vertices);
                    if (simplified == null) break;
                    paths.Add(simplified);
                }
                if (paths.Count == rings.Count)
                {
                    report = $"RDP{candidate} 剩余{work}";
                    return paths;
                }
                attempts.Add($"第{paths.Count + 1}环累计≥{vertices} 剩余{work}");
            }
            string prefix = "原始/最右/最高起点 " + string.Join("，", attempts);
            int edges = rings.Sum(r => r.Length);
            int window = 32;
            // 每个起点检查跨度 1..K，另加 2K、4K、8K 和直线段末端（每段仅一次）。
            while (window > 0 && (long)edges * (window * (window - 1) / 2 + 14 * window + 1) > work)
                window--;
            var result = new List<Vector2[]>();
            int total = 0;
            string Status() => $"{prefix}；DAG K={window} 已处理{result.Count}环 {total}顶点 剩余{work}";
            if (window < 2) throw new InvalidOperationException(Status() + "，比较预算不足");
            foreach (var ring in rings)
            {
                var points = new Vector2[ring.Length + 1];
                for (int i = 0; i < ring.Length; i++)
                    points[i] = origin + Vector2.Scale(new Vector2(ring[i] % stride - 3, ring[i] / stride - 3), step);
                points[ring.Length] = points[0];
                var path = ShortestChain(points, ring, window, tolerance, ref work);
                total += path.Length;
                result.Add(path);
                if (total > 512) throw new InvalidOperationException(Status() + "，候选外环顶点超过512");
                if (!(HiddenObjectGeometry.Area(path) > 1e-6f) || !HiddenObjectGeometry.IsSimple(path))
                    throw new InvalidOperationException(Status() + "，候选退化或自交");
                long pairs = 0;
                for (int i = 0; i < result.Count - 1; i++)
                    if (!(HiddenObjectGeometry.Distance(new[] { result[i] }, new[] { path }, ref pairs) > 0))
                        throw new InvalidOperationException(Status() + "，候选跨环接触、交叉或嵌套");
            }
            report = Status();
            return result;
        }

        // 固定首点展开闭环。按前驱升序松弛，等长时保留最早前驱。
        private static Vector2[] ShortestChain(Vector2[] points, int[] ring, int window, double tolerance, ref int work)
        {
            int n = ring.Length;
            var cost = Enumerable.Repeat(int.MaxValue, n + 1).ToArray();
            var previous = new int[n + 1];
            cost[0] = 0;
            int remaining = work;
            for (int i = 0; i < n; i++)
            {
                void TryChord(int end)
                {
                    if (end > n || cost[i] + 1 >= cost[end]) return;
                    for (int j = i + 1; j < end; j++)
                    {
                        if (remaining == 0) throw new InvalidOperationException("DAG 简化比较超过8000000次");
                        remaining--;
                        if (SegmentDistance(points[j], points[i], points[end]) > tolerance) return;
                    }
                    cost[end] = cost[i] + 1;
                    previous[end] = i;
                }
                for (int d = 1; d <= window; d++) TryChord(i + d);
                for (int d = 2 * window; d <= 8 * window; d *= 2) TryChord(i + d);
                int direction = ring[(i + 1) % n] - ring[i];
                if (i > 0 && ring[i] - ring[i - 1] == direction) continue;
                int last = i + 1;
                while (last < n && ring[(last + 1) % n] - ring[last] == direction) last++;
                TryChord(last);
            }
            work = remaining;
            var path = new Vector2[cost[n]];
            for (int end = n; end > 0; end = previous[end]) path[cost[end] - 1] = points[previous[end]];
            return path;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static string Signature(Sprite sprite)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long local);
            // Unity's dependency hash is project-local. Sign source, importer and imported content.
            string path = FileUtil.GetPhysicalPath(AssetDatabase.GetAssetPath(sprite));
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var source = System.IO.File.OpenRead(path);
            string meta = System.IO.File.ReadAllText(path + ".meta").Replace("\r\n", "\n");
            var texture = sprite.texture;
            var b = new StringBuilder(guid).Append('|').Append(local.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append('|').Append(Convert.ToBase64String(sha.ComputeHash(source)))
                .Append('|').Append(Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(meta))))
                .Append('|').Append(texture.imageContentsHash).Append('|').Append(texture.format)
                .Append('|').Append(texture.width).Append('|').Append(texture.height).Append('|').Append(texture.mipmapCount)
                .Append('|').Append(texture.wrapModeU).Append('|').Append(texture.wrapModeV).Append('|');
            void F(float v)=>b.Append(v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            F(sprite.pixelsPerUnit);F(sprite.pivot.x);F(sprite.pivot.y);F(sprite.rect.x);F(sprite.rect.y);F(sprite.rect.width);F(sprite.rect.height);
            foreach(var v in sprite.vertices){F(v.x);F(v.y);}foreach(var v in sprite.uv){F(v.x);F(v.y);}foreach(var t in sprite.triangles)b.Append(t).Append(',');
            b.Append(sprite.texture.filterMode).Append('|').Append("bake3");return CryptographyUtils.GetMD5(b.ToString());
        }
        /// <summary>在编辑器主线程为可写物品草稿认证摆放包络与点击几何。不会保存资产或修改导入设置。</summary>
        /// <param name="item">已指定导入 Sprite、尺寸和缩放范围的物品。资源、尺寸或最大缩放变化后须重新烘焙。</param>
        /// <param name="logicalPixelsPerWorld">每世界单位的逻辑像素数，非正值使用 PLAYFIELD_LOGICAL_HEIGHT / 5.5，与 Sprite PPU 无关。</param>
        /// <remarks>完整认证后一次提交，失败抛出异常且保持调用前数据。</remarks>
        public static void Bake(HiddenObjectItem item,float logicalPixelsPerWorld=0)
        {
            if(item==null)throw new ArgumentNullException(nameof(item));
            var sprite=item.Sprite;if(sprite==null)throw new ArgumentException("Sprite缺失");var texture=sprite.texture;
            if(!float.IsFinite(item.Size)||item.Size<=0||!float.IsFinite(item.ScaleRange.x)||!float.IsFinite(item.ScaleRange.y)||item.ScaleRange.x<=0||item.ScaleRange.y<item.ScaleRange.x)throw Error("TransformRangeInvalid",sprite,"请设置有限正尺寸与合法缩放范围");
            if(texture.mipmapCount>1||texture.filterMode==FilterMode.Trilinear)throw Error("GeometryUnsupportedImport",sprite,"请使用无mipmap的Point/Bilinear普通alpha Sprite");
            var settings=item.AssistSettings;
            var signature=Signature(sprite);
            if(!settings.Empty&&(item.ResourceSignature!=signature||
                item.AssistData.sprite!=null&&item.AssistData.sprite!=sprite))
                throw Error("AssistSourceChanged",sprite,"资源已变化，请清除辅助并确认原生坐标后重新配置");
            var draft=item.CreateBakeDraft();
            var bounds=sprite.bounds;int w=Mathf.CeilToInt(bounds.size.x*sprite.pixelsPerUnit),h=Mathf.CeilToInt(bounds.size.y*sprite.pixelsPerUnit);
            if(w<1||h<1||w>2048||h>2048)throw Error("HitShapeSamplingUnsupported",sprite,"原生采样大小须1–2048");
            var step=new Vector2(bounds.size.x/w,bounds.size.y/h);var origin=(Vector2)bounds.min;
            float maxScale=item.Size*item.ScaleRange.y;
            float ppw=logicalPixelsPerWorld>0?logicalPixelsPerWorld:HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT/5.5f;
            double density=(double)item.Size*item.ScaleRange.y*ppw;
            int gw=w+6,gh=h+6;
            Exception Reject(string reason,string code="GeometryComplexityExceeded")
                => Error(code,sprite,$"原生 {w}×{h}，含边 {gw}×{gh}，限制每轴 {MAX_AXIS}、总格 {MAX_CELLS}：{reason}");
            if(gw>MAX_AXIS||gh>MAX_AXIS||(long)gw*gh>MAX_CELLS)
                throw Reject($"需要 {(long)gw*gh} 格");
            if(!float.IsFinite(ppw)||!float.IsFinite(maxScale)||maxScale<=0)
                throw Reject("缩放或逻辑像素比无效","TransformRangeInvalid");

            // Align grid lines with native samples. Two full cells on either side leave
            // one cell of clearance beyond the bilinear support. No half-open range clips.
            double nativePad=Math.Max(step.x,step.y);
            double tolerance=.8*Math.Min(step.x,step.y);
            double extent=Math.Max(Math.Abs(origin.x),Math.Abs(origin.y))+Math.Max(gw,gh)*nativePad;
            double rounding=extent*1e-6;
            if(!(2*Math.Min(step.x,step.y)-nativePad>tolerance+rounding))
                throw Reject("格距精度不足以保证完整支持集","GeometryCoverageFailed");
            double bound=(2*Math.Sqrt((double)step.x*step.x+(double)step.y*step.y)+tolerance+2*rounding)*density;
            float error=(float)(bound*1.000001);
            if(!(error>0&&error<=2))
                throw Reject($"保守外扩 {error} 超过2逻辑px或不可表示","GeometryErrorExceeded");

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
            int stride=gw+1;
            var delta=new int[stride*(gh+1)];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(alpha[y*w+x]>0)
            {
                int first=(y+1)*stride+x+1,last=first+5*stride;
                delta[first]++;
                delta[first+5]--;
                delta[last]--;
                delta[last+5]++;
            }
            var occupied=new bool[gw*gh];
            for(int y=0;y<gh;y++)
            {
                int row=0;
                for(int x=0;x<gw;x++)
                {
                    int index=y*stride+x;
                    row+=delta[index];
                    delta[index]=row+(y==0?0:delta[index-stride]);
                    occupied[y*gw+x]=delta[index]>0;
                }
            }
            // Every replaced chain lies in its chord's convex tolerance capsule.
            // Moving it onto that chord cannot cross support, so winding is preserved.
            List<Vector2[]> paths;
            try { paths=Trace(occupied,gw,gh,origin,step,tolerance); }
            catch(InvalidOperationException e) { throw Reject(e.Message); }
            if(paths.Count==0||paths.Any(p=>!(HiddenObjectGeometry.Area(p)>1e-6f)||!HiddenObjectGeometry.IsSimple(p)))
                throw Reject("外环退化或自交");
            float area=paths.Sum(p=>Mathf.Abs(HiddenObjectGeometry.Area(p))),visible=alpha.Count(a=>a>0)*step.x*step.y;
            draft.SetGeometry(paths.Select(p=>new HiddenObjectContour(p)).ToArray(),hit,signature,error,Mathf.Max(0,area-visible),logicalPixelsPerWorld);
            HiddenObjectAssistBaker.Build(draft,settings);
            item.CommitBake(draft);
        }
        #endregion
    }
}
