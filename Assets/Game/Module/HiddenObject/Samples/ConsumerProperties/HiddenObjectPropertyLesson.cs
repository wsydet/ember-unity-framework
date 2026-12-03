using System;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject.Samples
{
    /// <summary>消费端纯数据样例；不导入美术、不自动修改正式目录。调用者拥有返回的非持久化目录。</summary>
    public static class HiddenObjectPropertyLesson
    {
        public const string RED="lesson/red",ROUND="lesson/round";
        #region 外部方法
        /// <summary>展示创建属性→批量增量赋予。无Sprite/认证几何，不能直接作为可玩关卡。</summary>
        [HasGC] public static HiddenObjectCatalog CreateExample()
        {
            var catalog=ScriptableObject.CreateInstance<HiddenObjectCatalog>();
            try
            {
                catalog.Configure(new[]{
                    new HiddenObjectItem("apple","红苹果",null,Array.Empty<string>(),Array.Empty<Vector2>()),
                    new HiddenObjectItem("balloon","红色圆气球",null,Array.Empty<string>(),Array.Empty<Vector2>()),
                    new HiddenObjectItem("plate","蓝色圆盘",null,Array.Empty<string>(),Array.Empty<Vector2>()),
                    new HiddenObjectItem("ribbon","红色长丝带",null,Array.Empty<string>(),Array.Empty<Vector2>())},Array.Empty<string>());
                catalog.MigrateLegacyProperties();
                catalog.RegisterPropertyGroup(new("lesson/colors","颜色","颜色可用于跨品类辨别；分组不隐含互斥。"));
                catalog.RegisterPropertyGroup(new("lesson/shapes","形状","依据消费端真实美术标注，不自动从图片猜测。"));
                catalog.RegisterProperty(new(RED,"红色","lesson/colors","主体呈红色；苹果与气球都可符合。",exampleItemIds:new[]{"apple","balloon"}));
                catalog.RegisterProperty(new(ROUND,"圆形","lesson/shapes","主体轮廓近圆；长丝带只满足红色要求。"));
                catalog.AddItemProperties(new[]{"apple","balloon","ribbon"},new[]{RED});
                catalog.AddItemProperties(new[]{"apple","balloon","plate"},new[]{ROUND});
                return catalog;
            }
            catch{if(Application.isPlaying)UnityEngine.Object.Destroy(catalog);else UnityEngine.Object.DestroyImmediate(catalog);throw;}
        }
        /// <summary>组合仍交给现有条件引擎；不同ID的苹果与气球均为正确答案。</summary>
        [HasGC] public static EmberConditionExpression RedAndRound()
            =>HiddenObjectPropertyConditions.All(HiddenObjectPropertyConditions.Has(RED),HiddenObjectPropertyConditions.Has(ROUND));
        /// <summary>否定遵循未赋予即不具备；消费端须完整标注参与规则的属性。</summary>
        [HasGC] public static EmberConditionExpression RoundButNotRed()
            =>HiddenObjectPropertyConditions.All(HiddenObjectPropertyConditions.Has(ROUND),HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has(RED)));
        #endregion
    }
}
