using System;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectWorldItem : MonoBehaviour
    {
        #region 编辑器面板参数
        [SerializeField] private SpriteRenderer _visual;
        [SerializeField] private PolygonCollider2D _collider;
        #endregion
        // --------------------------------------------------------
        #region 内部参数
        private HiddenObjectItem _item;
        private HiddenObjectSpawn _spawn;
        private static readonly Unity.Profiling.ProfilerMarker APPLY = new("HiddenObject.Effects.ApplyPose");
        public HiddenObjectItemPresentation Presentation { get; private set; }
        private HiddenObjectEffectLimits _limits;
        private Matrix4x4 _basis, _current, _inverse, _captured;
        private Vector2 _pivot, _pin;
        private bool _pinned,_highlight;
        private Color _presentedTint=Color.white;
        public int InstanceId { get; private set; }
        public SpriteRenderer Visual => _visual;
        public Transform VisualRoot => _visual.transform;
        public Collider2D Collider => _collider;
        public Matrix4x4 BaseWorldMatrix => _basis;
        public Matrix4x4 CurrentWorldMatrix => _current;
        public Matrix4x4 CurrentInverse => _inverse;
        public Vector2 LocalPivot => _pivot;
        public Vector2 PressPin => _pin;
        public bool HasPressPin => _pinned;
        public float MotionPadding { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void OnDestroy()=>Presentation?.Dispose();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void ApplyMatrix(in Matrix4x4 matrix,Color color)
        {
            _current=matrix;_inverse=matrix.inverse;
            HiddenObjectMotionEnvelope.ApplyLocal(_visual.transform,_basis,matrix);_presentedTint=color;_visual.color=_highlight?Color.Lerp(color,new Color(1,.86f,.4f,color.a),.35f):color;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [HasGC] public void Configure(HiddenObjectSpawn spawn,HiddenObjectItem item,float padding=0,HiddenObjectEffectLimits? limits=null,HiddenObjectItemEffectRecipe recipe=null)
        {
            if(_visual==null||_collider==null||_visual.transform==transform||_visual.transform.parent!=transform)
                throw new InvalidOperationException("WorldVisualRootMissing: Renderer须位于独立VisualRoot，先迁移Prefab");
            if(transform.parent!=null && (transform.parent.localToWorldMatrix!=Matrix4x4.identity))
                throw new InvalidOperationException("WorldBasisInvalid: 地图祖先须单位world变换");
            _item=item;_spawn=spawn;InstanceId=spawn.InstanceId;_limits=limits??HiddenObjectEffectLimits.Identity;
            if(!_limits.Valid)throw new InvalidOperationException("EffectDefinitionInvalid: 非法limits");
            MotionPadding=padding;_pivot=HiddenObjectMotionEnvelope.Pivot(item);
            float required=recipe==null?HiddenObjectMotionEnvelope.Padding(HiddenObjectMotionEnvelope.Radius(item,_pivot,spawn.Scale),_limits):HiddenObjectMotionEnvelope.PaddingForRecipe(HiddenObjectMotionEnvelope.Radius(item,_pivot,spawn.Scale),recipe);
            if(padding+1e-5f<required)throw new InvalidOperationException("EffectDefinitionInvalid: Padding小于声明限额");
            transform.localPosition=new Vector3(spawn.Position.x,spawn.Position.y,0);
            transform.localScale=Vector3.one*spawn.Scale;transform.localRotation=Quaternion.Euler(0,0,spawn.Rotation);
            _basis=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);
            _visual.sprite=item.Sprite;_visual.sortingOrder=spawn.InstanceId;_pinned=false;ApplyMatrix(_basis,Color.white);
            // One static candidate box in root-local units covers every certified pose.
            var b=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(item,Vector2.zero,0,1));
            if(item.HasAssist)
            {
                var a=item.AssistBounds;
                b=Rect.MinMaxRect(Mathf.Min(b.xMin,a.xMin),Mathf.Min(b.yMin,a.yMin),
                    Mathf.Max(b.xMax,a.xMax),Mathf.Max(b.yMax,a.yMax));
            }
            float d=padding/spawn.Scale;_collider.autoTiling=false;_collider.pathCount=1;
            _collider.SetPath(0,new[]{new Vector2(b.xMin-d,b.yMin-d),new Vector2(b.xMax+d,b.yMin-d),new Vector2(b.xMax+d,b.yMax+d),new Vector2(b.xMin-d,b.yMax+d)});
        }
        [NoGC] public bool ContainsVisible(Vector2 point) => HiddenObjectMotionEnvelope.Contains(_item.HitShape,_inverse,point);
        [NoGC] public HiddenObjectHitKind Classify(Vector2 point)
            => _item.ClassifyLocal(_inverse.MultiplyPoint3x4(point));
        public void ApplyPose(in HiddenObjectVisualPose pose)
        {
            if(!_limits.Capture.Contains(pose))throw new InvalidOperationException("EffectPoseOutOfEnvelope: 常规姿态超限");
            _pinned=false;var matrix=HiddenObjectMotionEnvelope.Compose(_basis,_pivot,pose);ApplyMatrix(matrix,pose.Tint);
        }
        public void CapturePress(Vector2 worldPoint)
        {
            if(Classify(worldPoint)==HiddenObjectHitKind.None)throw new InvalidOperationException("PressPinInvalid: 必须捕获当前有效点击点");
            _captured=_current;_pin=worldPoint;_pinned=true;
        }
        public void ApplyPress(float ratio,Color tint,bool tail=false)
        {
            if(!_pinned||!float.IsFinite(ratio)||ratio<_limits.PressScaleMin-1e-5f||ratio>_limits.PressScaleMax+1e-5f
                ||!float.IsFinite(tint.a)||tint.a<0||tint.a>1||(!tail&&Mathf.Abs(tint.a-1)>1e-5f))
                throw new InvalidOperationException("EffectPoseOutOfEnvelope: 固定点倍率/活体alpha超限");
            var matrix=HiddenObjectMotionEnvelope.Press(_captured,_pin,ratio);ApplyMatrix(matrix,tint);
        }
        public void BindPresentation(HiddenObjectPlan plan,long generation)
        {if(Presentation!=null)throw new InvalidOperationException("Presentation不能重复绑定");Presentation=new HiddenObjectItemPresentation(this,_item,_spawn,plan,generation);}
        internal void ApplyPresentation(in Matrix4x4 matrix,Color tint,bool alive,bool hidden)
        {using var marker=APPLY.Auto();ApplyMatrix(matrix,tint);_collider.enabled=alive;_visual.enabled=!hidden;}
        public void SetHighlight(bool enabled){_highlight=enabled;_visual.color=enabled?Color.Lerp(_presentedTint,new Color(1,.86f,.4f,_presentedTint.a),.35f):_presentedTint;}
        public void ResetPose(){_pinned=false;ApplyMatrix(_basis,Color.white);}
        public void SetVisible(bool visible){_collider.enabled=visible;_visual.enabled=visible;}
        #endregion
    }
}
