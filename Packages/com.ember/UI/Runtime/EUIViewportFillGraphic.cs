using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace Ember.UI
{
    /// <summary>区域共用整屏图片映射。四边为互斥 mesh，不创建可点击装饰。</summary>
    [AddComponentMenu("Ember/UI/Viewport Fill")]
    public sealed class EUIViewportFillGraphic : EUIBackdropGraphic
    {
        #region 内部参数
        private EUIViewportFill _fill;
        private Sprite _sprite;
        private Rect _full;
        private Rect _outer;
        private Rect _inner;
        private bool _outside;
        private Material _glassMaterial;
        public bool UsesBackdrop => _fill.Mode == EUIViewportFillMode.Backdrop;
        public override Texture mainTexture => _fill.Mode == EUIViewportFillMode.Backdrop ? base.mainTexture :
            _sprite ? _sprite.texture : _fill.Texture ? _fill.Texture : Texture2D.whiteTexture;
        #endregion
        #region 生命周期
        protected override void OnEnable()
        {
            base.OnEnable(); _glassMaterial = material;
            raycastTarget = false;
            material = _fill.Mode == EUIViewportFillMode.Backdrop ? _glassMaterial : null;
        }
        #endregion
        #region 外部方法
        public void ClearDisplay()
        {
            _fill = default; _sprite = null; SetLease(null); material = null; SetAllDirty();
        }
        public void Configure(EUIViewportFill fill, Sprite sprite, Rect full, Rect outer, Rect inner, bool outside)
        {
            _fill = fill; _sprite = sprite; _full = full; _outer = outer; _inner = inner; _outside = outside;
            color = fill.Color; raycastTarget = false;
            material = fill.Mode == EUIViewportFillMode.Backdrop ? _glassMaterial : null;
            SetAllDirty();
        }
        #endregion
        #region 内部方法
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_fill.Mode == EUIViewportFillMode.Transparent || _fill.Mode == EUIViewportFillMode.Inherit) return;
            if (_fill.Mode == EUIViewportFillMode.Image && !_sprite && !_fill.Texture) return;
            var imageRect = _full;
            if ((_sprite || _fill.Texture) && _fill.Fit != EUIViewportImageFit.Stretch)
            {
                float aspect = _sprite ? _sprite.rect.width / Mathf.Max(1, _sprite.rect.height) : (float)_fill.Texture.width / Mathf.Max(1, _fill.Texture.height);
                if (_fill.Fit == EUIViewportImageFit.Contain) imageRect = EUIViewportGeometry.Contain(_full, aspect);
                else
                {
                    var size = _full.size;
                    if (size.x / Mathf.Max(1, size.y) > aspect) size.y = size.x / aspect; else size.x = size.y * aspect;
                    imageRect = new Rect(_full.center - size * .5f, size);
                }
            }
            var uv = _sprite ? DataUtility.GetOuterUV(_sprite) : new Vector4(0, 0, 1, 1);
            for (int band = 0; band < (_outside ? 4 : 1); band++)
            {
                var rect = _outside ? EUIViewportGeometry.OutsideBand(_outer, _inner, band) : _outer;
                if (_fill.Mode == EUIViewportFillMode.Image) rect = EUIViewportGeometry.Intersect(rect, imageRect);
                if (rect.width <= 0 || rect.height <= 0) continue;
                int start = vh.currentVertCount;
                for (int i = 0; i < 4; i++)
                {
                    float x = i == 1 || i == 2 ? rect.xMax : rect.xMin, y = i >= 2 ? rect.yMax : rect.yMin;
                    var vertex = UIVertex.simpleVert;
                    vertex.position = new Vector3(x, y);
                    vertex.color = color;
                    if (_fill.Mode == EUIViewportFillMode.Backdrop)
                    {
                        vertex.color = new Color(color.r, color.g, color.b, 1);
                        vertex.uv0 = new Vector4(i == 1 || i == 2 ? 1 : 0, i >= 2 ? 1 : 0, rect.width, rect.height);
                        // Negative radius explicitly selects hard rectangle coverage in the shared shader.
                        // Adjacent viewport bands must not antialias their internal partition edges.
                        vertex.uv1 = new Vector4(-1, color.a, 0, 0);
                        vertex.uv2 = new Vector4(Lease != null && Lease.IsReady ? 1 : 0, 0, 0, 0);
                    }
                    else vertex.uv0 = new Vector2(Mathf.Lerp(uv.x, uv.z, (x - imageRect.xMin) / Mathf.Max(.001f, imageRect.width)),
                        Mathf.Lerp(uv.y, uv.w, (y - imageRect.yMin) / Mathf.Max(.001f, imageRect.height)));
                    vh.AddVert(vertex);
                }
                vh.AddTriangle(start, start + 1, start + 2); vh.AddTriangle(start + 2, start + 3, start);
            }
            if (_fill.Mode == EUIViewportFillMode.Backdrop && canvas)
                canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.TexCoord2;
        }
        #endregion
    }
}
