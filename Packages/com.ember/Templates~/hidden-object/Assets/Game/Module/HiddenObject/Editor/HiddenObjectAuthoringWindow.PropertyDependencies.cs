using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 编辑器面板参数
        [SerializeField] private string _propertyDependencyHash;
        [SerializeField] private bool _propertyDependencyInitialized;
        #endregion
        #region 内部参数
        private HiddenObjectPropertyReferences _propertyReferences;
        private IReadOnlyDictionary<string,string> _propertyNames,_propertyGroupNames;
        #endregion
        #region 内部方法
        private IEnumerable<Sprite> PropertyResources()
        {
            foreach(var catalog in new[]{_sourceCatalog,_draftCatalog})if(catalog!=null)
                foreach(var property in catalog.Properties)
                {
                    if(property.Icon!=null)yield return property.Icon;
                    foreach(string id in property.ExampleItemIds){var sprite=catalog.Items.FirstOrDefault(i=>i.Id==id)?.Sprite;if(sprite!=null)yield return sprite;}
                }
            foreach(var level in new[]{_sourceLevel,_draftLevel})if(level!=null)foreach(var task in level.Tasks)
            {
                if(task?.Icon!=null)yield return task.Icon;
                if(task!=null&&task.Icon==null&&task.ShowSpecifiedItemIcon&&task.Condition?.Nodes.Count==1&&task.Condition.Nodes[0].Kind=="item")
                {var id=task.Condition.Nodes[0].Parameters.FirstOrDefault(p=>p.Name=="id")?.Text;var sprite=level.Catalog?.Items.FirstOrDefault(i=>i.Id==id)?.Sprite;if(sprite!=null)yield return sprite;}
            }
        }
        private string PropertyDependencySignature()
        {
            var b=new StringBuilder();foreach(string signature in PropertyResources().Distinct().Select(HiddenObjectPropertyResources.Signature).OrderBy(s=>s,StringComparer.Ordinal))HiddenObjectPropertyResources.Append(b,signature);
            return CryptographyUtils.GetMD5(b.ToString());
        }
        private void CapturePropertyDependency(){_propertyDependencyHash=PropertyDependencySignature();_propertyDependencyInitialized=true;}
        private string PropertyDependencyConflict(bool persisted=false)
        {
            if(!_propertyDependencyInitialized)return "属性资源依赖基线缺失；请备份双方后显式采用来源";
            if(_propertyDependencyHash!=PropertyDependencySignature())return "属性图标/例子导入或原生内存已变化；草稿保留，请备份并处理后显式采用新基线";
            if(persisted&&PropertyResources().Any(s=>!EditorUtility.IsPersistent(s)||EditorUtility.IsDirty(s)||EditorUtility.IsDirty(s.texture)))return "属性图标/例子含未持久化资源；本窗口不代保存第四份资产";
            return "";
        }
        private void RequirePropertyDependency(bool persisted=false)
        {string conflict=PropertyDependencyConflict(persisted);if(conflict.Length>0)throw new InvalidOperationException(conflict);}
        private void ClearPropertyCaches(){_propertyReferences=null;_propertyNames=null;_propertyGroupNames=null;}
        private string PropertyName(string id)
        {
            _propertyNames??=_draftCatalog.GetPropertyLabels();
            return _propertyNames.TryGetValue(id,out string label)?label:id;
        }
        private string PropertyGroupName(string id)
        {_propertyGroupNames??=_draftCatalog.GetPropertyGroupLabels();return _propertyGroupNames.TryGetValue(id,out string label)?label:id;}
        private IEnumerable<HiddenObjectLevel> PropertyDraftLevels()
        {
            foreach(var window in Resources.FindObjectsOfTypeAll<HiddenObjectAuthoringWindow>())
                if(window!=null&&ReferenceEquals(window._sourceCatalog,_sourceCatalog)&&window._draftLevel!=null)yield return window._draftLevel;
        }
        private HiddenObjectPropertyReferences RefreshPropertyReferences()
            =>_propertyReferences=HiddenObjectPropertyReferences.Build(_sourceCatalog,_draftCatalog,_sourceLevel,PropertyDraftLevels(),PropertyDraftCatalogs());
        private IEnumerable<HiddenObjectCatalog> PropertyDraftCatalogs()
        {
            foreach(var window in Resources.FindObjectsOfTypeAll<HiddenObjectAuthoringWindow>())
                if(window!=null&&ReferenceEquals(window._sourceCatalog,_sourceCatalog)&&window._draftCatalog!=null)yield return window._draftCatalog;
        }
        private void EditProperties(string label,Action<HiddenObjectCatalog> action)
        {
            HiddenObjectCatalog candidate=null;
            try
            {
                RequirePropertyDependency();candidate=Instantiate(_draftCatalog);candidate.hideFlags=DRAFT_FLAGS;action(candidate);candidate.ValidatePropertyConfiguration();
                Undo.RecordObject(_draftCatalog,label);CopyContent(candidate,_draftCatalog);CapturePropertyDependency();EditorUtility.SetDirty(_draftCatalog);Dirty();
            }
            catch(Exception error){_message=error.Message;}
            finally{if(candidate!=null)DestroyImmediate(candidate);}
        }
        private void DeleteProperty(string id)
        {
            try
            {
                var uses=RefreshPropertyReferences().For(id);if(uses.Count>0){_message="属性仍被引用："+string.Join("；",uses.Select(u=>u.Location).Distinct());Selection.activeObject=uses[0].Owner;return;}
                EditProperties("删除寻物属性",c=>c.RemoveProperty(id,Array.Empty<HiddenObjectLevel>()));
                if(!_draftCatalog.Properties.Any(p=>p.Id==id))BeginProperty(null);
            }
            catch(Exception error){_message=error.Message;}
        }
        private void DeletePropertyGroup(string id)
        {
            try
            {
                var uses=RefreshPropertyReferences().GroupFor(id);if(uses.Count>0){_message="分组仍被引用："+string.Join("；",uses.Select(u=>u.Location).Distinct());Selection.activeObject=uses[0].Owner;return;}
                EditProperties("删除寻物属性组",c=>c.RemovePropertyGroup(id));
                if(!_draftCatalog.PropertyGroups.Any(g=>g.Id==id))_groupEditing=false;
            }
            catch(Exception error){_message=error.Message;}
        }
        #endregion
    }
}
