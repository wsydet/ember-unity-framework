# 0.28.0统一发布补记

2026-11-22。当前统一版本与发布边界见[本任务当前记录](README.md)及[0.28.0发布说明](../../dev/release-0.28.0.md)。原暂停/未提交/待另行授权状态仅属下列历史；原实现/验收结论及失败证据保持，不改写远端回执。

## 原记录（历史）

# UI 功能开放：正式交接

- 任务：20261120-ui-feature-gate；完整模式；2026-11-20，Asia/Shanghai。
- 状态：本地开发与本仓库约定范围独立验收完成；主对话已核对归档、全部原始文件SHA256、正式链接及156个交付文件快照。正式发布及外部消费不在完成声明范围。
- 范围：条件观察与业务只读接口、功能配置与查询/观察、EUI绑定、可选Module装配、消费端接入技能。
- 有效记录：[需求 R1](requirements.md)、[方案 D1](design.md)、[实施 I2及I1历史](implementation.md)、[独立验收 A2及A1历史](acceptance.md)。
- 正式用法：[功能开放手册](../../../Packages/com.ember/Documentation~/manual/ui-feature-gate.md)；[接入技能](../../../.agents/skills/ember-ui-feature-bind/SKILL.md)。
- 基线：codex/release-0.26.0，e30a81c7800cbbd65a29917e65973ff1d38074ea + [本任务交付文件快照](files.json)；包为embedded工作区0.27.0，Unity6000.5.4f1，正式编辑base0.12.0未变。
- 验收地点：本仓库真实EUI路径与隔离消费接入样例；没有指定/验收真实外部消费项目，没有人工鼠标签收或全产品启动验收。
- 原有改动：字体资源、QualitySettings、bundle换行任务等保留；执行期间其他任务新增EditorBuildSettings中的TopdownArena也保留。生产Table生成区和页面注册恢复原字节。

## 阶段及授权

用户选择“按照 完整模式来实现这个”，授权主对话创建阶段对话并派发任务内后续/返工。各阶段均复用当前checkout，未新建worktree、切分支或提交。

| 阶段 | 对话/host | 最终结果与轮次 |
|---|---|---|
| 主对话 | 01a1f7b5-a7e0-7322-b4c6-c6e967cb72fd / local | 收取、核对与归档 |
| 方案 | 01a1f7c2-c69e-7b22-b23e-bec0c12feaac / local | D1，接受 |
| 实施 | 01a1f7cd-ab13-7b20-b216-ce425e4bc4df / local | I1完整实现；I2修复FG-A01/02 |
| 独立验收 | 01a1f7f6-2c66-77a2-ad66-bc1556a1424e / local | A1发现两问题；A2关闭并逐AC通过 |

## 验证与问题关闭

FG-A01（普通按钮解绑覆盖最新业务禁用基准）与FG-A02（首值重入导致活跃消费者丢失共享channel）均由原实施修复、原验收独立关闭。A2原探针、34/34定向EditMode与1/1真实EUI生命周期通过；A1有效证据覆盖FSM13例、Runtime/Module23例、能力安装9例和独立页面技能A/B。各批存在重叠，不累加为唯一总用例数。无全量重测。

最终编译/域重载完成，Console错误0；无注册FeatureGate服务、无UI租约、无活动测试Definition，非Play，FrameworkScene。具体运行ID、MVID、时刻及限制见验收正文和完整证据。

## 分发边界与后续发布

本地实现与独立验收已覆盖约定范围。正式技能源提交、AISkills~/bundle构建、推送/tag/发布、外部消费升级安装、模板Save/Bump/部署均未执行，也不属于本轮授权。原构建器要求技能源已提交，未绕过或伪造sourceCommit；源码fixture安装只是本地契约验证。

消费端正式获取需由后续发布任务：核对并提交本任务技能源和产品源码 → 按正式构建器生成bundle并通过-Check → 发布包含该能力的框架版本 → 消费项目正式升级、编译、安装/更新技能并重载会话 → 调用技能接入指定UI。不能仅更新技能而假定旧框架已有API。

完整证据位置、SHA256及用途见 [archive.json](archive.json)。原始资料保留在项目本地永久证据目录，不随Git同步；团队迁移须另行传递原包并核对SHA。

归档文件evidence.zip共332个文件，915799字节，SHA256为cca36f8c0d8b5015d083feacf6efde356dd0da0aaf08297775b207ca40a80dff；压缩包与解包原件均保留。校验结果见 [verification.json](verification.json)。已核对精确绝对路径、332个文件所有权与归档哈希、无reparse point后，仅移除本任务临时目录；实际结果见 [cleanup.json](cleanup.json)。永久归档、测试维护源及其他任务均保留。
