# 0.28.0统一发布补记

2026-11-22。当前统一版本与发布边界见[本任务当前记录](README.md)及[0.28.0发布说明](../../dev/release-0.28.0.md)。原暂停/未提交/待另行授权状态仅属下列历史；原实现/验收结论及失败证据保持，不改写远端回执。

## 原记录（历史）

# 20261120-ui-red-dot：入口交接

- 修订H6（独立复验A2回交）；2026-11-20，Asia/Shanghai；所有者20261120-ui-red-dot。
- 模式：完整多对话；来源为用户对模式问题明确选择完整模式，并授权创建阶段对话及发送本任务后续/返工消息。
- 主对话：01a1f81f-08e0-7d73-a463-a05ccf039d0f / local（由本会话环境定位）；项目C:/Users/wuyu/My/ember-unity-framework。
- 当前阶段：主对话已收取A2，源码/真实UI验收通过，RD-A01～04已关闭。用户最新要求暂停发版、先本地提交；包仍0.27.0、base仍0.12.0，无Save/Bump/版本修改/bundle/tag/push。当前整理正式记录并选择性提交；AC08正式模板与AC10发布部分待另一任务完成后统一发版，保留临时证据。
- 有效需求：[requirements.md](requirements.md) R3（产品需求沿R2，R3只调整先提交、暂停发版的安排）；有效方案：[design.md](design.md) D1。
- 有效实施：[implementation-i2.md](implementation-i2.md) I2；[implementation.md](implementation.md)及evidence/implementation/保留I1历史。
- 验收：本仓库另一对话独立验收，含真实EUI与隔离业务接入；无外部消费项目已接入声明。
- 上一任务：docs/tasks/20261120-ui-feature-gate/，156交付hash一致；已本地独立验收，未提交/发布。
- 基线：codex/release-0.26.0 / e30a81c7800cbbd65a29917e65973ff1d38074ea；embedded Ember0.27.0；Unity6000.5.4f1；base0.12.0，Assets/Editor/EmberEditingTemplate.json。
- 已有修改：evidence/baseline/git-status.txt及files.json，共182文件原始备份evidence/baseline/files/。保留上任务、bundle修复、字体及项目设置等所有现状。
- 正式收束位置：docs/tasks/20261120-ui-red-dot/；完整证据归档按公共规范使用.utmp/ember-task-archives/20261120-ui-red-dot/，当前尚未建立。
- 用户统一发布授权已记录在有效需求R2；开发/验收阶段不执行Git写操作或版本变更，主对话随后统一调度发布。

| 阶段 | threadId / hostId | 轮次/输入 | 状态/结果 | cursor/下一步 |
|---|---|---|---|---|
| 方案 | 01a1f823-988b-7bc0-9dba-d24e2f783132 / local | D1 / R2 | 方案文件已交付，本轮结束待主对话收取；无已知方案阻断 | 主对话核对D1再派发；cursor由主对话维护 |
| 实施 | 01a1f82d-9d4d-7703-8571-2d24fe6034ca / local | I2 / R2+D1+RD-A01～04 | 本轮完成待主对话收取；implementation-i2.md、11文件增量/97文件当前清单、103Editor+4PlayMode及5原探针自检通过 | 主对话交原验收A2定向复验；dispatch.json不由实施维护 |
| 独立验收 | 01a1f84e-f7d5-7552-a082-f206eb6d9c35 / local | A2 / R2+D1+I2 | 本轮结束待收取；源码/UI通过，RD-A01～04已关闭；acceptance-a2.md及evidence/acceptance-A2 | 主对话核对后继续正式模板/打包发布；cursor由主对话维护 |
| 提交/后续发布 | 01a1f86e-76c3-7893-af32-a486c9754889 / local | P1暂停发布，待选择性提交 | 已确认发版写操作均未开始；release.md | 先本地提交，后续任务完成再统一发布 |

主对话按依赖调度并有界等待，阶段仅写自己的产出和交接后正常结束。需求取舍回主对话；问题按稳定ID返工，连续两轮同问题无实质进展回用户。不重复创建已派发阶段。

## 独立复验A2回交（当前）

- 当前入口：[acceptance.md](acceptance.md)；有效结论：[acceptance-a2.md](acceptance-a2.md)，历史A1正文按原字节保存[acceptance-a1.md](acceptance-a1.md)。源码与真实UI独立验收通过，RD-A01～04均关闭，无新增返工问题；整体任务尚未完成。
- 本轮主动MCP编译/域重载完成：started1795168883163/finished1795168886594/reload1795168904651；恢复后加载I2四程序集MVID。最终Console错误0，6条预期FeatureGate状态诊断警告。
- 实际定向重跑103Editor/4Play全部通过；原A1五方法体原样重跑，失败条件全消除；另独立补4个矩阵共29组（首次/更新Read重入6、三类target回调含不同Badge与SetService18、两旧节点通知各重建3、双Host/真实gate终止与业务真终止区别2）。共9次探针/34场景通过，不混入107有名测试数。证据汇总（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A2/validation-summary.json`）。
- RD-A01：Dispose终态不可复活，较新合法Activate保持Ready/一份来源且最终Dispose归零；不是把active=true一律认作泄漏。RD-A02：三类回调后的旧写入失效，暂停/换绑/换服务/旧句柄均正确。RD-A03：整代旧facade先失效，多节点最后通知内连续重建不抛异常且最新代一致。RD-A04：gate完成/错误局部抑制，健康key继续更新，业务真完成/错误仍SourceCompleted/Fault。
- 受影响AC04/05/06/07/09及AC08源码兼容、AC10源码文档通过；AC01/02/03/11相关回归保持通过。AC08正式Save/Bump/六子同步及AC10正式bundle/版本/tag/远端发布仍待后续，本轮没有执行。
- 277个当前保护文件、97 I2任务文件及I1/A1/I2证据714文件核对无A2字节变化；A1历史正文哈希一致。未改产品/生成Binding/Prefab、模板快照或dispatch.json，未用HEAD覆盖原有修改。
- 收尾FrameworkScene无脏，非Play/编译/更新，两服务未注册、双方目标租约0。所有探针均内存方法体，局部资源finally清理，无Assets探针脚本或持久程序集。
- 下一步由主对话收取并核对A2后按D1/发布技能继续正式模板保护事务、Save/Bump/父同步与打包发布，最终复核AC08/10。保留所有临时证据与保护副本；未创建阶段/反向消息/归档清理，本轮正常结束由主对话wait收取。

## 实施I2回交（历史轮次）

- 有效记录：[implementation-i2.md](implementation-i2.md)；证据：evidence/implementation-I2/validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/validation-summary.json`）。103个Editor/4个PlayMode定向用例通过，其中新增37个问题回归；A1五个原脚本原样MCP执行，原失败条件全部消除。仅实施自检，待独立A2。
- RD-A01：旧源先断开/关闭状态先提交，再释放；较新生命周期请求生效，Dispose终态；外层激活每个回调边界检查代次并返回Superseded失败。原Dispose探针active=false/新源0；原Deactivate内Activate探针最终active=true/Ready7，最终Dispose全部归零，消除了inactive+残留源组合。
- RD-A02：标准target修订与Scope租约复核覆盖mapSpecial/mapText/formatNumber返回后的每个写入及Clear；Dispose/Suspend/同target/新target换绑均验证。原探针badge/special=false、订阅0；公开扩展接口保留。
- RD-A03：全体旧facade先结束代次并取走最后事件，再停旧Host并通知；外层初始化票据被替换后不填新字典。原探针重入成功、外层false、error=null，新代Host/facade一致，旧句柄无效。
- RD-A04：gate完成/错误按feature局部抑制，业务来源终止仍SourceFault/Completed；共享decorator会话不因另一Host订阅而重置故障。原gate.Dispose探针4→4/Ready，健康key继续变化；真正底层完成/错误另有回归。
- 精确增量：changed-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/changed-files.json`），9修改+2新增（测试C#/meta）；合并I1有效97文件SHA：task-files-current.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation-I2/task-files-current.json`）。275原保护文件中266字节未变，9修改全部属于本任务；字体图集/slnx/自动日志标签已恢复，I1历史证据与A1原字节一致。
- MCP本轮compile started1795168306473/finished1795168315754/domain reload1795168324779，新Runtime/UI/Legacy/Decorator程序集MVID已加载。最后Console错误0；原FrameworkScene、无脏场景、非Play，两个服务及目标租约0。
- 受影响AC04/05/06/07/08源码/09/10文档本地复验通过待A2；AC08正式模板与AC10打包发布仍留后续。未Save/Bump/改模板快照、提交/推送/升版；未改dispatch.json、未反向消息/创建阶段。
- 下一步仅由主对话收取、交原独立验收对话A2复验；I2不预写独立验收或整体任务通过。

## 独立验收A1回交（历史轮次）

- 有效历史记录：[acceptance-a1.md](acceptance-a1.md) A1；证据：evidence/acceptance-A1/validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/acceptance-A1/validation-summary.json`）。A1当轮结论不通过；不能因66个Editor和4个PlayMode本轮定向用例全部通过而覆盖额外5个独立探针复现的4项缺陷。四问题已在上述A2关闭，历史正文不改写。
- RD-A01/P1：Host释放旧来源时重入Dispose后外层Activate继续，已Dispose Host被重新激活并留下不能再Dispose的订阅；另有Deactivate期间重入Activate残留订阅。影响AC04/06/09。
- RD-A02/P2：标准target的mapSpecial回调Dispose Scope后，旧Present继续把Badge/Special打开。影响AC04/05/09。
- RD-A03/P2：旧NumChanged清理通知内TryInitialize，外层TryInitialize继续Add导致重复键异常及代次错配。影响AC04/08/09。
- RD-A04/P2：gate.Dispose的Observe完成被decorator直传整个红点流，未映射健康贡献也变SourceCompleted/Unavailable。影响AC07/09及AC10文档语义。
- 每项均有完整公开API复现cs.txt、MCP实际结果JSON、预期/实际、源码定位与复验要求，见acceptance-a1.md第4节（A1历史）。A1未修改产品修复问题，不降低需求，交主对话统一派原实施。
- 主动MCP编译送达后readiness60秒超时，短暂断线在至少30秒后第一次重连恢复，已核对本轮compile started1795167346027/finished1795167349368/domain reload1795167356025；没有重复编译请求。最终Console错误0，4条预期FeatureGate状态诊断警告。
- 本轮真实Page/Item普通生命周期、隐藏/从未激活目标销毁、两类源、自定义Max策略及特殊presenter、两种gate组合普通状态序列通过；额外复杂释放/终止路径失败已单列，源码验收未通过。AC08正式模板/AC10打包与远端发布继续待后续。
- 验收前275去重保护文件含182原基线和95 I1交付，95哈希全匹配；结束275/275验收前字节保持，无字体/slnx自动变化需还原。I1原证据已备份且字节未变。保留所有保护副本及本轮证据。
- 收尾原FrameworkScene、无脏场景、非Play/编译/更新，红点与FG服务均未注册，双方静态目标租约0。内存探针及其显式来源租约均清理，没有新增Assets探针文件。
- 原FeatureGate条件/Table/Skill既有验收仍按其原范围有效；本轮重新运行32个相关Editor与1个真实EUI用例，未全量回归；新decorator缺陷不代表旧功能开放本体退化。
- 主对话下一步：收取A1，向原I1派RD-A01～04；修复与主动编译/定向回归后交本验收对话复验，再继续正式模板/统一发布。本轮未改dispatch.json、未创建阶段、未反向发消息，正常结束由主对话wait收取。

## 实施I1回交（历史轮次）

- 实施记录：[implementation.md](implementation.md) I1；完整产品/样例文件与SHA：evidence/implementation/task-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/task-files.json`），共95文件（89新增、6修改，含meta）。没有本任务Templates~/ParentSnapshot~变化。
- 已实现：实例化通用Host及源/聚合/呈现公开契约、可选Module、稳定slot EUI Scope/target/presenter、可选FeatureGate decorator、base旧API/序列化/GUID兼容、两类领域和独立双Host样例、自定义EventBus来源/Max策略/真实EUI特殊presenter、正式手册/导航。
- UI由中心真实制作Page和Item，生成Binding未手改；用户文件接生命周期。制作回执、绑定快照、GUID、真实EUI轨迹及两个截图在evidence/implementation/。
- 最终定向自检：66个不同Editor用例、4个不同PlayMode用例通过。原始失败及修正保留，汇总不把含失败job改写为全通过：validation-summary.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/implementation/validation-summary.json`）。既有FG重入/Module和真实EUI相关回归通过；未全量测试、未外部消费验收。
- 最后代码批MCP主动编译、域重载、新程序集MVID及Console完成；最终错误/警告0。原FrameworkScene恢复、非Play/无脏场景；红点/FG服务和目标租约均清回0。
- 182文件原保护基线中180字节不变；API速查和包README仅追加红点内容。自动字体图集/slnx/日志标签变化已保护并还原。原字体、QualitySettings、EditorBuildSettings及已验收任务均保留；Git分支/HEAD未变。
- 方案偏差：无需求取舍变化；额外InvalidateConfiguration供旧配置导入器保持精确诊断；State.Contributions携带原始候选身份。销毁监测曾发现AddTo自取消已修复，NeverActivated回归有界三帧通过，详见实施记录。
- 待后续：另一对话独立验收；AC08模板封存/六子同步和AC10正式bundle/版本/tag/远端发布仍待发布阶段。当前没有必须用户裁决的阻断，不宣称整体任务完成。
- 发布前必须按D1第9节保护/暂移本轮三套RedDotFixture业务、UI、Resources目录及meta，并保留前一任务FeatureGateSkillFixture/表源等排除项；不得把测试样例/无关字体写进base。源码独立验收前不Save/Bump。
- 本阶段未改dispatch.json、未反向发消息、未创建下一阶段；正常结束由主对话收取。

## 方案D1回交

- 实际交付：`design.md` D1；本记录H2。`dispatch.json`由主对话独占，方案阶段未修改。
- 本轮核对：182个工作区文件及182个备份分别重算SHA-256，全部与基线清单一致；Git分支/HEAD及正式base身份未变化。base、六个派生Assets及六份ParentSnapshot的红点四个C#文件分别哈希一致；当前未发现子级红点特化差异。源码静态核对不算行为验收。
- 核心决定：通用实例Host+可选Module；显式单父森林；原始非负真实计数与Signal/Presentation分离；独立当前读取/变化流；共享源、原子提交、重入/代次释放；稳定NodeId/slot的EUI Scope；来源/纯聚合/纯呈现/presenter扩展点；旧枚举/字段/GUID与显示投影兼容。
- R2扩展验证计划：两类独立领域源；自定义EventBus来源；自定义Max聚合（TotalCount=8、Signal=5、父仍8）及真实EUI特殊呈现，无需改内核。默认实现契约已明确、尚待实施；不新增无边界插件系统或专用消费技能。
- FeatureGate决定：默认source decorator在聚合前抑制未开放贡献，保留源事实及恢复监听；明确另有容器隐藏但仍计父级的显式组合，不强制红点依赖FeatureGate。
- 模板/发布重要风险：正式SaveTemplate复制整个受管业务目录，不排除fixture/字体草稿。D1第9节要求发布前白名单差异与保护/恢复事务；源码自检/初轮独立验收后再由发布阶段正式Save/Bump/六子ApplyParentSync，AC08/AC10在最终操作复核前保留待验证，不预写通过。
- 未决/阻断：无必须先问用户的方案阻断。若现场不能安全临时保护未保存场景/其他写入，则停止模板Save部分并回交主对话，不能直接改快照绕过。
- 验证性质：只读源码/配置/哈希核对；未调用Unity MCP、未编译/域重载、未运行测试。所有AC的行为结果仍待实施和独立验收；模板操作、bundle、远端发布及外部消费均未执行。
- 下一步：主对话读取D1与R2后派发原实施提示词，明确以R2/D1为准；实施先完成包/Assets/真实EUI样例与定向自检，回交后独立验收。统一发布按D1第9节及ember-release-framework承接，不重新询问既有模式/授权。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
