# 发布效率、MCP 操作与三项遗留：正式任务记录

任务 `20261122-release-efficiency-mcp`，2026-11-22，Asia/Shanghai。基线 v0.28.0 / `02c7647e327228d61725c1b0fb9edcbef2cf4e77`，交付 v0.28.1。框架+模板升级；没有 UnityFarm 产品业务、PackageCache 修改或外部消费升级。维护端新技能和协议是可选 Editor 能力。

用户选择完整模式，明确授权120～180分钟定向验证、正式模板处理、独立验收通过后直接发布补丁并保留草稿；不包含强推、移动旧tag或消费端升级。Root统一调度，D1设计→I1实施/返工→A1独立验收→P2发布；A1-R2已关闭唯一文档问题，无待返工产品问题。最终发布身份应由Git远端main与annotated v0.28.1 peeled共同确认，本地发布回执提供实际时点；Root最终收束与清理单独承接。

## 需求、方案及交付

Windows Patch caller 在写前为数据及部署基线组选择共同目录保留，身份记录/Skill 同事务且保留 raw guard、锁拒绝及 Recovery；正式 Preview/Apply/GetOperation v1 覆盖 Save/Load/Bump/父同步/模板Skill和通用Skill，结构化冲突、幂等、latest journal、场景停车及显式 scene_restore；公共 ember-template-version 最低0.28.1并要求真实 template-maintenance-v1，仅框架源码维护端；旧 VolumeProfile 两失效活跃引用通过正式中心清理并传播七模板；发布影响矩阵、候选复用与准确刷新指导。第三方依赖不变。

采用正式事务而非另建写盘通道；Preview绑定工程、基线、参数、原始文件/目录与Skill owner，Apply写前复核，operationId与最新不可变journal承担幂等/恢复观察。文件提交、编译、清理、scene_restore分别报告；不把空MCP返回当失败而重发。Save调度从不能可靠运行的一次性delayCall改为一次Editor update，自动调度UnityTest验证。Load停车只恢复自己的原场景，冲突可仅重做scene_restore，不再次Load。

Windows Patch在加入部署基线后冻结dataTargetCount并显式ForWindows；记录/Skill后加同事务，原字节/sidecar/最终投影/baseline guard保持。全局默认策略不变。Profile只移出缺失的两个活跃引用，不删除子对象；native序列化补入的worldOffset/filter均为默认false/zero，19有效参数JSON与原值相同。

## 正式七模板

| 模板 | 版本 | sealed 内容 hash |
| --- | --- | --- |
| base | 0.13.1 | `fff38d81226dc2f71272b6f96503463c` |
| lane-defense-2d | 0.2.1 | `ff212226a16d8df7e574d5b22911bbe4` |
| platformer-2d | 0.14.1 | `c2db6d0f51b94bbb078821186232b5f1` |
| source3d-2p5d | 0.7.1 | `4c0aae98247c2b0cf203c1c82a85a10b` |
| topdown-2d | 0.2.1 | `29ffd5d4c34aa3024f52d30352d23211` |
| ui-game | 0.3.1 | `0edfaca067eb1ec566ba30a6e4d70758` |
| visual-novel | 0.23.1 | `9196c5dfffee821df9f815c03dee9279` |

全部framework0.28.1；六子父版本base0.13.1及hash `fff38d81226dc2f71272b6f96503463c`，actual/content/sealed及父快照实核通过。I1经正式API完成，P2仅复用，不再封存；八处三方KeepChild保持子原GUID/字节。fixture及原字体草稿未进模板。

## 验证、失败谱系与独立验收

Windows Unity6000.5.4f1：I1最终91个唯一当前case通过（64方法），首轮87例65通过/22失败及后续复验原件保留；A1另23方法/38case独立复验通过，不与91相加。主动MCP脚本编译和domain重载完成；A1-R2仅静态关闭A1-DOC-001。真实base→topdown→base文件提交、显式编译、具名scene_restore完成，14操作13completed/1no_change、10文件事务清理完成。真实模板技能no_change及同ID重入、通用远程检查、隔离正式安装/能力负控、latest门禁通过；维护源覆盖被拒绝。七模板actual=content=sealed、六父快照及base0.13.1父指针通过。原五草稿、149fixture/四注册、45 Store及Skill owner/state保持。P2已从真实源提交构建14技能/38文件bundle，PS7与PS5.1 -Check通过，源index共享二进制/两种换行检出及字体配置通过；最终HEAD和远端核验另见本地发布回执。FONT02未定位，引擎实际字体导入次数unknown；历史all/assets ForceUpdate偏差及准确请求计数保留。未全项目、Player、外部消费端或非Windows验证。

I1最终脚本编译：2026-11-22 11:29:25.5228558Z开始，11:29:37.2682548Z完成，11:29:38.1745109Z重载；Core MVID e1f0c9be-d9da-4087-93f3-cabcaa506572。A1 11:44:43.8040009Z开始、11:44:46.6249782Z完成、11:44:53.902Z观察到重载。A1精确测试job e7efb110891246f7a9539861c888d5c4：11:47:12.332Z至11:55:22.692Z，38 passed/0 failed/0 skipped。A1-R2于12:09:12.621672Z静态关闭A1-DOC-001，没有重跑Unity。

首轮I1 87例65通过/22失败、后续38例19/19、32例14/18和定向修复复验原件保留；最终91个叶子去重只取每例最后结果。旧默认策略负控失败不计为已修复分支通过；首次通用安装拒绝、A1误用内部DTO探针及空返回观测均留证，不删除失败历史。I1收尾Console0error/1既有CS0436；A1最初0error/warning，收尾0error/6条MCP传输warning；既有FSM UAC1001历史另列，不冒充本轮产生。

P2源index共享二进制与两种换行检出通过；第一次在全部校验后临时目录清理WinError145，任务内临时根复跑正常。PS5.1首次因进程执行策略拒绝，按文档加当前进程ExecutionPolicy Bypass后正常；两次失败日志保留。没有更改机器执行策略或修改检查器。

## 逐项验收

| AC | 最终交付与验收边界 |
| --- | --- |
| 01 | Root依次调度D1、I1、A1及P2；完整模式与直接补丁发布由用户明确授权。 |
| 02 | FONT02有限调查，未知原因允许保留；准确公开历史ForceUpdate偏差与引擎计数unknown，未宣称修复。 |
| 03 | 两失效活跃引用移出，19有效组件完整JSON参数/localID保持，28子对象及原七孤立块保持；七模板正式传播。 |
| 04 | Windows Patch实际caller锁/故障/跨组回滚/Recovery通过；旧null负控与真实OS拒绝边界保留。 |
| 05 | 发布影响矩阵、候选复用、guard与UTC分类落盘；A1-DOC-001仅文档返工后独立关闭。 |
| 06 | Save/Load/Bump/六父同步/模板Skill/通用Skill正式门面与GUI共用事务；真实请求和隔离安装分别留证。 |
| 07 | 同ID幂等/异参拒绝/过期/跨domain unknown、最新journal双向门禁及深层错误链通过，query不重做写入。 |
| 08 | dirty/Untitled/PrefabStage/scene ownership与具名scene_restore通过；Skill备份/ownership/API拒绝及无硬依赖静态核验通过。 |
| 09 | 现实源码维护请求经public JSON得到no_change，同ID重入不升版；旧包及错误身份拒绝。 |
| 10 | 唯一维护源、公共catalog14、最低0.28.1/API守卫；真实sourceCommit bundle38文件及PS7/PS5.1检查通过。 |
| 11 | 原五/149fixture/四注册/45 Store/技能owner/state逐字节保持；缓存无最初独立hash，P2另记进入/退出hash。 |
| 12 | I1主动MCP编译/域重载、91个当前唯一case最终通过；A1另23方法38case通过，不全项目/Player。 |
| 13 | 本版发行资料与真实源bundle交付；annotated v0.28.1、main与peeled按Git/本地网络回执核验，不能凭文档预写断言成功。 |
| 14 | 本目录自足承接需求/设计/实施/独立验收/限制和证据索引；本地最小可恢复归档保留原件，Root最终独立核验后精确清理。 |


## 使用与保护

框架源码项目调用 `$ember-template-version 更新有改动的模板，保留当前草稿`；先Preview、具名Apply，断连先GetOperation原ID。普通Save与显式Bump分开，模板父同步不重放。旧0.28.0缺API拒绝，即使同版本号但缺方法/协议也拒绝；消费/PackageCache不能执行维护端保存。已有消费端经UPM Manager升级、编译后再预览模板patch，不手改manifest/lock。

真实源提交 `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`，公共catalog14、bundle38文件；源提交与随后发布提交区分。原五SHA、fixture/四注册、45 Store拓扑及技能文件/owner/state由原manifest与P2检查核对；仅两份授权刷新指导变化。原用户Store、草稿字体CAS只在本地ignored归档，公开Git不含其原文。原Python缓存不入提交，P2以进入时hash对照退出，不能声称任务最初独立hash。

## 已接受限制

FONT02 的 DynamicTMP ImportResult 身份/元信息 warning 未消除，内部原因未知。没有新增字体诊断图或单独字体 ImportAsset/ForceReimport 调用，但历史 MCP all/assets 实际携带 ForceUpdate：审计到29条 all 请求表达式（28条有接受证据，1条 no_session 未送达）、1条 assets 接受、2条 scripts 接受；另有最后普通 Refresh 加显式编译。实际引擎字体导入次数未测量，写 unknown。已撤回“实际零强制导入”的旧表述，未追加强刷补数字。

原 null/default committer 的 OS 整根 rename 拒绝负控继续保留；本版修复的是 Windows Patch caller 显式 opt-in，不改变全局默认 committer、默认消费部署、独立技能或非 Windows 策略。真实锁/权限可使操作失败；回滚被 OS 最终拒绝时保留 Recovery，不承诺无条件回滚或崩溃原子性。

通用 Skill 首次 GeneralBatch 目录移动拒绝的外部原因仍未知；后续真实远程检查、隔离正式安装、短/长路径正控及确定性 incoming 锁负控通过，不将未知持有者问题宣称已修复。框架维护源覆盖、foreign owner、未知 schema、缺 API 仍拒绝。

没有全项目重测、完整 Player/字形/全资源视觉验收、外部消费升级、强杀恢复、Linux/macOS 验证，也没有实际卸载 MCP 包另建工程编译。静态程序集引用检查确认 Core/UPM 无 MCP/Newtonsoft 硬引用。原 DingTalk 體/語覆盖限制仍单独保留。

## 记录与本地恢复

[发布说明](../../dev/release-0.28.1.md)、[项目中心协议](../../../Packages/com.ember/Documentation~/maintenance/project-operations.md)、[模板技能说明](../../../Packages/com.ember/Documentation~/maintenance/ai-skills.md)为可分发正文；[证据索引](evidence-index.json)记录原件名称与SHA。本目录无需临时路径或聊天即可解释范围和结论。

大型/用户原件不上传：本任务自有必要原件、恢复blob与操作/编译/测试原结果在仓库本地ignored目录 `.utmp/ember-task-archives/20261122-release-efficiency-mcp/`；归档manifest逐文件SHA且可读，发布后tail记录Git/网络UTC与保护结果。旧0.28.0约1.57GB ZIP及冻结效果包只以既有稳定索引引用，没有复制、重打、改删或重新哈希。当前工作流由Root最终核Git/远端/正式文件后精确收束，P2不提前删除调度目录。
