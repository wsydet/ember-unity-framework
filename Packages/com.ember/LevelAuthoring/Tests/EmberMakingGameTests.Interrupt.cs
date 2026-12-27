using System.Collections;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;
using Trial=Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    public sealed partial class EmberMakingGameTests
    {
        #region 内部参数
        private string _fault;
        private sealed partial class Replica
        {
            internal int keys;
            internal bool white,failClear,failReset;
            public override void ClearInput()
            {
                if (failClear) { failClear=false; throw new System.InvalidOperationException("clear interrupted"); }
                base.ClearInput();
            }
            public override void Reset(Document current,EmberMakingStart start)
            {
                base.Reset(current,start);
                if (failReset) throw new System.InvalidOperationException("reset interrupted");
            }
            public override void Display(Scope scope,bool value) { white=value; base.Display(scope,value); }
            public override void Run(Event e)
            {
                if (e.isKey) keys++;
                base.Run(e);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void OutsideHost(RoomKey key)
        {
            using var external=new EmberLevelEditSession.HostScope(null);
            Assert.IsNull(_window.Current);
            Reject(()=>EmberLevelEditSession.Open(key,_edit.Slot));
            Reject(()=>_edit.Snapshot());
            Reject(()=>_edit.SetScope(new Scope()));
            Reject(()=>_edit.Cancel());
            Reject(()=>_edit.Dispose());
            Reject(()=>_edit.Undo(_edit.Version));
            Reject(()=>_edit.Preview(new Command(_edit){operationId="outside",ids=new[]{"support"},to=Vector2.left}));
            Reject(()=>_canvas.Cancel());
            Log("outside denied");
        }

        private void Click(float x,float y)
        {
            var view=Parent(_game);
            var border=(RectOffset)view.GetType().GetProperty("borderSize",FLAGS).GetValue(view);
            var p=new Vector2(x+border.left,y+border.top);
            _game.SendEvent(new Event {type=EventType.MouseDown,mousePosition=p,button=0,clickCount=1});
            _game.SendEvent(new Event {type=EventType.MouseUp,mousePosition=p,button=0,clickCount=1});
        }

        private IEnumerator Interrupt(RoomKey key,IEmberMakingStore store)
        {
            var initial=ApplyTransaction.Stamp(_file);
            var cursor=_edit.Cursor;
            if (_fault=="clear")
            {
                World.failClear=true;
                Reject(Making.ToggleEdit);
            }
            else
            {
                Making.ToggleEdit();
                if (_fault=="reset")
                {
                    World.failReset=true;
                    Reject(Making.Retry);
                }
                else
                {
                    var move=new Command(_edit) {operationId="pending",ids=new[]{"support"},to=Vector2.left};
                    _edit.Commit(_edit.Preview(move));
                    Assert.AreEqual(EmberMakingPhase.Publishing,Making.Phase);
                    Hit(true);
                    if (_fault=="stop") Trial.Stop(_id);
                    else if (_fault=="room") World.wrongRoom=true;
                    else if (_fault=="store") World.wrongStore=true;
                    else if (_fault=="busy") World.busy=true;
                    else throw new System.InvalidOperationException("unknown fault");
                }
            }
            if (_fault is "reset" or "clear")
            {
                Assert.AreEqual(EmberMakingPhase.Faulted,Making.Phase);
                Reject(()=>_edit.Undo(_edit.Version));
                Reject(()=>_edit.Preview(new Command(_edit){operationId="disabled",ids=new[]{"support"},to=Vector2.left}));
                Assert.Zero(World.stages);
            }
            while (Trial.Active) yield return null;
            Log(_fault+" recovered "+ApplyTransaction.Stamp(_file)+" cursor="+_edit.Cursor+" stages="+World.stages+" "+Trial.LastError);
            Assert.AreEqual(initial,ApplyTransaction.Stamp(_file));
            Assert.AreEqual(cursor,_edit.Cursor);
            Assert.IsFalse(store.IsIsolated);
            _window.Close();
            _edit=EmberLevelEditSession.Open(key,"test");
            Assert.AreEqual(cursor,_edit.Cursor);
            Log("reopened "+_edit.MakingStamp());
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void Fault(string output,string fault)
        {
            Begin(output,false,false);
            _active._fault=fault;
        }
        #endregion
    }
}
