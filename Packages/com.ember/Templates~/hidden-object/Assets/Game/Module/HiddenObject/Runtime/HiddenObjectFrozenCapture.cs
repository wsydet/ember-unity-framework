using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed partial class HiddenObjectCatalog
    {
        internal sealed class PropertySource
        {
            internal HiddenObjectCatalog catalog;internal int schema,mask;
            internal string[] tags;internal HiddenObjectTagDefinition[] definitions;internal HiddenObjectPropertyGroupDefinition[] groups;internal HiddenObjectItem[] items;
            internal bool HeaderValid()=>catalog!=null&&schema==catalog._propertySchema&&mask==catalog._similarityCategoryMask&&ReferenceEquals(tags,catalog._tags)&&ReferenceEquals(definitions,catalog._tagDefinitions)&&ReferenceEquals(groups,catalog._propertyGroups)&&ReferenceEquals(items,catalog._items);
        }
        internal PropertySource CapturePropertySource()=>new(){catalog=this,schema=_propertySchema,mask=_similarityCategoryMask,tags=_tags,definitions=_tagDefinitions,groups=_propertyGroups,items=_items};
    }
    public sealed partial class HiddenObjectPropertySnapshot
    {
        internal readonly struct FrozenItem
        {
            internal readonly string Id,Title;internal readonly Sprite Sprite;internal readonly string[] Tags;
            internal FrozenItem(HiddenObjectItem item){Id=item.Id;Title=item.Title;Sprite=item.Sprite;Tags=item.Tags.ToArray();}
        }
        private HiddenObjectCatalog.PropertySource _source;
        private string[] _definitionTokens,_groupTokens,_tagTokens;
        private FrozenItem[] _itemRows;
        private IReadOnlyDictionary<string,HiddenObjectTagDefinition> _index;
        private IReadOnlyDictionary<string,FrozenItem> _itemIndex;
        internal IReadOnlyDictionary<string,string> Labels {get;private set;}
        internal long CaptureBytesUpper {get;private set;}
        internal HiddenObjectTagDefinition Definition(string id)=>_index[id];
        internal FrozenItem Item(string id)=>_itemIndex[id];
        private HiddenObjectPropertySnapshot(int schema,HiddenObjectTagDefinition[] definitions,HiddenObjectPropertyGroupDefinition[] groups,(Sprite sprite,string signature)[] resources)
        {Schema=schema;Definitions=Array.AsReadOnly(definitions);Groups=Array.AsReadOnly(groups);_resources=resources;}
        private static long TextCost(string value)=>value==null?16:64+value.Length*12L;
        private static long DefinitionCost(HiddenObjectTagDefinition d)
        {if(d==null)return 64;long n=512+TextCost(d.Id)+TextCost(d.DisplayName)+TextCost(d.GroupId)+TextCost(d.Description)+TextCost(d.ExampleNote);foreach(string id in d.ExampleItemIds)n+=TextCost(id);return n;}
        private static long GroupCost(HiddenObjectPropertyGroupDefinition g)=>g==null?64:256+TextCost(g.Id)+TextCost(g.DisplayName)+TextCost(g.Description);
        private static void Pay(HiddenObjectLayoutLedger ledger,long cost)=>ledger?.Visit(cost,"adaptive/capture/frozen-properties");
        internal static IEnumerable<bool> CaptureSteps(HiddenObjectCatalog catalog,HiddenObjectLayoutLedger ledger,Action<HiddenObjectPropertySnapshot> complete)
        {
            var source=catalog.CapturePropertySource();int nd=source.definitions?.Length??0,ng=source.groups?.Length??0,ni=source.items?.Length??0,nt=source.tags?.Length??0;
            Pay(ledger,512+(nd+ng+ni+nt)*8L);
            if(source.schema<0||source.schema>1||(source.schema==1&&(nd>256||ng>32)))throw new HiddenObjectDiagnostic("PropertyInvalid",catalog.name,"properties/schema","Invalid property schema or capacity");
            long memory=4096+(nd+ng+ni+nt)*256L;
            void Capacity(long bytes){memory=checked(memory+bytes);if(memory>16*1024*1024)throw new HiddenObjectDiagnostic("PropertyMemoryBudget",catalog.name,"properties","Frozen source capacity exceeded");}
            Capacity(0);var dt=new string[nd];var gt=new string[ng];var tags=new string[nt];var itemRows=new FrozenItem[ni];
            for(int i=0;i<nt;i++){long cost=TextCost(source.tags[i]);Capacity(cost*2);Pay(ledger,cost);tags[i]=source.tags[i];yield return false;}
            for(int i=0;i<nd;i++){long cost=DefinitionCost(source.definitions[i]);Capacity(cost*4);Pay(ledger,cost);dt[i]=JsonUtility.ToJson(source.definitions[i]);yield return false;}
            for(int i=0;i<ng;i++){long cost=GroupCost(source.groups[i]);Capacity(cost*4);Pay(ledger,cost);gt[i]=JsonUtility.ToJson(source.groups[i]);yield return false;}
            var itemIndex=new Dictionary<string,FrozenItem>(StringComparer.Ordinal);
            for(int i=0;i<ni;i++){var item=source.items[i];if(item==null)throw new HiddenObjectDiagnostic("PropertyInvalid",catalog.name,"properties/item","Missing item");long cost=128+TextCost(item.Id)+TextCost(item.Title)+item.Tags.Sum(t=>TextCost(t));Capacity(cost*2);Pay(ledger,cost);itemRows[i]=new FrozenItem(item);itemIndex.Add(item.Id,itemRows[i]);yield return false;}
            var definitions=new HiddenObjectTagDefinition[source.schema==1?nd:nt];var groups=new List<HiddenObjectPropertyGroupDefinition>();
            for(int i=0;i<definitions.Length;i++)
            {
                if(source.schema==1){Pay(ledger,DefinitionCost(source.definitions[i]));definitions[i]=source.definitions[i]?.Copy();}
                else
                {
                    HiddenObjectTagDefinition prior=null;for(int j=0;j<nd;j++){Pay(ledger,1);if(source.definitions[j]!=null&&source.definitions[j].Id==tags[i]){prior=source.definitions[j];break;}if((j&31)==31)yield return false;}
                    var category=prior?.Category??HiddenObjectTagCategory.Other;prior??=new HiddenObjectTagDefinition(tags[i],category);Pay(ledger,DefinitionCost(prior));definitions[i]=prior.Copy(category==HiddenObjectTagCategory.Other?"":"legacy/category/"+(int)category,true);
                }
                yield return false;
            }
            if(source.schema==1)for(int i=0;i<ng;i++){Pay(ledger,GroupCost(source.groups[i]));groups.Add(source.groups[i]?.Copy());yield return false;}
            else
            {
                var categories=new SortedSet<HiddenObjectTagCategory>();foreach(var d in source.definitions??Array.Empty<HiddenObjectTagDefinition>()){Pay(ledger,1);if(d!=null&&d.Category!=HiddenObjectTagCategory.Other)categories.Add(d.Category);yield return false;}
                foreach(var category in categories){Pay(ledger,128);groups.Add(HiddenObjectPropertyGroupDefinition.Legacy(category,(source.mask&(1<<(int)category))!=0));yield return false;}
            }
            var frozenGroups=groups.ToArray();
            foreach(var step in ValidateFrozen(definitions,frozenGroups,tags,itemRows,ledger,catalog.name,source.schema==1))yield return step;
            var index=new Dictionary<string,HiddenObjectTagDefinition>(StringComparer.Ordinal);
            var resources=new List<(Sprite sprite,string signature)>();var seen=new HashSet<Sprite>();
            foreach(var d in definitions){Pay(ledger,16);index.Add(d.Id,d);if(d.Icon!=null&&seen.Add(d.Icon)){Pay(ledger,1024);resources.Add((d.Icon,HiddenObjectPropertyResources.Signature(d.Icon)));}yield return false;}
            foreach(var d in definitions)foreach(string id in d.ExampleItemIds){Pay(ledger,16);var sprite=itemIndex[id].Sprite;if(sprite!=null&&seen.Add(sprite)){Pay(ledger,1024);resources.Add((sprite,HiddenObjectPropertyResources.Signature(sprite)));}yield return false;}
            var result=new HiddenObjectPropertySnapshot(source.schema,definitions,frozenGroups,resources.ToArray()){_source=source,_definitionTokens=dt,_groupTokens=gt,_tagTokens=tags,_itemRows=itemRows,_index=new ReadOnlyDictionary<string,HiddenObjectTagDefinition>(index),_itemIndex=new ReadOnlyDictionary<string,FrozenItem>(itemIndex),CaptureBytesUpper=memory};
            IReadOnlyDictionary<string,string> labels=null;foreach(var step in LabelsSteps(definitions,frozenGroups,ledger,value=>labels=value))yield return step;result.Labels=labels;
            foreach(var step in result.VerifySourceSteps(ledger,false))yield return step;
            complete(result);
        }
        private static IEnumerable<bool> ValidateFrozen(HiddenObjectTagDefinition[] definitions,HiddenObjectPropertyGroupDefinition[] groups,string[] tags,FrozenItem[] items,HiddenObjectLayoutLedger ledger,string owner,bool projection)
        {
            void Require(bool c,string field){if(!c)throw new HiddenObjectDiagnostic("PropertyInvalid",owner,field,"Invalid frozen property configuration");}
            Require(definitions.Length<=256&&groups.Length<=32,"properties/capacity");var groupIds=new HashSet<string>(StringComparer.Ordinal);var propertyIds=new HashSet<string>(StringComparer.Ordinal);var itemIds=new HashSet<string>(items.Select(i=>i.Id),StringComparer.Ordinal);
            foreach(var g in groups){Pay(ledger,32);Require(g!=null&&!string.IsNullOrWhiteSpace(g.Id)&&g.Id.Length<=128&&groupIds.Add(g.Id)&&!string.IsNullOrWhiteSpace(g.DisplayName)&&g.DisplayName.Length<=128&&g.Description.Length<=512,"properties/groups");yield return false;}
            foreach(var d in definitions)
            {
                Pay(ledger,32);Require(d!=null&&!string.IsNullOrWhiteSpace(d.Id)&&d.Id.Length<=128&&propertyIds.Add(d.Id)&&d.HasDisplayName&&d.DisplayName.Length<=128&&d.Description.Length<=512&&d.ExampleNote.Length<=512,"properties/definitions");
                Require(d.GroupId.Length==0||groupIds.Contains(d.GroupId),"properties/group");Require(d.ExampleItemIds.Count<=4&&d.ExampleItemIds.Distinct(StringComparer.Ordinal).Count()==d.ExampleItemIds.Count&&d.ExampleItemIds.All(itemIds.Contains),"properties/examples");yield return false;
            }
            foreach(var item in items){Pay(ledger,32+item.Tags.Length);Require(item.Tags.Length<=64&&item.Tags.Distinct(StringComparer.Ordinal).Count()==item.Tags.Length&&item.Tags.All(propertyIds.Contains),"properties/item");yield return false;}
            if(projection)Require(tags.SequenceEqual(definitions.Select(d=>d.Id),StringComparer.Ordinal),"properties/tags");
        }
        internal bool HasDefinition(string id)=>_index.ContainsKey(id);
        internal bool HasItem(string id)=>_itemIndex.ContainsKey(id);
        private static IEnumerable<bool> LabelsSteps(HiddenObjectTagDefinition[] definitions,HiddenObjectPropertyGroupDefinition[] groups,HiddenObjectLayoutLedger ledger,Action<IReadOnlyDictionary<string,string>> complete)
        {
            Pay(ledger,256+(definitions.Length+groups.Length)*16L);
            var gs=groups.OrderBy(g=>g.Id,StringComparer.Ordinal).ToArray();var groupCounts=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var g in gs){groupCounts.TryGetValue(g.DisplayName,out int n);groupCounts[g.DisplayName]=n+1;yield return false;}
            bool groupCollision=groupCounts.Values.Any(n=>n>1);var gl=new Dictionary<string,string>(StringComparer.Ordinal);
            for(int i=0;i<gs.Length;i++){gl.Add(gs[i].Id,groupCollision?"分组 "+(i+1)+"："+gs[i].DisplayName:gs[i].DisplayName);yield return false;}
            var counts=new Dictionary<string,int>(StringComparer.Ordinal);foreach(var d in definitions){counts.TryGetValue(d.DisplayName,out int n);counts[d.DisplayName]=n+1;yield return false;}
            var ds=definitions.OrderBy(d=>d.Id,StringComparer.Ordinal).ToArray();var values=new string[ds.Length];var unique=new HashSet<string>(StringComparer.Ordinal);bool collision=false;
            for(int i=0;i<ds.Length;i++){var d=ds[i];values[i]=counts[d.DisplayName]>1?d.DisplayName+" · "+(gl.TryGetValue(d.GroupId,out string g)?g:"未分组"):d.DisplayName;if(!unique.Add(values[i]))collision=true;Pay(ledger,TextCost(values[i]));yield return false;}
            var labels=new Dictionary<string,string>(StringComparer.Ordinal);for(int i=0;i<ds.Length;i++){labels.Add(ds[i].Id,collision?"属性 "+(i+1)+"："+values[i]:values[i]);yield return false;}
            complete(new ReadOnlyDictionary<string,string>(labels));
        }
        internal IEnumerable<bool> VerifySourceSteps(HiddenObjectLayoutLedger ledger,bool release)
        {
            if(_source==null)yield break;
            void Require(bool condition){if(!condition)throw new HiddenObjectDiagnostic("PropertySourceChanged",_source.catalog==null?"?":_source.catalog.name,"properties/source","Source changed while freezing; no mixed snapshot may publish");}
            Require(_source.HeaderValid());for(int i=0;i<_tagTokens.Length;i++){Pay(ledger,TextCost(_source.tags[i]));Require(_tagTokens[i]==_source.tags[i]);yield return false;}
            for(int i=0;i<_definitionTokens.Length;i++){Pay(ledger,DefinitionCost(_source.definitions[i]));Require(_definitionTokens[i]==JsonUtility.ToJson(_source.definitions[i]));yield return false;}
            for(int i=0;i<_groupTokens.Length;i++){Pay(ledger,GroupCost(_source.groups[i]));Require(_groupTokens[i]==JsonUtility.ToJson(_source.groups[i]));yield return false;}
            for(int i=0;i<_itemRows.Length;i++){Pay(ledger,128);var item=_source.items[i];var old=_itemRows[i];Require(item!=null&&old.Id==item.Id&&old.Title==item.Title&&old.Sprite==item.Sprite&&old.Tags.SequenceEqual(item.Tags,StringComparer.Ordinal));yield return false;}
            foreach(var resource in _resources){Pay(ledger,1024);Require(resource.sprite!=null&&resource.signature==HiddenObjectPropertyResources.Signature(resource.sprite));yield return false;}
            Require(_source.HeaderValid());if(release){_source=null;_definitionTokens=_groupTokens=_tagTokens=null;_itemRows=null;}
        }
    }
    public sealed partial class HiddenObjectTaskPresentationPlan
    {
        internal IEnumerable<bool> VerifyResourceSteps(HiddenObjectLayoutLedger ledger)
        {
            foreach(var resource in _resources){ledger?.Visit(1024,"adaptive/capture/task-resource-verify");if(resource.sprite==null||HiddenObjectPropertyResources.Signature(resource.sprite)!=resource.signature)throw new HiddenObjectDiagnostic("TaskResourceChanged","?","task/resources","Presentation resource changed during capture");yield return false;}
        }
        private HiddenObjectTaskPresentationPlan(HiddenObjectTask task,EmberConditionPlan<HiddenObjectItem> compiled,string rule,string details,Sprite icon,bool specified,HiddenObjectTagDefinition[] properties,Dictionary<string,(string rule,string description)> labels,(Sprite sprite,string signature)[] resources)
        {_compiled=compiled;Title=task.Title;PlayerRule=rule;Details=details;Icon=icon;IsSpecifiedItem=specified;Properties=Array.AsReadOnly(properties);_labels=new ReadOnlyDictionary<string,(string rule,string description)>(labels);_resources=resources;}
        private sealed class WalkFrame {internal string id;internal int child;internal List<string> rules=new();}
        internal static IEnumerable<bool> CaptureSteps(HiddenObjectTask task,HiddenObjectPropertySnapshot frozen,EmberConditionPlan<HiddenObjectItem> compiled,HiddenObjectLayoutLedger ledger,Action<HiddenObjectTaskPresentationPlan> complete)
        {
            void Pay(long count)=>ledger?.Visit(count,"adaptive/capture/task-presentation-units");
            Pay(1024+task.Condition.Nodes.Count*256L+frozen.Definitions.Count*16L);
            var map=task.Condition.Nodes.ToDictionary(n=>n.Id,StringComparer.Ordinal);var used=new HashSet<string>(StringComparer.Ordinal);var labels=new Dictionary<string,(string rule,string description)>(StringComparer.Ordinal);
            var frames=new List<WalkFrame>{new(){id=task.Condition.Root}};string result=null;
            while(frames.Count>0)
            {
                var frame=frames[frames.Count-1];var node=map[frame.id];string rule,description="";Pay(128+node.Parameters.Count*32L+node.Children.Count*16L);
                if(node.Kind=="tag"){var p=frozen.Definition(node.Parameters.Single(v=>v.Name=="id").Text);rule=frozen.Labels[p.Id];description=p.Description;used.Add(p.Id);}
                else if(node.Kind=="item"){var item=frozen.Item(node.Parameters.Single(v=>v.Name=="id").Text);Pay(64+item.Title.Length*4L);rule="指定物品："+item.Title;}
                else
                {
                    int count=node.Kind=="not"?1:node.Children.Count;
                    if(frame.child<count){if(frames.Count>=9)throw new HiddenObjectDiagnostic("ConditionInvalid","?","task/presentation","Rule stack exceeded");frames.Add(new WalkFrame{id=node.Children[frame.child++]});yield return false;continue;}
                    Pay(128+frame.rules.Sum(r=>r.Length)*4L);rule=node.Kind=="not"?"不具备（"+frame.rules[0]+"）":"（"+string.Join(node.Kind=="and"?" 且 ":" 或 ",frame.rules)+"）";
                }
                Pay(64+(rule.Length+description.Length)*2L);labels.Add(frame.id,(rule,description));frames.RemoveAt(frames.Count-1);if(frames.Count==0)result=rule;else frames[frames.Count-1].rules.Add(rule);yield return false;
            }
            var ids=used.OrderBy(id=>id,StringComparer.Ordinal).ToArray();var properties=new HiddenObjectTagDefinition[ids.Length];var details=new string[ids.Length];
            for(int i=0;i<ids.Length;i++)
            {
                var p=frozen.Definition(ids[i]);properties[i]=p;var examples=new string[p.ExampleItemIds.Count];
                for(int n=0;n<examples.Length;n++){Pay(16);examples[n]=frozen.Item(p.ExampleItemIds[n]).Title;yield return false;}
                Pay(128+frozen.Labels[p.Id].Length*4L+p.Description.Length*4L+p.ExampleNote.Length*4L+examples.Sum(e=>e.Length)*4L);
                details[i]=frozen.Labels[p.Id]+"："+(p.Description.Length==0?"已赋予该属性即具备；未赋予即不具备。":p.Description)+(examples.Length==0?"":"\n例子，不是唯一答案："+string.Join("、",examples))+(p.ExampleNote.Length==0?"":"\n"+p.ExampleNote);Pay(64+details[i].Length*2L);yield return false;
            }
            bool specified=map.Count==1&&map[task.Condition.Root].Kind=="item";var icon=task.Icon;
            if(icon==null&&specified&&task.ShowSpecifiedItemIcon)icon=frozen.Item(map[task.Condition.Root].Parameters.Single(v=>v.Name=="id").Text).Sprite;
            if(icon==null&&map.Count==1&&map[task.Condition.Root].Kind=="tag")icon=properties[0].Icon;
            var seen=new HashSet<Sprite>();var resources=new List<(Sprite sprite,string signature)>();
            foreach(var p in properties){if(p.Icon!=null&&seen.Add(p.Icon)){Pay(1024);resources.Add((p.Icon,HiddenObjectPropertyResources.Signature(p.Icon)));}yield return false;}
            if(icon!=null&&seen.Add(icon)){Pay(1024);resources.Add((icon,HiddenObjectPropertyResources.Signature(icon)));}yield return false;
            complete(new HiddenObjectTaskPresentationPlan(task,compiled,result,string.Join("\n",details),icon,specified,properties,labels,resources.ToArray()));
        }
    }
}
