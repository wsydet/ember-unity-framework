# V1 独立验收：技能包换行修复

2026-11-20，独立验收聊天 01a1f39c-e305-7490-93a6-2f8bafb4524c。

**结论：未通过，需主聊天安排原实施定向返工。** 当前真实 Check 已恢复直接成功，生成字节一致性、旧包原始 hash 校验、二进制拒绝及原保护基本有效；但旧文本兼容比较接受了 CRLF/LF 之外的 Unicode 字符变化，违反本轮完整性要求。生产文件未由 V1 修改；不提交、不发布、不做 Unity 操作。

## AC 结果

| AC | 结果 | 独立证据 |
| --- | --- | --- |
| NL01 | 通过 | pwsh 7.6.9 与 Windows PowerShell 5.1.26100.9818 均直接 `-Check` exit 0，输出 `Verified 12 bundled framework skills, 34 files.`；前后 29,074 个文件原字节及 HEAD/tag/index/config 相同。见 evidence/v1/real-check.json、before.json、after-real-check.json。 |
| NL02 | 通过 | 重跑 44 项 CLI 回归全部通过：真实 autocrlf=false/true 克隆、LF/CRLF 检出、两运行时生成及生成→提交→CRLF 检出；8 个产物（含 manifest）全字节一致。独立小仓库也确认两运行时生成原始 blob 字节、记录真实源 commit。 |
| NL03 | 未通过 | dirty/untracked source、已提交源变化而 bundle 陈旧、bundle 改动/额外/缺失、有效 UTF-8 `.bin`、无效 UTF-8 与显式 -text 的换行变化均正确拒绝；但文本的 BOM 删除及 soft hyphen 插入在同步 manifest 原始 hash 后被接受，见 V1-NL-001。 |
| NL04 | 未通过 | 真 commit/非 commit blob 拒绝、原路径/链接/dirty-source 保护与两运行时实际执行通过；UTF-8 解码严格，但最终文本比较不是 ordinal，因此“只允许 CRLF/LF 差异”边界不成立。 |
| NL05 | 部分通过 | 四项允许实施文件、保护文件及 13,190 个 I1 基线文件不变；旧发布归档在 V1 前后不变，HEAD/tag/index 不变；文档命令及主要行为准确，但“BOM 也必须保持”“仅 CRLF/LF 差异”当前与实现不符，待 V1-NL-001 修复后复核。 |

## V1-NL-001 · P2 · 旧文本兼容采用文化比较，放过非换行 Unicode 变化

位置：`scripts/build-ai-skill-bundle.ps1:112`，`Test-LegacyTextCheckout` 中的 `-ceq`。

现象：将正常生成的 fixture bundle 文本改成下列内容，并只更新 fixture manifest 对应文件的 SHA256，保留真实 sourceCommit。两运行时 `-Check` 都 exit 0，输出 `Verified 1 bundled framework skills, 6 files.`，预期应失败。

| 用例 | fixture 源路径 | 已提交源十六进制 | bundle 十六进制 |
| --- | --- | --- | --- |
| bom-removed | `.agents/skills/probe/bom.md` | `efbbbf6c696e650a6e6578740a` | `6c696e650d0a6e6578740d0a` |
| soft-hyphen-added | `.agents/skills/probe/SKILL.md` | `6865616465720a6e6578740a` | `68656164c2ad65720a6e6578740a` |

实际 fixture 在 `evidence/v1/independent-fixture-final2/`，对应 bundle 路径为 `Packages/com.ember/AISkills~/skills/probe/...`。完整 sourceCommit、修改前后 manifest、源及 bundle SHA256/hex，分别保存在 `evidence/v1/payload-{pwsh,powershell}-{bom-removed,soft-hyphen-added}.json`；实际进程输出在同名 `independent-*.log`。夹具测试每例结束后恢复生成产物，payload JSON 保留变化证据。

原因已定向验证：两个运行时中 `header -ceq head<U+00AD>er` 与 `header -ceq <U+FEFF>header` 均为 true，而 `[string]::Equals(..., [StringComparison]::Ordinal)` 均为 false。UTF-8 GetString 保留 BOM，并不意味着 `-ceq` 会比较该码位。当前原始 manifest hash 检查确实先执行；问题发生在随后用于对照提交源的文本兼容层，因此未更新 manifest 的篡改仍会失败。

建议原实施仅在 CRLF→LF 处理后使用明确的 ordinal 字符串比较，加入 BOM 删除/增加及 Unicode 可忽略字符变化的定向拒绝回归；保持旧 CRLF 文本成功、原始 hash 优先、严格 UTF-8/二进制限制。V1 未修改生产代码。

## 执行与保护

- `python scripts/test-ai-skill-bundle.py --work-dir .utmp/ember-workflow/20261120-skill-bundle-newlines/evidence/v1/regression-retry --shell pwsh --shell powershell`：44/44，通过，见 regression-retry/summary.json 与 results.json。
- `python .utmp/ember-workflow/20261120-skill-bundle-newlines/evidence/v1/independent.py`：独立单技能仓库，22 个进程检查，18 个符合预期；上述两个用例在两个运行时产生 4 个预期拒绝却成功的结果。见 independent-summary.json、independent-results.json。
- 首次回归在沙箱因 Git/MSYS 命名对象权限失败，放行仅写新隔离夹具的同一回归后正常执行。此环境失败不计产品失败。独立夹具第一次使用 Windows 保留名 `nul.md`，已改用 `invalidbytes.md` 重建；尝试在同一 index 切换 autocrlf 的额外探针因 dirty 状态未形成有效断言，保留中间夹具且不用于 AC 判定；NL02 以成功的真实克隆回归为准。
- `git diff --check` 对三个受跟踪实施文件无 whitespace 错误；仅有既有 Git 换行提示。
- 保护结果见 evidence/v1/protection-summary.json：HEAD `e30a81c7800cbbd65a29917e65973ff1d38074ea`，v0.27.0 tag object `569ebe43c0d97ca388f15da53b48c2bf81a63713`，index 原始字节相同且暂存为空；四保护文件、13,190 个 I1 源/bundle/模板基线文件及四实施文件 SHA256 与 I1 相同。V1 全程只读生产范围，新增内容仅为当前任务验收记录与隔离夹具。

请主聊天接收本轮正常结束结果，安排原实施修复 V1-NL-001 后再派定向复核；当前不满足归档通过条件。
