using Object = UnityEngine.Object;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>在编辑器入库时审查保存的依赖与项目声明的动态边。只读，不实例化预制体。</summary>
    public static class EmberAppearanceAudit
    {
        #region 外部方法
        public static string[] Inspect(IEnumerable<Object> roots,Func<Object,IEnumerable<Object>> extra=null,
            Func<Object,string> classify=null)
        {
            var issues=new HashSet<string>();
            var stack=new HashSet<Object>();
            var paths=new HashSet<string>();
            void Visit(Object value,string parent,int depth)
            {
                if (!value) { issues.Add(parent+" → 缺失引用"); return; }
                if (depth>96) { issues.Add(parent+" → 依赖过深，未审"); return; }
                if (!stack.Add(value)) return;
                string path=AssetDatabase.GetAssetPath(value);
                string chain=parent+" → "+value.name+" ("+value.GetType().Name+")";
                void Risk(string message) => issues.Add(chain+" · "+message);
                try
                {
                    var reason=classify?.Invoke(value);
                    if (!string.IsNullOrEmpty(reason)) Risk(reason);
                    if (value is Collider or Collider2D or Rigidbody or Rigidbody2D or Joint or Joint2D or Effector2D)
                        Risk("存在物理行为");
                    if (value is MonoBehaviour or MonoScript or StateMachineBehaviour) Risk("脚本需审核行为");
                    if (value is AnimationClip clip)
                    {
                        foreach (var evt in AnimationUtility.GetAnimationEvents(clip)) Risk("动画事件 "+evt.functionName);
                        foreach (var b in AnimationUtility.GetCurveBindings(clip).Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
                            if (!typeof(Renderer).IsAssignableFrom(b.type)) Risk("动画写入 "+b.path+" "+b.propertyName);
                    }
                    if (value is GameObject go)
                    {
                        foreach (var component in go.GetComponents<Component>()) Visit(component,chain,depth+1);
                        foreach (Transform child in go.transform) Visit(child.gameObject,chain,depth+1);
                    }
                    else if (value is not (Transform or Texture or Shader or MonoScript))
                    {
                        using var data=new SerializedObject(value);
                        var it=data.GetIterator();
                        while (it.Next(true))
                        {
                            if (it.propertyType!=SerializedPropertyType.ObjectReference || it.propertyPath is
                                "m_GameObject" or "m_PrefabInstance" or "m_PrefabAsset" or "m_CorrespondingSourceObject") continue;
                            var link=it.objectReferenceValue;
                            if (link || !it.objectReferenceEntityIdValue.Equals(EntityId.None)) Visit(link,chain+"."+it.propertyPath,depth+1);
                        }
                    }
                    if (extra!=null)
                        foreach (var link in extra(value)) Visit(link,chain+" 动态",depth+1);
                    if (value is SceneAsset) Risk("场景需另提供层级和动态清单");
                    if (string.IsNullOrEmpty(path) || !paths.Add(path)) return;
                    try
                    {
                        foreach (var dependency in AssetDatabase.GetDependencies(path,false))
                        {
                            if (dependency==path || paths.Contains(dependency)) continue;
                            var all=AssetDatabase.LoadAllAssetsAtPath(dependency);
                            if (all.Length==0) Risk("缺少依赖 "+dependency);
                            foreach (var asset in all) Visit(asset,chain+" / "+dependency,depth+1);
                        }
                    }
                    finally { paths.Remove(path); }
                }
                catch (Exception ex) { Risk("无法审核 "+ex.Message); }
                finally { stack.Remove(value); }
            }
            foreach (var root in roots) Visit(root,"资源",0);
            return issues.OrderBy(s=>s,StringComparer.Ordinal).ToArray();
        }
        #endregion
    }
}
