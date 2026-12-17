using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public sealed partial class HiddenObjectItem
    {
        #region 编辑器面板参数
        [SerializeField] private string _id;
        [SerializeField] private string _title;
        [SerializeField] private Sprite _sprite;
        [SerializeField] private string[] _tags = Array.Empty<string>();
        [SerializeField] private int _weight = 1;
        [SerializeField] private float _size = 1f;
        [SerializeField] private float _rotation = 12f;
        [SerializeField] private HiddenObjectOrientationProfile _orientation = new();
        [SerializeField, HideInInspector] private Vector2[] _outline = Array.Empty<Vector2>();
        [SerializeField] private HiddenObjectSizeClass _sizeClass;
        [SerializeField] private Vector2 _scaleRange = Vector2.one;
        [SerializeField] private string[] _similarityGroups = Array.Empty<string>();
        [SerializeField, HideInInspector] private HiddenObjectContour[] _contours = Array.Empty<HiddenObjectContour>();
        [SerializeField, HideInInspector] private HiddenObjectHitShape _hitShape;
        [SerializeField, HideInInspector] private string _resourceSignature, _geometrySeal;
        [SerializeField, HideInInspector] private float _bakeError, _filledArea, _bakeMaxScale;
        [SerializeField, HideInInspector] private float _bakeLogicalPixelsPerWorld;
        [SerializeField, HideInInspector] private int _geometrySchema;
        #endregion
        // --------------------------------------------------------
        #region 内部参数
        public string Id => _id;
        public string Title => _title;
        public Sprite Sprite => _sprite;
        private string[] _tagsViewSource,_groupsViewSource;
        private Vector2[] _outlineViewSource;
        private HiddenObjectContour[] _contoursViewSource;
        private IReadOnlyList<string> _tagsView;
        private IReadOnlyList<Vector2> _outlineView;
        private IReadOnlyList<string> _groupsView;
        private IReadOnlyList<HiddenObjectContour> _contoursView;
        public IReadOnlyList<string> Tags => _tagsView != null && ReferenceEquals(_tagsViewSource,_tags) ? _tagsView : (_tagsView=Array.AsReadOnly(_tagsViewSource=_tags));
        public IReadOnlyList<string> PropertyIds => Tags;
        public int Weight => _weight;
        public float Size => _size;
        public float Rotation => _rotation;
        public HiddenObjectOrientationProfile Orientation => _orientation ??= new();
        public IReadOnlyList<Vector2> Outline => _outlineView != null && ReferenceEquals(_outlineViewSource,_outline) ? _outlineView : (_outlineView=Array.AsReadOnly(_outlineViewSource=_outline));
        public HiddenObjectSizeClass SizeClass => _sizeClass;
        public Vector2 ScaleRange => _scaleRange == Vector2.zero && _geometrySchema < 2 ? Vector2.one : _scaleRange;
        public IReadOnlyList<string> SimilarityGroups => _groupsView != null && ReferenceEquals(_groupsViewSource,_similarityGroups) ? _groupsView : (_groupsView=Array.AsReadOnly(_groupsViewSource=_similarityGroups));
        public IReadOnlyList<HiddenObjectContour> Contours => _contoursView != null && ReferenceEquals(_contoursViewSource,_contours) ? _contoursView : (_contoursView=Array.AsReadOnly(_contoursViewSource=_contours));
        public HiddenObjectHitShape HitShape => _hitShape;
        public string ResourceSignature => _resourceSignature;
        private bool _frozen;
        internal bool IsFrozen => _frozen;
        public float BakeMaxScale => _bakeMaxScale;
        public float BakeError => _bakeError;
        public float BakeLogicalPixelsPerWorld=>_bakeLogicalPixelsPerWorld>0?_bakeLogicalPixelsPerWorld:HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT/5.5f;
        public float FilledArea => _filledArea;
        public bool GeometryCertified => _geometrySchema == 2 && _contours.Length > 0 && _contours.Length <= 16 && _hitShape != null && _hitShape.Valid && !string.IsNullOrEmpty(_resourceSignature) && !string.IsNullOrEmpty(_geometrySeal);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectItem(string id, string title, Sprite sprite, string[] tags, Vector2[] outline)
        { _id = id; _title = title; _sprite = sprite; _tags = tags == null ? Array.Empty<string>() : (string[])tags.Clone(); _outline = outline == null ? Array.Empty<Vector2>() : (Vector2[])outline.Clone(); }
        public bool HasTag(string tag) => Array.IndexOf(_tags, tag) >= 0;
        public bool HasProperty(string propertyId) => HasTag(propertyId);
        internal void ReplaceProperties(string[] properties)
        { if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");_tags=(string[])properties.Clone();_tagsView=null; }
        internal HiddenObjectItem Freeze(HiddenObjectHitShape sharedHit=null, string[] groups=null, HiddenObjectAssist? sharedAssist=null) => new(_id, _title, _sprite, (string[])_tags.Clone(), (Vector2[])_outline.Clone())
        { _weight = _weight, _size = _size, _rotation = _rotation, _orientation=Orientation.Copy(true), _sizeClass=_sizeClass, _scaleRange=ScaleRange,
            _similarityGroups=groups??(string[])_similarityGroups.Clone(), _contours=Array.ConvertAll(_contours,c=>new HiddenObjectContour(c.Copy())),
            _assistSettings=_assistSettings.Copy(), _assist=sharedAssist??_assist.Copy(), _hitShape=sharedHit??_hitShape?.Freeze(), _resourceSignature=_resourceSignature, _geometrySeal=_geometrySeal, _bakeError=_bakeError, _filledArea=_filledArea, _geometrySchema=_geometrySchema, _bakeMaxScale=_bakeMaxScale, _bakeLogicalPixelsPerWorld=_bakeLogicalPixelsPerWorld, _frozen=true };
        public void ConfigureOrientation(HiddenObjectOrientationProfile profile)
        { if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");_orientation=profile.Copy(); }
        public void ConfigureAppearance(float size, HiddenObjectSizeClass sizeClass, Vector2 scaleRange, float rotation, string[] similarityGroups, int weight=1)
        { if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");_size=size; _sizeClass=sizeClass; _scaleRange=scaleRange; _rotation=rotation; _similarityGroups=(string[])similarityGroups.Clone(); _weight=weight; _groupsView=null; }
        // 工作副本只替换几何与辅助字段，不改共享的作者参数和旧数组。
        internal HiddenObjectItem CreateBakeDraft()
        {
            if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");
            return (HiddenObjectItem)MemberwiseClone();
        }

        internal void CommitBake(HiddenObjectItem draft)
        {
            if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");
            if(_sprite!=draft._sprite||!draft.VerifyGeometry()||!draft.VerifyAssist())
                throw new InvalidOperationException("烘焙结果认证失败");
            _outline=draft._outline;
            _contours=draft._contours;
            _hitShape=draft._hitShape;
            _resourceSignature=draft._resourceSignature;
            _geometrySeal=draft._geometrySeal;
            _geometrySchema=draft._geometrySchema;
            _bakeError=draft._bakeError;
            _filledArea=draft._filledArea;
            _bakeMaxScale=draft._bakeMaxScale;
            _bakeLogicalPixelsPerWorld=draft._bakeLogicalPixelsPerWorld;
            _assistSettings=draft._assistSettings;
            _assist=draft._assist;
            _outlineView=null;
            _contoursView=null;
        }

        internal void SetGeometry(HiddenObjectContour[] contours, HiddenObjectHitShape hitShape, string resourceSignature, float error, float filledArea,float logicalPixelsPerWorld=0)
        { if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");_bakeMaxScale=_size*ScaleRange.y;_bakeLogicalPixelsPerWorld=logicalPixelsPerWorld;_contours=Array.ConvertAll(contours,c=>new HiddenObjectContour(c.Copy())); _outline=contours[0].Copy(); _hitShape=hitShape.Freeze(); _resourceSignature=resourceSignature; _bakeError=error; _filledArea=filledArea; _geometrySchema=2; _contoursView=null; _outlineView=null; _geometrySeal=GeometrySeal(); }
        internal bool VerifyGeometry() => GeometryCertified && _geometrySeal==GeometrySeal();
        private string GeometrySeal()
        {
            var b=new System.Text.StringBuilder(_resourceSignature).Append('|');
            foreach(var contour in _contours){b.Append(';');foreach(var p in contour.Points)HiddenObjectGeometry.Append(b,p);}
            _hitShape.AppendCanonical(b);HiddenObjectGeometry.Append(b,_bakeError);HiddenObjectGeometry.Append(b,_filledArea);HiddenObjectGeometry.Append(b,_bakeMaxScale);if(_bakeLogicalPixelsPerWorld>0)HiddenObjectGeometry.Append(b,_bakeLogicalPixelsPerWorld);return CryptographyUtils.GetMD5(b.ToString());
        }
        #endregion
    }

    public sealed partial class HiddenObjectCatalog : EmberBaseSO
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectItem[] _items = Array.Empty<HiddenObjectItem>();
        [SerializeField] private string[] _tags = Array.Empty<string>();
        [SerializeField] private HiddenObjectTagDefinition[] _tagDefinitions=Array.Empty<HiddenObjectTagDefinition>();
        [SerializeField] private int _similarityCategoryMask;
        [SerializeField] private HiddenObjectItemEffectSettings _effects = new();
        [SerializeField] private HiddenObjectItemEffectDefinition _effectDefinition;
        #endregion
        #region 内部参数
        public IReadOnlyList<HiddenObjectItem> Items => _items;
        public IReadOnlyList<string> Tags => _tags;
        public IReadOnlyList<HiddenObjectTagDefinition> TagDefinitions => Array.AsReadOnly(_tagDefinitions);
        public int SimilarityCategoryMask => _similarityCategoryMask;
        public HiddenObjectItemEffectSettings Effects => _effects ??= new();
        public HiddenObjectItemEffectDefinition EffectDefinition => _effectDefinition;
        #endregion
        #region 外部方法
        public void Configure(HiddenObjectItem[] items, string[] tags)
        { if(_propertySchema!=0)throw new InvalidOperationException("PropertySchemaMismatch：新版属性目录不可通过旧Configure替换；使用增量属性API或明确的新配置副本");_items = items; _tags = tags; }
        public void ConfigureEffectDefinition(HiddenObjectItemEffectDefinition definition) => _effectDefinition=definition;
        public void ConfigureTagCategories(HiddenObjectTagDefinition[] definitions,int similarityCategoryMask=0)
        { if(_propertySchema!=0)throw new InvalidOperationException("PropertySchemaMismatch：新版属性目录不可通过旧分类入口覆盖元数据；使用属性/组元数据API");_tagDefinitions=(HiddenObjectTagDefinition[])definitions.Clone();_similarityCategoryMask=similarityCategoryMask; }
        #endregion
    }

    [Serializable]
    public sealed class HiddenObjectTask
    {
        #region 编辑器面板参数
        [SerializeField] private string _id;
        [SerializeField] private string _title;
        [SerializeField] private int _count = 1;
        [SerializeField] private float _reward = 4;
        [SerializeField] private int _group;
        [SerializeField] private bool _intentionalOverlap;
        [SerializeField] private EmberConditionExpression _condition;
        [SerializeField] private Sprite _icon;
        [SerializeField] private bool _showSpecifiedItemIcon;
        #endregion
        #region 内部参数
        public string Id => _id;
        public string Title => _title;
        public int Count => _count;
        public float Reward => _reward;
        public int Group => _group;
        public bool IntentionalOverlap => _intentionalOverlap;
        public EmberConditionExpression Condition => _condition;
        public Sprite Icon => _icon;
        public bool ShowSpecifiedItemIcon => _showSpecifiedItemIcon;
        #endregion
        #region 外部方法
        public HiddenObjectTask(string id, string title, int count, EmberConditionExpression condition, int group = 0, float reward = 4)
        { _id = id; _title = title; _count = count; _condition = condition; _group = group; _reward = reward; }
        public void ConfigurePresentation(Sprite icon, bool showSpecifiedItemIcon = false)
        { _icon=icon;_showSpecifiedItemIcon=showSpecifiedItemIcon; }
        #endregion
    }

    public enum HiddenObjectSizeClass { Small, Medium, Large }
    public enum HiddenObjectTagCategory { Other, Color, Shape, Function }

    public enum HiddenObjectQueueMode { Refill, Grouped }



    [Serializable]
    public sealed class HiddenObjectChapter
    {
        #region 编辑器面板参数
        [SerializeField] private string _id;
        [SerializeField] private string _title;
        [SerializeField] private HiddenObjectLevel[] _levels = Array.Empty<HiddenObjectLevel>();
        #endregion
        #region 内部参数
        public string Id => _id;
        public string Title => _title;
        public IReadOnlyList<HiddenObjectLevel> Levels => _levels;
        #endregion
        #region 外部方法
        public HiddenObjectChapter(string id, string title, params HiddenObjectLevel[] levels) { _id = id; _title = title; _levels = levels; }
        #endregion
    }


}
