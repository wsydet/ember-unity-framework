# 独立定向复验 A2

- 任务：20261120-ui-red-dot；2026-11-20，Asia/Shanghai。
- 验收对话：`01a1f84e-f7d5-7552-a082-f206eb6d9c35` / local；有效需求 [R2](requirements.md)、方案 [D1](design.md)、实施 [I2](implementation-i2.md)。主对话已核对I2最终交付并确认实施停止、无并行修改。
- **结论：本仓库源码与真实 UI 独立验收通过，RD-A01～RD-A04均关闭，无新增返工问题。** 本轮为针对A1问题及受影响AC的独立复验，不是全项目验收。AC08正式模板保存/封存/派生父同步、AC10正式打包和发布仍待后续；整体任务尚未完成。
- [A1原始记录](acceptance-a1.md)按原字节保留，其失败事实和证据不改写；[acceptance.md](acceptance.md)为当前验收入口。

## 1. 环境和保护基线

沿用checkout：`codex/release-0.26.0` / `e30a81c7800cbbd65a29917e65973ff1d38074ea`；embedded Ember 0.27.0 / manifest `file:com.ember`；Unity6000.5.4f1；MCP实例 `ember-unity-framework@b23e9b768e85ed30`；正式编辑模板base0.12.0 / `cad30f499213dc7c946e32ae45dfffc7`。

先核对I2的97文件当前任务清单，97/97 SHA匹配，再读取实际修复与新增回归断言，并独立执行。A2开始时保护原182基线与当前97文件去重集合277个文件，保存真实字节和SHA；结束277/277保持A2前字节，没有字体、slnx或设置自动变化需恢复。I1/A1/I2证据目录714文件逐一重算SHA全部保持。A1原验收正文另以同目录 `acceptance-a1.md` 原字节保留，摘要与历史分开。

证据：pre-baseline-check.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/pre-baseline-check.json`）、pre-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/pre-files.json`）、final-baseline-check.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/final-baseline-check.json`）、history-check.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/history-check.json`）、a1-record-preservation.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/a1-record-preservation.json`）。本轮没有修改产品代码、生成Binding、Prefab、UI注册、模板快照或dispatch.json；没有Save/Bump、提交、打包、推送或发布。

## 2. 编译、Console和实际执行范围

MCP显式请求 `refresh_unity(mode=force,scope=all,compile=request,wait_for_ready=false)` 成功送达；重载期间一次状态请求返回no_unity_session，在至少30秒后第一次重连恢复，没有重复编译请求。本轮compile started `1795168883163`、finished `1795168886594`、domain reload after `1795168904651`，晚于I2原重载 `1795168324779`；恢复时idle、非编译/更新，无待重载：请求（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/compile-request.json`）、完成状态（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/compile-state.json`）。

实际加载Runtime MVID `aa9c5b4b-36c2-4da1-8d93-4e28e683bbfd`，UI `c32a0792-bf86-4282-84c9-a6ae2ef12e57`，Legacy `4c356f47-c74d-4e89-807d-8107fd40f09c`，Decorator `42cf1188-cea3-424b-b5c4-34186c335341`。A2未改源码，MVID与I2一致，编译及重载时间为本轮新证据：loaded-api-and-cleanup.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/loaded-api-and-cleanup.json`）。编译后只有2条MCP重连警告，没有编译错误。最终Console错误0，6条警告均为本轮预期的FeatureGate未激活/未就绪/销毁状态诊断：编译后Console（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/compile-console.json`）、最终错误（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/final-console-errors.json`）、最终警告（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/final-console-warnings.json`）。

| 本轮定向范围 | 实际结果 | 证据 |
| --- | --- | --- |
| EmberRedDotHostTests、EmberRedDotScopeTests、EmberRedDotLifecycleReentrancyTests、RedDotFixtureIntegrationTests、既有相关FG重入/Module类 | 103/103，无跳过；2.73秒；job `f6f5bf33c6664971953a9ddc7b0c3075` | editmode.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/editmode.json`） |
| RedDotFixturePlayTests 3例 + 既有FG真实EUI生命周期1例 | 4/4，无跳过；1.62秒；job `865102fcfdb741f2a4edf1fe3e063ba5` | playmode.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/playmode.json`） |
| A1五个原始方法体 | 原样执行5次，原失败条件均消除 | 第3节各问题的原探针结果 |
| A2独立补充4个内存探针矩阵 | 29组全部通过：读取重入6、target回调18、多节点通知3、gate/底层终止2 | 第3节各矩阵脚本与结果 |

共107个有名测试通过；独立内存探针另计9次执行/34组场景，不混入测试用例数。103Editor包含37个I2新增回归及66个已有直接相关用例。未运行全项目、全量程序集或长时测试。逐用例job对应及探针结果见 validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/validation-summary.json`）。

真实Page/Item四个PlayMode用例重新覆盖首次显示/清除恢复、共享节点、旧句柄换绑、Hide/Show/回池再借用、页面隐藏/暂停恢复、Reopen/缓存Cleanup、新旧Logic、模块重启、隐藏目标和从未激活目标销毁、两种FeatureGate组合和自定义Max/特殊呈现。截图与轨迹保留在 runtime-ui（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/runtime-ui/play-trace.txt`），本轮重跑输出不覆盖I1历史字节。

## 3. 问题关闭与独立旁路验证

### RD-A01 / P1：关闭

直接检查Host先断旧代/提交关闭状态，再释放任意来源租约，以及激活在来源获取/订阅/读取/计算返回后的代次复核。较晚合法生命周期请求接管当前代，Dispose为终态。

- A1原“Dispose期间外层激活”脚本：本轮结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-host-dispose-during-activate.json`） activationSucceeded=false、active=false、Host/旧/新来源租约全0、count=null，已Dispose不可复活。
- A1原“Deactivate释放期间Activate”脚本：本轮结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-host-source-dispose.json`） 最终Ready/count7、active=true且只有1份新来源；最终Dispose后Host/新来源租约0。这是较新合法Activate生效，不是A1的inactive+残留来源缺陷。
- I2新增14个相关用例本轮通过：外层Activate/Deactivate/Invalidate/Dispose × 释放回调Activate/Deactivate/Dispose、订阅尚未返回租约时销毁、来源终止的释放回调建立新代。被取代的外层请求失败，不覆盖较新状态；终态均可清理。
- A2另补初次Read/更新Read中分别Activate/Deactivate/Dispose，共6组；验证最新状态、旧来源释放、迟到旧事件不再读取、原外层激活返回失败、最终租约全0：完整方法体（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-host-read-matrix.cs.txt`）、结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-host-read-matrix.json`）。6/6通过。

关闭依据是最终状态与租约所有权一致且可清理，没有将所有重入后的active=true一律认作泄漏，也没有缩减合法释放回调。

### RD-A02 / P2：关闭

检查标准target在每个映射/格式化回调后复核呈现修订与Scope槽/epoch，Clear使旧Present失效，Release不能清新所有者。公开presenter及mapText/mapSpecial/formatNumber接口保留。

- A1原mapSpecial→Scope.Dispose：本轮结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-target-dispose-in-map.json`） 回调1、slot/observer均0、Badge/Special均false，旧写入不再复活目标。
- I2新增三类回调×Dispose/Suspend/同target/新target重绑12组，本轮均通过。
- A2独立18组：Special/Text/Number × Dispose、Suspend、复用同presenter、换新presenter同Badge、换至不同Badge、SetService。验证旧控件/文本不残留、最新Dot可见、服务观察者归属、旧句柄不清新绑定、Suspend→Resume恢复、最终Dispose全部清空：方法体（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-target-matrix.cs.txt`）、结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-target-matrix.json`）。18/18通过。Suspend组第二次回调发生于显式Resume，属于新的有效呈现。

### RD-A03 / P2：关闭

检查旧整代facade先失效/断订阅/取走最后事件，之后停旧Host再发送最后通知；TryInitialize保留票据，中途被较新重建/Reset取代就停止写新字典。GUID、字段、枚举、API及正常旧显示投影保留。

- A1原旧SO清理回调重建：本轮结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-legacy-reinitialize.json`） reentered=true、外层false、error=null；新代Host active/source1/facade观察2，与新节点一致。
- I2新增7例本轮通过，含Initialize/Reset/Module.OnDestroy通知中重建或Reset及Host失活通知先重建。
- A2独立检查一批旧root/child两个最后通知分别再次Initialize，并分别写11、22；三个外层入口Initialize/Reset/Module.OnDestroy全部验证两旧节点在任何回调前均已归零/Unavailable、每节点只通知一次、最新重建状态/父子关系一致、旧SetNum不能写入、最终Reset清Host/来源/观察者：方法体（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-legacy-multinode.cs.txt`）、结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-legacy-multinode.json`）。3/3通过，无重复键异常。

### RD-A04 / P2：关闭

检查decorator分开保存每feature gate终止与底层业务来源终止，gate完成/错误仅抑制映射key，未映射key及其他健康feature继续；多Host观察共享上游会话和终止事实，最后租约断开时先脱离旧会话身份。

- A1原真实gate.Dispose：本轮结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-gate-dispose.json`） 4→4、Ready、抑制原因FeatureUnavailable，无SourceCompleted诊断。
- I2新增4例本轮通过，含gate完成/错误的feature局部抑制、健康key继续更新、真正业务流完成/错误、真实gate销毁、多Host保留终止事实。
- A2独立用两个Host共享decorator/单份上游，真实gate销毁后健康key从4→9，两Host都更新；释放一Host后另一继续→12；底层业务流分别OnCompleted/OnError，剩余Host明确Unavailable/SourceCompleted或SourceFault，再加入Host仍读取同一故障快照；被gate抑制key维持Ready Empty，最终全部租约0：方法体（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-gate-shared-terminal.cs.txt`）、结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/probe-gate-shared-terminal.json`）。2/2通过，没有通过吞掉全部完成/错误事件掩盖故障。

## 4. 受影响 AC 与累计结论

| AC | A2/累计结果 | 证据与边界 |
| --- | --- | --- |
| AC01 | 保持通过 | A1分层/两独立来源结论保留；本轮相关Host/Module/两来源用例再通过，修复未新增产品依赖或Manager。 |
| AC02 | 通过 | A1普通拓扑/计数/配置失败原子性保持；本轮相关Host/旧配置回归通过，释放/重建代次缺陷随RD-A01/03关闭。 |
| AC03 | 保持通过 | 本轮四形态/真实计数/溢出/策略回归通过；RD-A02旧呈现残留已关闭。 |
| AC04 | **通过** | RD-A01/02/03原复现、37个问题回归及独立读取/target/多节点矩阵通过，首值/多消费者/迟到事件/旧租约和销毁相关回归通过。 |
| AC05 | **通过** | 标准target三类回调及新旧目标换绑通过；真实Page/Item四用例再通过，生成Binding/Prefab原字节保留。 |
| AC06 | **通过** | 来源释放/终态及更新读取重入通过；两类来源当前读/变化流、Module普通重启及只释放自身的回归通过。 |
| AC07 | **通过** | RD-A04关闭；真实两种组合及普通锁定/未就绪/恢复通过，gate终止不再毒化健康贡献，业务真终止仍明确失败。 |
| AC08 | **源码兼容通过；正式模板部分待验证** | RD-A03关闭，旧SO/GUID/字段/枚举/原调用/投影相关回归通过。未执行正式Save/Bump/六子父同步及其hash复核，不把模板部分写成通过。 |
| AC09 | **本轮源码/UI验证通过** | A2主动编译/域重载/加载MVID/Console齐全，103Editor+4Play及34个独立探针场景全部通过，无未关闭问题。仍是定向范围。 |
| AC10 | **源码文档部分通过；打包发布部分待验证** | 正式手册补充的最新请求/Dispose终态、target回调有效性和gate/source终止区分与公开API及本轮行为一致；保护字节通过。正式bundle、版本、tag、远端发布尚未执行。 |
| AC11 | 保持通过 | 自定义来源、Max策略和真实EUI特殊presenter相关回归再通过，公开扩展入口保留，未通过限制扩展回调规避缺陷。 |

既有FeatureGate完整验收仍按 `docs/tasks/20261120-ui-feature-gate/` 原范围有效；本轮只再跑32个相关Editor和1个真实EUI用例（包含于上述107），不扩大为条件/Table/Skill全量验收。A1发现的新decorator终止缺陷已在A2关闭，没有修改旧FeatureGate产品代码。

## 5. 收尾与回交

所有探针为MCP execute_code内存方法体，无Assets探针文件或持久程序集。局部Host、来源、临时GO和显式租约都在finally清理。原FrameworkScene、无脏场景、非Play/编译/更新；红点/FG服务均未注册，双方静态目标租约0，见加载/清理证据。保护文件和历史证据全保持，未使用HEAD覆盖原有修改。

主对话收取A2后可继续按D1及发布技能调度正式模板保存/Bump/六子父同步、bundle与统一发布，届时完成AC08/10剩余检查。当前只表示源码和真实UI独立验收通过；无外部消费项目已接入或人工签收声明。临时证据和保护副本保留，未归档清理或宣布整体完成。A2正常结束，由主对话wait收取，不自行创建阶段或反向发送消息。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
