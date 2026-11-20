# V2 定向独立复验：技能包换行修复

2026-11-20，Asia/Shanghai。独立验收聊天 01a1f39c-e305-7490-93a6-2f8bafb4524c。

**结论：通过。V1-NL-001（P2）已关闭，NL01—NL05 均满足。** V1 未通过报告与原四个失败结果继续保留；本报告依据 I2 最小修复、V2 原 payload 重放和仍适用的 V1 证据更新结论，不将历史失败改写为首次通过。主聊天可承接归档收束；本轮没有提交、推送或发布授权，也未执行这些动作。

## V1-NL-001 关闭依据

独立比对实际生产构建器与 I2 进场快照，确认仅一行行为变化：CRLF→LF 后从 `-ceq` 改为 `[string]::Equals(..., [StringComparison]::Ordinal)`。生成流程、Git blob 读取、源基线、原始 manifest SHA256 优先验证、文本类型/严格 UTF-8/无 NUL 限制及其它保护未改。

V2 将 V1 的单技能 fixture 复制到新目录 `evidence/v2/v1-fixture-replayed/`，仅将其中构建器替换为当前实现。没有重建或伪造原源 commit。读取 V1 保存的四份 payload，逐一断言：

- sourceCommit 与原 fixture 相同，仍为 `1ad64bf74bb0e1504f2a46eb13d43d34ec19b78f`；Git blob 原字节与原 payload 的 sourceHex 相同。
- bundle 使用原 payload 的 bundleHex，manifest 解析后与 V1 的 manifestAfter 完全相同，包含同步后的正确原始 hash。
- 原两个运行时的 BOM 删除、soft hyphen 插入共四例全部退出 **1**，诊断为 `Bundle source differs`。V1 当时相同 payload 全部错误退出 0。

相关边界同时定向通过。每个运行时共 8 次 Check，两个运行时合计 **16/16**：

| 用例 | 每个运行时实际结果 | 判定 |
| --- | --- | --- |
| 原始生成产物基线 | exit 0 | 通过 |
| 删除 BOM，同步 manifest hash | exit 1，源差异 | 正确拒绝，关闭原失败 |
| 插入 soft hyphen，同步 manifest hash | exit 1，源差异 | 正确拒绝，关闭原失败 |
| 增加 BOM，同步 manifest hash | exit 1，源差异 | 正确拒绝 |
| CRLF/LF 差异，BOM 保持 | exit 0 | 合法兼容保持 |
| CRLF/LF 差异，无 BOM 文本 | exit 0 | 合法兼容保持 |
| 改成 CRLF，但不更新原始 hash | exit 1，`Bundle content changed` | 原始 SHA256 校验仍优先 |
| LF 改裸 CR，同步 manifest hash | exit 1，源差异 | 只允许 CRLF/LF 差异 |

上述每次 Check 前后，fixture 技能源与 bundle（含 manifest）原始字节均相同。见 `evidence/v2/replay.py`、`results.json`、`summary.json` 及 16 份运行日志。V2 独立复验未运行生产测试脚本的完整或定向套件，未重复无关回归；I2 的 12 项自检用于实现审阅参考，关闭依据是本轮独立 16 项实测。

## AC 更新

| AC | V2 结论 | 当前有效证据 |
| --- | --- | --- |
| NL01 | 通过 | 真实 PowerShell 7.6.9、Windows PowerShell 5.1.26100.9818 分别直接 `-Check` exit 0，输出 `Verified 12 bundled framework skills, 34 files.`；前后 29,074 个文件原始 hash、HEAD/tag/raw index/config 完全相同。见 evidence/v2/real-check.json、before.json、after-real-check.json。 |
| NL02 | 通过，沿用 V1 | V1 的实际 autocrlf=false/true 克隆、LF/CRLF 检出、生成→提交→CRLF 检出和跨运行时产物全字节一致证据仍适用。V2 确认生成代码完全未改，attributes 与文档原始 hash 未变；没有声称本轮重跑该部分。见 evidence/v1/regression-retry/summary.json、results.json 和本轮 protection-and-continuity.json。 |
| NL03 | 通过 | V1 已通过的 dirty/untracked/已提交源变化、陈旧 bundle、产物改动/缺失/额外、有效 UTF-8 `.bin` 与无效 UTF-8/显式 -text 拒绝等证据继续有效；本轮原四个文本完整性失败全部正确拒绝，BOM 增加及裸 CR 也拒绝。 |
| NL04 | 通过 | 真实 commit、非 commit blob 拒绝、路径/链接/dirty-source 保护沿用 V1，相关实现未改；明确 Ordinal 比较与本轮两运行时实测关闭 UTF-8 文本边界缺口。生成仍只依赖 Git、PowerShell/.NET；测试额外使用 Python。 |
| NL05 | 通过 | 维护说明中“仅 CRLF/LF 差异、BOM 也必须保持”现在与实测行为一致。原保护与旧发布证据未变，V1 失败历史保留；受跟踪构建器 `git diff --check` 无错误，仅有 Git 既有换行提示。 |

## 证据衔接与保护

本轮重新计算真实 Check 前后 hash，并与 V1 最终快照对比：29,074 项中仅构建器与测试脚本这两项存在 I2 授权变化，其余 **29,072 项完全相同**，包括旧发布归档；四项当前实施文件全部匹配 I2 交付指纹。独立核对 13,190 个 I1 原始源/bundle/模板基线文件及四个用户保护文件，原字节保持。详见 `evidence/v2/protection-and-continuity.json`，并保留本轮核验脚本。

HEAD 仍为 `e30a81c7800cbbd65a29917e65973ff1d38074ea`，v0.27.0 tag object 仍为 `569ebe43c0d97ca388f15da53b48c2bf81a63713`；raw index 相同、暂存为空，Git 配置相同。V2 没有修改真实技能源、bundle、manifest、sourceCommit、生产脚本或保护文件；仅新增当前任务 V2 记录与隔离 fixture，并更新 handoff 当前状态。没有 Unity、模板、commit/tag/push、新聊天或反向消息操作。

本轮仅在 Windows 的两种 PowerShell 上实际执行；Linux/macOS 未实测。没有全量重跑、没有未关闭验收问题。交回主聊天正常收束归档。
