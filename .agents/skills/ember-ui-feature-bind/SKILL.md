---
name: ember-ui-feature-bind
description: 为指定 Ember EUI 接入配置驱动的功能开放，完成条件配表、业务只读数据与变化流适配、可选装配启用、展示和点击绑定及验证；重复调用更新原接入。适用于隐藏解锁、灰态锁提示与门槛调整，不用于永久解锁存档或服务器权限。
---

# Ember UI 功能开放接入

把指定 UI 入口接到同一份功能规则，交付真实配置、数据接线、启用和可观察结果。只处理用户指定工程与入口；框架包和技能安装不会替项目自动开启业务。

## 读取实际能力与既有接线

读取项目规则并通过 UPM 实际解析位置找到 com.ember；完整阅读实际包内 Documentation~/manual/ui-feature-gate.md 及项目测试规范。消费项目无需框架开发仓库的 docs/dev。核对 Ember.UPMManager.Editor.EmberAISkillCapabilities.Check("ui-feature-bind-v1") 与 Ember.FeatureGate.Editor.EmberFeatureGateSetup.InspectProject()，再读当前公开签名；报告通过不替代源码和业务核对。

本技能最低框架版本为0.28.0，并要求真实 ui-feature-bind-v1 能力。已发布0.27.0不包含这次能力；开发工作区曾使用相同版本号不作为消费安装依据。

缺能力时说明缺少的 API、当前包来源/版本和恢复路径：UPM Manager 正式升级、完成编译、更新技能并重载会话；不写 PackageCache，不自行改 manifest/lock 或静默升级。相同版本号不保证能力相同。

定位目标 Prefab GUID、父 Logic 类型、稳定 slotId 与 featureId，检查已有配置、源、条件、Module/纯实例服务和点击 handler。以这四项作为重复调用身份。已有装配者优先复用，不能因为没有 IntegrationAttribute 就新建第二个 Module。同 ID 定义不兼容时保留现有业务并报告冲突。

## 配置、数据与启用

- 复用项目功能表和具名 EmberFeatureId 常量。缺少时创建四个随包 Row 的 Table Definition/源表；RowScript 指向实际包脚本，不复制 Row 类型。源表与 Definition 按项目目录规范落盘。
- 按参数编译 EmberObservedConditionDefinition/EmberObservedLeafPlan，声明全部依赖；context.TryGet 失败用 EmberConditionLeafState.FromDiagnostic 关闭。依赖项目自己的只读接口，先提交数据再通知。没有真实业务源时交付接口/配置与明确缺口，不生成恒真数据适配。
- 数据当前值、readiness 与 UniRx 变化流同时接入 EmberConditionSource<TRead>。精确 key 用 KeyChanged；无 key 旧事件明确用 SourceInvalidated；释放仅移除自己的订阅。工作线程来源显式切主线程。
- 已有表/业务装配者持有 Host 并注册 IEmberFeatureGate 时复用。否则在项目业务模块创建继承 EmberFeatureGateModuleBase<T> 的项目类，显式 [EmberModule(实际Phase, Enabled=true)] 和 [EmberFeatureGateIntegration]，自行加载所需四表并接线；不默认开启 GameTableModule，不依赖同 Phase 扫描顺序，不新增 Manager。异步业务以稳定源和当前 readiness 接入。
- 首次新增表走 EmberTablePipeline.BakeAndGenerateAll()；只改值优先 BakeCurrent，有 schema/表清单变化时重新生成。运行 EmberFeatureTableAdapter.TryBuild / EmberFeatureGateTableValidator.Validate 的语义校验，不能只凭表烘焙成功。错误拒绝部分旧开放配置。

## EUI 与点击

已有 UI 只补必要绑定，保留原条目及 IsFramework 标记。在保存后的 Prefab 上调用 EUIBindingCodeGenUtility.TryRegenerateCode，读取真实 Binding 再修改用户代码。新 UI 经 EUICreationService.TryBuildPlan/Create；不手改生成区，不用运行时 Awake 拼 UI。消费端受保护 Framework Page 继续遵守保护，可用真实 ControlMap/用户 partial 或正常创建业务 Item，不切模式绕保护。

在父 Logic.OnInit 建一个 EUIFeatureBindingScope(service, ownerRoot) 并 TrackDisposable，按稳定 slot 绑定子控件。OnShow 重新解析服务、SetService、Resume；OnHide/OnClose Suspend；OnReopen 显式 Refresh 或按新上下文替换 slot；OnDispose 清字段。锁定隐藏子控件不会停止父订阅。Pause 默认保留监听；若暂停需成对恢复。用户文件已有同名 override 时修改原方法，不追加冲突方法。

Hide 不能控制 owner 根/祖先。Disable 要用 EUIButton.Enable 或 Selectable.interactable，视觉使用真实 EUIButtonEx 状态节点或专用 CanvasGroup。锁图标/文字回调接完整状态，Custom 提供 restore。灰态可点提示需要真实 EUIButtonEx：已有 EUIButton 包装器使用 CanClickWhenDisable，生成字段为原生 Button 时使用 EUIFeatureTarget(go, buttonEx, visual, canClickWhenLocked:true)；普通 Button 禁用后不回调，选持续提示或独立命中区域。不要写页面根输入状态。

用户已有点击 handler 最前面只加入一次 service.Query(featureId) guard，失败显示项目原因，成功继续原操作。保留原事件注册/释放，不能重复 AddListener、覆盖 OnClick 或 RemoveAllListeners。非 UI 业务入口也用相同 Query，不能信任展示缓存 bool。其他业务写显隐/交互时使用 scope 的 SetBaseVisible/SetBaseInteractable 或统一 presenter。

## 重复调用与实际验证

用户只改门槛时只改对应参数源行；增加条件复用 featureId/Module/Prefab/slot 和原参数 ID，增加明确节点与边。重新读取真实资产和调用关系，不把接入回执当作运行时真相。需要时保存项目自有回执记录上述身份、文件和启用阶段，避免重复装配。

按项目规则主动经 Unity MCP 请求编译，确认本轮编译/域重载与 Console，然后执行指定入口的限定验证：无历史事件首值、未满足隐藏、AND 左仍 false 时右源改变、满足自动出现、bool不变进度变化、回退锁定、点击/业务 Query 一致、页面关闭重开/缓存/重绑/目标释放后的订阅与回调数量回基线。第二次改门槛/增条件后再验证，并核对只保留一个配置 key/Module/slot/点击处理。不要用单独编译或脚本文案检查代替行为。

交付改动文件、配置/启用位置、目标身份、实际编译与行为结果及缺口。区分本仓库隔离样例、真实外部产品和正式 bundle/发布安装；未执行的步骤如实保留。提交/发布/模板 Save/Bump/部署仍遵循原授权，不为测试接入扩大范围。
