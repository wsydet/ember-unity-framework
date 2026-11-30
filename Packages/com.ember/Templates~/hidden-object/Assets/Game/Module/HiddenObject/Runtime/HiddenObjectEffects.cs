using System;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public static class HiddenObjectEffects
    {
        #region 内部参数
        internal static Func<HiddenObjectItemEffectDefinition,string> DependencySignature;
        #endregion
        #region 外部方法
        [HasGC] public static string DefinitionSignature(HiddenObjectItemEffectDefinition definition)
            => definition==null?"builtin":DependencySignature!=null?DependencySignature(definition):CryptographyUtils.GetMD5(JsonUtility.ToJson(definition));
        [HasGC] public static string RecipeSignature(HiddenObjectItemEffectRecipe recipe)
        {
            if(recipe==null)throw new HiddenObjectDiagnostic("EffectRecipeMissing","?","effects/recipe","Freeze不能返回null");
            if(string.IsNullOrWhiteSpace(recipe.Id)||recipe.Revision<1||string.IsNullOrWhiteSpace(recipe.ContentHash)||!recipe.Limits.Valid||!float.IsFinite(recipe.CorrectDuration)||recipe.CorrectDuration<0||recipe.CorrectDuration>.25f||!float.IsFinite(recipe.WrongDuration)||recipe.WrongDuration<0||recipe.WrongDuration>.25f)
                throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","effects/recipe","recipe身份/限额非法");
            var b=new StringBuilder(recipe.Id).Append('|').Append(recipe.Revision).Append('|').Append(recipe.ContentHash).Append('|').Append(recipe.IsIdentity).Append('|').Append(recipe.EnvelopeCertificate);
            HiddenObjectGeometry.Append(b,recipe.CorrectDuration);HiddenObjectGeometry.Append(b,recipe.WrongDuration);var l=recipe.Limits;Append(l.Capture);HiddenObjectGeometry.Append(b,l.PressScaleMin);HiddenObjectGeometry.Append(b,l.PressScaleMax);Append(l.TailExtra);
            void Append(HiddenObjectPoseLimits p){HiddenObjectGeometry.Append(b,p.TranslationMax);HiddenObjectGeometry.Append(b,p.RotationMax);HiddenObjectGeometry.Append(b,p.ScaleMin);HiddenObjectGeometry.Append(b,p.ScaleMax);}
            return CryptographyUtils.GetMD5(b.ToString());
        }
        [HasGC] public static HiddenObjectItemEffectRecipe Freeze(HiddenObjectItemEffectSettings settings,HiddenObjectItemEffectDefinition definition)
        {
            settings.Validate();HiddenObjectItemEffectRecipe recipe;
            try{recipe=!settings.Enabled||definition==null?new HiddenObjectDefaultEffectRecipe(settings):definition.Freeze(settings.Copy());}
            catch(HiddenObjectDiagnostic){throw;}
            catch(Exception e){throw new HiddenObjectDiagnostic("EffectDefinitionInvalid","?","effects/definition",e.GetType().Name+": "+e.Message);}
            RecipeSignature(recipe);return recipe;
        }
        #endregion
    }
}
