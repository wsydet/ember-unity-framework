# 20261214-hidden-test-init 独立验收 r1

2026-12-14，需求 r2，实施 r1，main b36f3fe8。独立核对当前源码、备份、项目中心及 Unity MCP 原始结果。三项通过，无阻断。验收阶段未再切换模板或改动产品。

- AC1 通过。实际 HiddenObjectEffectPlayerTests.cs 与 evidence/test-source.json 的 SHA-256 相同。git diff -a 显示移除静态 ROOT，在写报告前读取工作目录，空白时取系统临时目录。原有断言和报告内容保持。evidence/nunit.json 作业 60194d7900c2432b99c0f167fc6a0891 是 EditMode 实跑，三个叶节点均 Passed，0 跳过。ConsumerInvalidOutput 与 ConsumerResetFault 输出四条预期故障降级警告，DefaultCertificate 的报告副本含 474615 个样本及 864 次捕获。
- AC2 通过。evidence/results.json 六次操作与清理均完成。普通 Save 后 0.1.8 的实时哈希发生变化，Bump 后实际 hidden-object 0.1.9 的实时与封存哈希同为 ac9f64be84e613ddc779e0d06e147812，父 ui-game 0.3.11。loadable.json 预览无阻断，未再次实际加载。按本次归档 index.json 独立比对 15676 项且检查额外路径，只有编辑身份 loadedAt 与技能 installedAtUtc 变化。按 saves.json 复核 39 份本机存档数量及 SHA-256 一致。setup-final.json 与当前编辑记录对应 visual-novel 0.23.11，唯一活动 FrameworkScene，场景和配置 clean。不涵盖瞬态 Selection 或 Undo。
- AC3 通过。两个 *-load.json、hidden-test-edit.json 及 vn-restored.json 均有成功的编译请求、变更的已加载程序集 MVID，编译和更新均结束，四次编译后 Console 查询均为零条。范围限本次三个相关测试，未全量回归。
