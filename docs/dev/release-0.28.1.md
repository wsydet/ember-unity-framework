# Ember 0.28.1 发布说明

2026-11-22，Asia/Shanghai。兼容补丁基线 v0.28.0，发布标识 **v0.28.1**，包 `com.ember 0.28.1`。Windows Editor 6000.5.4f1；第三方依赖及可选包来源不变。

本轮修复及独立验收已通过，A1-DOC-001 经 I1-R3 修正、A1-R2 静态关闭。发布身份以远端 `origin/main` 和 annotated `v0.28.1` 的 peeled commit 相同为准；本文随标签封存，实际网络与归档回执保存在本任务本地 ignored 归档。正式交付、逐项 AC、验证与限制见[任务记录](../tasks/20261122-release-efficiency-mcp/README.md)。

## 交付内容

- Windows Patch 在写前为数据/部署基线组选择共同目录保留，部署身份记录和 Skill 同事务；保留原始字节、sidecar、最终投影/基线 guard 和 Recovery。
- 项目中心提供 public JSON `Preview → Apply → GetOperation` v1，覆盖 Save、Load、Bump、父同步、模板 Skill 及通用 Skill。真实冲突结构化返回；同 operationId 重入不重复执行，空返回/域重载后先查原 ID。GUI 与服务共用正式事务。
- Load 停车与显式 `scene_restore` 保护 dirty/Untitled/PrefabStage/新用户场景；不自动全局保存草稿。操作 journal 使用最新不可变修订，待恢复/清理状态继续阻断新写入。
- 公共技能新增 `ember-template-version`：最低框架0.28.1、真实 `template-maintenance-v1` 与协议版本守卫，仅框架源码项目执行正式维护；消费工程和 PackageCache 拒绝。14技能/38文件 bundle 来自真实源提交 `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc`，PS7 与 Windows PS5.1 `-Check` 通过。
- 通过正式中心移除旧 `Settings/DefaultVolumeProfile` 的两条失效活跃引用，保留19个有效组件参数、全部28个子对象 localID、原七孤立块、GUID 与实际渲染链。此旧 Profile 并非当前 Graphics→根 GlobalSettings 使用的另一份 Profile，不将清理描述为恢复特效。
- 发布规范采用影响矩阵、候选/证据复用、准确 UTC 分类及刷新参数账本，不固定七模板重封。旧23.605463秒只表示旧 push 加远端核验包络，纯上传时间/字节仍 unknown。

## 正式模板

七模板已通过正式 Save/显式 patch Bump/父同步封存，本阶段未重复 Load/Save/Bump。全部兼容框架0.28.1；六子父基线均为 base0.13.1 / `fff38d81226dc2f71272b6f96503463c`，实际 ParentSnapshot 已核验。

| 模板 | 版本 | sealed 内容 hash |
| --- | --- | --- |
| base | 0.13.1 | `fff38d81226dc2f71272b6f96503463c` |
| lane-defense-2d | 0.2.1 | `ff212226a16d8df7e574d5b22911bbe4` |
| platformer-2d | 0.14.1 | `c2db6d0f51b94bbb078821186232b5f1` |
| source3d-2p5d | 0.7.1 | `4c0aae98247c2b0cf203c1c82a85a10b` |
| topdown-2d | 0.2.1 | `29ffd5d4c34aa3024f52d30352d23211` |
| ui-game | 0.3.1 | `0edfaca067eb1ec566ba30a6e4d70758` |
| visual-novel | 0.23.1 | `9196c5dfffee821df9f815c03dee9279` |

## 实际验证与保护

I1最终 **91个唯一当前case（64方法）通过**；原首轮87例的65通过/22失败及全部复验谱系保留。A1独立 **23方法/38case通过**，不与91累计。I1及A1均有本轮主动 MCP 编译/完成/domain 重载证据；A1-R2仅文档静态复核，P2无新C#或资源变化，不重跑 Unity。

真实 base→topdown→base 的文件提交、两轮显式编译、具名 scene_restore 与原 setup 恢复完成；四纹理 GID/image hash/尺寸/dirty count、9 sidecar 保持。14操作（13 completed、1 no_change）终结，10文件事务清理完成，无 Recovery；现实模板技能 no_change 和同ID重入、通用远程检查、隔离公共源安装及能力/ownership拒绝均有原始证据。

原五草稿、149fixture/四注册、45 Store、技能维护源/owner/state保持；fixture继续在Git，未入正式模板。原 Python 缓存保持未提交，只有P2进入时的独立hash，不虚称存在任务最初hash。P2源index共享二进制、两种换行检出及字体配置通过；最终候选/HEAD检查与远端身份由发布回执承接。所有字体检查均为静态，不代表引擎导入/运行时视觉测试。

## 限制与升级

FONT02 的 DynamicTMP ImportResult 身份/元信息 warning 未消除，内部原因未知。没有新增字体诊断图或单独字体 ImportAsset/ForceReimport 调用，但历史 MCP all/assets 实际携带 ForceUpdate：审计到29条 all 请求表达式（28条有接受证据，1条 no_session 未送达）、1条 assets 接受、2条 scripts 接受；另有最后普通 Refresh 加显式编译。实际引擎字体导入次数未测量，写 unknown。已撤回“实际零强制导入”的旧表述，未追加强刷补数字。

原 null/default committer 的 OS 整根 rename 拒绝负控继续保留；本版修复的是 Windows Patch caller 显式 opt-in，不改变全局默认 committer、默认消费部署、独立技能或非 Windows 策略。真实锁/权限可使操作失败；回滚被 OS 最终拒绝时保留 Recovery，不承诺无条件回滚或崩溃原子性。

通用 Skill 首次 GeneralBatch 目录移动拒绝的外部原因仍未知；后续真实远程检查、隔离正式安装、短/长路径正控及确定性 incoming 锁负控通过，不将未知持有者问题宣称已修复。框架维护源覆盖、foreign owner、未知 schema、缺 API 仍拒绝。

没有全项目重测、完整 Player/字形/全资源视觉验收、外部消费升级、强杀恢复、Linux/macOS 验证，也没有实际卸载 MCP 包另建工程编译。静态程序集引用检查确认 Core/UPM 无 MCP/Newtonsoft 硬引用。原 DingTalk 體/語覆盖限制仍单独保留。

已有消费工程通过 `Ember/UPM Manager` 升级并完成编译，再独立预览需要的模板 patch。包升级不自动替换已部署 Assets；独立 Skill 更新也不安装实现代码。源码维护端可调用 `$ember-template-version 更新有改动的模板，保留当前草稿`；普通 Save、显式 Bump、父同步和 Skill 同步分别核实，不保存当前含 fixture 的开发 Assets。

协议见[项目中心](../../Packages/com.ember/Documentation~/maintenance/project-operations.md)，技能见[维护说明](../../Packages/com.ember/Documentation~/maintenance/ai-skills.md)。声明见[release-0.28.1.json](../../Packages/com.ember/Dependencies~/release-0.28.1.json)及[manifest-0.28.1.json](../../Packages/com.ember/Dependencies~/manifest-0.28.1.json)。
