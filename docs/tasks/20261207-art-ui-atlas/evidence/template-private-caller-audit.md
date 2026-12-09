# 全八模板迁移私有调用方补扫 R1

2026-12-08，只读模板Assets；不读取/修改当前活动工程Assets，不调用Unity，不生成正式Preview token。R2不消费/隔离/Player。主实施正在platformer Save，本轮文件读取不是事务一致快照，不能作为最终版本验收。update_running_summary工具缺失。

## 映射与覆盖方法

产物：[完整命中JSON](template-private-caller-audit.json)。原只读脚本随[完整归档](../archive.md)保留于工作流`evidence/template-private-caller-audit.cjs`；若需重跑历史方法，先将包内工作流目录还原到项目根`.utmp/ember-workflow/20261207-art-ui-atlas/`，保留其三个迁移预览输入，再从项目根运行脚本。它仅写本任务evidence，不修改模板。当前最终结论以独立第2轮验收及最新证据为准，本页保留补扫时历史状态。

旧→新映射来自`overlay-migration-preview.json`、`base-sample-migration-preview.json`、`settings-private-sample-migration-preview.json`，再按GUID查当前base0.13.5实际meta路径确定**最终目标**。因此没有采用已作废的Settings_CloseBackgroundIncrement中间改名方案。共17项：OverlayGradient一项、Sample Prefab十五项、候选私有CloseBackground图片一项。

对八个模板Assets所有CS/MD/JSON/CSV/TSV/TXT/BUI/asset/prefab/unity/XML/YAML/bytes可识别文本扫描：完整Assets路径、去Assets前缀路径、去Resources根与扩展名地址；支持UTF8和BOM UTF16。另以OverlayGradient单独token补查脚本/文档等，防其拆根拼接被精确地址漏掉。meta不作字符串调用方；二进制/不支持编码不冒充已解析，没有断言任意拼接/反射/外部源都不存在。ParentSnapshot仅用于比较归属，不作为活动内容重复计数。

本轮读取manifest：

| 模板 | 读取版本 | parentVersion | 旧精确地址行数 | 说明 |
|---|---|---|---:|---|
| base | 0.13.5 | 无 | 0 | 新维护来源 |
| source3d-2p5d | 0.7.5 | 0.13.5 | 0 | 已读投影无旧地址命中 |
| ui-game | 0.3.6 | 0.13.5 | 0 | 已读投影无旧地址命中 |
| visual-novel | 0.23.4 | 0.13.5 | 0 | 已读投影无旧地址命中 |
| hidden-object | 0.1.1 | 0.3.2 | 10 | 9条GamePages，1条公共runtime |
| platformer-2d | 0.14.2 | 0.13.2 | 1 | 公共runtime；GamePages已在当前模板投影更新，本轮Save并发，最终manifest需回读 |
| topdown-2d | 0.2.2 | 0.13.2 | 10 | 9条GamePages，1条公共runtime |
| lane-defense-2d | 0.2.2 | 0.13.2 | 10 | 9条GamePages，1条公共runtime |

## 逐类实际命中与处理

### 真实消费者：公共runtime，将由父传播

HO、platformer、topdown、lane四模板均有同一命中：

```text
Game/UI/Runtime/Module/UIFoundation/EUISoftGlassExtensionExamplePage.cs:32
_prefab=EmberResourceManager.Instance.LoadAssetHandle<GameObject>(
    "UI/Module/UIFoundation/Prefabs/EUISoftGlassExtensionExampleItem");
```

这是真实动态加载，不是示意。迁移目标为`Assets/GameResource/Samples/UIFoundation/SoftGlass/Prefabs/EUISoftGlassExtensionExampleItem.prefab`，GUID `4fe620d1280b46b46806bbbd63a1460c`。四份源码与各自ParentSnapshot同路径**原始字节完全相同**，故不是模板自有覆盖，应该随父新版（HO经ui-game链）获得已实现Sample直接引用/宿主适配。

这里没有按“公共UIFoundation文件一律排除”静默漏检；已保留命中JSON，分类为`unmodified_public_runtime_parent_propagation`。实施不要KeepChild旧文件；正式父Preview若不同于预计（出现子修改、冲突或父未含修复）重新核，不照表强接受。

父传播完成后精确旧地址必须消失；只移动Prefab而保留此加载调用会导致示例Item失效。不存在需要在四模板各自手工写四份相同Provider的证据。

### GamePages：排除私有调用计数，必须中心处理

HO、topdown、lane每个9条命中位于`Game/UI/GamePages.User.cs`，每行与对应GUID、旧新地址在JSON逐条保存。包括Ownership、LibraryPreview/Popup、ExpandedLibrary、DynamicList、BuiCandidateDynamicList/Main、SoftGlassShowcase/ExtensionExample页面注册。

排除理由：它们是已单独安排的EUI中心注册更新，不是未知私有资源加载。**排除不表示无需修复**。topdown保HUD、lane保三个玩法页面、HO保自身业务页面，通过中心更新Sample路径，不能全文件AcceptParent丢自有注册。platformer在本轮读取投影已是Sample新路径，仍以本次正式Save/Bump完成结果确认。

### 公共Builder

脚本仅在`Game/UI/Editor/UIFoundation`文件与本模板旧ParentSnapshot相同或与当前base相同时，才允许分类为父传播排除；不按目录名掩盖自有修改。**本轮17条精确映射未命中任何此类Builder**；过去固定根和构造Prefab名属于较宽规则适配，已由base作者工具修复/父传播安排承接，不在本次扩大调查。

### OverlayGradient：没有旧地址消费者命中

精确旧`UI/Common/Atlas/OverlayGradient`及完整资产路径在八模板可扫描文本中均零命中。扩大OverlayGradient token后仅四条命中：base/source3d/ui-game/VN各自`Game/Documentation/base/art-and-atlas.md:5`，内容说明“OverlayGradient属于独立Backdrop组”，没有旧路径，不需改。

这是现有策略说明，不是运行消费者或待迁移示意。其新资产路径由GUID核为`GameResource/Resources/UI/Common/Atlas/Backdrop/OverlayGradient.png`。静态Prefab/场景的GUID引用不因Move需要改字符串，不能把未搜到文件名误报资源无用。

### 私有模块/表/配置/BUI/文档

本轮映射下没有发现额外`review_private`或`documentation_review`精确旧地址命中。没有可据此新增的模块私有适配清单；不编造待修改调用方，不重开既有VN/HO导入规则调查。二进制表、外部制作目录/源项目、持久存档及任意拆串表达式仍不在“零命中证明”范围，保迁移人工项。

## 主实施下一步最小动作

1. 继续原正式保存/父同步顺序，不为此次补扫切换当前Unity或重跑已完成事务。
2. 三个尚未接受base0.13.5的模板，以及HO的ui-game父链完成后，重跑此脚本并读**新manifest/新内容**；公共runtime旧地址应零，GamePages按中心生成结果零。
3. 全部模板最终静态GUID唯一性与旧地址复扫（不合并各模板/ParentSnapshot合法同GUID），与本轮实际版本/hash绑定。编译/域重载与相关用例由主实施按R2完成，补扫本身不替代验收。

本文件是只读完整性检查结果，不声明四个待传播分支已经完成，也不把并发读取时platformer旧版本当作Save失败。

## 实施最终重跑（2026-12-08）
全部八模板正式传播后已重跑同脚本，JSON绑定最终manifest：八份精确旧地址hits均0，review_private/documentation_review均0；OverlayGradient裸词仅规范文档说明，不是旧加载地址。该结果不证明外部二进制/拼接地址不存在，人工边界保持。
