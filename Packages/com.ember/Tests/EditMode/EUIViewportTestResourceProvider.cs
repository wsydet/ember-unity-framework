using System;
using System.Collections.Generic;
using Ember.Resource;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    /// <summary>视口测试/真实效果预演的受控异步源，普通路径交还原后端。不会销毁借入测试图片。</summary>
    public sealed class EUIViewportTestResourceProvider : IResourceProvider
    {
        public readonly Dictionary<string, EmberAssetHandle<Sprite>> Requests = new(StringComparer.Ordinal);
        public int Releases { get; private set; }
        public IResourceProvider Inner { get; set; }
        public Action Released;
        public float Progress => Inner?.Progress ?? 1;
        public void Initialize(Action<bool> done) => done(true);
        public void LoadAssetAsync<T>(string path, Action<T> done) where T : Object
        { if (Inner != null) Inner.LoadAssetAsync(path, done); else done(null); }
        public AsyncOperation LoadSceneAsync(string path, LoadSceneMode mode = LoadSceneMode.Additive)
            => Inner?.LoadSceneAsync(path, mode);
        public void UnloadAsset(string path) => Inner?.UnloadAsset(path);
        public void UnloadUnusedAssets() => Inner?.UnloadUnusedAssets();
        public EmberAssetHandle<T> LoadAssetHandle<T>(string path) where T : Object
        {
            if (!path.StartsWith("__viewport_preview/", StringComparison.Ordinal)) return Inner?.LoadAssetHandle<T>(path);
            if (typeof(T) != typeof(Sprite)) throw new InvalidOperationException("Viewport fixture provides Sprite only.");
            var handle = EmberAssetHandle<Sprite>.Create(path, null, () => { Releases++; Released?.Invoke(); });
            Requests[path] = handle;
            return (EmberAssetHandle<T>)(object)handle;
        }
        public EmberFileHandle LoadFileAsync(string path) => Inner?.LoadFileAsync(path);
        public byte[] LoadFileSync(string path) => Inner?.LoadFileSync(path);
        public bool Complete(string path, Sprite sprite, bool succeeded = true)
            => Requests[path].TryComplete(sprite, succeeded, succeeded ? null : "controlled image failure");
    }
}
