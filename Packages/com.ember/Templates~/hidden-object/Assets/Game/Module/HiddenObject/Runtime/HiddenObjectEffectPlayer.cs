using System;
using Ember.Basic;
using Unity.Profiling;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>世界和制作预演共用的表现owner。只接受事务事件，不持有Session或Renderer。</summary>
    public sealed class HiddenObjectEffectPlayer : IDisposable
    {
        #region 内部参数
        private static readonly ProfilerMarker TICK=new("HiddenObject.Effects.Tick");
        private readonly HiddenObjectItem _item;
        private readonly HiddenObjectSpawn _spawn;
        private readonly HiddenObjectItemEffectRecipe _recipe;
        private readonly HiddenObjectItemEffectSettings _settings;
        private readonly HiddenObjectEffectLimits _limits;
        private readonly long _generation;
        private readonly HiddenObjectScrollMode _scrollMode;
        private readonly Matrix4x4 _basis;
        private readonly Vector2 _pivot;
        private readonly float _radius,_padding;
        private readonly bool _certifiedDefault;
        private IHiddenObjectItemEffect _driver;
        private Matrix4x4 _captured;
        private Vector2 _pin;
        private HiddenObjectVisualPose _transitionFrom;
        private float _transitionElapsed,_transitionDuration,_pressRatio=1,_pressLimit=1;
        private bool _pinned,_disposed,_suspended,_terminal,_sleeping=true;
        private long _lastEvent,_gesture;
        public static int ActiveDrivers { get; private set; }
        public static int CreatedDrivers { get; private set; }
        public static int DisposedDrivers { get; private set; }
        public HiddenObjectEffectPhase Phase { get; private set; }=HiddenObjectEffectPhase.Rest;
        public float Elapsed { get; private set; }
        public float StateElapsed { get; private set; }
        public Matrix4x4 WorldMatrix { get; private set; }
        public Matrix4x4 WorldInverse { get; private set; }
        public HiddenObjectVisualPose Pose { get; private set; }=HiddenObjectVisualPose.Identity;
        public bool Alive { get; private set; }=true;
        public bool Hidden => Phase is HiddenObjectEffectPhase.Hidden or HiddenObjectEffectPhase.Disposed;
        public bool Pinned => _pinned;
        public Vector2 Pin => _pin;
        public bool Sleeping => _sleeping || _suspended || _driver==null;
        public bool Disposed => _disposed;
        public float MaximumObservedDisplacement { get; private set; }
        public int TickCount { get; private set; }
        public string LastDiagnostic { get; private set; }
        public float PressRatioLimit => _pressLimit;
        public long GestureSerial => _gesture;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void SetPhase(HiddenObjectEffectPhase phase){Phase=phase;StateElapsed=0;_sleeping=false;}
        private void Notify(HiddenObjectEffectEventKind kind,float scale=1)
        {
            if(_driver==null)return;
            try{_driver.Notify(new HiddenObjectEffectEvent(kind,_generation,_spawn.InstanceId,_gesture,++_lastEvent,scale));}
            catch(Exception e){Fault("Notify "+kind+": "+e.Message);}
        }
        private void ResetDriver()
        {
            if(_driver==null)return;
            try{_driver.Reset();}catch(Exception error){Fault("Reset: "+error.Message);}
        }
        private void DisposeDriver()
        {
            var driver=_driver;if(driver==null)return;_driver=null;ActiveDrivers--;DisposedDrivers++;
            try{driver.Dispose();}catch(Exception e){LastDiagnostic="EffectDisposeFailed · "+_recipe.Id+" · "+e.Message;EmberDebug.LogWarning("Game.HiddenObject.Effects",LastDiagnostic);}
        }
        private void Fault(string reason)
        {
            LastDiagnostic="EffectPoseOutOfEnvelope · generation="+_generation+" instance="+_spawn.InstanceId+" recipe="+_recipe.Id+" · "+reason;
            var faultDiagnostic = LastDiagnostic;
            DisposeDriver();_pinned=false;_transitionDuration=0;WorldMatrix=_basis;WorldInverse=_basis.inverse;Pose=HiddenObjectVisualPose.Identity;
            if(!Alive)Phase=HiddenObjectEffectPhase.Hidden;else Phase=HiddenObjectEffectPhase.Rest;_sleeping=true;
            EmberDebug.LogWarning("Game.HiddenObject.Effects", faultDiagnostic + " | 动效已停止，姿态已重置");
        }
        private HiddenObjectVisualPose Describe(in Matrix4x4 matrix,Color tint)
        {
            var origin=(Vector2)_basis.MultiplyPoint3x4(_pivot);var point=(Vector2)matrix.MultiplyPoint3x4(_pivot);
            float scale=new Vector2(matrix.m00,matrix.m10).magnitude/_spawn.Scale;
            float angle=Mathf.DeltaAngle(_spawn.Rotation,Mathf.Atan2(matrix.m10,matrix.m00)*Mathf.Rad2Deg);
            return new HiddenObjectVisualPose(point-origin,angle,scale,tint);
        }
        private float Bound(in HiddenObjectVisualPose pose)
            => HiddenObjectMotionEnvelope.RegularDisplacement(_radius,new HiddenObjectPoseLimits(pose.WorldOffset.magnitude,Mathf.Abs(pose.DeltaAngleDegrees),Mathf.Min(1,pose.UniformScaleRatio),Mathf.Max(1,pose.UniformScaleRatio)));
        private bool Apply(in Matrix4x4 matrix,Color tint)
        {
            var actual=Describe(matrix,tint);float displacement=Bound(actual);
            if(_certifiedDefault)
            {
                float a=actual.UniformScaleRatio;
                bool certificate=a>=1-1e-4f&&a<=_limits.PressScaleMax+1e-4f&&Mathf.Abs(actual.DeltaAngleDegrees)<=_limits.Capture.RotationMax+1e-4f
                    &&actual.WorldOffset.magnitude<=_limits.Capture.TranslationMax+Mathf.Max(0,a-1)*_radius+2e-4f;
                if(!certificate){Fault("default.uniform-pin.v1完整world矩阵不变量失败");return false;}
                displacement=actual.WorldOffset.magnitude+_radius*HiddenObjectMotionEnvelope.OperatorNorm(a,actual.DeltaAngleDegrees);
            }
            if(!actual.Finite||displacement>_padding+2e-4f||actual.UniformScaleRatio<_limits.Capture.ScaleMin*Mathf.Min(1,_limits.PressScaleMin)-1e-4f)
            {Fault("完整world姿态位移="+displacement+"，声明padding="+_padding);return false;}
            MaximumObservedDisplacement=Mathf.Max(MaximumObservedDisplacement,displacement);WorldMatrix=matrix;WorldInverse=matrix.inverse;Pose=actual;return true;
        }
        private void RestWithoutDriver()
        {_pinned=false;_transitionDuration=0;WorldMatrix=_basis;WorldInverse=_basis.inverse;Pose=HiddenObjectVisualPose.Identity;Phase=HiddenObjectEffectPhase.Rest;StateElapsed=0;_sleeping=true;}
        private void BeginTransition(float duration)
        {_transitionFrom=Pose;_transitionElapsed=0;_transitionDuration=duration;_pinned=false;}
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [HasGC] public HiddenObjectEffectPlayer(HiddenObjectItem item,HiddenObjectSpawn spawn,HiddenObjectItemEffectRecipe recipe,HiddenObjectItemEffectSettings settings,long generation,int seed,HiddenObjectScrollMode scrollMode=HiddenObjectScrollMode.Horizontal)
        {
            _scrollMode=scrollMode;_item=item;_spawn=spawn;_recipe=recipe;_settings=settings;_generation=generation;_limits=recipe.Limits;_certifiedDefault=recipe is HiddenObjectDefaultEffectRecipe;
            _pivot=HiddenObjectMotionEnvelope.Pivot(item);_radius=HiddenObjectMotionEnvelope.Radius(item,_pivot,spawn.Scale);_padding=spawn.MotionPadding;
            if(!_limits.Valid||_padding+1e-5f<HiddenObjectMotionEnvelope.PaddingForRecipe(_radius,recipe))throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","instance/"+spawn.InstanceId,"limits与冻结padding不符");
            _basis=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);WorldMatrix=_basis;WorldInverse=_basis.inverse;
            if(recipe.IsIdentity)return;
            var random=new HiddenObjectRandom(seed,0xe71a3951^(uint)spawn.InstanceId);
            var context=new HiddenObjectEffectContext(spawn.InstanceId,item.Id,random.Unit(),item.Orientation.MotionMultiplier,_pivot,settings,_limits,scrollMode);
            try{_driver=recipe.Create(context)??throw new InvalidOperationException("Create返回null");ActiveDrivers++;CreatedDrivers++;_driver.Reset();}
            catch(Exception e){if(_driver!=null)DisposeDriver();throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","instance/"+spawn.InstanceId,e.Message);}
        }
        [NoGC] public bool Contains(Vector2 point)=>!Hidden&&Alive&&HiddenObjectMotionEnvelope.Contains(_item.HitShape,WorldInverse,point);
        public bool Press(Vector2 worldPoint,long gestureSerial)
        {
            if(_disposed||_suspended||_terminal||!Alive||gestureSerial<=_gesture||Hidden||_item.ClassifyLocal(WorldInverse.MultiplyPoint3x4(worldPoint))==HiddenObjectHitKind.None)return false;
            _gesture=gestureSerial;_captured=WorldMatrix;_pin=worldPoint;_pinned=true;_pressRatio=1;
            // A new capture during recovery gets an explicit remaining budget. It cannot accumulate scale/translation indefinitely.
            float capturedScale=Pose.UniformScaleRatio;float remaining=Mathf.Max(0,_padding-Bound(Pose)-1e-5f);
            _pressLimit=_certifiedDefault?Mathf.Min(_limits.PressScaleMax,Mathf.Max(1,_limits.PressScaleMax/capturedScale)):Mathf.Min(_limits.PressScaleMax,1+remaining/Mathf.Max(1e-6f,2*_radius*capturedScale));
            _transitionDuration=0;SetPhase(HiddenObjectEffectPhase.Pressed);Notify(HiddenObjectEffectEventKind.Pressed);return true;
        }
        public void Cancel(bool released=false)
        {
            if(_disposed||!Alive||!_pinned)return;
            if(_driver==null){RestWithoutDriver();return;}
            Notify(released?HiddenObjectEffectEventKind.Released:HiddenObjectEffectEventKind.Cancelled);
            BeginTransition(_settings[released?HiddenObjectEffectSetting.ReleaseSeconds:HiddenObjectEffectSetting.CancelSeconds]);
            SetPhase(HiddenObjectEffectPhase.Recovering);ResetDriver();
        }
        public void ReleaseForCollection(){if(!_disposed&&_pinned)Notify(HiddenObjectEffectEventKind.Released);}
        public void Correct()
        {
            if(_disposed||!Alive)return;Alive=false;
            if(_driver==null||_recipe.CorrectDuration<=0){Hide(false);return;}
            if(!_pinned){_captured=WorldMatrix;_pin=WorldMatrix.MultiplyPoint3x4(_item.HitShape.Core);_pinned=true;_pressRatio=1;}
            _transitionDuration=0;SetPhase(HiddenObjectEffectPhase.CorrectTail);Notify(HiddenObjectEffectEventKind.Correct,_pressRatio);
        }
        public void Wrong()
        {
            if(_disposed||!Alive)return;
            if(_driver==null){RestWithoutDriver();return;}
            Notify(HiddenObjectEffectEventKind.Wrong);BeginTransition(_settings[HiddenObjectEffectSetting.ReleaseSeconds]);
            SetPhase(HiddenObjectEffectPhase.Wrong);
        }
        public void Suspend()
        {if(_disposed||_suspended)return;_suspended=true;_pinned=false;Notify(HiddenObjectEffectEventKind.Suspended);}
        public void Resume()
        {
            if(_disposed||!_suspended)return;_suspended=false;if(!Alive){Hide(false);return;}
            if(_driver==null){RestWithoutDriver();return;}
            Notify(HiddenObjectEffectEventKind.Resumed);BeginTransition(.12f);SetPhase(HiddenObjectEffectPhase.Recovering);ResetDriver();
        }
        public void Terminal(bool keepFeedback)
        {
            if(_disposed||_terminal)return;_terminal=true;Notify(HiddenObjectEffectEventKind.Terminal);_suspended=false;
            if(keepFeedback&&Phase is HiddenObjectEffectPhase.CorrectTail or HiddenObjectEffectPhase.Wrong)return;
            FinishTerminal();
        }
        public void FinishTerminal()
        {
            _pinned=false;_transitionDuration=0;DisposeDriver();_sleeping=true;
            if(!Alive)Phase=HiddenObjectEffectPhase.Hidden;
            else{Phase=HiddenObjectEffectPhase.Rest;WorldMatrix=_basis;WorldInverse=_basis.inverse;Pose=HiddenObjectVisualPose.Identity;}
        }
        public void Hide(bool cleared=true)
        {if(_disposed)return;Alive=false;_pinned=false;if(cleared)Notify(HiddenObjectEffectEventKind.Cleared);DisposeDriver();Phase=HiddenObjectEffectPhase.Hidden;_sleeping=true;}
        public bool Step(float dt,float speed)=>Step(dt,Vector2.zero,_scrollMode==HiddenObjectScrollMode.Vertical?new Vector2(0,-speed):new Vector2(speed,0));
        [HasGC] public bool Step(float dt,Vector2 actualVelocity,Vector2 normalizedVelocity)
        {
            normalizedVelocity=Vector2.ClampMagnitude(normalizedVelocity,1);float speed=normalizedVelocity.magnitude;
            if(_disposed||_suspended||Hidden||_driver==null)return false;
            if(Mathf.Abs(speed)>1e-5f)_sleeping=false;
            if(_sleeping)return false;
            using var marker=TICK.Auto();dt=Mathf.Clamp(dt,0,.05f);if(dt<=0)return false;
            if(Phase is HiddenObjectEffectPhase.Rest or HiddenObjectEffectPhase.Drag){if(Mathf.Abs(speed)>1e-5f&&Phase==HiddenObjectEffectPhase.Rest)SetPhase(HiddenObjectEffectPhase.Drag);else if(Mathf.Abs(speed)<=1e-5f&&Phase==HiddenObjectEffectPhase.Drag)SetPhase(HiddenObjectEffectPhase.Rest);}
            Elapsed+=dt;StateElapsed+=dt;TickCount++;
            try
            {
                var raw=_driver.Step(new HiddenObjectEffectFrame(dt,Elapsed,actualVelocity,normalizedVelocity,_scrollMode,Phase,StateElapsed,false,_pressLimit));
                if(Phase is HiddenObjectEffectPhase.Pressed or HiddenObjectEffectPhase.CorrectTail)
                {
                    bool tail=Phase==HiddenObjectEffectPhase.CorrectTail;
                    var extra=tail?_limits.TailExtra:HiddenObjectPoseLimits.Identity;
                    float minimum=_limits.PressScaleMin*extra.ScaleMin,maximum=(tail?_limits.PressScaleMax:_pressLimit)*extra.ScaleMax;
                    if(!raw.Finite||raw.UniformScaleRatio<minimum-1e-5f||raw.UniformScaleRatio>maximum+1e-5f
                        ||raw.WorldOffset.magnitude>extra.TranslationMax+1e-5f||Mathf.Abs(raw.DeltaAngleDegrees)>extra.RotationMax+1e-5f||raw.Tint.a<0||raw.Tint.a>1||!tail&&Mathf.Abs(raw.Tint.a-1)>1e-5f)
                    {Fault("Press/尾段违反固定点/倍率/alpha契约");return true;}
                    _pressRatio=raw.UniformScaleRatio;var pinMatrix=HiddenObjectMotionEnvelope.Press(_captured,_pin,_pressRatio);
                    var extraMatrix=Matrix4x4.Translate((Vector3)(_pin+raw.WorldOffset))*Matrix4x4.Rotate(Quaternion.Euler(0,0,raw.DeltaAngleDegrees))*Matrix4x4.Translate(-_pin);
                    Apply(extraMatrix*pinMatrix,raw.Tint);
                    if(tail&&StateElapsed>=_recipe.CorrectDuration)Hide(false);return true;
                }
                if(!_limits.Capture.Contains(raw)){Fault("常规driver数值超出recipe limits");return true;}
                var pose=raw;
                if(_transitionDuration>0)
                {_transitionElapsed+=dt;float t=Mathf.Clamp01(_transitionElapsed/_transitionDuration);pose=HiddenObjectVisualPose.Lerp(_transitionFrom,raw,t);if(t>=1)_transitionDuration=0;}
                var matrix=HiddenObjectMotionEnvelope.Compose(_basis,_pivot,pose);Apply(matrix,pose.Tint);
                if(Phase==HiddenObjectEffectPhase.Wrong&&StateElapsed>=_recipe.WrongDuration)
                {if(_terminal)FinishTerminal();else{BeginTransition(.08f);SetPhase(HiddenObjectEffectPhase.Recovering);}}
                else if(Phase==HiddenObjectEffectPhase.Recovering&&_transitionDuration<=0)SetPhase(HiddenObjectEffectPhase.Rest);
                if(Phase==HiddenObjectEffectPhase.Rest&&Mathf.Abs(speed)<=1e-5f&&Pose.WorldOffset.magnitude<.001f&&Mathf.Abs(Pose.DeltaAngleDegrees)<.05f&&Mathf.Abs(Pose.UniformScaleRatio-1)<.001f)
                {WorldMatrix=_basis;WorldInverse=_basis.inverse;Pose=HiddenObjectVisualPose.Identity;_sleeping=true;}
                return true;
            }
            catch(Exception e){Fault(e.GetType().Name+": "+e.Message);return true;}
        }
        public void Dispose()
        {if(_disposed)return;Notify(HiddenObjectEffectEventKind.Disposed);DisposeDriver();_disposed=true;_pinned=false;Phase=HiddenObjectEffectPhase.Disposed;_sleeping=true;}
        #endregion
    }
}
