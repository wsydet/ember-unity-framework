using System;
using System.IO;
using Ember.Basic;
using Unity.Profiling;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>Development包的只读实测记录，不推进任务或修改进度。</summary>
    public sealed class HiddenObjectPerformance : MonoBehaviour
    {
        #region 内部参数
        private HiddenObjectSession _session;
        private readonly float[] _frames = new float[8192];
        private int _count;
        private double _started;
        private ProfilerRecorder _main, _gc, _draw;
        private long _maxGc, _maxDraw;
        private double _mainTotal;
        private bool _recording;
        private double _instantiateMilliseconds;
        private double _measuredSeconds;
        [Serializable] private sealed class Record
        {
            public string utc, levelId, completionId, cpu, gpu, os, unity, screen;
            public int ramMB, instances, frameSamples, vSync, targetFrameRate;
            public bool development, mainCounterValid, gcCounterValid, drawCounterValid;
            public double planMs, supplyMs, layoutMs, instantiateMs, measuredSeconds, frameP50Ms, frameP95Ms, frameP99Ms, mainMeanMs;
            public long maxGcBytes, maxDrawCalls;
        }
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void OnEnable()
        {
            if (!UnityEngine.Debug.isDebugBuild && !Application.isEditor) return;
            _started=Time.realtimeSinceStartupAsDouble;_recording=true;
            _main=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread",1);
            _gc=ProfilerRecorder.StartNew(ProfilerCategory.Memory,"GC Allocated In Frame",1);
            _draw=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);
        }
        private void LateUpdate()
        {
            if(!_recording||_session==null||!_session.CanInteract||Time.realtimeSinceStartupAsDouble-_started<2||_count>=_frames.Length)return;
            _frames[_count++]=Time.unscaledDeltaTime*1000;
            _measuredSeconds+=Time.unscaledDeltaTime;
            if(_main.Valid)_mainTotal+=_main.LastValue/1000000.0;
            if(_gc.Valid)_maxGc=Math.Max(_maxGc,_gc.LastValue);
            if(_draw.Valid)_maxDraw=Math.Max(_maxDraw,_draw.LastValue);
        }
        private void OnDisable()
        {
            if(!_recording)return;_recording=false;
            try
            {
                if(_session!=null&&_count>0)
                {
                    Array.Sort(_frames,0,_count);double Percent(float p)=>_frames[Mathf.Clamp(Mathf.CeilToInt(_count*p)-1,0,_count-1)];
                    var record=new Record{utc=DateTime.UtcNow.ToString("o"),levelId=_session.Plan.LevelId,completionId=_session.CompletionId,cpu=SystemInfo.processorType,gpu=SystemInfo.graphicsDeviceName,
                        os=SystemInfo.operatingSystem,unity=Application.unityVersion,screen=Screen.width+"x"+Screen.height,ramMB=SystemInfo.systemMemorySize,instances=_session.Plan.Spawns.Count,
                        development=UnityEngine.Debug.isDebugBuild,vSync=QualitySettings.vSyncCount,targetFrameRate=Application.targetFrameRate,frameSamples=_count,
                        planMs=_session.Plan.GenerationMilliseconds,supplyMs=_session.Plan.SupplyMilliseconds,layoutMs=_session.Plan.LayoutMilliseconds,
                        instantiateMs=_instantiateMilliseconds,measuredSeconds=_measuredSeconds,
                        frameP50Ms=Percent(.5f),frameP95Ms=Percent(.95f),frameP99Ms=Percent(.99f),mainCounterValid=_main.Valid,gcCounterValid=_gc.Valid,drawCounterValid=_draw.Valid,
                        mainMeanMs=_main.Valid?_mainTotal/_count:0,maxGcBytes=_maxGc,maxDrawCalls=_maxDraw};
                    string dir=Path.Combine(Application.persistentDataPath,HiddenObjectProfile.Example ? "HiddenObjectExampleEvidence" : "HiddenObjectEvidence");Directory.CreateDirectory(dir);string path=Path.Combine(dir,_session.CompletionId+"-performance.json");
                    File.WriteAllText(path,JsonUtility.ToJson(record,true));EmberDebug.LogSuccess("Game.HiddenObject","performance recorded "+path);
                }
            }
            catch(Exception e){EmberDebug.LogWarning("Game.HiddenObject","性能记录写入失败，继续释放计数器 | 原因="+e.Message);}
            finally{_main.Dispose();_gc.Dispose();_draw.Dispose();}
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Configure(HiddenObjectSession session,double instantiateMilliseconds){_session=session;_instantiateMilliseconds=instantiateMilliseconds;}
        #endregion
    }
}
