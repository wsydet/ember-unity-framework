using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private bool _advancedOrientation;
        #endregion
        #region 内部方法
        private void OrientationEditor(int index)
        {
            var item=_draftCatalog.Items[index];var profile=item.Orientation;
            EditorGUILayout.LabelField("逐物品旋转",EditorStyles.boldLabel);
            if(profile.Schema<2)
            {
                EditorGUILayout.HelpBox("旧策略兼容：原难度夹限继续保留。显式迁移后才采用作者范围；读取不写源。",MessageType.Info);
                var basis=profile.Bases;
                if(basis.Count<=1&&GUILayout.Button("转为简单范围（预览差异，Undo可撤销）"))
                {
                    var range=profile.Schema==0?new Vector2(-item.Rotation,item.Rotation):basis.Count==0?Vector2.zero:new Vector2(basis[0].Angle+basis[0].JitterMin,basis[0].Angle+basis[0].JitterMax);
                    Undo.RecordObject(_draftCatalog,"迁移物品旋转范围");profile.ConfigureRange(profile.Mode!=HiddenObjectOrientationMode.Fixed,range,basis.Count==0?0:basis[0].Angle);Dirty();
                }
                if(basis.Count>1&&GUILayout.Button("保留不连续许可，迁移为高级策略"))
                {Undo.RecordObject(_draftCatalog,"迁移高级旋转");profile.ConfigureAdvanced(profile.Mode,profile.Intent,profile.VisualRole,basis.Select(b=>new HiddenObjectOrientationBase(b.Angle,b.Weight,b.JitterMin,b.JitterMax)).ToArray(),profile.Bias,profile.MotionMultiplier);Dirty();}
            }
            if(profile.Schema>=2&&profile.Mode==HiddenObjectOrientationMode.Range)
            {
                using var so=new SerializedObject(_draftCatalog);var property=so.FindProperty("_items").GetArrayElementAtIndex(index).FindPropertyRelative("_orientation");EditorGUI.BeginChangeCheck();
                EditorGUILayout.PropertyField(property.FindPropertyRelative("_allowRandomRotation"),new GUIContent("允许随机旋转（每实例独立）"));
                if(profile.AllowRandomRotation)EditorGUILayout.PropertyField(property.FindPropertyRelative("_rotationRange"),new GUIContent("作者连续角度区间"));
                else EditorGUILayout.PropertyField(property.FindPropertyRelative("_fixedAngle"),new GUIContent("固定角度"));
                if(EditorGUI.EndChangeCheck()){so.ApplyModifiedProperties();Dirty();}
            }
            else if(profile.Schema>=2)EditorGUILayout.LabelField("高级：语义基准 / 权重 / 扰动，在下方详情维护");
            if(GUILayout.Button("改用简单全角度范围 [-180,180]（替代原策略）"))
            {Undo.RecordObject(_draftCatalog,"显式替代为完整旋转范围");profile.ConfigureRange(true,new Vector2(-180,180));Dirty();}
            _advancedOrientation=EditorGUILayout.Foldout(_advancedOrientation,"有效区间 / 形体与高级策略",true);
            try
            {
                var settings=HiddenObjectEffectiveSettings.ResolveForEditing(_draftLevel);var resolved=profile.Resolve(item.Rotation,settings[HiddenObjectSetting.Rotation],_draftLevel.RotationDifficultyPolicy);
                EditorGUILayout.LabelField(resolved.Source);
                EditorGUILayout.LabelField(resolved.IsSimpleRange?"作者 "+resolved.AuthorRange+" → 有效 "+resolved.EffectiveRange:string.Join(" / ",resolved.Bases.Select(b=>"base "+b.Angle+" + ["+b.JitterMin+","+b.JitterMax+"]")));
                if(_plan!=null)
                {var angles=_plan.Spawns.Where(s=>_plan.Items[s.ItemIndex].Id==item.Id).Select(s=>"#"+s.InstanceId+" "+s.Rotation.ToString("F1")+"° (提案"+s.SelectedProposal+")");EditorGUILayout.LabelField("同ID实际实例："+string.Join("，",angles),EditorStyles.wordWrappedMiniLabel);}
                if(_advancedOrientation)EditorGUILayout.HelpBox("简单区间均匀连续采样；高级基准独立按权重选取。首提案不可行时才尝试有限后续提案，最终接收受几何筛选影响。",MessageType.None);
            }
            catch(Exception error){EditorGUILayout.HelpBox(error.Message+"；草稿保留可继续修正。",MessageType.Error);}
        }
        #endregion
    }
}
