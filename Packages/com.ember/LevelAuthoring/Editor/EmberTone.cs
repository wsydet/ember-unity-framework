using System;
using System.Collections.Generic;
using System.Linq;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberToneMode { Inherit, Explicit, None }

    [Serializable]
    public sealed class EmberToneSettings
    {
        public EmberToneMode mode;
        public string toneId, background, effect;
        public EmberToneSettings Copy() => (EmberToneSettings)MemberwiseClone();
    }

    public sealed class EmberToneDefinition
    {
        public readonly string Id,Label,Background,Effect;
        public readonly int Order;
        public readonly bool Missing;
        public EmberToneDefinition(string id,string label,int order,string background,string effect,bool missing=false)
        {
            Id=id; Label=label; Order=order; Background=background; Effect=effect; Missing=missing;
        }
    }

    public sealed class EmberToneMaterial
    {
        public readonly string Category,Key,FamilyId,VariantId;
        public readonly IReadOnlyList<string> ToneIds;
        public readonly bool Universal;
        public EmberToneMaterial(string category,string key,string[] toneIds,bool universal,string familyId,string variantId)
        {
            Category=category; Key=key; ToneIds=Array.AsReadOnly((string[])toneIds.Clone());
            Universal=universal; FamilyId=familyId; VariantId=variantId;
        }
    }

    public sealed class EmberToneResult
    {
        public bool Legacy { get; internal set; }
        public string ToneId { get; internal set; }
        public string ToneSource { get; internal set; }
        public string Background { get; internal set; }
        public string BackgroundSource { get; internal set; }
        public string Effect { get; internal set; }
        public string EffectSource { get; internal set; }
        public string Warning { get; internal set; }
    }

    public static class EmberTone
    {
        public const string PROPERTY="ember.tone.v1", OFF="-";

        /// <summary>项目在外部章节或目录版本更新后调用一次。房间切换与草稿确认沿用 Room、Version 事件。</summary>
        public static void Notify(IEmberWorkbenchSource source)
        {
            var host=EmberWorkbenchSession.Shared;
            var room=host.Room;
            if (source==null || room==null || !ReferenceEquals(source,room.Source)) return;
            host.Signal(room,EmberWorkspaceEvent.Tone,"Tone");
            host.RefreshPanels();
        }

        internal static void Validate(EmberToneSettings value)
        {
            if (value==null || !Enum.IsDefined(typeof(EmberToneMode),value.mode) ||
                value.mode==EmberToneMode.Explicit && string.IsNullOrWhiteSpace(value.toneId))
                throw new ArgumentException("请指定有效的基调模式和标识");
        }

        /// <summary>只读取已确认的属性，不复制整份工作稿。</summary>
        public static EmberToneSettings Read(EmberWorkspaceContext context) => Read(context.Document);

        public static EmberToneSettings Read(Document doc)
        {
            var field=doc.properties.SingleOrDefault(x=>x.id==PROPERTY);
            if (field==null) return null;
            var settings=Codec.Parse<EmberToneSettings>(field.value);
            Validate(settings);
            return settings;
        }

        public static void Write(Document doc,EmberToneSettings value)
        {
            Validate(value);
            EmberRoomGeometry.Set(doc,PROPERTY,Codec.Json(value));
        }
    }

    /// <summary>目录为不可变版本快照。替换目录时连同素材索引一起替换。</summary>
    public sealed class EmberToneCatalog
    {
        #region 内部参数
        public readonly long Version;
        public readonly IReadOnlyList<EmberToneDefinition> Tones;
        public readonly IReadOnlyList<string> Backgrounds,Effects;
        private readonly Dictionary<string,EmberToneDefinition> _tones;
        private readonly Dictionary<string,EmberToneMaterial> _materials;
        private readonly Dictionary<string,EmberToneMaterial[]> _categories;
        private readonly HashSet<string> _backgrounds,_effects;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberToneCatalog(long version,IEnumerable<EmberToneDefinition> tones,IEnumerable<string> backgrounds,
            IEnumerable<string> effects,IEnumerable<EmberToneMaterial> materials)
        {
            Version=version;
            Tones=Array.AsReadOnly(tones.OrderBy(x=>x.Order).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray());
            _tones=Tones.ToDictionary(x=>x.Id);
            _materials=materials.ToDictionary(x=>x.Key);
            Backgrounds=Array.AsReadOnly(backgrounds.Distinct().ToArray());
            Effects=Array.AsReadOnly(effects.Distinct().ToArray());
            _backgrounds=new HashSet<string>(Backgrounds);
            _effects=new HashSet<string>(Effects);
            if (_tones.Keys.Concat(_materials.Keys).Any(string.IsNullOrWhiteSpace) ||
                Backgrounds.Concat(Effects).Any(k=>string.IsNullOrWhiteSpace(k) || k==EmberTone.OFF) ||
                _materials.Values.Any(x=>string.IsNullOrWhiteSpace(x.Category)))
                throw new ArgumentException("基调、素材、分类和预设需提供稳定标识，预设不能为关闭标记");
            _categories=_materials.Values.GroupBy(x=>x.Category).ToDictionary(x=>x.Key,x=>x.ToArray());
        }

        public EmberToneMaterial Find(string key) =>
            key!=null && _materials.TryGetValue(key,out var item)?item:null;

        public EmberToneMaterial[] Query(string category,string toneId,string search=null)
        {
            if (!_categories.TryGetValue(category,out var items)) return Array.Empty<EmberToneMaterial>();
            bool Match(string text) => text?.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0;
            return items.Where(x=>(string.IsNullOrEmpty(toneId) || x.Universal || x.ToneIds.Contains(toneId)) &&
                (string.IsNullOrEmpty(search) || Match(x.Key) || Match(x.FamilyId) || Match(x.VariantId)))
                .OrderBy(x=>x.Universal).ToArray();
        }

        public EmberToneResult Resolve(EmberToneSettings chapter,EmberToneSettings room)
        {
            if (room==null) return new EmberToneResult {Legacy=true,ToneSource="旧房"};
            EmberTone.Validate(room);
            var parent=room.mode==EmberToneMode.Inherit?chapter:null;
            var choice=parent??room;
            EmberTone.Validate(choice);
            var result=new EmberToneResult {ToneSource=parent!=null?"章节":"房间"};
            EmberToneDefinition tone=null;
            if (choice.mode==EmberToneMode.Explicit)
            {
                result.ToneId=choice.toneId;
                if (!_tones.TryGetValue(choice.toneId,out tone) || tone.Missing)
                {
                    result.Warning="缺失基调 "+choice.toneId;
                    tone=null;
                }
            }
            (string key,string source) Pick(string label,HashSet<string> keys,string local,string inherited,string preset)
            {
                var key=!string.IsNullOrEmpty(local)?local:!string.IsNullOrEmpty(inherited)?inherited:preset;
                var source=!string.IsNullOrEmpty(local)?"房间":!string.IsNullOrEmpty(inherited)?"章节":"基调";
                if (key==EmberTone.OFF || key!=null && keys.Contains(key)) return (key,source);
                if (!string.IsNullOrEmpty(key)) result.Warning+= " 缺失"+label+" "+key;
                return (null,"项目默认");
            }
            (result.Background,result.BackgroundSource)=Pick("背景",_backgrounds,room.background,parent?.background,tone?.Background);
            (result.Effect,result.EffectSource)=Pick("后处理",_effects,room.effect,parent?.effect,tone?.Effect);
            return result;
        }
        #endregion
    }
}
