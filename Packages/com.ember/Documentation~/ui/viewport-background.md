# 视口背景与内容区域

视口系统由现有 `EUIManager` 持有普通实例 `EUIViewportController`。项目显式调用 `SetViewportProjectDefault` 或 `SetViewportContext` 启用；旧消费项目未启用时沿用原行为。场景准备、相机开关及模式命名归业务，框架不根据相机是否存在推断玩法。

## 三个独立职责

全屏填充为完整 viewport 提供外观；设备安全区外与设计宽高比外分别填充外围；PopupMask 独立负责模态输入与下层背景效果。透明装饰不会改变 Popup 的 `UseMask`、点击关闭或键盘焦点作用域。

`EUIViewportSettings` 的每个显式字段按本次请求→页面→当前上下文→项目默认解析。`Schema=0` 不启用新字段。`Inherit=0` 表示继承，`Transparent` 是最终透明值；不会用 alpha=0 或空图片猜测继承。

`Coverage=RequireOpaque` 提供 alpha=1 的完整矩形底板。当前上下文的底板由独立视口宿主绘制；页面接管时，该宿主保持接管页的不透明颜色，处于页面 alpha/transform 层级之外，因此无 Animator 的根组渐入、自定义根缩放也不会削弱保证。Image、Backdrop、Custom 是装饰，图片 pending/失败仍有底板。`Transparent + RequireOpaque` 保留底板并给出诊断。`Scene()` 同时配置 `AllowScene + Transparent`。

```csharp
// 初始化时设置项目默认；profile 是显式配置资产。
EUIManager.Instance.SetViewportProjectDefault(projectProfile);

// 业务完成场景准备并启动会话后提交模式。
IDisposable mode = EUIManager.Instance.SetViewportContext(sceneProfile);
// 退出仅释放自己的句柄。旧模式迟到 Dispose 不撤销新模式。
mode.Dispose();

// 保持 object args 的旧接口，显式命名的新入口传本次快照。
EUIManager.Instance.ShowWithViewport(GamePages.Example, requestSettings, args);
```

上下文遵守 latest-wins：A→B 后释放 A 不改变 B；释放 B 回项目默认，不复活 A。普通 Popup、FullScreenPopup、FreePage 等默认继承；显式 `Ownership=TakeOver` 的页面在自身根 Canvas、Animator 前绘制装饰，独立宿主只保持该页的覆盖保证，不重复申请图片或玻璃租约。接管期间宿主使用相同 sorting layer、严格低于页面的 sorting order，并保持创建时的 render mode 与相机，避免跟随 Prefab 注册前的临时 Overlay 配置。`CaptureBoundaryOwner` 让现有 URP 后端将保证层作为该页面前景排在捕获之后，避免采入自己的底板。Overlay 同样保留独立覆盖，玻璃仍遵守原后端限制。关闭、隐藏或销毁撤销该展示资格，恢复此刻仍有效的上下文。较新 Main 已接管时，旧 Main 及其 Popup 不继续持有独立保证。FullScreenPopup 的捕获/冻结/下层裁剪与视口遮挡分别持有，只有所有遮挡释放才恢复下层。

## 区域与布局

更新项目默认不会撤销当前上下文句柄的释放权；当前句柄关闭时回到更新后的项目默认。自定义表现释放或几何提供器回调中若提交新上下文，旧操作会在回调后核对代次并停止，不再清理或重呈现新展示。

`IEmberViewportGeometryProvider` 在 UI.Runtime 定义，`EUISafeArea` opt-in 实现，不改变旧 `IEmberSafeAreaProvider`。快照采用根 Canvas 局部单位：F=完整 viewport，S=实际设备安全区，A=旧四边/Balanced/影响系数规则应用结果，D=设计宽高比 contain 区域，C=A∩D。无设计约束时 D=F；无切口时 S=F。

设备外围绘 F\S，设计外围绘 S\D。四边 mesh 互斥，角落不会重复叠加。Balanced 产生的额外内容 padding 不冒充物理切口。图片 Cover/Contain/Stretch 在整个 F 计算映射，再裁到区域，不对每边单独拉伸。模拟安全区截图必须标明注入来源，不能作为真机验证。

视口 Backdrop 填充通过负半径顶点标记使用同一个 Shader 的硬矩形覆盖，不在各个外围带的内部拼接线施加形状抗锯齿；真实玻璃与不可用时的 Solid 回退都保持连续覆盖。普通 `EUIBackdropGraphic` 只提供非负半径，仍保留原圆角、轮廓抗锯齿和边缘光。此标记不增加材质、捕获链路或重复覆盖带，UI 裁剪继续独立生效。

内容路径继续使用 `Animator/EUISafeArea/Center/Content`，新设计约束由同一个 SafeArea 驱动，避免两个布局控制器争写。`TryGetViewportContentRect(target, out rect)` 将 C 转成目标 RectTransform 的局部坐标；浮动入口和 GM 面板用它限制点击区域，屏幕尺寸、安全区或设计比例变化后会重新约束。旧 schema 保留原安全区行为。

GM 的圆形入口使用等宽高与半径为边长一半的轮廓。SoftGlass 入口沿用图形本身的圆角命中；旧 Image 入口通过 `EUIRoundedImageModifier.MatchRaycastShape` 显式启用同轮廓命中，默认值不改变其他现有圆角图片。旧 `DraggableUI.ConstrainToViewport` 同样默认关闭，仅在需要的入口启用，使拖拽和尺寸变化后完整按钮仍在 C 内。

SceneUI 世界投影根设置 `PreserveContentGeometry`，不施加额外安全区或设计比例驱动，保留投影与气泡根的坐标契约；屏幕交互由其专用宿主处理。`SetViewportSafeAreaOverride` 只为当前 SafeArea 实例注入模拟像素矩形，清除后恢复 `Screen.safeArea`；不会改写资产或声明真实设备切口。

## 图片、玻璃与扩展

Fill 支持借入 Sprite/Texture，以及由 Resource 资源槽持有的 Sprite 地址。跨上下文撤销旧图，先建立新合法兜底；同一展示可保留最后成功图。隐藏、回池、销毁先清显示引用，再取消 pending、释放句柄；借入静态资源不 Destroy。

Backdrop 复用 `EUIBackdropGroup`、Popup mask lease 与现有 URP 后端，多个外围区域共享一个边界。无消费者不请求 capture。Provider 未装配、不支持 viewport、非 root Canvas、XR、管线不兼容或层池耗尽时是明确 Solid 回退。成功与回退必须由真实 lease `IsReady/Diagnostic` 判断；回退不能标为模糊成功。完整边界和限制见 [Popup 背幕](popup-backdrop.md)。

`Viewport.RegisterCustom(stableId, factory)` 显式登记 `IEUIViewportPresenterFactory`。Create 接收只读描述、区域、容器、几何及借入 lease，返回幂等可释放会话。会话只拥有自己创建的装饰，不修改相机、路由、输入或释放借入资源。未知 ID、空会话或异常回 Solid，并保留诊断。回调可能重入 Close/换模式，消费者必须遵守展示代次。

## 制作与迁移

通过 UI 中心 `EUIViewportEditorUtility.Apply` 制作真实组件槽位，使用 Prefab Contents 保存/卸载后，由中心重新生成 Binding。`EUICreationRequest.Viewport` 和 `EUIBindingSnapshot.Viewport` 是 nullable 字段；未提供时保持既有值。契约将视口与安全区设置归 `binding-config`，差异会阻断自动美术覆盖。

正式库沿用原 `ember.standard` / `ember.standardpopup` 条目，UIPage/UIPopup 是搜索别名。保留 GUID、旧 title/content 等槽位，增加 viewport-root、fullscreen-fill、device-outside-fill、aspect-outside-fill、safe-area-root、content-root。新页面通过 SourceSkeleton 创建真实 Variant；既有独立资产原位适配同一契约。Item 由真实宿主管理，不增加 Canvas/Page 注册。库资产与逐项迁移是否已验证以项目实施/验收记录为准。

模板业务先在 Assets 维护源完成，模板 Save/Bump 与父同步是单独的正式事务。截图或预演回执不能表示模板已保存，也不表示已发布。
