using System;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    public sealed partial class EmberLevelWorkbench
    {
        [SerializeField] internal EmberMakingTransfer Transfer;
        internal string SampleHost => _sample?.HostId;
        internal EmberMakingTransfer.Room[] FreezeRooms() => _rooms.Values.OrderBy(c=>c==_room).Select(c=>
        {
            using var host=new EmberLevelEditSession.HostScope(c.Session);
            return new EmberMakingTransfer.Room
            {
                key=c.Key,slot=c.Session.Slot,page=c.Page,scope=c.Session.CurrentScope,mode=c.Mode,
                left=c.Left,right=c.Right,intent=c.ResizeCandidate,white=c.White,overlay=c.Overlay,
                guides=c.Guides,snap=c.Snap
            };
        }).ToArray();

        internal void RestoreSample(EmberMakingTransfer t)
        {
            if (!t.Bound || !HasAccess) throw new InvalidOperationException("工作台身份已变化");
            if (string.IsNullOrEmpty(t.host) || _sample!=null) return;
            var sample=new EmberWorkbenchSample();
            if (EmberLevelAdapters.GetForCleanup(sample.Id)!=null) throw new InvalidOperationException("示例已换绑");
            sample.SelectHost(t.host);
            _sample=sample;
            EmberLevelAdapters.Register(sample,"",()=>this && _sample==sample);
        }

        internal EmberRoomCanvas ResumeCanvas(EmberLevelEditSession edit,IEmberMakingSource source)
        {
            if (!HasAccess || _room!=null) throw new InvalidOperationException("工作台已被占用");
            var c=new EmberRoomCanvas(edit,source,()=>this && _room?.Session==edit && HasAccess &&
                edit.HasHost,Repaint,ShowRoom);
            c.Workbench=this;
            _rooms.Add(EmberLevelDraftStore.DraftPath(edit.Key,edit.Slot),c);
            return _room=c;
        }

        internal void RestoreRooms(EmberMakingTransfer t)
        {
            RestoreSample(t);
            foreach (var state in t.rooms)
            {
                ShowRoom(state.key,state.slot,state.page);
                state.Apply(_room);
            }
            if (_room.Session.MakingStamp()!=t.stamp) throw new InvalidOperationException("返回时草稿已变化，请重新审阅");
            _room.Status="已返回 · 版本 "+_room.Session.Version;
        }
    }
}
