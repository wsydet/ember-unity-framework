# 通用红点实施返工 I2

- 任务：20261120-ui-red-dot；2026-11-20，Asia/Shanghai。
- 有效需求/方案：R2 / D1不变；本轮输入为[独立验收A1](acceptance.md)的RD-A01～RD-A04及五个原始探针。
- 实施对话：01a1f82d-9d4d-7703-8571-2d24fe6034ca / local。
- 状态：四项源码修复、问题回归、受影响定向自检及原探针复跑完成，**待原独立验收对话A2复验**。本记录为实施自检，不能替代独立验收。
- I1保留为[历史实施记录](implementation.md)，A1结论/证据不改写。无并行Unity修改/编译/测试，无sub-agent，无下一阶段创建/反向消息；dispatch.json未改。

## 1. 精确基线和变化

开始时核对A1保护清单275/275文件SHA一致，原字节重新备份到 `evidence/implementation-I2/pre-files/`。分支仍 `codex/release-0.26.0`，HEAD `e30a81c7800cbbd65a29917e65973ff1d38074ea`；embedded Ember0.27.0，Unity6000.5.4f1，base0.12.0及编辑hash不变。

本轮9修改、2新增（新测试C#与meta），其余266保护文件字节不变。逐文件前后SHA见changed-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/changed-files.json`）及平面清单（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/changed-files.txt`）。合并I1后当前任务97文件的有效SHA见task-files-current.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/task-files-current.json`），I1原95文件清单不覆盖。

修改文件：

1. `Packages/com.ember/RedDot/Runtime/EmberRedDotHost.cs`。
2. `Packages/com.ember/RedDot/UI/Runtime/EUIRedDotTarget.cs`。
3. `Packages/com.ember/RedDot/UI/Runtime/EUIRedDotBindingScope.cs`。
4. `Assets/Game/Module/RedDot/RedDotModule.cs`。
5. `Assets/Game/Module/RedDot/RedDotNode.cs`。
6. `Packages/com.ember/RedDot/FeatureGate/Runtime/EmberFeatureRedDotSource.cs`。
7. `Packages/com.ember/RedDot/Tests/Editor/Ember.RedDot.Tests.asmdef`（测试调用标准target所需UIExtension直接引用）。
8. `Assets/Game/Module/RedDotFixture/Tests/Editor/RedDotFixtureIntegrationTests.cs`。
9. `Packages/com.ember/Documentation~/manual/ui-red-dot.md`。

新增 `Packages/com.ember/RedDot/Tests/Editor/EmberRedDotLifecycleReentrancyTests.cs` 及Unity生成meta。公开来源/策略/presenter接口、旧API、枚举、序列化字段和原GUID均保留；未改生成Binding、Prefab或生产装配开关。

测试引发的DefaultLightSans动态图集、slnx和EmberDebugConfig自动FeatureGate标签变化已备份并还原，两个asset通过MCP重新导入。见automatic-restore.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/automatic-restore.json`）、`automatic-deltas/`。本轮UI截图/轨迹另存 `runtime-ui/`；与A1备份核对，I1历史证据原字节没有变化：i1-evidence-restoration.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/i1-evidence-restoration.json`）。既有字体/项目设置及两个已验收任务保持。

## 2. 按问题修复

### RD-A01 / P1：来源释放重入的生命周期事务

Host先递增generation，原子断开来源/节点、清pending并提交关闭状态，再执行每个旧来源的Dispose。外层在来源释放、Changes获取/订阅、首读和策略返回后复核其generation；已被新生命周期请求取代就停止，不写回新代。候选计算使用本次来源快照，读取/计算中重入不会继续用新一代字典完成旧计算。

具体优先级为“较晚进入的生命周期请求生效；Dispose为终态”。例如Deactivate释放旧来源时，合法回调Activate(next)是较新请求，最终Host必须一致地保持active/Ready/count7/一份新来源，而不能出现inactive却保留一份新来源。最终Dispose清理该来源归零。若释放期间调用Dispose，则正在进行的旧Activate返回失败/Disposed，绝不订阅候选来源；已Dispose实例入口仍拒绝Activate。

外层被取代的Activate/InvalidateConfiguration返回结构化ActivationSuperseded失败；LastActivationResult不覆盖较新激活结果。关闭/配置失效/最终销毁都纳入mutation屏障，旧清理回调不会中途完成/通知错误的一代。不是禁止来源释放回调，也不以忽略新请求掩盖残留。

回归覆盖4个外层入口×3种释放回调、订阅尚未返回租约时Dispose、流终止释放回调建立新代，共14例；原A1两个Host探针已原样复跑。

### RD-A02 / P2：标准 target 回调之后的旧写入

标准target新增私有呈现修订，Clear使进行中Present失效。mapSpecial、mapText、formatNumber先计算到局部值，每次用户回调返回后、每次文本/active写入前重新检查修订及目标存活。Scope对标准target提供当前slot/epoch/暂停/销毁有效性检查；释放清理也验证目标未被新所有者接管，旧Clear不能继续擦掉回调中建立的新绑定。

同一个target被重新绑定也会改变修订；不同target复用同一badge由Scope槽身份保证。Suspend后Resume仍能正常首刷；Dispose后维持清空；旧返回租约不得清掉新目标。公开IEmberRedDotPresenter及映射/格式化扩展入口不变，自定义presenter仍可接入。

回归覆盖三种回调×Dispose/Suspend/同target重绑/新target重绑，共12例，并检查子控件、文本、badge、订阅及旧租约。A1标准mapSpecial探针已原样复跑。

### RD-A03 / P2：旧 facade 最后清零通知中的重建

兼容层Clear先取本次generation票据、断开旧字典，结束整代所有facade（失效/清零/断订阅/取走最后事件），再关闭旧Host，最后发送旧事件。事件在调用前已从旧facade移除，不会重复发送；所有旧facade先归零，回调不能读到一半仍有效的旧树。

TryInitialize保留最初票据，在清理和Host激活返回后核对；回调已Initialize/Reset时，外层返回false，不继续填新代字典或停掉新Host。较新LastActivationResult保留，旧SetNum仍按旧代拒绝写入。最终实例销毁额外保留terminal标志；普通Module停用/Reset仍可按契约再次初始化。

回归覆盖Initialize/Reset/Module.OnDestroy的最后通知中再Initialize/Reset（6例）、Host失活通知中先重建再结束旧facade事件（1例），验证旧句柄、投影、字典与Host一致。A1旧SO重建探针已原样复跑，无重复键异常。

### RD-A04 / P2：gate 终止和业务来源终止分离

decorator独立记录每个feature的观察错误/完成：该feature映射key为FeatureUnavailable抑制/Ready Empty，只通知对应key。gate终止不再转发为整个decorator流的完成或错误，未映射健康key和其他健康feature继续响应底层变化。

底层source的OnError/OnCompleted仍分别记录SourceFault/SourceCompleted，所有未被gate抑制的依赖贡献明确Unavailable，不能恢复过期缓存。多Host共享同一decorator时共享观察会话、gate订阅及当前终止事实，增加消费者不会清掉先前故障；最后租约先断开会话身份再释放上游，不影响释放回调中新建的会话。来源/gate对象本身不由decorator Dispose。

回归覆盖gate完成+错误对不同feature的局部影响、其后健康key继续更新、底层错误/完成仍失败关闭、真实EmberFeatureGate.Dispose，以及多Host不重置终止事实，共4例。A1真实gate.Dispose探针已原样复跑。

手册同步上述事务/释放/终止语义；这是D1重入/代次和默认抑制契约的具体实现，没有改变R2/D1或缩减合法回调入口。

## 3. Unity 编译与本轮定向自检

MCP实例 `ember-unity-framework@b23e9b768e85ed30`，每次C#/asmdef修改后显式compile=request。首批新增测试发现缺少UIExtension直接引用和目标类型推断错误，补齐引用并显式指定DisplayOptions后重新请求编译；首错保留compile-first-errors.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/compile-first-errors.json`）。随后一次状态ping暂时未就绪，至少30秒后第一次恢复；没有重复发送结果未知的请求。

最终请求及完成：compile-request.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/compile-request.json`）、compile-state.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/compile-state.json`）。本轮compile started `1795168306473`、finished `1795168315754`、domain reload after `1795168324779`（Unix毫秒）。四个新程序集已加载：

| 程序集 | 本轮 MVID |
| --- | --- |
| Runtime | aa9c5b4b-36c2-4da1-8d93-4e28e683bbfd |
| UI | c32a0792-bf86-4282-84c9-a6ae2ef12e57 |
| Legacy | 4c356f47-c74d-4e89-807d-8107fd40f09c |
| Decorator | 42cf1188-cea3-424b-b5c4-34186c335341 |

编译后Console无编译错误，仅MCP连接恢复警告；最终错误0，警告是有意触发的FeatureGate状态诊断，分别见最终错误（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/final-console-errors.json`）、最终警告（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/final-console-warnings.json`）。未使用dotnet、BatchMode、Editor.log或自动刷新替代本轮编译/域重载证据。

| 实际过滤范围 | 结果 | Job / 证据 |
| --- | --- | --- |
| EmberRedDotHostTests、EmberRedDotScopeTests、EmberRedDotLifecycleReentrancyTests、RedDotFixtureIntegrationTests、相关既有FG重入/Module | 103/103，无跳过，2.86秒；含37个新增问题回归 | 34cfa086cae047b6bb9485a1c16c2974 / editmode-first.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/editmode-first.json`） |
| RedDotFixturePlayTests 3例 + 既有FG真实EUI生命周期1例 | 4/4，无跳过，1.79秒 | e8c59c4b5d6c4e8c940dda911ce13651 / playmode.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/playmode.json`） |
| A1五个原始公开API探针 | 原失败条件全部消除，结果见下一节 | 本轮MCP execute_code逐个串行执行；原脚本不改 |

本次仅新增及受影响类/用例，未全量或长时测试。汇总见validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/validation-summary.json`）。源、聚合与UI可扩展实际接入仍保留并在本轮真实EUI复跑通过。原FeatureGate任务既有范围不撤回，仅复跑直接受影响部分。

## 4. 原探针复跑结果

| 原探针 | I2 实际结果 |
| --- | --- |
| 来源释放时Dispose（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/probe-host-dispose-during-activate.json`） | activationSucceeded=false，active=false，Host/旧/新来源租约全0，count=null |
| Deactivate释放时Activate（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/probe-host-source-dispose.json`） | 较新Activate生效：active=true、Ready、count7、Host/新来源各1；最终Dispose后两者0。没有inactive+残留来源组合 |
| mapSpecial中Dispose（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/probe-target-dispose-in-map.json`） | 回调1，scopeBindings/observers均0，badge/special均false |
| 旧facade清零回调重建（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/probe-legacy-reinitialize.json`） | reentered=true，外层false且error=null，新代Host active、source1、root存在、facade观察2 |
| 真实gate.Dispose（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/probe-gate-dispose.json`） | before4→after4，Ready，FeatureUnavailable抑制，无SourceCompleted诊断 |

这些是原样脚本实际执行结果，不是静态推断。Deactivate探针中active=true是已记录的较新请求优先语义，不将正常活动租约描述为泄漏；终态清理均明确归零。

## 5. 受影响 AC 与交接

| 问题 / AC | I2自检结果 | A2复验重点 |
| --- | --- | --- |
| RD-A01 / AC04、06、09 | 修复及14例/2原探针通过 | 所有关闭入口、来源Dispose/订阅返回边界、终态不可复活、较新请求状态/租约一致 |
| RD-A02 / AC04、05、09 | 修复及12例/1原探针通过 | 三类标准回调中的Dispose/Suspend/同目标或新目标换绑、清空与旧租约 |
| RD-A03 / AC04、08源码、09 | 修复及7例/1原探针通过 | 最后通知中Initialize/Reset、整代先失效、无重复键/旧写入 |
| RD-A04 / AC07、09、10文档 | 修复及4例/1原探针通过 | gate完成/错误局部抑制，健康key继续更新，业务来源真正终止仍Unavailable |
| AC01、02、03、11相关回归 | 本轮103 Editor/4 PlayMode受影响用例通过 | 原公开契约、真实扩展接入及旧显示投影未破坏 |
| AC08正式模板 / AC10打包发布 | 仍待后续 | 源码A2通过后按D1正式Save/Bump/六子同步、bundle和发布复核 |

收尾FrameworkScene原场景、无脏场景、非Play/编译/更新，红点/FG服务均未注册、目标租约均0：cleanup.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/cleanup.json`）。原GUID及序列化字段不变，无模板快照/版本/远端变化。

尚未独立验收A2，不预写通过或整体完成。保留I1/A1/I2记录、275原保护副本和全部证据。下一步由主对话收取并交原验收对话定向复验；本轮不Save/Bump/提交/推送/升版，不改dispatch.json，不创建阶段或反向发消息。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
