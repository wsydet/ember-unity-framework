# 独立验收终态：第2轮定向复验通过

2026-12-08；任务20261207-art-ui-atlas；同一独立验收代理 /root/art_atlas_acceptance；有效需求R2。原实施完成AAT-001返工后冻结，本轮只读核对实际源码、全8正式模板和Unity已加载状态。**AAT-001已关闭，AC01–AC07通过；框架0.30.0与全模板的可发布准备成立，尚未发布。** 第1轮失败原文及证据保留在本文后半，不静默改写历史。

## 第2轮逐AC终态

| AC | 终态 | 本轮结论及承接 |
|---|---|---|
| AC01 | 通过 | 承接第1轮已核调查/方案。新增归属决策补查S4/S5/S6制作来源及真实Runtime消费者，未把无精确命中作为删除依据。 |
| AC02 | 通过 | 直接核Preview新增scope全部候选反查：ATLAS_SOURCE_UNASSIGNED/MULTIPLE_GROUPS/GROUP_OUTSIDE_SCOPE明确阻断。3项相关用例原始job通过，含Sprite/非Sprite遗漏路径及只读校验。当前base真实Preview覆盖364文件，前后SHA相同；返回5目标、7成员、issues0。此前入口复用、保GUID/平台/有效成员契约继续成立。 |
| AC03 | 通过 | 独立从全TextureImporter.meta枚举候选，按目录GUID解析组并展开每个序列化Atlas packable；7模板7候选/5组/5Atlas，source3d9/6/6，漏归组、多归组、漏覆盖、多覆盖、非Sprite、重复GUID均0。正式hash重新通过MCP重算，8份均等content/sealed，graph=[]；正式Save/Bump/父同步回执及当前身份匹配。15Sample及两Runtime复用项边界保持。 |
| AC04 | 通过 | 原迁移重跑/回退协议保持；本轮Progress及SceneUI两图明确旧新Asset/Resources地址、GUID和原子迁移回执。独立核18个模板图片实例，源PNG与meta均逐字节等HEAD原路径，PPU/切片/平台参数未变。旧路径清除、唯一GUID、已知消费者保持，未知外部/拼接/存档地址仍人工项。 |
| AC05 | 通过（R2范围） | MCP实时state确认1796729504991→1796729511545编译完成、1796729517135域重载完成，idle/非updating；实际加载Resource.Editor MVID=2910871e-9b33-4c35-8ac8-9d3533e2c0a4。Console error0，原FeatureGate夹具CS0436警告1保留。原相关批次加本轮3测试证据有效；新Selection/SceneUI fresh repack回执均completed/packed=true，当前Selection加载spriteCount1，source3d快照序列化两正确packed Sprite；原四图集证据继续有效。本轮不新增打包/不重现崩溃。 |
| AC06 | 通过 | AAT-001原失败→原实施返工→本代理定向复验闭环完成。五项正式交付可读、版本及未发布状态准确；新地址/人工项、崩溃失败回执、现场恢复和本轮证据均保留。 |
| AC07 | 通过（可核范围） | HEAD仍cbc1354aecad970873ece66bed55cba1e19ac3bf，暂存diff空，BuildSettings diff空。本轮仅写验收资料，未Load/Save/Bump、改产品、清dirty、全局保存、消费/缓存操作或Git发布。151原路径逐当前SHA全同，无额外受保护文件损失迹象。 |

## AAT-001关闭依据

共享服务不再只扫描已登记组。实际模板内容分别处理：

- Checkmark保原路径/GUID，新增独立UIFoundationSelection组，正式EUIDynamicOptionRowItem仍直接持原GUID。7模板加source3d均验证到唯一覆盖。
- Progress从Atlas/BuiPilot保GUID移至StaticTexture/BuiPilot。S4 EmberPilot固定进度图制作来源可定位，未把它强加Selection，也未删除。完整新旧Resources地址已进入迁移及CMH交接，历史制作回执继续保存原执行路径。
- source3d增强反查发现的两张事件气泡移入独立EventBubbles组。EUIBaseBubbleItem的实际组件是UnityEngine.UI.Image，仍引用Build Bubble原GUID，属于SceneUI而非世界SpriteRenderer；Finish是同制作族保留项。两个PNG及meta和原HEAD完全相同，世界Sprite/字体边界未扩大。

本轮独立审计与实施脚本不同：不依赖图片扩展名白名单，从模板内全部TextureImporter元数据枚举，再解目录GUID和Atlas序列化成员。结果见[完整独立清单](evidence/acceptance-round2-inventory.json)，[可复跑只读脚本](evidence/acceptance-round2-inventory.cjs)。脚本仅写本任务证据，不加载或修改模板。

## 版本及当前状态

| 模板 | 已正式封存版本 | 父版本 |
|---|---|---|
| base | 0.13.6 | 根 |
| ui-game | 0.3.7 | base0.13.6 |
| visual-novel | 0.23.5 | base0.13.6 |
| hidden-object | 0.1.4 | ui-game0.3.7 |
| lane-defense-2d | 0.2.5 | base0.13.6 |
| platformer-2d | 0.14.5 | base0.13.6 |
| topdown-2d | 0.2.5 | base0.13.6 |
| source3d-2p5d | 0.7.7 | base0.13.6 |

当前正式编辑base0.13.6，FrameworkScene；八hash重算和graph、当前Preview、MCP state/custom-tools及成功回执见[实时只读证据](evidence/acceptance-round2-live.json)。正式操作历史不重放。

## 现场保护及已知限制

独立对返工前151文件清单逐当前SHA核对，151全部相同；BuildSettings无diff。两任务短暂存与原隔离项目均不存在；15自动新folder meta精确模拟/隔离/正式恢复后原meta已由151验证覆盖，未把夹具收进正式模板。[现场复核](evidence/acceptance-round2-protection.json)。

历史清理脚本的reparse数组位运算检查确实失败且为非终止错误，删除仍执行；**该检查不视为通过，删除前目录树无reparse这一点不能追溯认证。** 当前可核删除仅两份任务创建的精确短暂存，长期原备份仍在，151受保护文件当前SHA、正式模板hash及全局BuildSettings均正确，未发现额外工作区损失。因此记录为本次已结束操作的程序性缺陷，不作为当前交付未修复阻断；不能用此先例放宽以后递归清理的写前检查。

两次首次新图集Pack发生Unity原生崩溃，旧operation均saved/packed=false，不能改记成功。重启后的新预览/新operation成功回执分别为4221477d0cb0498d8b600f3d9e6cf06d与2b038354eb5c4119a26244d4b72a9bc2。已实际调用GetReceipt核当前持久结果，保留旧失败、不重放。根因未定；按用户指令不继续追查或再现。此结论证明当前候选已有成功打包结果，不承诺以后首次打包绝不再崩溃。

TMP Essentials仍为既有外部前置，不能据newExternal=0声称完全自包含。静态旧地址零命中仍不覆盖拼接/二进制/外部制作请求和存档。用户R2移出的消费/隔离Player表现、消费部署和Player构建均不适用，不记通过；包体/内存/draw call收益未测。未为只读验收再触发编译或重跑全部历史测试。

R01–R13在有效R2范围全部满足；旧R11消费/Player要求已由用户替代。无未关闭必需问题。后续主对话可归档收束，提交、技能bundle真实sourceCommit重建、推送/tag/发布和消费升级仍按用户另行安排；本轮验收不执行这些动作。

---

# 第1轮历史：未通过（已由上文第2轮闭环取代）


2026-12-08；任务20261207-art-ui-atlas；验收代理 /root/art_atlas_acceptance，独立上下文，未参与实施。有效基线 requirements.md R2；当前实施已冻结。结论：**未通过，需返工；尚不构成可发布候选。** 阻断问题 AAT-001。本轮不修产品、不保存/加载/Bump模板、不清dirty或全局SaveAssets，不创建副本。

## 逐项结果

| AC | 结果 | 独立核对与边界 |
|---|---|---|
| AC01 | 通过 | 已直接读取burner指定规范，实际文件计数65个spriteatlas；方案原始清单与源码定位记录开发及8模板原始0图集、Collector采集/地址规则、Resources与AssetDatabase差异，方案明确框架/base/玩法责任、大图、TMP与全Resources候选边界。原始0为历史基线事实，当前已4图集，不混同。 |
| AC02 | 失败 | 共享规则由中心、BUI/Maker、图片表、4 Builder及技能源实际调用；源码Apply重构计划/指纹、保GUID/平台/有效成员且定向保存，相关测试证据有效。独立MCP Preview核362文件及集合前后完全不变。但遗漏归属完全未报告，见AAT-001；不能以既有测试通过补齐未覆盖类别。 |
| AC03 | 失败 | 新鲜MCP重算8模板hash均等正式content/sealed，graph=[]；版本与父链和实施记录一致；逐模板实查均4图集、15Sample及未归组2图。NoCodeGeneration、15Sample显式场景Provider与两Runtime Item职责源码可复核；Checkmark是正式Runtime依赖，遗漏不能归为纯Sample。其余正式操作回执及继承证据有效，但内容完整性受AAT-001阻断。 |
| AC04 | 通过 | 直接阅读Migration Preview/Apply/PreviewRollback/GetReceipt：GUID移动、地址审查、精确字节调用方、生成物拒绝、原操作幂等、无变更重跑、作者改动回退阻断及部分失败恢复均存在；对应测试含移动重跑/回退保护与BOM/CRLF原字节恢复。文档明确未知拼接、外部、二进制与存档需人工，未用静态零命中证明无消费者。 |
| AC05 | 失败（成员完整性） | 已核末轮编译请求/完成/域重载时间及MVID；本轮MCP读取程序集MVID与终态一致、Editor idle、Console error0。15/26/1/4/9相关测试原始job结果与测试源码相符；4Atlas实际当前平台打包回执completed/packed=true，非全量/非Player。模板继承、Patch、HO世界Sprite及VN皮肤证据可用。但全部Atlas候选成员遗漏AAT-001，相关测试未发现，完整正确性尚不满足。 |
| AC06 | 待验证 | 五项正式交付可读取，框架0.30.0候选/8模板版本准确、未发布和提交后再建技能bundle边界准确。本轮独验问题已建立，尚需原实施返工及定向复验闭环。 |
| AC07 | 通过（可核范围） | HEAD仍cbc1354aecad970873ece66bed55cba1e19ac3bf，git cached diff为空；检查期间仅任务验收文档/证据写入，未操作参考/缓存/消费项目、Git或发布。既有实施记录的参考只读与隔离删除证据保留。无法由本地文件单独证明远端绝无任意外部动作，不作超出证据的断言。 |

## AAT-001：扫描根内Atlas源图无归属但预览报告成功

严重性：P1（本次交付阻断，非崩溃）。影响R05/R06/R07/R08及AC02/AC03/AC05。

预期：对显式scope中Atlas分类资源检查遗漏组/有效成员归属，报告准确路径和诊断；按实际正式/示例用途补齐组或独立分类。无消费者命中不能直接删除。全部模板应接收经正式源维护的结果。

实际：EmberAtlasService.PreviewCore仅遍历config.atlasGroups；没有反查scope内未登记组的Atlas Sprite。现有base及全部7派生模板都包含以下两图，而四图集仅覆盖Common的4目录：
- Assets/GameResource/Resources/UI/Module/UIFoundation/Atlas/BuiPilot/Checkmark.png；GUID b4e75c0da65a4fc41a0a5d86290b7aac。
- 同目录Progress.png；GUID 689868554b75ffe41b86563ef4a1cce5。

Checkmark被正式Runtime的EUIDynamicOptionRowItem.prefab第268行直接引用，不能整体按“纯展示Sample私图”解释。Progress未发现精确文本消费者，仍须按来源/用途独立判定，不构成删除依据。

复现（已在正确框架Unity实例只读执行）：
1. 加载规则资产，取config.scanRoots.Select(r=>r.Resolve()).ToArray()。
2. AssetDatabase.FindAssets("t:Texture2D", roots)，筛选路径含/Atlas/且不在任意atlasGroups.folder.Resolve()之下，得到上述2图。
3. 调用EmberAtlasService.Preview(roots)，结果CanApply=true、issues=[]、仅4目标，members不含上述2图。
4. 任一正式模板Assets中可核两图仍存在且规则仅登记Common四组；不需要Load模板即可复核。

证据：[原始MCP结果](evidence/acceptance-round1-missing-members.json)、[独立Preview无写入及hash重算](evidence/acceptance-round1-verification.json)。当前template-static-audit脚本仅验证已存在4Atlas的packables可达和字节，没有检查所有Atlas源图均有生成归属，因而原审计不能消除此问题。

返工要求：由原实施代理修共享遗漏归属检查；按真实用途处理两图并正式传播受影响模板，保GUID/平台/引用与151草稿；新增直接覆盖未归组Atlas资源的相关用例及真实全模板审计。不要机械把所有图塞入同一图集。复验原问题、成员/分类/地址、正式hash/父链、最后编译以及草稿保护即可，不必重放全套历史测试。

## 其他高风险核对

- 151开发差异：独立读取postcompile清单，对当前151路径逐SHA复核，0不符；原150原字节及GamePages仅9地址迁移的语义证据保留。开发夹具不应再次Save进base。正式8模板hash独立重算完全匹配，所以交回后未发生快照漂移。
- Runtime/Sample：直接读取EUISampleSceneHost作用域Provider，只命中显式表，非Sample委托Previous；退出关闭相应页后恢复Provider。场景持15Sample；正式两Item继续Runtime。未用Editor直载证明Player表现。
- 世界Sprite/TMP：HO保持世界目录和几何语义的专属导入路径及2项测试，VN消费者使用Sprite并保多切片语义及4皮肤用例。TMP Essentials的SDF shader和lane部分默认字体为既有外部前置；参考审计newExternal=0，并不代表模板完全自包含。
- Maker：实际Analyze/Apply将共享图片计划与Atlas子计划纳入digest，写前PrepareImports，导入后ApplyImported只准计划新图/meta，子回执分列保存/pack；测试覆盖scope、尺寸/名称、重复归属、作者新文件和border变化。保留成员范围之外的更多复杂作者组合本轮未追加动态夹具，不将代码阅读说成穷尽行为。
- 迁移与加载：精确旧地址17项扫描、序列化引用与框架Default Provider路径契约可复核；静态零命中不涵盖拼接地址、二进制、外部制作源或存档，文档已明确人工项。
- 正式维护：未重复任何历史Load/Save/Bump/parent_sync；正式operation证据承载来源，独立只读重算验证当前内容。包0.30.0仍候选；技能bundle/catalog需真实提交后按发布流程重建，Dependencies候选0.30.0远端尚不可据此宣称可获取。

## R要求覆盖

R01/R13按只读/无Git发布边界通过；R02–04调查和方案通过；R05部分实现但R06遗漏检查失败；R07–09版本/继承/正式维护成立但模板资源归属因AAT-001未完整；R10迁移协议与人工边界通过；R11编译及相关测试证据成立但模板成员完整性失败；R12已交五文档，独验返工闭环待完成。

用户R2明确移出的消费/隔离Player表现、Player构建、消费部署验证均**不适用**，不记通过也不构成新阻断。隔离副本删除原证据有效，本轮未新建。未测包体/内存/draw call收益；引擎字体实际导入次数未测，不声称零导入。

本轮只做只读Unity验证，无产品代码修改，因此未另触发无意义重编译；采用冻结终态对应的主动编译/域重载证据并核真实加载MVID。未机械重跑已通过所有相关批次。待主对话将AAT-001交原实施返工，再安排同验收代理定向复验。

