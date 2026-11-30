using System;
using UnityEngine;
using Ember.Basic;

namespace Game.HiddenObject
{
    /// <summary>鼠标/触摸共用的按下锚定、最大位移和指数惯性；不依赖帧率。</summary>
    public sealed class HiddenObjectPointer
    {
        #region 内部参数
        private int _pointer = int.MinValue;
        private int _downHit;
        private Vector2 _down;
        private Vector2 _anchor;
        private double _lastTime;
        private Vector2 _lastCenter;
        private Vector2 _velocity;
        private bool _dragged;
        private bool _blocked;
        private float _inertiaCap;
        public void ConfigureInertia(float worldSpeedCap)=>_inertiaCap=worldSpeedCap;
        private readonly System.Collections.Generic.HashSet<int> _held = new();
        public Vector2 CenterWorld {get;private set;}
        public Vector2 VelocityWorld=>_velocity;
        public HiddenObjectScrollMode Mode {get;private set;}
        public Rect CenterBounds {get;private set;}
        public Vector2 VisibleWorldSize {get;private set;}=Vector2.one;
        /// <summary>兼容标量：H/Both为world X，V为world Y；不能表达Both的完整中心。</summary>
        public float Center=>Mode==HiddenObjectScrollMode.Vertical?CenterWorld.y:CenterWorld.x;
        public float Velocity=>Mode==HiddenObjectScrollMode.Vertical?_velocity.y:_velocity.x;
        public bool IsDown => _pointer != int.MinValue;
        public bool IsDragging => _dragged;
        public bool Blocked => _blocked;
        public float Min=>Mode==HiddenObjectScrollMode.Vertical?CenterBounds.yMin:CenterBounds.xMin;
        public float Max=>Mode==HiddenObjectScrollMode.Vertical?CenterBounds.yMax:CenterBounds.xMax;
        private Vector2 Axes=>Mode==HiddenObjectScrollMode.Horizontal?Vector2.right:Mode==HiddenObjectScrollMode.Vertical?Vector2.up:Vector2.one;
        private Vector2 Clamp(Vector2 value)=>new(Mathf.Clamp(value.x,CenterBounds.xMin,CenterBounds.xMax),Mathf.Clamp(value.y,CenterBounds.yMin,CenterBounds.yMax));
        private void ConstrainVelocity()
        {
            if(CenterWorld.x<=CenterBounds.xMin&&_velocity.x<0||CenterWorld.x>=CenterBounds.xMax&&_velocity.x>0)_velocity.x=0;
            if(CenterWorld.y<=CenterBounds.yMin&&_velocity.y<0||CenterWorld.y>=CenterBounds.yMax&&_velocity.y>0)_velocity.y=0;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Configure(float min, float max, float center)
        {Mode=HiddenObjectScrollMode.Horizontal;CenterBounds=Rect.MinMaxRect(Mathf.Min(min,max),0,Mathf.Max(min,max),0);VisibleWorldSize=Vector2.one;CenterWorld=Clamp(new Vector2(center,0));Cancel();}
        public void Configure(HiddenObjectScrollFrame frame,Vector2 center)
        {Mode=frame.Mode;CenterBounds=frame.CenterBounds;VisibleWorldSize=frame.VisibleWorldSize;CenterWorld=frame.Clamp(center);Cancel();}
        public void SetCenter(float center)=>SetCenter(Mode==HiddenObjectScrollMode.Vertical?new Vector2(CenterWorld.x,center):new Vector2(center,CenterWorld.y));
        public void SetCenter(Vector2 center){CenterWorld=Clamp(center);_velocity=Vector2.zero;}
        [HasGC]
        public bool Down(int pointer, Vector2 position, int hit, double time)
        {
            if (!_held.Add(pointer)) return false;
            if (IsDown || _held.Count > 1) { _blocked = true; _velocity = Vector2.zero; return false; }
            _pointer = pointer; _down = position; _downHit = hit; _anchor = CenterWorld; _lastCenter = CenterWorld;
            _lastTime = time; _dragged = false; _blocked = false; _velocity = Vector2.zero;return true;
        }
        [NoGC]
        public void Move(int pointer, Vector2 position, double time, float worldPerPixel, float sensitivity, float maxSpeed)
            =>MoveCore(pointer,position,time,worldPerPixel,sensitivity,Vector2.one*maxSpeed);
        /// <summary>新三模式入口；速度按各向可见跨度归一后限制二维范数。</summary>
        [NoGC] public void Move(int pointer,Vector2 position,double time,float worldPerLogical,float sensitivity)
            =>MoveCore(pointer,position,time,worldPerLogical,sensitivity,VisibleWorldSize);
        private void MoveCore(int pointer,Vector2 position,double time,float worldPerPixel,float sensitivity,Vector2 maximumSpeed)
        {
            if (_pointer != pointer || _blocked) return;
            if ((position - _down).sqrMagnitude > 64) _dragged = true;
            if (!_dragged) return;
            var center=Clamp(_anchor-Vector2.Scale(position-_down,Axes)*worldPerPixel*sensitivity);
            double dt = time - _lastTime;
            if(dt>.0001&&dt<.2)
            {
                var v=(center-_lastCenter)/(float)dt;var normalized=new Vector2(v.x/Mathf.Max(.0001f,maximumSpeed.x),v.y/Mathf.Max(.0001f,maximumSpeed.y));
                if(_inertiaCap<=0)v=Vector2.Scale(Vector2.ClampMagnitude(normalized,1),maximumSpeed);_velocity=Vector2.Lerp(_velocity,v,1-Mathf.Exp(-(float)dt/.08f));
            }
            CenterWorld=center;ConstrainVelocity();_lastCenter=center;_lastTime=time;
        }
        [NoGC]
        public int Up(int pointer, Vector2 position, int hit)
        {
            _held.Remove(pointer);
            if (_pointer != pointer) { _blocked = true; return -1; }
            int result = !_blocked && !_dragged && (position - _down).sqrMagnitude <= 64 && hit == _downHit ? hit : -1;
            _pointer = int.MinValue;
            if (!_dragged || _blocked) _velocity = Vector2.zero;
            if(_inertiaCap>0)_velocity=Vector2.ClampMagnitude(_velocity,_inertiaCap);
            return result;
        }
        [NoGC]
        public void Tick(float dt, float damping)
        {
            if(IsDown||dt<=0||dt>.25f||damping<=0||_velocity==Vector2.zero)return;
            float decay=Mathf.Exp(-damping*dt);CenterWorld=Clamp(CenterWorld+_velocity*((1-decay)/damping));_velocity*=decay;ConstrainVelocity();
            if(_inertiaCap>0){if(_velocity.magnitude<.01f)_velocity=Vector2.zero;}
            else{if(Mathf.Abs(_velocity.x)<.015f)_velocity.x=0;if(Mathf.Abs(_velocity.y)<.015f)_velocity.y=0;}
        }
        public void Cancel() { _pointer = int.MinValue; _velocity = Vector2.zero; _dragged = true; _blocked = true; _held.Clear(); }
        #endregion
    }
}
