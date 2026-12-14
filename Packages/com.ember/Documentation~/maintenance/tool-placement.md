# 编辑器工具归属与临时工具规范

适用于框架、base、玩法模板和安装 Ember 的消费项目，与具体活动模板无关。本规范补充[业务代码与资源目录规范](business-directory-layout.md)中菜单与工具的部分，只约束编辑器工具的**归属、位置和生命周期**；UI 制作、配表、场景等工具的内部行为仍按各自模块手册和[编码规范](coding-conventions.md)执行。

工具一旦注册菜单，菜单路径就成为字符串契约：校验器、验收脚本、Skill、文档和用户肌肉记忆都会引用它。改路径不是重命名文件，而是同一次改动更新所有引用。

## 三个判断轴

| 轴 | 决定 | 判断依据 |
| --- | --- | --- |
| A 归属 | 菜单根是什么 | 工具服务谁：框架/模板通用能力用 `Ember`，模板专属工具用正式显示名，消费端业务用项目名 |
| B 位置 | 代码放在哪个 Editor 程序集 | 谁维护这份代码：框架包、模板快照，还是消费端业务 |
| C 生命周期 | 工具还能活多久 | 在用、迁移中、已退役或一次性临时工具；四者处理方式不同 |

三个轴互相独立但不能互相矛盾：菜单根写 `Ember` 的代码却由消费端业务维护，或临时脚本长期留在 `Assets` 并注册菜单，都属于需要纠正的存量。

## A. 归属 = 菜单根

### 模板专属工具

顶栏取正式活动模板的 displayName，按所属模板、合法父链与模块状态控制。例如 `寻物游戏/寻物制作中心` 与 `寻物游戏/引导编辑器`。没有可见业务工具时不创建空菜单。项目自定义工具与 Unity 上下文菜单保持原归属。

### 通用工具用 `Ember/…`

框架能力和随模板部署到消费端的通用工具都使用 `Ember` 根，中心与常用入口直接放在根下，其余使用 `Ember/<分类>/<工具名>`。

- 正例：`Ember/数据工具/选择存储配置`、`Ember/数据工具/查看存储目录`（位于模板的 `Assets/Game/Module/Editor/PlayerDataSaveTools.cs`，随模板部署到消费端，归属仍是框架，根仍是 `Ember`）。
- 正例：`Ember/UI 工具/打开公共UI示例场景`、`Ember/UI 工具/柔光玻璃制作`（同样部署到消费端 Assets，仍用 `Ember` 根）。
- 正例：`Ember/项目中心`、`Ember/UI 开发中心`、`Ember/配置表中心`、`Ember/多语言中心`。

“代码在消费端 Assets”只说明部署方式，不改变归属；“只有本项目能用”才说明归属在项目，见下一节。

### 消费端业务工具用 `<项目名>/…`

只服务当前游戏业务、不随模板分发的工具，根节点是项目名：

- 项目名来自项目配置，不写死在代码或文档里。来源：`Application.productName`（Project Settings 的 Product Name）。
- 正例：消费项目 Product Name 为 `Windward` 时，业务工具是 `Windward/战斗/波次编辑器`、`Windward/关卡/触发器检查`。
- 框架开发仓库本身不新增 `<项目名>` 根的业务工具：开发仓库里的业务内容属于某个模板，按模板规则归活动模板显示名，通用工具归 `Ember/…`。

### 系统菜单例外

Unity 保留的顶级菜单（`GameObject`、`Assets`、`Component`、`Window`、`File`、`Edit`、`Help` 等）不能被占用为归属根，允许在其下加一层归属子节点：

| 形态 | 允许 | 示例 |
| --- | --- | --- |
| `<系统菜单>/Ember/…` | 是 | `GameObject/Ember/碰撞体显示/打开面板`、`Assets/Ember/批量重命名` |
| `<系统菜单>/<项目名>/…` | 是 | `GameObject/Windward/生成波次点` |
| `Assets/Create/Ember/…` | 是 | `Create` 是 Unity 保留子菜单，归属层顺延到第三段，如 `Assets/Create/Ember/UI/C# 实现数据` |
| `CONTEXT/<组件类型>/Ember/…` | 是 | 组件 Inspector 右键菜单必须先按组件类型分层 |
| `<系统菜单>/<其他词>/…` | 否 | `GameObject/Tools/…`、`Assets/Window/…` |
| `CONTEXT/<组件类型>/<工具名>`（无归属层） | 否 | 2026-12-13 前遗留的 `CONTEXT/Button/替换为 EUIButtonEx` 等已按本规则迁移 |

判断规则：**第一段是系统菜单时，归属层必须紧跟在 Unity 保留层级之后**——`GameObject`、`Assets` 等直接要求第二段是 `Ember` 或项目名；`Assets/Create`、`CONTEXT/<组件类型>` 这类 Unity 已占用第二段的，归属层顺延到下一段。系统菜单里的 `Ember` 子节点仍服从本规范的归属与生命周期规则，不能因为“在右键菜单里”就豁免。

### 禁止的根

- 裸 `Tools/…`：第三方插件自带菜单（如 `Tools/More Mountains/…`）保持原样、不改名，但框架和模板不得新增 `Tools` 根工具，也不把第三方菜单当作 Ember 工具入口。
- `CONTEXT/…` 直接挂业务工具：必须先有 `Ember` 或项目名归属层。
- `Burner/…`：历史产品前缀，不再使用；遗留代码按迁移规则处理。
- `Window/…`：只允许第三方插件自身入口（如 `Window/UniTask Tracker`，随包 vendor，不改动），Ember 工具不放 `Window` 根。

历史入口按[迁移规则](#迁移与退役规则)处理，不新增同类入口。

## B. 位置 = 维护方

| 工具类型 | 代码位置 | 菜单根 | 说明 |
| --- | --- | --- | --- |
| 框架工具 | `Packages/com.ember/<子系统>/Editor/` 独立 Editor 程序集 | `Ember/…` | 不依赖具体模板业务类型 |
| 模板部署工具 | 模板的 `Assets`（在开发项目中编辑，经项目中心保存） | `Ember/…` | 仅通用工具，专属工具归正式活动模板显示名 |
| 消费端工具 | `Assets/Game/Module/<模块>/Editor/`；UI 编辑工具放 `Assets/Game/UI/Editor/<模块>/` | `<项目名>/…` | 不随模板分发 |

- 不接受“菜单根和代码归属不一致”的**新增**工具：`Ember` 根的工具不能只存在于消费端业务模块，`<项目名>` 根的工具不能来自框架包。
- 模板工具的可显示范围按[模板专属工具可见性](business-directory-layout.md#模板专属编辑器工具的可见性与入口)判断，只在该模板体系（含合法派生模板）激活时显示；隐藏优先于置灰。
- 发现存量不一致时**先列清单，不直接移动文件**：模板快照、`ParentSnapshot~`、父模板同步和消费端已部署副本都依赖当前路径与 GUID。清单记录文件、当前菜单根、建议归属、是否模板部署、是否退役，迁移方案单独确认后执行。

## C. 生命周期

### 退役：删除，而不是置灰

退役一个工具时，**同一次改动**删除全部四类残留：

1. 菜单注册（`[MenuItem]` 或 `EmberConditionalMenu.Register`）；
2. 启动方法/窗口打开入口及其专用的辅助代码；
3. 置灰校验器（`[MenuItem(path, true)]` 方法）；
4. 文档、Skill、验收脚本和校验器中的路径引用。

不得保留 `MenuItem(path, true)` 永久置灰的“假入口”：它对用户是死链，对 grep 是噪音，还会被误当作“暂不可用”而反复排查。需要短暂保留过渡期时，只能双注册旧新路径并写明移除期限，不得变成永久别名。

- 正例（历史记录）：`007 DuplicateFinderEditor` 与 `009 UnusedScriptFinderEditor` 已整套删除，测试清单同步改为“已删除”，不残留置灰入口。
- 正例（2026-12-13 处理）：`Ember/Tool/批量清理脚本未使用引用` 曾用恒 `false` 的校验器永久置灰。该条目连同校验器、启动方法、Roslyn 互操作代码和测试清单条目一起删除，Unity 侧确认菜单不存在。`Basic/Editor/Roslyn~` 下已无代码引用的 DLL 保留原文件，待可删除文件时清理，不构成入口。

### 临时工具

对话或任务专用的脚本不进入产品目录，也不注册菜单：

| 场景 | 位置 | 规则 |
| --- | --- | --- |
| 不需要编译的脚本、批处理、一次性探针 | `.utmp/ember-workflow/<task-id>/tools/` | 默认不注册菜单；收束时随任务目录删除，并在 handoff 记录位置与清理状态 |
| 跨任务长期使用的工具 | `.utmp/mcp/` 等共享位置 | 只有确认跨任务复用才放这里，并在文档登记用途 |
| 必须编译的临时 Editor 脚本 | `Assets/Game/Development/<项目>/Temp/<task-id>/` | 放在产品代码之外，禁止被产品代码或 Prefab 引用；收束时同删 |

临时工具不得因为“编译一次就要用”而进入 `Assets/Game/Module`、`Assets/Game/UI`，也不得为了验证方便注册 `Ember/…` 菜单。收束检查包含“临时工具已删、无 Temp 菜单残留”。

### 路径是字符串契约

菜单路径集中为常量，改路径时同一改动更新所有引用：

- 已采用常量的示例：`EmberFsmBlueprintAccess.MenuPath`、`EmberRoomGraphService.MenuPath`、`GuideEditorMenu.MENU_PATH`、`PlayerEditorAccess.MENU_PATH`。
- 同一次改动需要覆盖：`[MenuItem]` 与 `EmberConditionalMenu.Register` 调用、置灰校验器、校验器白名单、验收脚本、Skill、文档与测试清单。
- 用 `grep` 证明旧路径无残留（历史记录可保留并标注“历史”），再请求编译与实际点开菜单验证。

## 迁移与退役规则

1. **只改命名空间与必要文件位置，不改行为。** 迁移菜单根或文件位置时，窗口标题、参数、数据路径和用户操作结果保持原样；GUID 与 `.meta` 必须保留。
2. **先列清单再动手。** 存量清单至少包含：文件、当前菜单根、建议归属、是否模板部署、是否退役、建议动作。归属有争议的先问，不自行判定移动。
3. **模板内容先改项目 Assets。** 模板里的工具在开发项目 `Assets` 修改，经项目中心保存；不直接改 `Templates~`、`ParentSnapshot~`，不在本次改动里顺手 Bump 或部署。
4. **消费端最后可见。** 框架与模板的改动要经过保存、发布、消费端升级才真正更新到消费项目；本地验证不代表消费端已生效。
5. **退役与迁移分开做。** 迁移一个工具和删除一个工具不混在同一次提交里，避免 diff 无法说明“是搬家还是删功能”。
6. **过渡期最短。** 必须兼容旧路径时，双注册 + 移除期限 + 文档登记，到期删除；不做永久别名。

## 校验器

框架 Editor 程序集的 `Basic/Editor/EmberMenuPlacementValidator.cs` 参考 `EmberCodeValidator` 的挂载方式，检查存量与新增菜单：

- **扫描范围**：`[MenuItem(…)]` 与 `EmberConditionalMenu.Register(…)` 的路径参数。字符串字面量直接判定；参数是标识符时，代入**同文件** `const string` 的取值；跨文件常量、拼接、`nameof` 等表达式无法静态解析，编译后汇总一条提示要求人工核对。测试目录（`/Tests/` 等）跳过，测试夹具里的变量不参与判定。
- **白名单**：业务脚本（Assets/Game）顶栏允许正式活动模板显示名，其他允许`Ember`、`Application.productName`、`<系统菜单>/Ember/…`、`<系统菜单>/<项目名>/…`、`Assets/Create/Ember/…`、`CONTEXT/<组件类型>/Ember/…`。
- **告警级别**：warning，先不 error。输出路径、文件与行号，例如 `Tools/Ember/foo` 报“根 `Tools` 不是归属根，应改为 `Ember/…` 或当前项目名”。
- **项目名来源**：读取 `Application.productName`，不在代码里写死项目名；读取为空时不启用项目名白名单。
- **运行时机**：编译完成后自动扫描（`CompilationPipeline.compilationFinished`）；手动入口 `Ember/调试与诊断/校验菜单归属`，全部合规时弹一次通过提示。
- **噪音控制**：沿用 `EmberExcludedFolders`（`Assets/Plugins`、`Assets/ThirdParty`、`TextMesh Pro`、包内 `UniTask`），并跳过模板 `ParentSnapshot~`、`AISkills~`、`Documentation~`、`Dependencies~`、`Roslyn~` 与测试目录；同一路径只报一次；自动扫描在 0 违规且 0 未解析时保持静默。
- **关闭方式**：`Ember/调试与诊断/菜单归属自动校验开关` 切换编译后自动扫描（EditorPrefs `Ember.MenuPlacement.ValidateOnCompile`），关闭后手动入口仍可用；`ExcludedFolders.json` 可排除目录。

## 相关规范

[AI 分阶段开发与跨对话交接](ai-workflow.md)约定临时任务目录与收束清理；[业务代码与资源目录规范](business-directory-layout.md)约定业务代码与模板工具的目录和可见性；[编码规范](coding-conventions.md)约定 Editor 程序集隔离；[通用术语字典](glossary.md)解释模式、模板与工具相关用语。
