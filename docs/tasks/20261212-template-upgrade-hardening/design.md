# 模板升级流程加固（platformer-2d 0.14.1 → 0.14.6 复盘驱动）

- 任务 ID：`20261212-template-upgrade-hardening`
- 记录类型：方案设计（design）
- 修订 / 日期 / 时区：修订 2 / 2026-12-12 / Asia/Shanghai（修订 2 并入"拆两个版本、Bump 前移检查、`seededFiles`、收缩 M1"等调整，见 §13；§9 已按 0.32/0.33 重写）
- 执行模式：简化模式（当前对话完成需求与方案；实施阶段在同一对话继续，自检不等同独立验收）
- 选择来源：用户在 2026-12-12 对话中选择"简化模式 / 清单优先 / 默认自动+可审阅 / 两者结合"
- 授权边界：本轮只写方案，不改框架代码、不改模板封存内容、不改消费端基线；提交、发布、Bump、部署分别另行授权
- 变更归属：**框架升级**（模板升级引擎、项目中心 UI、内容 hash、基线格式）。模板侧仅在后续发版时新增 `template.json` 声明，不改已发布模板的 `Assets` 内容；消费端不需要回滚
- 复盘对象：`G:\d.UnityProject\Windward`（Unity 6000.5.4f1，com.ember 0.31.0，platformer-2d 0.14.1 → 0.14.6）
- 证据来源：`Windward\.utmp\ember-baseline-check\README.md`、同目录 `diff-O-vs-baseline.json`、`backup\*`、`Windward\Logs\Editor.log`（89282 / 89777 / 89904 行附近）、框架包源码与既有任务记录 `docs/tasks/20261210-flat-font-template-migration/`

---

## 0. 结论摘要

1. **六个现象收敛为六个结构性缺口**：基线是可被版本库改写的字节副本且无逐文件清单（G1）、校验错误面过窄（G2）、身份与内容混在一个分类里（G3）、过期判定只能事后硬失败（G4）、无回执与快照（G5）、hash 算法无版本（G6）。
2. **最小可用修复不是"补 .csv 白名单"**：止血靠"双端 gitattributes + 基线 manifest + 诊断码"（0.32）；`hashVersion` 与内容探测是健壮性补强（0.33）。只做其中一项，同类事故会换个扩展名再来。
3. **已拍板的四项**：简化模式；基线清单优先（部署即写 manifest，整份副本保留兼容读取，后续可压缩）；默认自动 + 可审阅（写盘仍是显式动作）；迁移责任=模板声明数据 + 框架实现版本化迁移器。
4. **行为改变集中在三处**：O==N 的身份漂移不再阻断、同 GUID 移动自动搬迁本地修改、结构迁移在比较前于事务内执行。其余都是"加文件、加字段、加诊断"。
5. **不变量**：不改已发布模板封存内容、不重算历史 hash、`schemaVersion` 不升、`template.json` 新字段不影响 `contentHash`、消费端不回滚。
6. **分期改为两个版本**：0.32「可诊断」（不改 hash 语义：双端 gitattributes、基线 manifest、诊断码、O==N 自动保留、计划失效、回执）→ 0.33「可迁移」（hashVersion/v2、移动推断、迁移器、引用检查、用户文件合并）。v2 算法是全局误报风险最高的一项，且不是止血必需，所以单独一个版本。

---

## 1. 需求基线

### 1.1 目标状态

> 本地没改就自动跟随模板，只在真正双方修改时提问；结构变化由迁移器承担；失败必须能自助修复。

### 1.2 需求（R）

| ID | 需求 | 性质 |
| --- | --- | --- |
| R01 | 内容身份不再依赖扩展名白名单：文本按内容判定并统一行尾；二进制保持原始字节 | 用户提议，本轮确认 |
| R02 | hash 算法可升级且可共存：模板、部署记录、基线各自记录 `hashVersion`，旧值永久可验 | 用户提议 |
| R03 | 基线不因版本库检出转换而失真；基线损坏时能证明"等价"并就地修复 | 用户提议 + 本次根因补充 |
| R04 | 变更单元按资产身份（GUID）识别；O==N 但身份不同的单元不再阻断、不再要求手选 | 用户提议 |
| R05 | "同 GUID、仅路径变化"的移动可被识别，并把本地修改搬迁到新路径 | 用户提议 |
| R06 | 结构变化（字体布局改名等）由声明式迁移在事务内先执行，再比较 | 用户提议 |
| R07 | 文件所有权显式化：`*.User.cs` 等用户文件按三方文本合并，而不是覆盖或整选 | 用户提议 + 契约补充 |
| R08 | 预览计划在项目/基线/记录变化后自动失效并禁用应用；错误必须给出首个差异与重预览路径 | 用户提议 |
| R09 | 冲突、自动决策、迁移、快照可复核并自动落盘；升级前后可一键回退 | 用户提议 |
| R10 | 冲突 UI 支持按类别筛选、批量处理与推荐值，自动项与需决策项分栏 | 用户提议 |
| R11 | 所有校验失败给出稳定诊断码、期望/实际 hash、hash 版本与首个差异文件 | 用户提议 |
| R12 | 不修改已发布模板的封存内容、不重算历史 hash、不要求消费端回滚 | 用户约束 |
| R13 | 结构变化在封存（Bump）时就应被识别：patch 位内出现路径/身份变化而无迁移声明时阻断，防止把 minor 级改动当 patch 发出去 | 复盘新增（修订 2） |

### 1.3 验收标准（AC）

| ID | 可观察结果 |
| --- | --- |
| AC01 | 用本次事故的基线（CRLF 的 `common_ui_text.etable.csv`）复现：诊断定位到该文件并归类为"仅行尾"；修复后 v1 hash 等于记录值，且不修改业务文件 |
| AC02 | 旧模板（无 `hashVersion`）按 v1 校验通过；新模板按 v2 校验通过；两者混用不误判；未知版本给出可操作错误 |
| AC03 | 基线目录被版本库转换为 CRLF 后，诊断能定位到具体文件并区分"仅行尾 / 仅身份 / 内容变化"，前两类可一键修复且修复后 hash 等于记录值 |
| AC04 | 模板内容未变、仅 `.meta` GUID 不同的单元：不产生冲突、不写业务文件、留下 `IdentityDrift` 回执 |
| AC05 | 同 GUID 改路径：本地未改 → 自动移动；本地改过 → 本地内容落在新路径且 GUID 不变；目标路径被占 → 由迁移器或明确证据裁决 |
| AC06 | 字体布局迁移在事务内完成：8 个字体迁到平铺路径、`userData: ember-font:<源GUID>`、GUID 不变、空目录清理、重复执行无副作用、无重复 GUID |
| AC07 | `GamePages.User.cs` 类用户文件：模板改 9 行 + 本地新增 → 干净三方合并，不出现冲突标记；重叠修改 → 阻断并给出 hunk 证据 |
| AC08 | 预览后项目被外部改动：应用按钮禁用并显示首个变化，重新预览后可用；强行提交仍被事务 guard 拒绝且错误可操作 |
| AC09 | 升级过程产出 `preview`/`apply`/`migrations`/`conflict-log` 回执，含决策与 hash；快照可一键恢复 |
| AC10 | 既有测试全绿；新增用例覆盖 stale/move/字体迁移/GUID 漂移/O==N 自动保留/hashVersion 兼容 |
| AC11 | 任一校验失败都带诊断码、期望/实际 hash、hash 版本与首个**可定位**差异（有逐文件清单时精确到文件；无清单时给候选或明确说明无法定位）；只读诊断 API 可在不写盘的前提下给出同样结论 |
| AC12 | 在 patch 位做路径或身份变化而不声明迁移时，封存操作被阻断并给"改 minor 或声明迁移"的明确指引 |
| AC13 | v2 内容探测下，同一棵树在 LF/CRLF 两种落盘下 hash 相等；含 NUL 的二进制保持原始字节 |

### 1.4 非目标

- 不做模板内容的语义级合并（场景语义合并保持开发端既有能力）。
- 不做"模板携带可执行脚本"。
- 不重写完整部署（major/minor 升级）流程，只保证共享引擎与基线格式兼容。
- 不在本轮改消费端任何文件；用户已明确不执行消费端检验（验收=框架侧自检 + 临时工程集成用例）。

---

## 2. 问题清单与根因

### 2.1 六次失败逐条核实

| # | 现象 | 核实结论 | 关键位置 |
| --- | --- | --- | --- |
| 1 | 基线 hash 失配，升级一开始就被挡 | **成立，且上游机理需上移一层**：`ProjectSettings/EmberTemplateBaseline~` 是提交进版本库的字节副本，消费端 `core.autocrlf=true`，检出时 568 个文本文件被转成 CRLF。白名单覆盖了其中 567 个（逐文件 hash 前 CRLF→LF），`.csv` 不在白名单，1 个文件使整树 hash 变 `3dfb3792…`，与记录 `c2db6d0f…` 不符 | `EmberTemplateInheritanceEngine.cs:28`（白名单）、`:67`（按扩展名决定归一化）、`:931`（整树捕获） |
| 2 | 想恢复基线却没有自助路径 | **成立**。恢复入口要求所选目录 hash 与记录全等，而包内只有最新模板；框架仓库里模板内容被 Git 标记为二进制（`git check-attr` 显示 `-text -diff -merge`），按 tag 导出需要知道标签、精确路径并处理二进制存储，包缓存也不保留旧版本 | `EmberProjectSetup.Patch.cs:421`、`:427-433` |
| 3 | 23 个冲突，17 个与字体相关 | **成立**。`ClassifyChange` 先判 GUID 再判内容来源，`ConflictGuidMismatch` 又映射到 `Unresolved` 且无推荐值；`.meta` 只差一行 `guid` 也被要求手选。该缺陷在开发端父模板同步里已发生过（见既有任务记录的"冲突裁决"段），说明问题在共享引擎 | `EmberTemplateInheritanceEngine.cs:781`、`:844-862`、`:890-907` |
| 4 | 字体布局改名直接硬失败（重复 GUID） | **成立，但碰撞是后果**。真实原因三条：单元身份按**路径**建立（同 GUID 换路径必然拆成 delete+add）；目标路径被本地资产占用时没有裁决规则；迁移器只存在于 `EmberWritableFonts` 的内部调用路径，事务不会调用。重复 GUID 检查是提交前的安全网，它把建模缺口暴露了出来 | `EmberTemplateInheritanceEngine.cs:650-681`、`:691-739`（路径建单元）、`EmberProjectSetup.Patch.cs:300`、`:356`、`EmberWritableFonts.cs:96` |
| 5 | 预览计划过期但 UI 不提示 | **成立**。计划常驻面板，"应用"只在"无未决冲突"时禁用；过期只在提交入口以整树字节校验暴露，报错只给根路径。补充：窗口已有 `EditorApplication.projectChanged` 钩子，只是没用来作废计划，所以 D1 是接线而非新建机制 | `EmberProjectSetupPanel.cs:28`、`:429-437`；`Patch.cs:121-142`；`EmberTemplateCommitPlanner.cs:112-116`；`EmberSetupWindow.cs:89`、`:237` |
| 6 | 人工决策成本高 | **成立，并发现一条被违反的契约**：`GamePages.User.cs` 文件头写明"本文件属于用户，框架升级永不覆盖"，但引擎把它当普通模板内容，还允许"采用新版"；框架文档也承认"用户代码区自动合并尚未实现"。缺的不是批量按钮，而是文件所有权 + 合并策略元数据 | 模板 `Game/UI/GamePages.User.cs` 头注释；`docs/dev/template-upgrade-system.md`；`EmberProjectSetupPanel.cs:406-427` |

### 2.2 失败链（本次实际发生顺序）

```text
部署 0.14.1（基线=包内 Assets 的字节副本，提交进 Git）
        │  消费端 core.autocrlf=true
        ▼
检出/换分支 → 基线 568 个文件 CRLF（567 个被白名单掩盖，.csv 暴露）
        ▼
预览补丁 → 基线 hash 校验失败（错误只说"模板磁盘内容与 metadata 不一致"，不说基线、不给 hash）
        ▼
手工从框架 tag 导出 0.14.1 原稿 → 恢复基线（唯一可用但不可自助的路径）
        ▼
预览：23 个冲突（其中 17 个字体相关）→ 只能逐条手选，且无推荐值
        ▼
应用：模板新增平铺字体与本地旧 hash 目录同 GUID → 提交前 GUID 唯一性校验拒绝（未写盘）
        ▼
人工按 EmberWritableFonts 规则迁移字体（8 个 asset+meta 改名、写 userData、删空目录）
        ▼
沿用迁移前的预览计划点"应用" → 整树字节校验失败（事务未写盘）
        ▼
重新预览、预置 4 个纯身份单元、三方合并 GamePages.User.cs、15 个冲突全部选"保留本地" → 成功
```

### 2.3 结构性缺口（比 6 个现象更根本）

| ID | 缺口 | 影响 |
| --- | --- | --- |
| G1 | 基线是"受版本库转换影响的字节副本"，没有逐文件清单 | 任何检出、换行、Git 过滤都会让整树 hash 失效，且无法定位/证明/修复 |
| G2 | 校验错误面过窄：`EnsureStoredContentMatchesMetadata` 被保存/加载/部署/基线/补丁五处共用，只给模板 id 与操作名 | 定位 568 个差异必须人工逐文件比对 |
| G3 | 身份与内容混在一个分类里：GUID 不等即"冲突"，没有引用完整性判断 | 纯身份差异被当成双方修改；而真正需要判断身份时（引用是否悬空）又没有依据 |
| G4 | 过期判定是"整树字节快照"，只能事后硬失败 | 任何外部改动（含 Unity 自行导入）都变成提交期硬错误，而不是"请重新预览" |
| G5 | 没有回执与快照 | 冲突决策、迁移动作、自动保留都无法复核，只能靠人工 README + 备份目录 |
| G6 | hash 算法没有版本标签 | 任何归一化升级都会一次性作废全部封存值与部署记录，因此谁都不敢改 |

### 2.4 需要修正的三处说法（含我上一轮的表述）

1. **模板内容不是 LFS**：`git check-attr` 显示 `Templates~/...` 为 `-text -diff -merge`（本机全局 attributes + 仓库规则共同作用），`git cat-file` 读出的 blob 是 **121 字节、纯 LF**。所以"按 tag 导出"的困难点是二进制存储与包缓存不留旧版本，而不是 LFS 拉取；同时说明"依赖仓库/机器级 Git 行为"本身就不可靠，框架必须自己定义规范形态。
2. **错误信息其实带了操作名**：实际日志是"…不能执行**部署基线校验**"，并非完全没说；误导在于主语写成"模板 [platformer-2d] 的磁盘内容"，而实际被校验的是基线副本，且没有期望/实际 hash 与文件级差异。
3. **#4 的重复 GUID 是安全网报出的后果**：根因是路径级单元身份 + 目标路径占用无规则 + 迁移不在事务内；只修 `EnsureNoTemplateGuidCollisions` 的错误文案不会解决任何问题。

---

## 3. 方案总览

### 3.1 设计原则

1. **身份可证明**：每个 hash 都带算法版本；每个差异都能落到文件；每个自动决策都留回执。
2. **先归一化，再比较**：移动与结构迁移作用在 O（旧基线）和 C（本地）上，N（新版模板）不动，归一化后进入既有三方分类。
3. **缺省自动，冲突显式**：无歧义项自动采用并回执；双方修改才阻断；写盘永远是显式动作。
4. **只加不破**：`schemaVersion` 不升、旧 hash 永久可验、旧基线可继续用、`template.json` 新增字段不影响封存 hash。
5. **框架拥有规范形态**：文本规范由内容探测决定，而不是由 Git 检出行为或扩展名清单决定。

### 3.2 六阶段管线

```text
[0] 身份解析：模板（包内 N）/ 活动部署记录 / 基线（manifest 或旧整份副本）
[1] 按声明版本校验输入：template.contentHash(N) / record.contentHash(基线树)
[2] 暂存：N ← 包内 Assets；C ← 项目受管五根；O ← manifest 快照（无副本时）
[3] 归一化（只作用于 O 与 C，N 永不变）：
      3a 推断移动：O→N 同 GUID、路径不同
      3b 声明迁移：template.migrations ∩ (from, to]，按 introducedIn 升序
      3c 框架内置可自动识别的迁移（字体旧布局等，见 5.3.4）
[4] 分类：以资产身份为单元，输出 Kind + 推荐决策 + 理由码；不自动判定的进入待决策
[5] 决策：自动策略 + 用户批量/逐条；未决项阻断
[6] 应用：暂存内写盘 → 校验（配对/唯一 GUID/引用/迁移后置/声明路径）→ 事务提交 →
      记录 + manifest + userFiles 原件 + 回执 + 快照；后置检查
```

> 版本范围：0.32 只跑 `[0][1][2][4][5][6]` 的 v1 子集（含"身份漂移 → 保留本地"与计划失效），`[3]` 归一化与迁移、`[1]` 的 v2 校验属于 0.33。

---

## 4. 方案对比与取舍

### 4.1 基线形态（已拍板：清单优先）

| 方案 | 优点 | 缺点 | 结论 |
| --- | --- | --- | --- |
| B1 整份副本 + manifest | 改动最小，沿用现有 O 目录比较；可本地修 | 36 MB / 2.2k 文件随版本库；仍受检出转换影响；无法支撑结构化合并 | 作为兼容读取路径保留 |
| B2 只存 manifest + 按需取历史原稿 | 仓库最干净 | 依赖框架提供历史模板来源；包缓存不留旧版本、仓库内模板是二进制；离线不可用 | **否决**（本次已证明不可靠） |
| B3 只记部署 hash + 三态判定 | 最省空间 | 没有逐文件证据，冲突时无法证明/修复，三方合并无 base | **否决**（能力不足） |
| **清单优先（B1 → B3 的中间态，采用）** | 部署即写 manifest（path→hash/guid/身份/大小 + 树 hash + hashVersion）；旧副本保留为可选；逐文件证明与修复；只有声明的用户文件存原件字节 | 需要新格式与迁移；manifest 必须被当作不可信输入校验 | **采用** |

采用后的行为差异：

- 基线损坏：先按 manifest 逐文件核对 → 分类 `仅行尾 / 仅身份 / 缺失 / 多余 / 内容变化`；前两类可证明并修复，后三类明确拒绝并给证据。
- 冲突合并：只有 `userFiles` 需要 O 字节（基线内单独存原件，通常几 KB）；其余冲突用 hash + N/C 内容决策，不需要旧原稿。
- 压缩：用户显式确认后删除 `Assets/` 副本，manifest 成为权威；保留基线自身 `.gitattributes`。

### 4.2 默认策略（已拍板：默认自动 + 可审阅）

| 方案 | 说明 | 结论 |
| --- | --- | --- |
| 全部人工确认 | 现状 | 否决（决策成本高、易误选） |
| **无歧义自动 + 双方修改阻断 + 写盘显式** | 自动项在预览里单独成组并留回执；"应用"仍由用户点击 | **采用** |
| 连双方修改也自动 | 最省事但会静默丢改动 | 否决 |

### 4.3 迁移责任（已拍板：两者结合）

| 方案 | 说明 | 结论 |
| --- | --- | --- |
| 框架硬编码 | 每来一种结构变化都要改框架，模板作者无法声明 | 部分采用（框架自有语义，如字体布局，用可自动识别的内置迁移器） |
| 模板携带脚本 | 模板包只分发资源，引入可执行代码有安全与审计问题 | 否决 |
| **模板声明（数据）+ 框架实现（代码，带版本）** | `template.json` 声明 `id/version/introducedIn/parameters`；框架注册表按 `id@version` 解析执行体 | **采用** |

补充：模板声明只在 **新版本 N** 中读取，所以不必回头改已封存的 0.14.6；对于"已发布但没有声明"的历史结构变化，靠 3c 的可自动识别内置迁移器兜底。

### 4.4 内容身份（白名单 vs 内容探测）

| 方案 | 说明 | 结论 |
| --- | --- | --- |
| 只补白名单（加 `.csv` 等） | 改动最小 | 只修个案，下次换一种扩展名再犯 |
| **内容探测：含 NUL → 原始字节；否则严格 UTF-8 通过 → CRLF→LF** | 与扩展名无关 | **采用**，并配 `hashVersion` |
| 探测 + 白名单双写 | 兼容性最好但两套真相 | 否决（版本已表达算法，不需要两套规则） |

已知取舍：极少数"无 NUL 且恰好是合法 UTF-8"的二进制会被当作文本规范化。CRLF 归一化对这类文件只会把 `\r\n` 变 `\n`，且该行为在 v2 中一次性、可预期；通过 `hashVersion` 与诊断报告可完整追溯。

### 4.5 冲突单元身份（路径 vs 资产身份）

| 方案 | 说明 | 结论 |
| --- | --- | --- |
| 保持路径单元，只调整分类顺序 | 改动小 | 治不了移动与同路径身份冲突 |
| **资产身份优先，路径作为属性** | 需要重写建单元与分类 | **采用**（0.33） |
| 全量引入图合并（场景/序列化级） | 成本高、收益低 | 否决（仅用户文件做文本级） |

### 4.6 用户文件合并

| 方案 | 说明 | 结论 |
| --- | --- | --- |
| 永不覆盖（keep-local） | 简单，但模板对用户文件的样例路径修正无法下发（本次正是这种情况） | 不够 |
| **行级三方合并（diff3）+ 重叠即阻断** | 未改动的行跟随模板，本地新增保留；重叠 hunk 交人 | **采用**（0.33；hunk 三选一 0.34+） |
| Roslyn 语法级合并 | 需要编译环境与语义模型，风险高 | 否决 |

---

## 5. 详细设计

### 5.1 内容 hash 与 hashVersion

**统一入口**（新文件 `Core/Editor/EmberContentHash.cs`）：

```csharp
internal enum EmberTemplateHashVersion { V1 = 1, V2 = 2 }

internal static class EmberContentHash
{
    // 0.32：只引入版本字段与 v1 实现，CurrentVersion 仍为 1（不改变任何已存 hash）
    // 0.33：实现 v2 并把 CurrentVersion 切到 2，新保存/新部署写入 2
    internal const int CurrentVersion = 2;

    // v1：白名单扩展名 CRLF→LF；v2：内容探测（含 NUL 为二进制；严格 UTF-8 为文本）后 CRLF→LF
    internal static string ComputeFile(string relativePath, byte[] bytes, int hashVersion);

    // v1 序列化保持不变；v2 序列化前缀 "ember-tree-hash:2\n" 后再按 path:hash 排序拼接
    internal static string ComputeTree(IReadOnlyList<(string Path, string Hash)> files, int hashVersion);

    internal static bool TryClassifyText(byte[] bytes, out string reason); // 无 NUL + 严格 UTF-8
    internal static string NormalizeLineEndings(byte[] bytes);              // 独立可测
    internal static int ResolveVersion(int? declared);                      // 缺省/非法 → 1，并给诊断
}
```

**规则**：

- v1 **冻结**：实现与序列化逐字节保持现状，用于校验所有历史封存值。
- v2 只用于新写入的封存值；`ComputeTemplateContentHash(path)` 保留为兼容包装（内部按声明版本）。
- 每个需要校验的入口都显式取版本：模板取 `template.hashVersion`，基线/记录取 `record.hashVersion`，`plan.ProjectHash` 取"预览时版本"并写进计划。
- 不比较两个不同版本的 hash；混用即代码错误（断言 + 诊断码）。
- 版本升级只能通过显式操作：`Save`（新模板）/`Bump`（重封存）/`Deploy`（写入记录与 manifest）。不得静默重算。

### 5.2 基线 manifest 与自愈

**落盘结构**：

```text
ProjectSettings/EmberTemplateBaseline~/
  template.json          # 现有 TemplateInfo（保持兼容）
  baseline.json          # 新增：逐文件清单
  .gitattributes         # 新增：* -text（防止检出转换）
  Assets/                # 可选：整份副本；压缩后可删除
  userFiles/             # 仅声明的用户文件原件（三方合并 base）
    Game/UI/GamePages.User.cs
```

**manifest 内容**（`formatVersion: 1`）：

```json
{
  "formatVersion": 1,
  "templateId": "platformer-2d",
  "templateVersion": "0.14.6",
  "frameworkVersion": "0.31.0",
  "hashVersion": 1,
  "treeHash": "ba99e1431661f104f105762630ed2955",
  "source": { "packageVersion": "0.31.0", "packageContentHash": "ba99e1431661f104f105762630ed2955" },
  "createdAt": "2026-12-12T03:00:00Z",
  "directories": ["Game/UI", "GameResource/Resources/UI/Common/Fonts/EmberGenerated"],
  "files": [
    { "path": "GameResource/TableSources/common_ui_text.etable.csv", "hash": "…", "guid": "…", "size": 121 }
  ],
  "userFiles": [
    { "path": "Game/UI/GamePages.User.cs", "hash": "…", "stored": "userFiles/Game/UI/GamePages.User.cs" }
  ]
}
```

**校验与修复流程**：

```text
读取 manifest → 校验 formatVersion / 身份 / hashVersion / treeHash == record.contentHash
   ├─ manifest 缺失 → legacy 模式：沿用旧整份副本校验 + 生成诊断报告 + 提供"转写 manifest"
   ├─ manifest 被篡改/不自洽 → 拒绝，提示重新导入旧原稿或重新记录基线
   └─ manifest 正常
        ├─ 无 Assets 副本 → 直接用 manifest 构造 O 快照（不再需要旧原稿）
        └─ 有 Assets 副本 → 逐文件比对，分类：
             仅行尾差异  → 规范化后可证明等价 → 一键修复（写前备份 + 回执）
             仅身份差异  → 仅当本地 GUID 无外部引用时才回写，否则拒绝并给引用清单
             缺失/多余/内容变化 → 不可自愈 → 提供"重新导入旧原稿"或"转完整部署"
```

**自愈的证明义务**：修复后必须满足 `ComputeTree(files, hashVersion) == record.contentHash`，否则整批回滚。修复动作写 `baseline-repair.json` 回执（文件、旧 hash、新 hash、依据）。

**跨版本陷阱（修订 2）**：旧框架（≤0.31.0）应用升级时会重写基线 `Assets` 与 `template.json`，但不会删除 `baseline.json`，因此新框架可能读到"版本/树 hash 与记录不符"的过期 manifest。规则固定为：manifest 的 `templateId / templateVersion / hashVersion / treeHash` 与记录不一致时**不信任**，以"整份副本 + 记录 hash"为准并自动重建 manifest，同时报 EMB-2103；副本也缺失时才拒绝并给恢复路径。即 **manifest 是可重建的缓存，不是第二份权威**。

**压缩**（0.34+）：`压缩基线` 按钮 → 再次校验 manifest 与副本一致 → 删除 `Assets/` → 保留 `.gitattributes` 与 `userFiles/`。这是一次删除受版本跟踪文件的动作，必须显式确认并提示"需要提交"。

### 5.3 归一化与迁移管线（0.33）

> 0.32 不含本节：0.32 的比较仍是"原始三方"，只把"身份漂移"从冲突改判为自动保留。

作用于暂存副本，N 不变；所有动作产生回执；任一步失败或歧义即整笔事务中止（不写盘）。

#### 5.3.1 推断移动（3a）

- 条件：O 中 `P1` 与 N 中 `P2`（`P1 ≠ P2`）的非 `.meta` 文件 GUID 相同；`P1` 不在 N 中；`P2` 不在 O 中；`.meta` 随行。
- 作用：把 O 和 C 中 `P1` 的文件与 `.meta` 搬到 `P2`（暂存内 rename），保持字节与 GUID。
- 结果：三方在新路径上比较 → 本地未改则为 `AlreadyMatchesParent`/`AdoptParent`，本地改过则成为普通"本地修改"而非删除冲突。
- 目标占用：若 C 在 `P2` 已有不同 GUID 的资产 → 不自动搬，产出 `MoveTargetOccupied` 诊断，交 3b/3c 或人工。
- 防误伤：GUID 相同但内容语义不同的"复用 GUID"是模板作者错误 —— 报错并要求作者改为 minor/major，不猜测。

#### 5.3.2 声明迁移（3b）

`template.json` 新增：

```json
"migrations": [
  { "id": "ember.font-layout-flat", "version": 1, "introducedIn": "0.14.2", "parameters": {} }
]
```

- 选择规则：`introducedIn > from && introducedIn <= to`，按 `introducedIn` 升序执行；同一 `id@version` 只执行一次。
- 执行体注册表（新文件 `Core/Editor/EmberTemplateMigrationRegistry.cs`）：`Register(id, version, handler)`；模块可注册自己的迁移器（框架不反向依赖模块程序集）。
- 未注册 id：**失败**并列出当前已注册列表（不静默跳过）。
- 迁移器契约：只读 O/C 暂存树，只写 C 暂存树；不得改 GUID；幂等；产出 `TemplateMigrationReceipt`；不得删除非空且未被声明为 legacy 的目录。

#### 5.3.3 内置可识别迁移（3c）

字体布局是**框架自有语义**，不应要求模板回填声明：

- 识别特征：`.meta` 的 `userData` 为 `ember-font:<GUID>`，或路径形如 `<folder>/<32位GUID>/<文件名>` 且源字体 GUID 可解析。
- 动作：旧布局 `<folder>/<源GUID>/<名>.asset` → `<folder>/<名>.asset`；GUID 不变；写 `userData: ember-font:<源GUID>`；删除空的 GUID 目录及其 `.meta`；目标被占且身份不同 → 保留本地并在报告中标注（不覆盖项目字库）。
- 与运行时共享规则：抽出纯路径/身份规则（`EmberFontLayoutRule`）供迁移器与 `EmberWritableFonts` 共用，避免两套真相；`UIExtension` 通过注册表接入，`Core` 不引用 `UIExtension`。

#### 5.3.4 迁移后置校验

- 结果树 `TryValidateTemplateAssets` 通过（资源/.meta 配对、GUID 唯一）。
- 若声明了 `postConditions`（如"`EmberGenerated` 下不存在 GUID 目录"），逐条断言。
- 迁移回执进入预览面板可展开查看（每个移动的 from→to、GUID、依据）。

### 5.4 分类与自动决策

#### 5.4.1 单元身份

- 有 `.meta` 的文件：`A:<GUID>`；同名 `.meta` 与资产同一单元。
- 无 `.meta` 的文件（极少）：`P:<path>`。
- 目录：`D:<folder .meta GUID>`，无 meta 时 `P:<path>`。
- 单元携带 `Id`（稳定字符串）供 UI 选择表使用（替代当前仅用 `UnitPath` 作键）。
- 路径类型冲突（文件↔目录）保持现有 `PathTypeConflict` 语义，单独报错。

#### 5.4.2 判定矩阵（O/N/C 用内容 hash 比较，GUID 作为身份）

| 情形 | 分类 | 默认决策 | 理由码 |
| --- | --- | --- | --- |
| O=N=C | 无变化 | — | `NoChange` |
| N=O，C≠O | KeepChildModification | 保留本地 | `LocalOnly` |
| N=O，C 内容=O，仅 `.meta` GUID 不同 | **IdentityDrift** | 保留本地（自动，无提示） | 需引用检查，见 5.4.3 |
| C=O，N≠O | AdoptParentModification | 采用新版 | `TemplateOnly` |
| C=N（内容），GUID 不同 | IdentityDrift | 保留本地 | 同上 |
| N≠O，C≠O，C≠N，GUID 相同 | ConflictConcurrentModification | 需决策（推荐值按文件类别） | `BothModified` |
| N 删除，C 改过 | ConflictParentDeletionChildModification | 需决策 | `DeleteVsEdit` |
| N 新增，C 同路径不同 GUID | **PathIdentityClash** | 需决策 / 迁移器裁决 | `PathOccupied` |
| N 删除 P1 + 新增 P2（同 GUID） | 先按 5.3.1 归一化，不再直接分类 | — | `Move` |
| 同 GUID 移动且 C 改过 | MoveWithLocalModification | 本地内容搬至新路径 | `MoveLocalEdit` |
| 同 GUID 移动且 P2 被占 | MoveTargetOccupied | 迁移器/需决策 | `MoveOccupied` |
| 目录 meta 删除但仍有本地子内容 | 保持现有拦截，错误文案带"保留目录元数据"指引 | 阻断 | `DirMetaDropped` |

**推荐值来源（可被 `generatedFiles` / `seededFiles` / `userFiles` 覆盖）**：

1. `.User.cs` 等声明为用户文件 → 走合并策略，不进入 Keep/Accept 二选一。
2. `generatedFiles`（如 `EmberGenerated/**`）→ 默认保留本地（项目生成物权威）。
3. `seededFiles`（如场景映射、调试配置、性能配置）→ 默认保留本地，不提示、不阻断（见 §5.11）。
4. 其他双方修改 → `Unresolved`，但 UI 预填推荐值并给理由。

> **版本范围（修订 2）**：0.32 只实现"身份漂移 → 永远保留本地"（不改变现状、零风险）；"必要时采用模板身份"与 §5.4.3 的引用检查整体推迟到 0.33。

#### 5.4.3 身份漂移的引用检查（0.33）

对 `IdentityDrift` 单元，计算两侧引用集合：

- `adoptedRefs`：本次将被采用（AcceptParent）的 N 文件中出现的 GUID 集合。
- `localRefs`：本地受管五根 + ProjectSettings + Packages 中引用 C 侧 GUID 的位置。

判定：

| 条件 | 动作 |
| --- | --- |
| N 侧 GUID 未被 `adoptedRefs` 引用，且 C 侧 GUID 有本地引用 | 保留本地（默认） |
| N 侧 GUID 被 `adoptedRefs` 引用，且 C 侧 GUID 无本地引用 | 采用新版身份（自动，回执） |
| 两者都被引用 | 需决策，展示引用位置 |
| 两者都无引用 | 保留本地（默认，回执） |

这条把"纯身份差异"从"冲突"变成"可证明的自动决策"，也覆盖了这次 4 个纯身份单元。

### 5.5 用户文件与合并策略（0.33）

`template.json` 新增：

```json
"userFiles": [
  { "path": "Game/UI/GamePages.User.cs", "merge": "text-three-way" }
],
"generatedFiles": [
  "GameResource/Resources/UI/Common/Fonts/EmberGenerated/**"
]
```

- 约定兜底：未声明但路径匹配 `*.User.cs` 的文件按 `text-three-way` 处理（兼容已发布模板，无需回填）。
- 三方合并：base 取基线 `userFiles/` 原件（部署/升级时写入）；O 缺失时降级为"保留本地 + 展示 N 侧差异"，并记 `MergeBaseMissing` 诊断。
- 输出：合并结果写入暂存 C；无重叠 hunk 才允许自动；有重叠则阻断并给出 hunk 区间、O/N/C 三侧内容片段。
- 安全线：合并结果含冲突标记或出现 BOM/行尾不一致时拒绝提交；应用后触发资产导入，编译失败属于用户验收范围（UI 明示）。
- 新项目首次部署：模板里的用户文件原样写入，同时存 base。

### 5.6 计划失效与重新预览

- `TemplatePatchPlan` 新增 `StaleToken`：对受管五根做 **stat 级指纹**（相对路径 + 长度 + 最后写入时间），加上基线/记录文件 hash、包版本与模板 hash；预览时记录。
- 窗口新增独立 `ProjectChangeToken`：只由真实的项目文件变化（`OnProjectChanged`）递增；聚焦与进出播放模式不再使计划失效（写操作禁用仍由 `OperationsBlocked` 负责）。面板在重绘时做去抖（约 0.5 s）比较。
- 失效后：禁用"应用增量更新"，显示"项目/基线已变化（首个变化：`Assets/GameResource/...`），请重新预览"，提供"重新预览"与"重新校验"两个动作。
- 提交期的 `ValidatePatchPlan` 保持为权威 guard，但错误改为可操作形式：`EMB-2107 预览已过期：<首个差异节点>；已写入 0 个文件；请重新预览`。
- 重新校验只读，不写盘；重新预览会重建暂存与指纹。

### 5.7 UI（项目中心补丁区）

> 版本范围：0.32 做"失效提示 + 诊断入口 + 自动/需决策分栏 + 三分类默认值"；筛选/批量/合并预览在 0.33；向导 0.34+。

- 分栏：`自动采用（n）` / `自动保留（n）` / `需决策（n）`；自动项默认折叠，可展开看每条决策与理由码。
- 筛选：目录、变更类型、扩展名、仅需决策、仅用户文件。
- 批量：`全部保留本地` / `全部采用模板` / `仅应用推荐值`；每次批量都先给"影响 n 个单元、其中 k 个会删除本地文件"的确认，并写回执。
- 每条需决策项：三侧 hash/大小、类型说明、推荐值 + 理由、可展开的三侧文本片段（文本类）；用户文件显示合并预览。
- 顶部摘要：`新增 a / 更新 b / 删除 c / 自动保留 d / 迁移 e`，以及基线状态徽标（`manifest 正常 / 仅行尾差异 / 需修复 / legacy`）。
- 诊断入口：`诊断模板与基线`（只读）→ 报告可复制/导出。

### 5.8 回执、快照、回滚、后置检查

> 版本范围：`preview.json` / `apply.json` 与冲突日志在 0.32；升级快照与"回退到升级前"在 0.33。

**升级快照**（应用前自动）：`Library/EmberUpgradeSnapshots/<templateId>-<from>-<to>-<timestamp>/`，含受管五根、`ProjectSettings/EmberTemplateBaseline~`、`Assets/Editor/EmberDeployedTemplates.json`，写 `manifest.json`（逐文件 SHA256）。不进入版本库；面板提供"回退到本次升级前"。

**回执**（`.utmp/ember-upgrade/<yyyyMMdd-HHmmss>/`）：

| 文件 | 内容 |
| --- | --- |
| `preview.json` | 计划摘要、变更列表、自动决策、诊断、hash 与版本 |
| `apply.json` | 用户选择、自动决策、迁移回执、写入文件数、结果、耗时 |
| `migrations.json` | 每条迁移的 from→to、GUID、依据、跳过项 |
| `conflict-log.md` | 现有冲突日志的增强版（含理由码与引用位置） |
| `snapshot.json` | 快照路径与校验和 |

落盘目录按 `ai-workflow.md` 的忽略规则检查；缺规则时提示并（经确认）补 `/.utmp/ember-upgrade/`。

**后置检查**（提交后、报告为"警告"不自动回滚）：重复 GUID、资源/.meta 配对、被采用内容引用的 GUID 是否可解析、声明的页面/字体路径是否存在、模板五根是否与计划投影一致（沿用现有 `ConfigurePatchProjection` 的最终校验）。

### 5.9 诊断 API 与错误码

**公开只读 API**：

```csharp
public sealed class TemplateBaselineDiagnosis
{
    public string TemplateId, TemplateVersion, DiagnosisCode, Message;
    public string ExpectedHash, ActualHash; public int HashVersion;
    public IReadOnlyList<TemplateTreeDiff> Diffs;   // 首个差异在 Diffs[0]
    public bool Repairable; public string RepairKind; // LineEnding | Identity | None
}

public static TemplateBaselineDiagnosis DiagnoseTemplateBaseline(string templateId);
public static TemplateBaselineDiagnosis DiagnoseTemplateSource(string templateId);
public static string ExportTemplatePatchReport(TemplatePatchPlan plan, IDictionary<string, TemplateConflictChoice> choices = null);
```

**错误码**（稳定，可被 Skill/脚本匹配）：

| 码 | 含义 | 附带信息 |
| --- | --- | --- |
| EMB-2101 | 模板磁盘内容与封存 hash 不一致 | 期望/实际 hash、hashVersion、首个差异 |
| EMB-2102 | 部署基线缺失或身份不匹配 | 记录版本/hash、基线版本/hash |
| EMB-2103 | 基线内容与 manifest 不一致 | 差异分类计数 + 前 5 个文件 |
| EMB-2104 | 基线不可自愈 | 缺失/多余/内容变化清单 |
| EMB-2105 | 未知 hashVersion | 声明值、支持范围 |
| EMB-2106 | 未知迁移器 | id@version、已注册列表、所需模块 |
| EMB-2107 | 预览计划过期 | 首个差异节点、已写入文件数（0） |
| EMB-2108 | 应用后 GUID 重复 | 两个路径 + GUID |
| EMB-2109 | 迁移后置条件失败 | 条件、实际值 |
| EMB-2110 | 用户文件合并重叠 | hunk 区间、三侧摘要 |
| EMB-2111 | 目标路径被占（移动） | 两路径、两 GUID |
| EMB-2112 | schemaVersion 不匹配 | 实际/期望 |
| EMB-2113 | 封存时检测到未声明的结构变化 | 路径/身份变化数量、建议（改 minor 或声明迁移） |

### 5.10 封存时的结构变化检查（0.32，防复发）

这是本次复盘里**性价比最高**的一项：把"结构变化被当作 patch 发布"挡在作者侧，而不是让消费端事后收拾。

- **落盘**：封存时同时写 `Templates~/<id>/seal-manifest.json`（`path → hash/guid` + 版本 + 封存时间），体积与 `baseline.json` 同级。
- **检查**：下一次 `Save → Bump` 时对比"上一份封存清单"与当前树：
  - 版本只在 patch 位递增，且出现**路径集合变化**或**GUID 变化** → 阻断（EMB-2113），提示"改 minor 或声明迁移"。
  - 已声明迁移且迁移 id 可解析 → 放行，并把声明写进 `template.json`。
- **实现位置**：Bump 路径（[EmberTemplateInheritanceEngine.cs](../../../Packages/com.ember/Core/Editor/EmberTemplateInheritanceEngine.cs#L146)）与模板开发页的封存按钮；清单读写复用 `EmberTemplateBaseline` 的模型。
- **兼容**：没有 `seal-manifest.json` 的旧模板首次封存时只生成清单、不做对比（避免用不完整历史误阻断）。
- **边界**：只覆盖"受管五根"的路径与身份；内容变化不在拦截范围（patch 本来就该改内容）。

### 5.11 文件所有权三分类（0.32 定义，0.33 使用）

| 类别 | 语义 | 默认行为 | 本次对应单元 |
| --- | --- | --- | --- |
| `userFiles` | 用户拥有、模板可演进 | 三方文本合并；无 base 时保留本地并给差异 | `Game/UI/GamePages.User.cs` |
| `generatedFiles` | 项目可再生成（复制/烘焙产物） | 保留本地，不提示；仅当 N 删除整目录时提示 | `EmberGenerated/**` 8 个字体 |
| `seededFiles` | 模板只提供初始值，之后归项目 | **首次部署写入；升级一律保留本地、不提示、不阻断**，可手动"查看模板新版差异" | `EmberSceneMapping.asset`、`EmberDebugConfig.asset`、`EmberPerformanceConfig.asset` |

三分类把本次 15 个残余冲突里的 11 个变成"零询问"（8 字体 + 3 配置），只剩 `GamePages.User.cs` 需要真正的合并决策。`seededFiles` 的取舍是"永远收不到模板对默认值的修正"，因此提供手动查看差异；需要下发修正时由模板作者改 minor 并写迁移。

---

## 6. 改动范围

### 6.1 数据格式

1. **`template.json`（新增可选字段，`schemaVersion` 保持 2）**

```json
{
  "hashVersion": 2,
  "migrations": [ { "id": "ember.font-layout-flat", "version": 1, "introducedIn": "0.14.2", "parameters": {} } ],
  "userFiles": [ { "path": "Game/UI/GamePages.User.cs", "merge": "text-three-way" } ],
  "generatedFiles": [ "GameResource/Resources/UI/Common/Fonts/EmberGenerated/**" ],
  "seededFiles": [
    "Ember/Editor/SOs/EmberSceneMapping.asset",
    "Resources/EmberDebugConfig.asset",
    "Resources/EmberPerformanceConfig.asset"
  ]
}
```

字段可用性：`template.json` 的 `hashVersion` 0.33 起写入；`userFiles` / `generatedFiles` / `seededFiles` / `migrations` 由 0.32 起可读，缺失时按约定与内置规则兜底。基线 `baseline.json` 的 `hashVersion` 从 0.32 起就写（值等于记录所用版本，0.32 期间恒为 1）。

2. **部署记录 `Assets/Editor/EmberDeployedTemplates.json`**：`records[]` 增加可选 `hashVersion`（缺省 1）。

3. **基线 `baseline.json`**：见 5.2。

4. **封存清单 `Templates~/<id>/seal-manifest.json`**：见 5.10，结构同 `baseline.json`（无 `userFiles` 原件）。

5. **回执**：见 5.8。

> 关键兼容事实：树 hash 只覆盖 `Assets`（`ComputeTemplateContentHash`），所以上述 `template.json` 新字段**不改变** `contentHash`，不需要重封存已发布模板。

### 6.2 API 增量

| 类型/成员 | 性质 | 说明 |
| --- | --- | --- |
| `EmberContentHash` | 新增 internal | 版本化文件/树 hash、文本判定、行尾规范化 |
| `EmberTemplateBaselineManifest` | 新增 public（内部构造） | manifest 模型 + 读校验 |
| `EmberTemplateMigrationRegistry` | 新增 public | `Register(id, version, handler)`；模块接入 |
| `TemplateMigrationReceipt` / `TemplateAutoDecision` | 新增 public | 回执模型 |
| `TemplateChange.Id` / `ReasonCode` / `RecommendedReason` | 新增属性 | UI 与日志使用 |
| `TemplateChangeKind` | 枚举扩展 | `IdentityDrift`、`MoveWithLocalModification`、`MoveTargetOccupied`、`PathIdentityClash` |
| `TemplatePatchPlan.StaleToken` / `HashVersion` | 新增内部属性 | 失效判定与版本绑定 |
| `EmberProjectSetup.DiagnoseTemplateBaseline` / `DiagnoseTemplateSource` / `ExportTemplatePatchReport` | 新增 public | 只读诊断与报告 |
| `EmberProjectSetup.RestoreTemplateDeploymentBaseline` | 语义扩展 | 既接受旧原稿，也支持"重建 manifest"；仍要求 hash 与记录一致 |
| `EmberTemplateInheritanceEngine.BuildThreeWayChanges` | 重载 | 接受 manifest 快照 + 归一化结果 |
| `EmberTemplateInheritanceEngine.ValidateSealStructureChange` | 新增 internal | 封存前后路径/身份对比（5.10） |
| `TemplateSealCheck` | 新增 public（只读结果） | 结构变化数量、是否需 minor、建议 |

`PreviewTemplatePatch` / `ApplyTemplatePatch` 签名保持不变（消费端与脚本兼容）。

### 6.3 文件清单（按层）

**Core/Editor（主要改动）**

| 文件 | 改动 |
| --- | --- |
| `EmberTemplateInheritanceEngine.cs` | hash 调用改为版本化；单元身份改资产身份；分类矩阵与新 Kind；推荐值；引用检查；`Clone` 保留新字段；封存结构检查（5.10） |
| `EmberTemplateModels.cs` | `TemplateInfo` 新字段（含 `seededFiles`）；`DeployedTemplateRecord.hashVersion`；枚举与回执模型；`TemplateChange` 新属性；`TemplateSealCheck` |
| `EmberProjectSetup.cs` | `EnsureStoredContentMatchesMetadata` 改为诊断化（错误码 + 期望/实际 + 首个差异）；部署写 manifest + `.gitattributes` + userFiles 原件；hash 版本传递 |
| `EmberProjectSetup.Patch.cs` | 基线从 manifest 加载；归一化与迁移；自动决策；回执；快照；诊断 API；恢复基线语义 |
| `EmberProjectSetup.PatchCommit.cs` | 最终校验纳入 manifest、userFiles、迁移后置 |
| `EmberProjectSetupPanel.cs` | 失效判定、分组/筛选/批量、诊断入口、快照回退（向导不在 0.32） |
| `EmberTemplateDevelopmentPanel.cs` | 封存前展示结构变化检查结果并阻断（5.10） |
| `EmberSetupWindow.cs` | 新增 `ProjectChangeToken`（只在项目变化时递增） |
| 新增 `EmberContentHash.cs` | 5.1 |
| 新增 `EmberTemplateBaseline.cs` | manifest 读写/校验/修复/压缩；封存清单复用同一模型 |
| 新增 `EmberTemplateMigrations.cs` | 注册表 + 内置字体布局迁移器 |
| 新增 `EmberTemplateDiagnostics.cs` | 诊断模型与错误码 |
| 新增 `EmberTemplateUpgradeReceipts.cs` | 回执与快照 |

**UIExtension/Editor**

| 文件 | 改动 |
| --- | --- |
| `EmberWritableFonts.cs` | 抽出 `EmberFontLayoutRule`（纯规则）；注册 `ember.font-layout-flat` 迁移器；保持既有行为 |
| 新增 `EmberFontLayoutRule.cs` | 路径/身份规则（无 Unity 资源 API 依赖，便于测试） |

**测试**：见第 8 节。

**文档**：`docs/dev/template-upgrade-system.md`（补基线形态、hashVersion、迁移声明、用户文件）、模板作者手册（新增 `template.json` 字段与迁移声明写法）、本任务的 `implementation.md`。

### 6.4 需要同步的保存链

`EmberTemplateInheritanceEngine.Clone`（`EmberTemplateInheritanceEngine.cs:1223`）与所有 `new TemplateInfo{...}` 拷贝点必须带上新字段，否则开发端"保存/封存"会把新声明丢掉。这是最容易被漏掉的回归点，需专门用例。

---

## 7. 兼容与迁移

### 7.1 hashVersion 兼容矩阵

| 模板 hashVersion | 记录 hashVersion | 基线 hashVersion | 行为 |
| --- | --- | --- | --- |
| 缺省(1) | 缺省(1) | 无 manifest | 现状（legacy）：整份副本校验 + 诊断报告；可选转写 manifest |
| 1 | 1 | 1 | v1 校验；可继续升级 |
| 2 | 2 | 2 | v2 校验；v1 值不再参与 |
| 2 | 1 | 1 | **拒绝**（版本不一致，给 EMB-2105 与处置建议） |
| 未知(>2) | 任意 | 任意 | 拒绝，提示升级框架 |

### 7.2 已封存模板

- 不重算、不改写、不重封存；`hashVersion` 缺省按 1。
- 新增声明只在未来 Save/Bump 时写入；已发布模板靠"约定兜底"（`*.User.cs`、字体旧布局自动识别）获得同等能力。
- `template.json` 新增字段不影响 `contentHash`，但会改变文件内容；只在开发端显式保存/封存时发生，随下一次版本发布生效，不追溯。

### 7.3 现有消费项目基线（含 Windward 现状）

Windward 当前基线已是 0.14.6 且 hash 一致。落地后：

1. 首次预览时若 manifest 缺失 → 进入 legacy：整份副本校验通过 → 提示"可转写 manifest（只写清单，不改副本）"。
2. 转写时先验证 `treeHash == record.contentHash`；成功则写 `baseline.json` 与 `.gitattributes`，之后具备逐文件诊断与修复能力。
3. 仍保留 `Assets/` 副本；压缩是后续显式动作，不在升级中自动执行（修订 2：压缩整体推迟，见 §13）。
4. 全过程不改 `Assets/` 业务内容、不改部署记录版本（除非真正应用升级）。
5. **双向兼容**：旧框架（≤0.31.0）的基线校验只读 `template.json` + `Assets`，所以新增的 `baseline.json` / `.gitattributes` / `userFiles/` 不影响它；反过来新框架看到过期 manifest 会按 §5.2 的规则以副本重建。这条是"manifest 可以先发"的依据。

### 7.4 schemaVersion 与字段演进

- 继续使用 `schemaVersion = 2`：现有校验是强等值拒绝，升 3 会让所有已封存模板/基线不可用。
- 新字段一律"可选 + 缺省即旧行为"；读取时未知字段由 `JsonUtility` 忽略，写回时会丢失 —— 因此**读取方框架版本必须 ≥ 写入方**（现有 `GetCompatibleTemplates` 已限制 `frameworkVersion`，需在文档明确该依赖）。
- 若未来必须破坏性演进，另立 `formatVersion`（manifest 已有），不挪用 `schemaVersion`。

### 7.5 Git 属性

| 位置 | 规则 | 原因 |
| --- | --- | --- |
| 消费端 `ProjectSettings/EmberTemplateBaseline~/.gitattributes` | `* -text` | 基线是"原稿字节"，不能被检出转换；自包含，不需要改消费端根 .gitattributes |
| 框架仓库 `.gitattributes` | `Packages/com.ember/Templates~/** -text`（可选再加 `*.meta text eol=lf`） | 目前依赖机器级全局 attributes；显式化后 checkout 字节稳定，`hashVersion` 之外再加一层保险 |

说明：`.gitattributes` 只能防"检出转换"，不能防"手工改文件"；手工改动由 manifest 逐文件比对发现。两项都要有。

### 7.6 落地顺序与不可逆点

```text
① hashVersion + EmberContentHash（只加，不改旧值）
② 部署写 manifest + .gitattributes（只加文件）
③ 诊断码与错误面（只改文案与新增 API）
④ 分类修复 + 自动决策（行为变化，需发布说明）
⑤ 归一化 + 迁移器（行为变化，需迁移声明）
⑥ 用户文件合并（行为变化，需模板声明/约定）
⑦ 基线压缩（0.34+；删除受跟踪文件，需显式确认）
```

不可逆点：③ 之后旧工程仍可回退（只新增文件）；⑤ 之后一旦有工程用迁移器升级，回退需用快照；⑦ 需要用户提交删除。

---

## 8. 测试清单

以 EditMode 为主（沿用 `Packages/com.ember/Tests/EditMode` 的临时树风格），按层标注。

### 8.1 hash 与版本

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| H-01 | v1 校验 + `.csv` 为 CRLF | 失败（复现本次事故） |
| H-02 | v2 校验 + 同一棵树 `.csv` 为 CRLF | 通过；与 LF 落盘结果相等 |
| H-03 | 含 `0x00` 的二进制 + CRLF | 原始字节，不归一化 |
| H-04 | 无 NUL 的合法 UTF-8 二进制 + CRLF | 按文本归一化（文档化的有意行为） |
| H-05 | 模板缺省 hashVersion + 现状保存 | v1 值不变（回归保护） |
| H-06 | hashVersion=3 | 拒绝 + EMB-2105，无写入 |
| H-07 | v1 记录 + v2 模板 | 拒绝 + 版本不一致诊断 |
| H-08 | `ComputeTree` v1 序列化 | 与当前实现逐字节一致（快照断言） |

### 8.2 基线 manifest

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| B-01 | 部署后 manifest 与记录一致 | 通过 |
| B-02 | manifest 被篡改 treeHash | 拒绝 + EMB-2103 |
| B-03 | 副本 CRLF、manifest LF | 分类"仅行尾"→ 修复 → hash 等于记录 |
| B-04 | 副本 GUID 与 manifest 不同且本地无引用 | 可修复 |
| B-05 | 副本 GUID 不同但有本地引用 | 拒绝并列出引用 |
| B-06 | 副本缺文件 | EMB-2104，不自愈 |
| B-07 | legacy（无 manifest） | 诊断报告 + 转写 manifest 成功且不改副本 |
| B-08 | 转写后压缩基线 | 副本删除、预览仍可用、`.gitattributes` 保留 |
| B-09 | 部署写 `.gitattributes` | 文件存在且为 `* -text` |
| B-10 | 旧框架（0.31.0）升级后留下过期 manifest | 不信任过期 manifest，以副本+记录重建，报 EMB-2103，预览可用 |
| B-11 | manifest 与副本都缺失 | 拒绝并提供恢复路径（导入旧原稿/转完整部署） |
| B-12 | **无 manifest** 的旧基线：CRLF 导致树 hash 失配（0.32-A 切片） | 以"规范化后 v1 树 hash 等于记录值"证明等价，报出候选文件与首个差异；修复后 hash 一致；不能证明则拒绝 |
| B-13 | 无 manifest 且为纯内容变化 | 明确报告"无法定位（无逐文件清单）"，不伪造首个差异；修复被拒绝 |

### 8.3 归一化与迁移

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| M-01 | 同 GUID 移动，本地未改 | 自动移动，无冲突 |
| M-02 | 同 GUID 移动，本地改过 | 本地内容落新路径，GUID 不变 |
| M-03 | 移动目标被本地不同 GUID 占用 | `MoveTargetOccupied` + EMB-2111，不静默覆盖 |
| M-04 | 字体旧布局 + 平铺并存（本次事故） | 迁移后无重复 GUID，8 个字体 GUID 不变，`userData` 正确 |
| M-05 | 字体迁移重复执行 | 幂等，无二次移动 |
| M-06 | 迁移声明未知 id | EMB-2106，整笔不写盘 |
| M-07 | 迁移后置条件不满足 | EMB-2109，回滚 |
| M-08 | 迁移中断（故障注入） | 事务回滚，基线/记录不变 |
| M-09 | 目录移动（folder meta GUID 相同） | 按移动处理，不产生删除+新增冲突 |

### 8.4 分类与自动决策

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| C-01 | O=N，仅 `.meta` GUID 不同，无引用 | 自动保留，回执 `IdentityDrift`，业务文件字节不变 |
| C-02 | 同上但 N GUID 被采用的 N 内容引用 | 自动采用身份 |
| C-03 | 同上但两侧都被引用 | 需决策，展示引用位置 |
| C-04 | 双方修改普通文件 | 冲突 + 推荐值 + 理由 |
| C-05 | `generatedFiles` 内双方修改 | 默认保留本地 |
| C-06 | 新增文件与本地不同 GUID 同路径 | `PathIdentityClash` |
| C-07 | 模板删除、本地修改 | 删除/编辑冲突，保留本地路径仍可用 |
| C-08 | `seededFiles` 内双方修改 | 自动保留本地、不提示、不阻断，回执 `SeededKept` |
| C-09 | 0.32 范围：身份漂移只保留本地 | 不出现"采用模板身份"的自动动作（0.33 才启用 C-02） |

### 8.5 用户文件

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| U-01 | 模板改 9 行 + 本地新增 4 行（GamePages 场景） | 干净合并，无冲突标记 |
| U-02 | 双方改同一行 | 阻断 + hunk 证据 + EMB-2110 |
| U-03 | 无 base（旧工程） | 保留本地 + `MergeBaseMissing` 诊断 |
| U-04 | 模板把整个文件删除 | 保留本地并提示（用户文件不随模板删除） |

### 8.6 计划失效与提交 guard

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| P-01 | 预览后改本地文件 | 计划失效，应用禁用，重新预览可用 |
| P-02 | 预览后基线/记录变化 | 同上 |
| P-03 | 绕过 UI 直接提交 | guard 拒绝 + EMB-2107 + 0 写入 |
| P-04 | 聚焦/进出播放模式 | 不误判失效 |

### 8.7 回执、快照与回归

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| R-01 | 应用成功 | `preview/apply/migrations` 回执齐全且 hash 可复核 |
| R-02 | 快照回退 | 五根 + 基线 + 记录恢复，预览可用 |
| R-03 | 既有 `EmberTemplatePatchEditTests` 全量 | 全绿（含 stale/rollback/长路径/GUID 碰撞） |
| R-04 | `EmberTemplateSyncPlanEditTests`（开发端） | 非身份场景行为不变；身份场景改为自动 |
| R-05 | `EmberTemplateMetadataEditTests` / `LoadCommitEditTests` | 新字段随 Clone/Save 保留 |
| R-06 | `EmberWritableFontsTests` | 抽取规则后行为不变 |

### 8.8 封存结构检查（5.10）

| 用例 | 场景 | 期望 |
| --- | --- | --- |
| S-01 | patch 位递增 + 路径集合变化 + 无迁移声明 | 阻断 + EMB-2113 + 建议改 minor 或声明迁移 |
| S-02 | patch 位递增 + 同 GUID 改名 + 已声明可解析迁移 | 放行，声明写入 `template.json` |
| S-03 | 首次封存（无上一份封存清单） | 只生成清单，不对比、不阻断 |
| S-04 | patch 位递增 + 仅内容变化 | 放行（内容修正属 patch 正当范围） |

---

## 9. 分期（修订 2：按发布版本切分）

### 9.1 0.32「可诊断」——不改 hash 语义

范围：5.2（manifest 写/读/转写/修复 + 跨版本重建）、5.4.2 中"O==N 身份漂移 → 保留本地"、5.6（计划失效）、5.9（诊断码与只读 API）、5.10（封存结构检查）、5.11 三分类定义与默认值、7.5（双端 gitattributes）、5.8 的预览/应用回执。

**明确不含**：v2 内容探测（`CurrentVersion` 仍为 1，只落版本字段与 v1 实现）、5.3 归一化管线、5.4.3 引用检查、5.5 用户文件合并、5.7 批量操作与向导、基线压缩。

交付：

- `EmberContentHash`（v1 实现 + 版本字段 + 单一入口）
- `EmberTemplateBaseline`（manifest 写/读/转写/修复/过期重建）
- `EmberTemplateDiagnostics` + 全部错误码 + `DiagnoseTemplateBaseline/Source`
- `seal-manifest.json` + 封存前结构检查（开发端）
- 面板失效判定、重新校验、诊断入口、自动/需决策分栏
- 部署写基线 `.gitattributes`；框架仓库 `Templates~ -text`
- `preview.json` / `apply.json` 回执

退出条件：AC01、AC03、AC04、AC08、AC11、AC12；H-05、B-01~07/09~12、C-01/C-08/C-09、P-01~04、S-01~04、R-03/R-05 通过；既有测试全绿。

依赖：无（只增文件与字段，不改任何已存 hash 的语义）。

### 9.2 0.33「可迁移」——结构变化自动处理

范围：5.1 的 v2 算法与 `hashVersion` 全链路、5.3（推断移动 + 声明迁移 + 内置字体迁移）、5.4.2/5.4.3 完整矩阵与引用检查、5.5 用户文件三方合并、5.7 批量/筛选、5.8 应用前快照与回滚、基线压缩前置条件（不执行压缩）。

交付：v2 算法与版本矩阵、`EmberTemplateMigrationRegistry` + 字体迁移器与共享规则、`template.json.migrations/userFiles` 生效、`TemplateChange.Id/ReasonCode`、快照与回执补齐、批量操作。

退出条件：AC02、AC05、AC06、AC07、AC09、AC10、AC13；H-01~04/06~08、M-01~09、U-01~04、C-02~07、B-08、R-01/02/04/06 通过；0.33 集成用例（临时工程模拟消费升级）通过。

依赖：0.32（manifest 与诊断必须先在部署侧落地，否则 v2 无法解释"为什么这次不报错"）。

### 9.3 0.34+（推迟项，不在本轮承诺）

- 基线压缩（删除受跟踪文件）。
- 升级向导（D2）。
- 用户文件重叠 hunk 的三选一 UI。
- 场景语义合并扩展到消费端。

### 9.4 与最初 M1/M2/M3 的对应

| 原计划 | 新归属 |
| --- | --- |
| M1（hashVersion + v2 + 基线 manifest + 诊断 + O==N + 计划失效） | 拆开：manifest/诊断/O==N/计划失效 → 0.32；hashVersion + v2 → 0.33 |
| M2（移动 + 迁移器 + 回执/快照） | 0.33 |
| M3（用户文件合并 + 批量/向导 + 压缩 + 后置检查） | 用户文件合并/批量 → 0.33；向导/压缩/hunk → 0.34+ |
| 新增 | 0.32 的封存结构检查（5.10），防复发 |

### 9.5 为什么这么切

- **v2 是唯一会造成全局误报的改动**，而它并非止血必需：双端 gitattributes 关掉类因，manifest 提供逐文件证明与修复；v2 只是让"未来有人手工改行尾"也不出事。把最高风险项单独放一个版本，出问题能整体回退。
- **manifest 必须和"部署侧写盘点"同一版本发布**：晚一版就多产出一批没有清单的基线，后补要面对历史数据；但它必须按 §5.2 防御旧框架留下的过期 manifest。
- **封存结构检查与版本拆分无关**，且能防止下一个"结构变化当 patch 发"的事故，所以放最早。
- 用户文件合并收益明确但实现最重，且依赖 0.32 的 `userFiles` 原件与约定，放 0.33；向导与压缩属于体验/运维，放到有人真的需要时再做。

---

## 10. 风险与缓解

| 风险 | 影响 | 缓解 |
| --- | --- | --- |
| hash 版本选错（拿 v2 值比 v1 记录） | 全工程误报不一致 | 单一入口 `EmberContentHash`；版本随值传递；混用即断言；H-05/H-07 用例；诊断报告始终打印版本 |
| manifest 被当作可信输入 | 篡改可让坏基线通过 | manifest 是"待校验输入"：先校验 `treeHash == record.contentHash`，再逐文件对副本；不自洽即拒绝 |
| 移动推断误判 | 本地内容被搬到错误路径 | 仅 GUID 相同且 O/N 两侧路径唯一才推断；GUID 复用视为作者错误并报错；迁移全程在暂存 + 快照 |
| 迁移器破坏本地内容 | 数据丢失 | 只在暂存执行；幂等；不得删非空目录；失败回滚；回执逐项可查；故障注入用例 |
| 字体迁移写 `.meta` 文本后 Unity 重排 | 应用后 hash 漂移 | 以文本方式最小修改；应用后重新校验；用例覆盖含 BOM/CRLF 的 meta |
| 批量操作误点 | 大范围覆盖 | 确认框给出数量与被删文件清单；回执；快照回退 |
| `template.json` 新字段在保存链丢失 | 声明静默消失 | 统一 `Clone`/拷贝点；R-05 用例；保存后自检声明数量 |
| 新旧框架混用（旧框架读新模板） | 字段被丢弃 | 依赖现有 `frameworkVersion` 兼容过滤；文档明确"读取方必须 ≥ 写入方" |
| UI 状态判定依赖事件，事件丢失 | 失效提示不出现 | 事件去抖 + 提交期 guard 兜底 + "重新校验"按钮 |
| 封存结构检查误拦（作者改了路径但属正当 patch） | 阻塞模板发布 | 只拦"路径集合/身份"变化；内容变化放行；首份清单不对比；提供 `--force` 等价的一次性确认并记录理由（S-01~04） |
| 版本切分导致行为不一致（0.32 与 0.33 混用） | 预览结果不同 | 0.32 不含 v2/迁移，行为是 0.31 的超集；0.33 只新增自动项；`preview.json` 记录框架版本与启用能力 |
| 范围膨胀（用户文件/向导） | 交付延迟 | 按 §9 版本切分；向导与压缩移到 0.34+ |

---

## 11. 验收映射（AC → 证据）

| AC | 证据 |
| --- | --- |
| AC01 | B-03/07 测试 + 诊断报告（首个差异 = csv，分类"仅行尾"）+ `baseline-repair.json` |
| AC02 | H-05/06/07 测试输出 + `preview.json` 中的 hashVersion |
| AC03 | B-03/04/07 测试 + 修复前后树 hash |
| AC04 | C-01/C-09 测试 + `apply.json` 的自动决策条目 |
| AC05 | M-01/02/03 测试 + `migrations.json` |
| AC06 | M-04/05 测试 + 字体 GUID/userData 清单 |
| AC07 | U-01/02 测试 + 合并前后 hash |
| AC08 | P-01~03 测试 + `apply.json` 的拒绝原因 |
| AC09 | R-01/02 测试 + 回执目录清单 |
| AC10 | 全量相关 EditMode 输出 + Unity 编译/域重载记录 |
| AC11 | 每个错误码至少一个用例断言其码与附加信息：0.32 覆盖 EMB-2101/2102/2103/2104/2107/2112/2113（B-06、P-03、S-01 等）；EMB-2105/2106/2108/2109/2110/2111 随 0.33 用例 |
| AC12 | S-01~04 测试 + 封存按钮的阻断提示截图 |
| AC13 | H-01~04 测试；同一棵树 LF/CRLF 落盘的 hash 相等 |

---

## 12. 未决与不在本轮范围

1. **消费端检验不执行（用户 2026-12-12 明确）**：本轮只需升级框架本身，不做真实消费项目验收，也不要求 Windward 回滚或重演。验证改为框架侧编译 + 相关 EditMode 集成用例（在临时工程目录内模拟"部署 → 升级"）。若将来需要真实升级演练，另行安排、不属本任务完成条件。
2. **场景语义合并**：保持开发端现状，不扩展到消费端补丁。
3. **已决定推迟到 0.34+**：基线压缩、升级向导、用户文件重叠 hunk 的三选一 UI。
4. **`generatedFiles` / `seededFiles` 的边界**：本轮定为 `generatedFiles = EmberGenerated/**`、`seededFiles = EmberSceneMapping / EmberDebugConfig / EmberPerformanceConfig`；其余 `Ember/Editor/SOs/**` 与 Build Profiles 暂不归类，等第二个真实案例再定（避免猜错后要改语义）。
5. **迁移声明格式**：0.32/0.33 只实现注册表 + 内置字体迁移器；`template.json.migrations` 的字段在 0.33 只做"读 + 校验"，暂不承诺作者可用（等第二个真实结构变化再定稿）。

---

## 13. 建议与方案调整（修订 2）

> 本节记录 2026-12-12 讨论后对 §1–§12 的调整，§9 已按此重写。

### 13.1 拆成两个发布版本（最重要）

原方案把 `hashVersion` + v2 与"止血"放在同一批。调整理由：

- 本次事故的**类因**是基线字节受 Git 检出转换，双端 `.gitattributes` 即可关掉；v2 只解决"未来有人手工改行尾/项目缺属性"。
- v2 是全部改动里**唯一会造成全局误报**的一项（一处版本选错，全工程报不一致），而且一旦发出，回退需要同时回退已写入的分类值。
- 拆开后 0.32 是"0.31 的超集"：只新增文件与字段、只减少提问、不改任何已存 hash 的语义。出问题时消费端退回 0.31.0 仍能读旧基线（§7.3 第 5 条）。

结果：0.32「可诊断」→ 0.33「可迁移」→ 0.34+ 体验项。

### 13.2 把结构变化检查前移到封存（新增 §5.10）

这次最本质的教训不是"消费端合并不了"，而是**改了路径与身份的变化被当作 patch 发布**。消费端再智能也只能事后收拾。封存时写 `seal-manifest.json`，下次 Bump 对比路径与身份，patch 位出现结构变化且无声明即阻断（EMB-2113）。成本近乎为零，收益是防止下一轮同类事故。

### 13.3 新增 `seededFiles` 第三类（§5.11）

`EmberSceneMapping`、`EmberDebugConfig`、`EmberPerformanceConfig` 用 `generatedFiles` 语义不对（它们不可再生），用 `userFiles` 又要合并（不值得）。`seededFiles` = "首次部署写入种子，之后归项目，升级一律保留本地、不提示"。加上 `generatedFiles`，本次 15 个残余冲突里 11 个变成零询问，只剩 `GamePages.User.cs` 需要真正决策。

### 13.4 收缩范围（省掉的工作）

| 项 | 原计划 | 调整后 | 理由 |
| --- | --- | --- | --- |
| O==N 身份漂移 | 0.32 就做"必要时采用模板身份"（需 GUID 索引） | 0.32 只做"永远保留本地"；采用身份 + 引用检查放 0.33 | 保留本地不改变现状，零风险；省掉跨 Assets/Packages 的引用索引 |
| 迁移声明 | M2 实现 `template.json.migrations` 全链路 | 0.32/0.33 只上"注册表 + 字体内置迁移"，声明只读+校验 | 现在只有一个真实案例，声明格式是投机 |
| UI | 分组 + 批量 + 向导 | 0.32 只做失效/诊断/分栏；批量放 0.33；向导 0.34+ | 用户痛点主要在"看不见"和"被挡住" |
| 用户文件 | 0.32 做三方合并 | 0.33 做"干净合并 + 重叠阻断"；hunk 三选一 0.34+ | 依赖 `userFiles` 原件与约定先落地 |
| 基线压缩 | 下个 minor | 0.34+，外场跑满两个版本再评估 | 删除受跟踪文件不可逆 |

### 13.5 集成用例剧本（0.33 退出条件，临时工程内）

用户已确认**不做真实消费端检验**；下列四个场景改为框架内 EditMode 集成用例（沿用 `EmberTemplatePatchEditTests` 的临时目录风格），在临时工程里模拟"部署 → 升级"：

1. **全新部署** → 生成 `baseline.json`、`.gitattributes`，记录 `hashVersion` 正确。
2. **无本地改动升级** → 0 冲突、0 询问、0 人工决策。
3. **有本地改动升级**（改页面 + 加字体 + 改 `GamePages.User.cs`）→ 只问真正双方修改；字体与配置零询问。
4. **事故复现** → 把基线 `.csv` 改回 CRLF → 诊断定位到该文件、分类"仅行尾"、一键修复后 hash 等于记录（AC01 的验收动作）。

### 13.6 门禁提醒

消费补丁与开发端父模板同步共用同一个分类器。0.32/0.33 里任何分类或 hash 改动，必须先让 `EmberTemplateSyncPlanEditTests`、`EmberTemplateLoadCommitEditTests`、`EmberTemplatePatchEditTests` 全绿再谈发版；这条链路没有消费端能替你发现问题。

### 13.7 如果只能做一件事

做**诊断**：错误码 + 期望/实际 hash + 首个差异文件 + 只读诊断 API。本次事故的绝大部分时间花在"不知道哪里不对"，而不是"修不了"。0.32 的第一批提交就应该是它。
