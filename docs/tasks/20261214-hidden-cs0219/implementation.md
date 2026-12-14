# 20261214-hidden-cs0219 实施 r1，需求 r2

2026-12-14，/root/template_implementation。框架 Unity 6000.5.4f1 实例 ember-unity-framework@dfae45d36eab59e6，embedded 0.33.0，protocol 1，Check 返回空。未提交、未发布。

## AC1 修改

项目中心 Load hidden-object 0.1.9 后只在 Assets/Game/Module/HiddenObject/Runtime/HiddenObjectPlan.cs 第169行删除 int canonicalOrdinal=0;，原 foreach、序列化、yield 及诊断设置保留，git diff --check 通过。修改前后 SHA-256 见 evidence/test-source.json，载入旧源码与修复后源码做对照均受 SHA-256 保护。模板落盘后哈希与实测修复源码相同。

## AC3 编译和测试，已验证警告消失，正式用例另有资源问题

Load 后的增量编译没有回显旧警告。将本次唯一变更临时复原，原版 SHA-256 91D2D3DAE629D2508004CE43E8E44919B75E8BF0771FF123BD42098A7599F75A，主动重新编译复现 HiddenObjectPlan.cs(169,17) CS0219，运行时 MVID e9718047-ea12-4a40-b4b4-c7ad93ba52b7。重新应用删除后 SHA-256 245748059A94C80B819F60F7D9025D08A98E28C5993295AF1E8AA10D654019C7，运行时 MVID 350077f9-4c48-46b0-86b1-9dc6edc12dca，Console 0 错误警告。见 prior-warning.json、hidden-plan-edit.json、original-compile.json、repaired-compile.json。

精确运行 EditMode Game.HiddenObject.Tests.HiddenObjectPropertyTests.MetadataChangesIdentityWithoutConsumingInventoryOrOrientationStreams 与 PlanFreezesRuleNamesAssignmentsAndTraceWithoutFirstMatchingAnswerIcon。修复版 nunit.json 与原版 original-nunit.json 各 0/2 通过，同样在 CaptureItems 第309行校验 amber-charm 时抛 GeometrySignatureChanged，在进入目标 foreach 前失败。未关闭校验或改资源。额外 MCP 探针严格限于每例 Setup 创建的 HideAndDontSave 克隆，在各自克隆上用原 HiddenObjectOutlineBaker.Bake 对 32 项签名差异执行内存重烘焙，重新调用两例原测试正文，再 Cleanup。两条原断言组均实际通过，见 cloned-catalog.json 中完整代码、实际签名与结果。该探针不替代正式 NUnit。正式 Catalog.asset 与快照 SHA-256 均为 ECD2FDE2B8492802CF6B0DBE647234033C8EE9769425B9F1E02441B3D1C86774，资源变更不在此次范围。未全量回归。

## AC2 版本和恢复

evidence/results.json、各 operationId.json 记录 6 次事务，全 completed。Save 预览仅含目标文件。保存后版本仍为 0.1.9、旧封存 ac9f64be84e613ddc779e0d06e147812；按用户追加授权正式 patch Bump 0.1.10，实时和封存哈希均 6225a3762efa4281d5e98ea224bb8b79，父级 ui-game 0.3.11。template-before.json、template-save.json、template-after.json 记录三态。恢复 VN 后 Load 只读预览 0.1.10 为 preview，无 blockers，见 loadable.json。

两次 Load 均主动 scripts 编译，服务确认事件和新域、场景独立恢复。切回 VN 首次请求 Transport closed 未送达，首次按 30 秒重连后按原 ID 核实，主动编译成功。全部源码批次和恢复均普通 Refresh + RequestScriptCompilation，核查 idle、MVID 和 Console。见 *-load.json 和 vn-restored.json。无显式字体重导入，实际引擎导入次数未知。

独立备份 .utmp/ember-task-archives/20261214-hidden-cs0219/ 下 vn/、index.json、VisualNovelSaves/、saves.json、setup.json、status.txt、restored.json。正式切回 VN 0.23.11，核对待覆盖文件与模板投影一致后恢复 40 项原草稿。含五根及 meta、Editor、.agents、配置和构建场景共 15676 项对照差异 0，只忽略中心管理 loadedAt 和 installedAtUtc 时间，未回写时间戳。存档 39 份按路径和 SHA-256 全匹配。唯一 FrameworkScene 活动且已加载，场景和日志配置均 clean，VN 身份版本及哈希恢复，未 Save/Bump VN。证据 setup-final.json、restore-check.txt。Unity 瞬态 Selection/Undo 不在恢复能力范围。git 状态相比切换前仅新增目标脚本差异，既有模板 metadata 与封存记录由中心更新。
