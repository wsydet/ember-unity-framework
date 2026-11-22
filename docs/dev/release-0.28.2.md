# Ember 0.28.2 发布说明

2026-11-23，Asia/Shanghai。兼容补丁基线 v0.28.1，目标标识 **v0.28.2**，包 `com.ember 0.28.2`。

本版修复 Windows 消费项目完整模板重新部署时，深层共同目录句柄阻止祖先目录 rename 的问题。框架源码修复、I2/A2定向验收、R1独立静态候选审查及P2本轮编译/实时正式模板核验均已完成。发布身份以 origin/main 与 annotated v0.28.2 的 peeled commit 相同为准，实际push及最终远端核验分别由发布回执记录。P1曾缺框架MCP的历史及P2关闭证据见[发布准备记录](../tasks/20261123-windows-consumer-template-redeploy/release-preparation.md)。

## 交付行为

- 新具名消费完整替换入口保持消费身份和Skill生命周期；Windows写前选择共同目录保留，同拼写共同目录及原字节相同文件保持原位，实际变化文件和最大增删/类型变化子树继续rename备份/落位。非Windows显式ReplaceRoots。
- 五根仍须等于正式目标的完整部署投影，清除本地额外内容。资源/.meta、顶层sidecar GUID、封存源及外部冲突guard保持；业务、部署记录、原稿基线、技能源/发现副本和owner/state共用一笔事务。
- Recovery准备、owner lease及父目录创建的真实OS失败带阶段、路径、逻辑/物理索引和原异常链。恢复清单分列历史动作与当前存在性/raw，回滚不完整或清理失败保留整个owned stage，foreign内容不自动删除。
- API/面板区分提交失败、完整回滚、Recovery待办、已提交清理待办及已提交后处理失败。BuildSettings、映射、Refresh和OpenScene后处理异常不重放已提交文件事务；原GUI确认、场景guard及editing Load opt-in保持。

## 模板、技能与依赖

七模板及六份ParentSnapshot均沿用v0.28.1；同minor框架patch允许保持兼容声明0.28.1。没有Load/Save/Bump、父同步或editing记录改写，当前工程草稿不保存到模板。

| 模板 | 内容版本 | content/sealed hash |
| --- | --- | --- |
| base | 0.13.1 | `fff38d81226dc2f71272b6f96503463c` |
| lane-defense-2d | 0.2.1 | `ff212226a16d8df7e574d5b22911bbe4` |
| platformer-2d | 0.14.1 | `c2db6d0f51b94bbb078821186232b5f1` |
| source3d-2p5d | 0.7.1 | `4c0aae98247c2b0cf203c1c82a85a10b` |
| topdown-2d | 0.2.1 | `29ffd5d4c34aa3024f52d30352d23211` |
| ui-game | 0.3.1 | `0edfaca067eb1ec566ba30a6e4d70758` |
| visual-novel | 0.23.1 | `9196c5dfffee821df9f815c03dee9279` |

六子父指针保持base0.13.1及`fff38d81226dc2f71272b6f96503463c`。第三方依赖与可选包目标保持0.28.1。14公共技能/38文件bundle沿用真实sourceCommit `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`，不重建来源身份；声明中的技能revision指向目标发布tag，内容不变。共享字体使用候选/index正式字节，包内DingTalk本地草稿排除发布。

## 验证与保护

实现12文件聚合SHA-256为`453bef25d0041fd69d9c90bd71b4a2ef955ca94972b9c5a913feccf0fd557954`，逐文件与算法见[实现清单](../tasks/20261123-windows-consumer-template-redeploy/implementation-files.json)。I2以MCP主动请求scripts/request编译，Core MVID从016d6c11-25b3-49bb-8431-f56f653ff513变为d1178ef4-da8e-4e33-9c06-cbfc71569d5c，测试程序集为01628396-095c-4d5c-8cc3-dc3ec27343dd；域重载完成后读取Console。A2测后保持同MVID且idle。

I1原68项为63通过/5失败、932.38秒，超出用户5分钟上限；历史不改写。I2修正/回归11项全通过、74.08秒；A2独立9项全通过、142.56秒，两轮均低于5分钟。有效证据按影响复用，不相加为一次68全绿；发布准备未重跑测试。真实share7/3负对照/成功identity、五根raw、四组各25节点Recovery/owner及三创建OS错误的独立核对见[验收记录](../tasks/20261123-windows-consumer-template-redeploy/validation.md)。

0.28.2在已验收源码之上改包版本/发布文档，并按主对话授权仅删除新增测试第225行12个尾随空格，逻辑/行数/GUID不变。历史implementation-files.json及A2 raw聚合不变，新测试raw SHA为`2294e988d7fea4909e275affdcce24ae6941bee8c58961d475046538551bdefb`，当前12文件raw聚合为`4e08b79a84f99366e17f5df146f76e0e84001c87f746fe415d42dcdb4dbca060`，新raw不冒充A2同hash；旧测试证据的包字段为0.28.1；P1当时缺框架MCP的历史保留；P2在用户确认后恢复正确实例，已为本次空白修正后的候选显式请求编译并核domain/MVID/Console、实际包及正式模板，P1-MCP-001关闭。离线模板hash及候选共享二进制/两种换行检出、字体配置和bundle检查由发布准备记录承接；静态检查不替代Unity导入或视觉验收。共享二进制原命令字节及两种检出校验PASS但临时目录清理exit1，随后只设置该次TemporaryDirectory(delete=False)、保留新检查目录后完整原验证脚本通过；原失败保留，检查脚本未修改。12个原草稿以任务原始baseline.json核对，包含包内DingTalk；原fixture、Recovery、缓存继续保留。

## P2 实时发布核验

正确实例为ember-unity-framework@b23e9b768e85ed30，projectRoot为本框架仓库，UPM实际来源Embedded、版本0.28.2。仅发出一次scope=scripts、compile=request（mode=if_dirty、wait_for_ready=true），没有资源强刷或SaveAssets。原请求返回60秒readiness超时，随后一次查询也短暂ping未应答；间隔至少30秒查询同实例恢复，未重发编译。UTC2026-11-22本轮compile start为22:01:13.246、finish22:01:16.438，domain reload完成22:01:25.205；当前idle、无测试运行。

加载Core MVID为d1178ef4-da8e-4e33-9c06-cbfc71569d5c，测试MVID为ad2ee039-38c9-4614-83dc-15ab4ddafbe7。二者在本轮请求前后相同，测试MVID与历史I2/A2不同；本轮完成依据是请求后的新编译/domain事件，不声称本轮发生了未观察到的MVID变化。Console的error/warning完整查询为0错误、2条MCP WebSocket警告，未清Console。

通过正式public GetTemplates、ComputeTemplateContentHash、ValidateTemplateGraph和GetEditingTemplate，只读核七actual=content=sealed、六父快照actual=parentContentHash、base0.13.1父版本/指针及editing记录；graphIssues为空。全部与v0.28.1相同，兼容声明保留0.28.1，没有Load/Save/Bump/父同步。无需UPM Resolve。原12草稿及候选源码、缓存和原恢复现场继续保持；P2未运行行为测试，按已记录空白等价复用I2/A2。完整编译与验证记录见[本地验收记录](../tasks/20261123-windows-consumer-template-redeploy/validation.md)。

## 限制与消费升级

大小写变化仍可走整根替换，必须删除/改名子树或变化文件的真实锁仍会失败；回滚被OS拒绝时保留Recovery，不承诺跨文件瞬间切换、崩溃自动恢复或任意外部漂移自动合并。后处理为正式helper注入，真实GUI完整操作/public包解析及Linux/macOS Unity实机未执行，Player未构建。FONT02及此前未定位字体导入问题仍保留；本轮没有显式字体Import/ForceUpdate或诊断图，引擎实际导入次数unknown。

正式发布并另获消费升级授权后，通过`Ember/UPM Manager`获取修复，再完成编译与[消费端验收](../tasks/20261123-windows-consumer-template-redeploy/consumer-acceptance.md)。包升级不自动部署Assets。本轮没有升级或重部署Windward，其已恢复platformer-2d0.14.1业务保持，消费验收仍待，任务不归档清理。

声明：[release-0.28.2.json](../../Packages/com.ember/Dependencies~/release-0.28.2.json)、[manifest-0.28.2.json](../../Packages/com.ember/Dependencies~/manifest-0.28.2.json)。
