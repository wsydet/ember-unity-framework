using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private int _libraryPanel;
        private string _propertySearch="",_assignmentSearch="",_propertyEditingId="",_propertyEditName="",_propertyEditDescription="",_propertyEditGroup="",_propertyEditNote="",_propertyCustomId="";
        private string _groupEditingId="",_groupEditName="",_groupEditDescription="",_groupCustomId="";
        private bool _propertyAdvanced,_propertyLegacyPreview,_groupEditing,_groupSimilarity,_legacyPropertyText;
        private Sprite _propertyEditIcon;
        private string[] _propertyEditExamples=Array.Empty<string>();
        private Vector2 _propertyScroll,_propertyListScroll;
        #endregion
        #region 内部方法
        private void BeginProperty(HiddenObjectTagDefinition property)
        {
            _propertyEditingId=property?.Id??"";_propertyEditName=property?.DisplayName??"";_propertyEditDescription=property?.Description??"";_propertyEditGroup=property?.GroupId??"";
            _propertyEditIcon=property?.Icon;_propertyEditExamples=property?.ExampleItemIds.ToArray()??Array.Empty<string>();_propertyEditNote=property?.ExampleNote??"";_propertyCustomId="";
        }
        private bool PropertySearchMatches(HiddenObjectTagDefinition property)
        {
            if(_propertySearch.Length==0)return true;var group=_draftCatalog.PropertyGroups.FirstOrDefault(g=>g.Id==property.GroupId);
            return new[]{property.Id,property.DisplayName,property.Description,group?.DisplayName??""}.Any(v=>v.IndexOf(_propertySearch,StringComparison.OrdinalIgnoreCase)>=0);
        }
        private string[] SelectedPropertyItemIds()
        {
            if(_selection.Count==0||_selection.Any(i=>i<0||i>=_draftCatalog.Items.Count)||_selection.Distinct().Count()!=_selection.Count)throw new InvalidOperationException("物品选择为空或已失效，未修改任何赋值");
            return _selection.Select(i=>_draftCatalog.Items[i].Id).ToArray();
        }
        private void AssignProperty(string id,bool add)
        {
            try{var items=SelectedPropertyItemIds();EditProperties(add?"批量赋予寻物属性":"批量移除寻物属性",c=>{if(add)c.AddItemProperties(items,new[]{id});else c.RemoveItemProperties(items,new[]{id});});}
            catch(Exception error){_message=error.Message;}
        }
        private void PropertyAssignmentEditor()
        {
            EditorGUILayout.LabelField("属性赋予 · 选中 "+_selection.Count+" 件",EditorStyles.boldLabel);
            if(_draftCatalog.PropertySchema==0){EditorGUILayout.HelpBox("先到“属性与赋予”显式迁移目录，再使用勾选与增量批量操作。",MessageType.Info);return;}
            _assignmentSearch=EditorGUILayout.TextField("筛选属性",_assignmentSearch);
            foreach(var property in _draftCatalog.Properties)
            {
                if(_assignmentSearch.Length>0&&property.DisplayName.IndexOf(_assignmentSearch,StringComparison.OrdinalIgnoreCase)<0&&property.Id.IndexOf(_assignmentSearch,StringComparison.OrdinalIgnoreCase)<0)continue;
                int count=_selection.Count(i=>i>=0&&i<_draftCatalog.Items.Count&&_draftCatalog.Items[i].HasProperty(property.Id));
                using(new EditorGUILayout.HorizontalScope())
                {
                    bool oldMixed=EditorGUI.showMixedValue;bool? apply=null;EditorGUI.showMixedValue=count>0&&count<_selection.Count;
                    try
                    {
                        using(new EditorGUI.DisabledScope(_selection.Count==0))
                        {bool next=EditorGUILayout.Toggle(count==_selection.Count&&count>0,GUILayout.Width(18));if(next!=(count==_selection.Count&&count>0))apply=next;}
                    }
                    finally{EditorGUI.showMixedValue=oldMixed;}
                    if(apply.HasValue){AssignProperty(property.Id,apply.Value);GUIUtility.ExitGUI();}
                    EditorGUILayout.LabelField(PropertyName(property.Id)+"  "+count+"/"+_selection.Count,EditorStyles.wordWrappedLabel);
                    if(GUILayout.Button("+",GUILayout.Width(24))){AssignProperty(property.Id,true);GUIUtility.ExitGUI();}
                    if(GUILayout.Button("−",GUILayout.Width(24))){AssignProperty(property.Id,false);GUIUtility.ExitGUI();}
                }
            }
            EditorGUILayout.HelpBox("混合标记表示部分物品具备。+ / −只增删该属性，保留其余赋值。分组不隐含互斥或继承。",MessageType.None);
        }
        private void PropertyGroupEditor()
        {
            EditorGUILayout.LabelField("属性分组",EditorStyles.boldLabel);
            if(GUILayout.Button("新建分组")){_groupEditing=true;_groupEditingId="";_groupEditName="";_groupEditDescription="";_groupCustomId="";_groupSimilarity=false;}
            var groups=_draftCatalog.PropertyGroups;int selectedGroup=GUILayout.SelectionGrid(-1,groups.Select(g=>PropertyGroupName(g.Id)).ToArray(),3);
            if(selectedGroup>=0){var group=groups[selectedGroup];_groupEditing=true;_groupEditingId=group.Id;_groupEditName=group.DisplayName;_groupEditDescription=group.Description;_groupSimilarity=group.UseForSimilarity;}
            if(!_groupEditing)return;
            using(new EditorGUILayout.VerticalScope("box"))
            {
                _groupEditName=EditorGUILayout.TextField("组名称",_groupEditName);_groupEditDescription=EditorGUILayout.TextField("组说明",_groupEditDescription);
                _groupSimilarity=EditorGUILayout.ToggleLeft("显式用于相似干扰（不改变任务真假）",_groupSimilarity);
                if(_propertyAdvanced){if(_groupEditingId.Length==0)_groupCustomId=EditorGUILayout.TextField("首次自定义稳定ID（可空）",_groupCustomId);else EditorGUILayout.SelectableLabel(_groupEditingId,EditorStyles.textField,GUILayout.Height(18));}
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button(_groupEditingId.Length==0?"创建分组":"保存组名称与说明"))
                    {
                        string id=_groupEditingId.Length>0?_groupEditingId:_groupCustomId.Length>0?_groupCustomId:"group-"+Guid.NewGuid().ToString("N").Substring(0,12);
                        var value=new HiddenObjectPropertyGroupDefinition(id,_groupEditName,_groupEditDescription,_groupSimilarity);
                        EditProperties("编辑寻物属性组",c=>{if(_groupEditingId.Length==0)c.RegisterPropertyGroup(value);else c.UpdatePropertyGroup(value);});
                        if(_draftCatalog.PropertyGroups.Any(g=>g.Id==id))_groupEditingId=id;
                    }
                    if(_groupEditingId.Length>0&&GUILayout.Button("删除空组")){DeletePropertyGroup(_groupEditingId);}
                    if(GUILayout.Button("取消编辑"))_groupEditing=false;
                }
            }
        }
        private void PropertiesEditor()
        {
            _propertyScroll=EditorGUILayout.BeginScrollView(_propertyScroll);
            EditorGUILayout.HelpBox("先创建属性，再切回浏览勾选物品；右侧按属性逐项赋予。名称可修改，稳定ID保持；保存草稿后才更新正式配置。",MessageType.Info);
            if(_draftCatalog.PropertySchema==0)
            {
                _propertyLegacyPreview=EditorGUILayout.Foldout(_propertyLegacyPreview,"预览旧目录迁移（不改ID、赋值和条件）",true);
                if(_propertyLegacyPreview)foreach(var p in _draftCatalog.Properties)EditorGUILayout.LabelField(p.Id+" → "+p.DisplayName+" / "+p.GroupId,EditorStyles.wordWrappedMiniLabel);
                if(GUILayout.Button("迁移当前物品库草稿到属性目录"))EditProperties("显式迁移寻物属性",c=>c.MigrateLegacyProperties());
                EditorGUILayout.EndScrollView();return;
            }
            _propertyAdvanced=EditorGUILayout.Foldout(_propertyAdvanced,"高级：稳定ID / 兼容信息",true);PropertyGroupEditor();
            using(new EditorGUILayout.HorizontalScope())
            {_propertySearch=EditorGUILayout.TextField("搜索名称 / 组 / 说明",_propertySearch);if(GUILayout.Button("新建属性",GUILayout.Width(90)))BeginProperty(null);}
            if(GUILayout.Button("刷新项目与草稿引用")){try{RefreshPropertyReferences();_message="已刷新同物品库项目关卡与制作草稿引用。";}catch(Exception error){_message=error.Message;}}
            _propertyListScroll=EditorGUILayout.BeginScrollView(_propertyListScroll,GUILayout.Height(Mathf.Clamp(position.height*.2f,110,200)));
            foreach(var p in _draftCatalog.Properties.Where(PropertySearchMatches))
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Toggle(_propertyEditingId==p.Id,PropertyName(p.Id),"Button")){if(_propertyEditingId!=p.Id)BeginProperty(p);}
                    int assigned=_draftCatalog.Items.Count(i=>i.HasProperty(p.Id));EditorGUILayout.LabelField("物品 "+assigned+(_propertyReferences==null?" · 引用待刷新":" · 任务 "+_propertyReferences.For(p.Id).Where(u=>u.Owner is HiddenObjectLevel).Select(u=>u.Location).Distinct().Count()),GUILayout.Width(135));
                    if(GUILayout.Button("删除",GUILayout.Width(48))){DeleteProperty(p.Id);GUIUtility.ExitGUI();}
                }
            }
            EditorGUILayout.EndScrollView();
            using(new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.LabelField(_propertyEditingId.Length==0?"新属性（尚未创建）":"编辑属性",EditorStyles.boldLabel);
                _propertyEditName=EditorGUILayout.TextField("属性名称",_propertyEditName);_propertyEditDescription=EditorGUILayout.TextField("说明",_propertyEditDescription);
                EditorGUILayout.LabelField("所属分组");
                if(GUILayout.Toggle(_propertyEditGroup.Length==0,"无分组","Button"))_propertyEditGroup="";
                foreach(var g in _draftCatalog.PropertyGroups)if(GUILayout.Toggle(_propertyEditGroup==g.Id,PropertyGroupName(g.Id),"Button"))_propertyEditGroup=g.Id;
                _propertyEditIcon=(Sprite)EditorGUILayout.ObjectField("图标（可空，不代表唯一答案）",_propertyEditIcon,typeof(Sprite),false);
                EditorGUILayout.LabelField("教学例子，不是唯一答案："+string.Join("、",_propertyEditExamples.Select(id=>_draftCatalog.Items.FirstOrDefault(i=>i.Id==id)?.Title??id)),EditorStyles.wordWrappedMiniLabel);
                if(GUILayout.Button("用已选物品作为例子（最多4件）")){try{var ids=SelectedPropertyItemIds();if(ids.Length>4)throw new InvalidOperationException("教学例子最多4件，请重新选择");_propertyEditExamples=ids;}catch(Exception e){_message=e.Message;}}
                if(GUILayout.Button("清空教学例子"))_propertyEditExamples=Array.Empty<string>();
                _propertyEditNote=EditorGUILayout.TextField("例子补充说明",_propertyEditNote);
                if(_propertyAdvanced){if(_propertyEditingId.Length==0)_propertyCustomId=EditorGUILayout.TextField("首次自定义稳定ID（可空）",_propertyCustomId);else EditorGUILayout.SelectableLabel(_propertyEditingId,EditorStyles.textField,GUILayout.Height(18));}
                using(new EditorGUILayout.HorizontalScope())
                {
                    using(new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_propertyEditName)))if(GUILayout.Button(_propertyEditingId.Length==0?"创建属性":"保存属性名称与说明"))
                    {
                        string id=_propertyEditingId.Length>0?_propertyEditingId:_propertyCustomId.Length>0?_propertyCustomId:"property-"+Guid.NewGuid().ToString("N").Substring(0,12);
                        var value=new HiddenObjectTagDefinition(id,_propertyEditName,_propertyEditGroup,_propertyEditDescription,_propertyEditIcon,_propertyEditExamples,_propertyEditNote);
                        EditProperties("编辑寻物属性",c=>{if(_propertyEditingId.Length==0)c.RegisterProperty(value);else c.UpdatePropertyMetadata(value);});
                        if(_draftCatalog.Properties.Any(p=>p.Id==id))_propertyEditingId=id;
                    }
                    if(GUILayout.Button("取消编辑"))BeginProperty(null);
                }
            }
            string conflict=PropertyDependencyConflict();if(conflict.Length>0)
            {
                EditorGUILayout.HelpBox(conflict,MessageType.Warning);
                if(GUILayout.Button("备份三草稿后采用当前属性资源依赖")){BackupForConflict();CapturePropertyDependency();Changed();}
            }
            EditorGUILayout.EndScrollView();
        }
        #endregion
    }
}
