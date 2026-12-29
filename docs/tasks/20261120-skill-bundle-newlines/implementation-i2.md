# I2：V1-NL-001 已修复并完成定向自检

2026-11-20，Asia/Shanghai。沿用完整模式、原实施聊天和NL01—NL05；本轮只处理V1-NL-001（P2），待主聊天派V2独立复验。I1实施、V1未通过结论及原始复现完整保留，未重写为初次通过。

## 原因与最小修复

I1使用PowerShell `-ceq`比较CRLF归一后的文本，只约束了大小写，仍采用文化比较，因而可能忽略BOM及soft hyphen等字符。严格UTF8解码保留这些码位并不足以保证后续比较逐码位进行。V1在两种运行时均成功复现删除BOM/插入soft hyphen并同步fixture manifest原始hash后错误通过。

`scripts/build-ai-skill-bundle.ps1`本轮仅替换一行：使用`[string]::Equals(..., [StringComparison]::Ordinal)`比较仅将CRLF替换为LF后的两份文本。没有改变原始manifest SHA优先核对、明确文本类型、严格UTF8/无NUL、真实源commit、dirty-source、路径/链接或二进制检查，也没有修改生成规则。

`scripts/test-ai-skill-bundle.py`加入带BOM的真实已提交源fixture，以及BOM删除、BOM增加、soft hyphen插入和保留BOM的合法CRLF转换。每个负例同步更新fixture manifest原始hash，隔离旧文本语义层，要求以`Bundle source differs`失败；不靠前一道hash校验误打误撞拒绝。新增`--text-comparison-only`供本次定向运行，默认相关回归也包含这些新用例；摘要明确标记定向模式没有重测跨autocrlf检出。

本轮相对I2进场仅上述两文件变化；`.gitattributes`和当前维护说明未再改动，维护说明的“BOM也必须保持”“仅CRLF/LF”约定现在由Ordinal实现。I2前后的精确diff与四文件指纹保存在evidence/i2。

## 实际命令与结果

```powershell
python scripts/test-ai-skill-bundle.py --text-comparison-only --work-dir .utmp/ember-workflow/20261120-skill-bundle-newlines/evidence/i2/text-fixtures --shell pwsh --shell powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1 -Check
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1 -Check
```

定向CLI退出0，**12/12次进程断言通过**。PS7与Windows PS5.1各验证：生成成功、基线Check成功；BOM删除/增加、soft hyphen插入三例在manifest原始hash同步后仍退出1；纯CRLF变化且BOM保持的例子退出0。两运行时生成原始字节相同。真实工程两个Check均直接退出0，输出`Verified 12 bundled framework skills, 34 files.`。`git diff --check`退出0。

fixture目录已存在并留证，重跑应使用新目录名或省略--work-dir。真实目录只运行只读Check；生成和负例篡改仅在新小型fixture内。Git/MSYS子进程使用与I1/V1相同的已获准隔离回归执行方式，不操作真实index/配置或访问网络。

## 问题与AC定向结论

| 项目 | I2自检结果 |
| --- | --- |
| V1-NL-001 | 实现已修复；两运行时BOM/soft hyphen负例均拒绝，合法CRLF保留通过，待V2独立确认关闭 |
| NL01 | 真实PS7/PS5.1 Check均0；前后源/bundle/manifest/保护文件/HEAD/tag/index原始hash/Git配置完全相同 |
| NL03 / NL04 | 本次受影响的旧文本Ordinal语义与BOM/Unicode边界定向通过；其它二进制/dirty-source/commit/路径约束未改，沿用V1已通过的相关证据，不冒充本轮重跑 |
| NL02 | 生成代码未改；本轮仅验证LF fixture与两runtime生成一致，跨autocrlf检出继续由I1/V1对应证据承接，本轮未全量重跑 |
| NL05 | 原保护及四文件边界保持，维护说明不用改写契约；历史失败原样保留，待独立复验 |

实际平台仍是Windows上的PowerShell7/Windows PowerShell5.1；没有实际执行Linux/macOS、Unity或其它产品测试。

## 证据、保护与回交

证据根：evidence/i2/（原路径 `../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/materials/evidence/i2/`）。重点：`text-regression-command.json`/output、`text-fixtures/results.json`与summary及12份进程日志、`real-check.json`、`protection-final.json`、`entry-fingerprints.json`、`implementation-fingerprints.json`及两份I2精确diff。before目录保留I2进场文本，V1原四失败仍可在evidence/v1核对。

13190份原tracked技能/bundle文件和四个用户保护文件SHA均与I1基线一致；真实HEAD仍e30a81c7800cbbd65a29917e65973ff1d38074ea，v0.27.0对象仍569ebe43c0d97ca388f15da53b48c2bf81a63713，index原字节与I2进场一致且暂存为空，Git配置前后不变。生产bundle/catalog/sourceCommit、旧包版本/标签及旧归档未改。原两字体缓存和QualitySettings用户修改仍保留，EditorSettings原字节保持。

本轮正常结束交回主聊天，待派V2定向复验。未commit/push/tag、未Unity/模板操作、未反向消息/创建聊天、未归档清理任务。
