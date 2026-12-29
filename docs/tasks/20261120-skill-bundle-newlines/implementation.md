# I1：技能 bundle 换行修复已实现并完成相关自检

2026-11-20，Asia/Shanghai。沿用完整模式及原实施聊天；本轮仅修CLI工具、直接回归、精确attributes及维护正文，待主聊天派V1独立复核。未commit/push/tag，未改包版本、生产bundle、公共catalog技能源或旧0.27.0归档。

## 实际方案

生成器使用`git cat-file --batch`读取真实HEAD的Git blob，以.NET二进制流收发协议，避免PS5.1/7原生命令文本解码及工作区CRLF影响。生成文件使用提交原始字节，二进制不作文本替换。manifest维持schema1及真实sourceCommit，以ordinal路径顺序和确定性JSON转义写UTF8无BOM/LF，避免两种PowerShell的JSON格式差异。精确`/Packages/com.ember/AISkills~/** -text -filter -working-tree-encoding`保护生成产物检出原字节。

检查仍拒绝`.agents/skills`未提交/未跟踪改动；新增Git命令退出码、sourceCommit实际commit类型及其文件与当前已提交源一致性核对，维持并加强路径/链接保护。sourceCommit可以是早于当前仅打包HEAD的真实源基线，不伪造或回写。

现有旧bundle实际为CRLF字节，manifest匹配这些原字节，而已提交源为LF。因此只采用blob指纹会让当前旧包继续失败。`-Check`先对每份现有产物验证manifest原始SHA256，再对旧文本自动核对提交源的CRLF/LF等价，不更改旧包。该兼容限定明确文本扩展或Git声明文本，显式`-text`优先拒绝，并要求严格UTF8、无NUL、BOM及其它字符不变；未知非文本类型（包括未声明text的有效UTF8 .bin）不能走兼容。无效UTF8及二进制都按提交原字节处理。

## 四项实际改动

- `scripts/build-ai-skill-bundle.ps1`：生成/检查共用已提交blob字节；自动旧文本兼容及原始hash保护；实际源提交验证；稳定manifest及PS5.1/7二进制I/O。
- `.gitattributes`：只追加AISkills~生成目录的原字节保护，不重检出/规范化其它源。
- `scripts/test-ai-skill-bundle.py`：标准库小型隔离CLI回归，新的.utmp fixture中本地init/commit/clone；LF/CRLF、两种PowerShell、Unicode/空格/撇号路径、二进制及拒绝路径，日志保留，不访问网络或修改真实index/配置。
- `Packages/com.ember/Documentation~/maintenance/ai-skills.md`：在维护与验证处说明当前构建/只读检查、旧文本兼容边界、二进制策略及回归命令。历史CHECK-N01记录不改写。

## NL01—NL05自检

| AC | I1自检结果及证据 |
| --- | --- |
| NL01 | 当前真实工程PS7.6.9与Windows PS5.1.26100.9818的`-Check`均退出0，直接输出Verified 12 bundled framework skills, 34 files。real-check-final.json含命令及前后源/bundle/manifest/保护文件、HEAD/tag/index/Git配置SHA一致证据，完全只读。 |
| NL02 | fixtures-final共44次命令断言全部通过。两种PowerShell各在core.autocrlf=false/true（实际LF/CRLF）生成、检查，完整8产物字节（含manifest）跨两设置/两runtime相同；生成后提交再CRLF检出原字节相同且检查成功。 |
| NL03 | 未提交真实源、未跟踪源、已提交源而bundle陈旧、产物改动/缺失/额外均失败。二进制含NUL/无效UTF8或恰为UTF8/CRLF均生成原字节；改产物换行且同步篡改fixture manifest hash仍失败。valid-utf8.bin用!text明确使text属性unspecified，证明未知.bin不靠显式-text才能拒绝。旧CRLF文本通过，原始hash篡改与真实文本改动即使更新hash仍失败。 |
| NL04 | PS7/Windows PS5.1都实际运行生成及检查。源提交为真实fixture commit，旧源基线在后来仅打包commit中仍有效；无效commit、catalog路径越界、源/产物junction拒绝。仅Git和.NET，新增测试用Python3.9+标准库。 |
| NL05 | 当前维护正文与实际命令一致；git diff --check退出0。13190份原tracked技能/bundle文件、四保护文件原字节相同，index空，HEAD/tag不变。未改旧发布事实、包/模板或Unity内容。 |

核心命令：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1 -Check
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1 -Check
python scripts/test-ai-skill-bundle.py --work-dir .utmp/ember-workflow/20261120-skill-bundle-newlines/evidence/i1/fixtures-final --shell pwsh --shell powershell
```

上述fixture目录已存在并留证；重跑须用新的目录名或省略--work-dir自动生成唯一目录。详情及真实退出码见evidence/i1/（原路径 `../../../.utmp/ember-task-archives/20261120-skill-bundle-newlines/materials/evidence/i1/`），重点为fixtures-final/summary.json、results.json、44个独立日志、fixtures-final-command.json、real-check-final.json、protection-final.json与implementation-fingerprints.json。

## 环境问题及验证边界

首次普通沙箱的本地Git clone被MSYS命名对象权限阻止，未涉及网络；后续按已授权fixture范围获得执行权限并正常运行。初期fixture配置先纠正text=auto在Windows默认native EOL导致false检出仍CRLF的问题，改用未强制text的正常文本真实验证core.autocrlf；另补齐最小框架package父目录。这些失败输出与fixture原件保留，未当作通过。PS5.1首次暴露StandardInputEncoding属性缺失及该进程Get-FileHash加载不可用，已改为显式UTF8请求流及.NET SHA256，不修改模块/Git/执行策略配置。最终fixtures-final为实际全部通过版本。

实际测试平台为Windows上的PS7和PS5.1；没有实际执行Linux/macOS。纯CLI/文档任务按派发不请求Unity编译、不切模板、不运行Unity全量测试。真实目录只运行只读Check，生成验证全部在fixture内；没有为过检查手改生产manifest、源提交或bundle。

## 保护与回交

HEAD仍e30a81c7800cbbd65a29917e65973ff1d38074ea；v0.27.0 annotated对象仍569ebe43c0d97ca388f15da53b48c2bf81a63713，旧发布/归档保持。原两字体缓存SHA14c9718d…和19c5e337…、QualitySettings90a6246b…、EditorSettingsb4c08fea…原字节均保持；前3项用户修改不暂存，index保持空。本任务四文件也仅保留未暂存/未跟踪改动，不提交。

本轮实现及自检完成，无已知阻塞，待主聊天读取本报告并派原验收聊天V1独立复核NL01—NL05。没有反向发送消息、创建聊天、归档或清理任务；V1与主聊天后续收束不是本轮自检结论。
