> 正式归档记录。当前状态以 [handoff.md](handoff.md) 和 [独立验收 A2](acceptance.md) 为准；文中非链接形式的 `evidence/` 路径相对于 完整原始资料（原路径 `../../../.utmp/ember-task-archives/20261120-ui-feature-gate/raw/`）。阶段回交中的“待验收”及 A1 失败为保留的历史。

# UI 功能开放方案

- 任务：20261120-ui-feature-gate；方案 D1；2026-11-20，Asia/Shanghai。
- 输入：[requirements.md](requirements.md) R1、[handoff.md](handoff.md) H1、方案任务（原路径 `../../../.utmp/ember-task-archives/20261120-ui-feature-gate/raw/prompts/02-design.md`）。覆盖 R01–R12、AC01–AC10。
- 性质：源码只读核对后的实施方案。本文 API 为计划新增接口，不代表已实现；现有 API 在“事实基线”列明。
- 本轮仅新增本文、更新交接；没有修改产品、测试、资源，没有请求编译、执行测试、运行时探针、提交或构建 bundle。
- 结论：可以交付实施。无需新增用户决策；保留现有完整模式与独立验收安排。实现阶段发现公开 API 的必要调整时更新本文/实施偏差，不能降低 AC。

## 1. 决策、归属与边界

| ID | 决定 | 性质/理由 | 对应需求 |
| --- | --- | --- | --- |
| U01 | 完整模式；主对话调度后续阶段，本仓库独立验收并实际执行隔离接入样例 | 用户已确认，见 R1 与 H1；本阶段不派发下一阶段 | R12 |
| U02 | 不提交、发布、升级依赖、保存/Bump/部署模板，不运行全量或长时测试 | 已有授权边界；正常本地实施与相关增量验证已获授权 | R09–R12 |
| D01 | 保留 `Ember.Core.Fsm` 中现有条件类型/编译器/短路行为，新增独立观察适配层 | 设计选择；没有必要搬文件、改命名空间或复制表达式引擎 | R01、R03 |
| D02 | 包内提供纯实例功能服务、可选 Module 抽象接线、Table 桥和 EUI 桥；具体业务只读接口、条件和数据接线归项目 | 设计选择；依赖始终项目→框架，无新增 Manager | R03、R09 |
| D03 | 变化订阅使用 UniRx，Core 不增加 UniRx 引用；框架广播继续 EmberEventBus | 设计选择；不全局迁移事件 | R04 |
| D04 | 预收集整棵表达式依赖，评估前采样全部叶子，再调用原纯条件计划做布尔规约 | 设计选择；同时解决短路漏订阅、提示进度更新和 NOT 错误取反 | R03、R05、R08 |
| D05 | 稳定标识为 `EmberFeatureId` 强类型字符串，项目可以定义具名常量；本轮不生成行枚举 | 设计选择；R02 允许枚举或强类型标识，现有 Table 不具备行枚举生成。所需新增行枚举生成范围为零 | R02 |
| D06 | 条件表采用标量规范化四表，桥接回原 `EmberConditionExpression` | 设计选择；适配 Table V1，不扩充数组/JSON/表达式文本解析系统 | R01、R02 |
| D07 | 绑定由父页面作用域持有；不把订阅释放绑定到目标控件的 OnDisable | 设计选择；锁定隐藏子控件仍能自动解锁 | R06、R07 |
| D08 | 默认按当前状态开放，可重新锁定；所有未就绪/配置错误均关闭并给出结构化原因 | R08 已确认；不做永久解锁存档、服务器规则或产品逻辑 | R08 |
| D09 | 框架升级归属，无生产 base/玩法模板变化；样例仅隔离测试夹具 | 设计选择；不依赖模板 Save/Bump。正式外部消费项目尚未指定 | R09–R12 |

本需求来自给定 Burner 行为参考，本轮没有在 UnityFarm 发现/验证改动，不修改任何外部工程或 PackageCache。后续若另从 UnityFarm 引入产品需求，应重新按改动分流规则判断，不能自动并入本方案。

## 2. 事实基线与复用点

本轮核对：分支 `codex/release-0.26.0`，HEAD `e30a81c7800cbbd65a29917e65973ff1d38074ea`；Unity `6000.5.4f1 (d550df8bd089)`。manifest `com.ember=file:com.ember`，lock source `embedded`，包版本 `0.27.0`。`Assets/Editor/EmberEditingTemplate.json` 正式编辑身份为 base `0.12.0`，contentHash `cad30f499213dc7c946e32ae45dfffc7`。base 专属 glossary 当前不存在。

Git 状态与 H1 相同；原有 `.gitattributes`、两个字体资源、QualitySettings、`ai-skills.md`、bundle 脚本及换行任务文档/脚本均属其他工作，保留。涉及 `ai-skills.md` 时基于工作区现文增量编辑，不覆盖另一任务说明。

| 实际维护源（相对项目根） | 已核对事实与本方案用途 |
| --- | --- |
| `Packages/com.ember/Core/Runtime/Fsm/EmberFsmCondition.cs` | 原生序列化表达式、Number/Boolean/Text/Choice 参数、按参数名排序校验、AND/OR/NOT/true、最多32层/256节点、非法引用/环/重复引用/未连接节点拒绝、不可变计划及 trace。`Evaluate` 短路，trace 会记录跳过节点；无业务观察 |
| `Core/Runtime/Event/EmberEventBus.cs` | 业务数据推荐 UniRx，生命周期广播保留 EventBus；Subscribe 返回 IDisposable，只允许主线程 |
| `Core/Runtime/Manager/EmberModuleCollector.cs` | Enabled 元数据关闭时不取 Instance；Discover 构造不激活；InitPhase 幂等，再激活为 ResetModuleData→OnInit；DestroyPhase 保留对象。没有模块顺序依赖或运行时改 Enabled 的 API |
| `Core/Runtime/Service/EmberServiceLocator.cs` | Register/TryResolve/IsRegistered/Unregister，可选接口暴露；没有服务变化流。TryResolve 可能执行已有 lazy 工厂，不能冒充绝无副作用的状态查询 |
| `Table/Runtime`、`Table/Editor` | V1 字符串主键、readonly Row/只读自动属性、构造器映射、标量/nullable/现有 enum 支持、string 引用校验；不支持列表/数组/任意嵌套树。生成器只生成 Binding 与 GameTables Catalog，不生成 Row/行枚举 |
| `Table/Integration/Runtime/EmberTableModuleBase.cs` | Resource→Table 的可选 Module 抽象基类；资源就绪后同步加载、Required 失败不 Ready。`Assets/Game/Module/Table/GameTableModule.cs` 现为 Enabled=false，不得默认开启或手改其全文件生成内容 |
| `Table/Editor/Bake/EmberTablePipeline.cs` | ValidateAll/PreviewAll/BakeAndGenerateAll/BakeCurrent 公开。全表生成是生成事务，不等于全量测试；生成后仍需编译。首次增加表要全表生成 Catalog，不能用 BakeCurrent 代替 |
| `UI/Runtime/EUILogic.cs`、`EUIPage.cs` | 真实对象为纯 C# Page 包装与 Logic；OnBind、OnInit、OnOpen、OnShow/Hide、OnClose/Dispose 分开。TrackDisposable 在 BroadcastDispose 中统一释放，早于用户 OnDispose；视图隐藏/恢复不等于关闭/销毁；已有显示页重开只 BroadcastReopen |
| `UI/Runtime/EUIDataBinding.cs` | Capture/TryApply 支持数据代次，但不是观察生命周期容器，不替换它或把 FeatureGate 绑定强塞入内部 Begin/End |
| `UIExtension/Runtime/Components/EUIComponent.cs` | Visible 仅 SetActive，不触发 OnShow/Hide；基础 Enable/SetGray 默认空实现。不能把所有控件都当成支持置灰 |
| `UIExtension/Runtime/Components/EUIButton.cs` | Enable 映射 Button/EUIButtonEx；灰态点击提示仅 EUIButtonEx+CanClickWhenDisable；仍遵守 Button/CanvasGroup 输入屏蔽。OnClick 是委托属性，不能盲目覆盖已有用户处理 |
| `UIExtension/Editor/Pages/EUICreationService.cs` 与 `EUIBindingCodeGenUtility` | TryBuildPlan/Create、已保存 Prefab 上的 TryRegenerateCode 是现有中心入口；用户逻辑与生成区分离；消费端 Framework 模式有保护，不能伪装 embedded 绕过 |
| `.agents/skills/catalog.json`、`UPMManager/Editor/EmberAISkillInstaller.cs` | 框架 catalog schema=1，目前12项；只有单个 requiredCapability，目前仅认识 eui-regenerate-v1。未知 capability 拒绝；不能只加 catalog 字符串 |
| `UPMManager/Editor/EmberUPMAISkills.cs`、Bootstrap、Bundled、Templates | 当前能力通过反射检查精确公开签名；UPMManager 保持零 Core/Odin 直接引用。独立更新、随包补缺、模板兼容路径共用 Incompatibility |
| `.agents/skills/ember-eui-build/` | 已有 UI 中心制作协议，可参考其公开 API 和生成保护，不把“必须另装这个技能”变成新技能运行前提 |

已完整读取根规则、公共工作流/交接模板、仓库架构、目录隔离、术语字典、Unity 验证规则、skill-creator 及公共技能分发相关章节。方案不涉及实际 Unity 验证，本轮不调用 Unity MCP。

## 3. 层次、程序集和文件清单

推荐按现有 Table 的 Runtime/Integration 模式组织，避免 UI 反向依赖可选能力：

```text
消费项目业务只读接口/适配器/Module/用户 UI
   ├─ Ember.FeatureGate.Integration → Ember.FeatureGate.Runtime + Core
   ├─ Ember.FeatureGate.Table       → Ember.FeatureGate.Runtime + Table.Runtime
   └─ Ember.FeatureGate.UI          → Ember.FeatureGate.Runtime + UI.Runtime + UIExtension.Runtime
       Ember.FeatureGate.Runtime   → Core.Runtime + UniRx
       Core.Runtime                → 原依赖不变（不引 UniRx、Table、UI 或业务）
```

实现可合并纯声明小文件，但不得合并破坏依赖方向；所有新增资源/程序集由 Unity 生成正常 meta，测试与 Editor 独立程序集。

| 路径（`Packages/com.ember/` 下） | 新增内容/对外契约 |
| --- | --- |
| `FeatureGate/Runtime/Ember.FeatureGate.Runtime.asmdef` | Core.Runtime、UniRx；若使用日志直接依赖 Basic.Runtime；无业务、UI、Table 引用 |
| `FeatureGate/Runtime/Conditions/` | Dependency、Change、SourceRegistry、TypedSource、ObservedConditionDefinition/Plan、EvaluationContext；复用原纯条件编译器 |
| `FeatureGate/Runtime/EmberFeatureId.cs` | ordinal 字符串 ID 值类型；default/空值无效；实现值比较，无枚举行序转换 |
| `FeatureGate/Runtime/EmberFeatureState.cs` | 状态、叶结果、诊断及值比较器 |
| `FeatureGate/Runtime/EmberFeatureGate.cs` | 纯实例服务/可激活 Host、查询与观察、共享依赖路由、停用和释放 |
| `FeatureGate/Runtime/IEmberFeatureGate.cs` | 查询/观察接口，供 UI 与业务共同消费 |
| `FeatureGate/Integration/Runtime/` | 独立 `Ember.FeatureGate.Integration`，显式依赖 FeatureGate.Runtime、Core.Runtime 及直接使用的 Basic.Runtime；可选抽象 `EmberFeatureGateModuleBase<T>` 与 IntegrationAttribute；无可被 Collector 自动启用的具体公共模块 |
| `FeatureGate/Table/Runtime/` | 独立 `Ember.FeatureGate.Table`；四个 Row 各自文件、表快照→表达式/定义转换与校验；不会自行加载资源 |
| `FeatureGate/Table/Editor/` | 独立 Editor asmdef；公开四表检查/校验入口，可选构建前校验；只在存在功能表时生效，不创建新菜单系统 |
| `FeatureGate/UI/Runtime/` | 独立 `Ember.FeatureGate.UI`；EUIFeatureBindingScope/Target/Presentation；依赖 UniRx 时显式列入 asmdef，不依赖传递引用 |
| `FeatureGate/Editor/` | 独立 Editor asmdef；公开 `EmberFeatureGateSetup.InspectProject()`，只读能力/项目装配诊断，不扫描并创建业务实例 |
| `FeatureGate/Tests/{EditMode,Editor,PlayMode}/` | 定向测试、业务假数据、测试专用模块、UI 实测工具/夹具；分程序集引用对应层 |
| `Documentation~/manual/ui-feature-gate.md` | 正式公共使用/API/数据协议/错误/接入说明 |
| `Documentation~/manual/index.md` 或实际公共导航 | 以当前真实索引为准接入新文档，不凭本文创建重复索引 |
| `UPMManager/Editor/EmberAISkillInstaller*.cs`、`EmberUPMAISkills.cs`、Bootstrap | 增补 capability 检查且保留旧签名/行为，覆盖所有安装路径 |
| `UPMManager/Tests/Editor/EmberAISkillInstallerEditTests.cs` | capability/安装事务定向回归 |

仓库根 `.agents/skills/ember-ui-feature-bind/` 新技能源与 catalog 变更，见第10节。现有 API 速查可增补导航，消费技能不能依赖仓库 `docs/dev`。不计划改 `Core`、`EUIPage`、`EUILogic`、`EUIComponent.Visible` 或通用 Table 生成器。若实施确需改动，先说明证据和最小范围。

## 4. 数据查询、变化和条件适配协议

### 4.1 业务读取与变化同时存在

框架不定义建筑/任务领域接口，更不读取这些领域单例。项目定义：

```csharp
// 计划接口示例，归消费项目或测试夹具。
interface IBuildingReadModel { bool TryGetLevel(string buildingId, out int level); }
interface IQuestReadModel { bool IsCompleted(string questId); }
```

框架提供 `EmberConditionSource<TRead>`：稳定 `SourceId`、只读 `TRead` 对象、当前就绪读取函数、`IObservable<EmberConditionChange> Changes`。`EmberConditionSourceRegistry` 显式按 sourceId 注册，检查重复 ID、空对象和请求接口类型；上下文 `TryGet<TRead>(sourceId, out readModel, out diagnostic)`。泛型查询允许项目自有只读接口；核心不引用接口的具体定义。调用方必须提供当前就绪状态，不能以“是否收到过事件”判断 Ready。

变化值：`EmberConditionDependency(SourceId, EntityId, Aspect)`，ordinal 值比较。示例 `buildings/town-hall/level`、`quests/q_intro/completed`。禁止拼成含歧义的单字符串键；空 Entity/Aspect 不隐式表示通配。`EmberConditionChange` 含 `Kind=KeyChanged/SourceInvalidated/ReadinessChanged`、Key、可选 Revision。后两者显式影响该源全部已使用依赖；数据 key 变化只路由精确 key。源替换/重新装配使用 Host 新代次重建，旧源回调无效。

Registry 在一次 Activate 内冻结；不会在查询中扫描、Resolve 业务单例或惰性创建源。数据就绪可变，但源身份/读取对象变化必须重新 Activate，确保依赖不悄悄漂移。项目若需登录角色切换，用停用→新源/新配置激活这一公开边界。

UniRx 适配：已有 Subject/ReactiveProperty 转成上述流；数据更改先提交读取状态，再 OnNext。源读取与发布都在 Unity 主线程；工作线程来源由装配方显式 ObserveOnMainThread，不能在源未知时偷偷切线程。首次读取不要求 Changes 具有 replay。无历史事件仍可查当前状态。

必要旧事件适配：提供轻量 `Observable.Create` 包装注册函数 `Func<Action<EmberConditionChange>, IDisposable>`，项目用它包 `EmberEventBus.Subscribe<T>` 并映射精确 key；无参事件只能明确映射 SourceInvalidated，说明刷新范围。Dispose 只释放本适配持有的订阅，不 ClearSubscribers/ClearAll。保留查询接口，事件不是状态仓库。

### 4.2 观察叶子与原编译器的连接

`EmberObservedConditionDefinition` 声明稳定 Kind、Label、原 `EmberConditionParameterSpec[]`，以及纯编译函数：按已校验参数产生不可变 `EmberObservedLeafPlan`（固定依赖集合、`Evaluate(context)`→`EmberConditionLeafState`）。叶编译无运行数据访问。项目中建筑叶 `building.level-at-least(buildingId Text, minimum Number)` 和任务叶 `quest.completed(questId Text)` 是样例，归项目；阈值合法性（例如等级必须非负整数）在叶编译时额外校验。

观察编译步骤：

1. 将每个观察叶包装成 `EmberConditionLeaf<EmberFeatureEvaluationContext>`，沿用其参数规格；调用原 Catalog.Compile，对整棵表达式做结构/参数校验。保留原节点 ID、kind、参数与 children，无第二套组合语法。
2. 对已经校验过的表达式完整遍历全部叶子（与求值无关），按规格顺序规范化参数，编译观察叶计划；得到 nodeId→leafPlan 和全依赖去重集合。
3. 包装叶的 Query 仅读取本轮 EvaluationContext 中该 Kind+规范化参数的样本；该键按值结构比较，不依赖参数对象引用或可碰撞的拼接。相同 Kind+参数的纯叶在本功能内可共享采样，每个 nodeId 仍保留独立诊断位置。
4. 每次受影响功能重算时，先对其所有叶采样，得到 Ready/Satisfied/Reason/Fact/Progress 等结果，再让原 Plan.Evaluate 对已采样 bool 做组合。trace 保留原短路/Skip 语义；完整叶结果另存，不伪称短路节点被原引擎实际执行。
5. 任一配置错误/源异常/未就绪时整体关闭；只有所有叶均正常时才采用组合 bool。因此 `not(未就绪)`、`or(true, 提供者缺失)` 都不能意外开放。这是 FeatureGate 的安全状态优先级，不改 FSM bool 语义。

依赖声明必须由参数决定，不能由上次读取结果决定；依赖变化时重新配置/激活。所有读取到的数据必须在叶依赖中声明；动态实体列表应显式依赖其列表版本或 SourceInvalidated，而不是只监听当前遍历到的实体。常量 true 无依赖且合法，唯一恒真路径是配置显式选择 true。

## 5. 功能配置与标识

### 5.1 四张标量表

各 Row 采用 sealed class、只读属性、`EmberTableConstructor`、字符串 Key；表 ID 固定且大小写敏感。下面 ID 是计划值，实施后文档、技能、常量必须一致。

| Row / TableId | 列 | 引用/约束 |
| --- | --- | --- |
| `EmberFeatureRow` / `ember_features` | `Id:string`、`RootNodeId:string` | Id 为功能稳定 key；RootNodeId 引用节点表 |
| `EmberFeatureConditionNodeRow` / `ember_feature_nodes` | `Id:string`、`Kind:string` | Kind 为 true/and/or/not 或项目登记叶 Kind |
| `EmberFeatureConditionEdgeRow` / `ember_feature_edges` | `Id:string`、`ParentNodeId:string`、`ChildNodeId:string`、`Order:int` | Parent/Child 引用节点表；每父 Order 唯一、非负；按 Order 确定 children 顺序 |
| `EmberFeatureConditionParameterRow` / `ember_feature_parameters` | `Id:string`、`NodeId:string`、`Name:string`、`Type:EmberConditionValueKind`、`Number:float`、`Boolean:bool`、`Text:string`、`Choice:int` | NodeId 引用节点表；每节点 Name 唯一，Type 必须定义且符合叶规格，仅使用对应值列 |

使用 `EmberTableReference` 对所有 string 引用列标注；Table 的 Editor 引用校验仍保留，FeatureGate Runtime 转换也再验证引用，不相信客户端已经烘焙正确。枚举字段的解析沿用已有 Table 能力，不等于行枚举生成。

每功能按 RootNodeId 提取其完整可达子图，再构建原 Expression；全局节点表中的其他功能节点不能作为“未连接节点”送入该功能编译。跨功能可复用子树，单棵表达式内重复引用仍服从原编译器禁止语义。环、未连接孤儿节点/参数、重复边顺序、未知 kind、非法参数、空功能 key 都报告表/行/nodeId；孤儿内容按错误处理，不能悄悄保留不生效配置。

实际接入仅创建该项目需要的4个 Definition，源表到 `Assets/GameResource/TableSources/`，Definition 到 `Assets/Game/Table/Definitions/`，bytes 沿既有 `Resources/Config/Tables/`。框架包只交付 Row 类型与转换器，不在所有项目创建 Definition/bytes。Table RowScript 指向对应包脚本公开类型，若实际编辑器对外部脚本选择有额外限制，须在实施中验证，不能复制类型到消费端导致重定义。

公开 `EmberFeatureTableAdapter.TryBuild(EmberTableDatabase, conditionDefinitions, out featureDefinitions, out diagnostics)`；不依赖 GameTableModule，不自己获取单例/加载资源。Editor `EmberFeatureGateTableValidator.Validate(...)` 复用同一转换/编译路径。项目叶定义通过无运行数据的工厂传入，Editor 不创建项目 Module；泛型方法可由消费 Editor 适配器调用。已有普通表导出后，若没有调用功能语义校验，运行装配仍必须拒绝非法表，构建前检查仅对发现功能表的项目生效。

### 5.2 示例与修改路径

样例功能 `ui.player-info` 的 root `profile_all` 为 and；子节点 `town_level` 与 `intro_done`。第一个叶参数 buildingId=`town-hall`、minimum=3；第二个 questId=`q_intro`。Order 为0、1。增加 not/or 仍通过节点/边表，不更改 UI 代码。

UI 使用 `GameFeatureIds.PlayerInfo`，项目用户文件 `GameFeatureIds.cs` 定义 `static readonly EmberFeatureId PlayerInfo = new("ui.player-info")`；常量为应用接线，不是 Table 生成区。也可直接传强类型构造值，空/缺失在统一查询中诊断。原字符串 key 不按行顺序或 C# enum 数值漂移。稳定 key 改名是显式调用方迁移，本轮技能不得把调门槛误作改 key。

本轮不需要新行枚举生成器，不改 Table CodeGenerator/Pipeline/生成物所有权系统，不新增任意表自动枚举功能。常量由接入技能按已有 key 创建/复用，重复 key 由表和服务诊断。项目已有 enum 时可在用户文件用显式 switch 映射为 EmberFeatureId；禁止用 `enum.ToString()` 或 `(int)enum` 隐式依赖配置顺序。此选择直接满足 R02，不将可选枚举生成列为交付缺口。

门槛调整：改参数源表→Validate/BakeCurrent（schema/catalog 不变时）→重新加载业务表快照并 Activate；组合或新表接入按现有 Pipeline 生成要求执行。门槛改变无需更改 UI 判定代码。不承诺运行中监视 CSV；运行中替换快照通过显式 Activate，编辑器导出与热重载业务是不同动作。

## 6. 功能服务、共享与错误语义

### 6.1 公开服务与可复用 Host

计划最小 API：

```csharp
public interface IEmberFeatureGate
{
    EmberFeatureState Query(EmberFeatureId featureId);
    IObservable<EmberFeatureState> Observe(EmberFeatureId featureId);
}
// 纯实例，由 Module/调用方持有，无 static Instance。
// Activate(definitions, conditionCatalog, sources) -> 结构化装配结果
// Deactivate() 可再次 Activate；Dispose() 终止，不能再次激活。
```

`EmberFeatureState`：FeatureId、`Status=Open/Locked/NotReady/InvalidConfiguration/Unavailable`、IsOpen（仅 Open 为true）、稳定有序的 LeafStates 与 Diagnostics、配置代次（仅诊断用）。LeafState 含 NodeId、满足值、ReasonCode/MessageKey、Fact、可选 Current/Required（double，表现用途，不反算规则）。Diagnostic 含 Code、Stage、FeatureId、Table/Row、NodeId、Dependency、Message，可附异常信息。接口返回不可变快照，不暴露可变内部数组。

Query 每次读取当前数据并按同一计划求值，不能仅返回依赖事件维持的 bool 缓存；即使没有观察者/没有历史事件也正确。Query 不创建上游订阅。若该功能已有观察 channel，Query 可顺便刷新其当前快照，状态一致时不重复通知；必须通过统一序列化更新路径避免回调重入重复发布。

Observe 是按服务实例/featureId 共享 channel 的门面：每次 Subscribe 首先取得当前状态，随后有变化才通知；不能只在调用 Observe 时采一次并对之后订阅者 replay 旧状态。第一个订阅者建立全部依赖路由后读取快照，过滤源 replay/同步发射，初始化完成只交付一个最终首值。最后一个释放时移除该功能的依赖引用及缓存 channel；下次订阅重新读取，不回放失效的旧快照。

同源最多一个上游订阅（Registry 按源 refcount），dependency→featureSet 索引去重；同功能多个消费者只触发一次重算。每一条变化先汇总受影响 featureId，再各算一次，组合中同一依赖出现多次也仅重算一次。无关 key 不调用叶 Evaluate/不发布 UI；未观察功能不在变化时重算。

Revision 若提供，只在同一源/代次内按明确定义的单调版本去重；未提供 Revision 的事件不得按默认0吞掉。即使重算，完整状态值比较消除重复发布。性能验收使用计数器验证上述范围，不宣称比 EventBus 更快，也不默认上生产全局计时器/轮询。

状态相等比较覆盖 Status、所有叶子的结果/原因/Fact/Current/Required、结构化诊断，不只比较 IsOpen；排序按表达式/节点稳定顺序。时间戳、重算次数、原始 Revision、服务代次不作为 UI 更新变化本身。因门槛更改而 bool 不变、进度/锁因变化均通知。允许 Open→Locked、NotReady→正常、正常→NotReady。

### 6.2 优先级、恢复及生命周期

| 情形 | Query/Observe 的确定结果 | 恢复入口 |
| --- | --- | --- |
| Host 尚未 Activate | NotReady / NotActivated，IsOpen=false | Activate 成功后保留中的 channel 发当前状态 |
| 已停用 | Unavailable / ModuleInactive | 同 Host 再 Activate，现有下游观察者恢复；无需持有旧上游 |
| ID 空/未配置、重复 ID、缺根/非法参数/未知叶 | InvalidConfiguration；诊断区分原因；不得恒真 | 修复配置/叶注册，再 Activate |
| 源没有登记/接口类型不匹配 | InvalidConfiguration / ProviderMissing或ProviderTypeMismatch | 修复装配，再 Activate；不能假作业务锁定 |
| 已登记源数据未就绪 | NotReady / DataNotReady | ReadinessChanged/SourceInvalidated 后重新读 |
| 只读接口返回“实体不存在” | 由领域叶明确返回 Locked/EntityMissing，或 InvalidConfiguration（配置只能引用静态合法ID时）；样例固定前者并写文档 | 实体变化通知/配置修复；不可隐式等同服务未就绪 |
| 读取抛异常或变化流 OnError | Unavailable / ProviderFault，附源及叶定位，IsOpen=false | 重新 Activate 新源；OnError 已终止不能假承诺自动恢复 |
| 变化流意外 OnCompleted | 若源仍声明可变，Unavailable / SourceCompleted | 重新 Activate；明确静态源需用专用静态适配并声明不可变 |
| 配置快照替换失败 | Activate 返回失败、服务进入 InvalidConfiguration，清旧上游/旧计划；不继续显示旧 Open | 修复后 Activate |
| Host Dispose | 先进入 Unavailable/Disposed，再下游 Complete，释放全部源；后续 Query 返回 Disposed，Observe 发终态并 Complete | 新 Host；旧引用不能复活 |

默认优先级：配置错误 > 源故障/不可用 > 未就绪 > 组合求值 Open/Locked。所有异常都经过边界转为状态并用 EmberDebug 按 Code/配置代次去重报告；程序员参数空等直接 API 误用可同步 ArgumentException，但用户配置错误必须保留结构化装配结果。观察流不把常见配置/数据错误作为 OnError 终止 UI。用户 observer/展示回调抛异常需隔离该回调并诊断，不得阻断其他消费者/依赖路由。

Activate/Deactivate/Dispose 幂等边界明确：每次有效 Activate 先使旧代次失效，拆全部上游，建立新计划/索引，然后更新当前下游；Dispose 后不得 Activate。处理同步 replay、在回调中 Unbind/Dispose/Query 的重入，使用 pending/dirty 集合避免递归半状态；不支持在数据读取函数里修改数据或无限事件反馈，需检测重入循环并给诊断而非死循环。

## 7. 可选 Module 装配与消费端公开入口

包内 `EmberFeatureGateModuleBase<T>` 是抽象可选接线，继承 EmberSingleton 并实现 IEmberModule；不带自动启用的具体类型。它持有一个可重新激活 Host，对外 `Features:IEmberFeatureGate`、IsReady、LastActivationResult。派生项目类必须显式 `[EmberModule(phase, Enabled=true/false)]`，OnInit 调项目工厂构建配置/条件/源，Activate；OnDestroy 和 ResetModuleData 统一 Deactivate 并释放本模块持有的源适配租约；真正单例销毁时 Dispose Host。构造器仅创建惰性、无订阅的 Host，不读资源或业务数据。

给两个明确且均不改 base 的接入路径，技能按当前工程复用其中一个：

1. **已有表/业务装配者**：它在自己的已加载快照和读取服务可用时创建 FeatureGate Host，注册 `IEmberFeatureGate`，在自己的生命周期 Deactivate。允许直接用纯实例，已存在 Module 不再创建第二个 FeatureGate Module。已有 GameTableModule 的用户 partial 可调用用户自有 helper；不改其全文件生成区，不依赖同 Phase 模块扫描顺序。
2. **尚无该业务模块（默认新增路径）**：技能在 `Assets/Game/Module/FeatureGate/` 创建项目自有 `GameFeatureGateModule` 与装配用户文件，显式 Enabled=true（限本次指定项目/功能）。该模块自行持有 `EmberTableEngine`、从当前 Resource 接口加载生成 Catalog 中需要的功能表，再转换定义；只读建筑/任务等接口由其装配工厂接入当前工程的真实服务，不通过包内扫描猜单例。由一个 Module 拥有加载/条件/源的顺序，不为使用本功能去开启 GameTableModule。也可复用已存在的表数据库作为参数，避免重复加载。若业务源异步就绪，先登记稳定源的当前 readiness 与变化接口，而不是让 Collector 跨模块排序。

服务暴露可用现有 EmberServiceLocator；强制注册具体当前 Host 对应的接口，未配置时不注册 lazy 自动创建。注册遇到其他实现时诊断“已有装配”，禁止覆盖。移除前核对当前服务引用相同，不能注销另一 owner。Module 退出时 Deactivate，既有 UI 收到不可用并不继续持有上游；重新进入复用同 Host。项目 UI 开始绑定前应已完成服务登记；提前打开 UI 时绑定入口返回 ServiceMissing 并关闭目标，下一次 OnShow/Rebind 再解析，不伪造全局服务变化监听器。

`EmberFeatureGateSetup.InspectProject()`（Editor，只读）返回能力版本、反射发现的显式集成 Module 类型及 Enabled/Phase、相关四表存在性、必要 UI API/程序集、配置诊断入口可用性。通过新 `EmberFeatureGateIntegrationAttribute` 标识项目装配类型，不调用其 Instance；未标识但已有纯实例装配由技能读实际用户接线判断，不判定“未标识=必须创建”。检查不自动写 Enabled、注册服务、改 ProjectSettings 或部署模板。

停用和重新激活验证分别覆盖：编辑期 Enabled=false 后编译/新启动扫描不构造、不注册、不订阅；运行期按现有 DestroyPhase/InitPhase 销毁与再激活。不能通过改 Enabled 宣称运行中热插拔。Global 通常直到框架退出；需要随玩法退出的功能由项目选 Gameplay；Main/自定义 Phase 要显式驱动，技能必须检查真实状态入口。

## 8. EUI 表现、点击和所有权

### 8.1 公开绑定面

新增 `EUIFeatureBindingScope`（plain IDisposable），由父 `EUILogic` 持有，构造传 `IEmberFeatureGate`。计划 API：`Bind(slotId, featureId, target, presentation)`、`Unbind(slotId)`、`SetService(service)`、`Suspend()`、`Resume()`、`Dispose()`。Bind 返回本代次可释放句柄；同 scope/slotId 替换旧绑定，旧句柄释放不能删除新绑定。target 包装真实 EUIComponent/GameObject、可选 EUIButton/Selectable 和专属视觉 CanvasGroup；presentation 为 Hide/Disable/Custom，Custom 接收完整 State。支持父 owner 的基准可见/可交互状态更新接口 `SetBaseVisible/SetBaseInteractable`。

scope 初建为 Suspended，OnInit 只登记；OnShow Resume 后订阅并同步写首值。Resume 的订阅建立幂等，但每次均刷新当前状态，防止 OnReset/用户复位覆盖第一次绑定结果。构造/SetService 允许 null，统一产生 Unavailable/ServiceMissing 的关闭表现，无上游；下一次 OnShow/显式重绑先重新解析并 SetService，再 Resume，不增加全局服务轮询。SetService 换实例必须失效旧代次/释放旧订阅；同实例不重复绑定。已有 scope 在 OnReopen 中改参数时应显式 Refresh 或 Bind 替换，而非依赖 OnShow 必定重播。

所有目标写回在主线程，检查 GameObject 存活及 EUIComponent.IsDisposed、scope/slot 代次。不得把目标 activeInHierarchy 当成订阅条件；锁隐藏只改目标 GameObject.activeSelf。禁止 Hide 模式指向页面根或其祖先，避免绕过 EUI 正式页面生命周期；整页是否打开仍由 EUIManager/业务入口决定。

每个绑定仅拥有声明的属性。最终 Visible=baseVisible&&IsOpen，最终业务 Enable=baseInteractable&&IsOpen；基准由页面掌握，不从上次被 gate 写过的 activeSelf/Enable 反推。绑定期间其他业务需通过基准入口或统一 Custom presenter 改同一属性；不能两个独立写者互相覆盖。同 scope 重复 target/property 的不同 slot 报冲突；跨 scope 绑定同一目标禁止并在绑定层维护目标属性租约检测，租约仅惰性创建，Dispose/目标销毁后释放，不新增 Manager。

替换同 slot 时先让旧代次失效/释放/恢复其拥有的基准，再建立新租约；Suspend 暂停上游但保留租约与最后表现；Resume 重读当前状态后更新，不先闪现旧解锁。Dispose/Unbind 恢复自己拥有的基准（对象仍有效、租约仍属本代次时），释放 UI 回调引用；旧句柄无权覆盖新状态。Custom 表现应显式声明恢复函数/属性所有权，工具不能擅自回滚业务字段。

### 8.2 显隐、灰态和提示

- Hide 使用 EUIComponent.Visible 或实际 GameObject.SetActive，不触发/改写组件 OnShow/Hide。
- Disable 对 EUIButton 使用 Enable；普通 Selectable 用 interactable；灰态视觉可采用目标专用 CanvasGroup.alpha、EUIButtonEx 已配置的 Enable/Disable 状态节点或项目 Custom presenter。不能调用基础空 SetGray 并声称已置灰，也不改页面根 CanvasGroup 的遮挡/输入状态。
- 持续锁图标/提示文字通过 `Action<EmberFeatureState>` 或 Custom presenter 更新，收到进度/原因变化，即使 IsOpen 不变也更新。文本由项目按 ReasonCode/MessageKey 本地化，不把异常堆栈直接展示给玩家。
- 锁定仍可点击提示需真实 EUIButtonEx，并配置 CanClickWhenDisable；普通 Button 不会回调禁用点击，只支持另一个明确的提示命中区域或非点击提示。不得强开父 CanvasGroup 或绕过弹窗输入屏蔽。

### 8.3 点击/业务入口同一规则

绑定层不盲目替换 `EUIComponent.OnClick`、RemoveAllListeners 或额外重复 AddListener。技能在用户已有 handler 的最前面加入统一 `featureGate.Query(id)` 检查（可提供 `TryEnter` 小包装返回 State），失败走项目锁提示，成功执行原 handler；所有非 UI 调用方同样用 Query。展示快照仅用于表现，点击不得相信数帧前缓存 bool。

在现有 lambda/方法上只加一次 guard，保留原业务行为、参数与事件注册/释放方式。程序直接调用业务入口也会经过同一服务；UI guard 不是权限/服务端安全验证，专属服务端规则不在本轮。

### 8.4 页面生命周期接线

| 时点 | 用户文件动作 | 必须保持的现有语义 |
| --- | --- | --- |
| OnBind | 使用中心生成的真实字段/ControlMap | 不在这里注册业务订阅；不手造 Binding |
| OnInit | 创建一个 scope、TrackDisposable(scope)，登记点击一次 | 不在预加载就写业务状态；组件自身无订阅所有权 |
| OnOpen / OnReopen | 只有目标/上下文改变才按稳定 slot 替换；已有显示页重开也可显式 Refresh/重查 | 不依赖每次 reopen 都会走 OnInit 或 OnShow |
| OnShow | Resume 幂等、首值同步刷新 | 在展示之前得到当前锁状态，避免解锁闪现 |
| OnHide | Suspend（仅父页面正式生命周期） | 子控件 Visible=false 不会触发这个分支 |
| OnPause/OnResume | 默认维持订阅；如项目要暂停则显式成对 Suspend/Resume | 不强行改变 EUI 的遮挡和输入语义 |
| OnClose | 可尽早 Suspend，保存原页面业务状态 | 不能假设此时 Logic 已释放 |
| BroadcastDispose/OnDispose | TrackDisposable 自动释放；用户字段置空/显式幂等 Dispose 均可 | 保留框架先释放 tracked 再调用用户 OnDispose 顺序；缓存复用不能重复累积句柄 |
| Item 列表复用 | 以稳定 slot 重新 Bind 新 featureId，失效旧代次 | 不用旧 item 数据/旧返回句柄更新新目标 |

缓存关闭路径可能保留 Logic，也可能 Cleanup 后重建；实现测试须按当前 EUIViewEngine 实际缓存路径分别验证。若保留 Logic，则 OnShow Resume；若已 Dispose，则 OnInit 新建；不为了本功能重写现有生命周期。

## 9. Editor 检查和接入安全边界

公开 `EmberFeatureGateSetup.InspectProject()` 返回结构化报告，不是万能自动装配器。技能根据报告和源码选择复用或新增用户 Module，创建表源/Definition/用户常量/接线，再运行表检查与 UI 中心。可提供单独 `ValidateFeatureTables`/`CheckUiBinding` API，签名和返回值在正式文档记录。若新增菜单，仅 `Ember/UI/功能开放检查`，必须检查正式集成装配；没有集成时可以只读显示能力说明，写入动作不生效，不引入模板专属入口。

不需要新 composable extension：当前需求是可选业务 Module 装配，并非所有项目的蓝图/模板扩展发现入口。框架技能是通用接入操作，能够在无业务模块时安装接线，不能以“模块尚未存在”为理由拒绝发现/安装；执行时检查项目和能力，并只启用用户指定项目的功能。若将来加入模板专属条件编辑器，另按扩展/owner/module 契约登记，不随本轮默认开放。

## 10. 消费技能、catalog 和分发

技能名维持 `ember-ui-feature-bind`。唯一维护源 `.agents/skills/ember-ui-feature-bind/`；SKILL.md 无 BOM、frontmatter 仅一个匹配 name 与非空单行 description。自动发现沿 skill-creator 默认，不添加显式调用限制。

内容结构建议：短 SKILL.md 承载定位/幂等/边界/完成条件；`references/integration.md` 承载实际 API、四表模式和 Module 接线；`references/eui-lifecycle.md` 只在 UI 生命周期/缓存接线时读取；按实际需要提供 `.cs.txt` Module/源适配模板，避免安装后自动编译或自动运行。不要复制整份 EUI 技能或把某个建筑/任务产品写死；公共正式用法以随包文档为准。

### 10.1 从未接入项目完成实际工作

1. 读取项目规则、UPM实际解析源码/版本、正式模板与已有 EUI、服务和 Module；框架级不要求 base。读取实际随包手册，调用能力检查。能力缺失时保留需求，说明具体 API/版本缺口；恢复是 UPM Manager 正式升级、编译、更新技能/重载会话，不编辑 manifest/lock/PackageCache。
2. 以目标 Prefab GUID、owner Logic 类型、slotId、featureId 为接入身份，核对已有接线。用户只调门槛则仅改对应参数；新增条件复用节点/参数 ID、明确增边，不创建新功能 key 或第二个 Module。
3. 没有 Module 时按第7节创建项目用户模块，检查当前真实业务数据服务的只读接口和流；没有业务源时不能生成恒真适配，交付配置/接口与明确缺口。已有源/条件优先复用，同 ID 不兼容时报告，不私自覆盖。启用范围仅指定工程功能，显式 Enabled=true 并核对 Phase；模板安装和技能安装本身不触发该动作。
4. 创建/复用4张 Definition/源表、稳定 featureId 与项目具名常量，走 Table 校验/生成。首次接入生成 Catalog；参数修改尽可能 BakeCurrent。不手改 `.g.cs`、全文件生成的 GameTableModule 或另一模块配置。
5. 既有 UI 追加必要绑定（保留 IsFramework 等标记），在已保存 Prefab 上调用 UI 中心公开 TryRegenerateCode，读取实际 Binding 后只改用户区。新 EUI 通过 TryBuildPlan/Create；消费端受保护 Framework Page 可用已有真实 ControlMap/用户 partial 或新业务 Item 接入，不能改路径模式绕保护。
6. scope 放父 Logic，绑定表现与用户点击 guard；现有 handler 保留。非 UI 入口按同接口查询；不擅自迁移全部业务代码。
7. 主动 Unity MCP 编译、确认本轮域重载/新程序集与 Console，运行限定行为：首值、隐藏解锁、进度与回锁、重开/复用、释放；第二次调用改门槛或增条件后重复验证实际状态和配置/订阅数量。给出代码/表/Prefab/启用改动、结果、未完成项和消费/发布边界。

若现有用户文件有同名 override，修改该方法，不另加冲突 override；若无法可靠识别接线，先读取调用关系，不按字符串标记推定完成。可写项目自己的接入回执（如 `Assets/Game/Module/FeatureGate/feature-bindings.json` 或现有模块文档）记录目标 GUID/slot/key/文件，但回执不是运行时真相，每次重新核对资产、代码与表。二次调用由稳定身份复用，不以反复拼代码方式累计监听。

### 10.2 capability 与安装兼容

catalog schema 保持1，新增第13项：id、displayName、description、`minimumFrameworkVersion=0.27.0`、`requiredCapability=ui-feature-bind-v1`。0.27.0 是当前工作区规划下限，不声称已发布；正式发布若选择其他版本，由发布任务统一调整，不能本轮擅自 bump。即使旧包恰有相同版本号，也必须被缺失 API 检查拒绝。

`ui-feature-bind-v1` 是复合能力：同时检查 eui-regenerate-v1、FeatureGate 查询/观察及 Activate、Source/ObservedCondition 契约、可选 Module 基类、Table TryBuild 与 Editor 检查 API、UI Scope Bind/Suspend/Resume/Dispose 的精确公开类型/签名。UPMManager 继续只用反射，不新增框架/Odin 引用；不用只检某个 marker/version 常量掩盖缺失 API。运行前 Inspect 再核对报告与实际项目。

保留现有 `Incompatibility(definition,version,bool hasEuiApi)` 及调用行为；添加可传入能力快照/解析器的重载或统一内部 resolver。旧 eui 检查与未知能力拒绝规则保持；所有安装路径（独立列表检查、安装前复查、首次 bundled、模板/项目技能兼容共用）调用同一新检查，测试可注入能力快照。不能只更新 UPM UI 列表而让自动补缺或安装提交绕过检查。未知 capability 继续明确要求新版管理器，不当作可用。

现有 `.agents/skills/catalog.json` 新条目即本地分发识别源；同步维护 `Documentation~/maintenance/ai-skills.md` 与 template-ai-skills 的相关数量/能力说明，保留已有换行任务段落。

### 10.3 可完成验证与最终边界

- 本轮实施可完成技能源/参考/模板、catalog、capability 真 API 检查、技能头验证、安装器使用临时消费目录安装源码包的事务验证、下述实际隔离 UI 接入与二次调用验证。
- 安装事务测试可读取 source catalog 并使用既有 installer 的本地输入路径，必须标为“源码 fixture 安装”，不能伪造 bundle.json/sourceCommit，也不能声称正式包首次安装已包含新技能。
- 正式 `AISkills~/` bundle 是生成物，未提交技能源时正式脚本必须拒绝；本任务不运行正式构建绕过，不手改 bundle/manifest/sourceCommit，不暂存/提交来解锁。已有 bundle 仍只有旧技能，`-Check` 因本轮技能源变化未满足构建前提/不同步须如实保留。
- 最终分发待后续授权提交技能源→正式 build与-Check→发布新包/tag→消费者正式升级/安装。该发布边界不阻止本仓库源码及等价接入 AC 的验证；AC08/AC10 逐项区分本地已验证与正式分发尚未执行，不把待发布步骤写成通过的实际安装事实。

## 11. 定向验证与技能实际试用

本节是后续实施/验收计划，不是本轮测试结果。默认仅下列新增与受影响部分；实施执行前按真实测试数量/耗时选择有限类/用例过滤，不整程序集全跑。如预计较长，回主对话申请，不能拆批绕过。代码每批改完必须经 Unity MCP 请求编译、确认本轮域重载/新 API 已加载并读 Console，再执行测试；刷新成功/旧 MVID/空 Console 不代替本轮证据。断连按公共规则先处理待编译请求、30秒/最多10次恢复，结果不明先查询不重复发，耗尽明确手动编译提醒。

| AC | 定向方法与断言 | 计划证据 |
| --- | --- | --- |
| AC01 | 现有 `EmberFsmConditionTests` 相关兼容用例；新观察编译测试 AND/OR/NOT、多参数、乱序参数、非法值/未知 kind、空根/缺引用/环/重复/孤儿；FSM trace 短路保持 | Unity 测试结果、异常 Code/节点定位、原 API 无迁移差异 |
| AC02 | 用真实 Table Definition/CSV→校验→烘焙→生成 Binding/Catalog→引擎 Load→TryBuild→Query；minimum3改5、and改or使结果改变且 UI 用户代码不变；重复/空/缺功能 key 确定诊断 | 源表前后 diff、生成报告、运行状态；不把手构造定义测试当作配表通路覆盖 |
| AC03 | 独立 Building/Quest 只读对象与 Subject；源不发历史事件时首查正确；AND 左 false 时右叶变动、OR 左 true 时右叶变动、NOT 内部全部依赖均路由；不相关 entity/aspect/source 评估计数为0；重复依赖每功能只重算1次 | 各源订阅数/叶评估数/功能重算数与状态日志 |
| AC04 | Query无观察者、首订阅与第二订阅即时当前、同功能两消费者共享、相同通知不多发、bool不变而进度/原因变仍通知、Open回Locked、Ready回退与恢复、源异常/完成及配置失败 | 预期状态序列与计数；NOT/OR 遇未就绪不开放 |
| AC05 | 通过 UI 中心生成的实际 Prefab，经 EUIManager/EUIViewEngine 正式打开；锁定隐藏→改数据自动显示；EUIButtonEx灰态提示、普通Button禁用路径、锁图标/文本、点击与非UI入口同Query；隐藏目标不丢订阅 | Prefab/Binding生成记录、PlayMode断言及至少关键前后截图/行为记录 |
| AC06 | 页面HideViewOnly/Restore、Pause/Resume、已开Reopen、缓存Closed再开、Cleanup重建、Item换目标、同slot重复绑定、旧句柄释放、目标Destroy、ownerDispose；上游/回调计数回基线、不更新新目标 | 真实生命周期轨迹、计数及目标代次断言 |
| AC07 | 未安装/Enabled=false不构造/注册/订阅；显式模块OnInit幂等、OnDestroy/Reset/OnInit、Collector相关phase启停测试；服务冲突不覆盖；当前EventBus相关Subscribe/Dispose样例行为不变 | 类型元数据/服务注册/源订阅证据；无Core→业务引用、无新增Manager |
| AC08 | 新capability正/反测试（缺EUI/缺Runtime/缺Table/UI、未知能力、同版本旧API），本地catalog可读且新增技能可被installer正确识别；执行技能场景A及B，核对只有1模块/配置key/slot/业务回调 | 技能执行输入、实际改动、fixture安装回执、二次调用差分与运行结果 |
| AC09 | MCP显式本轮compile=request；对应域重载/新程序集/编辑器完成状态+Console；以上限定测试与实际行为 | 请求/完成时间、实例、程序集标识、Console、run id/用例过滤与结果 |
| AC10 | 随包文档/技能按真实API再读核对，查链接/头格式；独立验收逐AC判断、说明外部消费和bundle尚未发布边界 | implementation.md、独立acceptance.md、正式docs/tasks最终承接 |

### 11.1 技能接入样例（必须实际执行两次）

**环境限定**：使用本仓库测试专用 FeatureGateSkillFixture 模块，不改 MainScene、生产 UI、GameTableModule、base 默认启用列表或模板快照。不依赖外部项目。UI 中心实际输出仍遵守标准路径，不因隔离而手造 UI：`Assets/Game/UI/Runtime/Module/FeatureGateSkillFixture/` 与相应 `Assets/GameResource/Resources/UI/Module/FeatureGateSkillFixture/`；业务/Editor/测试夹具放 `Assets/Game/Module/FeatureGateSkillFixture/Tests/` 等测试归属路径。给生成代码配置测试专用程序集边界，防止测试假业务进入正常构建；实施先核对生成器真实输出位置和 asmdef 可见性。任务记录列出全部 fixture 文件/GUID及所有权，避免全表生成后留下正式业务污染。

**输入A**：向执行技能的阶段提供“指定夹具 EUI 的玩家信息入口，建筑 town-hall 等级至少3并完成 q_intro 时显示；另一个入口置灰可点出原因；请从尚未接入状态完成配表/数据接线/启用/点击和验证”。仅提供原始只读数据接口/流与目标 UI，不预先写好 FeatureGate 接线。实际读新 SKILL.md 并完成工作，不能只调用事先拼好的测试函数称为技能执行。

模块启用验证可在夹具使用明确的自定义 Phase，由测试驱动该 Phase，常规 Global/Gameplay 不激活它；正常播放器不包含测试程序集。Enabled=true 仅测试场景A指定模块，不改其他模块。测试驱动依照 Collector 已有契约，恢复被测试实例/服务，不能清全局服务或全局Module来影响当前项目。若需要测试自动扫描隔离，使用现有测试支持或可注入发现集合，记录精确范围，不能启动一整套产品流程充数。

用 UI 中心创建/读取真实未接入 Prefab，设置 Building=2、Quest=false 打开；断言隐藏、原因/提示正确；先把任务完成（AND左仍false）再升等级，入口自动出现；回退数据重新锁定，验证点击正式操作计数不增长。对方源无关变化不多刷新。

**输入B**：沿用同一技能与同一接入身份，“门槛改成5，并增加另一个任务条件 q_extra；保留原入口与表现”。实际更新源表及用户接线需要的最小部分，重编译/重新加载后断言新门槛/条件生效；源/定义/Module/featureId/slot/点击处理数量无重复，页面关闭重开多次订阅数回相同基线。修改门槛不得改 UI 中 bool 判定或新建重复 Prefab/Module。

保存A/B请求、前后资产清单、实际代码/表diff、导出与编译记录、计数与Play行为。独立验收对话使用原始请求和最终技能，可在重新未接入的fixture或清晰回退快照上复做关键路径；由主对话安排，不在本方案阶段创建额外对话。该流程验证实际等价消费接入；不是独立外部工程的UPM下载/首次安装、也不是真实产品源验收。

测试完成将fixture恢复到不常规启用状态、清理本轮持有服务/订阅；保留验收所需源/Prefab或可重建制作入口与证据，交主对话按任务规则归档，不擅自模板保存。若必要真实UI/技能试用受工具阻断，对应AC待验证，不能以纯单测替代。

## 12. 实施顺序、风险和回退

1. 核对本方案与实时工作区，保留原改动；读取编码规范/API速查、Unity MCP技能及实际工具文档。实施阶段自行执行，不由方案阶段代跑。
2. 实现标识、不可变状态、源/依赖与观察条件适配；定向覆盖纯条件复用、预收集与错误优先级。Core 不改签名。
3. 实现 Host Query/Observe/refcount/去重/重入/Deactivate/Dispose；做计数验证，再接 Module 抽象和服务所有权。
4. 实现四表 Row/转换/Editor语义校验与实际CSV烘焙链路；不新增通用枚举/复杂类型生成系统。
5. 实现 EUI桥与所有权/基准表现，使用真实 EUI 生命周期跑隐藏解锁、点击提示与缓存/复用。
6. 完成正式文档、技能与catalog/capability，对缺API及安装兼容路径做定向验证；执行A/B实际技能接入。阶段较长可分批编译验证但不把同一必要长时测试拆开绕授权。
7. 更新implementation.md和handoff，逐AC列实施自检与证据、偏差、受阻/待发布边界，正常结束，由主对话安排独立验收。不要创建下一阶段、提交/发布或清理仍需验收的证据。

| 风险 | 控制与验证 |
| --- | --- |
| 通用纯条件留在Fsm命名空间看似不够通用 | 本轮优先兼容；FeatureGate手册解释复用，未来提取需单独迁移，不因命名复制引擎 |
| 先采样全部叶子比短路多读取 | 只评估被精确依赖命中的已观察功能；叶应纯且轻量。计数提供范围，不作未经测量性能承诺 |
| 依赖漏声明导致不更新 | 编译时明确依赖契约，两类源、短路反例、动态实体列表与无关key均覆盖；不运行时从读取追踪猜依赖 |
| 表引用有效但业务Kind/阈值无效 | 导出/构建前语义校验加Runtime装配校验；对错误fail closed并定位行/node |
| Collector无模块排序 | 单装配者拥有顺序；异步数据源显式readiness；不通过反射顺序/新Manager解决 |
| 服务/控件重复所有者 | 注册前检查引用，目标属性租约与slot代次；二次调用统计实际配置/订阅/handler |
| 源OnError后无法恢复 | 明确故障状态和重新Activate边界；不无限Retry或用恒真吞异常 |
| 实际EUI生成/缓存路径和文档注释差异 | 以源码及正式运行路径为准；真实Prefab/生命周期测试，不照搬旧Burner假设 |
| 新capability仅一条路径生效 | 所有Incompatibility调用链共用检查，保留旧API、未知能力拒绝、安装前复核 |
| 技能源未提交导致bundle无法正式更新 | 维持构建规则，完成本地源码/fixture行为；正式发布列后续授权，不手改生成包 |
| Fixture进入base或影响运行 | 测试程序集/自定义Phase、标准输出路径清单、还原服务和启用状态、不Save模板；由主对话收束 |

回退范围：新增能力未装配时没有实例/订阅/配置副作用；项目停用指定 Module 或移除其用户接线即停止功能服务（UI明确不可用）。保留原FSM/EUI/Table/EventBus实现和生成区，无强制迁移。若回退本任务产品修改，应按任务实际文件清单还原，不以git reset/清整个Assets或恢复HEAD覆盖原未提交工作。

本轮未发现必须回交用户决策的重大范围变化。实施和验收仍未完成，所有AC的行为结果均待后续验证；本方案只确认技术路径和授权边界可执行。
