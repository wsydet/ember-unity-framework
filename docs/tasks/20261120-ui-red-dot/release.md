# 0.28.0统一发布补记

2026-11-22。当前统一版本与发布边界见[本任务当前记录](README.md)及[0.28.0发布说明](../../dev/release-0.28.0.md)。原暂停/未提交/待另行授权状态仅属下列历史；原实现/验收结论及失败证据保持，不改写远端回执。

## 原记录（历史）

# 发布阶段 R0：发布暂停，待后续任务统一发版

2026-11-20，Asia/Shanghai。发布对话 `01a1f86e-76c3-7893-af32-a486c9754889` / local。

主对话转达用户最新明确安排：“发版可以暂停，先提交，我还有一个任务没有做完，到时候做完一起发版”。本轮停止制作发布候选，按主对话要求仅整理状态和精确拟提交范围；主对话先归档有效记录、核对清单，再派发选择性提交。本轮没有执行 commit。

## 实际状态

- 分支 `codex/release-0.26.0`，HEAD `e30a81c7800cbbd65a29917e65973ff1d38074ea`，无 upstream；index 开始及结束均为空。
- 包版本仍为 `0.27.0`。0.28.0 仅曾作为下一 minor 的建议，未运行版本脚本（包括 -Check），未修改最低版本/当前指针/CHANGELOG/发行声明。
- base 仍为 `0.12.0`，实时及封存 hash `cad30f499213dc7c946e32ae45dfffc7`，编辑记录指向同一基线；六子仍指向 base 0.12.0。没有执行 SaveTemplate、Bump、DeclareFrameworkVersion、父同步或模板切换。
- 没有生成正式 bundle，没有技能源提交、最终提交、tag 或 push；bundle sourceCommit 沿用已有产物，本轮未产生新值。
- 本轮仅做只读核对及 `.utmp/.../evidence/release/` 内备份、清单、脚本和本文。保护事务尚未开始，没有移走 fixture、替换字体、锁定域重载或启动 AssetDatabase 编辑事务，因此没有待执行的 finally 恢复。
- 已备份发布阶段进入时278个修改/未跟踪文件，逐文件复核全部原字节保持；14,658个模板及父快照文件前后 SHA256 完全相同。没有产品、脚本、资源或程序集改动，因此本轮无需新增编译请求，不重跑既有行为测试。

## 已完成的只读核对

- 已完整阅读发布技能及其引用规则、D1第9节、handoff和I2/A2结果；承接既有完整模式及独立验收安排，不创建阶段或子代理。
- Unity MCP确认唯一实例 `ember-unity-framework@b23e9b768e85ed30`，项目根正确，Unity6000.5.4f1，embedded0.27.0；FrameworkScene唯一加载且无脏，非Play/编译/更新，正式模板谱系查询无问题。查询不作为本轮编译证据。
- `git ls-remote origin`：main及v0.27.0 peeled均为上述HEAD；v0.28.0不存在。该只读快照不替代未来实际发版前重新查询。
- `git diff --check` 对相关已跟踪拟提交文件通过（仅Git换行提示）。行为证据继续引用既有I2/A2：103Editor+4Play及额外探针均按原验收范围有效；不把本轮只读核对当成新行为验收。

## 精确拟提交及排除

发布阶段原候选为142文件，未暂存、未提交；完整路径及当前原始SHA256见 commit-candidates.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/commit-candidates.json`），纯路径见 commit-candidates.txt（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/commit-candidates.txt`）。主对话收取后明确：fixture应排除在正式模板保存范围之外，但属于本次已验收、需可复现的测试与示例，应纳入Git提交。因此本轮提交追加130个fixture文件及红点正式记录；最终准确清单见 `docs/tasks/20261120-ui-red-dot/commit-files.json`。不把6个原有草稿混入提交。

| 分组 | 文件数 | 范围 |
|---|---:|---|
| FeatureGate包及meta | 59 | Runtime、Integration、Table、UI、Editor及相关包内测试 |
| RedDot包及meta | 40 | Runtime、Integration、UI、可选FeatureGate组合及相关包内测试 |
| base开发副本兼容层 | 7 | 三个原C#修改、局部asmdef和说明及其meta；旧RedDotConfig及原GUID无改动 |
| 公共技能源 | 2 | catalog.json、ember-ui-feature-bind/SKILL.md |
| 技能安装器 | 5 | 能力检查器及meta、安装器、相关测试及meta |
| bundle换行修复 | 3 | .gitattributes、正式构建器及CLI回归脚本 |
| 公共说明 | 7 | 两项手册、UI导航、两项技能维护说明、包README、API速查 |
| 上两任务正式记录 | 19 | ui-feature-gate 10、skill-bundle-newlines 9 |

排除 **136文件**，原字节保留，见 commit-exclusions.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/commit-exclusions.json`）：

- 130个隔离验收 fixture 文件及meta：FeatureGateSkillFixture四套根（Module、UI、UI资源、TableSources），RedDotFixture三套根（Module、UI、UI资源）。这是发布阶段最初对“不夹带fixture”的提交范围理解；主对话已纠正为只排除模板保存，最终Git提交纳入这些已验收测试与示例，保持测试Phase/UNITY_INCLUDE_TESTS隔离。
- 6个原有字体/自动日志配置/项目设置/解决方案草稿：DefaultLightSans.asset、钉钉SDF.asset、EmberDebugConfig.asset、QualitySettings.asset、EditorBuildSettings.asset、ember-unity-framework.slnx。

全部受管Assets与已存base的原始比较为1049对915文件、139项差异；其中7项是上述兼容层白名单，130项fixture与2项字体/自动日志配置均应在未来正式模板保存窗口中保护排除。本轮没有执行该窗口。详见 managed-assets-diff.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/managed-assets-diff.json`） 和 save-plan.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/save-plan.json`）。未来其他任务可能改变此计划，不能未经重比直接执行旧清单。

## 证据与后续

- paused-state.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/paused-state.json`）：HEAD、版本、index、278保护文件和14,658模板文件原字节复核结果。
- pre-files.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/pre-files.json`）及pre-files/：进入发布阶段时原字节SHA和备份。
- template-files-before.json（原路径 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/evidence/release/template-files-before.json`）：模板全文件原始SHA，不用于替代正式API封存hash。
- 技能catalog仍为维护阶段最低版本0.27.0，技能维护页仍标注“工作区0.27.0，待发布”。按用户暂停发版新安排，本轮不把它改成尚不存在的0.28正式能力。未来统一发版时必须同步最终最低版本、手册与发布指针，并保留ui-feature-bind-v1真实API检查；不能让消费端误认旧v0.27.0已具备本次能力。
- 当前下一步仅为主对话归档本任务有效记录、核对并回派选择性提交。AC08正式模板封存/六子同步、AC10正式bundle/版本/tag/推送继续暂停，待用户后续任务完成后统一发版；不登记为通过，也不预写远端成功。
- dispatch.json及主对话负责的handoff状态未改写，正常结束供主对话收取。


> 正式记录。非链接形式的 `evidence/` 路径相对于本任务永久原始资料 `../../../.utmp/ember-task-archives/20261120-ui-red-dot/raw/`。R3仅调整先提交、暂停发版；R2/D1产品需求与A2结论保持。
