using System;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    public partial class EmberLevelWorkbench
    {
        internal EmberMakingTransfer Transfer => EmberMakingTransfer.Find(EmberLevelTrialSession.Request);
    }

    internal sealed partial class EmberWorkbenchSession
    {
        internal void Freeze(EmberMakingTransfer t)
        {
            if (!HasAccess) throw new InvalidOperationException("编辑授权已失效");
            t.host=_sample?.HostId;
            t.template=_template;
            t.workspaceScope=_scope;
            t.rooms=FreezeRooms();
        }
        internal EmberMakingTransfer.Room[] FreezeRooms() => _rooms.Values.OrderBy(c=>c==_room).Select(FreezeRoom).ToArray();

        private static EmberMakingTransfer.Room FreezeRoom(EmberRoomCanvas c)
        {
            using var host=new EmberLevelEditSession.HostScope(c.Session);
            return new EmberMakingTransfer.Room
            {
                key=c.Key,slot=c.Session.Slot,page=c.Page,scope=c.Session.CurrentScope,mode=c.Mode,
                stamp=c.Session.MakingStamp(),
                left=c.Left,right=c.Right,intent=c.ResizeCandidate,white=c.White,overlay=c.Overlay,
                guides=c.Guides,snap=c.Snap
            };
        }

        internal void RestoreSample(EmberMakingTransfer t)
        {
            Capture();
            if (!t.Bound || !HasAccess || _template!=t.template || _scope!=t.workspaceScope) throw new InvalidOperationException("工作台身份已变化");
            if (string.IsNullOrEmpty(t.host) || _sample!=null) return;
            var sample=new EmberWorkbenchSample();
            if (EmberLevelAdapters.GetForCleanup(sample.Id)!=null) throw new InvalidOperationException("示例已换绑");
            sample.SelectHost(t.host);
            _sample=sample;
            EmberLevelAdapters.Register(sample,"",()=>_sample==sample);
        }

        internal EmberRoomCanvas ResumeCanvas(EmberLevelEditSession edit,IEmberMakingSource source)
        {
            if (!HasAccess || _room!=null) throw new InvalidOperationException("工作台已被占用");
            var c=new EmberRoomCanvas(edit,source,()=>CurrentEdit(edit),Repaint,ShowRoom);
            c.Workspace=this;
            _rooms.Add(EmberLevelDraftStore.DraftPath(edit.Key,edit.Slot),c);
            return _room=c;
        }

        internal void RestoreRooms(EmberMakingTransfer t)
        {
            RestoreSample(t);
            _restoring=true;
            try
            {
                foreach (var state in t.rooms)
                {
                    ShowRoom(state.key,state.slot,state.page);
                    state.Apply(_room);
                }
            }
            finally { _restoring=false; }
            if (_room.Session.MakingStamp()!=t.stamp) throw new InvalidOperationException("返回时草稿已变化，请重新审阅");
            _room.Status="已返回 · 版本 "+_room.Session.Version;
        }
    }
}
