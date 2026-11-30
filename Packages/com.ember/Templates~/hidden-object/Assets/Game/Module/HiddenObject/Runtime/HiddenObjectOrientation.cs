using System;
using System.Collections.Generic;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectOrientationMode { Fixed, WeightedBases, Free, Range }
    public enum HiddenObjectOrientationIntent { Upright, Horizontal, Diagonal, Free, Custom }
    public enum HiddenObjectJitterBias { Centre, Uniform }
    public enum HiddenObjectRotationDifficultyPolicy { AuthorRange, LimitByDifficulty }
    public enum HiddenObjectVisualRole { SmallAccent, MainBody, Wide, Slender }

    [Serializable]
    public sealed class HiddenObjectOrientationBase
    {
        #region 编辑器面板参数
        [SerializeField] private float _angle, _weight=1, _jitterMin=-6, _jitterMax=6;
        #endregion
        #region 内部参数
        public float Angle => _angle;
        public float Weight => _weight;
        public float JitterMin => _jitterMin;
        public float JitterMax => _jitterMax;
        #endregion
        #region 外部方法
        public HiddenObjectOrientationBase(float angle,float weight=1,float jitterMin=0,float jitterMax=0)
        { _angle=angle;_weight=weight;_jitterMin=jitterMin;_jitterMax=jitterMax; }
        internal HiddenObjectOrientationBase Copy() => new(_angle,_weight,_jitterMin,_jitterMax);
        #endregion
    }

    [Serializable]
    public sealed class HiddenObjectOrientationProfile
    {
        #region 编辑器面板参数
        [SerializeField] private int _schema;
        [SerializeField] private bool _allowRandomRotation=true;
        [SerializeField] private Vector2 _rotationRange=new(-180,180);
        [SerializeField] private float _fixedAngle;
        [SerializeField] private HiddenObjectOrientationMode _mode;
        [SerializeField] private HiddenObjectOrientationIntent _intent;
        [SerializeField] private HiddenObjectJitterBias _bias;
        [SerializeField] private HiddenObjectVisualRole _role;
        [SerializeField] private float _motionMultiplier=1;
        [SerializeField] private HiddenObjectOrientationBase[] _bases=Array.Empty<HiddenObjectOrientationBase>();
        #endregion
        #region 内部参数
        [NonSerialized] private bool _frozen;
        public int Schema => _schema;
        public bool AllowRandomRotation => _allowRandomRotation;
        public Vector2 RotationRange => _rotationRange;
        public float FixedAngle => _fixedAngle;
        public HiddenObjectOrientationMode Mode => _mode;
        public HiddenObjectOrientationIntent Intent => _intent;
        public HiddenObjectJitterBias Bias => _bias;
        public HiddenObjectVisualRole VisualRole => _role;
        public float MotionMultiplier => _schema==0?1:_motionMultiplier;
        public IReadOnlyList<HiddenObjectOrientationBase> Bases => Array.AsReadOnly(_bases);
        #endregion
        #region 外部方法
        public void Configure(HiddenObjectOrientationMode mode,HiddenObjectOrientationIntent intent,HiddenObjectVisualRole role,
            HiddenObjectOrientationBase[] bases,HiddenObjectJitterBias bias=HiddenObjectJitterBias.Centre,float motionMultiplier=1)
        { if(_frozen)throw new InvalidOperationException("冻结朝向不可修改");_schema=1;_mode=mode;_intent=intent;_role=role;_bases=Array.ConvertAll(bases,b=>b.Copy());_bias=bias;_motionMultiplier=motionMultiplier; }
        public void ConfigureRange(bool allow,Vector2 range,float fixedAngle=0)
        {if(_frozen)throw new InvalidOperationException("冻结朝向不可修改");_schema=2;_mode=HiddenObjectOrientationMode.Range;_allowRandomRotation=allow;_rotationRange=range;_fixedAngle=fixedAngle;_bias=HiddenObjectJitterBias.Uniform;}
        public void ConfigureAdvanced(HiddenObjectOrientationMode mode,HiddenObjectOrientationIntent intent,HiddenObjectVisualRole role,HiddenObjectOrientationBase[] bases,HiddenObjectJitterBias bias=HiddenObjectJitterBias.Uniform,float multiplier=1)
        {Configure(mode,intent,role,bases,bias,multiplier);_schema=2;}
        internal HiddenObjectOrientationProfile Copy(bool frozen=false) => new(){_frozen=frozen,_schema=_schema,_allowRandomRotation=_allowRandomRotation,_rotationRange=_rotationRange,_fixedAngle=_fixedAngle,_mode=_mode,_intent=_intent,_bias=_bias,_role=_role,_motionMultiplier=_motionMultiplier,_bases=Array.ConvertAll(_bases,b=>b.Copy())};
        [HasGC] public HiddenObjectOrientationSnapshot Resolve(float legacyRotation,float difficultyJitter,HiddenObjectRotationDifficultyPolicy policy=HiddenObjectRotationDifficultyPolicy.AuthorRange)
        {
            if(!Enum.IsDefined(typeof(HiddenObjectRotationDifficultyPolicy),policy))throw new HiddenObjectDiagnostic("OrientationInvalid","?","rotationPolicy","未知难度旋转策略");
            bool limited=_schema<2||policy==HiddenObjectRotationDifficultyPolicy.LimitByDifficulty;
            string sourceDescription=_schema<2?"旧策略兼容 / 难度限制":limited?"作者范围 ∩ 显式难度限制":"作者范围（难度不收窄）";
            if(_schema>=2&&_mode==HiddenObjectOrientationMode.Range)
            {
                if(!float.IsFinite(_fixedAngle)||_fixedAngle < -180||_fixedAngle>180||!float.IsFinite(_rotationRange.x)||!float.IsFinite(_rotationRange.y)||_rotationRange.x < -180||_rotationRange.y>180||_rotationRange.x>_rotationRange.y||!float.IsFinite(MotionMultiplier)||MotionMultiplier<0||MotionMultiplier>1)
                    throw new HiddenObjectDiagnostic("OrientationInvalid","?","rotationRange","有限有序范围-180≤min≤max≤180；固定角也须合法");
                float lo=_allowRandomRotation?_rotationRange.x:_fixedAngle,hi=_allowRandomRotation?_rotationRange.y:_fixedAngle;
                if(limited&&_allowRandomRotation){lo=Mathf.Max(lo,-difficultyJitter);hi=Mathf.Min(hi,difficultyJitter);}
                if(lo>hi)throw new HiddenObjectDiagnostic("OrientationRangeEmpty","?","rotationRange","作者范围="+_rotationRange+" / cap="+difficultyJitter+" / "+sourceDescription);
                return new HiddenObjectOrientationSnapshot(_allowRandomRotation?HiddenObjectOrientationMode.Range:HiddenObjectOrientationMode.Fixed,HiddenObjectJitterBias.Uniform,new[]{new HiddenObjectOrientationBase(0,1,lo,hi)},_role,MotionMultiplier,_rotationRange,new Vector2(lo,hi),sourceDescription,true);
            }
            float effectiveCap=limited?difficultyJitter:180;
            HiddenObjectOrientationBase[] source=_schema==0?new[]{new HiddenObjectOrientationBase(0,1,-legacyRotation,legacyRotation)}:_bases;
            var mode=_schema==0?HiddenObjectOrientationMode.WeightedBases:_mode;
            if(source.Length<1||source.Length>8||!Enum.IsDefined(typeof(HiddenObjectOrientationMode),mode)||!float.IsFinite(difficultyJitter)||difficultyJitter<0||difficultyJitter>180
                ||!float.IsFinite(MotionMultiplier)||MotionMultiplier<0||MotionMultiplier>1)
                throw new HiddenObjectDiagnostic("OrientationInvalid","?","orientation","基准1–8、有限许可范围和motionMultiplier0–1");
            if((mode==HiddenObjectOrientationMode.Fixed||mode==HiddenObjectOrientationMode.Free)&&source.Length!=1)
                throw new HiddenObjectDiagnostic("OrientationInvalid","?","orientation/bases","Fixed与Free须一个明确策略");
            var resolved=new HiddenObjectOrientationBase[source.Length];
            for(int i=0;i<source.Length;i++)
            {
                var b=source[i];if(b==null||!float.IsFinite(b.Angle)||!float.IsFinite(b.Weight)||b.Weight<=0||!float.IsFinite(b.JitterMin)||!float.IsFinite(b.JitterMax)
                    ||b.JitterMin < -180||b.JitterMax>180||b.JitterMin>b.JitterMax)
                    throw new HiddenObjectDiagnostic("OrientationInvalid","?","orientation/bases/"+i,"角/正权重/扰动范围非法");
                float lo=mode==HiddenObjectOrientationMode.Fixed?0:Mathf.Max(-effectiveCap,b.JitterMin);
                float hi=mode==HiddenObjectOrientationMode.Fixed?0:Mathf.Min(effectiveCap,b.JitterMax);
                if(lo>hi)throw new HiddenObjectDiagnostic("OrientationRangeEmpty","?","orientation/bases/"+i,"物品许可与难度扰动无交集");
                resolved[i]=new HiddenObjectOrientationBase(mode==HiddenObjectOrientationMode.Free?0:Mathf.Repeat(b.Angle+180,360)-180,b.Weight,lo,hi);
            }
            return new HiddenObjectOrientationSnapshot(mode,_schema==0?HiddenObjectJitterBias.Uniform:_bias,resolved,_role,MotionMultiplier,default,default,sourceDescription,false);
        }
        internal void AppendCanonical(StringBuilder b)
        {
            b.Append(_allowRandomRotation).Append('|');HiddenObjectGeometry.Append(b,_rotationRange);HiddenObjectGeometry.Append(b,_fixedAngle);
            b.Append(_schema).Append('|').Append((int)_mode).Append('|').Append((int)_intent).Append('|').Append((int)_bias).Append('|').Append((int)_role).Append('|');
            HiddenObjectGeometry.Append(b,MotionMultiplier);foreach(var v in _bases){HiddenObjectGeometry.Append(b,v.Angle);HiddenObjectGeometry.Append(b,v.Weight);HiddenObjectGeometry.Append(b,v.JitterMin);HiddenObjectGeometry.Append(b,v.JitterMax);}
        }
        #endregion
    }

    public readonly struct HiddenObjectOrientationChoice
    {
        public readonly float BaseAngle,JitterAngle;
        public readonly int Choice;
        public float Rotation => BaseAngle+JitterAngle;
        internal HiddenObjectOrientationChoice(float angle,float jitter,int choice){BaseAngle=angle;JitterAngle=jitter;Choice=choice;}
    }

    public sealed class HiddenObjectOrientationSnapshot
    {
        #region 内部参数
        /// <summary>R3逐实例随机流。布局/视窗算法升版不应隐式重抽全部许可角度。</summary>
        public const uint RANDOM_STREAM_REVISION=4;
        private readonly HiddenObjectOrientationBase[] _bases;
        public Vector2 AuthorRange { get; }
        public Vector2 EffectiveRange { get; }
        public string Source { get; }
        public bool IsSimpleRange { get; }
        public bool Variable {get{foreach(var b in _bases)if(b.JitterMax>b.JitterMin)return true;return _bases.Length>1;}}
        public HiddenObjectOrientationMode Mode { get; }
        public HiddenObjectJitterBias Bias { get; }
        public HiddenObjectVisualRole VisualRole { get; }
        public float MotionMultiplier { get; }
        public IReadOnlyList<HiddenObjectOrientationBase> Bases { get; }
        #endregion
        #region 外部方法
        internal HiddenObjectOrientationSnapshot(HiddenObjectOrientationMode mode,HiddenObjectJitterBias bias,HiddenObjectOrientationBase[] bases,HiddenObjectVisualRole role,float multiplier,Vector2 authorRange=default,Vector2 effectiveRange=default,string source="旧策略兼容",bool simple=false)
        {AuthorRange=authorRange;EffectiveRange=effectiveRange;Source=source;IsSimpleRange=simple; Mode=mode;Bias=bias;_bases=bases;Bases=Array.AsReadOnly(bases);VisualRole=role;MotionMultiplier=multiplier; }
        [NoGC] public HiddenObjectOrientationChoice Sample(int seed,string stableId,int instanceId,int proposalIndex)
        {
            uint key=0x73e6f118;foreach(char c in stableId)key=HiddenObjectRandom.Mix(key^c);
            key=HiddenObjectRandom.Mix(key^HiddenObjectRandom.Mix((uint)instanceId)^HiddenObjectRandom.Mix((uint)proposalIndex+0x95af37cd)^RANDOM_STREAM_REVISION);
            var rng=new HiddenObjectRandom(seed,key);
            if(IsSimpleRange)return new HiddenObjectOrientationChoice(0,rng.Between(EffectiveRange.x,EffectiveRange.y),0);
            float total=0;foreach(var b in _bases)total+=b.Weight;float value=rng.Unit()*total;int selected=_bases.Length-1;
            for(int i=0;i<_bases.Length;i++){value-=_bases[i].Weight;if(value<0){selected=i;break;}}
            var basis=_bases[selected];float jitter=0;
            if(Mode!=HiddenObjectOrientationMode.Fixed)
            {if(Bias==HiddenObjectJitterBias.Uniform||basis.JitterMin>0||basis.JitterMax<0)jitter=rng.Between(basis.JitterMin,basis.JitterMax);else{float u=rng.Unit()+rng.Unit()-1;jitter=u<0?-u*basis.JitterMin:u*basis.JitterMax;}}
            return new HiddenObjectOrientationChoice(basis.Angle,jitter,selected);
        }
        [NoGC] public float WorstCoreDenominator(float extraAngle)
        {
            if(IsSimpleRange)return HiddenObjectMotionEnvelope.CoreDenominator((EffectiveRange.x+EffectiveRange.y)*.5f,(EffectiveRange.y-EffectiveRange.x)*.5f+extraAngle);
            float maximum=0;foreach(var b in _bases)maximum=Mathf.Max(maximum,HiddenObjectMotionEnvelope.CoreDenominator(b.Angle+(b.JitterMin+b.JitterMax)*.5f,(b.JitterMax-b.JitterMin)*.5f+extraAngle));return maximum;
        }
        [HasGC] public HiddenObjectOrientationChoice[] SampleBag(int count,int seed,string stableId)
        {
            if(count<0||count>512)throw new ArgumentOutOfRangeException(nameof(count));
            uint key=0x73e6f118;foreach(char c in stableId)key=HiddenObjectRandom.Mix(key^c);
            var rng=new HiddenObjectRandom(seed,key);var quota=new int[_bases.Length];var rem=new float[quota.Length];float total=0;foreach(var b in _bases)total+=b.Weight;
            int assigned=0;for(int i=0;i<quota.Length;i++){float value=count*_bases[i].Weight/total;quota[i]=Mathf.FloorToInt(value);rem[i]=value-quota[i];assigned+=quota[i];}
            while(assigned<count){int best=0;for(int i=1;i<rem.Length;i++)if(rem[i]>rem[best])best=i;quota[best]++;rem[best]=-1;assigned++;}
            if(count>=2&&quota.Length>=2){int nonzero=0;foreach(int q in quota)if(q>0)nonzero++;if(nonzero<2){int max=0;for(int i=1;i<quota.Length;i++)if(quota[i]>quota[max])max=i;int second=max==0?1:0;for(int i=0;i<quota.Length;i++)if(i!=max&&_bases[i].Weight>_bases[second].Weight)second=i;quota[max]--;quota[second]++;}}
            var bag=new int[count];int at=0;for(int i=0;i<quota.Length;i++)for(int n=0;n<quota[i];n++)bag[at++]=i;
            for(int i=count-1;i>0;i--){int j=rng.Range(i+1);(bag[i],bag[j])=(bag[j],bag[i]);}
            var result=new HiddenObjectOrientationChoice[count];for(int i=0;i<count;i++)
            {var b=_bases[bag[i]];float jitter;if(Mode==HiddenObjectOrientationMode.Fixed)jitter=0;else if(Bias==HiddenObjectJitterBias.Uniform||b.JitterMin>0||b.JitterMax<0)jitter=rng.Between(b.JitterMin,b.JitterMax);else{float u=rng.Unit()+rng.Unit()-1;jitter=u<0?-u*b.JitterMin:u*b.JitterMax;}result[i]=new HiddenObjectOrientationChoice(b.Angle,jitter,bag[i]);}
            return result;
        }
        #endregion
    }
}
