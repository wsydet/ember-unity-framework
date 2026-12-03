using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    /// <summary>具名R6迁移；不在加载时修改旧schema资产。</summary>
    internal static class HiddenObjectAdaptiveMigration
    {
        #region 外部方法
        internal static string ApplySamples()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("hidden-object身份/编辑状态无效");
            const string root="Assets/GameResource/Resources/Config/HiddenObject/";
            var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(root+"Catalog.asset");
            var levels=new[]{"c01-l01","c01-l02","c02-l01"}.Select(id=>AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(root+id+".asset")).ToArray();
            if(EditorUtility.IsDirty(catalog)||levels.Any(EditorUtility.IsDirty))throw new InvalidOperationException("源资产存在未保存草稿，拒绝覆盖");
            var clone=UnityEngine.Object.Instantiate(catalog);var copies=levels.Select(UnityEngine.Object.Instantiate).ToArray();
            clone.name=catalog.name;for(int i=0;i<copies.Length;i++)copies[i].name=levels[i].name;
            try
            {
                var recipe=HiddenObjectEffects.Freeze(clone.Effects,clone.EffectDefinition);
                foreach(var item in clone.Items)
                {
                    // Preserve identity, properties, authored angle range, and semantic size classes.
                    float shortSide=Mathf.Min(item.HitShape.VisibleBounds.width,item.HitShape.VisibleBounds.height);
                    float target=item.SizeClass==HiddenObjectSizeClass.Small?1.25f:item.SizeClass==HiddenObjectSizeClass.Medium?1.60f:2.20f;
                    var range=item.Orientation.Resolve(item.Rotation,180,HiddenObjectRotationDifficultyPolicy.AuthorRange);
                    float smallest=recipe.Limits.Capture.ScaleMin*Mathf.Min(1,recipe.Limits.PressScaleMin),low=.98f;
                    float visual=18.2f/(18*shortSide*low*smallest);
                    float core=8.2f*range.WorstCoreDenominator(recipe.Limits.Capture.RotationMax)/(18*item.HitShape.CoreSide*low*smallest);
                    float size=Mathf.Max(target/shortSide,Mathf.Max(visual,core));
                    item.ConfigureAppearance(size,item.SizeClass,new Vector2(.98f,1.15f),item.Rotation,item.SimilarityGroups.ToArray(),item.Weight);
                    HiddenObjectOutlineBaker.Bake(item,18);
                }
                for(int i=0;i<copies.Length;i++)copies[i].ConfigureAdaptive((HiddenObjectDifficulty)i);
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[]{catalog,levels[0],levels[1],levels[2]},"R6旧镜头比例与自适应布局迁移");
                EditorUtility.CopySerialized(clone,catalog);EditorUtility.SetDirty(catalog);AssetDatabase.SaveAssetIfDirty(catalog);
                for(int i=0;i<levels.Length;i++){EditorUtility.CopySerialized(copies[i],levels[i]);EditorUtility.SetDirty(levels[i]);AssetDatabase.SaveAssetIfDirty(levels[i]);}
                return "Migrated Catalog and c01-l01/c01-l02/c02-l01 only; GUID, stable IDs, properties, tasks, seeds retained";
            }
            finally{UnityEngine.Object.DestroyImmediate(clone);foreach(var c in copies)UnityEngine.Object.DestroyImmediate(c);}
        }
        #endregion
    }
}
