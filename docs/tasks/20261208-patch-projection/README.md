# Windows Patch 提交投影校验时序补丁

2026-12-08，当前对话实施与自检；不创建阶段对话或子代理。归属：仅框架升级。工作区是未发布 com.ember 0.30.0 候选；正式编辑身份 base 0.13.6，FrameworkScene。Assets/Editor 旧部署记录 base 0.5.0 不是开发端活动身份。八模板美术整改沿用 [既有验收](../20261207-art-ui-atlas/acceptance.md)，本轮不重放模板保存/封存。

## 根因与修复

通用事务先备份全部目标，再按逻辑组落位。Patch 将基线算作最后数据组，部署记录则为后续辅助目标。旧 ConfigurePatchProjection 在最后数据组扫描整个 Assets：真实部署 JSON 此时在 Recovery，原位 .meta 被误报孤立。

本轮只调整 Patch caller 的投影校验，不改变通用事务顺序：

- 数据阶段验证各数据目标原始树，以及 Game、Resources、Ember/Editor、Settings、GameResource 五根的完整准确投影；逐根保留资源/.meta 检查，另维护跨根 GUID 唯一性。
- 全部目标落位后，再次验证源、sidecar、五根及所有事务目标原始字节/路径/物理目录；检查部署记录和原稿基线的活动 ID、版本、hash，并校验基线原稿内容。
- 部署记录 .meta 纳入预览及提交保护，不参与搬移；这只是保护补充，核心修复为分阶段校验范围及最终辅助目标校验。
- 原有暂存整体 GUID/非受管碰撞预检、源快照、根 meta、技能/扩展目标、失败回滚、Recovery 所有权/保留机制继续复用。

## 文件索引与恢复

- [实现](../../../Packages/com.ember/Core/Editor/EmberProjectSetup.PatchCommit.cs)
- [回归与相关提交测试](../../../Packages/com.ember/Tests/EditMode/EmberTemplatePatchCommitEditTests.cs)
- [测试与现场证据](evidence/)：修改前两个文件原文、初始 dirty 清单、首次失败及最终测试 JSON、编译状态和 Console。
- 首次红灯夹具保留于 `Library/EmberPatchTests-18a75e46f4f145528950bb1b06f7d492`，未清理。夹具仅临时文件系统目录，不是创建独立 Unity 工程。

如需撤回本轮源码修改，按 evidence 中两个 before.txt 与当前内容审阅合并；不要 reset 或覆盖既有工作区。测试成功夹具由原测试 TearDown 清理；失败夹具由原契约保留。Recovery 故障用例核对 owned stage、owner、receipt、原异常及记录/meta 原始树。

## 边界与后续

不创建或修改消费项目、PackageCache、Player 副本；不编辑 Templates~、ParentSnapshot~ 或任何版本号；不全局 SaveAssets、不清 dirty、不暂存/提交/推送/tag/发布。当前八模板结果和开发夹具保留。

本项只证明框架内 Windows 实际 CommitTemplatePatch 默认调用路径的文件系统回归，不替代真实消费项目界面及升级验收。非 Windows 路径未改、未执行。本项不处理字体；后续字体修复仍须完成其独立任务，不能将本补丁测试当作字体通过。两个补丁完成后，由统一收尾对话准备 0.30.1、CHANGELOG、发布元数据及发布检查，本轮保持 0.30.0。

## 自检终态

24 个定向用例最终均有通过证据，分批验证，未声称一次全绿或全量通过：

- 红灯 job `fb68bd9dcd5a496788771bf3fd315d37`：2 项中有 meta 项按原报错失败，无 meta 项通过。
- 主批 job `ad52d9543b784f029992110ae0f3fb03`：24 项，22 通过、2 失败。两项失败是新增测试错误要求事务覆盖外部改写后的新内容；实现实际已拒绝且保留 Recovery。未更改通用事务来迎合测试。
- 修正预期后 job `42baad67a6dd4cb2924dcae34812985f`：记录/基线 2 项通过，确认错误可检测、旧原稿字节及 receipt 留在 Recovery。原失败夹具 `Library/EmberPatchTests-3ffb89bbc9e14ffca7c2a2929249090e` 和 `Library/EmberPatchTests-bc60f93174ca4f25849931f19b124acd` 保留，两个恢复清单另复制至 evidence。成功测试的临时夹具沿用 TearDown 清理，但这两份原失败现场不清理。
- 最后增加 meta 原始树指纹断言后 job `9ac5097be6a348aaaca17a77a460f54c`：有/无记录 meta 2 项通过，原始字节和 GUID 保持。

主批通过项包括五业务根孤立 meta 各 1、三阶段注入失败完整指纹恢复 3、回滚 OS 拒绝保留 owned stage/receipt 1、清理失败保留清单 1、源/项目/基线/根 meta 原字节漂移 4、完整业务投影拒绝外部修改 1、九技能辅助回滚 2 与一致身份成功 1、直接相关通用事务提交/回滚 2，以及正常 meta 兼容 2。

Unity MCP 对当前框架 WindowsEditor 6000.5.4f1 主动使用 `scope=scripts, compile=request`。最后本轮编译 started=1796731244111、finished=1796731246535、domainReloadAfter=1796731252074；随后状态 idle、非 compiling/updating、ready。读取 Console error 0；最后测试后查询 error/warning 0（未清 Console）；此前编译查询曾显示两个既有 UAC1001、FeatureGate 夹具 CS0436 及桥接 WebSocket 警告，不将它们描述为已修复。测试中一次结果查询断连，等待 30 秒后取回原 job，未重跑不明请求。

`git diff --check` 通过，暂存区为空。前后 porcelain 清单对比仅两个本轮源码文件从未修改变为修改（任务目录本身在已有忽略规则下可能不显示，但材料实际已落盘），其余既有 dirty 条目保持；这不是对全工作区字节逐一认证。未测字体实际导入次数，不宣称零导入。
