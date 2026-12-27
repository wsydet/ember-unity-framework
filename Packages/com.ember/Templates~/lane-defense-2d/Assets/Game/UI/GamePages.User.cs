// 用户页面注册区 —— 本文件属于用户，框架升级永不覆盖。
//
// 与框架的 GamePages.cs 为同名 partial 类，编译时自动拼接，
// 运行时用法完全一致：EUIManager.Instance.ShowMainPage(GamePages.XXX)。
//
// 添加方式（二选一）：
// ① 手写注册：
//      public static readonly EUIPageDef InventoryPage = new("Assets/GameResource/Resources/UI/Module/Inventory/Prefabs/InventoryPage.prefab", UILayer.Popup, PageType.Popup);
// ② 通过 Ember 代码生成器（EmberCSharpImplementation 已配置指向本文件）自动写入。
using Ember.UI;

namespace Game.UI
{
    /// <summary>
    /// 用户页面注册区（partial 类，与框架的 GamePages.cs 拼接）。
    /// 框架升级绝不触碰本文件；新增页面注册写在下面。
    /// </summary>
    public static partial class GamePages
    {
        // TODO: 在此处继续添加（用户页面注册区）

        /// <summary>EUIOwnershipExamplePage 页面</summary>
        public static readonly EUIPageDef EUIOwnershipExamplePage = new("Assets/GameResource/Samples/UIFoundation/Ownership/Prefabs/EUIOwnershipExamplePage.prefab", UILayer.TopMost, PageType.FreePage, freePageSortingOrder: 30000);

        /// <summary>EUILibraryPreviewPage 页面</summary>
        public static readonly EUIPageDef EUILibraryPreviewPage = new("Assets/GameResource/Samples/UIFoundation/Library/Prefabs/EUILibraryPreviewPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUILibraryPopupPage 页面</summary>
        public static readonly EUIPageDef EUILibraryPopupPage = new("Assets/GameResource/Samples/UIFoundation/Library/Prefabs/EUILibraryPopupPage.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUIAlertPage 页面</summary>
        public static readonly EUIPageDef EUIAlertPage = new("Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/EUIAlertPage.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUIConfirmPage 页面</summary>
        public static readonly EUIPageDef EUIConfirmPage = new("Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/EUIConfirmPage.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUIExpandedLibraryPage 页面</summary>
        public static readonly EUIPageDef EUIExpandedLibraryPage = new("Assets/GameResource/Samples/UIFoundation/Expanded/Prefabs/EUIExpandedLibraryPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUIDynamicListPage 页面</summary>
        public static readonly EUIPageDef EUIDynamicListPage = new("Assets/GameResource/Samples/UIFoundation/DynamicList/Prefabs/EUIDynamicListPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUIBuiCandidateDynamicListPage 页面</summary>
        public static readonly EUIPageDef EUIBuiCandidateDynamicListPage = new("Assets/GameResource/Samples/UIFoundation/BuiCandidates/Prefabs/EUIBuiCandidateDynamicListPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUIBuiCandidateMainPage 页面</summary>
        public static readonly EUIPageDef EUIBuiCandidateMainPage = new("Assets/GameResource/Samples/UIFoundation/BuiCandidates/Prefabs/EUIBuiCandidateMainPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUILaneBattleHUD 页面</summary>
        public static readonly EUIPageDef EUILaneBattleHUD = new("Assets/GameResource/Resources/UI/Module/LaneDefense/Prefabs/EUILaneBattleHUD.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUILanePausePopup 页面</summary>
        public static readonly EUIPageDef EUILanePausePopup = new("Assets/GameResource/Resources/UI/Module/LaneDefense/Prefabs/EUILanePausePopup.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUILaneResultPopup 页面</summary>
        public static readonly EUIPageDef EUILaneResultPopup = new("Assets/GameResource/Resources/UI/Module/LaneDefense/Prefabs/EUILaneResultPopup.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUISoftGlassAlertPage 页面</summary>
        public static readonly EUIPageDef EUISoftGlassAlertPage = new("Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/EUISoftGlassAlertPage.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUISoftGlassConfirmPage 页面</summary>
        public static readonly EUIPageDef EUISoftGlassConfirmPage = new("Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/EUISoftGlassConfirmPage.prefab", UILayer.Popup, PageType.Popup);

        /// <summary>EUISoftGlassShowcasePage 页面</summary>
        public static readonly EUIPageDef EUISoftGlassShowcasePage = new("Assets/GameResource/Samples/UIFoundation/SoftGlass/Prefabs/EUISoftGlassShowcasePage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUISoftGlassExtensionExamplePage 页面</summary>
        public static readonly EUIPageDef EUISoftGlassExtensionExamplePage = new("Assets/GameResource/Samples/UIFoundation/SoftGlass/Prefabs/EUISoftGlassExtensionExamplePage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUISoftGlassGMPage 页面</summary>
        public static readonly EUIPageDef EUISoftGlassGMPage = new("Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/EUISoftGlassGMPage.prefab", UILayer.TopMost, PageType.FreePage, freePageSortingOrder: 30000);


        /// <summary>EUIProductionMainPage 页面</summary>
        public static readonly EUIPageDef EUIProductionMainPage = new("Assets/GameResource/Resources/UI/Module/SceneFlow/Prefabs/EUIProductionMainPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUIProductionGameplayPage 页面</summary>
        public static readonly EUIPageDef EUIProductionGameplayPage = new("Assets/GameResource/Resources/UI/Module/SceneFlow/Prefabs/EUIProductionGameplayPage.prefab", UILayer.Normal, PageType.MainPage);

        /// <summary>EUIProductionSettingsPage 页面</summary>
        public static readonly EUIPageDef EUIProductionSettingsPage = new("Assets/GameResource/Resources/UI/Module/SceneFlow/Prefabs/EUIProductionSettingsPage.prefab", UILayer.Popup, PageType.Popup);
    }
}
