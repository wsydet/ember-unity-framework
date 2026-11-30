using System;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectEffectSetting
    {
        Enabled,DragEnabled,PressEnabled,CorrectEnabled,WrongEnabled,MaxDragAngle,MaxDragOffset,FollowTau,ReturnTau,
        PressScale,PressSeconds,ReleaseSeconds,CancelSeconds,CorrectSeconds,WrongSeconds,WrongShake,WrongAngle,WrongStrength,PressBrightness,Count
    }
    public enum HiddenObjectEffectPhase { Rest,Drag,Pressed,Recovering,Wrong,CorrectTail,Hidden,Disposed }
    public enum HiddenObjectEffectEventKind { Pressed,Released,Cancelled,Correct,Wrong,Cleared,Terminal,Suspended,Resumed,Disposed }

    [Serializable]
    public sealed class HiddenObjectItemEffectSettings
    {
        #region 编辑器面板参数
        [SerializeField] private float[] _values={1,1,1,1,1,2,.018f,.055f,.14f,1.02f,.06f,.10f,.12f,.18f,.22f,.025f,1.6f,.55f,.06f};
        #endregion
        #region 内部参数
        [NonSerialized] private bool _frozen;
        public float this[HiddenObjectEffectSetting key] => _values[(int)key];
        public bool Enabled => _values[0]>.5f;
        #endregion
        #region 外部方法
        public bool On(HiddenObjectEffectSetting key) => _values[(int)key]>.5f;
        public void Set(HiddenObjectEffectSetting key,float value)
        { if(_frozen)throw new InvalidOperationException("冻结效果参数不可修改");_values[(int)key]=value; }
        [HasGC] public HiddenObjectItemEffectSettings Copy(bool frozen=true) => new(){_values=(float[])_values.Clone(),_frozen=frozen};
        public void Validate()
        {
            if(_values==null||_values.Length!=(int)HiddenObjectEffectSetting.Count)throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","effects","参数schema长度不符");
            for(int i=0;i<_values.Length;i++)if(!float.IsFinite(_values[i])||_values[i]<0)throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","effects/"+(HiddenObjectEffectSetting)i,"须有限非负");
            bool valid=true;for(int i=0;i<=4;i++)valid&=_values[i]==0||_values[i]==1;
            valid&=this[HiddenObjectEffectSetting.MaxDragAngle]<=6&&this[HiddenObjectEffectSetting.MaxDragOffset]<=.08f
                &&this[HiddenObjectEffectSetting.PressScale]>=1&&this[HiddenObjectEffectSetting.PressScale]<=1.15f
                &&this[HiddenObjectEffectSetting.WrongShake]<=.1f&&this[HiddenObjectEffectSetting.WrongAngle]<=6
                &&this[HiddenObjectEffectSetting.WrongStrength]<=1&&this[HiddenObjectEffectSetting.PressBrightness]<=.25f;
            for(int i=7;i<=14;i++)if(i!=9)valid&=_values[i]>0&&_values[i]<=2;
            valid&=this[HiddenObjectEffectSetting.CorrectSeconds]<=.25f&&this[HiddenObjectEffectSetting.WrongSeconds]<=.25f;
            if(!valid)throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","effects","开关/幅度/倍率/正时间范围冲突，终局尾段最多.25s");
        }
        internal void AppendCanonical(StringBuilder b){foreach(float f in _values)HiddenObjectGeometry.Append(b,f);}
        #endregion
    }

    [Serializable]
    public sealed class HiddenObjectEffectOverrides
    {
        #region 编辑器面板参数
        [SerializeField] private bool[] _enabled=new bool[(int)HiddenObjectEffectSetting.Count];
        [SerializeField] private float[] _values=new float[(int)HiddenObjectEffectSetting.Count];
        [SerializeField] private bool _overrideDefinition;
        [SerializeField] private HiddenObjectItemEffectDefinition _definition;
        #endregion
        #region 内部参数
        public bool OverrideDefinition => _overrideDefinition;
        public HiddenObjectItemEffectDefinition Definition => _definition;
        #endregion
        #region 外部方法
        public bool Enabled(HiddenObjectEffectSetting key)=>_enabled[(int)key];
        public float Value(HiddenObjectEffectSetting key)=>_values[(int)key];
        public void Set(HiddenObjectEffectSetting key,bool enabled,float value){_enabled[(int)key]=enabled;_values[(int)key]=value;}
        public void SetDefinition(bool enabled,HiddenObjectItemEffectDefinition definition){_overrideDefinition=enabled;_definition=definition;}
        [HasGC] public HiddenObjectItemEffectSettings Resolve(HiddenObjectItemEffectSettings defaults,bool validate=true)
        {var result=defaults.Copy(false);for(int i=0;i<_enabled.Length;i++)if(_enabled[i])result.Set((HiddenObjectEffectSetting)i,_values[i]);if(validate)result.Validate();return result.Copy();}
        #endregion
    }

    public abstract class HiddenObjectItemEffectDefinition : EmberBaseSO
    {
        public abstract HiddenObjectItemEffectRecipe Freeze(HiddenObjectItemEffectSettings effectiveSettings);
    }
    public abstract class HiddenObjectItemEffectRecipe
    {
        public abstract string Id { get; }
        public abstract int Revision { get; }
        public abstract string ContentHash { get; }
        public abstract HiddenObjectEffectLimits Limits { get; }
        public virtual bool IsIdentity => false;
        public virtual string EnvelopeCertificate => "generic.v1";
        public virtual float CorrectDuration => .18f;
        public virtual float WrongDuration => .22f;
        public abstract IHiddenObjectItemEffect Create(HiddenObjectEffectContext context);
    }
    public interface IHiddenObjectItemEffect : IDisposable
    {
        void Reset();
        void Notify(in HiddenObjectEffectEvent effectEvent);
        HiddenObjectVisualPose Step(in HiddenObjectEffectFrame frame);
    }
    public readonly struct HiddenObjectEffectContext
    {
        public readonly int InstanceId;
        public readonly string ItemId;
        public readonly float Phase,MotionMultiplier;
        public readonly Vector2 LocalPivot;
        public readonly HiddenObjectItemEffectSettings Settings;
        public readonly HiddenObjectEffectLimits Limits;
        public readonly HiddenObjectScrollMode ScrollMode;
        public Vector2 ActiveAxes=>ScrollMode==HiddenObjectScrollMode.Both?Vector2.one:ScrollMode==HiddenObjectScrollMode.Vertical?Vector2.up:Vector2.right;
        public Vector2 AxisDirectionWorld=>ScrollMode==HiddenObjectScrollMode.Both?Vector2.zero:ScrollMode==HiddenObjectScrollMode.Vertical?Vector2.down:Vector2.right;
        public HiddenObjectEffectContext(int id,string itemId,float phase,float multiplier,Vector2 pivot,HiddenObjectItemEffectSettings settings,HiddenObjectEffectLimits limits,HiddenObjectScrollMode scrollMode=HiddenObjectScrollMode.Horizontal)
        {InstanceId=id;ItemId=itemId;Phase=phase;MotionMultiplier=multiplier;LocalPivot=pivot;Settings=settings;Limits=limits;ScrollMode=scrollMode;}
    }
    public readonly struct HiddenObjectEffectEvent
    {
        public readonly HiddenObjectEffectEventKind Kind;
        public readonly long SessionGeneration;
        public readonly int InstanceId;
        public readonly long GestureSerial,EventSerial;
        public readonly float ScaleAtEvent;
        public HiddenObjectEffectEvent(HiddenObjectEffectEventKind kind,long generation,int instance,long gesture,long serial,float scale=1)
        {Kind=kind;SessionGeneration=generation;InstanceId=instance;GestureSerial=gesture;EventSerial=serial;ScaleAtEvent=scale;}
    }
    public readonly struct HiddenObjectEffectFrame
    {
        public readonly float DeltaTime,Elapsed,NormalizedCameraSpeed,StateElapsed,MaxPressRatio;
        public readonly HiddenObjectEffectPhase Phase;
        public readonly bool Paused;
        public readonly HiddenObjectScrollMode ScrollMode;
        public readonly Vector2 ActualCameraVelocityWorld,NormalizedCameraVelocity2D;
        public HiddenObjectEffectFrame(float dt,float elapsed,float speed,HiddenObjectEffectPhase phase,float stateElapsed,bool paused=false,float maxPressRatio=1.02f)
            :this(dt,elapsed,Vector2.zero,new Vector2(speed,0),HiddenObjectScrollMode.Horizontal,phase,stateElapsed,paused,maxPressRatio){}
        public HiddenObjectEffectFrame(float dt,float elapsed,Vector2 actualVelocity,Vector2 normalizedVelocity,HiddenObjectScrollMode mode,HiddenObjectEffectPhase phase,float stateElapsed,bool paused=false,float maxPressRatio=1.02f)
        {DeltaTime=dt;Elapsed=elapsed;ActualCameraVelocityWorld=actualVelocity;NormalizedCameraVelocity2D=Vector2.ClampMagnitude(normalizedVelocity,1);ScrollMode=mode;NormalizedCameraSpeed=mode==HiddenObjectScrollMode.Vertical?-NormalizedCameraVelocity2D.y:NormalizedCameraVelocity2D.x;Phase=phase;StateElapsed=stateElapsed;Paused=paused;MaxPressRatio=maxPressRatio;}
    }
}
