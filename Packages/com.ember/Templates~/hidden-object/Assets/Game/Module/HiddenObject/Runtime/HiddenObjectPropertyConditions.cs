using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;
using Ember.Core.Fsm;

namespace Game.HiddenObject
{
    /// <summary>仅构造现有tag/and/or/not表达式；匹配由Ember条件计划执行。</summary>
    public static class HiddenObjectPropertyConditions
    {
        #region 内部方法
        private static EmberConditionExpression Combine(string kind,EmberConditionExpression[] expressions)
        {
            if(expressions==null||expressions.Length==0||expressions.Any(e=>e==null))throw new ArgumentException("至少选择一个属性条件");
            if(kind=="not"&&expressions.Length!=1)throw new ArgumentException("不具备须恰好一个子条件");
            if(expressions.Length==1&&kind!="not")return Copy(expressions[0]);
            var nodes=new List<EmberConditionNode>();var children=new string[expressions.Length];
            for(int i=0;i<expressions.Length;i++)
            {string prefix="r_"+i;children[i]=prefix;Append(expressions[i],prefix,nodes);}
            nodes.Insert(0,new EmberConditionNode("r",kind,null,children));var result=new EmberConditionExpression("r",nodes.ToArray());HiddenObjectPlan.ValidateTree(result);return result;
        }
        private static void Append(EmberConditionExpression expression,string prefix,List<EmberConditionNode> output)
        {
            HiddenObjectPlan.ValidateTree(expression);var map=expression.Nodes.ToDictionary(n=>n.Id,StringComparer.Ordinal);var visited=new HashSet<string>(StringComparer.Ordinal);
            void Walk(string source,string id)
            {
                if(!visited.Add(source))throw new ArgumentException("条件树含重复引用或环");var n=map[source];var children=n.Children.Select((_,i)=>id+"_"+i).ToArray();
                output.Add(new EmberConditionNode(id,n.Kind,n.Parameters.Select(p=>new EmberConditionParameter(p.Name,p.Type,p.Number,p.Boolean,p.Text,p.Choice)).ToArray(),children));
                if(output.Count>64)throw new ArgumentException("组合条件超过64节点");for(int i=0;i<n.Children.Count;i++)Walk(n.Children[i],children[i]);
            }
            Walk(expression.Root,prefix);if(visited.Count!=map.Count)throw new ArgumentException("条件树含未连接节点");
        }
        #endregion
        #region 外部方法
        [HasGC] public static EmberConditionExpression Has(string propertyId) => HiddenObjectPlan.TagCondition(propertyId);
        [HasGC] public static EmberConditionExpression All(params EmberConditionExpression[] expressions) => Combine("and",expressions);
        [HasGC] public static EmberConditionExpression Any(params EmberConditionExpression[] expressions) => Combine("or",expressions);
        [HasGC] public static EmberConditionExpression Not(EmberConditionExpression expression) => Combine("not",new[]{expression});
        [HasGC] public static EmberConditionExpression Copy(EmberConditionExpression expression)
        { var nodes=new List<EmberConditionNode>();Append(expression,"r",nodes);var result=new EmberConditionExpression("r",nodes.ToArray());HiddenObjectPlan.ValidateTree(result);return result; }
        #endregion
    }
}
