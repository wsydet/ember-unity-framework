using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.UI;
using Ember.UIExtension;
using UnityEngine;

namespace Game.UI
{
    /// <summary>独立示例场景的显式Prefab表与作用域Provider；正式场景不引用此表。</summary>
    public sealed class EUISampleSceneHost : MonoBehaviour
    {
        #region 编辑器面板参数
        [Serializable] public sealed class Entry { public string address; public GameObject prefab; }
        [SerializeField] private List<Entry> _prefabs = new List<Entry>();
        [SerializeField] private string _initialPage;
        [SerializeField] private string _sampleRoot = "Assets/GameResource/Samples";
        #endregion
        // --------------------------------------------------------
        #region 内部参数
        private Scope _scope;
        private bool _stopping;
        private sealed class Scope : IEUIResourceProvider
        {
            internal readonly Dictionary<string, GameObject> Prefabs;
            internal readonly IEUIResourceProvider Previous;
            private readonly HashSet<string> _addresses;
            private readonly string _root;
            internal bool Retired;
            internal Scope(IEnumerable<Entry> entries, IEUIResourceProvider previous, string sampleRoot)
            {
                Previous = previous ?? new DefaultUIResourceProvider();
                _root = sampleRoot?.TrimEnd('/');
                if (string.IsNullOrEmpty(_root) || !_root.StartsWith("Assets/", StringComparison.Ordinal) || _root.Contains("/Resources/")) throw new InvalidOperationException("Invalid Sample root.");
                Prefabs = new Dictionary<string, GameObject>(StringComparer.Ordinal);
                foreach (var entry in entries)
                {
                    if (string.IsNullOrEmpty(entry.address) || !entry.prefab || !entry.address.StartsWith(_root + "/", StringComparison.Ordinal)
                        || !Prefabs.TryAdd(entry.address, entry.prefab)) throw new InvalidOperationException("Invalid or duplicate Sample prefab address.");
                }
                _addresses = new HashSet<string>(Prefabs.Keys, StringComparer.Ordinal);
            }
            public void LoadPrefabAsync(string path, Action<GameObject> loaded)
            {
                if (Prefabs.TryGetValue(path, out var prefab)) { loaded(Retired ? null : prefab); return; }
                if (path != null && path.StartsWith(_root + "/", StringComparison.Ordinal)) { loaded(null); return; }
                Previous.LoadPrefabAsync(path, loaded);
            }
            public void Release(string path) { if (!_addresses.Contains(path)) Previous.Release(path); }
        }
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private IEnumerator Start()
        {
            while (!EUIViewEngine.Instance.UIRoot || EUIViewEngine.Instance.ResourceProvider == null) yield return null;
            if (_stopping) yield break;
            _scope = new Scope(_prefabs, EUIViewEngine.Instance.ResourceProvider, _sampleRoot);
            EUIViewEngine.Instance.ResourceProvider = _scope;
            if (!string.IsNullOrEmpty(_initialPage)) Open(_initialPage);
        }
        private void OnDisable() => StopSamples();
        private void OnDestroy() => StopSamples();
        private void OnGUI()
        {
            if (_scope == null || _stopping) return;
            GUILayout.BeginArea(new Rect(12, 12, 330, Screen.height - 24));
            foreach (var entry in _prefabs.Where(e => e.prefab && e.prefab.GetComponent<EUIBinding>()?.Role == EUIBindingRole.Page))
                if (GUILayout.Button(entry.prefab.name)) Open(entry.address);
            GUILayout.EndArea();
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void StopSamples()
        {
            if (_stopping) return;
            _stopping = true;
            var scope = _scope; _scope = null;
            if (scope == null) return;
            scope.Retired = true;
            var engine = EUIViewEngine.Instance;
            var pages = engine.ActivePages.Where(p => p.EUIPageDef != null && scope.Prefabs.ContainsKey(p.EUIPageDef.PrefabPath)).Reverse().ToArray();
            foreach (var page in pages) EUIManager.Instance.ClosePage(page);
            RestoreAfterClose(engine, scope, pages).Forget();
        }
        private static async UniTask RestoreAfterClose(EUIViewEngine engine, Scope scope, EUIPage[] pages)
        {
            while (engine.UIRoot && pages.Any(p => p.GameObject)) await UniTask.NextFrame();
            if (ReferenceEquals(engine.ResourceProvider, scope)) engine.ResourceProvider = scope.Previous;
            scope.Prefabs.Clear();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Open(string address)
        {
            if (_scope == null || _stopping || !_scope.Prefabs.TryGetValue(address, out var prefab)) throw new InvalidOperationException("Sample session is missing the requested prefab.");
            var binding = prefab.GetComponent<EUIBinding>();
            if (!binding || binding.Role != EUIBindingRole.Page) throw new InvalidOperationException("Sample target is not a Page.");
            var definition = new EUIPageDef(address, binding.PageType == PageType.Popup ? UILayer.Popup : UILayer.Normal, binding.PageType, freePageSortingOrder: 30000);
            if (binding.PageType == PageType.Popup || binding.PageType == PageType.FullScreenPopup) EUIManager.Instance.ShowPopup(definition);
            else if (binding.PageType == PageType.FreePage) EUIManager.Instance.ShowFreePage(definition);
            else EUIManager.Instance.ShowMainPage(definition);
        }
        #endregion
    }
}
