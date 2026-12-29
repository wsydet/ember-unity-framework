# Ember 0.28.0 发布说明

2026-11-22，Asia/Shanghai。发布标识 **v0.28.0**，基线为已发布 v0.27.0。包为 `com.ember 0.28.0`，Unity 验证基线为 Windows Editor 6000.5.4f1；第三方依赖保持上一版声明。

本版正式内容经原开发验收及七模板 A2 独立验收通过。发布身份以远端 `origin/main` 与 annotated `v0.28.0` 的 peeled commit 一致为准；本文随 tag 封存，不单凭文档断言远端推送成功。精确提交、tag 对象/peeled、推送与最终保护回执由主对话汇入发布收尾索引（原路径 `../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/release-review/index.md`），完整工作流保存在full-workflow.zip（原路径 `../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/full-workflow.zip`）。两个最终归档由主对话在发布后生成，原冻结效果包保持不变。

## 新增与维护

- **UI 功能开放与红点**：FeatureGate 提供条件配表、只读业务数据/变化流、查询观察、可选 Module 与 EUI 展示/点击绑定；通用 RedDot 提供实例 Host、贡献标识、真实计数、独立标记及可注入来源/聚合/呈现策略，支持可选 FeatureGate 组合。保留旧 base 接口与 GUID，不新增必备 Manager。
- **视口、背景与页面骨架**：统一全屏底座、设备安全区及设计宽高比内容区；页面显式接管、Popup 继承/关闭恢复，保留业务上下文。支持透明/实色/图片/同场景 Backdrop/自定义外围，等待或失败时保留不透明保证。外围使用完整硬矩形覆盖，普通圆角保留原透明角；URP 采样排除前景保证层。
- **GM 输入与字体**：七模板继承 76×76 正圆入口；默认 SoftGlass 右键与长按切换同一收藏 HUD，短按保持控制中心。新增可选 Alibaba PuHuiTi 3.0 皮肤5：Body/Special=Regular55、Title=SemiBold75，RegularL3作扩展字补充，源 TTF、完整许可、实际 TMP/材质/Atlas 与项目可写副本随包交付。原默认、固定皮肤、手动文字及特殊材质保持。
- **正式模板目录事务**：Windows 正式 Save/Apply/Load 在写前选择共同目录保留与差异文件提交，保留既有 guard、raw复核、逻辑组顺序及逆序回滚。Load 显式 opt-in、严格技能 restage、五根投影/metadata 校验、caller Recovery 保留及短 AutoRefresh 成对保护。消费者 Deploy/Patch 和独立 Skill 默认策略不扩展；不通过强关目录句柄或失败后隐式换策略规避拒绝。
- **可追溯技能包**：构建器从已提交 Git blob 读取原始字节，二进制不作换行转换；13 个公共技能正式分发。新增 `ember-ui-feature-bind` 最低 **0.28.0** 且必须具备真实 `ui-feature-bind-v1` API，旧 v0.27.0 不视为具备能力。

用法见[视口背景](../../Packages/com.ember/Documentation~/ui/viewport-background.md)、[FeatureGate](../../Packages/com.ember/Documentation~/manual/ui-feature-gate.md)、[RedDot](../../Packages/com.ember/Documentation~/manual/ui-red-dot.md)、[字体皮肤](../../Packages/com.ember/Documentation~/manual/font-skins.md)及[技能维护](../../Packages/com.ember/Documentation~/maintenance/ai-skills.md)。

## 正式七模板

下表每项 actual、contentHash 与 versionedContentHash 相同。全部声明兼容框架0.28.0；六子 parent 为 base0.13.0，parentContentHash 与实际950文件 ParentSnapshot 均为 `6a2c3543fc345659529e4d905bd86b92`。

| 模板 | 版本 | 封存内容 hash | Assets 文件 |
| --- | --- | --- | ---: |
| base | 0.13.0 | 6a2c3543fc345659529e4d905bd86b92 | 950 |
| lane-defense-2d | 0.2.0 | 354109259f1fee3f7227f1d824e7cfad | 1044 |
| platformer-2d | 0.14.0 | fb189ed0eb513f80b0ed9c2171908d2c | 2204 |
| source3d-2p5d | 0.7.0 | c5c395fa954c27fde0f16be8f51452a5 | 1015 |
| topdown-2d | 0.2.0 | 7a9afaa2ee5174bec81627de0449a769 | 1312 |
| ui-game | 0.3.0 | 849960b557b2f95977f7346b50baff2f | 1004 |
| visual-novel | 0.23.0 | d6ed2661414f530782510600edcb81de | 1877 |

正式 Save、显式 Bump、父同步与最终 base Load 均已完成；没有手改模板/hash。base95项、六子22自有+22继承差异原位处理；139份原Prefab meta逐SHA保持，687项适用原Variant来源关系保持，14个GM及meta同sealed base。库44定义/slots一致，正式API current、Validate=[]、精确 Match(Standard,content-root)=0。各子保留SceneUI投影、Item宿主、设置页、小说黑场及默认字体特化。

发布声明：[release-0.28.0.json](../../Packages/com.ember/Dependencies~/release-0.28.0.json)、[manifest-0.28.0.json](../../Packages/com.ember/Dependencies~/manifest-0.28.0.json)。manifest其余依赖和Registry沿用0.27.0，不是跨Unity版本的lock。

## 实际验证范围

各组分别保留原执行范围与历史，不累计重复用例为唯一总数，也不声称全项目重测：

| 组别 | 实际结果与边界 |
| --- | --- |
| FeatureGate | 原最终独立34/34 Editor、1/1真实EUI生命周期及原失败探针通过；共享依赖订阅/释放、A/B首次接入和重复更新有现场证据 |
| RedDot | 原独立103 Editor、4 PlayMode通过，原5失败探针与额外29组矩阵通过；不是外部消费项目或人工产品签收 |
| 技能换行 | 原实施/首轮44项与定向独立16项各按原记录；PS7/PS5.1真实Check、BOM/soft-hyphen/二进制与只读保护，未运行Linux/macOS |
| Viewport/GM/字体 | 原R2外围GPU/圆角/四尺寸、安全区与真实业务宿主；原增量独立33/33，横竖GM27状态/24射线及真实右键/长按/拖拽/取消等输入；不重开每个Page或所有Item |
| Save/Apply目录核心 | 原A1-R4精确35/35及两个生产Apply caller探针通过，锁/回滚/长路径/raw/Recovery覆盖；不能写原63全绿 |
| 正式Load | 原A1-R5精确10/10；真实source3d Load1015、最终base Load950及原lane Save有正式回执；内部Library夹具不冒充生产操作 |
| 最终A2 | 主动MCP编译/域重载、Shader和真实类型、精确能力9/9；七正式中心校验/父快照、15113正式文件、58411保护项及目录集合通过 |

最终A2本轮编译事件 start1795290765958 / finish1795290768917 / reload1795290777415；原生Console收尾0error/0warning，没有清Console抹除P1 fixture CS0436及此前Color/importer/缺字历史。运行程序集/17项目录事务冻结源码保持；P2只做文档、已提交技能源与不参与Unity编译的生成bundle，不另改已验收产品或模板。

技能包真实 sourceCommit 为 **`01e8e1a70ba2402f2d3f24c5fce33e5d3f362bc8`**，13技能/35文件；PS7和Windows PS5.1 `-Check` 均通过。PS5.1首次被脚本执行策略阻止，随后按维护文档只对该进程使用 `-ExecutionPolicy Bypass` 通过，未更改机器策略。index与HEAD共享二进制、字体配置、干净检出及bundle精确检查的原命令和回执进入最终归档。 候选index共享二进制/字体检查通过；二进制检查首轮仅在系统沙箱临时目录清理时报WinError145，全部数据项已通过，改用任务自有TMP/TEMP后完整命令返回0。Git空白检查唯一例外为按用户原字节保留的完整字体LICENSE（原CRLF/尾空格，22行）；其余候选通过，不为检查改写许可。

## 保留限制

1. **FONT02未修复**：Unity6000.5.4f1 Dynamic TMP ImportResult身份/元信息一致性warning仍可复现，具体内部engine字段未知。已列payload稳定、持久对象/引用/像素图完整，独立无seed U+20003冷L3实际font/atlas/mesh/material及切回/inactive通过。不能据此声称警告已消除、0.27同字节基线、整个原生payload相同或完整Player构建通过。旧DingTalk默认2对體/語的实际glyph index为0，新增skin5不等于修复旧默认；Novel原24旧失效组件依原范围保留。
2. **UIV-A03旧Volume引用未修复**：七候选`Assets/Settings/DefaultVolumeProfile.asset`有两个实际失效组件引用（OutlineVolumeComponent/OasisFogVolumeComponent），其资产/meta/对应GlobalSettings与v0.27.0逐字节相同。当前实际GraphicsSettings指根目录GlobalSettings→另一份DefaultVolumeProfile，不经过该旧链；未发现本轮UI直接引用、对应新Console或行为失败。9个null subobject槽中仅2个属于profile列表活跃引用，另7个为孤立旧对象。按Root明确范围决定不阻塞本轮UI不退化验收，不能称全历史资源零缺失或所有消费者无影响。
3. **P1-DIR-LEGACY-01旧默认patch限制**：原63 unique最新61通过、2个默认patch故障回滚失败；固定HEAD/current六调用有原基线恢复Move拒绝0x80070005，旧备份raw完整且错误保留。没有扩展默认patch目录持锁支持。DR4首轮25为21通过4fixture失败，随后受影响5项复验5/5，不能改成一次25全绿。
4. 没有全量测试、完整Player/发行构建、其它系统、外部消费升级或全部历史渲染资源审计。保留原始观察错误、隔离Store长路径失败与后续准确修正，不以当前Console或文档清空历史。

## 消费端与保护

已有项目通过 **Ember/UPM Manager** 升级框架并完成编译；包升级不会自动合并部署到Assets的旧模板。模板更新另走正式三方预览，保护项目定制。已有技能副本需显式更新并重载AI会话；旧tag和已安装副本不会因维护源变化自动更新。

149 fixture文件（9目录+9根meta）、四注册和Git可复现测试保持，正式七模板不收fixture。原DefaultLight/共享DingTalk草稿、EditorBuildSettings、QualitySettings、slnx精确原字节保留且不提交；Novel39/Topdown5用户文件、技能所有权、GM Prefs、GameView等保持。Git候选还排除Python缓存。原有剧情WAV和GamePages.cs.bak按历史来源保持；用户新增BOOM音频未导入/分发，不宣称包内完全没有任何音频或.bak。

三项前任务的开发、失败和验收历史分别保留：[功能开放](../tasks/20261120-ui-feature-gate/README.md)、[通用红点](../tasks/20261120-ui-red-dot/README.md)、[bundle换行](../tasks/20261120-skill-bundle-newlines/README.md)。本轮正式交付见[视口/背景任务](../tasks/20261120-ui-viewport-backdrop/README.md)。
