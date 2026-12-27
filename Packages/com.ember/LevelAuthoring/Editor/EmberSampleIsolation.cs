using System;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    internal sealed class EmberSampleIsolation : EmberMakingIsolation
    {
        [SerializeField] internal string owner,generation,identity,slot,host;
        [SerializeField] internal RoomKey key;

        public override IEmberMakingStore ResumeIsolation(IEmberMakingSource source,string requestId,string nonce)
        {
            if (source is not EmberWorkbenchSample sample || sample.Id!=key.adapterId || sample.HostId!=host ||
                owner!=requestId || generation!=nonce || string.IsNullOrEmpty(identity))
                throw new InvalidOperationException("示例隔离或宿主失效");
            generation=null;
            return sample.Receive(this);
        }

        public override void AbortTransfer() { generation=identity=null; }
    }

    internal partial class EmberWorkbenchSample
    {
        internal string HostId => _host?.id;
        public bool AllowsLocalSlot(RoomKey key,string slot) =>
            Rooms.Any(r=>Codec.Equal(r.key,key)) && !string.IsNullOrWhiteSpace(slot);

        public EmberMakingIsolation FreezeTransfer(string requestId,string generation)
        {
            if (!Ready(requestId) || _memory.resets!=0) throw new InvalidOperationException("示例隔离并非初始状态");
            var item=ScriptableObject.CreateInstance<EmberSampleIsolation>();
            item.hideFlags=HideFlags.HideAndDontSave;
            item.owner=requestId;
            item.generation=generation;
            item.identity=_memory.Identity;
            item.slot=_slot;
            item.key=Codec.Copy(_room);
            item.host=HostId;
            return item;
        }

        internal MemoryStore Receive(EmberSampleIsolation item)
        {
            if (_active!=null || _memory!=null) throw new InvalidOperationException("已有示例运行");
            _room=Codec.Copy(item.key);
            _slot=item.slot;
            _active=item.owner;
            return _memory=new MemoryStore(_active,item.identity);
        }
    }
}
