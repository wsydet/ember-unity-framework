using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Fsm;

namespace Game.HiddenObject.Editor
{
    /// <summary>按否定作用域提取叶要求；每个要求仍由现有Ember计划求值，不实现组合真假。</summary>
    internal static class HiddenObjectPropertyDiagnostics
    {
        internal static IReadOnlyList<EmberConditionPlan<HiddenObjectItem>> Requirements(HiddenObjectCatalog catalog,EmberConditionExpression expression)
        {
            var engine=HiddenObjectPlan.Conditions(catalog);engine.Compile(expression);
            var map=expression.Nodes.ToDictionary(n=>n.Id,StringComparer.Ordinal);
            var result=new List<EmberConditionPlan<HiddenObjectItem>>();
            void Walk(string id,bool negated)
            {
                var node=map[id];
                if(node.Kind=="not"){Walk(node.Children[0],!negated);return;}
                if(node.Children.Count>0){foreach(string child in node.Children)Walk(child,negated);return;}
                var leaf=new EmberConditionExpression(node.Id,node);
                result.Add(engine.Compile(negated?HiddenObjectPropertyConditions.Not(leaf):leaf));
            }
            Walk(expression.Root,false);return result.AsReadOnly();
        }
        internal static bool PartiallySatisfies(HiddenObjectCatalog catalog,EmberConditionExpression expression,HiddenObjectItem item)
            =>!HiddenObjectPlan.Conditions(catalog).Compile(expression).Evaluate(item)&&Requirements(catalog,expression).Any(r=>r.Evaluate(item));
    }
}
