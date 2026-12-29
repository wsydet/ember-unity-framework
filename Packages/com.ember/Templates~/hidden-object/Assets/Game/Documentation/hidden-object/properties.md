# 属性制作与消费 API

物品的属性集合是寻物规则的数据来源。相同属性可以赋给不同种类的物品；任务判断完整组合，不能把某一张例图当作唯一答案。`HiddenObjectItem.PropertyIds` 与旧 `Tags` 读取同一份赋值，`HasProperty(id)` 与 `HasTag(id)` 等价。分组用于组织和显式相似干扰，不隐含互斥、继承或自动识图。

## 制作主流程

1. 打开寻物制作中心，在物品库切到“属性与赋予”。旧目录先预览，再明确迁移当前草稿。创建属性只需名称，可选组、说明、图标与最多4个教学例子；默认生成稳定ID。高级区可在首次创建时自定义ID，以后改名称不改ID。
2. 切回浏览，通过搜索、Ctrl/Shift与全选可见选物品。右侧按属性勾选，混合标记表示部分已具备；`+` / `−` 只增删该属性，保留其他赋值，支持Undo。分组和属性同名时，选择器与玩家规则共用消歧标签：属性重名先带组名，仍有碰撞则使用完整目录按Ordinal ID排序的可读序号。序号不是存档ID，随本次Plan冻结。
3. 在关卡任务勾选属性，选择全部满足、任一满足或不具备所选任一属性，再添加任务。更复杂的嵌套、指定物品兼容和有意重叠放在高级条件区。匹配、交集、未来任务与纯干扰沿同一Ember条件引擎；“部分叶要求符合（含否定）”只表示不匹配物品满足了某些带否定作用域的叶要求，不保证满足某个完整OR分支。
4. 检查完整玩家规则、匹配种类、供给和布局后保存草稿。制作中心只具名保存物品库、当前关卡与章节，不代保存引用的图标或效果等第四份资产。

否定采用封闭集合语义：未赋予即不具备。制作者须完整标注参与出题的属性。不要用“没标蓝色”冒充真实图片非蓝，也不要把“教学例子”理解成全部答案。

删除属性前，制作中心每次重新读取准确同物品库的源内存、关卡磁盘、当前草稿和其他活动同源窗口的物品赋值/条件，包含NOT中的引用；引用仍在就定位并拒绝。当前源也受保护：先移除引用并保存，再删除定义，不能靠当前草稿暂时不引用绕过旧源。索引上限1024关卡/32768条件节点，超出时具名拒绝，不猜作无引用。Runtime API不自行扫描AssetDatabase，见下方调用方责任。

## 运行时公开合同

实现位于 `Assets/Game/Module/HiddenObject/Runtime/`，程序集 `Game.HiddenObject.Runtime`。纯数据消费样例位于 `Samples/ConsumerProperties/`，独立 `Game.HiddenObject.ConsumerProperties` 引用Runtime、Ember.Core.Runtime和Ember.Basic.Runtime。样例只创建调用方拥有的非持久化数据，使用苹果/气球解释同一规则的两个正确ID，以及圆盘/丝带的部分符合；没有导入新美术，也没有认证可玩几何，不能直接实例化为正式关卡。

| API | 行为与失败边界 |
| --- | --- |
| `HiddenObjectTagDefinition(string id, string displayName, string groupId="", string description="", Sprite icon=null, string[] exampleItemIds=null, string exampleNote="")` | 完整属性元数据输入，复制例子数组。旧 `(id, HiddenObjectTagCategory)` 构造保持兼容。 |
| `HiddenObjectPropertyGroupDefinition(string id, string displayName, string description="", bool useForSimilarity=false)` | 组名与说明；相似用途须显式开启。 |
| `catalog.MigrateLegacyProperties()` | 显式schema0→1，保留旧ID/赋值/分类mask实际状态；schema1验证后幂等，未知schema写前拒绝。读取不会自动迁移。 |
| `catalog.ValidatePropertyConfiguration()` | 检查定义、组、例子、赋值和兼容Tags投影，无保存副作用。 |
| `RegisterProperty(definition)` / `RegisterPropertyGroup(definition)` | 注册前完整验证，重复或未知引用具名失败。 |
| `UpdatePropertyMetadata(definition)` / `UpdatePropertyGroup(definition)` | ID必须已存在。传入完整的新元数据；省略可选值会清空相应字段。属性更新保留旧兼容category，组更新保留旧分类身份。改名时复制要保留的组、图标、说明和例子。 |
| `AddItemProperties(IEnumerable<string> itemIds, IEnumerable<string> propertyIds)` | 增量批量赋予；已有值不重复，保留其他值。 |
| `RemoveItemProperties(IEnumerable<string> itemIds, IEnumerable<string> propertyIds)` | 增量批量移除；不触碰其他值。 |
| `SetItemProperties(string itemId, IEnumerable<string> propertyIds)` | 明确替换该物品的完整集合。以上三方法整批验证后才写入，未知最后一项或冻结物品使整批不变。 |
| `RemoveProperty(string id, IEnumerable<HiddenObjectLevel> referencingLevels)` | 拒绝本目录物品和给定同Catalog引用的关卡条件引用。调用方须提供完整引用快照；null拒绝，空集合表示调用方已证明没有关卡引用。草稿/源Catalog不同引用时须由上层准确桥接身份，不能把Runtime函数当全项目索引。 |
| `RemovePropertyGroup(string id)` | 组仍被本目录属性定义引用时拒绝；先显式改组。 |
| `GetPropertyLabels()` / `GetPropertyGroupLabels()` | 返回只读ID→可读标签映射，用于消费选择器消歧，不改ID或匹配。 |
| `HiddenObjectPropertyConditions.Has(id)` / `All(params expressions)` / `Any(params expressions)` / `Not(expression)` / `Copy(expression)` | 只合成旧tag/and/or/not表达式，按路径分配唯一节点ID、复制输入，沿原64节点/8层预算；求值仍由现有条件计划执行。 |

上限为256属性、32组、每物品64个不同属性，ID/名称128字、说明与例子说明512字、最多4个不同且已登记的例子ID。使用Ordinal区分ID大小写。Runtime不自动Undo、保存或修改已冻结Plan。schema1调用旧 `Configure(items,tags)` 或 `ConfigureTagCategories(...)` 会在写前具名拒绝，避免旧setter抹掉新元数据；schema0旧有效调用保持。

```csharp
// 纯数据样例已经包含完整创建与增量赋予过程；调用者负责释放。
var catalog = Game.HiddenObject.Samples.HiddenObjectPropertyLesson.CreateExample();
var condition = Game.HiddenObject.Samples.HiddenObjectPropertyLesson.RedAndRound();
var rule = HiddenObjectPlan.Conditions(catalog).Compile(condition);
// rule.Evaluate(catalog.Items[0])与Items[1]均为true，圆盘/丝带为false。
// 游戏自己的数据应提供真实Sprite与认证几何，再通过正常入口生成。
```

## 玩家展示与冻结

每个 `HiddenObjectTaskPlan.Presentation` 持有冻结 `Title`、`PlayerRule`、`Details`、可选 `Icon` 与所用属性元数据。`Explain(HiddenObjectItem)` 复用原计划的trace，返回可读规则、说明与可空真假；短路未求值项可为null。调用方应传该Plan中的冻结物品。

关前确认和玩法TaskItem共用该快照，完整规则保留括号与“不具备”；长文本可滚动，说明按钮展开说明及明确的教学例子。图标只取任务显式图标、单属性显式图标，或纯指定物品任务显式允许的指定Sprite。属性任务不搜索第一个匹配物品来显示答案图。

目录属性schema1、关卡schema4、旋转schema2、Plan算法5、角度随机流revision4与presentation schema是独立版本。属性/组/说明/例子/图标身份以长度编码进入新schema配置身份；元数据改变会使新生成的ContentHash变化，已冻结规则与匹配保持。图标/例子的导入依赖与原生资源指纹变化会使旧候选过期。制作中心保留资源基线，变化时先备份再明确采用；不会静默覆盖用户草稿或热改同Plan重试。

## 同文件关卡与展示资源

程序生成的资产可在同一文件保存多个关卡和物品库，主资产也可以是其他类型。构建从启用场景和 Resources 内的关卡、物品库、章节出发，按依赖路径收集其中全部关卡与物品库，排除 Editor 目录。指定物品图标按各关卡引用的物品库解析。任务、属性及示例共用的 Sprite 只登记一次。升级后重新构建 Player 即可，无需额外登记资产或修改纹理可读性。

制作中心的保存与冲突恢复沿用物品库、关卡、章节分文件的工作流。删除属性时同文件的多个关卡分别计入引用预算。若源物品库所在文件含多个物品库，磁盘副本无法唯一定位，制作中心会阻止删除。程序生成的复合资产请通过原制作流程维护。

单元、真实GUI、正式玩法、矩阵与保存的实际完成范围以本任务实施及独立验收记录为准，本文描述公开实现合同。
