> 正式归档记录。当前状态以 [handoff.md](handoff.md) 和 [独立验收 A2](acceptance.md) 为准；文中非链接形式的 `evidence/` 路径相对于 完整原始资料（原路径 `../../../.utmp/ember-task-archives/20261120-ui-feature-gate/raw/`）。阶段回交中的“待验收”及 A1 失败为保留的历史。

# UI 功能开放：独立定向复验 A2（当前结论）

- 任务：20261120-ui-feature-gate；2026-11-20（Asia/Shanghai）；输入 R1 / D1 / I2 / A1 FG-A01、FG-A02。
- **当前结论：本仓库约定验收范围通过。FG-A01、FG-A02关闭，无新增阻断问题。** 本轮只复验两项修复及直接影响，其他验收项沿用A1有效证据，不重新执行技能A/B、安装或无关审计。
- 代码基线仍为 codex/release-0.26.0 / e30a81c7800cbbd65a29917e65973ff1d38074ea；embedded工作区0.27.0，正式base0.12.0身份未变。I2实施对话结束后才串行操作Unity。
- 证据：evidence/acceptance-A2/。A1原文保留在本文件后部，原失败探针JSON完全保留；本轮开始前原acceptance.md的字节副本为 evidence/acceptance-A2/before/acceptance-A1.md。下方A1“失败/待返工”均为历史判定，以本节A2为当前结果。

## 问题关闭证据

| 问题 | 独立复验结果 | 关闭依据 |
| --- | --- | --- |
| FG-A01（P2） | 通过，关闭 | 直接读取原probe-F1.json的code原样执行，during=false、afterUnbind=false、expectedAfterUnbind=false；最新业务禁用基准不再被旧interactable覆盖 |
| FG-A02（P1） | 通过，关闭 | 直接读取原F2-source.json的code原样执行，活跃second的channel=1、upstream=1，事件后回调2、随后Query仍2，均等于原expected值 |

原样探针代码与新结果分别见 evidence/acceptance-A2/probe-F1.json、F2-source.json。没有修改原探针逻辑、预期值或A1历史失败结果，没有在验收阶段修产品。

源码独立核对：普通Selectable释放只写最新BaseInteractable；EUIButtonEx另保留原生命中基准，业务EnableState按最新业务基准恢复。对EUIButtonEx额外执行独立双场景探针，初始interactable=false/true，锁定提示期间两者均EnableState=false、interactable=true；更新业务基准为false后Dispose，EnableState均false、原生命中分别回false/true、BindingCount均0，见enhanced-probe.json。这保留锁定提示与显式输入屏蔽的区别，未用取消所有状态恢复规避FG-A01。

Observe实际先登记新listener，再Attach与发布fresh snapshot，旧最后消费者回调Dispose自己不再删除仍有新消费者的channel。原Send完整状态去重仍在；Publish中服务Dispose向已登记新consumer发送Disposed终态与Complete后，Observe不再重复补发。通过下表回归确认首值恰一次、数据变化持续送达、正常交接累计上游订阅保持1、Transient Take(1)及时释放、服务Dispose终态/Complete各一次。

## 本轮执行范围与结果

| 验证 | 结果 | 证据 |
| --- | --- | --- |
| I2新增EmberFeatureGateReentrancyRegressionTests | 28个实例通过 | editmode.json |
| 六个直接相关旧用例 | 6个实例通过；与新增合计34/34，0失败/跳过，1.041882秒；job15df1d6fe4a444818c8b9bd4c29b3a28 | editmode.json |
| 现有真实EUI生命周期关键路径 | 1/1，0失败/跳过，0.857477秒；job25882617c26b4565b1d9518e327ec2a8 | playmode.json、play-stage-B.txt |
| 原FG-A01/FG-A02探针 | 2段均符合原预期 | probe-F1.json、F2-source.json |
| 独立EUIButtonEx双场景探针 | 命中与业务状态分别正确恢复，最终BindingCount=0 | enhanced-probe.json |

新增28实例覆盖普通Button true↔false的Unbind/Dispose（4）、EUIButtonEx业务状态/初始命中/锁提示开关/释放方式组合（16），以及带/不带同步replay、旧consumer回调Query/Dispose、首值恰一次、持续变化/共享租约、服务Dispose终态、Take(1)同步释放及后继consumer恢复（8）。

直接相关旧用例仅：SharedSourceAndFeatureDeduplicateAndIsolateUnrelatedKeys、SecondSubscriberGetsFreshValueAndProgressAndRelockArePublished、SynchronousReplayProducesOneInitialValueAndNoRecursiveQueryPublish、CallbackQueryChangesQueueAndDisposeDeliversTerminalBeforeComplete、ScopeSlotReplacementOldHandleAndOwnershipRestore、RecycledTargetAndServiceReplacementRejectOldUpdates。未跑整个程序集或全量/长时测试。

真实EUI使用现存最终B配置与标准中心Prefab/Binding，运行Game.FeatureGateSkillFixture.Tests.FeatureFixturePlayTests.RealEuiUnlockRelockAndRepeatLifecycle。EUIManager/EUIViewEngine实际路径覆盖隐藏自动解锁、灰态可提示/普通按钮禁用、进度/回锁/点击Query、Hide/Restore、Pause/Resume、已开重开、稳定slot重复绑定、3次缓存Cleanup后重开、Module停用重启、目标Destroy和最终释放。两类源各1条订阅；最终upstream=0、BuildingSubscriptions=0、QuestSubscriptions=0；旧页面逻辑无继续回调。原根目录历史截图/轨迹已备份再恢复，A2输出单独保存。

## 当前逐项AC结论

| AC | A2当前判定 | 证据归属/修复影响 |
| --- | --- | --- |
| AC01 | 通过，沿用A1 | 条件/编译器/表未被I2更改；原FSM13例及条件诊断证据继续有效，本轮未重跑 |
| AC02 | 通过，沿用A1 | 表A/B、稳定标识与UI代码hash证据继续有效；I2未改配置/生成/技能接入 |
| AC03 | 通过 | A1两源/完整依赖/无关key证据 + A2 FG-A02真实源原样探针和共享租约回归，相关变化持续送达 |
| AC04 | 通过 | A1完整状态/进度/原因/未就绪证据 + A2首值、同功能多consumer、Query/Dispose、同步replay与终态回归 |
| AC05 | 通过 | A2 FG-A01最新基准/独立命中恢复与真实EUI显隐/交互/锁提示/点击路径通过 |
| AC06 | 通过 | 两问题关闭；Unbind/Dispose、重入交接、换服务/旧句柄、真实页面重开/复用/释放与零租约通过 |
| AC07 | 通过，沿用A1 | 可选Module、依赖方向与EventBus证据继续有效；I2未修改装配/模块开关，真实路径停用/重启本轮再过 |
| AC08 | 通过（本地契约与等价接入），沿用A1 | 首次/重复技能与全新源installer证据有效，I2不改技能/catalog/API签名；正式bundle/外部安装仍未执行 |
| AC09 | 通过（本仓库限定范围） | A2主动MCP编译/域重载/新MVID与Console，35个定向用例及独立探针通过；A1未受影响覆盖保留 |
| AC10 | 通过（本地交付范围） | 手册最新业务基准/EUIButtonEx独立命中描述与实际一致；回调释放契约恢复；当前结果/失败历史/发布消费边界明确 |

I2修复未降低R1/D1或增加通用启用副作用；A1已有普通路径证据与本轮修复边界组合支撑本仓库约定验收通过。此结论不扩展为全产品启动、人工鼠标签收或真实外部消费项目通过。

## 编译与现场保留

本轮通过MCP主动compile=request，编译完成1795163515847、域重载1795163523068。已加载Runtime MVID=7ac47975-8e17-4bb5-bd0e-05a9cc07ce16、UI=f45fe650-973c-4307-8d18-121aa8c8ae88、回归程序集=5186d137-ca2d-4635-b0c2-b1139fa3a90f；编译后Console错误0。域重载时一次未响应后按30秒间隔恢复，未重复未决编译请求。见compile-request/state/console.json、mvid.json。

最终现场：Console错误0；featureServiceRegistered=false、targetLeases=0、activeDefinitions=0、非Play/compile/update，活动FrameworkScene；见final.json。测试DebugConfig恢复本轮前字节并通过MCP资产刷新确认。两份产品源码、新回归文件、随包手册、DebugConfig及.slnx本轮前后hash全部相同，见preservation.json；保留所有原用户改动。没有新增活动测试资产或更改产品代码。

正式bundle构建、技能源提交、发布/tag/推送、外部消费升级与安装、模板Save/Bump/部署、全量/长时测试均未执行，沿用既定边界；这些不属于本轮要求补做的动作。A2本阶段结束，由主对话收取、核对并归档，不在本对话清理主任务或创建下一阶段。

---

# A1 历史记录（原文保留）


# UI 功能开放：独立验收 A1

- 任务：20261120-ui-feature-gate；输入 requirements.md R1 / design.md D1 / implementation.md I1。
- 日期：2026-11-20（Asia/Shanghai）；模式：完整多对话，独立验收。
- 结论：**失败，交主对话安排返工**。发现 FG-A01（P2）和 FG-A02（P1）；没有直接修产品。正常 EUI 与消费技能 A/B 主路径通过，不能覆盖下面的失败边界。
- 基线：codex/release-0.26.0，HEAD e30a81c7800cbbd65a29917e65973ff1d38074ea；Unity 6000.5.4f1；embedded com.ember 0.27.0 未发布；正式 base 0.12.0 / cad30f499213dc7c946e32ae45dfffc7。
- 实施对话本轮已结束后串行操作 Unity；未创建下一阶段、未反向发送消息、未归档清理主任务。

## 验收方法与范围

先读取需求、实际 Runtime/Conditions/Table/Integration/UI 源码、程序集引用、installer/capability 与技能，再参考 D1/I1 定位入口。完整读取公共工作流、测试规范、架构/隔离/编码规范、公共字典及手册；正式 base 专属 glossary 不存在。沿用 ember-solution-design，并使用 unity-mcp-orchestrator 与 ember-ui-feature-bind。没有全量或长时测试。

独立重跑既有相关用例；另外通过 MCP execute_code 编写并执行两段独立失败探针。原始代码和完整结果保存在 evidence/acceptance/probe-F1.json、probe-F2.json、F2-source.json，可直接复制其中 code 复验；探针自行释放订阅、服务和 GameObject。

真实 EUI 验证使用 EUIManager → EUIViewEngine → 中心生成 Prefab/Binding → 父 Logic 的正常生命周期。测试资源 provider 只把资源装载接到 AssetDatabase，测试主机注入 UI 引擎依赖；不是全产品启动或外部消费工程验收。自定义 Phase 982071 的已知夹具 Module 仍受测试程序集隔离；没有开启生产 Global/Gameplay 模块。

## 问题索引

| ID | 严重性 | 状态 | 影响 |
| --- | --- | --- | --- |
| FG-A01 | P2 | 待返工 | 普通 Selectable 更新业务禁用基准后，Unbind/Dispose 又恢复旧 interactable；AC05/06/09/10，R06/07 |
| FG-A02 | P1 | 待返工 | 新消费者订阅的首值刷新期间，旧消费者在回调中释放自己，移除仍将被新消费者使用的共享 channel；AC03/04/06/09，R03/05/07 |

### FG-A01：解绑丢失更新后的业务交互基准

预期：scope.SetBaseInteractable("entry", false) 更新业务基准后，解除 gate 应保持 false；关闭页面/复用不应把业务方明确禁用的普通按钮恢复为可点击。

实际：初始普通 Button.interactable=true，Bind Disable → Resume → SetBaseInteractable(false) 时为 false，Unbind 后变成 true。Dispose 使用相同 Release 路径，也有此问题。文档声明“SetBaseInteractable 修改业务基准；Unbind/Dispose 恢复本代次拥有的基准”，实际与此不符。

复现：

1. 新建 owner 和子目标，目标带原生 Button，初值 interactable=true。
2. 创建 EUIFeatureBindingScope(null, owner)，以稳定 slot 绑定 Disable；Resume（缺服务关闭）。
3. 调用 SetBaseInteractable(slot,false)，确认按钮不可交互。
4. 调用 Unbind(slot)，读取 interactable，实际 true，预期 false。

证据：evidence/acceptance/probe-F1.json。结果为 during=false、afterUnbind=true、expectedAfterUnbind=false；本轮执行两次一致。

位置：Packages/com.ember/FeatureGate/UI/Runtime/EUIFeatureBindingScope.cs 的 SetBaseInteractable（154行）只更新 BaseInteractable；Release（68行）先写该值，随后又用绑定初始捕获的 BaseSelectableInteractable 覆盖。需要实施统一业务基准与原生 interactable 的恢复语义，同时保留 EUIButtonEx 灰态可提示场景对业务 EnableState 和命中权限的区别。建议补普通 Button 初值 true→false、false→true，以及 EUIButtonEx 的 Unbind/Dispose 定向回归，不能只删除所有原生状态恢复。

### FG-A02：首值刷新重入释放旧订阅会孤立新消费者

预期：新消费者 Observe 立即取得当前状态后，仍拥有一个有效 channel 和对应源租约；旧消费者可以在回调中 Dispose 自己，新消费者继续收到后续变化。手册明确允许状态回调释放订阅。

实际：服务在加入新 listener 前向旧 listener 发布 fresh snapshot；旧 listener 恰为最后一个已登记监听者，在回调中 Dispose 自己时会删除 channel 和上游租约。随后新 listener 被加到已从 _channels 删除的旧对象上。其 IDisposable 仍存活，但源通知、后续 Query 均不再向它发布。

复现：

1. 激活一个依赖 source/x/value 的功能，当前 value=0；订阅 first。源使用真实 Subject<EmberConditionChange>。
2. 让 first 的后续回调调用 first.Dispose()。
3. 直接将当前数据更新为 value=1（尚未发送事件），立刻订阅 second；新订阅必须读取当前值，也会刷新 first。
4. second 收到当前值后，读取 ObservedFeatureCount / UpstreamSubscriptionCount，实际均为 0，预期均为 1。
5. 将 value 改为0并发送匹配 KeyChanged，随后调用 Query。second 回调总数仍为1，预期为2。

证据：evidence/acceptance/F2-source.json（完整代码及结果）；早先无源的最小版本见 probe-F2.json。真实源版本结果：
observedFeaturesWithLiveSecond=0，upstreamWithLiveSecond=0，secondCallbacksAfterEvent=1，secondCallbacksAfterQuery=1；expectedChannels=1、expectedUpstream=1、expectedCallbacks=2。

位置：Packages/com.ember/FeatureGate/Runtime/EmberFeatureGate.cs Observe（271–285行），发布旧监听后才 channel.Listeners.Add(listener)，旧订阅 Dispose 可在这段窗口删除 channel。需要实施保证新增消费者期间的 channel 所有权/租约原子性，并补“旧最后消费者在新订阅首值刷新里释放自己”与“同步源回放/回调 Query/Dispose”的联合回归。不能用禁止回调 Dispose 来降低原契约。

## 独立执行结果

| 范围 | 本轮结果 | 证据 |
| --- | --- | --- |
| 新 FeatureGate Runtime/条件/表/UI scope 与 Module | 23/23；0.835秒；job 6f570cf0d66d4da1914e1608abef00ac | evidence/acceptance/edit-runtime.json |
| capability/缺层/旧签名/源fixture检查 | 9/9；0.962秒；job 412e814326c846ad9f44bbe5c6e88fe3 | evidence/acceptance/edit-capability.json |
| 原 FSM 条件兼容 | 13/13；0.902秒；job 22916173b6fe4f20b7abe0a14ab3ad54 | evidence/acceptance/accept-fsm.json |
| 原实施中心页面真实EUI复跑 | 1/1；1.064秒；job 994d93192de0423b9230173e310334ab | evidence/acceptance/accept-play-original.json |
| 独立新页面首次技能接入 A | 1/1；1.099秒；job bef4d3d9b1464902bd909c5a0f416da2 | evidence/acceptance/accept-play-A.json |
| 同一新页面二次接入 B | 1/1；1.044秒；job 183265efed034cfb9edca60a7963000d | evidence/acceptance/accept-play-B.json |
| 未知条件、缺功能与重复feature | 关闭/InvalidConfiguration/FeatureMissing，与预期一致 | evidence/acceptance/accept-diagnostics.json |
| 全新目录真实installer事务 | catalog13项；Missing→Current，未覆盖开发仓库技能源 | evidence/acceptance/accept-fresh-installer.json |
| 独立解绑基准探针 | **失败 FG-A01** | evidence/acceptance/probe-F1.json |
| 独立重入消费者探针 | **失败 FG-A02** | evidence/acceptance/F2-source.json |

首次 EditMode 过滤时 capability 命名空间少写 Editor，实际只运行23例；随后改用准确类名单独跑9例，以上分别计数，没有把未选中的用例当作通过。

源码检查确认：Core/FSM/EventBus/EUI 正式生命周期未改；FeatureGate.Runtime 只依赖 Core/Basic/UniRx，无 Game、Building、Quest 或业务 Instance 反向引用。Table/UI/Integration 分层程序集明确；包内无自动启用的具体业务 Module/新增 Manager；项目接线读取两个只读接口并映射 UniRx，旧 EventBus 适配只释放自己的登记。条件计划采全部叶后复用原纯编译器组合，完整状态比较包含原因与进度，缺源/未就绪不会由 NOT/OR 变为开放。上述正常路径有测试支持，但共享生命周期结论受到 FG-A02 限制。

## 技能首次/重复接入的独立行为验收

没有把 I1 的最终用户代码直接作为“首次接入”。本轮经 EUICreationService 创建全新 AcceptanceFeaturePage，复制原始 UI 控件外观后在保存的 Prefab 上登记真实 Binding 并调用 TryRegenerateCode。新 GUID=a6abbf908c2b6ac45a00903714fc0aa7；中心回执与调用代码见 evidence/acceptance/new-ui-center.json，未接入用户骨架/Prefab/生成Binding见 raw-ui/，实际独立编写的接入逻辑与执行测试见 connected-ui/。

按当前 SKILL.md 与实际手册能力检查，复用一个既有 FeatureFixtureGateModule、一个 UI_PLAYER_INFO、两个只读业务适配、四表，不新建第二个 Module。新页面独立用户逻辑持有三个稳定 slot（accept-hide/accept-grey/accept-plain）、一个 Enter handler，点击与业务入口都 Query 同一服务。用户 partial 由验收者编写；Binding 始终由 UI 中心生成。

A：通过夹具正常四表制作入口恢复等级3 + q_intro，标准 BakeAndGenerateAll→生成Binding/Catalog→Engine.Load→语义校验→真实EUI。语义校验 valid=true、diagnostics=[]；InspectProject 显示1个Enabled=true/Phase982071集成、4张表、无缺表。B：实际仅编辑3张现有CSV，minimum3→5并追加extra节点、e_extra边、p_extra参数，原feature/旧参数ID不变；再经标准管线生成与加载。stage-A/、stage-B/ 保留真实CSV/生成物，ui-hashes-A.json 与 ui-hashes-B.json 证明用户代码和Binding哈希完全相同。

本轮首次恢复活动Definition时夹具入口第一次烘焙失败，部分新建Definition的TableId/RowScript为空；未计通过。等待编译结束后重新设置同四个Definition，第二次烘焙成功。原始失败与成功见 accept-table-A.json / accept-table-A-retry.json。这是复验设置问题，未修改框架产品；不宣称首次失败为成功，也未把夹具工具当成消费技能实现。

A/B均验证：无历史事件首查，AND左侧仍false时右源变化、相关进度更新、无关key零读取/回调增量、自动显隐、回锁、灰态可提示、普通Button禁用、业务Query、Hide/Restore、Pause/Resume、已开重开、同slot重复绑定、三次缓存Cleanup后重建、Module停用/重新激活、目标Destroy和最终释放。

play-stage-A/B.txt 显示三个展示消费者共享两条上游，Building/Quest各1；最终upstream=0、两源订阅均0。B新增任务叶后Quest读取增加，未作普遍性能提升或零分配宣称。stage-A-locked.png 与 stage-B-open.png 已实际查看，锁定隐藏/灰态/锁图标/原因及开放显示正确。点击由真实用户handler回调调用测试；不是人工鼠标签收。

源码安装另用全新 acceptance/fresh-source-install 运行真实installer。记录SHA是显式测试值，fixture-notice.txt明确说明没有正式来源提交；没有生成bundle.json/sourceCommit，也不把该目录说成已发布包或外部消费安装。

## 逐项 AC 判定

| AC | 判定 | 依据与边界 |
| --- | --- | --- |
| AC01 | 通过 | 原FSM13例、新条件/非法参数/表引用环及孤儿诊断、独立未知条件探针；原编译器组合和多参数保留 |
| AC02 | 通过 | 独立四表A/B实际烘焙加载并改变真实UI结果；稳定feature定位、重复/缺失标识诊断；UI代码hash不变 |
| AC03 | **失败** | 两类接口、全部叶依赖与无关key正常通过；FG-A02使仍存活消费者丢失相关变化，不能作完整通过 |
| AC04 | **失败** | 首值、完整状态去重、进度/原因、回退/未就绪正常通过；FG-A02破坏同功能多消费者首值重入 |
| AC05 | **失败** | 真实EUI显隐/提示/点击主路径通过；FG-A01破坏业务禁用基准的恢复 |
| AC06 | **失败** | 普通重开/复用/换服务/Destroy通过；FG-A01解绑恢复、FG-A02释放重入失败 |
| AC07 | 通过（限定本仓库） | 可选抽象Module、冲突保护、Enabled检查、Collector隔离Phase和EventBus租约回归通过；没有全产品扫描或模板切换 |
| AC08 | 通过（本地分发契约与等价接入） | capability9例、全新源fixture安装、独立未接入UI技能A/B完成且无重复；正式bundle/真实外部安装未执行，属明确发布边界 |
| AC09 | **失败** | 已主动MCP编译并检查新程序集/Console，48个限定用例通过；额外行为探针FG-A01/02失败，故相关行为未全部满足 |
| AC10 | **失败** | 逐项报告与边界已提供，随包文档/技能API与主路径一致；文档承诺的解绑基准/回调可释放语义受FG-A01/02影响，待修复后复验 |

R01/02/04/09/10/11/12在上述限定范围有对应实现与证据；R03/05/06/07的完整行为受两问题影响；R08的错误关闭/恢复路径通过正常与定向诊断。没有更改需求或为现有实现降低AC。

## 编译、现场恢复与交付边界

本轮所有代码批次由MCP主动compile=request；初始编译完成1795161517867、域重载1795161524297，运行层MVID=2afe5e74-aba2-4d32-8772-b147f4bb15d7。独立A编译完成1795161963470、域重载1795161970925，新页面程序集MVID=dc6c2d75-89ba-417e-9498-e475eba94763；B编译完成1795162086827、域重载1795162094789。A/B前Console错误均0，证据accept-A-ready/console与accept-B-ready/console。初始wait_for_ready超时后查到本次完成，没有重复请求未决编译；域重载中的短暂未响应按30秒间隔恢复，各次均在有界重试内恢复。

验收新页面/测试已保存到 evidence/acceptance 后撤出活动资产。原I1 Fixtures/CSV/生成物恢复；活动Definition重新隔离，原生产页面注册恢复；验收触发的FeatureGate日志配置移除。154个I1交付文件逐hash核对，除Unity自动生成.slnx导航文件之外一致，见 i1-restored-hashes.json；.slnx只列现有程序集导航，不恢复猜测内容。生产表生成区/页面注册与验收前备份逐字节核对。原字体、.gitattributes、脚本、QualitySettings、EditorBuildSettings及其他用户改动未主动编辑。

清理后最终MCP编译完成1795162377346、域重载1795162389302，Console错误0；serviceRegistered=false、temporaryUiTypeLoaded=false、activeDefinitions=0、isPlaying=false，活动场景FrameworkScene，capability缺失[]。证据见 evidence/acceptance/final-verification.json；生产生成区与注册6个文件恢复比较全为true，见production-restored.json。git diff --check通过。没有进行产品修复。原始I1根证据在本轮重跑前另备份为 evidence/acceptance/i1-evidence/，本轮证据均在acceptance子目录。

尚未执行：真实外部消费项目、正式技能源提交/bundle生成/发布/tag/升级安装、模板Save/Bump/部署、全量或长时测试。安装夹具与本仓库等价接入不能替代这些步骤。没有批准或绕过发布规则；本阶段失败也不归档/删除主任务。主对话应先安排FG-A01/02返工，再派回本验收对话做定向复验。

