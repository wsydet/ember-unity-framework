using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Fsm;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private readonly HashSet<string> _propertyRuleIds=new(StringComparer.Ordinal);
        private readonly HashSet<string> _advancedPropertyTasks=new(StringComparer.Ordinal);
        private int _propertyRuleMode;
        private string _propertyRuleSearch="",_propertyTaskTitle="新的属性目标";
        private Vector2 _propertyRuleScroll;
        private bool _propertyComposerExpanded=true,_legacyTaskCreate;
        #endregion
        #region 内部方法
        private EmberConditionExpression BuildPropertyRule()
        {
            if(_propertyRuleIds.Count==0)throw new InvalidOperationException("先勾选至少一个属性");
            if(_propertyRuleIds.Any(id=>!_draftCatalog.Properties.Any(p=>p.Id==id)))throw new InvalidOperationException("属性选择已失效，请重新选择");
            var terms=_propertyRuleIds.OrderBy(id=>id,StringComparer.Ordinal).Select(HiddenObjectPropertyConditions.Has).ToArray();
            var rule=_propertyRuleMode==0?HiddenObjectPropertyConditions.All(terms):_propertyRuleMode==1?HiddenObjectPropertyConditions.Any(terms):HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Any(terms));
            HiddenObjectPlan.Conditions(_draftCatalog).Compile(rule);return rule;
        }
        private void WritePropertyCondition(SerializedProperty expression,EmberConditionExpression value)
        {
            expression.FindPropertyRelative("_root").stringValue=value.Root;var nodes=expression.FindPropertyRelative("_nodes");nodes.arraySize=value.Nodes.Count;
            for(int i=0;i<value.Nodes.Count;i++)
            {
                var target=nodes.GetArrayElementAtIndex(i);var node=value.Nodes[i];target.FindPropertyRelative("_id").stringValue=node.Id;target.FindPropertyRelative("_kind").stringValue=node.Kind;
                var children=target.FindPropertyRelative("_children");children.arraySize=node.Children.Count;for(int j=0;j<node.Children.Count;j++)children.GetArrayElementAtIndex(j).stringValue=node.Children[j];
                var parameters=target.FindPropertyRelative("_parameters");parameters.arraySize=node.Parameters.Count;
                for(int j=0;j<node.Parameters.Count;j++)
                {var p=parameters.GetArrayElementAtIndex(j);var source=node.Parameters[j];p.FindPropertyRelative("_name").stringValue=source.Name;p.FindPropertyRelative("_type").intValue=(int)source.Type;p.FindPropertyRelative("_number").floatValue=source.Number;p.FindPropertyRelative("_boolean").boolValue=source.Boolean;p.FindPropertyRelative("_text").stringValue=source.Text??"";p.FindPropertyRelative("_choice").intValue=source.Choice;}
            }
        }
        private void ApplyPropertyRule(int index)
        {
            try
            {RequirePropertyDependency();var rule=BuildPropertyRule();Undo.RecordObject(_draftLevel,"应用寻物属性组合");using var so=new SerializedObject(_draftLevel);WritePropertyCondition(so.FindProperty("_tasks").GetArrayElementAtIndex(index).FindPropertyRelative("_condition"),rule);so.ApplyModifiedProperties();CapturePropertyDependency();Dirty();}
            catch(Exception error){_message=error.Message;}
        }
        private void AddPropertyTask()
        {
            try
            {
                RequirePropertyDependency();var rule=BuildPropertyRule();if(_draftLevel.Tasks.Count>=32)throw new InvalidOperationException("最多32条任务");
                Undo.RecordObject(_draftLevel,"添加寻物属性任务");using var so=new SerializedObject(_draftLevel);var tasks=so.FindProperty("_tasks");tasks.arraySize++;
                var task=tasks.GetArrayElementAtIndex(tasks.arraySize-1);task.FindPropertyRelative("_id").stringValue="task-"+Guid.NewGuid().ToString("N").Substring(0,12);
                task.FindPropertyRelative("_title").stringValue=_propertyTaskTitle;task.FindPropertyRelative("_count").intValue=1;task.FindPropertyRelative("_reward").floatValue=4;
                task.FindPropertyRelative("_group").intValue=_draftLevel.Tasks.Count==0?0:_draftLevel.Tasks[_draftLevel.Tasks.Count-1].Group;
                task.FindPropertyRelative("_intentionalOverlap").boolValue=false;task.FindPropertyRelative("_icon").objectReferenceValue=null;task.FindPropertyRelative("_showSpecifiedItemIcon").boolValue=false;
                WritePropertyCondition(task.FindPropertyRelative("_condition"),rule);so.ApplyModifiedProperties();Dirty();
            }
            catch(Exception error){_message=error.Message;}
        }
        private void PropertyTaskComposer()
        {
            _propertyComposerExpanded=EditorGUILayout.Foldout(_propertyComposerExpanded,"属性组合出题：全部 / 任一 / 不具备",true);if(!_propertyComposerExpanded)return;
            if(_draftCatalog.PropertySchema==0){EditorGUILayout.HelpBox("先在物品库的属性页显式迁移目录；已有指定物品任务保持兼容。",MessageType.Info);return;}
            using(new EditorGUILayout.VerticalScope("box"))
            {
                _propertyRuleMode=GUILayout.Toolbar(_propertyRuleMode,new[]{"全部满足（且）","任一满足（或）","不具备所选任一属性"});
                _propertyRuleSearch=EditorGUILayout.TextField("搜索属性",_propertyRuleSearch);
                _propertyRuleScroll=EditorGUILayout.BeginScrollView(_propertyRuleScroll,GUILayout.Height(120));
                foreach(var p in _draftCatalog.Properties)
                {
                    if(_propertyRuleSearch.Length>0&&p.DisplayName.IndexOf(_propertyRuleSearch,StringComparison.OrdinalIgnoreCase)<0&&p.Id.IndexOf(_propertyRuleSearch,StringComparison.OrdinalIgnoreCase)<0)continue;
                    bool was=_propertyRuleIds.Contains(p.Id);bool next=EditorGUILayout.ToggleLeft(new GUIContent(PropertyName(p.Id),p.Description),was);if(next!=was){if(next)_propertyRuleIds.Add(p.Id);else _propertyRuleIds.Remove(p.Id);}
                }
                EditorGUILayout.EndScrollView();_propertyTaskTitle=EditorGUILayout.TextField("任务标题",_propertyTaskTitle);
                if(GUILayout.Button("清空属性选择"))_propertyRuleIds.Clear();
                using(new EditorGUI.DisabledScope(_propertyRuleIds.Count==0))if(GUILayout.Button("添加属性任务"))AddPropertyTask();
                if(_propertyRuleIds.Count>0)try
                {
                    var expression=BuildPropertyRule();var task=new HiddenObjectTask("draft-rule",_propertyTaskTitle,1,expression);var compiled=HiddenObjectPlan.Conditions(_draftCatalog).Compile(expression);
                    var presentation=new HiddenObjectTaskPresentationPlan(task,_draftCatalog,compiled);EditorGUILayout.LabelField("玩家完整规则："+presentation.PlayerRule,EditorStyles.wordWrappedLabel);
                    var matches=_draftCatalog.Items.Where(i=>_draftLevel.Pool.Contains(i.Id)&&compiled.Evaluate(i)).ToArray();EditorGUILayout.LabelField("当前池匹配："+string.Join("、",matches.Select(i=>i.Title)),EditorStyles.wordWrappedMiniLabel);
                    if(expression.Nodes.Any(n=>n.Kind=="not"))EditorGUILayout.HelpBox("不具备采用“未赋予即不具备”。请核对池中物品标注完整，避免漏标制造误判。",MessageType.Info);
                }
                catch(Exception error){EditorGUILayout.HelpBox(error.Message,MessageType.Error);}
            }
        }
        private void PropertyTaskDiagnostics(int index)
        {
            var task=_draftLevel.Tasks[index];var catalog=HiddenObjectPlan.Conditions(_draftCatalog);var compiled=catalog.Compile(task.Condition);var presentation=new HiddenObjectTaskPresentationPlan(task,_draftCatalog,compiled);
            EditorGUILayout.LabelField("玩家完整规则："+presentation.PlayerRule,EditorStyles.wordWrappedLabel);
            var pool=_draftCatalog.Items.Where(i=>_draftLevel.Pool.Contains(i.Id)).ToArray();var other=_draftLevel.Tasks.Where((_,i)=>i!=index).Select(t=>catalog.Compile(t.Condition)).ToArray();
            var leaves=HiddenObjectPropertyDiagnostics.Requirements(_draftCatalog,task.Condition);
            var nonmatching=pool.Where(i=>!compiled.Evaluate(i)).ToArray();var partial=nonmatching.Where(i=>leaves.Any(l=>l.Evaluate(i))).ToArray();
            EditorGUILayout.LabelField("当前不匹配 "+nonmatching.Length+" · 部分叶要求符合（含否定） "+partial.Length+" · 未来/其他任务目标 "+nonmatching.Count(i=>other.Any(c=>c.Evaluate(i)))+" · 全队列纯干扰 "+nonmatching.Count(i=>other.All(c=>!c.Evaluate(i))),EditorStyles.wordWrappedMiniLabel);
            if(partial.Length>0)EditorGUILayout.LabelField("部分符合但当前不匹配："+string.Join("、",partial.Select(i=>i.Title)),EditorStyles.wordWrappedMiniLabel);
        }
        #endregion
    }
}
