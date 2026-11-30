using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HiddenObject.Editor
{
    /// <summary>用冻结变换与真实Sprite网格导出无辅助染色的全图/代表视窗。</summary>
    internal static class HiddenObjectPreviewExport
    {
        #region 外部方法
        internal static void Export(HiddenObjectPlan plan,string directory)
        {
            Directory.CreateDirectory(directory);var full=PixelSize(plan.Region.size,4096);int width=full.x,height=full.y;
            Render(plan,plan.Region,width,height,Path.Combine(directory,"full.png"));
            foreach(var entry in RepresentativeViews(plan))
            {
                var pixels=PixelSize(entry.view.size,1050);Render(plan,entry.view,pixels.x,pixels.y,Path.Combine(directory,entry.name+".png"));
            }
        }
        internal static Vector2Int PixelSize(Vector2 world,int longest)=>new(Mathf.Max(1,Mathf.RoundToInt(longest*world.x/Mathf.Max(world.x,world.y))),Mathf.Max(1,Mathf.RoundToInt(longest*world.y/Mathf.Max(world.x,world.y))));
        internal static IReadOnlyList<(string name,Rect view)> RepresentativeViews(HiddenObjectPlan plan)
        {
            var f=plan.ScrollFrame;var b=f.CenterBounds;var views=new List<(string,Rect)>();
            if(f.Mode==HiddenObjectScrollMode.Both)
            {views.Add(("top-left",f.View(new Vector2(b.xMin,b.yMax))));views.Add(("top-right",f.View(b.max)));views.Add(("bottom-left",f.View(b.min)));views.Add(("bottom-right",f.View(new Vector2(b.xMax,b.yMin))));views.Add(("middle",f.View(f.Region.center)));}
            else
            {var names=f.Mode==HiddenObjectScrollMode.Vertical?new[]{"top","middle","bottom"}:new[]{"left","middle","right"};views.Add((names[0],f.View(f.InitialCenter)));views.Add((names[1],f.View(f.Region.center)));views.Add((names[2],f.View(new Vector2(b.xMax,b.yMin))));}
            if(plan.Continuity!=null&&plan.Continuity.WorstWindow.width>0&&plan.Continuity.WorstWindow.height>0)views.Add(("worst",plan.Continuity.WorstWindow));return views.AsReadOnly();
        }
        internal static void Render(HiddenObjectPlan plan,Rect view,int width,int height,string path,Matrix4x4[] matrices=null,Color[] tints=null,bool[] visible=null)
        {
            var entries=new Dictionary<Sprite,(Mesh mesh,Material material)>();var rt=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var read=new Texture2D(width,height,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;
            try
            {
                rt.Create();var shader=Shader.Find("Hidden/Ember/HiddenObjectSpritePreview");if(shader==null)throw new InvalidOperationException("缺少Sprite预览shader");
                var projection=GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(view.xMin,view.xMax,view.yMin,view.yMax,-1,1),true);
                using var command=new CommandBuffer{name="HiddenObject.FrozenPreviewExport"};command.SetRenderTarget(rt);command.ClearRenderTarget(true,true,new Color(.075f,.12f,.19f,1));
                float factor=Mathf.Min(width/view.width,height/view.height),fitWidth=view.width*factor,fitHeight=view.height*factor;
                command.SetViewport(new Rect((width-fitWidth)*.5f,(height-fitHeight)*.5f,fitWidth,fitHeight));
                foreach(var spawn in plan.Spawns)
                {
                    if(visible!=null&&!visible[spawn.InstanceId])continue;
                    var sprite=plan.Items[spawn.ItemIndex].Sprite;
                    if(!entries.TryGetValue(sprite,out var entry))
                    {
                        var mesh=new Mesh{vertices=Array.ConvertAll(sprite.vertices,p=>(Vector3)p),uv=sprite.uv,triangles=Array.ConvertAll(sprite.triangles,t=>(int)t)};
                        var material=new Material(shader);material.SetTexture("_MainTex",sprite.texture);material.SetTexture("_AlphaTex",sprite.associatedAlphaSplitTexture);material.SetFloat("_UseExternalAlpha",sprite.associatedAlphaSplitTexture!=null?1:0);material.SetMatrix("_PreviewProjection",projection);
                        entries[sprite]=entry=(mesh,material);
                    }
                    var block=new MaterialPropertyBlock();block.SetColor("_Tint",tints==null?Color.white:tints[spawn.InstanceId]);
                    command.DrawMesh(entry.mesh,matrices==null?HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale):matrices[spawn.InstanceId],entry.material,0,1,block);
                }
                Graphics.ExecuteCommandBuffer(command);RenderTexture.active=rt;read.ReadPixels(new Rect(0,0,width,height),0,0);read.Apply();Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,read.EncodeToPNG());
            }
            finally{RenderTexture.active=previous;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(read);foreach(var e in entries.Values){UnityEngine.Object.DestroyImmediate(e.mesh);UnityEngine.Object.DestroyImmediate(e.material);}}
        }
        #endregion
    }
}
