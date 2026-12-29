# 通用红点实施 I1

> 当前有效实施为[implementation-i2.md](implementation-i2.md) I2（修复独立验收A1的RD-A01～RD-A04，待A2复验）。下文与evidence/implementation/保留I1历史，不以I1自检结论覆盖A1发现或替代独立验收。

- 任务：20261120-ui-red-dot；2026-11-20，Asia/Shanghai。
- 有效输入：[requirements.md](requirements.md) R2（含 R14/AC11）、[design.md](design.md) D1；主对话已接收 D1 后派发。
- 实施对话：01a1f82d-9d4d-7703-8571-2d24fe6034ca / local。
- 状态：源码、旧 API 兼容、真实 EUI 样例及本轮定向自检完成，待主对话收取并安排独立验收。本文仅是实施自检，不预写独立验收、模板封存或发布通过。
- 未建分支/worktree；未提交、推送、升版、Save/Bump、父级同步或改模板快照；未改外部 Burner/UnityFarm；未创建下一阶段/反向发消息；未改 dispatch.json；未使用 sub-agent。

## 1. 基线与精确改动

Git 仍为 `codex/release-0.26.0` / `e30a81c7800cbbd65a29917e65973ff1d38074ea`。Ember embedded 0.27.0，Unity 6000.5.4f1，正式编辑模板 base 0.12.0 / `cad30f499213dc7c946e32ae45dfffc7`。本任务属于框架 + base 模板升级，模板封存由发布阶段承接。

开始时重算182个已修改文件，182/182与交接备份一致。结束时180个字节未变，仅以下两个原已修改文档追加红点内容，原 FeatureGate 内容保留：

- `docs/dev/ember-api-reference.md`：追加通用红点 API 段落。
- `Packages/com.ember/README.md`：追加红点手册导航行。

本任务精确清单共95文件（含Unity生成meta）：89新增、6修改。完整路径、前后SHA-256及来源见 task-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/task-files.json`），平面清单见 task-files.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/task-files.txt`）。六个修改文件是旧RedDotDefine/Module/Node、上述两个文档及 `Packages/com.ember/Documentation~/ui/README.md`。原 `RedDotConfig.cs` 与四个原脚本meta/GUID均保持。

Unity制作/运行过程中自动改动了DefaultLightSans的内嵌动态图集、生成slnx，以及EmberDebugConfig自动收集的FeatureGate标签。已备份自动变化，分别从182文件原始备份、初始干净HEAD恢复；通过MCP重新导入两个asset，逐字节校验字体/slnx恢复原hash。见 automatic-restore.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/automatic-restore.json`） 和 `automatic-deltas/`。字体、QualitySettings、EditorBuildSettings、slnx、既有两个已验收任务及所有其他基线修改均保留。

## 2. 实际实现

| 维护源 | 成果 |
| --- | --- |
| `Packages/com.ember/RedDot/Runtime/` | `Ember.RedDot.Runtime`；强类型Node/Contribution ID、冻结森林定义、不可变Value/Sample/State/Signal/Presentation、结构化诊断、默认聚合/呈现、委托与手动来源、实例Host |
| `RedDot/Integration/Runtime/` | 独立可选 `EmberRedDotModuleBase<TModule>`；稳定Host、成功后注册、拒绝覆盖外部服务、Reset/停用断源及同实例注销 |
| `RedDot/UI/Runtime/` | `EUIRedDotBindingScope`、标准target与公开 `IEmberRedDotPresenter`；slot身份、同槽替换、首值占位租约、目标属性所有权、隐藏恢复及目标销毁 |
| `RedDot/FeatureGate/Runtime/` | 可选 `EmberFeatureRedDotSource`；聚合前抑制、同feature共享Observe、保留底层事实、Open重读、关闭期间源故障不恢复旧缓存 |
| `RedDot/Tests/Editor/` | Host及Scope定向契约用例；运行时程序集不引用NUnit/Test Framework |
| `Assets/Game/Module/RedDot/` | 保留默认关闭的旧Module/Config/枚举/Node；局部 `Game.RedDot.Runtime.asmdef`；链转换、真实Host适配、旧显示投影、旧代facade失效和迁移README |
| `Assets/Game/Module/RedDotFixture/Tests/` | Inbox只读+UniRx领域、Objective只读+EventBus自定义来源、Max聚合策略、测试Phase模块、实际序列化旧配置、Editor制作与集成测试、PlayMode测试 |
| `Assets/Game/UI/Runtime/Module/RedDotFixture/` | UI中心生成Page/Item/Binding；用户文件接Scope/Item生命周期；自定义特殊presenter把claim映射为黄色“!” |
| `Assets/GameResource/Resources/UI/Module/RedDotFixture/` | 正式中心输出的两个Prefab及模块资源目录；仅测试样例，发布Save前成套保护移出 |
| 正式手册/导航 | `Documentation~/manual/ui-red-dot.md`、包README/UI导航、API速查及base近旁README |

Runtime仅引用Basic/UniRx，无UI、FeatureGate、Table、产品类型或新增Manager。Integration/UI不引用FeatureGate；fixture业务及UI程序集同样可不使用FeatureGate，组合用例才引用可选桥。全部fixture受UNITY_INCLUDE_TESTS与独立测试Phase47208隔离，不静默开启生产业务。不新增专用消费Skill。

### 原始事实和通知

Count为非负long，Dot/Text/Special独立，父级始终消费原始子树贡献。Host按source/key共享读和订阅，更新相关节点及祖先，先完整提交再通知；语义同值去重、无关key不读。溢出失败关闭相关祖先且可恢复。严格就绪按InvalidConfiguration > Unavailable > NotReady取最高失败；策略故障只影响本节点Signal，原始健康数量不被策略改写。

Observe首值同步、多消费者独立；源同步首发/终止和Scope首值重绑均先登记SingleAssignmentDisposable。重入源变化合并drain；新revision/generation中断旧值分发；超过64轮ReentrantLoop失活；观察者异常隔离。Deactivate保留服务观察者，重新激活恢复；Dispose发布最终值并完成；迟到旧源/旧UI租约无效。

### 旧 API 可执行兼容

旧四脚本GUID及原字段/枚举值见 asset-guids.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/asset-guids.json`）。明确固定枚举1/2；沿整数生成legacy节点和贡献ID，不用枚举名称。配置重复/空链/null/缺引用/循环/冲突父级整份失败并使旧代失效。

Initialize/SetRedNode/GetRedNodeNum/GetNode/NumChanged/SetNum保持。Num及GetRedNodeNum仍是终点节点的旧int显示投影，数字cap99；State.TotalCount提供真实计数，QueryContribution提供功能当前sample。-1/-2/-3只在兼容边界转换，其他负值InvalidValue失败关闭。Children返回拓扑副本，SetNum仅写当前节点本地已配置贡献；重建/Reset后旧facade清零最后通知一次并断监听，旧写入不能进入新代。

真实旧SO用AssetDatabase创建、保存、重新加载，保留原RedDotConfig脚本GUID；验证子节点显示普通点时父仍真实计200、旧显示99、特殊/文本、非法负值恢复、事件投影去重及旧代写入失效。消费者自有asmdef需增加明确程序集引用；不声称任意消费程序集零迁移。

## 3. 真实 EUI 制作和行为

使用 `ember-eui-build`：两个目标先TryBuildPlan，再EUICreationService.Create；PrefabUtility编辑控件并finally卸载；EUIBindingEditorUtility登记真实绑定；保存并重新加载后TryRegenerateCode。读取实际Binding字段后才编辑用户文件，未手写Binding/EmberManaged。

- Page GUID：`40679c88a6d6b714898f213b643c60c1`。
- Item GUID：`d65d97e1f9009084db351a1768bf725a`。
- 制作入口：`Game.RedDotFixture.Editor.RedDotFixtureAuthoring.Create()`，显式一次性调用；已有资源时拒绝覆盖，不注册常驻菜单或域重载自动制作器。
- 回执：center-create-0.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/center-create-0.json`）、center-create-1.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/center-create-1.json`）、两个binding-snapshot JSON。
- 中心实际生成的Page注册保留为 `page-registration-center-generated.cs` 证据；全局GamePages.User.cs按创建前原字节恢复，测试使用隔离EUIPageDef驱动真实Manager，避免生产注册混入fixture。

正式运行使用EUIManager→EUIViewEngine→真实Prefab→EUIBindingBridge，Item通过EUIItemFactory创建。测试宿主只隔离资源Provider/Manager依赖，不替换Page/Item生命周期。覆盖首次无历史事件显示、清零/恢复、同来源两处呈现、HideViewOnly/Restore、Pause/Resume、已打开Reopen、Closed→Reopen保留Logic，以及engine Cleanup后缓存同Page/GO再开重建Logic。Item覆盖实体A→B同槽替换、旧租约释放、隐藏恢复、ResetForPool→BeginUse且OnInit不重放、隐藏目标销毁。

自定义扩展均在fixture实现：ObjectiveRedDotSource实际使用EventBus并只释放自己的登记；独立Inbox/Objective双Host均无需gate/globalservice；Max策略Signal=5/Total=8且父原始仍8；真实EUI自定义presenter呈现“!”。图像已实际打开检查：初次数字/特殊/Max（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/eui-initial-number-special-max.png`）、重置与恢复（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/eui-restored.png`）。无缺字或布局遮挡。状态与计数轨迹见 play-trace.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/play-trace.txt`）。

## 4. Unity 编译与定向验证

目标实例始终 `ember-unity-framework@b23e9b768e85ed30`，Unity6000.5.4f1。每批代码/asmdef修改后通过MCP显式compile=request；核对本轮编译完成、域重载时间及新API/MVID，再查Console后测试。首次wait_for_ready等待60秒超时，未盲目重发；后续域重载暂时未就绪按30秒间隔恢复，均恢复，未耗尽10次。没有使用dotnet、BatchMode、Editor.log轮询或自动刷新替代证据。

最后C#批次：compile started `1795166800253`，finished `1795166805085`，domain reload after `1795166815286`（Unix毫秒）；idle、非编译、非更新，来源见 compile-batch7-state.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/compile-batch7-state.json`）。已加载Runtime MVID `88e4c9ee-d3a5-4fda-b2b1-9ab9e96189c8`、UI MVID `3b2a003b-95de-42f6-b0ea-19b9a01033c2`、fixture Editor MVID `fd877ef0-6d16-4b00-925d-4fad078567ae`。收尾Console错误/警告均0：final-console.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/final-console.json`）。原场景FrameworkScene恢复、无脏场景、退出Play；两个服务均未注册、红点/FeatureGate目标租约均0。

仅执行新增/直接相关过滤，预期均为秒级；未全量测试或长时测试。总计66个不同Editor用例、4个不同PlayMode用例在最终适用代码上通过，无跳过。去重汇总及每个用例真实job关联见 validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/validation-summary.json`）。

| 实际批次/过滤 | job ID | 结果与证据 |
| --- | --- | --- |
| 初批Host | fed44916a9af4bf1975484fc17929a50 | 20/20，`editmode-host.json` |
| Host + RedDotFixtureIntegration + 既有FG重入/Module | 42ee3707356142da965e8b7d4b550ebc | 62/62，3.04s；`editmode-combined-first.json` |
| 红点Scope首值重绑/所有权 | 2643c0042dc24235b0cb9fc3e19ee308 | 2/2，0.62s；`editmode-scope.json` |
| 红点真实EUI3用例 + 既有FG真实EUI1用例 | bde1f7c7104b491a965b0820cffa0346 | 此原始job为3通过/1失败：主生命周期、两组合、既有FG通过；NeverActivated随后定向修正复验。保留`playmode-main-and-featuregate.json`，不将原job写成全通过 |
| NeverActivated有界帧末监测复验 | 3e949bd7080746d6bc6e0fcd749ffaa0 | 1/1，0.48s；`playmode-never-activated.json` |
| 独立双Host + 同步来源错误/首值Dispose | 676e1788708a470585bc1c6c684a6fc4 | 2/2，1.13s；`editmode-additional.json` |

### 发现与修正

1. 第三批编译发现PlayMode asmdef缺少Integration直接引用；补齐后编译/域重载通过。未改产品或旧FeatureGate行为解决测试接线问题。
2. 首轮真实UI（32d0c18631e84c51b5bcebc141cb056a）在最终隐藏目标销毁检查发现槽未释放。原因是销毁观察订阅AddTo同一target，被ObservableDestroyTrigger在OnNext前提前Dispose。修为独立销毁订阅，只有从未Awake且inactive目标另启UniRx监测，避免自取消。主生命周期随后通过；首轮失败完整保留`playmode-first.json`。
3. 新增NeverActivated专门回归初次等待不足：Unity销毁及UniRx监测都在帧末执行，测试先触发监测的调度yield，最多三个帧末要求归零，不能等待下一业务事件兜底。只调整该测试的有界等待，随后1/1通过，源/监听均回基线。
4. 本机exec shell中途遇MSIX启动环境错误；后续只读Git、文件hash和证据写入改用可用Node工具。Unity编译/制作/测试始终串行走MCP，没有用shell/Node替代Unity行为验证。

## 5. 逐 AC 自检

| AC | I1结果 | 对应证据与边界 |
| --- | --- | --- |
| AC01 | 自检通过 | Runtime依赖方向；两个独立Host/领域源、无gate/globalservice；默认旧Module关闭、Module非Manager；程序集/Integration测试 |
| AC02 | 自检通过 | 同节点多贡献、父聚合、Clear/同值/无关key隔离；重复/缺引用/环/重复source/旧链冲突失败且清旧代；Host与兼容测试 |
| AC03 | 自检通过 | 四形态及混合/降级/禁用、标记稳定排序、160+40真实200/显示99+、旧哨兵边界、long溢出恢复、局部策略故障；真实UI截图 |
| AC04 | 自检通过 | 多消费者/首值重绑、自解绑、旧租约、重入源变化/Activate/Dispose、旧源迟到、观察异常、循环停止；Scope租约与目标销毁（含NeverActivated） |
| AC05 | 自检通过 | 中心Page/Item/Binding；真实Manager与Factory；全部页面/Item时序、缓存同Page但Cleanup新Logic、目标销毁；制作回执/轨迹/截图 |
| AC06 | 自检通过 | Inbox当前读+UniRx、Objective只读+EventBus、独立双Host、无历史事件首值、无关key不读、就绪恢复、流完成/错误/Read错误、Module Reset/重启及仅释放自身 |
| AC07 | 自检通过 | 真FG Locked→Open→Locked、NotReady→恢复；decorator父级排除且底层事实保留；显式外容器Hide仍计父级且内badge继续监听；既有FG定向Editor/真实EUI回归通过 |
| AC08 | 源码兼容自检通过；正式模板操作待发布阶段 | 原GUID/字段/枚举、真实旧SO导入/调用/事件/重建已验证；本轮无Save/Bump/六子同步，不能标整体通过 |
| AC09 | 本轮本地编译/定向自检通过；独立验收待主对话 | compile/request、域重载、新程序集及Console证据，66Editor+4PlayMode去重通过；同一实施对话不冒充独立验收 |
| AC10 | 文档/API/基线保护自检通过；打包/发布待后续 | 手册/导航/接入样例一致、新文档链接0错误；95文件精确清单；180原基线文件hash不变、2文档追加；未bundle/升版/tag/push/模板封存 |
| AC11 | 自检通过 | 自定义Objective EventBus来源；Max策略Signal5/Total8/父8；真实EUI“!”presenter；通用Runtime不依赖Burner/业务类型/UI命名/产品单例 |

以上全部行为通过指实施自检。无指定外部消费项目，不作外部产品接入或人工签收声明。

## 6. 方案对照与未完成项

没有改变R2/D1需求和依赖分层。公开接口用小类/接口直接注入实现；State.Contributions保留各候选Value及贡献/来源身份，避免再重复一套marker候选类型。配置导入错误另提供 `InvalidateConfiguration` 以保留旧转换器精确错误并原子失效。显示策略故障保留可计算的原始TotalCount，仅Signal失败关闭，与父级原始汇总契约一致。

源码独立验收前不Save/Bump是主对话明确阶段安排，不是缺失授权。AC08模板部分、AC10正式bundle/版本/tag/远端发布部分继续待验证。主对话应先独立验收本源码和真实EUI；之后按D1第9节/发布技能执行受控保护事务、正式Save/Bump/六子ApplyParentSync及最终AC08/10复核。

本任务base白名单为：RedDotDefine/Module/Node（三个已改C#，Config保持）、新增局部asmdef/meta、README/meta；不把fixture或无关字体草稿写进base。正式Save复制整个受管目录，发布前必须成套暂移本轮RedDotFixture业务/UI/Resources及meta，并同样保护前一任务FeatureGateSkillFixture及相关表源/资产，按D1白名单审查、finally原字节恢复。不得直接改Templates~/ParentSnapshot~/hash。完整95清单中的测试资产和目录均为需排除的测试样例，不表示都进入模板。

实施阶段没有必须用户裁决的阻断。下一步由主对话收取本记录，安排另一对话独立验收；若需返工沿用本对话/问题ID，不自行创建下一阶段。dispatch.json由主对话维护。任务临时目录与全部证据保持，待整体验收与正式发布后主对话统一归档清理。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
