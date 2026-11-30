using System;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectItemEffectDefinition _effectDependencyDefinition;
        [SerializeField] private string _effectDependencyHash;
        #endregion
        #region 内部参数
        private bool _advancedEffects;
        private static readonly string[] EFFECT_NAMES={"启用全部","拖动轻摆","按压反馈","正确尾段","错误反馈","最大拖动角度","最大world位移","跟随时间常数","回正时间常数","按压倍率","按下秒数","释放秒数","取消秒数","正确尾段秒数","错误反馈秒数","错误位移","错误角度","错误颜色强度","按压亮度"};
        private HiddenObjectItemEffectDefinition CurrentDefinition=>_draftLevel!=null&&_draftLevel.EffectOverrides.OverrideDefinition?_draftLevel.EffectOverrides.Definition:_draftCatalog?.EffectDefinition;
        #endregion
        #region 内部方法
        private void CaptureEffectDependency()
        {_effectDependencyDefinition=CurrentDefinition;_effectDependencyHash=HiddenObjectEffects.DefinitionSignature(_effectDependencyDefinition);}
        private string EffectDependencyConflict(bool persisted=false)
        {
            if(string.IsNullOrEmpty(_effectDependencyHash))CaptureEffectDependency();
            var definition=CurrentDefinition;
            if(definition!=_effectDependencyDefinition||HiddenObjectEffects.DefinitionSignature(definition)!=_effectDependencyHash)return "效果依赖磁盘/序列化内存已变化；保留三草稿，备份并处理依赖后显式采用新基线";
            if(persisted&&definition!=null)
            {
                string path=AssetDatabase.GetAssetPath(definition);
                if(string.IsNullOrEmpty(path)||EditorUtility.IsDirty(definition)||MemoryHash(definition)!=DiskMemoryHash(path,definition.GetType()))return "自定义效果资产尚未持久化；请在其Inspector正常保存。本窗口不保存第四份资产";
            }
            return "";
        }
        private void RequireEffectDependency(bool persisted=false)
        {string conflict=EffectDependencyConflict(persisted);if(conflict.Length>0)throw new InvalidOperationException(conflict);}
        private void EffectsEditor()
        {
            EditorGUILayout.Space();EditorGUILayout.LabelField("物品动效",EditorStyles.boldLabel);
            using(var so=new SerializedObject(_draftCatalog))
            {
                EditorGUI.BeginChangeCheck();var previous=CurrentDefinition;
                EditorGUILayout.PropertyField(so.FindProperty("_effectDefinition"),new GUIContent("Catalog自定义效果（空=默认）"));
                var values=so.FindProperty("_effects").FindPropertyRelative("_values");
                for(int i=0;i<=4;i++)values.GetArrayElementAtIndex(i).floatValue=EditorGUILayout.Toggle(EFFECT_NAMES[i],values.GetArrayElementAtIndex(i).floatValue>.5f)?1:0;
                _advancedEffects=EditorGUILayout.Foldout(_advancedEffects,"默认参数 / 关卡逐项覆盖与来源",true);
                if(_advancedEffects)for(int i=5;i<values.arraySize;i++)EditorGUILayout.PropertyField(values.GetArrayElementAtIndex(i),new GUIContent(EFFECT_NAMES[i]));
                if(EditorGUI.EndChangeCheck()){so.ApplyModifiedProperties();if(previous!=CurrentDefinition)CaptureEffectDependency();Dirty();}
            }
            bool overrideDefinition=_draftLevel.EffectOverrides.OverrideDefinition;
            var definition=_draftLevel.EffectOverrides.Definition;
            bool next=EditorGUILayout.Toggle("关卡覆盖效果定义",overrideDefinition);
            var selected=(HiddenObjectItemEffectDefinition)EditorGUILayout.ObjectField("关卡效果资产",definition,typeof(HiddenObjectItemEffectDefinition),false);
            if(next!=overrideDefinition||selected!=definition){Undo.RecordObject(_draftLevel,"关卡效果定义");_draftLevel.EffectOverrides.SetDefinition(next,selected);CaptureEffectDependency();Dirty();}
            var effective=_draftLevel.EffectOverrides.Resolve(_draftCatalog.Effects,false);
            if(_advancedEffects)for(int i=0;i<(int)HiddenObjectEffectSetting.Count;i++)
            {
                var key=(HiddenObjectEffectSetting)i;bool enabled=_draftLevel.EffectOverrides.Enabled(key);float value=enabled?_draftLevel.EffectOverrides.Value(key):effective[key];
                using(new EditorGUILayout.HorizontalScope())
                {
                    bool changed=EditorGUILayout.ToggleLeft(EFFECT_NAMES[i],enabled,GUILayout.Width(165));float number=EditorGUILayout.FloatField(value,GUILayout.Width(90));
                    EditorGUILayout.LabelField((enabled?"关卡覆盖":"Catalog默认")+" → "+effective[key].ToString("G6"));
                    if(changed!=enabled||number!=value){Undo.RecordObject(_draftLevel,"关卡效果参数");_draftLevel.EffectOverrides.Set(key,changed||number!=value,number);Dirty();}
                }
            }
            EditorGUILayout.HelpBox("自定义资产在其Inspector维护；本窗口只引用/冻结，不代保存。动态预演使用与正式世界相同的driver、world矩阵与alpha精筛。",MessageType.None);
            try
            {
                var recipe=HiddenObjectEffects.Freeze(effective,CurrentDefinition);var limits=recipe.Limits;
                EditorGUILayout.LabelField(recipe.Id+" / r"+recipe.Revision+" · "+recipe.EnvelopeCertificate);
                EditorGUILayout.LabelField("world位移≤"+limits.Capture.TranslationMax+" · delta角≤"+limits.Capture.RotationMax+" · press≤"+limits.PressScaleMax+"；生成时逐实例冻结padding");
                string conflict=EffectDependencyConflict();if(conflict.Length>0)
                {EditorGUILayout.HelpBox(conflict,MessageType.Warning);if(GUILayout.Button("备份三草稿后采用当前效果依赖")){BackupForConflict();CaptureEffectDependency();Changed();}}
            }
            catch(Exception error){EditorGUILayout.HelpBox(error.Message+"；参数可继续编辑，修正前不能生成。",MessageType.Error);}
        }
        #endregion
    }
}
