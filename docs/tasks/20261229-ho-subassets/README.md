# 同一资产文件内多个寻物关卡的构建验证

框架仓库 2026-12-29，Unity 6000.5.4f1，起点 com.ember 0.37.2、hidden-object 0.4.2。中型任务。主对话协调，设计、构建实现、Player 探针、独立验收分工。见[独立验收](acceptance.md)。本地证据根目录为 .utmp/ember-workflow/20261229-ho-subassets/。

## 归属与边界

R1 公开 HiddenObjectLevel.Configure 直接保存 Catalog 引用，HiddenObjectChapter.Levels 序列化关卡数组，运行时 HiddenObjectPlan 按实际对象生成和校验。制作中心默认分开保存物品库、当前关卡和章节，未发现对程序生成资产的一文件一关约束。消费端 P7-BUILD 的 register.json 与框架 player/fixture.txt 都能复现同路径单取遗漏。旧构建回调逐路径只读一个关卡，存在关卡时不再独立读取其他库，其他任务的不可读图标缺少 Player 资源签名。

R2 HiddenObjectPropertyResourceGuard 在原场景和 Resources 依赖集合内展开每个路径，按实际物品库引用分组，按 Sprite 去重。HiddenObjectClickBuildGuard 沿用原全项目关卡池检查，覆盖同路径各关卡。HiddenObjectPropertyReferences 分别保护内存、独立磁盘副本和草稿，关卡按对象计预算。源文件存在多个库时，独立加载的磁盘副本缺少永久身份，保守拒绝删除。制作中心三文件保存及固定样例迁移未扩展。未改运行时、签名、序列化结构或物品库格式。另改 HiddenObjectAuthoringTests、新增 HiddenObjectBuildAssetTests 与 meta、更新 properties.md。

R3 见 test2.json、loaded2r.json、console2r.json。Windows 包证据在 player/882e4be519024fdf8b196fea83941dd3/。首次扫描因原平台模板开发场景失效而停止。测试夹具按目标模板声明临时注册实际三场景，再次正式扫描通过。构建报告 summary.txt 的选项文本含 Il2CPP，实际配置与运行日志为 Mono。实际切换使用运行时 Plan 和 Session，未通过 UI 操作，未测试消费项目存档。运行中修改图标名称触发预期拒绝，像素变化另由 EditMode 覆盖。编辑器与 Player 计划哈希不同，未断言跨环境一致性。实际资源导入次数未知。

R4 viewport timed out 由消费项目 LootPageRoute.cs:43–47 等待 Gameplay 与 Hud.ProjectionReady 12 秒后触发。LootRoundHud.cs:162–163 同时检查通道、两套裁剪投影、渲染帧和状态。隐窗 B 与前台 A 缺同种子对照，当前证据无法归因模板。未改视口逻辑。


## R5 版本维护与接入

框架修复及本地验证完成，消费端待验收。消费工程仅做只读核对。见[补丁与复验步骤](../../dev/release-0.37.3.md)。

- 探针退场后 MCP 曾断连。恢复后同一实例已卸载两个探针程序集，Editor 与 Tests MVID 和通过测试的版本一致。见 loadedresume1.json、resumeErrors.json。六条错误来自 MCP 连接失败，无脚本编译错误。原有修改 Assets/UniversalRenderPipelineGlobalSettings.asset 未覆盖，缺本轮构建前逐字节基线。
- template-maintenance-v1 通过。首次 Save 在次帧复核时已恢复原场景登记，未写入。按寻物场景声明临时登记至操作结束。项目中心 Save c24953449a744b88ac99ddc0cab8ca10 保存七项，Bump 72bb6014bef14620a8c206732f3a8e05 封存 hidden-object 0.4.3，两者均 completed，清理完成。场景登记恢复后两份设置与备份 SHA256 一致。
- 哈希 c03e87fb0912a751175dec99ec2cff0a。官方 Capture 复算 1649 项，路径、GUID、长度、内容和总哈希匹配，263 项原始字节差异均由 CRLF 规范化解释。见 officialSeal.json、lineendings.json。ui-game 0.3.13 父基线 1328421ec5399b2ac933ea58fc6f0d44，状态 Synced，编辑副本未过期，无下级模板。template_skills 预览 no_change。
- 只读提取消费端部署记录 0.4.2 / 73c4fc4d4c9d91d19eb3e8f1b76a1b69，与旧封存一致。项目中心 GetTemplateUpgradeLevel 返回 Patch。未在消费工程执行更新或冲突预览。封存时框架为 0.37.2，模板 frameworkVersion 沿用 0.37.1。随后准备包 0.37.3，release 文件八份模板记录与当前元数据吻合。57 项直接依赖仅框架自身目标标签变动。

## 原工作环境恢复

项目中心正式 Load fb2f1ea7fdbf4217bc57d1865a666c5e、scene_restore 6f8ce83a9a8941fdb22217dfa63e10ba 均 completed。恢复 platformer-2d 0.14.13（09918b40b503fd5be15e88f0d4d5d206）及 FrameworkScene，无未保存场景。Unity MCP 确认编译与新域，MVID 7153d935-bfa2-4c4c-b23a-e7bb401e146d，Console 0 错误，原平台 ActionContractProbe.cs:12 有 UAC1001 警告。UPM 实际解析 0.37.3。

五个业务目录 2291 项与模板原始字节一致，Editor.meta、EditorBuildSettings 和 EmberBuildScenes 与备份一致。四个平台 Skill 文本一致，三项有换行差异。见 return-files.json、return/verification.json、return/skills.json、return/normalized.json。保留任务证据供消费端复验。
