using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private bool _advancedDifficulty,_keepLegacy,_showBsp,_showContours,_showTargetColors,_showDensity;
        private int _representativeView;
        private HiddenObjectGenerationJob _generationJob;
        private float _failedArea;
        private int _failedCount;
        private string _failureDetails="";
        private readonly string[] _settingNames={"实例总数","数量模式 (0固定/1干扰比例)","干扰/目标供给比例","覆盖率下限","覆盖率上限","最小实体间距","区域疏密变化","小件比例","中件比例","大件比例","大小比例容差","缩放下限","缩放上限","显式难度角度限制 (度)","干扰单种上限","最少干扰种类","重复抑制","相似干扰比例","目标跨带数","首屏目标比例","代表目标邻域干扰下限","代表目标邻域干扰上限","初始秒数","误点扣秒","任务奖励倍率","供给额外冗余","提示次数","加时次数","清除次数","单次加秒","单次清除数","候选总预算","几何边对预算","每实例角度提案K (1–8)","留白偏好强度","连续性检查 (0/1)","最大厚空矩形比例","最小窗口覆盖比","厚空块最小短边/H","连续性补救轮数","连续性格访问预算"};
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void CancelGeneration(){StopMotionPreview();_generationJob?.Dispose();_generationJob=null;_failedArea=0;_failedCount=0;_failureDetails="";EditorApplication.update-=GenerateStep;}
        private void GenerationFailed(Exception error)
        {CancelGeneration();_diagnostic=error.Message;if(error is HiddenObjectDiagnostic diagnostic){_failedArea=diagnostic.ActualArea;_failedCount=diagnostic.InstanceCount;_failureDetails=diagnostic.Details??"";}}
        private void GenerateStep()
        {
            if(_generationJob==null)return;
            if(!Allowed){CancelGeneration();_diagnostic="编辑器状态已变化，生成已取消；草稿保留。";return;}
            try
            {
                if(!_generationJob.Step(4096,4)){Repaint();return;}
                RequireEffectDependency();RequirePropertyDependency();_generationJob.Result.ValidateResources();_plan=_generationJob.Result;CancelGeneration();_preview=new HiddenObjectSession(_plan,1);_diagnostic="";
            }
            catch(Exception e){GenerationFailed(e);}
            Repaint();
        }
        private void DifficultyEditor()
        {
            EditorGUILayout.Space();EditorGUILayout.LabelField("制作端难度与搜索范围",EditorStyles.boldLabel);
            if(_draftLevel.Schema<2)
            {
                EditorGUILayout.HelpBox("旧版配置只读兼容；旧圆密度不作为v2覆盖率。先在草稿迁移并认证Sprite，再预览保存。",MessageType.Warning);
                _keepLegacy=EditorGUILayout.ToggleLeft("迁移时保留旧时间/道具/数量覆盖",_keepLegacy);
            }
            EditorGUILayout.LabelField("难度预设");
            EditorGUI.BeginChangeCheck();
            var difficulty=(HiddenObjectDifficulty)GUILayout.Toolbar(Mathf.Clamp((int)_draftLevel.Difficulty,0,2),new[]{"简单","普通","困难"});
            bool selectionChanged=EditorGUI.EndChangeCheck();bool migrate=_draftLevel.Schema<2&&GUILayout.Button("将当前草稿迁移到三档参数");
            if(selectionChanged||migrate)
            {
                var old=HiddenObjectEffectiveSettings.ResolveForEditing(_draftLevel);Undo.RecordObject(_draftLevel,"选择寻物难度");_draftLevel.ConfigureDifficulty(difficulty);
                if(old.Legacy&&_keepLegacy)foreach(var f in new[]{HiddenObjectSetting.Total,HiddenObjectSetting.InitialSeconds,HiddenObjectSetting.MisclickPenalty,HiddenObjectSetting.Hints,HiddenObjectSetting.TimeProps,HiddenObjectSetting.Clears,HiddenObjectSetting.ExtraSeconds,HiddenObjectSetting.ClearCount})_draftLevel.Overrides.Set(f,true,old[f]);
                EditorUtility.SetDirty(_draftLevel);Dirty();
            }
            using(var so=new SerializedObject(_draftLevel))
            {
                EditorGUI.BeginChangeCheck();EditorGUILayout.LabelField("卷动模式");
                var mode=so.FindProperty("_scrollMode");int nextMode=GUILayout.Toolbar(mode.intValue,new[]{"水平 H","垂直 V","双轴 Both"});if(nextMode>=0)mode.intValue=nextMode;
                EditorGUILayout.PropertyField(so.FindProperty("_region"),new GUIContent("搜索地图范围（生成时固定）"));EditorGUILayout.PropertyField(so.FindProperty("_seed"),new GUIContent("作者默认Seed"));
                EditorGUILayout.LabelField("旋转许可来源");var rotationPolicy=so.FindProperty("_rotationDifficultyPolicy");
                int nextPolicy=GUILayout.Toolbar(rotationPolicy.intValue,new[]{"采用物品作者区间","显式按难度限制"});if(nextPolicy>=0)rotationPolicy.intValue=nextPolicy;
                EditorGUILayout.PropertyField(so.FindProperty("_viewport"),new GUIContent("可玩窗口参考：H/V完整横截，Both固定world高度"),true);
                var window=so.FindProperty("_playableWindow");window.isExpanded=EditorGUILayout.Foldout(window.isExpanded,"消费UI窗口来源 / 四边留量",true);
                if(window.isExpanded)
                {
                    using(new EditorGUILayout.VerticalScope("box"))
                    {
                        var source=window.FindPropertyRelative("_source");int nextSource=GUILayout.Toolbar(source.intValue,new[]{"输入面矩形","安全区边距","消费端 Provider"});if(nextSource>=0)source.intValue=nextSource;
                        EditorGUILayout.PropertyField(window.FindPropertyRelative("_left"),new GUIContent("左侧归一边距"));EditorGUILayout.PropertyField(window.FindPropertyRelative("_right"),new GUIContent("右侧归一边距"));
                        EditorGUILayout.PropertyField(window.FindPropertyRelative("_bottom"),new GUIContent("下侧归一边距"));EditorGUILayout.PropertyField(window.FindPropertyRelative("_top"),new GUIContent("上侧归一边距"));
                        EditorGUILayout.HelpBox("边距仅用于安全区边距来源；消费端 Provider 由入口创建并绑定自己的页面输入面。",MessageType.None);
                    }
                }
                if(EditorGUI.EndChangeCheck()){so.FindProperty("_schema").intValue=4;so.ApplyModifiedProperties();Dirty();}
                if(GUILayout.Button("交换地图宽高（保持中心，显式Undo）")){var r=_draftLevel.Region;Undo.RecordObject(_draftLevel,"交换寻物地图宽高");so.FindProperty("_region").rectValue=new Rect(r.center-new Vector2(r.height,r.width)*.5f,new Vector2(r.height,r.width));so.ApplyModifiedProperties();Dirty();}
                try{EditorGUILayout.LabelField("当前有效窗口参考",_draftLevel.Viewport.ToString());}catch(Exception e){EditorGUILayout.HelpBox(e.Message,MessageType.Error);}
                EditorGUILayout.HelpBox("选择模式不会自动交换地图。ExternalProvider由消费入口提供页面工厂；窗口与地图分别配置，局中不切模式。",MessageType.None);
            }
            try
            {
                var effective=HiddenObjectEffectiveSettings.ResolveForEditing(_draftLevel);string invalid="";
                try{HiddenObjectEffectiveSettings.Resolve(_draftLevel);}catch(Exception error){invalid=error.Message;EditorGUILayout.HelpBox(invalid+"；可在下方修正或取消覆盖，修正前不能生成。",MessageType.Error);}
                EditorGUILayout.LabelField(invalid.Length==0?"有效值":"原始配置值（无效，不能用于生成）",effective.Difficulty+" · "+(effective[HiddenObjectSetting.CountMode]==0?"固定 "+effective[HiddenObjectSetting.Total]+"实例":"由供给B与干扰比例 "+effective[HiddenObjectSetting.DistractorRatio]+" 确定总数")+" · 覆盖 "+effective.Density+" · 间距 "+effective.Spacing.ToString("F3"));
                EditorGUILayout.LabelField("实际像素底线","短边32px / 完整内核20px / 间距6px；预设不自动扩图");
                if(invalid.Length==0)AreaAdvice(effective);
                _advancedDifficulty=EditorGUILayout.Foldout(_advancedDifficulty,"高级：逐项覆盖 / 最终有效值与来源",true);
                if(_advancedDifficulty)for(int i=0;i<(int)HiddenObjectSetting.Count;i++)
                {
                    var f=(HiddenObjectSetting)i;
                    if(f==HiddenObjectSetting.Rotation&&_draftLevel.RotationDifficultyPolicy==HiddenObjectRotationDifficultyPolicy.AuthorRange){EditorGUILayout.LabelField("新schema旋转：采用物品作者范围；此预设cap不生效。旧策略另显示兼容来源。");continue;}
                    bool enabled=_draftLevel.Overrides.Enabled(f);float value=enabled?_draftLevel.Overrides.Value(f):effective[f];
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        bool next=EditorGUILayout.ToggleLeft(_settingNames[i],enabled,GUILayout.Width(230));float changed=EditorGUILayout.FloatField(value,GUILayout.Width(110));
                        EditorGUILayout.LabelField(effective.Source(f)+" → "+effective[f].ToString("G6"));
                        if(next!=enabled||!changed.Equals(value)){Undo.RecordObject(_draftLevel,"寻物单项难度覆盖");_draftLevel.Overrides.Set(f,next||!changed.Equals(value),changed);EditorUtility.SetDirty(_draftLevel);Dirty();}
                    }
                }
            }
            catch(Exception e){EditorGUILayout.HelpBox(e.Message,MessageType.Error);}
            if(GUILayout.Button("认证全部 Sprite 的可见几何（仅当前物品库草稿）")) BakeAllOutlines();
        }
        private void BakeAllOutlines()
        {
            Undo.RecordObject(_draftCatalog,"认证寻物可见几何");int done=0;
            try{foreach(var item in _draftCatalog.Items){BakeDraftItem(item);done++;}_message="已认证 "+done+" 种；保存草稿后正式生效。";}
            catch(Exception e){_message="已认证 "+done+" 种；"+e.Message;}
            EditorUtility.SetDirty(_draftCatalog);Dirty();
        }
        private void AreaAdvice(HiddenObjectEffectiveSettings settings)
        {
            var region=_draftLevel.Region;if(region.height<=0||region.width<=0)return;
            int supplyFloor=1;bool exactSupply=_plan!=null;
            if(exactSupply)supplyFloor=_plan.SupplyInstances;
            else if(_draftLevel.Tasks.Count<=32&&_draftLevel.Tasks.All(t=>t.Count>0&&t.Count<=64))try
            {
                var matches=_draftLevel.Tasks.Select((t,i)=>HiddenObjectPlan.MatchingItems(_draftLevel,i).Select(item=>item.Id).ToHashSet()).ToArray();
                for(int i=0;i<matches.Length;i++){int guarantee=_draftLevel.Tasks[i].Count+Mathf.CeilToInt(_draftLevel.Tasks[i].Count*settings[HiddenObjectSetting.Redundancy]);for(int j=0;j<matches.Length;j++)if(i!=j&&matches[i].Overlaps(matches[j]))guarantee+=_draftLevel.Tasks[j].Count;supplyFloor=Mathf.Max(supplyFloor,guarantee);}
            }catch(HiddenObjectDiagnostic){EditorGUILayout.LabelField("供给条件待修正；面积建议不能作为完整清单预算。",EditorStyles.wordWrappedMiniLabel);}
            float area=0;int count=settings.Total;bool measured=false;
            if(_plan!=null){area=_plan.Density*_plan.Region.width*_plan.Region.height;count=_plan.Spawns.Count;measured=true;}
            else if(_failedArea>0){area=_failedArea;count=_failedCount;measured=true;}
            else
            {
                var pool=_draftCatalog.Items.Where(i=>_draftLevel.Pool.Contains(i.Id)&&i.GeometryCertified).ToArray();if(pool.Length==0)return;
                float MeanArea(HiddenObjectItem item)
                {
                    float a=Mathf.Max(item.ScaleRange.x,settings[HiddenObjectSetting.ScaleMin]),b=Mathf.Min(item.ScaleRange.y,settings[HiddenObjectSetting.ScaleMax]);if(item.ScaleRange.x==item.ScaleRange.y)a=b=item.ScaleRange.x;if(b<a)return 0;
                    return item.Contours.Sum(c=>Mathf.Abs(HiddenObjectGeometry.Area(c.Points)))*item.Size*item.Size*(a*a+a*b+b*b)/3;
                }
                if(settings.Legacy)area=count*pool.Sum(i=>MeanArea(i)*i.Weight)/pool.Sum(i=>i.Weight);
                else for(int c=0;c<3;c++){var items=pool.Where(i=>(int)i.SizeClass==c).ToArray();if(items.Length>0)area+=count*settings[(HiddenObjectSetting)((int)HiddenObjectSetting.SmallRatio+c)]*items.Sum(i=>MeanArea(i)*i.Weight)/items.Sum(i=>i.Weight);}
            }
            if(area<=0)return;float low=settings.Density.x,high=settings.Density.y;if(high<=0)return;
            float minWidth=area/(region.height*high),maxWidth=low>0?area/(region.height*low):float.PositiveInfinity;
            float mean=area/Mathf.Max(1,count);int minCount=Mathf.Max(supplyFloor,Mathf.CeilToInt(low*region.width*region.height/mean)),maxCount=Mathf.Min(512,Mathf.FloorToInt(high*region.width*region.height/mean));
            EditorGUILayout.LabelField(measured?"完整清单面积实测建议":"池/大小比例面积估算（需生成校验）",area.ToString("F2")+"面积 · 宽度 "+minWidth.ToString("F1")+"–"+(float.IsPositiveInfinity(maxWidth)?"∞":maxWidth.ToString("F1"))+" · 数量 "+minCount+"–"+maxCount);
            EditorGUILayout.LabelField(exactSupply?"当前Seed完整供给B="+supplyFloor:"供给必要底线≥"+supplyFloor+"；完整B需生成证明。",EditorStyles.miniLabel);
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button("将建议宽度写入草稿"))
                {
                    float width=area/(region.height*Mathf.Max(.001f,(low+high)*.5f));Undo.RecordObject(_draftLevel,"采用寻物建议宽度");using var so=new SerializedObject(_draftLevel);so.FindProperty("_region").rectValue=new Rect(region.center.x-width*.5f,region.y,width,region.height);so.ApplyModifiedProperties();Dirty();
                }
                using(new EditorGUI.DisabledScope(settings[HiddenObjectSetting.CountMode]!=0||minCount>maxCount))if(GUILayout.Button("将建议数量写入覆盖"))
                {int total=Mathf.Clamp(Mathf.RoundToInt((low+high)*.5f*region.width*region.height/mean),minCount,maxCount);Undo.RecordObject(_draftLevel,"采用寻物建议数量");_draftLevel.Overrides.Set(HiddenObjectSetting.Total,true,total);EditorUtility.SetDirty(_draftLevel);Dirty();}
            }
            EditorGUILayout.LabelField("建议不代替整关供给、点击尺寸与实际装箱校验；仅点击按钮才改草稿。",EditorStyles.wordWrappedMiniLabel);
        }
        private void DistributionControls()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                _showBsp=GUILayout.Toggle(_showBsp,"BSP软分区","Button");_showContours=GUILayout.Toggle(_showContours,"保守轮廓","Button");
                _showTargetColors=GUILayout.Toggle(_showTargetColors,"当前/未来目标","Button");_showDensity=GUILayout.Toggle(_showDensity,"区域密度","Button");
                var names=new[]{"全图"}.Concat(HiddenObjectPreviewExport.RepresentativeViews(_plan).Select(v=>v.name)).ToArray();_representativeView=Mathf.Clamp(_representativeView,0,names.Length-1);_representativeView=GUILayout.Toolbar(_representativeView,names);
            }
            var report=_plan.Report;
            EditorGUILayout.LabelField("配置 "+_plan.ContentHash+" · Plan "+_plan.PlanHash,EditorStyles.miniLabel);
            EditorGUILayout.LabelField("BSP "+report.BspNodes+"节点 / "+report.Leaves.Count+"叶 · 跨区 "+report.CrossLeafCount+" · 搜索带CV "+report.LocalCoverageCV.ToString("F3")+" / 非空 "+report.NonEmptyBandCoverageCV.ToString("F3")+" / 叶覆盖 "+report.LeafCoverageCV.ToString("F3"));
            EditorGUILayout.LabelField("点击内核 "+_plan.MinimumCorePixels.ToString("F1")+"px · 安全占位估计 "+report.SafeOccupancyEstimate.ToString("F3")+" · 供给 "+_plan.SupplyMilliseconds.ToString("F2")+"ms / 布局 "+_plan.LayoutMilliseconds.ToString("F2")+"ms");
            var distractors=_plan.Spawns.Where(s=>_plan.Tasks.All(t=>!t.MatchesItem(s.ItemIndex))).ToArray();
            var groups=_plan.Items.Where((item,index)=>_plan.Tasks.Any(t=>t.MatchesItem(index))).SelectMany(item=>item.SimilarityGroups).ToHashSet();
            float extraArea=_plan.Spawns.Sum(s=>_plan.Items[s.ItemIndex].FilledArea*s.Scale*s.Scale);float extraCoverage=extraArea/(_plan.Region.width*_plan.Region.height);
            EditorGUILayout.LabelField("完整供给B="+_plan.SupplyInstances+" · 原生非零采样覆盖估计 "+Mathf.Max(0,_plan.Density-extraCoverage).ToString("P1")+" · 填洞/滤波等保守附加 "+extraCoverage.ToString("P1"));
            EditorGUILayout.LabelField("S/M/L "+string.Join("/",Enumerable.Range(0,3).Select(c=>_plan.Spawns.Count(s=>(int)_plan.Items[s.ItemIndex].SizeClass==c)))+" · 干扰 "+distractors.Length+"件 / "+distractors.Select(s=>s.ItemIndex).Distinct().Count()+"种 · 相似 "+distractors.Count(s=>_plan.Items[s.ItemIndex].SimilarityGroups.Any(groups.Contains))+" · 最大重复 "+(distractors.Length==0?0:distractors.GroupBy(s=>s.ItemIndex).Max(g=>g.Count())));
            EditorGUILayout.LabelField("边对 "+report.EdgePairs+" · 轮次 "+report.LayoutRounds+" · 局部重排 "+report.LocalRepairs+" · 平移扫 "+report.RelaxationSweeps+" · 残余重放 "+report.RelocatedItems+" · 间距下界 "+(report.MinimumDistance==float.MaxValue?"无邻对":report.MinimumDistance.ToString("F3")));
            if(GUILayout.Button("导出当前冻结配置和全部实例（Library/HiddenObjectPreviews）"))
            {
                string root="Library/HiddenObjectPreviews/"+_plan.PlanHash;Directory.CreateDirectory(root);
                File.WriteAllText(root+"/snapshot.json",JsonUtility.ToJson(_draftLevel,true));
                File.WriteAllText(root+"/catalog.json",JsonUtility.ToJson(_draftCatalog,true));HiddenObjectPreviewExport.Export(_plan,root);
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                File.WriteAllLines(root+"/spawns.csv",new[]{"algorithm,configHash,planHash,seed,instance,item,x,y,scale,rotation,leaf"}.Concat(_plan.Spawns.Select(s=>string.Join(",",HiddenObjectPlan.ALGORITHM_VERSION,_plan.ContentHash,_plan.PlanHash,_plan.Seed,s.InstanceId,_plan.Items[s.ItemIndex].Id,s.Position.x.ToString("R",culture),s.Position.y.ToString("R",culture),s.Scale.ToString("R",culture),s.Rotation.ToString("R",culture),s.OwnerLeaf))));_message="已导出 "+root;
            }
        }
        private string InstanceDetails(int instance)
        {
            var spawn=_plan.Spawns[instance];var item=_plan.Items[spawn.ItemIndex];var shape=HiddenObjectGeometry.Transform(item,spawn.Position,spawn.Rotation,spawn.Scale);var box=HiddenObjectGeometry.Bounds(shape);float nearest=float.MaxValue;long pairs=0;
            foreach(var other in _plan.Spawns)if(other.InstanceId!=instance)
            {
                var paths=HiddenObjectGeometry.Transform(_plan.Items[other.ItemIndex],other.Position,other.Rotation,other.Scale);
                if(!HiddenObjectGeometry.BoundsNear(box,HiddenObjectGeometry.Bounds(paths),nearest))continue;
                float distance=HiddenObjectGeometry.Distance(shape,paths,ref pairs);if(distance>=0)nearest=Mathf.Min(nearest,distance);
            }
            return "实例 "+instance+" · "+item.Id+" · "+item.SizeClass+" · 叶 "+spawn.OwnerLeaf+" · scale "+spawn.Scale.ToString("F3")+" · rotation "+spawn.Rotation.ToString("F2")+" · 初始最近间距 "+(nearest==float.MaxValue?"无":nearest.ToString("F3"))+" · 同种 "+_plan.Spawns.Count(s=>s.ItemIndex==spawn.ItemIndex)+" · 相似组 "+string.Join("/",item.SimilarityGroups)+" · 匹配 "+string.Join("/",_plan.Tasks.Where(t=>t.MatchesItem(spawn.ItemIndex)).Select(t=>t.Id));
        }
        #endregion
    }

    [InitializeOnLoad]
    internal static class HiddenObjectGeometryGuard
    {
        private static readonly System.Collections.Generic.Dictionary<Sprite,(Hash128 dependency,string signature)> _signatures=new();
        internal static void ClearCache()=>_signatures.Clear();
        static HiddenObjectGeometryGuard()
        {
            HiddenObjectPlan.ResourceValidator = item =>
            {
                var sprite = item.Sprite;
                if (!sprite) return false;
                // Synchronous reimport can precede projectChanged.
                var dependency = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(sprite));
                if (!_signatures.TryGetValue(sprite, out var cached) || cached.dependency != dependency)
                    _signatures[sprite] = cached = (dependency, HiddenObjectOutlineBaker.Signature(sprite));
                return cached.signature == item.ResourceSignature;
            };
            EditorApplication.projectChanged+=()=>{_signatures.Clear();HiddenObjectPlan.NotifyResourcesChanged();};
        }
    }
}
