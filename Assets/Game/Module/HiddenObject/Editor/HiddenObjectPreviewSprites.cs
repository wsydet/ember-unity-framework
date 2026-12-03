using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HiddenObject.Editor
{
    /// <summary>以Sprite原始vertices/uv/triangles生成透明预览，支持裁剪和打包网格，不使用AssetPreview正方形缩略。</summary>
    internal sealed class HiddenObjectPreviewSprites : IDisposable
    {
        #region 内部参数
        private sealed class Entry { internal Mesh Mesh; internal RenderTexture Texture; }
        private readonly Dictionary<Sprite, Entry> _entries = new();
        private Material _material;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal RenderTexture Get(Sprite sprite)
        {
            if (_entries.TryGetValue(sprite, out var existing)) return existing.Texture;
            if (_material == null)
            {
                var shader = Shader.Find("Hidden/Ember/HiddenObjectSpritePreview");
                if (shader == null || !shader.isSupported) throw new InvalidOperationException("缺少可用的寻物Sprite预览Shader");
                _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            var vertices = sprite.vertices; var positions = new Vector3[vertices.Length];
            for (int i = 0; i < positions.Length; i++) positions[i] = vertices[i];
            var indices = sprite.triangles; var triangles = new int[indices.Length];
            for (int i = 0; i < indices.Length; i++) triangles[i] = indices[i];
            var entry = new Entry { Mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = positions, uv = sprite.uv, triangles = triangles } };
            var bounds = sprite.bounds;
            float resolution = Mathf.Min(1, 512f / Mathf.Max(sprite.rect.width, sprite.rect.height));
            entry.Texture = new RenderTexture(Mathf.Max(1, Mathf.CeilToInt(bounds.size.x * sprite.pixelsPerUnit * resolution)),
                Mathf.Max(1, Mathf.CeilToInt(bounds.size.y * sprite.pixelsPerUnit * resolution)), 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = sprite.texture.filterMode, wrapMode = TextureWrapMode.Clamp };
            try
            {
                entry.Texture.Create();
                _material.SetTexture("_MainTex", sprite.texture);
                _material.SetTexture("_AlphaTex", sprite.associatedAlphaSplitTexture);
                _material.SetFloat("_UseExternalAlpha", sprite.associatedAlphaSplitTexture != null ? 1 : 0);
                var projection = Matrix4x4.Ortho(bounds.min.x, bounds.max.x, bounds.min.y, bounds.max.y, -1, 1);
                _material.SetMatrix("_PreviewProjection", GL.GetGPUProjectionMatrix(projection, true));
                using var command = new CommandBuffer { name = "HiddenObject.SpritePreview" };
                command.SetRenderTarget(entry.Texture); command.ClearRenderTarget(true, true, Color.clear);
                command.DrawMesh(entry.Mesh, Matrix4x4.identity, _material, 0, 0);
                var previous = RenderTexture.active;
                try { Graphics.ExecuteCommandBuffer(command); }
                finally { RenderTexture.active = previous; }
                _entries.Add(sprite, entry); return entry.Texture;
            }
            catch { Release(entry); throw; }
        }

        internal void Clear()
        { foreach (var entry in _entries.Values) Release(entry); _entries.Clear(); }

        public void Dispose()
        { Clear(); if (_material != null) UnityEngine.Object.DestroyImmediate(_material); _material = null; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Release(Entry entry)
        {
            if (entry.Texture != null) { entry.Texture.Release(); UnityEngine.Object.DestroyImmediate(entry.Texture); }
            if (entry.Mesh != null) UnityEngine.Object.DestroyImmediate(entry.Mesh);
        }
        #endregion
    }
}
