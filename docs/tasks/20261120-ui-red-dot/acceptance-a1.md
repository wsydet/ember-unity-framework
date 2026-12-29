# 独立验收 A1：源码与真实 UI

- 任务：20261120-ui-red-dot；修订 A1；2026-11-20，Asia/Shanghai。
- 独立验收对话：`01a1f84e-f7d5-7552-a082-f206eb6d9c35` / local。有效需求 [R2](requirements.md)，有效方案 [D1](design.md)，实施基线 [I1](implementation.md)。主对话明确 I1 已结束且无并行修改后开始。
- **结论：不通过，需原实施返工。** 常规 66 个 Editor、4 个 PlayMode 定向用例本轮全部通过；额外 5 个独立内存探针实际复现 4 个问题（RD-A01～RD-A04）。不能用已有测试通过覆盖这些失败。
- 本轮完成源码和 UI 独立检查，未修改产品代码/模板，未 Save/Bump、提交、打包或发布。AC08 正式模板部分和 AC10 正式打包/远端发布部分继续待后续；源码问题也必须先解决。

## 1. 实际环境、基线及保护

项目 `C:/Users/wuyu/My/ember-unity-framework`；分支 `codex/release-0.26.0`，HEAD `e30a81c7800cbbd65a29917e65973ff1d38074ea`。manifest 以 `file:com.ember` 解析 embedded `Packages/com.ember`，版本 0.27.0。Unity 6000.5.4f1，MCP 实例 `ember-unity-framework@b23e9b768e85ed30`。正式编辑身份 base 0.12.0 / `cad30f499213dc7c946e32ae45dfffc7`；无 base 专属 glossary。

先直接读取 R2 与实际内核、UI、组合和旧兼容实现，再对照 D1/I1 定位，不以历史摘要作行为证据。本轮保护 182 原基线与 95 I1 交付文件的去重集合 275 文件，保存验收前实际字节与 SHA；95/95 I1 哈希匹配。结束时 275/275 仍与验收前一致，无自动字体/slnx/项目配置变化需要恢复；原 182 基线中 180 文件保持原哈希，另两文件是 I1 已登记的 API速查/包README追加。I1 原证据也已备份，重跑产生的截图/轨迹与原字节相同。详见 pre-baseline-check.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/pre-baseline-check.json`）、pre-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/pre-files.json`）、restore-report.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/restore-report.json`）。

内存探针只创建局部 Host/来源/临时 GO，不写生产配置、UI 注册或场景；每个探针 finally 清理。RD-A01 第二复现因 Host.Dispose 已失效，另保留源租约并在 finally 手动释放，防止探针留下它复现的泄漏。无持久探针程序集或测试脚本写入 Assets。收尾 FrameworkScene 原场景、无脏场景、非 Play/非编译/非更新；红点/FeatureGate 服务均未注册，双方静态目标租约均 0：cleanup.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/cleanup.json`）。

## 2. 本轮编译与行为证据

主动 MCP `refresh_unity(mode=force,scope=all,compile=request,wait_for_ready=true)` 已送达；等待 readiness 返回60秒超时，随后状态查询短暂 ping 失败，在至少30秒间隔后第一次重连恢复，没有重复编译请求。本轮 compile started `1795167346027`、finished `1795167349368`、domain reload after `1795167356025`，晚于原 I1 的域重载 `1795166815286`。恢复后 idle、无编译/重载/更新：compile-request.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/compile-request.json`）、compile-state.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/compile-state.json`）。加载 Runtime MVID `88e4c9ee-d3a5-4fda-b2b1-9ab9e96189c8`、UI MVID `3b2a003b-95de-42f6-b0ea-19b9a01033c2`（源码无修改，MVID可保持）。编译后仅2条MCP WebSocket重连警告，无编译错误；最终 Console 错误0，4条警告均为本轮有意的 FeatureGate inactive/not-ready/disposed 诊断：最终错误（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/final-console-errors.json`）、最终警告（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/final-console-warnings.json`）。

默认仅运行本任务及直接受影响用例，实际持续数秒，未运行全项目或全程序集测试。完整过滤、逐用例结果及 job 映射见 validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/validation-summary.json`）。

| 本轮范围 | 实际结果 | 证据 |
| --- | --- | --- |
| EmberRedDotHostTests、EmberRedDotScopeTests、RedDotFixtureIntegrationTests、既有 EmberFeatureGateReentrancyRegressionTests 与 EmberFeatureModuleTests | 66/66，无跳过；用例执行2.59秒；job `c837dcbcd4a04a79aa8a70784f327edd` | editmode.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/editmode.json`） |
| RedDotFixturePlayTests 3用例 + 既有 RealEuiUnlockRelockAndRepeatLifecycle | 4/4，无跳过；用例执行1.79秒；job `ac78bd47f6994688baab59eb46d39b54` | playmode.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/playmode.json`） |
| 额外独立公开 API 探针 | 5次有效执行，均复现预期缺陷；不计入上述通过数 | 下方 RD-A01～04 的 cs.txt 与结果JSON |

真实 EUI 本轮覆盖：无历史事件首开、数值清除/恢复、同节点 Page/Item、多次换绑与旧句柄、Item Hide/Show/ResetForPool/BeginUse、页面 HideViewOnly/Pause/Resume、OnReopen、Closed→Reopen、缓存复用同 Page 但 Cleanup 后新 Logic、Module Reset/重启、隐藏目标销毁、从未激活目标三帧内销毁释放。两种 FeatureGate 策略及 Locked→Open→Locked、NotReady→恢复均在真实 Page/Item 通过。已审阅测试源码断言并查看本轮截图：首开截图（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/runtime-ui/eui-initial-number-special-max.png`）、恢复截图（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/runtime-ui/eui-restored.png`）、轨迹（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/runtime-ui/play-trace.txt`）。首开 inbox/Item 为99+、Max为5、Objective特殊呈现为!；真实总数170、Max原始8，不能仅凭截图推断数量正确，计数由测试同时断言。

## 3. 逐 AC 结论

| AC | A1结果 | 独立证据、范围与限制 |
| --- | --- | --- |
| AC01 | 通过 | 实际asmdef仅 Runtime→Basic/UniRx，UI/Integration均不引用FeatureGate；组合是单独程序集，无Burner/业务类型/UI命名约定依赖。两个独立Host分别接Inbox UniRx和Objective EventBus，无gate/全局服务；Module元数据关闭旧模块、非Manager，66用例中对应断言通过。 |
| AC02 | 通过（普通事务范围） | 多功能/中间节点/父汇总、Clear/同值/无关key/共享读取、重复/缺引用/环/旧链冲突等当前用例通过，失败配置清旧代且无候选订阅。复杂释放重入的事务缺陷另列AC04/06/08，不能据此宣称所有重入配置路径健康。 |
| AC03 | 通过 | 四形态混合、确定标记排序、禁用降级/全禁、160+40真实200/99+、long溢出及恢复、旧-1/-2/-3边界、局部策略故障本轮通过；呈现释放后的残留另见RD-A02。 |
| AC04 | **失败** | 普通首值/多消费者/换代/旧句柄/观察异常/目标销毁通过；源释放重入RD-A01、标准target回调内释放RD-A02、旧facade清理回调重建RD-A03失败。 |
| AC05 | **失败（常规真实路径通过）** | 真实Page/Item完整时序与工具生成契约通过，Binding未手改，本轮GUID/用户生命周期与制作回执对应；额外标准target回调释放仍写回可见，RD-A02使生命周期要求未满足。 |
| AC06 | **失败** | 两类来源当前读取/变化流、无关key零读取、read fault、流终止、普通Module reset/重启和EventBus只释放自身通过；RD-A01可让已Dispose Host恢复订阅，不能判无残留监听。 |
| AC07 | **失败** | 真实两策略及已列普通门槛序列通过；RD-A04使gate终止时未映射健康贡献也被SourceCompleted置不可用，违背默认抑制与健康父聚合语义。 |
| AC08 | **源码部分失败；正式模板部分待验证** | 原GUID/字段/显式枚举、真实旧SO加载及原调用/投影/正常重建本轮通过；旧回调重建RD-A03失败。未Save/Bump/六子父同步，正式谱系与hash继续待发布阶段复核；没有直接修改快照。 |
| AC09 | **失败（编译与定向执行证据完成）** | 本轮主动编译/域重载/Console和70个既有定向用例证据齐全，但独立新增行为探针有实际失败，待修复后主动编译和定向复验。 |
| AC10 | **待验证，受返工阻断** | 正式手册、示例、公开API的静态接口对应；文档承诺的Dispose/组合语义被RD-A01/A04反证，不能判最终文档与行为一致。正式bundle/版本/tag/远端发布尚未执行；275文件保护通过。 |
| AC11 | 通过 | 实际自定义Objective来源经EventBus只读接口接入；自定义Max策略Signal5/Total8/父仍8；真实EUI特殊presenter呈现!，均无内核修改。通用扩展契约存在且可用；扩展回调重入健壮性仍由RD-A01/A02要求修复，不以此通过免除返工。 |

## 4. 返工问题

### RD-A01 / P1：来源租约释放重入可复活已 Dispose 的 Host 并泄漏订阅

- 受影响：AC04、AC06、AC09；R04/R06/R07/R12。位置 `Packages/com.ember/RedDot/Runtime/EmberRedDotHost.cs:70`、`:246`、`:256`、`:259`。
- 预期：释放旧source租约期间发生Dispose/Activate/Deactivate时，以有效事务/代次决定后续；已Dispose的Host不得再激活，失活/销毁不能遗留新source租约。
- 复现1：按 probe-host-dispose-during-activate.cs.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-host-dispose-during-activate.cs.txt`） 原样在MCP execute_code执行。旧source的 Changes 通过 Observable.Create 返回一个释放时调用 host.Dispose() 的 IDisposable。先Activate旧source，再Activate同定义的新source，再显式host.Dispose。
- 实际：结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-host-dispose-during-activate.json`） activationSucceeded=true，activeAfterDispose=true，hostSourceLeases=1，newLeases=1，Query仍为7。Dispose已被嵌套调用设置_disposed，外层Activate未复核便继续接线，随后Dispose幂等早退，不能清理新租约。
- 同根复现2：脚本（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-host-source-dispose.cs.txt`） 将旧source释放动作改为Activate(next)，外层调用Deactivate后，IsActive=false但hostSourceLeases=1、newLeases=1：结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-host-source-dispose.json`）。
- 需原实施处理所有来源释放事务入口并加回归；不能仅针对探针禁止业务释放回调。复验需同时覆盖已Dispose不可复活、Deactivate无残留、普通通知重入仍有效。

### RD-A02 / P2：标准 target 的映射回调内释放 Scope 后仍继续显示旧 Badge

- 受影响：AC04、AC05、AC09；R06/R14。位置 `Packages/com.ember/RedDot/UI/Runtime/EUIRedDotTarget.cs:55`（Present）、`:65`～67及Scope Apply/Release交互。
- 预期：公开映射回调直接或间接Suspend/Dispose/换绑后，旧Present不得恢复已释放目标或覆盖新绑定；释放后Badge应保持清空。
- 复现：执行 probe-target-dispose-in-map.cs.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-target-dispose-in-map.cs.txt`）。父owner下创建badge/special子物体；Host已有Special("claim")；标准EUIRedDotTarget的mapSpecial回调执行scope.Dispose；Bind后Resume同步首刷。
- 实际：结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-target-dispose-in-map.json`） callbacks=1、scopeBindings=0、hostObservers=0，但badgeVisibleAfterDispose=true、specialVisibleAfterDispose=true。Scope.Release已Clear，随后旧Present继续special.SetActive(true)和Root.SetActive(true)。Scope对policy的代次复核发生在调用presenter前，未保护presenter内部的用户回调边界。
- 需原实施处理标准target的所有映射/格式化回调及释放/换绑写入边界，并补定向回归；不改掉自定义扩展入口或把失败改写为已通过。

### RD-A03 / P2：旧 facade 清理通知内重新 Initialize 使外层初始化抛重复键异常

- 受影响：AC04、AC08、AC09；R06/R10。位置 `Assets/Game/Module/RedDot/RedDotModule.cs:36`、`:71`、`:110`，与RedDotNode.Invalidate的最后通知交互。
- 预期：旧NumChanged最后清零通知内重新初始化时，旧事务不应继续写入新一代字典或终止其Host；不抛异常，不留下facade和Host代次错配。
- 复现：执行 probe-legacy-reinitialize.cs.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-legacy-reinitialize.cs.txt`）。加载已交付LegacyRedDotConfig.asset；TryInitialize；SetRedNode邮件3；旧Main_Mail节点的NumChanged挂一次性回调调用TryInitialize同配置；外层再TryInitialize。
- 实际：结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-legacy-reinitialize.json`） reentered=true、外层ArgumentException“An item with the same key has already been added. Key: Mail_Unread”；Host已active/source1，字典和facade来自嵌套轮次。Clear清空字典后通知旧facade，内层已填新字典；外层未检查事务有效性继续Add。
- 需原实施修复兼容层的重建/清理重入，保留旧API、GUID和正常投影；复验同时包含Reset/Initialize和旧句柄不可写新代。

### RD-A04 / P2：gate观察完成被转发为整个红点来源完成，健康贡献失效

- 受影响：AC07、AC09，AC10文档语义；R08/R09。位置 `Packages/com.ember/RedDot/FeatureGate/Runtime/EmberFeatureRedDotSource.cs:53`～55。
- 预期：按D1/手册，gate Unavailable只抑制其映射key（Ready Empty），未映射健康key继续贡献，父级不被gate失败毒化；底层source终止与gate终止应区分。
- 复现：执行 probe-gate-dispose.cs.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-gate-dispose.cs.txt`）。同ManualSource有mapped locked=7、unmapped healthy=4；decorator只将locked映射至真实EmberFeatureGate；Host根聚合两贡献；gate初始未激活时根为4；调用gate.Dispose。
- 实际：结果（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/probe-gate-dispose.json`） before=4，after=null，Status=Unavailable，gateStatus=Unavailable，GetSuppressionReason=FeatureUnavailable，但节点诊断SourceCompleted。gate.Observe的OnCompleted直传decorator整个流，Host把healthy也判为动态来源终止。
- 需原实施保持gate终止时的抑制状态及未映射key更新；同样验证底层source真的终止时仍按既定规则失败关闭，不以吞掉所有完成事件掩盖故障。

## 5. 旧 FeatureGate 验收范围与后续

本轮没有修改旧FeatureGate产品代码。其既有条件/Table/Skill/装配完整验收仍按 `docs/tasks/20261120-ui-feature-gate/` 原记录范围有效；本轮重新运行共享生命周期重入/Module和真实EUI锁定、解锁、重锁、重复生命周期共32个Editor及1个Play用例（包含于66+4），未重新运行未受影响的全套条件编译/Table/Skill测试。新组合gate终止缺陷属于新decorator RD-A04，不把旧任务整体撤回，也不能声称新组合完整通过。

主对话应将 RD-A01～04 派回原实施I1；产品修复、相关回归及主动MCP编译完成后，仍由本验收对话按受影响AC定向复验。不擅自降低AC，不直接创建阶段，不反向发送消息，不修改dispatch.json。本轮正常结束仅表示A1工作已回交；任务与源码验收未完成，临时证据和所有保护副本保留。正式模板Save/Bump/六子同步以及bundle/统一发布须在源码返工复验通过后由主对话继续调度。没有外部消费项目验收或人工签收声明。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
