# 通用红点能力方案 D1

- 任务：20261120-ui-red-dot；2026-11-20，Asia/Shanghai。
- 输入：[需求 R2](requirements.md)、[阶段交接](handoff.md)。R2 的 R14/AC11 已纳入。
- 阶段：方案 D1，供主对话核对后派发实施。本文描述待实现契约和验证计划，不代表实现、编译、测试、独立验收或发布已完成。
- 边界：本轮仅只读产品，新增本文并更新阶段交接；复用当前 checkout，不建分支/worktree、不运行 Unity、不提交或发布。Burner 工程仅供只读参考。

## 1. 核对结果与决策

### 1.1 实际基线

| 对象 | D1 核对事实 |
| --- | --- |
| Git | `codex/release-0.26.0`，`e30a81c7800cbbd65a29917e65973ff1d38074ea` |
| 框架 | `Packages/manifest.json` 的 `file:com.ember`，实际 embedded `Packages/com.ember`，工作区版本 0.27.0 |
| Unity | `ProjectSettings/ProjectVersion.txt`：6000.5.4f1 |
| 正式模板 | `Assets/Editor/EmberEditingTemplate.json`：base 0.12.0，contentHash `cad30f499213dc7c946e32ae45dfffc7`；对应 base metadata 的实时/封存 hash 相同。Assets 仅有 base 文档目录，未发现适用的 base 专属 glossary |
| 原有修改 | 逐一重算 `evidence/baseline/files.json` 的 182 个工作区文件及182个对应备份 SHA-256，两者均182/182一致；分支/HEAD 未变化。原始备份仍在 `evidence/baseline/files/`，不能用 HEAD 代替 |
| 已验收未发布任务 | `docs/tasks/20261120-ui-feature-gate/`；其 156 文件包含在本任务保护基线。`docs/tasks/20261120-skill-bundle-newlines/` 是正式 bundle 构建的相关依赖。字体、QualitySettings、EditorBuildSettings、slnx 等原有修改保留 |
| 已有红点 | `Assets/Game/Module/RedDot/` 四个 C# 文件，没有自己的 asmdef；当前源码搜索未发现模块以外的实际调用，也未发现本项目命名为 RedDot 的配置资产或 EUI。该结论只覆盖本仓库，不代表消费项目没有资产/调用 |
| 模板红点 | base 及六个直接派生模板的 `Assets/Game/Module/RedDot/`，以及六份 `ParentSnapshot~` 中同名四个 C# 文件，与 base 文件 SHA-256 分别一致；没有需要保留的红点定制差异 |

正式派生模板：lane-defense-2d 0.1.6、platformer-2d 0.13.7、source3d-2p5d 0.6.6、topdown-2d 0.1.7、ui-game 0.2.6、visual-novel 0.22.7；全部直接指向 base 0.12.0 / 上述父 hash，且各自实时/封存 hash 相同。版本是核对时现状，不预写发布版本。

### 1.2 现有能力差距

Burner 的 `RedDotModule`、配置、节点、`Component/IRedDotEmbed.cs`、`RedDotNormalEmbed.cs` 和任务业务触发已只读核对。可借鉴的是稳定功能身份、同节点多功能、从子向父传播和首绑刷新；不搬运页面名/按钮名匹配、产品单例、全局红点开关、任务/招募/计时逻辑。其 `BindNode` 覆盖回调以及负数哨兵参与聚合不能沿用。

当前 Ember base 已是上述模型的脚手架：默认关闭的 Gameplay `RedDotModule`，业务枚举和配置资产均位于 Assets。其问题是：

- `RedDotNode.Num` 把数值、显示上限 99 和 -1/-2/-3 形态编码混在一起，父节点读取子节点显示结果，可能丢失计数、产生负数抵消或溢出。
- 建树遇重复/缺引用/多父只告警并继续，可能留下部分树或环；同值也通知，Clear 不向持有旧节点的 UI 发送确定失效状态。
- 没有可复用当前读取/变化流契约、共享源观察、代次释放或正式 EUI 样例。现有事件虽然是多播，仍要求调用者自行首刷、解绑和处理重建。
- FeatureGate 已提供 `IEmberFeatureGate.Query/Observe`、UniRx 源适配、可选 Module 基类和 `EUIFeatureBindingScope`；可复用其生命周期方法与 ServiceLocator 所有权惯例，但红点不得依赖 FeatureGate 的条件/FSM/Table 引擎。

### 1.3 关键决定

| ID | 决定与理由 |
| --- | --- |
| D01 | 通用、实例化、无构造副作用的红点 Host 归包；base 保留可选 Module 和旧资产适配。避免两套引擎，也不新增 Manager |
| D02 | 使用显式节点森林，每节点最多一个父、贡献只挂一个节点；同一节点可绑定任意多个 UI。单父消除菱形重复计数；跨分支复用由显式不同贡献映射表达，不暗中去重 |
| D03 | 存储非负真实计数与独立标记，父级永远聚合有效贡献的原始值；形态与上限只在呈现阶段处理。负数只在旧兼容入口转换 |
| D04 | 激活后主动维护全部配置贡献，按源一次订阅、按 key 路由、按变更分支向上更新；Query 在没有 UI 观察者时也正确。不做每帧全树扫描或按每个 UI 重建业务监听 |
| D05 | 默认采用主线程同步当前读取 + 变化流；可注入自定义来源、纯聚合策略、纯呈现策略和 UI presenter。只提供小接口/默认类，不建设插件发现、策略注册表或通用规则编辑器 |
| D06 | 首订阅同步送当前值，多消费者独立租约；所有状态先整体提交再通知，重入排队、所有释放按实例+代次判断 |
| D07 | EUI 使用强类型节点 ID + 稳定 slot 显式绑定；不根据 Prefab/按钮名称推断业务身份，不改 EUI 生成器或 Binding 生成区 |
| D08 | FeatureGate 是独立可选组合。默认在贡献进入聚合前抑制关闭功能的贡献，保留其原始源状态及恢复监听；显式“只隐藏入口、仍计入汇总”使用已有 EUIFeatureBindingScope 控制入口容器 |
| D09 | 本轮不新增专用消费 Skill。现有 EUI 制作技能足以制作/重生成；公开接入是少量有类型的用户代码与配置，正式手册和真实样例足够。避免扩张 catalog/capability/安装器治理 |
| D10 | base 维护源需改，必须正式 Save/Bump，并正式同步六个派生父基线；实施阶段先完成 Assets/包和自检，版本封存/统一发版由主对话后续发布阶段执行 |

这些是 D1 技术决定，不改变 R2。未发现必须先由用户取舍才能实施的产品语义缺口；实施可自行处理内部文件拆分、数据结构和测试命名，发生契约偏差时如实回报，不为常规选择再索要批准。

## 2. 分层、目录和程序集

| 所有者 | 计划维护源 / 程序集 | 责任和依赖 |
| --- | --- | --- |
| 框架内核 | `Packages/com.ember/RedDot/Runtime/`；`Ember.RedDot.Runtime` | ID、定义、不可变状态、验证、源/手动源、Host、默认聚合/呈现策略。仅 `Ember.Basic.Runtime`、`UniRx`；不引用 UI、FeatureGate、Table、业务程序集或 Odin |
| 框架可选装配 | `RedDot/Integration/Runtime/`；`Ember.RedDot.Integration` | 可选 Module 基类、服务所有权；引用 RedDot.Runtime、Core.Runtime、Basic.Runtime。不提供自动启用的具体 Module |
| 框架 EUI 桥 | `RedDot/UI/Runtime/`；`Ember.RedDot.UI` | Scope、标准 target/presenter；引用 RedDot.Runtime、UI.Runtime、UIExtension.Runtime、Basic.Runtime、UniRx、UnityEngine.UI，必要时 TextMeshPro。Core/UI 原有程序集不反向引用 |
| 可选功能开放组合 | `RedDot/FeatureGate/Runtime/`；`Ember.RedDot.FeatureGate` | 源 decorator，引用 RedDot.Runtime、FeatureGate.Runtime、UniRx。红点 Runtime/Integration/UI 均不引用此程序集；不装配它就无 FeatureGate 查询/订阅 |
| 内核定向测试 | `RedDot/Tests/Editor/` 及需要的 PlayMode 测试程序集 | 仅测试程序集引用 NUnit/Unity Test Framework，按需引用上述可选程序集 |
| base 兼容层 | `Assets/Game/Module/RedDot/`，建议新增 `Game.RedDot.Runtime.asmdef` | 旧 Module/Config/Define/Node facade，引用 RedDot.Runtime、RedDot.Integration、Core.Runtime、Basic.Runtime、UniRx。保留原文件 GUID、命名空间和类名 |
| base 近旁说明 | `Assets/Game/Module/RedDot/README.md` | 只说明旧模块开关、配置映射及指向随包手册；随 base 保存。不额外创造 base 文档顶层规范 |
| 隔离样例 | `Assets/Game/Module/RedDotFixture/Tests/`；`Game.RedDotFixture` 及 Editor/PlayTests | 两种业务源、自定义策略、测试装配者、可复核制作入口；`UNITY_INCLUDE_TESTS`，自定义测试 Phase，不进入生产 Global/Gameplay |
| 样例 UI | `Assets/Game/UI/Runtime/Module/RedDotFixture/`；独立 fixture UI asmdef | UI 中心输出的正式 Page/Item/Binding 用户文件；测试边界、固定 GUID 清单；资源遵循 `Assets/GameResource/Resources/UI/Module/RedDotFixture/` |
| 正式文档 | `Packages/com.ember/Documentation~/manual/ui-red-dot.md` | 框架 API、接入、扩展、组合和旧模板迁移的唯一公共用法；更新包 README/文档导航及 `docs/dev/ember-api-reference.md` 入口 |

`Game.RedDot.Runtime.asmdef` 是对原四文件的局部边界，预定义 Assembly-CSharp 仍能引用 autoReferenced 程序集；消费端已自建业务 asmdef 时需显式加引用，不能声称任意自定义程序集零迁移。新增 Editor 代码若仅为 fixture 制作入口，留 fixture Editor 程序集，不为本次增加常驻工具菜单。无需运行时 JSON/Excel/Table 依赖，也不新增公共业务枚举。

## 3. 公开契约

以下名称是实施目标，允许在保留语义及文档一致的前提下做必要小幅命名调整；不能只交付形似 API 的空壳。

### 3.1 身份、定义和状态

- `EmberRedDotNodeId`、`EmberRedDotContributionId`：不同 readonly struct，字符串 Ordinal 比较，拒绝空/空白；不自动小写、不取页面名、不从枚举名称推导。
- `EmberRedDotNodeDefinition(id, parentId?, aggregationPolicy?)`：森林拓扑，默认聚合策略；策略对象由装配者注入，不通过反射或字符串查找类型。
- `EmberRedDotContributionDefinition(id, nodeId, sourceId, sourceKey)`：一个功能贡献映射到一个节点；同节点多个贡献允许，同贡献重复定义拒绝。多个贡献可读取同一 source/key，Host 共享读取；若映射到同一祖先汇总，则按明确的多个贡献计数，文档提示避免无意重复。
- `EmberRedDotDefinition`：复制并冻结节点/贡献列表，不能持有调用方可变 List 的运行引用。提供程序化构造；旧 `RedDotConfig` 通过 base 转换器接入，无需本轮再造一套通用配置资产或配表系统。
- `EmberRedDotValue`：`long Count >= 0`，独立 `bool Dot`、可选 `TextMarker`、可选 `SpecialMarker`。marker 由稳定 token 与整数 Priority 组成；框架不把 token 当作内置业务枚举或已本地化文案。可同时有数量和标记；`Empty` 是计数0、无点、无标记。提供 Count/Dot/Text/Special 的便捷工厂。
- `EmberRedDotSample`：`Ready(value)`、`NotReady`、`Unavailable`、`InvalidConfiguration` 及定位诊断。不用负数、null 或“上次好值”表达未知数据。
- `EmberRedDotState`：节点 ID、Status、`long? TotalCount`、保留来源身份的不可变点/文本/特殊候选、`Signal`、诊断；可结构比较。Ready 且未溢出时 TotalCount 是该节点有效子树贡献的精确总数；未知或失败时为 null。Revision/调试计数不参与状态去重。
- `EmberRedDotDiagnostic`：稳定 Code、节点/贡献/source/key、阶段与 message；每代相同诊断日志去重，状态仍可查询。需要的 Code 包括 DuplicateNode/Contribution/Source、NodeMissing、ParentMissing、Cycle、ConflictingParent、SourceMissing、UnknownNode/Contribution、DataNotReady、SourceFault/Completed、ReadFault、CountOverflow、InvalidValue、StrategyFault、Inactive、Disposed、ReentrantLoop。

拓扑定义不绑定图片、组件、资源路径或 FeatureGate 类型。配置导入可以是调用方自己的 SO/表/网络数据，只需转换为该定义；后续引入其他数据形式不必改内核。

### 3.2 当前读取与变化流

```csharp
public interface IEmberRedDotSource
{
    string SourceId { get; }
    bool IsStatic { get; }
    EmberRedDotSample Read(string key);
    IObservable<EmberRedDotChange> Changes { get; }
}

public interface IEmberRedDotService
{
    EmberRedDotState Query(EmberRedDotNodeId node);
    IObservable<EmberRedDotState> Observe(EmberRedDotNodeId node);
}
```

`EmberRedDotChange` 明确区分 KeyChanged(key)、SourceInvalidated 和 ReadinessChanged；后两种重读该 source 的全部配置 key。`SourceId` 在一次激活内唯一。key 是来源拥有的稳定领域标识，允许空字符串表示来源唯一总体值；它与 SourceInvalidated 通过 Kind 区分，不用空 key 隐式广播。

默认提供：

- `EmberRedDotSource`：委托 `Func<string, EmberRedDotSample>` + `IObservable<EmberRedDotChange>` 的小适配器，可包装领域只读接口；不会把业务对象转换为 ServiceLocator 单例。
- `EmberRedDotManualSource`：拥有当前值字典和 UniRx 流，`Set(key,value)` / `Clear(key)` / `SetReadiness(...)`。字典提交在通知前完成，同值不发事件；未设置的合法 key 默认 Ready(Empty)。只销毁自己的 Subject，不销毁业务对象。
- 旧 EventBus 适配示例：`Observable.Create` 内注册某条业务消息，返回的 IDisposable 只注销本次注册。EventBus 提供“发生变化”，只读接口提供“当前事实”；不以收到过的事件增量代替首值，不全局 Clear/UnregisterAll。

来源线程契约：Host 和来源调用均在创建时指定的 Unity 主线程，跨线程流由装配者 `ObserveOnMainThread`；内核检测越线程访问并给明确异常，不静默加锁或擅自调度。业务必须先提交完整事实，再发通知；多字段事务只发一次稳定通知。无通知的外部状态不会被自动猜到，时钟/存档/服务器同步仍是项目来源的责任。

动态来源 `OnError` 或意外 `OnCompleted` 后，将该源受影响贡献置 Unavailable、清除有效聚合并诊断；不保留过期红点，不无限 Retry。重新 Activate 或替换来源后恢复。`IsStatic=true` 可用空流，不把正常完成当故障，但它的 Read 必须在本代不可变化。Read 抛异常/null/非法值只污染依赖此 key 的贡献及祖先，相关 key 后续有效变化可重新读取恢复。

### 3.3 Host 生命周期与装配

`EmberRedDotHost : IEmberRedDotService, IDisposable` 提供 `Activate(definition,sources)`、`Deactivate()`、`IsActive`、`LastActivationResult`；构造不加载资源、不注册服务、不订阅。Activate 返回结构化结果，不以日志代替结果。

推荐可选 `EmberRedDotModuleBase<TModule>` 持有稳定 Host，并以 `IEmberRedDotService` 注册 ServiceLocator。派生项目 Module 显式 `[EmberModule(phase, Enabled=true/false)]`；构造不读业务实例。在 OnInit 中由唯一装配者准备只读源/配置后 Activate，成功才注册服务。已有注册且并非同一实例时失败，不能覆盖。OnDestroy/Reset 先让 Host 失活并发布空/不可用状态，再释放本次来源适配租约；只有仍拥有同一服务引用才注销。普通停用不 Dispose Host，以便同一 UI 订阅在重新激活后恢复；最终销毁才 Dispose。

Collector 不保证模块初始化先后，不能靠反射顺序要求邮件/任务/FeatureGate 已启动；由现有装配者控制顺序，或源明确返回 NotReady 并在就绪时发 ReadinessChanged。也可完全不用基类：由游戏现有 Module 持有 Host，显式传给 UI。

## 4. 拓扑、错误和原子更新

### 4.1 森林规则

节点可为根或唯一父子关系，允许孤立根/空节点、贡献挂中间节点；叶与中间节点都可有本地贡献。拒绝空 ID、重复 ID、缺父/缺节点/缺 source、环、自父以及旧链转换产生的冲突父关系。新定义每节点只有一个 Parent 字段，从结构上不能出现多父；旧配置链的重复一致边可去重，冲突边必须报错。

一个贡献只能有一个定义和一个落点，不能同时手动与来源写入。需要两个独立贡献叠加时分配两个 ContributionId；只是同一个红点显示在不同页面时，两处 Observe 同一 NodeId，不创建重复贡献。

### 4.2 激活原子性

1. 对传入定义/来源做快照，验证全部身份、边、依赖、策略和拓扑排序，先得到完整候选计划。
2. 开始替换时递增 generation、断开旧来源；准备新源订阅并缓冲同步通知，再逐唯一 source/key 读取首值。整个事务期间不对外发布部分节点。
3. 所有节点状态计算并提交后，按确定顺序通知已有观察者，再处理缓冲变化。订阅的同步首发/同步重入不能落到尚未建立的计划上。
4. 验证失败：Host 不活跃，完整诊断为 InvalidConfiguration；旧代有效状态失效，所有现存观察者得知清除；无候选来源残留监听。动态数据 NotReady/Unavailable 不是拓扑失败，可以激活成功但相关节点失败关闭。

不采用“失败保留旧树继续显示”的默认策略，因为旧树已经不能代表请求的新配置。未知 Query/Observe 节点返回 InvalidConfiguration(UnknownNode)、不可见；未知手动 key 不会创建拓扑，未映射 key 的变化忽略。

同一变更先重读受影响唯一 source/key，再更新相关贡献与其祖先缓存。每轮事务先计算并提交全部最终节点状态，后通知，保证回调内 Query 父/兄弟看见同一提交。无关 source/key 不读取、不重算；语义相同的值不通知 UI。实现可选择局部重算或祖先缓存，不要求本轮建设复杂增量树库；不得每帧扫描。

## 5. 计数、形态和策略扩展

### 5.1 不可变的真实数据规则

- Count 非负，0 只清除数值；仍有 Dot/Text/Special 的复合值依旧有效。`Clear` 清除此贡献的全部形态。
- 数量用 checked long 累加；不 clamp 为99、不把布尔点当1、不把标记当负数；父级输入为有效贡献的原始数据，不是子 UI 显示值或策略输出。
- 相同有效贡献在一个子树内只计一次；不同贡献即使读同一来源 key 仍是显式不同贡献。
- 超过 `long.MaxValue` 时该节点及依赖其子树的祖先为 Unavailable(CountOverflow)、TotalCount=null、默认隐藏；子节点自身未溢出则仍可正常查询。不会环绕成负数或偷偷饱和。减回范围后按原始存储重算并恢复。
- 默认严格就绪：任何参与贡献非 Ready，则所在节点/祖先按 InvalidConfiguration > Unavailable > NotReady 取最高失败状态，默认无 badge；其他健康分支独立可用。没有贡献的节点是 Ready Empty。该策略避免对不完整的父汇总展示误导数量；业务若要健康来源独立显示，应分节点或在明确自定义源中定义降级规则。

### 5.2 默认聚合与默认呈现

Host 始终维护真实 `TotalCount` 和完整可用标记候选；它们不能被可注入策略改写。默认 `IEmberRedDotAggregationPolicy` 根据该节点全部有效贡献生成 `EmberRedDotSignal`：非负 Count、Dot、文本候选、特殊候选。默认 Count=TotalCount、Dot=任一 Dot、标记按 Priority 降序再按 ContributionId/Token Ordinal 排序选出胜者。数据枚举顺序、Dictionary 顺序和 UI 绑定顺序不能影响选择。

策略输入是只读 `EmberRedDotAggregationContext`（真实汇总+带身份的有效贡献快照），输出只影响本节点 Signal；祖先仍使用原始贡献，禁止把子节点 Signal/截断结果喂给祖先。聚合接口支持例如“同组只显示最大值”或“任意待办只显示点”，又能通过 State.TotalCount 查询真实总数。策略必须纯、确定、无外部订阅；若依赖外部事实，应把它声明成来源，不能在策略中偷偷读单例/时间。策略输出非法负数/抛异常时本节点 StrategyFault、隐藏；祖先的原始数据汇总仍有效。

`IEmberRedDotPresentationPolicy` 把 State.Signal + 显示选项转换为 `EmberRedDotPresentation`（None/Dot/Number/Text/Special、显示数值/marker token、是否超上限）。默认选项和顺序：

| 条件（按顺序） | 结果 |
| --- | --- |
| State 非 Ready 或无有效 signal | None，清除上次形态 |
| 允许 Special 且有特殊候选 | Special |
| 允许 Number 且 Count>0 | Number；默认上限99，超过显示 `99+`，真实数值仍在 State |
| 允许 Dot 且有显式 Dot 或 Count>0 | Dot（显式点，或不支持 Number 时的数量降级） |
| 允许 Text 且有文本候选 | Text，默认 New token 由 presenter 映射 |
| 允许 Dot 且仍有文本/特殊候选 | Dot（不支持该标记形态时的最后降级） |
| 其余 | None |

新默认四形态均允许，单独的 Text 显示文本；明确同时存在 Dot 或数量降级时 Dot 优先于 Text。顺序即 Special > Number > 显式 Dot/数字降级 > Text > 不支持标记的 Dot 降级。显示上限必须>0；未传上限用99；纯呈现最多处理字符串，不修改 Host。

例如 Count=160、Special=warning：真实总数160，默认 Special，禁用 Special 后 Number=`99+`；Count=3 + Dot + New 显示3；Dot + New 显示点；只有 New 显示文本；只有 Special 但禁用 Special/Number/Text 且允许 Dot 显示点；全部禁用显示 None。父节点可显示 200，子节点分别展示 `99+` 与 New，父级计数不受这些形态影响。

旧兼容层保留原显示配置的优先语义（Special > Number > Dot > Text）和数字 cap99 的 int 投影，见第8节；它是展示迁移边界，不能反过来定义通用内核。

扩展点由构造/Bind 参数直接注入接口或委托，不把“显示模式 enum”作为唯一扩展方式。默认 presenter 可由调用方替换为图标/动画/本地化/New 文案；无须修改内核或扩张配置语言。

## 6. 共享观察、重入和释放

- `Query` 同步返回缓存的当前提交；激活尚未开始为 NotReady，失活为 Unavailable，最终 Dispose 为 Unavailable(Disposed)。
- `Observe(node)` 每个订阅先注册独立 listener，再同步发送当前值；不是仅送未来变化。每节点共享 channel，多 UI 不产生多个业务源订阅。UI 取消只移除自己的 listener；来源订阅由 Host 激活生命周期持有，而非由 UI 引用计数持有。
- channel/listener 都有身份与 Active 标记；分发对 listener 快照迭代，每次调用前复核 active、当前 generation 和提交 revision。首值回调里解绑自己、订阅第二个消费者、Deactivate/Activate/Dispose 都不能误删第二个消费者的 channel。
- 任意回调可引起业务写值；重入的源变化进入 pending key 集合，在当前通知轮结束后合并处理。若分发过程中发生新事务/generation，停止发送旧代余下值，转发最新值；不允许 UI 先收到新代 Empty 再被旧代值覆盖。
- 回调内 Query 看到已经提交的状态。Observe 回调异常单独记录 ObserverFault，不阻断其余消费者，不把观察者异常当作业务源故障。
- 循环重入采用有界 drain（建议每次最多64轮，内部常量）：超限则失活本代、通知 ReentrantLoop/空状态并断开源，不挂死主线程；下一次显式 Activate 才恢复。有限多次正常重入不丢最终值。
- Deactivate 递增代次、停源、提交不可用状态并通知，但保留服务观察者；重新 Activate 后它们得到新首值。Dispose 在发布最终状态后完成 observer，后续释放幂等。旧源的迟到 OnNext/Dispose 不影响新代。
- 需要使用 UniRx `SingleAssignmentDisposable` 或等价机制，先登记占位租约，再接入可能同步首发的 Observable；不能在 Subscribe 返回后才赋值，从而漏掉首值回调触发的释放。

## 7. EUI 接入与真实样例

### 7.1 Scope 契约

`EUIRedDotBindingScope(service, ownerRoot)` 由页面/Item 的父 Logic 持有，提供 `Bind(slotId,nodeId,presenter,policy?) -> IDisposable`、`Unbind(slotId)`、`SetService`、`Resume/Suspend/Refresh/Dispose`。Bind 使用有类型 ID，slot 只在本 scope 内唯一，与节点无关；同 slot 重绑替换旧绑定，旧返回句柄按槽实例+epoch检查，仅释放自己。

标准 `EUIRedDotTarget` / presenter 持有 badge 容器和独立 Dot/Number/Text/Special 子控件引用，生成 Binding 负责取得引用，用户文件负责创建 target。目标可以是 EUIComponent 或标准 Unity 控件，也可注入 `IEmberRedDotPresenter` / 委托实现。默认 presenter 每次先清上次形态再展示当前形态，数值本地化与 token→文本/图片映射由调用方处理，不硬编码产品文案。

Scope 只能拥有 badge 的显示属性，不接管按钮 interactable、业务 EnableState 或页面根。自定义 presenter 也需声明其目标对象/属性所有权和存活检查，不能成为绕过租约校验的无身份回调。拒绝把 ownerRoot/祖先作为自动隐藏目标；同一 badge 的相同属性只能有一个活跃绑定，重复所有者报错而不抢占。释放本绑定后清 badge，旧租约不得清掉新绑定；需要恢复基准时由显式 restore 回调完成，不能无条件恢复旧按钮可交互状态。目标 Destroy 立即释放本槽；owner Dispose 释放全部本槽，不能依赖 badge 的 OnDisable 自动解绑。

### 7.2 生命周期接线

| 实际 EUI 活动 | 用户文件接线与预期 |
| --- | --- |
| OnBind | 只使用中心生成的控件引用；不订阅 |
| OnInit | 创建 Scope/标准 presenter，TrackDisposable；静态 slot 可 Bind；Scope 初始暂停 |
| OnOpen/OnReopen | 根据参数选择 NodeId/列表数据，替换同 slot；Reopen 不假设会再次 OnShow |
| OnShow | SetService（若重新解析了服务）、Resume，立刻获得当前值 |
| 页面 OnHide | 可 Suspend 释放 UI listener；Host/业务源仍活跃；OnShow 恢复当前值。单个 badge 因清零/FeatureGate 隐藏不能导致 Scope Suspend |
| OnClose | Suspend；仅 Item 回池保留 Logic 时应 Unbind 本次实体槽/清数据；不依赖只执行一次的 OnInit 在下一借用重绑 |
| OnResetDefault/OnReset | 清显示，不能把本次 OnOpen 设置的实体 ID 再清掉；严格按 Page 与 Item 的源码时序区分打开前/关闭后的重置 |
| OnDispose | Dispose Scope，清 service/target 引用；幂等 |
| EUIItem BeginUse→Show→Hide→Show→ResetForPool→BeginUse | 以 OnOpen/显式 SetData 更新实体；回池结束本次租约，OnInit 不重放；不能照搬 Burner 的 OnRefreshItem，当前 EUILogic 没有该钩子 |

样例必须同时覆盖 `EUIPage` 的缓存 Closed 再开与 Cleanup 后新 Logic，以及 `EUIItem` 保留 Logic 的池化两种不同复用。以实际 `EUILogic.cs`、`EUIItem.cs`、`EUIPage` 的调用序列为准，不能只凭注释推断。默认 UI 中心生成区/EmberManaged 区不改；所有 override 写用户文件，既有 override 原位扩展。

### 7.3 可交付的真实接入场景

1. 两类独立领域：`InboxRead`（未读数量/新内容 token）和 `ObjectiveRead`（可领取奖励数量/特殊警示）。它们是 fixture 接口和对象，不进入包。先写当前事实，再经各自独立流通知；初始已存在数据但没有历史事件也必须首显正确。
2. 通过 EUI 开发中心制作一个 `RedDotFixturePage` 和一个 `RedDotFixtureRowItem`，由真实 `EUIBinding`、生成代码和正式 EUIManager/Item 创建路径驱动；同一 Inbox 节点在页面入口和 Item 同时呈现，汇总根展示 Inbox+Objective。保留制作回执/入口、GUID、生成契约与实际资产清单。
3. Page 验证首次显示/清零/恢复、两消费者独立释放、HideViewOnly/Restore、Pause/Resume、Reopen、缓存再开、Cleanup；Item 验证实体 A→B 同槽替换、旧句柄释放、隐藏/恢复、回池再借用及目标 Destroy。
4. 自定义来源：`ObjectiveRedDotSource : IEmberRedDotSource` 包装领域只读接口和旧 EventBus 注册，验证相关 key 更新、无关 key 不读、未就绪与恢复、Dispose 只注销自身。
5. 自定义策略与呈现：提供纯 `MaxCountAggregationPolicy`（两个贡献3和5，TotalCount=8，Signal.Count=5；父默认汇总仍为8）及自定义 presenter，将特殊 token 映射为彩色图标/“!”；在真实 EUI target 上验证，无需改 Host 或生成器。默认策略仍单独验证。
6. FeatureGate 组合在同一 fixture 的独立用例中显式装配；另一个用例完全不注册 FeatureGate，红点独立可用。测试完成清理本轮服务/订阅、退出 Play/恢复先前场景，保留证据和样例资产。

fixture 代码用测试专用 asmdef、启用特性和自定义 Phase 隔离；UI资源需标准输出但不得因存在于 GameResource 就进入 base。所有 fixture 路径和上任务 FeatureGateSkillFixture 都列入保存排除清单，见第9节。

## 8. FeatureGate 可选组合与旧 API 迁移

### 8.1 可选 gate 语义

提供 `EmberFeatureRedDotSource` decorator：包裹一个 RedDot source、`IEmberFeatureGate` 和明确 sourceKey→FeatureId 映射。没有映射的 key 原样通过；一个 key 最多一个 feature，如需复杂组合由 FeatureGate 本身定义组合功能。只在 decorator 的 Changes 被 Host 订阅时建立源/功能监听；每个不同 feature 一条共享 Observe，映射多个 key 时只使相应 key dirty。解除本次租约时只释放本次监听，不 Dispose 被包装的业务源或 gate。

| 功能状态 | 默认有效贡献 / 传播 | 恢复 |
| --- | --- | --- |
| Open | 读取底层当前 sample，按实际状态聚合 | 正常更新 |
| Locked / NotReady / Unavailable / InvalidConfiguration，或传入 gate 缺失 | Ready(Empty) + 抑制原因；从该节点和全部祖先排除，不展示过期红点 | 保持 gate 监听；Open 时重新读取当前底层事实，不等待另一个业务事件 |

抑制原因可从 decorator 诊断查询，不将“功能关闭”伪造为“源未就绪”毒化整个健康根节点。底层源当前事实仍由 source 保存；不 Set/Clear 业务值、不修改永久解锁数据、不持久化。本代源流故障仍应记录，关闭期间 badge 保持空，解锁后明确 Unavailable，不能恢复过期缓存。

显式的另一个策略“只隐藏本地入口、仍计入父级”由现有 `EUIFeatureBindingScope.Hide` 绑定外层入口容器，红点 Scope 只绑定内部 badge；不使用上述 source decorator。两种方式不可隐式混用；手册用对比表说明父级是否计数。禁止两个 Scope 同时写同一对象的同一 active 属性；父容器被 gate 隐藏不停止其 Logic 对内部 badge 的恢复监听。红点独立项目无需引用、注册或构造 decorator，不强制启动 FeatureGate。

### 8.2 base 兼容实现

保留 `Game.Module.RedDotModule`、`RedDotConfig`、`RedDotUIItemData`、`RedDotData`、`RedDotType`、`RedDotUIItemType` 与原 `.meta`。旧枚举显式固定数值 Mail_Unread=1、Task_Daily_Reward=2、Main_Mail=1、Mail_Tab=2，后续只能追加，不按名称重生成序号。配置 `items/datas/id/uis/showAs*` 字段名、类型及序列化布局保留；不删除或改 GUID，不要求用户资产另存。

转换器将旧枚举数值映射为 `legacy/node/<int>` 与 `legacy/contribution/<int>`（不依赖 enum.ToString），按外→内链生成唯一父边、贡献挂最内层；多条贡献共享节点可行。重复 item、重复功能、空链、null项、缺引用、链内重复节点或冲突父级全部验证失败，替代旧“告警后部分继续”。仅一致的公共边去重，不悄悄修补歧义。

旧 `Initialize(config)` 保留签名，内部调用新引擎激活；新增可返回诊断的 TryInitialize/LastActivationResult。null 或不合法配置使旧代失效并通知清除，不继续显示上次状态。默认 `[EmberModule(Gameplay, Enabled=false)]` 保持，不通过模板偷偷启用。

旧 `SetRedNode(type,int)` / `RedDotNode.SetNum(type,int)` 转换：正数→Count，0→Empty，-1→Dot，-2→Text(New)，-3→Special(legacy-special)。其它负值→InvalidValue、当前贡献失败关闭并告警；下次有效写入可恢复。未知功能不创建节点并给诊断。SetNum 的 type 必须属于当前 facade 节点的已配置本地贡献，否则拒绝；节点不再成为绕过拓扑的写入口。

`RedDotNode` 改为本代只读 facade，Num/ShowAs*/ItemType、NumChanged 以及 Parent/Children 查询入口保留。Parent/Children 只暴露兼容拓扑快照，外部修改 List 不影响引擎；新代码改用 Host Query/Observe。Num 和 `GetRedNodeNum(type)` 保持终点节点的旧 int 显示投影（特殊/数字/普通/文本以及数字最大99），避免现有 UI 把负值当真实计数；新增 `State`/`QueryContribution` 或明确的真实 count 读取用于新代码，不改变旧方法为“纯贡献数量”而破坏调用者。

旧 facade 事件只在该兼容投影变化时通知；新 Observe 则在完整状态变化时通知。重建/Reset/停用将旧 facade 置失效、Num=0并最后通知一次，断开其内部 Host 订阅；旧事件监听随后清理，旧 SetNum 不可写入新代。旧持有者必须在重新 Initialize 后重新 GetNode，这与旧树重建会替换节点的边界一致；正式新 EUI Scope 观察稳定 service/node，自动恢复。单个旧事件监听者释放不能清除其它监听者。

迁移示例须包含：原 SetRedNode 调用保持；旧 event→新 Observe+当前首值；旧 Num→State.TotalCount；原序列化 config 通过转换器直接加载；新可复用来源使用业务自己的稳定 ID。新内核永不识别 -1/-2/-3，只有兼容边界保留这些常量。

## 9. 模板正式落盘、版本与发布依赖

### 9.1 范围和时序

本次属于“框架 + base 模板升级”，不是 UnityFarm 来源变更，也不修改 Burner/外部消费项目。框架包新增通用能力；base 仅更新兼容四文件、局部 asmdef/说明及必要 meta，不把 fixture/FeatureGate 可选模块默认启用或游戏业务规则收进模板。

实施阶段先在 Assets 完成兼容层、包、样例与定向自检，不提交/推送/提前升版。独立验收先覆盖源码与真实 UI；发布阶段正式 Save/Bump/父级同步后，对 AC08 和受影响内容做最终定向复核。独立验收初轮的 AC08/AC10 若尚待正式操作，明确“待发布阶段验证”，不能预写整体通过。主对话可把该最终检查交回同一验收对话，不需要新建第四个验收角色。

### 9.2 保存前必须解决的实际差异

已核对 `EmberProjectSetup.CopyProjectBusinessLayer`：SaveTemplate 会完整复制 `Assets/Game`、`Resources`、`Ember/Editor`、`Settings`、`GameResource`，只剥离少量 dev 场景对象，**不会排除 Tests/fixture，也没有选择文件保存参数**。不能直接执行 Save 后再手工从模板快照删内容。

发布阶段使用以下已有授权下的保护事务，不新增通用保存器或篡改模板机制：

1. 重新只读比较全部受管 Assets 与已保存 base，按文件列出本任务白名单、已有草稿/fixture、预期 dev 场景剥离；不能只看 Git 已跟踪差异。制作当前全部例外文件（含meta/目录）的原字节备份和 SHA，并记录当前场景、是否脏、模板身份。
2. 暂时移出所有非 base 的 fixture 成套目录及其meta到本任务 `.utmp` 保护区，包括上任务 FeatureGateSkillFixture 的业务、UI、UI资源和表源；暂时把受管范围内无关已修改文件还原为已保存 base 的对应字节，例如 DefaultLightSans.asset。仅在备份哈希确认、无并行写入、路径受控后操作；不使用 git reset/stash覆盖整个工作区。包内无关字体和 ProjectSettings 不属于上述受管复制范围，保留原样。
3. 通过 Unity 资产操作或在受控 AssetDatabase 编辑事务内成套保留meta，避免中间缺脚本导入；不要在保护窗口运行产品/测试或关闭编辑器。若有无法安全临时保护的未保存场景/外部编辑，暂停 Save 部分并回报，不擅自丢弃。
4. 用项目中心正式 `EmberProjectSetup.SaveTemplate("base",...)`（通过 Unity MCP 调用其正式 API 或面板）保存。核对模板新旧差异只有本任务白名单和已说明的标准剥离，没有 fixture/字体等夹带；再按发布版本计划显式 `BumpTemplateVersion` 封存。
5. 无论保存成功与否，在 finally 恢复所有临时保护文件的原字节/meta、目录与场景状态，逐文件 SHA 对照；恢复失败时停止后续发布并保留备份。任务的真实变更保留，不把原有用户修改算成本任务修改。恢复后通过 Unity MCP 刷新/编译，重新核对已验收运行基线。

发布前检查结果应证明“已保存模板内容”与“恢复后的开发 Assets 含测试夹具/草稿”是有意且已登记的差异，不要求把两个完整目录 hash 强行对齐。若现场无法实施这个受控保护窗口，保留源码交付和未封存状态，不绕过中心复制。

### 9.3 父级同步与版本

base 保存/Bump 后，对六个直接派生模板逐一调用正式 `ComputeParentSyncPlan`/`ComputeParentSyncPreviewPlan`，检查 O/N/C 路径变化；红点四文件当前无子级改写，预期自动接受父新增/修改。使用 `ApplyParentSync(plan,resolutions,versionBumpField)` 正式更新子 Assets、ParentSnapshot、父指针及封存 metadata，不加载子模板覆盖当前 Assets。存在非红点冲突只读列出，不能以 blanket TakeParent 覆盖玩法定制。

base 是新增公共业务接入/兼容修正，建议下次 minor；子模板按实际内容更新 patch；框架建议下一 minor（当前0.27.0→通常0.28.0），均为发布阶段核对远端/版本策略后的建议，D1不落版本号。框架跨 minor 时正式更新根兼容声明、由父同步继承派生声明；不得手改 hash/父指针。完成后 ValidateTemplateGraph、实际文件 hash、实时=封存 hash、ParentSnapshot=新父 hash、编辑记录指向保存后的 base；六子全部新父基线一致。若已在别的发布动作完成相同封存，不重复 Bump。

### 9.4 合并发布依赖

1. 红点源码/样例/文档的实施与独立验收完成；FeatureGate 受影响定向回归通过，保留它既有验收范围和外部消费限制。
2. 源码/文档/相关技能源选择性提交，由主对话发布阶段执行。新红点无 Skill；已有 `ember-ui-feature-bind` 需要与最终框架API/版本下限复核，不重新建设能力治理。
3. 包含已验收 bundle 换行修复，先有真实技能源提交，再正式生成 `AISkills~/` bundle 并 `-Check`。不手写 sourceCommit，不拿 fixture 安装替代正式 bundle。
4. 正式模板操作和最终复核完成后形成准确发布文件清单；按 `ember-release-framework` 做版本脚本预览/更新、CHANGELOG、发行声明、共享二进制/字体检查、相关定向验证、选择性提交和 annotated tag。
5. 精确核对配置的远端分支与该单个 tag，原子推送并验证 peeled commit；无关字体、项目设置、slnx 等仍保留。AC10 的发布部分只有实际远端核对完成才通过。

## 10. 逐 AC 定向验证计划

以下全部是后续计划。实施执行前完整读取编码规范、API速查、Unity MCP技能及实际工具契约；每批 C#/asmdef改动后必须 MCP 主动请求重编译，取得本轮编译/域重载完成与新程序集/API已加载证据，再读 Console。只刷新返回成功/单次 idle/空 Console 不能证明新代码通过。断连遵守公共规则：先处理未提交的编译请求；无法送达立即提醒手动触发编译，结果不明不重复提交；30秒间隔最多10次恢复，耗尽明确未完成与首错完整堆栈要求。

只运行新增/直接受影响的有限测试类或用例，执行前列过滤和预计耗时；不运行整项目/全量程序集，不用拆批绕过长时测试授权。

| AC | 定向用例及关键断言 | 必需证据 / 边界 |
| --- | --- | --- |
| AC01 | 两类独立业务源分别持有/装配 Host；无FG服务时运行；Module Enabled=false不注册/订阅；无新增Manager、反向业务引用 | asmdef图、元数据、服务/源订阅计数；不把fixture当外部项目 |
| AC02 | 多功能同节点、中间节点本地贡献+子贡献、森林根、Set/Clear；同值/无关key零刷新；重复/缺父/环/冲突链/重复source均失败；失败重激活使旧树不可见且订阅归零 | 完整状态序列、读取/重算计数、结构化诊断；无部分拓扑 |
| AC03 | 四形态单独及混合、不同显示选项、token优先级和ID稳定排序；子160+父40→真实200而UI99+；-1/-2/-3只在兼容边界；long边界/溢出/减回恢复；非法策略输出 | State.TotalCount、Signal、Presentation各层断言，不能仅看字符串 |
| AC04 | 首订阅同步当前、第二/第三消费者共享；首值中自解绑/订阅新消费者；分发中Clear/Activate/Deactivate/Dispose；旧source迟到、旧scope句柄释放、观察异常、重入循环停止 | listener/source计数、代次及有序轨迹；首值重入回归不能省略 |
| AC05 | UI中心真实Page/Item/Binding，正式运行首次/清零/恢复、HideViewOnly/Restore、Pause/Resume、Reopen、缓存与Cleanup重建；Item A→B、Hide/Show、回池再借用、Destroy | 制作回执/GUID/契约、PlayMode断言与至少关键形态/恢复截图；不以临时裸GO替代全部EUI覆盖 |
| AC06 | Inbox与Objective分别当前读取+变化流；无历史事件首值；相关key更新/无关key不读；ReadinessChanged/Invalidated、Read抛异常/恢复、动态源终止/重激活；Module Reset→OnInit | 业务当前值/读取次数、源订阅数与服务所有权回基线；EventBus只释放自己 |
| AC07 | decorator的Locked→Open→Locked及FG NotReady→Open；原值保持，关闭从父汇总排除，Open立即重读；同feature多key共享；另一显式容器隐藏策略父计数保持 | Node/父Count、FG状态与UI可见序列；现有FG真实EUI相关回归，尤其slot基准/首值重入修复 |
| AC08 | 原四文件GUID/序列化字段/显式枚举值；构造或现有旧资产经真实导入加载、Set/Get/事件有效、重建旧facade失效；正式Save/Bump/六子同步后复核 | Assets及模板差异、metadata/文件hash/父图报告、保护/还原SHA；保存前不得标完成 |
| AC09 | 正确Unity实例、compile=request→本轮域重载/新API/MVID→Console，再运行本表过滤测试与真实UI | 请求/完成时刻、实例、Console、run id/过滤/结果；独立验收重新按需求核对，不复制旧结果 |
| AC10 | 手册/注释/样例/最终API逐一核对，内链检查；旧任务相关结果重新对应；正式bundle build/-Check、共享资源检查、模板谱系、版本元数据、精确commit/tag远端核对 | 实施/验收与发布分别记录；未推送/未封存不可预写通过；无关182基线只允许已登记相关文件变化 |
| AC11 | 自定义ObjectiveRedDotSource实际EventBus接入；Max聚合Signal5/Total8/父8；自定义presenter在真实EUI呈现特殊token，内核无改动 | 扩展源/策略在fixture程序集，公开接口编译调用与行为证据；无Burner/UI命名/产品单例依赖 |

FeatureGate 的回归限定为本次组合和共享生命周期直接相关的已有 Runtime/Module/UI 用例（例如既有首值重入和按钮基准用例），不重新全测它的条件编译/Table/Skill所有路径。若本次修改触及某条原已验收实现，再补对应定向用例并登记原因；bundle在正式发布阶段沿既有构建测试范围核对。

## 11. 实施顺序、风险与回退

1. 重新核对 R2/D1、182基线及当前状态，记录本任务可修改清单。先完成 Runtime ID/值/拓扑验证/当前源/默认策略，再实现 Host 原子更新和通知。
2. 先验证无UI时Query、共享源、首值重入、失效与恢复，再接可选 Module 所有权。避免UI测试掩盖底层状态缺陷。
3. 在 Assets 改旧兼容层和局部asmdef，保留GUID/字段；定向验证旧资产与旧调用；不得直接改Templates~。
4. 完成EUI Scope/默认target和中心制作的Page/Item；执行两类源、自定义源/策略/呈现以及FeatureGate可选组合。实施读 `ember-eui-build`，制作依据其正式工具，不由方案阶段生成或运行。
5. 同步随包手册/导航/API速查，列出fixture/生产资产边界；MCP编译和限定自检完成，写implementation.md及逐AC结果，回交主对话安排独立验收。
6. 主对话确认源码与UI验收结果后进入统一发布，完成保护事务、正式模板保存/封存/父同步及AC08/AC10最终复核、bundle和版本发布；再归档。

| 风险 | 控制 |
| --- | --- |
| 聚合与显示再次混用 | TotalCount/原始贡献固定不受策略或上限修改；测试父级跨显示模式始终同计数 |
| 策略接口变成任意业务执行器 | 接口仅纯计算/呈现，外部变化必须进入source；不支持热发现、脚本DSL、任意DAG或持久化 |
| 共享源或首次同步回调造成越代释放 | 先登记占位租约，listener/channel身份、generation/epoch，复用既有FG修复经验但不改其语义 |
| 模块阶段/服务顺序不确定 | 唯一装配者、NotReady来源和稳定Host，拒绝覆盖其他服务；无全局Manager兜底 |
| 旧API投影与新计数含义不同 | 旧方法明确legacy显示值，新State提供精确数值；手册有成套迁移和实测旧资产 |
| 当前Save会夹带已有fixture/字体 | 发布保护事务、白名单diff、finally原字节还原；不可安全保护时停止Save部分，不绕过中心 |
| 样例只验证裸GO而未覆盖正式缓存 | 必需中心制作Page+Item，真实打开/缓存/池化时序证据 |
| 发布后模板仍旧父基线 | 六子正式ApplyParentSync、图与hash一致性；未完成不发布 |

回退以任务实际文件清单为单位：未启用时不实例化服务；项目停用自己的Module/取消来源装配即可停止红点，UI显示Unavailable并清badge。恢复产品改动时从本任务开始前的真实文件/备份还原，保留上任务和无关修改，不reset整个仓库。已Save/Bump的模板通过正式模板事务和已备份基线恢复/新修正版处理，不手改快照/hash。已发布tag不移动；远端发布后发现问题交由主对话补丁发布，消费升级及模板合并另行执行，绝不在消费PackageCache临时改。

D1 已解决本轮主要选择，无已知方案阻断。所有行为验证、模板操作、发布和外部消费结果仍待后续阶段；外部消费项目未被指定，不作接入或产品通过声明。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
