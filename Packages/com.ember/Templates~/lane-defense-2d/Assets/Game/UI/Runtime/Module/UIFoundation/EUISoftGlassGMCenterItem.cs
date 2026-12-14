#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.Core;
using Ember.Resource;
using Ember.UI;
using Ember.UIExtension;
using UnityEngine;

namespace Game.UI
{
    public partial class EUISoftGlassGMCenterItem
    {
        #region 内部参数
        private readonly List<EUIItem> _actions=new();
        private EmberAssetHandle<GameObject> _prefab;
        private Action<GameObject> _loaded;
        private bool _panelOpen;
        private int _generation,_registryVersion;
        public event Action CloseRequested;
        public bool IsPanelOpen=>_panelOpen;
        private enum Tab { Favorites, General, Project }
        private Tab _selected = Tab.Project;
        private readonly UnityEngine.UI.Button[] _tabs = new UnityEngine.UI.Button[3];
        private int _favoritesVersion;
        private Transform _general;
        private TMPro.TMP_Text _notice;
        #endregion

        #region 生命周期
        public override void OnInit()
        {
            if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) return;
            base.OnInit();
            Close.onClick.AddListener(RequestClose);
            var root = Close.transform.parent;
            _general = root.Find("GeneralControls");
            _notice = root.Find("Notice").GetComponent<TMPro.TMP_Text>();
            var tabs = root.Find("Tabs");
            for (int i = 0; i < _tabs.Length; i++)
                _tabs[i] = tabs.GetChild(i).GetComponent<UnityEngine.UI.Button>();
            _tabs[0].onClick.AddListener(ShowFavorites);
            _tabs[1].onClick.AddListener(ShowGeneral);
            _tabs[2].onClick.AddListener(ShowProject);
        }

        public override void OnDispose()
        {
            if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) return;
            _tabs[0].onClick.RemoveListener(ShowFavorites);
            _tabs[1].onClick.RemoveListener(ShowGeneral);
            _tabs[2].onClick.RemoveListener(ShowProject);
            Close.onClick.RemoveListener(RequestClose);
            ClosePanel();
            CloseRequested = null;
            base.OnDispose();
        }
        #endregion

        #region 内部方法
        private void ShowFavorites() => Select(Tab.Favorites);
        private void ShowGeneral() => Select(Tab.General);
        private void ShowProject() => Select(Tab.Project);

        private void Select(Tab tab)
        {
            _selected = tab;
            _general.gameObject.SetActive(tab == Tab.General);
            Scroll.viewport.gameObject.SetActive(tab != Tab.General);
            for (int i = 0; i < _tabs.Length; i++)
            {
                bool active = i == (int)tab;
                _tabs[i].targetGraphic.color = active ? new Color(.88f, .96f, 1, .94f) : new Color(.025f, .07f, .11f, .35f);
                _tabs[i].GetComponentInChildren<TMPro.TMP_Text>().color = active ? new Color(.035f, .1f, .18f) : Color.white;
            }
            if (_prefab?.Asset) BuildActions(_prefab.Asset);
            Scroll.StopMovement();
            Scroll.verticalNormalizedPosition = 1;
            UpdateNotice();
        }

        private void UpdateNotice()
        {
            _notice.text = _selected == Tab.General ? "" : _actions.Count == 0
                ? (_selected == Tab.Favorites ? "长按或右键项目操作来收藏" : "项目尚未注册扩展操作")
                : GMFavorites.Notice ?? "";
        }

        private void RequestClose()=>CloseRequested?.Invoke();
        private void ClearItems()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            foreach(var item in _actions) {var go=item.GameObject;item.Dispose();if(go)UnityEngine.Object.Destroy(go);}
            _actions.Clear();
        }
        private void BuildActions(GameObject prefab)
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if(!_panelOpen||!prefab)return;ClearItems();
            _favoritesVersion = GMFavorites.Version;
            foreach(var action in GMActionRegistry.Snapshot())
            {
                if (_selected == Tab.General) break;
                if (_selected == Tab.Favorites && !GMFavorites.Contains(action.Key)) continue;
                var instance=UnityEngine.Object.Instantiate(prefab,Actions,false);
                if(!EUIItemFactory.TryCreate(instance,out var item,out var error)) {UnityEngine.Object.Destroy(instance);EmberDebug.LogError(LogTags.Game,error);continue;}
                ((EUISoftGlassGMActionItem)item.Logic).BindAction(action.Key);item.Show();_actions.Add(item);
            }
            _registryVersion=GMActionRegistry.Version;
            Page?.GameObject.GetComponent<EUIBackdropGroup>()?.RefreshSurfaces();
            Actions.GetComponentInParent<EUIBackdropGroup>()?.RefreshSurfaces();
            Actions.GetComponentInParent<GMControlLayout>()?.RefreshActions();
        }
        #endregion
        #region 外部方法
        public void OpenPanel()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if(_panelOpen)return;_panelOpen=true;
            Select(_selected);
            int generation=++_generation;
            _prefab=EmberResourceManager.Instance.LoadAssetHandle<GameObject>("UI/Module/UIFoundation/Prefabs/EUISoftGlassGMActionItem");
            _loaded=asset=>{if(generation==_generation&&_panelOpen)BuildActions(asset);};
            _prefab.Completed+=_loaded;RefreshInfo();Scroll.verticalNormalizedPosition=1;
        }
        public void ClosePanel()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if(!_panelOpen&&_prefab==null)return;_panelOpen=false;_generation++;
            if(_prefab!=null){_prefab.Completed-=_loaded;_prefab.Dispose();_prefab=null;}_loaded=null;
            ClearItems();
        }
        public void RefreshInfo()
        { if (!Ember.BuildPipeline.EmberDevelopmentPolicy.IsEnabled) { return; }
            if(!_panelOpen)return;State.Refresh();Time.RefreshValue();
            if ((_registryVersion != GMActionRegistry.Version ||
                (_selected == Tab.Favorites && _favoritesVersion != GMFavorites.Version)) && _prefab?.Asset)
                BuildActions(_prefab.Asset);
            foreach(var action in _actions)((EUISoftGlassGMActionItem)action.Logic).Refresh();
            UpdateNotice();
        }
        #endregion
    }
}

#else
namespace Game.UI { public partial class EUISoftGlassGMCenterItem {
public override bool NeedUpdate => false;
public override void OnInit() { GMReleaseView.Suppress(this, false); }
public override void OnOpen(object param) { GMReleaseView.Suppress(this, false); }
public override void OnShow() { GMReleaseView.Suppress(this, false); }
public event System.Action CloseRequested { add {} remove {} } public bool IsPanelOpen => false; public void OpenPanel() {} public void ClosePanel() {} public void RefreshInfo() {}
} }
#endif
