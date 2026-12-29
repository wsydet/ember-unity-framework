using System;
using System.Collections.Generic;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    // Only added to the build copy of the bootstrap scene. No catalog schema change.
    [DefaultExecutionOrder(-32000), AddComponentMenu("")]
    internal sealed class HiddenObjectPropertyIndex : MonoBehaviour
    {
        #region 编辑器面板参数
        [SerializeField] private Sprite[] _sprites;
        [SerializeField] private SignedSprite[] _signatures;
        [SerializeField] private string _seal;
        #endregion
        // --------------------------------------------------------
        #region 内部参数
        // The build remaps both object references together, including packed sprites.
        [Serializable]
        private struct SignedSprite
        {
            public Sprite source;
            public string signature;
        }
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void Awake()
        {
            HiddenObjectPropertyResources.SignatureProvider = CreateProvider();
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private string Seal() => CryptographyUtils.GetMD5(string.Join("\n", Array.ConvertAll(_signatures, s => s.signature)));
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void Bake(Sprite[] sprites)
        {
            _sprites = sprites;
            _signatures = Array.ConvertAll(sprites, sprite => new SignedSprite
            {
                source = sprite,
                signature = HiddenObjectPropertyResources.Signature(sprite)
            });
            _seal = Seal();
        }

        internal Func<Sprite, string> CreateProvider()
        {
            if (_sprites == null || _signatures == null || _sprites.Length != _signatures.Length || _seal != Seal())
                throw new HiddenObjectDiagnostic("PropertyResourceChanged", "?", "properties/index", "展示资源索引损坏，请重新构建");
            var entries = new Dictionary<Sprite, (string signature, Texture2D texture, uint revision, string metadata)>();
            for (int i = 0; i < _sprites.Length; i++)
            {
                var sprite = _sprites[i];
                var signed = _signatures[i];
                if (!sprite || !sprite.texture || sprite != signed.source || string.IsNullOrEmpty(signed.signature))
                    throw new HiddenObjectDiagnostic("PropertyResourceChanged", "?", "properties/index/" + i, "展示资源与签名不匹配或缺失");
                entries.Add(sprite, (signed.signature, sprite.texture, sprite.texture.updateCount,
                    HiddenObjectPropertyResources.Describe(sprite, string.Empty)));
            }
            // Capture only referenced presentation resources, independent of the scene's lifetime.
            return sprite =>
            {
                if (!entries.TryGetValue(sprite, out var entry))
                    return HiddenObjectPropertyResources.PixelSignature(sprite);
                if (sprite.texture != entry.texture || !entry.texture || entry.texture.updateCount != entry.revision ||
                    entry.metadata != HiddenObjectPropertyResources.Describe(sprite, string.Empty))
                    throw new HiddenObjectDiagnostic("PropertyResourceChanged", "?", "properties/" + sprite.name, "构建后展示资源已变化");
                return entry.signature;
            };
        }
        #endregion
    }
}
