# Windows 消费项目完整模板重新部署：目录句柄修复

任务 `20261123-windows-consumer-template-redeploy`，2026-11-23（Asia/Shanghai）。归属：框架部署事务。执行模式：主对话调度方案 D1、实施 I1/I2、独立验收 A1/A2。

**当前状态：框架修复、Unity 编译及本地独立定向验收完成，待发布后消费端验收。** 0.28.2已完成P1静态准备、R1独立静态审查及P2本轮编译/实时正式模板核验，P1-MCP-001关闭。远端发布身份以origin/main和annotated v0.28.2 peeled一致为准；消费项目尚未获取本修复。任务和全部恢复资料继续保留，不清理。

## 根因与策略

Windows 上深层目录句柄可阻止祖先目录 rename，即使共享模式包含 Delete。旧消费完整部署将整个旧 Assets/Game 移到备份位置，在 BeforeBackup 因 Win32 5 失败；已有共同目录策略只向 editing Load 开放。

新增具名消费完整替换入口 `CommitConsumerTemplateReplacement`，保持消费身份和技能生命周期，复用原 planner。Windows 保留同拼写共同目录及原字节相同文件，实际变化文件与最大增删/类型变化子树继续 rename 备份/落位。其他平台显式使用 ReplaceRoots 物理策略，同时保留本次事务的 stage/Recovery 归属和结果。默认 committer、补缺、独立技能与 editing Load guard 未改为全局共同目录策略。

完整部署仍清除本地额外内容，五根必须等于正式部署投影；资源/.meta、顶层 sidecar GUID、源封存及外部 GUID 冲突检查保持。业务、部署记录、原稿基线、技能源/发现副本及 owner/state 处于同一事务。Recovery 不完整或清理失败时保留整个 owned stage，记录实际移动对、阶段、系统错误与回滚事实。API/面板区分提交失败、恢复待办、已提交后处理失败及清理待办，GUI 确认及场景行为保留。

关键实现位于 `Packages/com.ember/Core/Editor/EmberProjectSetup.AISkills.cs`、`EmberProjectSetup.LoadCommit.cs`、`EmberTemplateCommitPlanner.cs`、`EmberTemplateTransaction.cs`、`EmberProjectSetup.cs`、`EmberProjectSetupPanel.cs`。测试为新增 `EmberTemplateReplacementCommitEditTests.cs` 及受影响的 Deployment/Directory 夹具。正式契约已同步到仓库架构与模板升级文档。

## 验证结论

详见 [本地验收记录](validation.md) 和 [消费端交接](consumer-acceptance.md)。本地证据基于 Unity 6000.5.4f1 / WindowsEditor / embedded com.ember，源码 HEAD 为 `9190d299d24c5087bbe33ee9235fd62c12494d03` 加本任务未提交修改，该轮证据包字段为 0.28.1；P1经正式脚本推进源码package字段至0.28.2，11实现文件hash不变，新增测试仅按P1授权清225行尾12空格；历史实现清单保持A2基线，新候选差异见release-preparation.md。历史A2实现12文件聚合 SHA-256：`453bef25d0041fd69d9c90bd71b4a2ef955ca94972b9c5a913feccf0fd557954`，算法及单文件基线见 `implementation-files.json` 与本地原始 A2 证据。

12 个原有草稿文件长度/SHA-256 前后相同，未跟踪 Python 缓存保留。Windward 已部署 platformer-2d 0.14.1 并恢复业务的现状未触碰；未修改其 Assets 或 PackageCache，未升级任何消费依赖。I2/A2没有框架或模板升版；P1仅推进框架patch至0.28.2，保留全部模板版本/兼容声明与父快照，无保存/Bump、发布/tag、Git提交或推送。

## 保留的边界

- 仅大小写变化仍可走整根替换；待删除/改名子树或变化文件的真实锁仍可能导致失败。失败必须原样回滚或留下准确 Recovery，不能忽略差异报成功。
- 无 Linux/macOS Unity 实机结果；已验证策略选择及 Windows 上 ReplaceRoots 成功/回滚分支。
- 后处理为正式 helper 的故障注入，真实 GUI 完整点击、场景交互和消费包解析入口尚待端到端验收。
- 不承诺跨文件 OS 瞬间原子切换、崩溃自动恢复或任意外部修改自动合并。Recovery 清单以物理节点为单位，完整逻辑树另有 raw 验证。

当前可恢复任务资料在仓库 ignored `.utmp/ember-workflow/20261123-windows-consumer-template-redeploy/`，包括需求、设计、历史实施/验收、原始 MCP/Runner 结果、草稿/源码基线及夹具索引。Library 下本任务夹具、候选、owner 和 Recovery 原地保留。消费验收满足后再承接必要证据并按规则清理，当前不创建“已完成”归档。

## 框架补丁发布准备 P1

用户2026-11-23授权框架patch发布并保留当前工程草稿、不升模板版本。P1候选与影响/证据复用、实时MCP缺口见 [release-preparation.md](release-preparation.md)；[0.28.2说明](../../dev/release-0.28.2.md)及声明尚为候选，最终提交/tag/远端核对由主对话完成。消费端验收仍待，不归档清理。

## P2实时发布门禁关闭

正确框架MCP已恢复；实际embedded0.28.2、请求后的新compile/domain事件、已加载Core/测试MVID、Console及七正式模板/六父快照/editing只读核验通过。原60秒请求超时及短暂断连保留，无重发编译。详情见[validation.md](validation.md)和[发布准备P2补充](release-preparation.md)。代码与资源候选保持R1相同，仅更新验证/状态文字，由主对话安排独立增量复核及最终发布。消费验收仍待，不清Recovery。
