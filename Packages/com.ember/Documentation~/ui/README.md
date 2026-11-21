# UI — 页面与宿主 UI 单元

源码：[UI/Runtime](../../UI/Runtime)、[UIExtension](../../UIExtension)。
`EUIManager` 是业务入口，`EUIViewEngine` 执行资源加载、排序、过渡和生命周期。两者均为
`EmberSingleton` + `IEmberManager`，不是挂在预制体上的 MonoBehaviour。

命名、目录、绑定节点与 Atlas / StaticTexture / DynamicTexture 分类统一见 [UI 命名、路径与图片分类规范](naming-and-paths.md)。

## 打开与关闭页面

先用 UI 开发中心创建 Page、生成 Binding 和 `EUIPageDef`，业务使用生成的 `GamePages` 常量：

```csharp
EUIManager.Instance.ShowMainPage(GamePages.EUIMainPage);
// 在拥有该页面的状态退出时关闭
EUIManager.Instance.ClosePageByDef(GamePages.EUIMainPage);
```

| 页面角色 | 入口与行为 |
|---|---|
| MainPage | `ShowMainPage` 入主页面栈，暂停旧页；状态退出负责关闭自己拥有的页面 |
| Popup / FullScreenPopup | `ShowPopup`；后者同时隐藏下层，遮罩由配置决定 |
| TopMost | `ShowTopMost`，用于 Loading 等 |
| SubPage | `ShowSubPage(def, parentPage, ...)`；父关子关 |
| Overlay / FreePage | `ShowOverlay` / `ShowFreePage`，固定排序值 |
| Background | `SetBackground` / `SetBackgroundAsync`，单槽位且不拦射线 |

设置页由游戏流程状态机管理：业务请求 Push 设置状态，由该状态进入钩子打开页面，关闭按钮请求 Pop，由状态退出钩子关闭自己持有的页面。不要只关闭页面却留下暂停中的覆盖状态；等待请求结果及失败处理见[游戏流程转场](../core/game-transitions.md)。

其他入口：`PreloadPage`、`ClosePage(page, returnValue)`、`CloseTopPopup`、`CloseAllPopups`、
`GetReturnValue`、`HidePageViewOnly` / `ShowPageViewOnly`。预加载完成回调仍需处理，不保证调用瞬间完成。

Loading 可独立于场景使用：`BeginCurtain` / `CoverAsync` 取得会话，覆盖后保持，业务显式 `RevealAsync`。
默认场景 Loading 是该接口的适配调用方。暂停、取消、完成阶段及 Windward 接入见 [Loading 会话](loading-sessions.md)。

`EUIPageDef` 构造参数为 `prefabPath, layer, pageType`，可选 `overlaySortingOrder`、`freePageSortingOrder`。
UILayer 当前为 Background=0、Normal=1000、Popup=2000、TopMost=25000；实际栈排序由 PageContext 管理。

## Page、Logic、Binding

- `EUIPage` 是普通 C# 页面包装，持有实例与页面状态；`IEUIView` 描述该层契约。
- `EUILogic` 是业务逻辑基类；生成的 `.Binding.cs` 实现强类型控件绑定，不能手工改。
- Page 预制体根挂 `EUIBinding`，桥接层创建 Logic 并填充 `ControlMap`，无需挂一个实现 IEUIView 的业务 MonoBehaviour。
- 生命周期包括 OnBeginLoad、OnBind、OnResetDefault、OnInit、OnOpen、OnShow、OnHide、OnClose、OnReset、OnDispose。
- 普通过渡选择无、预设渐变、Animator、自定义 UniTask 之一；自定义覆写 `OnCustomEnter/OnCustomExit`。
- Framework 模式业务增量写到 `XxxUser` 钩子；使用 UIUpdate 由 Binding 配置并重新生成。

## Item

`EUIBindingRole.Item` 由宿主页面/列表/业务模块持有，不生成 PageDef，不进入 GamePages，不通过 EUIManager 打开。
`EUIItemFactory` 根据实例根 Binding 创建 Item 与 Logic。Item 逻辑的 `Page` 为 null，`Item` 指向宿主包装。
Item 没有独立 Canvas/页面排序，复用宿主的渲染环境；临时隐藏与回池、最终 Dispose 是不同生命周期。
SceneUI 的气泡就是 Item，见 [SceneUI 接入](../scene-ui/README.md)。

框架开发仓库另有 `docs/user/UI开发参考.md` 与 `docs/dev/eui-reference.md`，只属于仓库维护资料，单独安装 UPM 包时不要求这些文件存在。消费项目以本页、随包源码及 UI 开发中心生成结果为依据。

- [EUI 契约、页面命名与嵌套所有权](eui-contract.md)：只读导出/差异、语义登记、绑定快照与实例所有权。
- [UI 运行时扩展](runtime-extensions.md)：ScrollRect 定位吸附、TMP/TMPEx 跑马灯、Image/RawImage 地址加载、多图索引与独立圆角。
- [缓冲进度条](buffered-progress-bar.md)：即时主条、独立慢尾、白条收缩/淡出、真实数值文字和正式 Extension 绑定。
- [可选通用红点](../manual/ui-red-dot.md)：业务当前读取与变化流、传播森林、EUI Scope、可扩展策略和旧模板迁移。
- [Popup 背景效果](popup-backdrop.md)：默认 Blur、逐页 Solid、旧配置迁移、URP17 安装与生命周期。
- [视口背景与内容区域](viewport-background.md)：显式上下文、不透明保证、安全区和设计留白、页面接管与正式骨架。
- [柔光玻璃控件](soft-glass.md)：共享采样、圆角 token、材质与裁切契约。
