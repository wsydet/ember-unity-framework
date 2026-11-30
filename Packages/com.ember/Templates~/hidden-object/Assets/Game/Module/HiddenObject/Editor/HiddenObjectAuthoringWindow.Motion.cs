using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private HiddenObjectPreviewMotion _motionPreview;private double _motionSample;private bool _motionOverlay=true;
        private bool _motionSubscribed;
        private bool _motionExport;private string _motionDirectory;private int _motionFrame;private float _motionExportElapsed;
        #endregion
        #region 内部方法
        private void StopMotionPreview()
        {EditorApplication.update-=MotionStep;_motionSubscribed=false;_motionPreview?.Dispose();_motionPreview=null;_motionExport=false;}
        private void StartMotionPreview()
        {
            StopMotionPreview();if(_plan==null||_preview==null)return;_plan.ValidateResources();
            if(_representativeView==0)_representativeView=2;
            var views=HiddenObjectPreviewExport.RepresentativeViews(_plan);var center=views[Mathf.Clamp(_representativeView-1,0,views.Count-1)].view.center;
            _motionPreview=new HiddenObjectPreviewMotion(_plan,_preview,center);_motionSample=EditorApplication.timeSinceStartup;Repaint();
        }
        private void WakeMotionPreview()
        {if(_motionSubscribed)return;_motionSample=EditorApplication.timeSinceStartup;_motionSubscribed=true;EditorApplication.update+=MotionStep;}
        private void MotionStep()
        {
            if(_motionPreview==null||_plan==null||!Allowed||_tab!=3){StopMotionPreview();return;}
            try
            {
                RequireEffectDependency();double now=EditorApplication.timeSinceStartup;float dt=(float)(now-_motionSample);_motionSample=now;
                _motionPreview.Step(dt);
                if(_motionExport)
                {
                    _motionExportElapsed+=Mathf.Min(dt,.05f);ExportMotionFrame(now);
                    if(_motionExportElapsed>=2){_motionExport=false;_message="已导出实际Editor帧（含原始时间戳，无补帧） "+_motionDirectory;}
                }
                Repaint();if(!_motionPreview.Busy&&!_motionExport){EditorApplication.update-=MotionStep;_motionSubscribed=false;}
            }
            catch(Exception error){StopMotionPreview();_diagnostic=error.Message;Repaint();}
        }
        private void MotionControls()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button(_motionPreview==null?"启动代表窗动态预演":"重建动态预演"))StartMotionPreview();
                if(_motionPreview!=null)
                {
                    if(GUILayout.Button(_motionPreview.Paused?"继续预演":"暂停预演")){_motionPreview.SetPaused(!_motionPreview.Paused);WakeMotionPreview();}
                    if(GUILayout.Button("关闭动态"))StopMotionPreview();
                    _motionOverlay=GUILayout.Toggle(_motionOverlay,"基准 / 包络 / 当前 / pin");
                }
            }
            if(_motionPreview==null)return;
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(_motionPreview.Selected<0))
                {if(GUILayout.Button("临时表现：Correct")){_motionPreview.Demo(true);WakeMotionPreview();}if(GUILayout.Button("临时表现：Wrong")){_motionPreview.Demo(false);WakeMotionPreview();}}
                if(GUILayout.Button("模拟第二指取消")){_motionPreview.Down(2,Vector2.zero,Vector2.zero,EditorApplication.timeSinceStartup);_motionPreview.Up(2,Vector2.zero,Vector2.zero);WakeMotionPreview();}
                if(GUILayout.Button("导出2秒连续帧"))
                {_motionDirectory="Library/HiddenObjectPreviews/motion-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(_motionDirectory);_motionFrame=0;_motionExportElapsed=0;_motionExport=true;WakeMotionPreview();}
            }
            EditorGUILayout.LabelField(_plan.EffectRecipe.Id+" · camera="+_motionPreview.CenterWorld.ToString("F3")+" · speed="+_motionPreview.Speed.ToString("F3")+" · clock="+_motionPreview.Elapsed.ToString("F3"));
            if(_motionPreview.Selected>=0)
            {var p=_motionPreview.Players[_motionPreview.Selected];EditorGUILayout.LabelField("实例 "+_motionPreview.Selected+" · "+p.Phase+" · "+p.StateElapsed.ToString("F3")+"s · 位移上界观测="+p.MaximumObservedDisplacement.ToString("F4")+" / "+_plan.Spawns[_motionPreview.Selected].MotionPadding.ToString("F4"));}
        }
        private void TraceMotionInput(Event ev,Vector2 logical,Vector2 world)
        {
            if(!_motionExport)return;
            File.AppendAllText(Path.Combine(_motionDirectory,"inputs.jsonl"),JsonUtility.ToJson(new MotionInput{timestamp=EditorApplication.timeSinceStartup,kind=ev.type.ToString(),logical=new[]{logical.x,logical.y},world=new[]{world.x,world.y},camera=new[]{_motionPreview.CenterWorld.x,_motionPreview.CenterWorld.y}})+"\n");
        }
        [Serializable] private sealed class MotionInput {public double timestamp;public string kind;public float[] logical,world;public float[] camera;}
        private void ExportMotionFrame(double timestamp)
        {
            var view=_plan.ScrollFrame.View(_motionPreview.CenterWorld);var pixels=HiddenObjectPreviewExport.PixelSize(view.size,1050);
            string name=(_motionFrame++).ToString("D5");var players=_motionPreview.Players;
            HiddenObjectPreviewExport.Render(_plan,view,pixels.x,pixels.y,Path.Combine(_motionDirectory,name+".png"),players.Select(p=>p.WorldMatrix).ToArray(),players.Select(p=>p.Pose.Tint).ToArray(),players.Select(p=>!p.Hidden).ToArray());
            var rows=players.Select((p,i)=>new MotionFrameItem{id=i,matrix=Enumerable.Range(0,16).Select(v=>p.WorldMatrix[v]).ToArray(),phase=p.Phase.ToString(),alive=p.Alive,pin=new[]{p.Pin.x,p.Pin.y},pinned=p.Pinned}).ToArray();
            File.AppendAllText(Path.Combine(_motionDirectory,"frames.jsonl"),JsonUtility.ToJson(new MotionFrame{frame=_motionFrame-1,timestamp=timestamp,camera=new[]{_motionPreview.CenterWorld.x,_motionPreview.CenterWorld.y},speed=_motionPreview.Speed,elapsed=_motionPreview.Elapsed,items=rows})+"\n");
        }
        [Serializable] private sealed class MotionFrame {public int frame;public double timestamp;public float[] camera;public float speed,elapsed;public MotionFrameItem[] items;}
        [Serializable] private sealed class MotionFrameItem {public int id;public float[] matrix,pin;public string phase;public bool alive,pinned;}
        #endregion
    }
}
