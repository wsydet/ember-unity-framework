using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectRuleTrace
    {
        public string Rule {get;}
        public string Description {get;}
        public bool? Satisfied {get;}
        internal HiddenObjectRuleTrace(string rule,string description,bool? satisfied){Rule=rule;Description=description;Satisfied=satisfied;}
    }

    /// <summary>同次Capture冻结的玩家规则、说明与图标；不读取可改Catalog。</summary>
    public sealed partial class HiddenObjectTaskPresentationPlan
    {
        #region 内部参数
        public const int SCHEMA=1;
        private readonly EmberConditionPlan<HiddenObjectItem> _compiled;
        private readonly IReadOnlyDictionary<string,(string rule,string description)> _labels;
        private readonly (Sprite sprite,string signature)[] _resources;
        public string Title {get;}
        public string PlayerRule {get;}
        public string Details {get;}
        public Sprite Icon {get;}
        public bool IsSpecifiedItem {get;}
        public IReadOnlyList<HiddenObjectTagDefinition> Properties {get;}
        #endregion
        #region 内部方法
        internal HiddenObjectTaskPresentationPlan(HiddenObjectTask task,HiddenObjectCatalog catalog,EmberConditionPlan<HiddenObjectItem> compiled)
        {
            _compiled=compiled;Title=task.Title;var map=task.Condition.Nodes.ToDictionary(n=>n.Id,StringComparer.Ordinal);
            var properties=catalog.ResolvePropertyDefinitions().ToDictionary(p=>p.Id,StringComparer.Ordinal);var used=new HashSet<string>(StringComparer.Ordinal);var propertyLabels=catalog.GetPropertyLabels();
            var labels=new Dictionary<string,(string rule,string description)>(StringComparer.Ordinal);
            string Walk(string id)
            {
                var n=map[id];string rule,description="";
                if(n.Kind=="tag")
                {var p=properties[n.Parameters.Single(v=>v.Name=="id").Text];rule=propertyLabels[p.Id];description=p.Description;used.Add(p.Id);}
                else if(n.Kind=="item")
                {var item=catalog.Items.First(i=>i.Id==n.Parameters.Single(v=>v.Name=="id").Text);rule="指定物品："+item.Title;}
                else if(n.Kind=="not")rule="不具备（"+Walk(n.Children[0])+"）";
                else rule="（"+string.Join(n.Kind=="and"?" 且 ":" 或 ",n.Children.Select(Walk))+"）";
                labels.Add(id,(rule,description));return rule;
            }
            PlayerRule=Walk(task.Condition.Root);_labels=labels;
            Properties=Array.AsReadOnly(used.OrderBy(id=>id,StringComparer.Ordinal).Select(id=>properties[id].Copy()).ToArray());
            Details=string.Join("\n",Properties.Select(p=>propertyLabels[p.Id]+"："+(p.Description.Length==0?"已赋予该属性即具备；未赋予即不具备。":p.Description)+(p.ExampleItemIds.Count==0?"":"\n例子，不是唯一答案："+string.Join("、",p.ExampleItemIds.Select(id=>catalog.Items.First(i=>i.Id==id).Title)))+(p.ExampleNote.Length==0?"":"\n"+p.ExampleNote)));
            IsSpecifiedItem=map.Count==1&&map[task.Condition.Root].Kind=="item";
            Icon=task.Icon;
            if(Icon==null&&IsSpecifiedItem&&task.ShowSpecifiedItemIcon)Icon=catalog.Items.First(i=>i.Id==map[task.Condition.Root].Parameters.Single(v=>v.Name=="id").Text).Sprite;
            if(Icon==null&&map.Count==1&&map[task.Condition.Root].Kind=="tag")Icon=Properties[0].Icon;
            var resources=Properties.Select(p=>p.Icon).Concat(new[]{Icon}).Where(s=>s!=null).Distinct().ToArray();
            _resources=resources.Select(s=>(s,HiddenObjectPropertyResources.Signature(s))).ToArray();
        }
        internal bool ResourcesValid()=>_resources.All(r=>r.sprite!=null&&HiddenObjectPropertyResources.Signature(r.sprite)==r.signature);
        internal void AppendCanonical(StringBuilder b)
        {
            b.Append("|task-presentation|").Append(SCHEMA);HiddenObjectPropertyResources.Append(b,PlayerRule);HiddenObjectPropertyResources.Append(b,Details);HiddenObjectPropertyResources.Append(b,HiddenObjectPropertyResources.Signature(Icon));
        }
        #endregion
        #region 外部方法
        public IReadOnlyList<HiddenObjectRuleTrace> Explain(HiddenObjectItem frozenItem)
        {var traces=new List<EmberConditionTrace>();_compiled.Evaluate(frozenItem,traces);return Array.AsReadOnly(traces.Select(t=>new HiddenObjectRuleTrace(_labels[t.NodeId].rule,_labels[t.NodeId].description,t.Result)).ToArray());}
        #endregion
    }
}
