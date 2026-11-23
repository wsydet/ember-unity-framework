# Popup 背景效果

全屏兜底、安全区外填充和 PopupMask 是独立职责；视口系统的 `Transparent` 不关闭模态输入，普通 Popup 默认继承当前上下文。FullScreenPopup 的 capture/freeze/cull 不代表接管视口背景。新增视口区域复用同一 BackdropGroup，见 [视口背景与内容区域](viewport-background.md)。

Popup 效果与控件皮肤独立。`EUIManager.PopupMaskEffect` 默认 `Blur`，无新增字段的旧 Popup 也继承此默认值；旧控件、旧 GM 和旧资源地址继续有效。要恢复纯色遮罩，明确设置 `Solid`；`UseMask=false` 完全不创建该 Popup 的遮罩。

```csharp
EUIManager.PopupMaskEffect = EUIMaskEffect.Blur; // 后续打开的 Popup
EUIManager.PopupMaskColor = new Color(0.04f, 0.06f, 0.1f, 0.2f);
// 页面 OnOpen 内按次覆盖，在展示前解析：
Page.MaskEffectOverride = EUIMaskEffect.Solid;
// 已打开的页面需要显式刷新：
EUIManager.Instance.RefreshBackdrop(Page);
```

顺序为页面显式 Solid/Blur → 全局值 → 内建 Blur。Inherit 的序列化零值保持旧资产兼容。质量设置为页面 `BackdropSettingsOverride` → `EUIBackdrop.DefaultSettings` → 内建值。染色依次取显式 `MaskColorOverride`、Binding 明确 tint、全局颜色。颜色 alpha 为零只取消染色，不取消模糊或输入阻挡。

Binding 的 `backdropSchema=0` 表示旧配置，继续把原 `maskColor`（包括黑色0.5）作为明确 tint；不会在运行时重写 Prefab。新 EUI 创建为 schema1，默认继承全局 tint。编辑旧资产时若要采用全局 tint，使用 EUI Binding 快照明确设置 schema1 与 `OverrideMaskTint=false`，再保存并经中心重新生成。普通 nullable 快照补丁未提供新字段时保留现值。契约导出包含这些序列化字段，分类为 binding-config。

数据 `UseMask` 与逻辑 `AutoCreateClickableMask` 为双门禁。点击仍转发逻辑 `OnClickMask`；默认行为遵从 `ClickMaskToClose`。Solid 模式仍阻挡下层输入，局部玻璃组可独立采样。旧 `ShowBgMask` 重载仍可用；Popup 使用解析后的新重载。

Manager 创建的模态遮罩同时持有键盘焦点作用域：低于最高可见模态 Popup 的页面保持渲染，但其 Selectable 不可交互，已聚焦输入框收到 Deselect，字符、导航、Submit 与页面返回键不再落到下层。弹窗完成显示后优先保留有效的上层 selection，否则选择其首个可交互控件；关闭、视图隐藏或视图销毁后恢复仍有效的原 selection，双层弹窗先关闭下层也会修复恢复链。未处理的 ESC 不自动关闭 Popup，也不越过模态作用域；页面仍按自身既有返回键策略处理。UseMask=false 或逻辑拒绝创建 mask 时不建立该作用域，业务继续自行管理输入。

`IEUIBackdropProvider` 只处理请求边界与可释放 lease，不依赖 URP。请求包含前景 Canvas、排序边界、设置与代次。lease 提供状态、纹理版本、诊断、Invalidate/Freeze 和幂等 Dispose。纹理属于后端，Graphic 只借用。UIExtension 的玻璃表面和同层遮罩共享 lease，避免重复采样当前前景。

URP17 后端位于独立 `Ember.UIRendering.URP` 程序集。它需要专用 UniversalRendererData、EUIBackdropRendererFeature、正式保留的空闲层及 Base+Overlay 栈。运行时通过 `EUIBackdropInstallation.Install` 显式装配，不从 UI core 反向引用 URP。捕获发生在每个下层段透明绘制之后，下一段之前；导入持久 RT 并声明跨相机依赖，最终 resolve 留在最后段。不能以 OpaqueTexture 或所有 UI 之后抓屏替代。

### 模板部署时的项目图层配置

项目中心部署带 `Resources/Config/UIFoundation/EUIBackdropInstallation.asset` 的模板时，读取安装配置中的 `_reservedLayers`，自动补齐 `ProjectSettings/TagManager.asset` 的 GameObject Layer（不是 URP Rendering Layer）。默认模板使用 `EUIBackdrop0`—`EUIBackdrop3`。首次部署、相同版本/hash 的“补齐缺失”、显式完整重新部署和模板补丁更新共用此配置步骤；开发端编辑 Load 不修改项目图层。

已有同名用户层保持原索引，只向空闲用户槽位写入缺失名称，优先使用高位槽位，避开最终 `FrameworkScene` 相机剔除掩码包含的层。已有业务层、相机掩码、标签、Sorting Layer、URP Rendering Layer 和 UI 资源不因此改写。图层设置与业务文件、部署身份共用事务，提交失败时一同回滚。

空闲槽位不足、同名层重复、同名层落在内建槽位或被相机渲染时，部署在写入前停止并说明原因。不可识别的安装配置/TagManager 序列化格式也会停止，避免猜测修改项目设置。当前自动识别普通文本 YAML 图层名（字母、数字、下划线及名称内空格）；其他名称格式需先调整配置。没有安装配置或配置的层池为空时不配置图层。

仅升级框架包不会自动修改已经部署项目的图层。升级到包含此修复的框架后，已有项目可在项目中心对匹配的模板版本/hash执行“补齐缺失”，保留本地业务文件并补齐图层；版本/hash不匹配时先按正式模板升级流程处理，不用完整重新部署覆盖本地改动。自定义运行时相机的掩码仍须满足上述后端约束，部署检查不替代实际页面的模糊与资源释放验证。

独立边界的前景必须是 **root Canvas**。Unity 的嵌套 Canvas 沿用根相机，单设 overrideSorting 不能形成另一个捕获相机段；后端拒绝该请求并返回诊断。普通嵌套 Item 和 Graphic 使用祖先组。需要采同页低层内容时，把低层内容制作成独立根 Canvas，明确生命周期、排序和输入所有权；不要把两个边界放在同一个根里。四个保留层最多同时承载四个独立边界，mask 与同页玻璃共享一个。

FullScreenPopup 先等待首次背景捕获，再提交隐藏下层并冻结输出。准备最多两个呈现帧；不可用时保留可读纯色过渡/回退。普通 Popup 默认持续更新，下层 HUD、场景透明物及低层 Popup 均属于输入，本层文字和更高层不属于输入。后端不支持或资源耗尽时实际回退为 Solid；不能把此状态记为模糊验证通过。

关闭/回池撤销 lease、清纹理引用和点击回调，最后消费者释放输出 RT；无消费者时不登记捕获 Pass。池内对象不保留 GPU 租约。外观页面仍有局部玻璃消费者时应按真实消费者统计，不能仅用“遮罩Solid”断言整个 UI 零采样。

遮罩会话释放前只撤销其自身借出的 lease，局部 Group 随后按自身设置重新采样；旧会话迟到释放不会撤销新借用。借用者不负责 Dispose 外部 lease。显式 RefreshBackdrop 关闭遮罩、改为 Solid/Off 或命中逻辑拒绝门禁时，同页局部玻璃仍保持独立配置；视图隐藏时撤销采样，重显时重新配置。

当前后端仅面向 URP17、单显示目标和完整 viewport；部分 viewport、XR、其他管线保持明确 Solid 回退。空闲层池耗尽也回退，不覆盖已有业务层。移动真机、其他图形 API、多显示器和 Player 构建需对应验证。当前任务的实测范围与未完成项以任务实施/独立验收记录为准，接口说明不表示已通过所有平台验收。
