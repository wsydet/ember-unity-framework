using System;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    /// <summary>独立作者owner：共享运行时player/pointer/事务规则，不启动Play、不写存档。</summary>
    internal sealed class HiddenObjectPreviewMotion:IDisposable
    {
        #region 内部参数
        private readonly HiddenObjectPlan _plan;private readonly HiddenObjectSession _session;
        private readonly HiddenObjectPointer _pointer=new();private int _capture=-1;private long _gesture;private Vector2 _previousCenter;
        internal HiddenObjectEffectPlayer[] Players {get;}
        internal float Center=>_pointer.Center;
        internal Vector2 CenterWorld=>_pointer.CenterWorld;
        internal Vector2 NormalizedVelocity {get;private set;}
        internal float Elapsed {get;private set;}
        internal float Speed {get;private set;}
        internal bool Paused {get;private set;}
        internal bool Busy {get{if(_pointer.IsDown||_pointer.VelocityWorld.sqrMagnitude>.000001f)return true;foreach(var p in Players)if(!p.Sleeping&&!p.Hidden)return true;return false;}}
        internal int Selected {get;private set;}=-1;
        #endregion
        #region 外部方法
        internal HiddenObjectPreviewMotion(HiddenObjectPlan plan,HiddenObjectSession session,float center):this(plan,session,plan.ScrollMode==HiddenObjectScrollMode.Vertical?new Vector2(plan.Region.center.x,center):new Vector2(center,plan.Region.center.y)){}
        internal HiddenObjectPreviewMotion(HiddenObjectPlan plan,HiddenObjectSession session,Vector2 center)
        {
            _plan=plan;_session=session;Players=new HiddenObjectEffectPlayer[plan.Spawns.Count];
            try{foreach(var s in plan.Spawns)Players[s.InstanceId]=new HiddenObjectEffectPlayer(plan.Items[s.ItemIndex],s,plan.EffectRecipe,plan.EffectSettings,1,plan.Seed,plan.ScrollMode);}
            catch{Dispose();throw;}
            for(int i=0;i<Players.Length;i++)if(!session.IsAlive(i))Players[i].Hide();
            _pointer.Configure(plan.ScrollFrame,center);_previousCenter=_pointer.CenterWorld;
        }
        internal void Step(float dt)
        {
            if(Paused)return;dt=Mathf.Clamp(dt,0,.05f);Elapsed+=dt;_pointer.Tick(dt,_plan.Damping);
            var velocity=dt>0?(_pointer.CenterWorld-_previousCenter)/dt:Vector2.zero;NormalizedVelocity=_plan.ScrollFrame.NormalizeEffectVelocity(velocity);Speed=_plan.ScrollFrame.LegacyNormalizedSpeed(NormalizedVelocity);_previousCenter=_pointer.CenterWorld;
            for(int i=0;i<Players.Length;i++)
            {var p=Players[i];if(!_session.IsAlive(i)&&p.Alive)p.Hide();p.Step(dt,velocity,NormalizedVelocity);}
        }
        internal bool UseAssist { get; set; }
        internal int Hit(Vector2 world)
        {
            int extra=-1;
            for(int i=Players.Length-1;i>=0;i--)
            {
                var player=Players[i];
                if(!player.Alive||player.Hidden||!_session.IsAlive(i))continue;
                if(player.Contains(world))return i;
                if(UseAssist&&extra<0&&_plan.Items[_plan.Spawns[i].ItemIndex].ClassifyLocal(player.WorldInverse.MultiplyPoint3x4(world))==HiddenObjectHitKind.Assist)
                    extra=i;
            }
            return extra;
        }
        internal void Down(int pointer,Vector2 logical,Vector2 world,double time)
        {
            int hit=Hit(world);bool accepted=_pointer.Down(pointer,logical,hit,time);
            if(!accepted){CancelCapture();return;}
            _capture=hit;Selected=hit;if(hit>=0&&!Players[hit].Press(world,++_gesture))_capture=-1;
        }
        internal void Move(int pointer,Vector2 logical,double time,float worldPerLogicalPixel)
        {_pointer.Move(pointer,logical,time,worldPerLogicalPixel,_plan.Sensitivity);if(_pointer.IsDragging||_pointer.Blocked)CancelCapture();}
        internal void Up(int pointer,Vector2 logical,Vector2 world)
        {
            int hit=Hit(world),selected=_pointer.Up(pointer,logical,hit),captured=_capture;_capture=-1;
            if(captured<0)return;var player=Players[captured];
            if(selected!=captured||hit!=captured){player.Cancel(true);return;}
            player.ReleaseForCollection();var delta=_session.TryCollect(1,captured);
            if(!delta.Accepted)player.Cancel(true);else if(delta.Misclick)player.Wrong();else player.Correct();
        }
        internal void CancelCapture(){if(_capture>=0)Players[_capture].Cancel();_capture=-1;}
        internal void Cancel(){CancelCapture();_pointer.Cancel();Speed=0;NormalizedVelocity=Vector2.zero;}
        internal void SetPaused(bool paused)
        {if(Paused==paused)return;Paused=paused;Cancel();foreach(var p in Players){if(paused)p.Suspend();else p.Resume();}_previousCenter=CenterWorld;}
        internal void Demo(bool correct)
        {if(Selected<0)return;if(correct)Players[Selected].Correct();else Players[Selected].Wrong();}
        public void Dispose(){if(Players==null)return;foreach(var p in Players)p?.Dispose();}
        #endregion
    }
}
