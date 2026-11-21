# UI 功能开放

`Ember.FeatureGate` 把配置中的稳定功能标识映射到当前数据条件。UI 和业务入口均调用 `IEmberFeatureGate.Query`，展示通过 `Observe` 接收首值与后续完整状态。能力为可选实例/Module；安装包或技能不会自动启用任何项目业务。

## 装配与依赖

运行层 `Ember.FeatureGate.Runtime` 依赖 Core 原生条件编译器与 UniRx，不依赖 UI、Table 或项目业务。`Ember.FeatureGate.Table`、`.UI`、`.Integration` 分别连接配表、EUI 和 Module。Core 不增加 UniRx 依赖；生命周期广播仍使用 EmberEventBus。

项目先查现有装配者。已有表/业务 Module 可持有一个 `EmberFeatureGate`，用已加载的 `EmberTableDatabase` 转换定义并激活；不必再建 Module。没有装配者时，在 `Assets/Game/Module/FeatureGate/` 创建项目自己的 `GameFeatureGateModule : EmberFeatureGateModuleBase<GameFeatureGateModule>`，显式声明 `[EmberModule(ModulePhase.Global, Enabled = true)]` 和 `[EmberFeatureGateIntegration]`。Phase 取实际生命周期；Main/自定义 Phase 须显式驱动。基类构造不加载、不注册、不订阅。

覆写 `ActivateFeatures(EmberFeatureGate host)`，自行完成表加载、条件登记与源登记，返回 `host.Activate(features, conditions, sources)`。自己的 `EmberTableEngine` 可用生成 Catalog 加载需要的四表，或复用已有数据库；资源加载沿项目当前资源服务。不依赖同 Phase 的反射顺序，不为功能开放开启项目 `GameTableModule`。覆写 `ReleaseFeatureSources()` 释放本装配持有的适配/表资源；不要释放由别的业务服务拥有的 Subject。

基类成功激活后登记同一 Host 的 `IEmberFeatureGate`，遇到其他 owner 拒绝覆盖。OnDestroy/Reset 停用 Host、注销自身服务并释放源，重新 OnInit 激活同一 Host；单例真正销毁才 Dispose。Enabled=false 是启动扫描开关，不是运行时热插拔。

`Ember.FeatureGate.Editor.EmberFeatureGateSetup.InspectProject()` 只读返回明确标识的集成类型及 Enabled/Phase、功能表存在/缺失清单。它不访问 Instance，不自动接线。没有标识但已有纯实例装配时仍应阅读项目源码后复用。

## 稳定标识与四表

使用 `new EmberFeatureId("UI_PLAYER_INFO")` 或项目 `static readonly` 具名常量。字符串 ordinal 比较，default/空白无效；不按表行号或枚举序号定位。

四个 Row 均随包提供，不复制进项目：

| Table ID / Row | 列 |
| --- | --- |
| ember_features / EmberFeatureRow | Id, RootNodeId |
| ember_feature_nodes / EmberFeatureConditionNodeRow | Id, Kind |
| ember_feature_edges / EmberFeatureConditionEdgeRow | Id, ParentNodeId, ChildNodeId, Order |
| ember_feature_parameters / EmberFeatureConditionParameterRow | Id, NodeId, Name, Type, Number, Boolean, Text, Choice |

所有 Id 为字符串。Kind 使用原生 `true/and/or/not` 或项目观察叶 Kind。边按每父节点唯一且非负的 Order 排序。Type 是 `Ember.Core.Fsm.EmberConditionValueKind`：Number/Boolean/Text/Choice，只使用对应值列。Root/Parent/Child/NodeId 已标注 `EmberTableReference`。参数按 Name 匹配规格，源表列顺序不改变语义。

Definition 放项目 `Assets/Game/Table/Definitions/`，RowScript 指向随包对应脚本；源表放 `Assets/GameResource/TableSources/`；bytes 默认 `Resources/Config/Tables/`。第一次新增 Definition 后经 `EmberTablePipeline.BakeAndGenerateAll()` 生成 Binding/Catalog，之后只改值可 `BakeCurrent(definition)`；不手改生成文件。生成 Binding/Catalog 不会生成配置行枚举，也不会开启 Table Module。

`EmberFeatureTableAdapter.TryBuild(database, conditionDefinitions, out features, out diagnostics)` 转为原 `EmberConditionExpression` 并复用其校验。也提供四组 Row 的同名重载供离线编辑/测试。重复/空 key、缺失引用、环、重复节点引用、非法参数、未知 Kind、重复 Order 与不可达孤儿均拒绝；任意错误不返回部分可用配置。每棵树最多32层/256节点，可在不同功能根间复用子树。

项目 Editor 可用无运行数据的条件工厂调用 `EmberFeatureGateTableValidator.Validate(database, conditions, out diagnostics)`；应在装配或构建前运行。普通 Table 导出只保证表结构/引用，不等于业务条件语义通过；Runtime Activate 仍做最终校验。

## 读取、通知与观察条件

项目定义自己的只读接口，例如 `IBuildingReadModel.TryGetLevel(id,out level)`、`IQuestReadModel.IsCompleted(id)`。用 `EmberConditionSource<TRead>(sourceId, readModel, ready, changes, isStatic:false)` 接入，登记到 `EmberConditionSourceRegistry`。`ready` 每次读取当前就绪状态，无需先收到历史事件。Registry 在 Activate 时复制；修改读取对象/身份后重新 Activate。

变化键为 `EmberConditionDependency(sourceId, entityId, aspect)`，三段独立比较；空字符串只代表精确空值，不是通配。`EmberConditionChange` 默认 KeyChanged，精确路由；SourceInvalidated/ReadinessChanged 显式影响同源全部已观察依赖。先提交新数据，再发送通知。可选 Revision 仅用于同源单调、每事件递增的版本；不提供时每次都重算，不能把默认0当作重复。

`EmberObservedConditionDefinition(kind,label,parameterSpecs,compile)` 编译时只检查已按规格排序的参数，生成 `EmberObservedLeafPlan(dependencies,evaluate)`。叶计划必须声明读取的全部依赖；动态集合需依赖列表版本或 SourceInvalidated。运行时 `context.TryGet<TRead>(sourceId,out read,out diagnostic)` 读取，失败返回 `EmberConditionLeafState.FromDiagnostic(diagnostic)`；接口不匹配是 InvalidConfiguration，不能当成业务锁定。领域实体不存在由项目叶返回明确的 Locked/EntityMissing 或配置错误。

叶返回 `EmberConditionLeafState(satisfied, reason, fact, current, required)`；原因应是项目可本地化的 code，进度用于展示，不反推规则。编译参数应拒绝非整数/负等级等领域非法值。叶保持纯、轻量，不在读取期间修改业务数据。

服务编译时收集整棵树依赖，运行时先采样全部叶，再用原纯条件计划做 AND/OR/NOT。原 FSM 求值与 trace 短路语义保持；完整叶快照独立记录。错误优先级为 InvalidConfiguration > Unavailable > NotReady > 正常 Open/Locked，故 NOT/OR 不会把缺数据取反为开放。

业务通知使用 UniRx；工作线程由装配者显式 ObserveOnMainThread，服务和 UI 均要求创建它们的 Unity 主线程。旧事件可用 `EmberConditionChangeAdapter.FromRegistration(callback => EmberEventBus.Subscribe<YourEvent>(eventKey, e => callback(mappedChange)))` 适配；无 key 的事件应明确映射 SourceInvalidated。释放仅注销自己的订阅，不清空全局事件。

## 查询、共享和恢复

`Query(id)` 每次读取当前数据，不创建上游订阅；已有观察者时也刷新其快照。`Observe(id)` 每个新订阅者立即取得当前状态，同功能共享重算、同源至多一个上游订阅。一个事件内每个受影响功能只算一次；无关实体/aspect 不采叶。最后一个消费者释放后移除功能 channel 和无引用的上游。新订阅重新读取，不 replay 失效快照。

完整状态比较包括 Status、每叶结果/原因/Fact/进度和结构化诊断。bool不变但进度/锁因改变仍通知；重复同状态不发布。支持 Open→Locked、Ready→NotReady→恢复。每个观察者/Presenter 异常被隔离并经 EmberDebug 报告；配置/源诊断按激活代次去重。

| 情形 | 关闭状态 / Code | 恢复 |
| --- | --- | --- |
| 未激活 / 停用 | NotReady/NotActivated；Unavailable/ModuleInactive | Activate |
| 空/缺功能、非法表或参数、缺源/接口错误 | InvalidConfiguration | 修正配置/接线，再 Activate |
| 源未就绪 | NotReady/DataNotReady | ReadinessChanged/SourceInvalidated 后重读 |
| 读取异常、流 OnError | Unavailable/ProviderFault | 新源重新 Activate |
| 可变源 OnCompleted | Unavailable/SourceCompleted | 新源重新 Activate；真正静态源显式 isStatic=true |
| Dispose | Unavailable/Disposed，然后 Complete | 新 Host |

Activate 替换整个配置代次，先移除旧上游；失败进入配置错误，不继续展示旧 Open。Deactivate 保留下游以便再次 Activate 恢复；Dispose 完成下游并释放全部源。状态回调中可以 Query/释放订阅；不要在回调中 Activate，延后到回调结束。有限 dirty 队列防止无限反馈，64轮仍不收敛返回 ReentrantLoop。

## 父 Logic 绑定与点击

引用 `Ember.FeatureGate.UI`。在父 Logic.OnInit 创建 `new EUIFeatureBindingScope(service, Page.GameObject)`，`TrackDisposable(scope)`，通过真实生成字段登记 `scope.Bind("player-info", id, new EUIFeatureTarget(button), EUIFeaturePresentation.Hide)`。scope 初始 Suspended；OnShow 解析当前服务并 SetService，然后 Resume。OnHide/OnClose Suspend；OnReopen 显式 Refresh 或按稳定 slot 重绑。Pause 默认保留订阅，需要暂停时成对 Suspend/Resume。OnDispose 清用户字段，tracked scope 会被框架先释放。

Hide 只控制子控件 activeSelf，不能指向 owner 根或其祖先。锁定隐藏不会暂停 scope。Disable 接受 EUIButton 或原生 Selectable：前者写 Enable，后者写 interactable。可传专用 CanvasGroup 实现 lockedAlpha（默认0.4）；不修改页面根 CanvasGroup 或调用基础空 SetGray。

锁图标/文字通过 Bind 的 `Action<EmberFeatureState>` 更新；Custom 模式要求 presenter 和 restore 两个回调。不要展示诊断堆栈给玩家。EUIButton 包装器使用 CanClickWhenDisable=true；生成字段为原生 EUIButtonEx 时使用 `new EUIFeatureTarget(go, buttonEx, visual, canClickWhenLocked:true)`，绑定写 SetEnabled 并保留禁用时点击。普通 Button 禁用后不回调，需单独提示区域或持续文本。解除绑定恢复原有业务启用值及原生 interactable。

scope 独占目标属性，重复 target 跨 scope/不同 slot 拒绝。同 slot 替换会释放旧代次，旧句柄 Dispose 不影响新绑定。SetBaseVisible/SetBaseInteractable 修改业务基准；最终值为基准 && IsOpen，不能从上次 gate 写过的状态反推。Suspend 保留租约/表现；Unbind/Dispose 恢复本代次拥有的最新业务基准。普通 Selectable 的 interactable 就是这一基准；EUIButtonEx 另保留绑定前的原生 interactable 命中设置，与业务 EnableState 分别恢复，避免丢失锁定提示命中或显式输入屏蔽。目标销毁时移除绑定；owner 结束时总要 Dispose scope。SetService(null) 采用 ServiceMissing 关闭，下次 OnShow/Rebind 重新解析，无后台服务轮询。

绑定不替换 OnClick 或 RemoveAllListeners。在用户原 handler 最前面调用同一服务 `Query(id)`，失败显示项目锁提示，成功才执行原业务。非 UI 入口使用同接口，不能信任 UI 的历史 bool。该能力默认反映当前满足状态，不提供永久解锁存档、服务器授权或专属业务规则。

## 消费技能与分发

框架级 `ember-ui-feature-bind` 以 Prefab GUID、owner Logic、slotId、featureId 定位接入，首次创建配置/条件/接线并显式启用，第二次复用身份改门槛/组合。运行前检查 `ui-feature-bind-v1` 及上述实际 API；旧包通过 UPM Manager 正式升级，不修改 PackageCache 或静默升级 manifest。

技能源 `.agents/skills` 与正式 `AISkills~/` bundle 分别维护。本能力准备随0.28.0交付，技能最低版本为0.28.0且保留真实API能力检查；已发布0.27.0不具备本轮能力。当前0.28.0候选不是已发布声明；正式分发需技能源提交后由正式脚本构建/检查，再发布和消费端安装。隔离 fixture 验证不等于外部产品或已发布包通过。
