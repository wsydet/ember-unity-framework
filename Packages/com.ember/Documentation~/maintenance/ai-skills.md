# AI Skill 独立安装与更新

## 模板版本维护能力

公共catalog新增`ember-template-version`，最低框架0.28.1，并要求真实`template-maintenance-v1` API。它只在框架源码工程执行正式Save/Bump/父同步，消费项目和PackageCache拒绝维护端动作；安装技能不代表具有源码工程身份。版本足够但缺公开方法或协议v1仍拒绝。维护源仍为`.agents/skills/ember-template-version`；bundle须在技能源真实提交后生成，不把开发期源码或未构建的catalog当作已发布产物。

模板版本、模板Skill同步和通用Skill独立更新的自动化入口见[项目中心协议](project-operations.md)。通用更新仍逐具名技能使用原单技能事务和固定commit缓存，维护源/foreign owner/未知schema拒绝；正常具名owned修改可按既有授权先备份。客户端需重载会话。候选与发布证据按[提效规范](release-efficiency.md)处理。

## UI 功能开放接入（0.28.0）

公共 schema v1 catalog 新增第13项 `ember-ui-feature-bind`，最低框架0.28.0并要求复合能力 `ui-feature-bind-v1`。已发布0.27.0不包含这次接入能力，不能仅因开发工作区曾使用该版本号就允许安装。它为指定 EUI 完成条件配表、数据读取/变化适配、可选 Module 启用、展示与点击接线，并按稳定身份更新已有接入。正式用法见 [UI 功能开放](../manual/ui-feature-gate.md)。

安装器以反射核对查询/观察/激活、源与条件契约、可选 Module、Table 转换/校验及 EUI scope 的公开签名，并同时检查 EUI 再生成 API。独立列表、安装前、随包补缺和模板/项目技能共用该检查；旧包即使版本号相同也会因缺 API 被拒绝。安装技能本身不启用业务。

0.28.0的正式 AISkills~/ bundle 已从真实技能源提交 `01e8e1a70ba2402f2d3f24c5fce33e5d3f362bc8` 生成，含13技能/35文件；PS7与Windows PS5.1正式-Check均通过。实际框架能力/真实源码安装另经最终A2精确9项验证；消费项目需升级到包含该能力的正式tag并完成编译，再显式更新技能。发布身份见[0.28.0说明](../../../../docs/dev/release-0.28.0.md)，不把旧v0.27或未升级的安装副本当作具备能力。

## 开发工作流双模式（0.26.0）

`ember-dev-workflow`（原 `ember-solution-design`）作为[公共工作流](ai-workflow.md)入口，保留原职责并移除原独立方案评估用法。调用并说明需求后按工程量推荐完整模式（主对话调度隔离子智能体分阶段）或简化模式（当前对话完成），由用户选择；已有指定或接续任务沿用。完整模式的选项明确包含在当前会话派生阶段子智能体及向它们发送任务内工作/返工，选择后由主对话顺序派发、收取结果、处理返工和收束；简化模式在当前对话完成并记录自检，不要求三份阶段任务文本。验收地点独立于模式，消费项目问题可按安排省略框架侧独立验收，仍完成本地验证，保留“待消费端验收”及证据，收到结果后再收束。无子智能体能力时保留任务文本交接或等价的新对话承载，不伪称自动调度成功。

材料格式见[交接模板](ai-handoff-template.md)。0.26.0 工作流批次的公共技能为 12 项（当前工作区新增项见上文）；该技能 catalog 最低框架基线仍为 0.25.1，同时必须核对实际包中协议文件及其模式/调度约定，本批工作流从 0.26.0 分发，旧 tag 仍保留发布时的内容。完整模式的承载方式在 2026-12-12 改为当前会话内的隔离子智能体，0.26.0 的“创建阶段对话”描述仅作历史。旧包缺失时指出所缺内容，保留需求并说明恢复方式，不退回旧功能或宣称协议已安装。

修改维护源不会更新已安装技能或旧 tag。发布前需提交技能源并运行 bundle 构建与 `-Check`；新项目从包含本次更新的包首次安装，已有项目通过此页的独立更新入口显式更新原技能，重新加载 AI 会话后使用。公共规则入口随包自动同步，不依赖 Skill 是否更新，也不需要重新部署业务模板。

## 通用字体接入技能（0.17.1）

新增第 11 项公共技能 `ember-add-font`，适用于所有模板，最低框架版本为 0.17.0。导入字体后批量补齐皮肤配置及实际使用映射。包内 bundle 包含该技能；已有项目可在 UPM Manager 的 AI Skill 页选择 `v0.17.1` 检查并安装，重新加载会话后使用。安装技能不会立即修改项目字体，无需重新部署模板。

**模板技能分层（0.18.0）**：技能分为随框架附带的框架级 Skill、模板自有 Skill 和模板继承的 Skill。框架级继续使用本文独立更新器，首次安装还会从包内生成 bundle 自动补入；已有副本不随包升级静默覆盖。模板技能由项目中心按正式模板身份同步，继承技能随子模板快照封存。完整约定、兼容边界、备份与验证状态见 [框架与模板 AI Skill](template-ai-skills.md)。下文 0.13.0/0.13.1 描述的是已发布的原通用更新系统，不代表 0.18.0 的模板能力已存在于旧标签。

此功能从框架 **0.13.0** 开始提供。消费项目先通过 UPM Manager 升级并完成编译，再使用技能更新入口；当前固定标签 `v0.13.1` 提供 9 个技能。已有 0.13.0 更新器也可选择此标签检查技能，无需为纯技能更新强制升级框架。

## 使用入口

打开 `Ember/UPM Manager`，找到 **AI Skill · 独立安装与更新**：

1. 填写框架仓库的分支或标签，默认 `main`。需要可重复的团队基线时使用固定标签。
2. 点击 **检查 AI Skill 更新**。窗口显示下载进度，支持取消，120 秒超时；使用本机 Git 和已有仓库凭据。
3. 按技能查看“未安装”“有可更新内容”“内容与所选版本一致”“存在本地修改”或“已有项目副本”。
4. 点击安装或更新。本地修改和未管理副本需要明确选择 **备份并覆盖**。不兼容的技能会说明缺少的框架版本或 API，阻止安装。
5. 重新加载 AI 会话，使其重新发现项目技能。安装技能本身不会执行技能中的脚本或生成项目资源。

通用技能安装只修改当前项目的 `.agents/skills/<id>/` 和 `.agents/ember-ai-skills.json`，不修改个人技能目录、其他项目技能、`Assets`、UPM manifest/lock 或模板。模板部署/加载另由项目中心协调业务目录及模板技能的同一事务。


## 模板冲突恢复增强（0.15.1）

0.15.1 增加完整三方快照工具（Python 3 标准库）、流式校验、分页分类，以及分批恢复与中断续跑流程。最低框架版本仍为 0.14.5。已有项目需在 AI Skill 更新入口选择 v0.15.1 显式更新，包升级不会静默覆盖安装副本；无需为此次技能更新重新部署模板。工具只做快照、验证和分类，真实模板迁移仍需按技能核对、合并与验收。

## 模板冲突恢复技能（0.14.7）

0.14.7 新增第 10 项框架级技能 `ember-template-conflict-recovery`，最低框架版本为 **0.14.5**。它读取项目中心的模板增量冲突日志，比较旧模板、新模板与本地内容，保留业务改动并交回项目中心重新预览；完整部署后恢复需要可信的部署前备份。它不会直接修改旧基线、包内模板或部署版本。

消费项目选择技能来源标签 v0.14.7 后，可在 `Ember/UPM Manager → AI Skill · 独立安装与更新` 检查并安装 **Ember 模板冲突恢复**，重新加载会话后调用：

```text
$ember-template-conflict-recovery 合并这份模板增量冲突日志对应的本地文件，保留业务改动，并给出重新预览后的逐项选择建议。
```

固定旧标签不会包含新技能；仅在框架开发目录新增文件也不会自动安装到其他项目。随包首次安装还需在技能源提交后运行 `scripts/build-ai-skill-bundle.ps1` 并通过 `-Check`，再随框架发布；不能手工修改生成 bundle 或用未提交源伪造 sourceCommit。0.14.7 包内 bundle 已包含全部 10 项框架技能；已有项目仍需显式检查并安装新技能。

## 0.13.1 技能目录

| 技能 | 用途 |
|---|---|
| `ember-eui-build` | Ember EUI 制作 |
| `ember-commit-review` | Ember 提交审查 |
| `ember-region-organizer` | Ember 代码分块 |
| `ember-solution-design` | Ember 方案评估 |
| `ember-package-scan` | Ember 包清单同步 |
| `ember-generate-doc` | Ember API 文档 |
| `ember-odin-inspector` | Ember Odin 面板检查 |
| `ember-doc-maintenance` | Ember 文档维护 |
| `ember-odin-capture-style` | Ember Odin 风格记录 |

每个技能可单独安装，无须安装其他技能。Odin 两项在执行时检查项目 Odin 条件；当前面板不做 Odin 专用安装阻断。EUI 仍检查公开生成 API。文档维护需要 Python 3 及 rg 或 Git；下载和安装不会自动执行审计脚本。

API 文档模板和 Odin 检查依据随各自技能分发。项目自己的文档、提交规范与风格记录优先；缺少开发仓库 docs/dev 不阻止使用。文档审计默认 consumer 模式保护所有依赖包，framework 模式仅用于明确的框架源码维护。

## 来源、版本与备份

- **框架级唯一维护源**：框架仓库 `.agents/skills/`。消费者持有安装副本，不应分别维护一套同名通用技能。包内 `AISkills~/` 是脚本生成的发布副本，不是第二维护源。
- **发布目录**：`.agents/skills/catalog.json`。只有列入目录的技能可通过面板安装。v0.13.1 含 9 项，v0.14.7 清单及包内 bundle 含 10 项，新增项见上文；插件迁移与空白模板不在目录内。
- **独立更新**：Git 浅克隆、partial clone 和非 cone 稀疏检出只展开 `.agents/skills/`，不检出框架源码、模板和游戏资产。支持过滤的服务器只传输所需 blobs；若服务器忽略过滤，Git 可能额外传输对象，但安装范围不变。
- **固定来源**：检查时解析分支/标签的提交 SHA，安装使用同一缓存快照，期间远程分支推进不改变待安装内容。
- **安装记录**：`.agents/ember-ai-skills.json` 保存仓库、请求的分支/标签、实际 SHA、UTC 安装时间及各文件 SHA256。应与项目技能一起提交。
- **备份**：替换前把完整旧目录移动到 `.utmp/ember-ai-skills/<时间与随机ID>/backup/<id>/`。旧版本中已删除的文件不会残留到新版，个人添加的文件则保留在备份中。
- **失败处理**：下载失败不触碰安装目录。安装前后复查内容；写入记录失败时恢复原目录。失败的暂存内容保留在同一事务目录供检查，不自动重试覆盖。
- **恢复旧版**：关闭更新操作后，从显示的备份目录恢复整个技能，再重新检查；它会作为本地变化显示，不会被静默覆盖。备份位于被项目忽略的 `.utmp`，需要长期归档时另行保存。

取消或关闭窗口会结束当前 Git 请求，清理独占下载缓存；已安装技能不受影响。框架开发仓库中已有维护目录时，面板只检查，不允许覆盖技能源文件。

## EUI 技能与公开生成接口

新技能要求 `eui-regenerate-v1`：公开的
`EUIBindingCodeGenUtility.TryRegenerateCode(EUIBinding binding, out string error)`。
面板在保持零框架/Odin 程序集引用的条件下只读检查该 API；版本号符合最低要求不代表 API 已存在。

API 接收已保存 Prefab 资源上的 EUIBinding，调用原统一生成流程，保留用户代码、消费端 Framework 模式限制和包内资源只读保护。它不弹确认框、不创建 Prefab、不主动 Refresh。调用方在批处理结束后统一刷新；成功返回不代表编译成功。

技能里的 `assets/EmberEuiSkillAdapter.cs` 是可按需使用的模板，不是自动安装到 Assets 的代码。UnityFarm 既有 `Assets/Game/Module/FarmM1/Editor/EmberEuiSkillAdapter.cs` 及其调用方保持原样，仍使用保留的旧内部生成入口。更新技能不会自动删掉或替换这些业务工具；以后迁移适配器时需同时检查旧 `CheckGenerator` 调用并避免同名类重复。

技能更新不等于框架升级。缺少新 API 时先通过 UPM Manager 升级框架并完成编译，再安装新技能；禁止手改消费端 manifest/lock 或 PackageCache 来绕过。

## 维护与验证

维护源只提交 `.agents/skills`；本地 `.claude/skills` 兼容 junction 不重复跟踪。维护一个技能时更新源目录及相关接口说明；新增可供消费端使用的技能时在 catalog 中声明 id、显示名、描述、最低框架版本及需要的能力。catalog schemaVersion 当前为 1，未知能力会被拒绝。

### 框架 bundle 构建与检查

在框架源码仓库先提交技能源，再执行：

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/build-ai-skill-bundle.ps1 -Check
```

Windows PowerShell 5.1 可将 `pwsh` 换为 `powershell`。工具只依赖 PowerShell/.NET 和 Git；`-ExecutionPolicy Bypass` 仅作用于当前进程。生成前仍拒绝 `.agents/skills` 内未提交或未跟踪的源码改动，拒绝路径越界及链接目录。`sourceCommit` 记录实际已提交的源基线，不要求后来仅打包的 HEAD 与它相同；检查会确认该 commit 存在且对应文件与当前已提交源一致。

生成器直接读取 Git blob 原始字节，不再复制工作区的 LF/CRLF 检出内容。包括二进制在内的技能文件按提交字节写入，manifest 使用稳定顺序和 UTF-8 无 BOM、LF 格式；`AISkills~/` 的精确 Git attributes 禁止检出换行或过滤转换。因此同一源提交在不同 `core.autocrlf` 与 PowerShell 版本下生成相同产物。

`-Check` 只读，不修改源码、bundle、manifest、sourceCommit、index 或 Git 配置。每份产物始终先核对 manifest 中的原始 SHA256。兼容旧构建器复制的 CRLF 文本时，还会自动验证其与真实提交源码仅有 CRLF/LF 差异；仅对已声明的文本或明确文本类型（JSON、Markdown、YAML、Python、PowerShell、C#、TXT、Shell、TOML）允许该兼容，且必须为无 NUL 的有效 UTF-8，BOM 也必须保持。显式 `-text` 文件、未声明为文本的 `.bin` 等类型和无效 UTF-8 字节均按原始字节核对。缺失、额外文件、原始 hash 不符、真实源或产物内容变化仍失败，不通过忽略错误或手改 manifest 解决。

相关小型 CLI 回归可运行：

```powershell
python scripts/test-ai-skill-bundle.py --shell pwsh --shell powershell
```

测试需要 Python 3.9+、Git 和所选 PowerShell；非 Windows 环境选择可用的 `pwsh`。它只在新的 `.utmp/skill-bundle-tests-<id>/` 内建立本地 fixture 仓库，验证两种换行检出、生成后检出、二进制和篡改拒绝，保留日志，不操作真实仓库的暂存、提交或 Git 配置，不访问网络。该 CLI 验证不需要 Unity 编译；旧发布中的 CHECK-N01 及其当时的检查结果继续保留历史事实。

回归覆盖目录范围、固定 tag 下载、取消/超时/重试、首次安装、清理旧文件、本地修改与未管理副本、预览后变化、替换失败恢复和源码保护。Unity EditMode 测试与实际 IMGUI/消费端验收需在 Unity 中完成，不能用 Git 或 JSON 静态检查替代。
