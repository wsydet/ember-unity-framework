---
name: ember-template-version
description: 为 Ember 框架源码项目检查并更新指定或有改动的模板版本，通过正式项目中心 API 保存、封存和同步父级。用于更新框架项目模板、模板升版或封存模板；消费项目升级使用项目中心部署流程。
---

# Ember 模板版本维护

唯一维护源在框架仓库 `.agents/skills/ember-template-version`；公共 catalog/bundle 提供发现入口。首版只维护框架源码项目，不升级消费项目或发布框架。

先读取项目规则与实际安装包 `Documentation~/maintenance/project-operations.md`，再按 [维护步骤与恢复](references/template-maintenance.md)执行。通过 Unity MCP `execute_code` 调用 `Ember.Core.Editor.EmberProjectOperationService` 的 public JSON 方法；不注入临时 Editor 工具、不复制快照或手改版本/hash。

执行前检查实际解析 Ember **至少 0.28.1**，并用 `EmberAISkillCapabilities.Check("template-maintenance-v1")` 核真实 API；版本足够但能力缺失仍停止。`GetCapabilities()` 必须返回 protocolVersion=1、sourceProject=true、当前 projectRoot 与实际 embedded 包路径；消费项目、PackageCache 或无正式编辑身份不能执行维护端 Save/Bump。

用户要求更新/封存即在其目标与版本级别内连续完成已授权 Save、Bump、必要父同步，不为每个正常子步骤重复确认。只要求检查时只预览；未明确版本级别时按任务已有授权使用 patch 候选，major/minor 必须明确。现有草稿、dirty 场景/Prefab/资产先列明并保护，不能全局 SaveAssets 或丢弃；真实冲突、未知所有权或保护范围外改动带回用户决定。

当前 Assets 只属于一个正式 editing 模板。指定其他模板只处理已保存但未封存的内容或父同步，不能把同一 Assets 保存到多个模板。默认 seal_changed：contentHash 与 versionedContentHash 相同时返回 no_change；父同步已带 Bump 的模板不再额外 Bump。显式空内容升版须绑定一次目标版本和独立 operationId。

每个子动作先 Preview，再用唯一 operationId 和 token Apply；父级成功后重新预览子级。空返回、断连、重载先 GetOperation 原 ID，不重放 Bump/父同步。Load先按绑定SceneSetup停车，文件提交与必要主动编译完成后，再以新ID执行具名scene_restore；Query不开关场景。committed 与场景/导入/编译/清理分别核对，未知结果保留资料；不自动接管 Recovery。

按实际改动执行 Unity 验证：C#/asmdef修改、实际Load、代码生成或源码恢复须主动MCP编译并核本轮事件/域重载/MVID/Console；资源改动按公共规范刷新并验证。仅模板metadata封存、父快照存储变化、只读检查或no_change不机械触发编译。报告逐模板版本/hash、场景与操作结果、备份及未决项。该技能不自动提交、构建 bundle、tag 或推送。
