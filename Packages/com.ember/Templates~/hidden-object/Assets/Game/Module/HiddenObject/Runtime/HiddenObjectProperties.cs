using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public sealed class HiddenObjectPropertyGroupDefinition
    {
        #region 编辑器面板参数
        [SerializeField] private string _id, _displayName, _description;
        [SerializeField] private bool _useForSimilarity;
        [SerializeField, HideInInspector] private HiddenObjectTagCategory _legacyCategory;
        #endregion
        #region 内部参数
        public string Id => _id;
        public string DisplayName => _displayName;
        public string Description => _description ?? "";
        public bool UseForSimilarity => _useForSimilarity;
        internal HiddenObjectTagCategory LegacyCategory => _legacyCategory;
        #endregion
        #region 外部方法
        public HiddenObjectPropertyGroupDefinition(string id,string displayName,string description="",bool useForSimilarity=false)
        { _id=id;_displayName=displayName;_description=description;_useForSimilarity=useForSimilarity; }
        internal HiddenObjectPropertyGroupDefinition Copy() => new(_id,_displayName,_description,_useForSimilarity){_legacyCategory=_legacyCategory};
        internal HiddenObjectPropertyGroupDefinition WithMetadata(string displayName,string description,bool similarity)
            => new(_id,displayName,description,similarity){_legacyCategory=_legacyCategory};
        internal static HiddenObjectPropertyGroupDefinition Legacy(HiddenObjectTagCategory category,bool similar)
            => new("legacy/category/"+(int)category,category.ToString(),"旧分类的显式迁移；分组不参与真假判定。",similar){_legacyCategory=category};
        #endregion
    }

    [Serializable]
    public sealed class HiddenObjectTagDefinition
    {
        #region 编辑器面板参数
        [SerializeField] private string _id;
        [SerializeField] private HiddenObjectTagCategory _category;
        [SerializeField] private string _displayName, _groupId, _description;
        [SerializeField] private Sprite _icon;
        [SerializeField] private string[] _exampleItemIds=Array.Empty<string>();
        [SerializeField] private string _exampleNote;
        #endregion
        #region 内部参数
        public string Id => _id;
        public HiddenObjectTagCategory Category => _category;
        public string DisplayName => string.IsNullOrWhiteSpace(_displayName)?_id:_displayName;
        public string GroupId => _groupId ?? "";
        public string Description => _description ?? "";
        public Sprite Icon => _icon;
        public IReadOnlyList<string> ExampleItemIds => Array.AsReadOnly(_exampleItemIds??Array.Empty<string>());
        public string ExampleNote => _exampleNote ?? "";
        internal bool HasDisplayName => !string.IsNullOrWhiteSpace(_displayName);
        #endregion
        #region 外部方法
        public HiddenObjectTagDefinition(string id,HiddenObjectTagCategory category){_id=id;_category=category;}
        public HiddenObjectTagDefinition(string id,string displayName,string groupId="",string description="",Sprite icon=null,string[] exampleItemIds=null,string exampleNote="")
        { _id=id;_displayName=displayName;_groupId=groupId;_description=description;_icon=icon;_exampleItemIds=exampleItemIds==null?Array.Empty<string>():(string[])exampleItemIds.Clone();_exampleNote=exampleNote; }
        internal HiddenObjectTagDefinition Copy(string group=null,bool legacyName=false) => new(_id,_category)
        { _displayName=legacyName?DisplayName:_displayName,_groupId=group??GroupId,_description=Description,_icon=_icon,_exampleItemIds=ExampleItemIds.ToArray(),_exampleNote=ExampleNote };
        internal HiddenObjectTagDefinition WithCategory(HiddenObjectTagCategory category)
        {var copy=Copy();copy._category=category;return copy;}
        #endregion
    }

    public sealed partial class HiddenObjectCatalog
    {
        #region 编辑器面板参数
        [SerializeField] private int _propertySchema;
        [SerializeField] private HiddenObjectPropertyGroupDefinition[] _propertyGroups=Array.Empty<HiddenObjectPropertyGroupDefinition>();
        #endregion
        #region 内部参数
        public const int MAX_PROPERTIES=256, MAX_PROPERTY_GROUPS=32, MAX_ITEM_PROPERTIES=64, MAX_PROPERTY_DESCRIPTION=512;
        public int PropertySchema => _propertySchema;
        public IReadOnlyList<HiddenObjectTagDefinition> Properties => Array.AsReadOnly(ResolvePropertyDefinitions());
        public IReadOnlyList<HiddenObjectPropertyGroupDefinition> PropertyGroups => Array.AsReadOnly(ResolvePropertyGroups());
        #endregion
        #region 内部方法
        private HiddenObjectDiagnostic PropertyError(string field,string reason) => new("PropertyInvalid",name,field,reason);
        private void RequireProperties()
        { if(_propertySchema!=1)throw PropertyError("properties/schema","先显式迁移旧属性目录；读取资产不会自动写入。"); }
        internal HiddenObjectTagDefinition[] ResolvePropertyDefinitions()
        {
            if(_propertySchema==1)return (_tagDefinitions??Array.Empty<HiddenObjectTagDefinition>()).Select(d=>d?.Copy()).ToArray();
            return (_tags??Array.Empty<string>()).Select(id=>{
                var old=(_tagDefinitions??Array.Empty<HiddenObjectTagDefinition>()).FirstOrDefault(d=>d!=null&&d.Id==id);
                var category=old?.Category??HiddenObjectTagCategory.Other;
                return (old??new HiddenObjectTagDefinition(id,category)).Copy(category==HiddenObjectTagCategory.Other?"":"legacy/category/"+(int)category,true);
            }).ToArray();
        }
        internal HiddenObjectPropertyGroupDefinition[] ResolvePropertyGroups()
        {
            if(_propertySchema==1)return (_propertyGroups??Array.Empty<HiddenObjectPropertyGroupDefinition>()).Select(g=>g?.Copy()).ToArray();
            return (_tagDefinitions??Array.Empty<HiddenObjectTagDefinition>()).Where(d=>d!=null&&d.Category!=HiddenObjectTagCategory.Other).Select(d=>d.Category).Distinct().OrderBy(c=>(int)c)
                .Select(c=>HiddenObjectPropertyGroupDefinition.Legacy(c,(_similarityCategoryMask&(1<<(int)c))!=0)).ToArray();
        }
        private void ValidateProperties(HiddenObjectTagDefinition[] definitions,HiddenObjectPropertyGroupDefinition[] groups)
        {
            if(definitions.Length>MAX_PROPERTIES||groups.Length>MAX_PROPERTY_GROUPS)throw PropertyError("properties","超过256属性或32组预算");
            var groupIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var g in groups)
                if(g==null||string.IsNullOrWhiteSpace(g.Id)||g.Id.Length>128||!groupIds.Add(g.Id)||string.IsNullOrWhiteSpace(g.DisplayName)||g.DisplayName.Length>128||g.Description.Length>MAX_PROPERTY_DESCRIPTION)
                    throw PropertyError("properties/groups","组ID须唯一且非空，名称≤128字，说明≤512字");
            var propertyIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var d in definitions)
            {
                if(d==null||string.IsNullOrWhiteSpace(d.Id)||d.Id.Length>128||!propertyIds.Add(d.Id)||!d.HasDisplayName||d.DisplayName.Length>128||d.Description.Length>MAX_PROPERTY_DESCRIPTION||d.ExampleNote.Length>MAX_PROPERTY_DESCRIPTION)
                    throw PropertyError("properties/definitions","属性ID须唯一且非空，名称≤128字，说明≤512字");
                if(d.GroupId.Length>0&&!groupIds.Contains(d.GroupId))throw PropertyError("properties/"+d.Id+"/group","未知组："+d.GroupId);
                if(d.ExampleItemIds.Count>4||d.ExampleItemIds.Distinct(StringComparer.Ordinal).Count()!=d.ExampleItemIds.Count||d.ExampleItemIds.Any(id=>!_items.Any(i=>i!=null&&i.Id==id)))
                    throw PropertyError("properties/"+d.Id+"/examples","例子最多4个不同的已登记物品ID");
            }
            foreach(var item in _items)
                if(item==null||item.Tags.Count>MAX_ITEM_PROPERTIES||item.Tags.Distinct(StringComparer.Ordinal).Count()!=item.Tags.Count||item.Tags.Any(id=>!propertyIds.Contains(id)))
                    throw PropertyError("properties/item/"+item?.Id,"每物品最多64个已登记不同属性；不得漏掉现有赋值");
        }
        private void CommitProperties(HiddenObjectTagDefinition[] definitions,HiddenObjectPropertyGroupDefinition[] groups)
        { ValidateProperties(definitions,groups);_tagDefinitions=definitions.Select(d=>d.Copy()).ToArray();_propertyGroups=groups.Select(g=>g.Copy()).ToArray();_tags=definitions.Select(d=>d.Id).ToArray();_propertySchema=1; }
        private void EditItemProperties(IEnumerable<string> itemIds,IEnumerable<string> propertyIds,int operation)
        {
            RequireProperties();ValidatePropertyConfiguration();
            var selected=itemIds?.ToArray()??throw new ArgumentNullException(nameof(itemIds));var properties=propertyIds?.ToArray()??throw new ArgumentNullException(nameof(propertyIds));
            if(selected.Length==0||selected.Distinct(StringComparer.Ordinal).Count()!=selected.Length||properties.Distinct(StringComparer.Ordinal).Count()!=properties.Length||properties.Any(id=>!_tags.Contains(id,StringComparer.Ordinal)))
                throw PropertyError("properties/assignment","选择须非空且唯一，属性须已登记且不重复");
            var edits=new List<(HiddenObjectItem item,string[] ids)>();
            foreach(string id in selected)
            {
                var item=_items.SingleOrDefault(i=>i.Id==id)??throw PropertyError("properties/item/"+id,"未知物品，整批未修改");
                if(item.IsFrozen)throw PropertyError("properties/item/"+id,"不能编辑冻结Plan物品，整批未修改");
                var next=operation==0?properties:operation>0?item.Tags.Concat(properties).Distinct(StringComparer.Ordinal).ToArray():item.Tags.Where(p=>!properties.Contains(p,StringComparer.Ordinal)).ToArray();
                if(next.Length>MAX_ITEM_PROPERTIES)throw PropertyError("properties/item/"+id,"赋值超过64项，整批未修改");
                edits.Add((item,next));
            }
            foreach(var edit in edits)edit.item.ReplaceProperties(edit.ids);
        }
        #endregion
        #region 外部方法
        public void ValidatePropertyConfiguration()
        {
            if(_propertySchema is <0 or >1)throw PropertyError("properties/schema","未知属性schema");
            var definitions=ResolvePropertyDefinitions();var groups=ResolvePropertyGroups();ValidateProperties(definitions,groups);
            if(_propertySchema==1&&!_tags.SequenceEqual(definitions.Select(d=>d.Id),StringComparer.Ordinal))throw PropertyError("properties/tags","旧Tags投影与定义不同；新版只编辑属性定义");
        }
        /// <summary>显式迁移，仅改本消费方持有的配置；不负责Undo、Save或现有Plan。</summary>
        public void MigrateLegacyProperties()
        { if(_propertySchema==1){ValidatePropertyConfiguration();return;}if(_propertySchema!=0)throw PropertyError("properties/schema","未知属性schema，拒绝降写迁移");CommitProperties(ResolvePropertyDefinitions(),ResolvePropertyGroups()); }
        public void RegisterPropertyGroup(HiddenObjectPropertyGroupDefinition definition)
        { RequireProperties();if(definition==null||_propertyGroups.Any(g=>g.Id==definition.Id))throw PropertyError("properties/groups","组ID已登记或为空");CommitProperties(ResolvePropertyDefinitions(),ResolvePropertyGroups().Concat(new[]{definition}).ToArray()); }
        public void UpdatePropertyGroup(HiddenObjectPropertyGroupDefinition definition)
        { RequireProperties();if(definition==null||!_propertyGroups.Any(g=>g.Id==definition.Id))throw PropertyError("properties/groups","未知组ID；改名不得改ID");var old=_propertyGroups.First(g=>g.Id==definition.Id);var copy=old.WithMetadata(definition.DisplayName,definition.Description,definition.UseForSimilarity);
            CommitProperties(ResolvePropertyDefinitions(),_propertyGroups.Select(g=>g.Id==definition.Id?copy:g.Copy()).ToArray()); }
        public void RegisterProperty(HiddenObjectTagDefinition definition)
        { RequireProperties();if(definition==null||_tagDefinitions.Any(d=>d.Id==definition.Id))throw PropertyError("properties/definitions","属性ID已登记或为空");CommitProperties(ResolvePropertyDefinitions().Concat(new[]{definition}).ToArray(),ResolvePropertyGroups()); }
        public void UpdatePropertyMetadata(HiddenObjectTagDefinition definition)
        { RequireProperties();if(definition==null||!_tagDefinitions.Any(d=>d.Id==definition.Id))throw PropertyError("properties/definitions","未知属性ID；改名不得改ID");CommitProperties(_tagDefinitions.Select(d=>d.Id==definition.Id?definition.WithCategory(d.Category):d.Copy()).ToArray(),ResolvePropertyGroups()); }
        public void RemoveProperty(string id,IEnumerable<HiddenObjectLevel> referencingLevels)
        {
            RequireProperties();if(!_tags.Contains(id,StringComparer.Ordinal))throw PropertyError("properties/"+id,"未知属性");
            if(referencingLevels==null)throw PropertyError("properties/"+id,"删除须提供调用方完整关卡引用快照");
            var uses=_items.Where(i=>i.HasProperty(id)).Select(i=>"item/"+i.Id).Concat(referencingLevels.Where(l=>l!=null&&ReferenceEquals(l.Catalog,this)&&l.Tasks.Any(t=>t.Condition!=null&&t.Condition.Nodes.Any(n=>n.Kind=="tag"&&n.Parameters.Any(p=>p.Name=="id"&&p.Text==id)))).Select(l=>"level/"+l.Id)).ToArray();
            if(uses.Length>0)throw PropertyError("properties/"+id,"仍被引用："+string.Join(", ",uses));
            CommitProperties(_tagDefinitions.Where(d=>d.Id!=id).ToArray(),ResolvePropertyGroups());
        }
        public void RemovePropertyGroup(string id)
        { RequireProperties();if(!_propertyGroups.Any(g=>g.Id==id))throw PropertyError("properties/groups/"+id,"未知组");if(_tagDefinitions.Any(d=>d.GroupId==id))throw PropertyError("properties/groups/"+id,"组仍被属性引用，先显式改组");CommitProperties(ResolvePropertyDefinitions(),_propertyGroups.Where(g=>g.Id!=id).ToArray()); }
        public void AddItemProperties(IEnumerable<string> itemIds,IEnumerable<string> propertyIds) => EditItemProperties(itemIds,propertyIds,1);
        public void RemoveItemProperties(IEnumerable<string> itemIds,IEnumerable<string> propertyIds) => EditItemProperties(itemIds,propertyIds,-1);
        public void SetItemProperties(string itemId,IEnumerable<string> propertyIds) => EditItemProperties(new[]{itemId},propertyIds,0);
        #endregion
    }

    public sealed partial class HiddenObjectPropertySnapshot
    {
        #region 内部参数
        public int Schema {get;}
        public IReadOnlyList<HiddenObjectTagDefinition> Definitions {get;}
        public IReadOnlyList<HiddenObjectPropertyGroupDefinition> Groups {get;}
        private readonly (Sprite sprite,string signature)[] _resources;
        #endregion
        #region 内部方法
        internal HiddenObjectPropertySnapshot(HiddenObjectCatalog catalog)
        {
            Schema=catalog.PropertySchema;Definitions=Array.AsReadOnly(catalog.ResolvePropertyDefinitions());Groups=Array.AsReadOnly(catalog.ResolvePropertyGroups());
            var sprites=Definitions.Select(d=>d.Icon).Concat(Definitions.SelectMany(d=>d.ExampleItemIds).Select(id=>catalog.Items.First(i=>i.Id==id).Sprite)).Where(s=>s!=null).Distinct();
            _resources=sprites.Select(s=>(s,HiddenObjectPropertyResources.Signature(s))).ToArray();
        }
        internal bool ResourcesValid()=>_resources.All(r=>r.sprite!=null&&HiddenObjectPropertyResources.Signature(r.sprite)==r.signature);
        internal void AppendCanonical(StringBuilder b)
        {
            b.Append("|properties|").Append(Schema).Append('|').Append(Groups.Count).Append('|').Append(Definitions.Count);
            foreach(var g in Groups.OrderBy(g=>g.Id,StringComparer.Ordinal))
            {HiddenObjectPropertyResources.Append(b,g.Id);HiddenObjectPropertyResources.Append(b,g.DisplayName);HiddenObjectPropertyResources.Append(b,g.Description);b.Append(g.UseForSimilarity?'1':'0').Append((int)g.LegacyCategory).Append(';');}
            foreach(var d in Definitions.OrderBy(d=>d.Id,StringComparer.Ordinal))
            {HiddenObjectPropertyResources.Append(b,d.Id);HiddenObjectPropertyResources.Append(b,d.DisplayName);HiddenObjectPropertyResources.Append(b,d.GroupId);HiddenObjectPropertyResources.Append(b,d.Description);HiddenObjectPropertyResources.Append(b,HiddenObjectPropertyResources.Signature(d.Icon));b.Append(d.ExampleItemIds.Count).Append(';');foreach(string id in d.ExampleItemIds)HiddenObjectPropertyResources.Append(b,id);HiddenObjectPropertyResources.Append(b,d.ExampleNote);}
            foreach(var signature in _resources.Select(r=>r.signature).OrderBy(s=>s,StringComparer.Ordinal))HiddenObjectPropertyResources.Append(b,signature);
        }
        #endregion
    }

    internal static class HiddenObjectPropertyResources
    {
        internal static Func<Sprite,string> SignatureProvider;
        internal static string Signature(Sprite sprite)
        {
            if(sprite==null)return "none";
            if(SignatureProvider!=null)return SignatureProvider(sprite);
            return NativeSignature(sprite);
        }
        internal static string NativeSignature(Sprite sprite)
        {
            if(sprite==null)return "none";
#if UNITY_EDITOR
            return Describe(sprite, sprite.texture.imageContentsHash.ToString());
#else
            return PixelSignature(sprite);
#endif
        }

        // Runtime-created sprites have no imported identity. Never substitute a name for content.
        internal static string PixelSignature(Sprite sprite)
        {
            var texture = sprite.texture;
            if (!texture || !texture.isReadable)
                throw new HiddenObjectDiagnostic("PropertyResourceChanged", "?", "properties/" + sprite.name,
                    "未烘焙的展示资源需要可读纹理，请将图标登记到 Resources 目录或关卡后重新构建");
            return Describe(sprite, texture.width + "x" + texture.height + "/" + texture.format + "/" +
                CryptographyUtils.GetMD5(texture.GetRawTextureData()));
        }

        internal static string Describe(Sprite sprite, string content)
        {
            var b=new StringBuilder();Append(b,sprite.name);Append(b,sprite.texture.name);Append(b,content);
            HiddenObjectGeometry.Append(b,sprite.rect.position);HiddenObjectGeometry.Append(b,sprite.rect.size);HiddenObjectGeometry.Append(b,sprite.pivot);HiddenObjectGeometry.Append(b,sprite.pixelsPerUnit);return b.ToString();
        }
        internal static void Append(StringBuilder b,string value)
        { value??="";b.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value); }
    }
}
