using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>示例只借用已登记物理身份，在独立物理世界呈现值副本，不打开业务关卡。</summary>
    internal partial class EmberWorkbenchSample : IEmberIndependentMakingSource,IEmberMakingResume,IEmberMakingLocalSlots
    {
        #region 内部参数
        internal sealed class Host
        {
            internal string id,path,guid;
            internal EmberSceneModeConfig config;
            internal EmberLevelDescriptor Level(string adapter) => new() {adapterId=adapter,id="example",
                displayName="独立制作示例",sceneGuid=guid,configuration=config};
        }

        internal sealed class MemoryStore : IEmberMakingStore
        {
            internal MemoryStore(string id,string identity=null) { RequestId=id; if (identity!=null) Identity=identity; }
            internal int resets;
            public string RequestId { get; }
            public string Identity { get; }="memory/"+Guid.NewGuid().ToString("N");
            public bool IsIsolated { get; private set; }=true;
            public void Dispose() { resets=0; IsIsolated=false; }
        }

        private Host[] _hosts;
        private Host _host;
        private MemoryStore _memory;
        private string _active,_slot;
        private RoomKey _room;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static Host[] Hosts()
        {
            var result=EmberSceneModeService.Resolve();
            var proof=result.Proof;
            if (result.State!=SceneModeState.Ready || result.Preview || proof.Mode!=EmberSceneMode.Example)
                return Array.Empty<Host>();
            var list=new List<Host>();
            for (int i=0;i<proof.Config.Extras.Length;i++)
            {
                var x=proof.Config.Extras[i];
                if (x.Usage!=EmberExtraUsage.Gameplay || x.Scope==EmberSceneScope.Production) continue;
                var row=proof.Entries[i+7];
                list.Add(new Host {id=x.Id,path=row.Path,guid=row.Guid,config=proof.Config});
            }
            return list.ToArray();
        }

        internal void SelectHost(string id) => _host=Hosts().Single(h=>h.id==id);

        internal void HostSelector(Rect r)
        {
            _hosts??=Hosts();
            var labels=_hosts.Select(h=>h.id).Prepend(_hosts.Length==0?"需要示例宿主":"选择宿主").ToArray();
            int i=Array.FindIndex(_hosts,h=>h.id==_host?.id)+1;
            int selected=EditorGUI.Popup(r,i,labels);
            if (i!=selected) _host=selected==0?null:_hosts[selected-1];
        }

        internal virtual EmberSampleWorld CreateWorld() => new();
        internal static Rect Bounds(Contour path) => Rect.MinMaxRect(path.points.Min(p=>p.x),path.points.Min(p=>p.y),
            path.points.Max(p=>p.x),path.points.Max(p=>p.y));
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberTrialScenePlan ReadTrialScenes(EmberLevelDescriptor level) => new() {hostId=_host.id,
            hostPath=_host.path,sourceRevision=Codec.Hash(_room)+AssetDatabase.GetAssetDependencyHash(_host.path),
            contents=Array.Empty<EmberTrialScenePlan.Content>()};

        public EmberMakingStart ResolveStart(RoomKey key,string slot,Document doc,Vector2 feet)
        {
            var context=new EmberObjectContext(this,key,slot);
            var shapes=context.Shapes(doc,new ViewContext()).Where(s=>!s.visual && !s.inactive && !s.marker)
                .SelectMany(s=>s.paths.Select(path=>(s.ownerId,style:context.Style(doc.Get(s.ownerId),s),bounds:Bounds(path)))).ToArray();
            var ground=shapes.Where(x=>x.style.role==EmberCanvasRole.Solid &&
                feet.x>=x.bounds.xMin+.5f && feet.x<=x.bounds.xMax-.5f && Mathf.Abs(feet.y-x.bounds.yMax)<.28f).ToArray();
            if (ground.Length!=1) throw new InvalidOperationException("请在唯一稳定平台顶面放置试跳点，距两边至少半格");
            feet.y=ground[0].bounds.yMax;
            var body=new Rect(feet.x-.4f,feet.y,.8f,1.5f);
            if (body.yMax>doc.size.y || shapes.Any(x=>x.ownerId!=ground[0].ownerId && x.style.gameplay && body.Overlaps(x.bounds)))
                throw new InvalidOperationException("试跳点净空不足");
            return new EmberMakingStart {feet=feet,support=ground[0].ownerId,facing=1,abilities="jump",baseline="initial"};
        }

        public IEmberMakingStore PrepareIsolation(EmberLevelTrialRequest r,RoomKey key,string slot)
        {
            if (_memory?.IsIsolated==true || _host==null || _host.guid!=r.sceneGuid ||
                !Rooms.Any(x=>Codec.Equal(key,x.key))) throw new InvalidOperationException("示例宿主或房间不匹配");
            _slot=slot;
            _room=key;
            return _memory=new MemoryStore(r.requestId);
        }

        public bool Authorize(EmberLevelTrialRequest r,EmberTrialScenePlan plan,RoomKey key,string slot,
            EmberMakingStart start,IEmberMakingStore store) =>
            store==_memory && _memory.IsIsolated && r.requestId==_memory.RequestId && _host.config &&
            _host.config.Mode==EmberSceneMode.Example && plan.hostId==_host.id && plan.hostPath==_host.path &&
            _host.guid==r.sceneGuid && r.position==start.feet && r.levelId==key.levelId && slot==_slot &&
            Codec.Equal(key,_room) && (!EditorApplication.isPlaying || Ready(r.requestId));

        public void BeginMaking(EmberLevelTrialRequest request)
        {
            if (request.requestId!=_memory?.RequestId || !_memory.IsIsolated) throw new InvalidOperationException();
            _active=request.requestId;
        }

        public bool Ready(string id) => id!=null && id==_active && _memory?.RequestId==id && _memory.IsIsolated;

        public IEmberMakingWorld Acquire(EmberLevelTrialRequest request,RoomKey key,Document doc,
            EmberMakingStart start,EmberCanvasDisplay display)
        {
            if (!Ready(request.requestId) || !Codec.Equal(key,_room)) throw new InvalidOperationException();
            var world=CreateWorld();
            try { world.Open(this,_memory,key,doc,start,display); return world; }
            catch { world.Dispose(); throw; }
        }

        public void EndMaking(string id)
        {
            if (_active==id) _active=null;
        }
        #endregion
    }
}
