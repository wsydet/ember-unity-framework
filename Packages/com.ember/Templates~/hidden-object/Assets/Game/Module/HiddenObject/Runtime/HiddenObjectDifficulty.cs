using System;
using System.Collections.Generic;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectDifficulty { Easy, Normal, Hard }
    public enum HiddenObjectCountMode { FixedTotal, FromDistractorRatio }
    public enum HiddenObjectSetting
    {
        Total, CountMode, DistractorRatio, DensityMin, DensityMax, Spacing, DensityVariation,
        SmallRatio, MediumRatio, LargeRatio, MixTolerance, ScaleMin, ScaleMax, Rotation,
        RepeatCap, DistinctDistractors, RepeatPenalty, SimilarFraction, TargetBands, FirstScreenFraction,
        NeighbourMin, NeighbourMax, InitialSeconds, MisclickPenalty, RewardMultiplier, Redundancy,
        Hints, TimeProps, Clears, ExtraSeconds, ClearCount, CandidateBudget, EdgeBudget, AngleProposals, WhiteSpaceStrength, ContinuityEnabled,
        MaxThickEmptyRectFraction, MinWindowCoverageRatio, ThickEmptyMinSide, ContinuityRepairPasses, ContinuityCellBudget, Count
    }

    [Serializable]
    public sealed class HiddenObjectDifficultyOverrides
    {
        [SerializeField] private bool[] _enabled = new bool[(int)HiddenObjectSetting.Count];
        [SerializeField] private float[] _values = new float[(int)HiddenObjectSetting.Count];
        public bool Enabled(HiddenObjectSetting field) => (int)field < _enabled.Length && _enabled[(int)field];
        public float Value(HiddenObjectSetting field) => (int)field < _values.Length ? _values[(int)field] : 0;
        public void Set(HiddenObjectSetting field,bool enabled,float value)
        {Array.Resize(ref _enabled,(int)HiddenObjectSetting.Count);Array.Resize(ref _values,(int)HiddenObjectSetting.Count);_enabled[(int)field]=enabled;_values[(int)field]=value;}
    }

    /// <summary>不可变的最终制作参数。字段来源随计划冻结。</summary>
    public sealed class HiddenObjectEffectiveSettings
    {
        #region 内部参数
        private readonly float[] _values;
        private readonly string[] _sources;
        public HiddenObjectDifficulty Difficulty { get; }
        public bool Legacy { get; }
        public int PresetRevision {get;private set;}=3;
        public float this[HiddenObjectSetting key] => _values[(int)key];
        public int Total => (int)this[HiddenObjectSetting.Total];
        public float Spacing => this[HiddenObjectSetting.Spacing];
        public Vector2 Density => new(this[HiddenObjectSetting.DensityMin],this[HiddenObjectSetting.DensityMax]);
        public string Source(HiddenObjectSetting key) => _sources[(int)key];
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private HiddenObjectEffectiveSettings(HiddenObjectDifficulty difficulty,bool legacy,float[] values,string[] sources)
        {Difficulty=difficulty;Legacy=legacy;_values=(float[])values.Clone();_sources=(string[])sources.Clone();}
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [HasGC]
        public static HiddenObjectEffectiveSettings Resolve(HiddenObjectLevel level)
            => Resolve(level,true);
        /// <summary>只供制作端绘制和修正原始值，不能作为生成的有效配置。</summary>
        internal static HiddenObjectEffectiveSettings ResolveForEditing(HiddenObjectLevel level)
            => Resolve(level,false);
        private static HiddenObjectEffectiveSettings Resolve(HiddenObjectLevel level,bool validate)
        {
            var d=level.Difficulty;int tier=(int)d;if(tier<0||tier>2){if(validate)throw new HiddenObjectDiagnostic("DifficultyInvalid",level.Id,"difficulty","请选择简单/普通/困难");d=HiddenObjectDifficulty.Easy;}
            float[] v={60,0,4,.07f,.24f,.22f,.20f,.40f,.40f,.20f,.15f,.95f,1.15f,8,16,6,1,.10f,2,1,0,2,100,4,1.25f,.30f,3,2,2,25,12,46080,20000000};
            if(d==HiddenObjectDifficulty.Normal){v[0]=100;v[3]=.12f;v[4]=.36f;v[5]=.18f;v[6]=.35f;v[7]=.50f;v[8]=.35f;v[9]=.15f;v[12]=1.10f;v[13]=12;v[14]=24;v[15]=8;v[16]=.7f;v[17]=.25f;v[18]=3;v[19]=.6f;v[20]=1;v[21]=3;v[22]=90;v[23]=6;v[24]=1;v[25]=.20f;v[26]=2;v[27]=1;v[28]=1;v[29]=20;v[31]=76800;}
            if(d==HiddenObjectDifficulty.Hard){v[0]=160;v[3]=.18f;v[4]=.45f;v[5]=.15f;v[6]=.45f;v[7]=.85f;v[8]=.10f;v[9]=.05f;v[12]=1.00f;v[13]=18;v[14]=40;v[15]=10;v[16]=.4f;v[17]=.55f;v[18]=4;v[19]=.3f;v[20]=2;v[21]=5;v[22]=80;v[23]=8;v[24]=.75f;v[25]=.10f;v[26]=1;v[27]=1;v[28]=1;v[29]=15;v[31]=122880;}
            Array.Resize(ref v,(int)HiddenObjectSetting.Count);
            v[(int)HiddenObjectSetting.AngleProposals]=4;v[(int)HiddenObjectSetting.WhiteSpaceStrength]=0;v[(int)HiddenObjectSetting.ContinuityEnabled]=1;
            v[(int)HiddenObjectSetting.MaxThickEmptyRectFraction]=d==HiddenObjectDifficulty.Hard?.12f:.15f;
            v[(int)HiddenObjectSetting.MinWindowCoverageRatio]=d==HiddenObjectDifficulty.Easy?.55f:d==HiddenObjectDifficulty.Normal?.65f:.70f;
            v[(int)HiddenObjectSetting.ThickEmptyMinSide]=.16f;v[(int)HiddenObjectSetting.ContinuityRepairPasses]=3;v[(int)HiddenObjectSetting.ContinuityCellBudget]=32000000;
            bool adaptive=level.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy;
            if(adaptive)
            {
                v[0]=d==HiddenObjectDifficulty.Easy?120:d==HiddenObjectDifficulty.Normal?150:180;
                v[5]=d==HiddenObjectDifficulty.Easy?.20f:d==HiddenObjectDifficulty.Normal?.16f:.12f;
                v[7]=d==HiddenObjectDifficulty.Easy?.55f:d==HiddenObjectDifficulty.Normal?.60f:.65f;
                v[8]=d==HiddenObjectDifficulty.Easy?.35f:d==HiddenObjectDifficulty.Normal?.30f:.25f;v[9]=.10f;
                v[14]=24;v[15]=d==HiddenObjectDifficulty.Easy?8:d==HiddenObjectDifficulty.Normal?10:12;
            }
            if(level.Schema>=3)v[6]=d==HiddenObjectDifficulty.Easy?.15f:d==HiddenObjectDifficulty.Normal?.20f:.25f;
            var sources=new string[v.Length];Array.Fill(sources,"预设");bool legacy=level.Schema<2;
            void Set(HiddenObjectSetting key,float value){v[(int)key]=value;sources[(int)key]="旧版兼容";}
            if(legacy)
            {
                Set(HiddenObjectSetting.Total,level.TotalInstances);Set(HiddenObjectSetting.DensityMin,0);Set(HiddenObjectSetting.DensityMax,1);
                Set(HiddenObjectSetting.Spacing,level.Spacing);Set(HiddenObjectSetting.InitialSeconds,level.InitialSeconds);Set(HiddenObjectSetting.MisclickPenalty,level.MisclickPenalty);
                Set(HiddenObjectSetting.Redundancy,level.Redundancy);Set(HiddenObjectSetting.Hints,level.Hints);Set(HiddenObjectSetting.TimeProps,level.TimeProps);Set(HiddenObjectSetting.Clears,level.Clears);
                Set(HiddenObjectSetting.ExtraSeconds,level.ExtraSeconds);Set(HiddenObjectSetting.ClearCount,level.ClearCount);Set(HiddenObjectSetting.RewardMultiplier,1);
                Set(HiddenObjectSetting.ScaleMin,1);Set(HiddenObjectSetting.ScaleMax,1);Set(HiddenObjectSetting.Rotation,180);Set(HiddenObjectSetting.MixTolerance,1);
                Set(HiddenObjectSetting.RepeatCap,512);Set(HiddenObjectSetting.DistinctDistractors,1);Set(HiddenObjectSetting.SimilarFraction,0);
                Set(HiddenObjectSetting.ContinuityEnabled,0);Set(HiddenObjectSetting.AngleProposals,1);
                Set(HiddenObjectSetting.TargetBands,1);Set(HiddenObjectSetting.FirstScreenFraction,0);Set(HiddenObjectSetting.NeighbourMin,0);Set(HiddenObjectSetting.NeighbourMax,512);
            }
            else for(int i=0;i<v.Length;i++)if(level.Overrides.Enabled((HiddenObjectSetting)i)){v[i]=level.Overrides.Value((HiddenObjectSetting)i);sources[i]="关卡覆盖";}
            if(!validate)return new HiddenObjectEffectiveSettings(d,legacy,v,sources){PresetRevision=adaptive?4:3};
            for(int i=0;i<v.Length;i++)if(!float.IsFinite(v[i])||v[i]<0)throw new HiddenObjectDiagnostic("DifficultyInvalid",level.Id,((HiddenObjectSetting)i).ToString(),"参数须有限且非负");
            if(v[0]<1||v[0]>512||v[1]>1||v[3]>v[4]||v[4]>1||v[5]<(adaptive?.12f:Mathf.Max(.134f,6/level.Viewport.LogicalPixelsPerWorld))
                ||v[6]> .8f||v[10]>1||v[11]<=0||v[11]>v[12]||v[13]>180||v[14]<1||v[15]<1||v[17]>1||v[18]<1||v[18]>24||v[19]>1||v[20]>v[21]||v[22]<=0||v[25]>2||v[30]<1||v[31]<1||v[31]>300000||v[32]<1||v[32]>20000000)
                throw new HiddenObjectDiagnostic("DifficultyInvalid",level.Id,"difficulty/overrides","范围冲突；间距须至少6逻辑像素、总数1–512、预算受上限约束");
            if(v[(int)HiddenObjectSetting.AngleProposals]<1||v[(int)HiddenObjectSetting.AngleProposals]>8||v[(int)HiddenObjectSetting.WhiteSpaceStrength]>1||v[(int)HiddenObjectSetting.ContinuityEnabled]>1
                ||v[(int)HiddenObjectSetting.MaxThickEmptyRectFraction]>1||v[(int)HiddenObjectSetting.MinWindowCoverageRatio]>1||v[(int)HiddenObjectSetting.ThickEmptyMinSide]<=0||v[(int)HiddenObjectSetting.ThickEmptyMinSide]>1
                ||v[(int)HiddenObjectSetting.ContinuityRepairPasses]>3||v[(int)HiddenObjectSetting.ContinuityCellBudget]<1000||v[(int)HiddenObjectSetting.ContinuityCellBudget]>64000000)
                throw new HiddenObjectDiagnostic("DifficultyInvalid",level.Id,"continuity/angles","角度提案1–8、留白/连续性范围与工作预算冲突");
            foreach(var key in new[]{HiddenObjectSetting.Total,HiddenObjectSetting.CountMode,HiddenObjectSetting.RepeatCap,HiddenObjectSetting.DistinctDistractors,HiddenObjectSetting.TargetBands,HiddenObjectSetting.NeighbourMin,HiddenObjectSetting.NeighbourMax,HiddenObjectSetting.Hints,HiddenObjectSetting.TimeProps,HiddenObjectSetting.Clears,HiddenObjectSetting.ClearCount,HiddenObjectSetting.CandidateBudget,HiddenObjectSetting.EdgeBudget,HiddenObjectSetting.AngleProposals,HiddenObjectSetting.ContinuityEnabled,HiddenObjectSetting.ContinuityRepairPasses,HiddenObjectSetting.ContinuityCellBudget})
                if(v[(int)key]!=Mathf.Floor(v[(int)key]))throw new HiddenObjectDiagnostic("DifficultyInvalid",level.Id,key.ToString(),"此字段须为整数");
            if(!legacy&&Mathf.Abs(v[7]+v[8]+v[9]-1)>.001f)throw new HiddenObjectDiagnostic("SizeMixConflict",level.Id,"sizeRatios","三类比例总和须为1");
            return new HiddenObjectEffectiveSettings(d,legacy,v,sources){PresetRevision=adaptive?4:3};
        }
        #endregion
    }
}
