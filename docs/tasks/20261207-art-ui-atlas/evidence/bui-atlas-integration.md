# Maker/BUI 与共享 Atlas 子计划合并

2026-12-07；实施辅助 encoding_import_boundary；需求 requirements.md R2。仅框架 Editor 源码与定向测试，未修改模板快照、消费项目、缓存；没有 Unity 调用、测试执行、Git 暂存/提交/推送。主实施唯一执行编译/域重载/Console、相关测试和正式模板操作。

## 维护边界与接口

本块只改 EmberAtlasService.cs、EmberBuiModels.cs、EmberBuiService.cs、EmberBuiService.Read.cs、EmberBuiService.Edit.cs，以及新测试 EmberBuiAtlasIntegrationTests.cs。既有 public Preview(string[], bool=false) / Apply(EmberAtlasPlan, bool=false) 保持兼容。

共享服务新增：

- PreviewWithImports(scope, imports)：只读合并尚不存在的图片。PNG原字节尺寸、Sprite类别、未来Sprite.name、Resources地址、目标占用、注册组/显式scope、目录packable对待导入图片的未来归属均在写前检查；不因为空组或新图不存在而跳过这些检查。目录packable未来同时覆盖新图时，导入前报告重复归属。
- PrepareImports(plan)：从当前真实资产重新构造完整计划，拒绝调用方修改的目标/输入；返回复制序列化内容的不可变 EmberAtlasImportBoundary，仅在同次 Apply 内使用，不是重放令牌。
- ApplyImported(boundary, pack, operationId)：导入后复核原计划，只允许精确列明的新图与必要新目录及其meta新增，要求源PNG字节hash/导入类型/Single/border一致。显式scope内既有物理文件（含未导入文件）与相关全局Atlas/Resources/配置/目标平台/dirty指纹保持；scope内额外作者文件/元数据变化则阻断。不对scope外非相关Assets承诺全树写入检测。检查实际成员仅将 pending:path 替换为该新图Sprite的真实GUID/fileID，不把变化后状态当新授权。
- GetReceipt(operationId)：查询 .utmp/EmberArt/<id>/receipt.json。图集目标逐项writing/saved，packed与packRequested独列。保存与打包不混为完成。异常保留原ID、原回执和before字节；writing/partial不重放。已完成同ID仅查询原结果，身份改变拒绝。打包失败可另做显式Preview(scope,true)重打，不能重复Maker Apply。

旧图集沿用既有更新逻辑：不重建、不清空有效packable、不覆盖既有平台/packing/texture/include设置；更新前后有效成员不能缩小，原GUID必须保持。备份改用完整相对路径，避免不同目录同名Atlas覆盖备份。

## BUI合并行为

请求可显式设置 atlasScope:string[] 与 packAtlases:bool。存在Atlas图片或请求打包时必须给非空scope，每张Atlas图片必须落在范围内某个已注册组；没有Atlas图片且未选择scope时不调用Atlas扫描，没有空值全工程回退。注册组目录和Atlas输出目录必须已导入；新图的子目录仅在显式Apply时由共享导入器创建。

Analyze将同目的图片导入去重，不同源/类型/border同目的冲突阻断；Atlas子计划、scope、图片hash/规则fingerprint/pack请求进入BUI digest，图集与meta进入writes/已有输入快照。Analyze和Preview不Import/Save/CreateAsset/Pack，Preview仍只构造隔离Prefab内容及临时纹理，卸载销毁后返回。

Apply保持完整预检在任何正式资源写入之前：重新Analyze核digest、隔离Preview、PrepareImports。原BUI回执先预留并记录稳定 atlasOperationId=<planDigest>-atlas，随后一次性应用计划内共享图片导入；不在每个Prefab目标里重新生成导入计划。核全部固定输入后，ApplyImported验证受控变化并调用共享Atlas更新，然后才创建/保存Prefab和生成代码。

BUI回执新增 imagesSaved、atlasesSaved、atlasOperationId、atlasStatus、atlasError、atlasPacked；原saved/generated仍分别表示Prefab保存/代码生成，不与Atlas混用。失败保留writing/partial，Analyze提示RESUME_REQUIRED，不重跑已写目标。QueryReceipt(requestPath)只读核原请求hash、读取原回执并合并Atlas子回执，无资源写入。Atlas子回执缺失/不可读标记unknown/unreadable，不能描述为未发生或已成功。

Atlas合并时回执路径须在Assets/Packages之外（在Analyze检查），避免将事务journal写入正式资源树而破坏仅新图变化门禁；原工程内其他相对位置仍支持，默认建议.utmp。原DynamicTexture判定的精确source.resourceType/resourceIntent.type及legacy兼容逻辑未更改；没有按JSON包含关键字推断。RawImage继续Texture2D，StaticTexture不隐式加入Atlas。Sample路径仍走主实施已接入的统一规则/scanRoots，不硬编码回退Runtime根。

## 定向测试交接

新增程序集 Ember.Resource.Tests 内类型 Ember.Resource.Tests.EmberBuiAtlasIntegrationTests，共6例：

1. EmptyScopeCannotExpandToWholeProject
2. PendingPreviewChecksSizeAndNamesWithoutResourceWrites
3. PendingFolderCoverageDetectsDuplicateOwnersBeforeImport
4. ImportedBoundaryKeepsGuidPlatformAndExistingMembersAndSeparatesPacking
5. UnexpectedAuthorFileCannotBeHiddenByMutatingTheCallerPlan
6. ImportedBorderChangeIsRejectedInsteadOfReplanned

用真实小PNG/TextureImporter/SpriteAtlas测试共享导入+Atlas合并边界、未导入作者文件变化、不可变授权、既有GUID/meta/Standalone平台/有效成员保持。测试临时目录及操作回执保留供查，不删除未知恢复包。配置原字节/meta由测试保护并恢复。

这些是待主实施运行的测试源码；辅助未运行Unity、未声称编译通过。静态检查：四个已跟踪BUI文件git diff --check通过；六个相关源码人工核对括号平衡。Atlas及新测试为本任务未跟踪文件，不将git diff空输出当成它们已编译。主实施已收到可编译保存点，正在统一验证。

范围限制：没有端到端伪造BUI/PSD/map/活动模板身份；新增6例针对真实共享Atlas子计划，不冒称全部Maker工作流/UI表现已验证。没有故障注入真实Pack失败；生产回执分列其失败状态，实际打包与现有BUI回归由主实施相关验证承接。用户R2已取消消费/隔离项目表现与Player构建，不执行或计为通过。


## 定向复验返工

主实施真实首次28例结果：本块BUI/Atlas6/6、SampleDelivery2/2通过，编码20例15通过/5失败，失败均为Windows路径分隔符预期。辅助据此将编码测试两处Assert的expected归一为Path.GetFullPath(path)（展开4+1例），没有修改生产编码边界。

主实施发现全Assets物理哈希约464MB/29k文件，使Analyze/Prepare/Apply重复IO过重。经明确授权，物理未导入文件门禁收缩为显式scope树并去重；相关全局Atlas/Resources/配置/目标平台/dirty指纹保持。UnexpectedAuthorFile原夹具实际在ROOT/scope外，现精确改到GROUP/author.json/scope内，继续验证未导入作者文件与调用方篡改allowedNewPaths不能绕过门禁。

本批涉及AtlasService、编码测试、新Atlas测试三文件；源码已冻结，diff --check通过，待主实施统一新编译及相关26例复验。此处记录此前实际通过与此次待复验，不能将此前结果冒充修改后通过。

## 2026-12-08 Windows 回执原子替换返工

真实原操作4303eef0c8da482591e9af190e047804在第四组writing回执替换发生Windows IOException“无法删除要被替换的文件”，原回执准确保留前三组saved、packed=false/packRequested=true，未重放原操作。

仅调整AtlasService.WriteReceipt，参考EmberBuildStateStore.ReplaceGuarded既有规范：同目录.pending + File.Replace保持；先固定旧回执hash，重试前核旧回执未变；Replace抛错后先读回目标，若精确等于新JSON则确认已提交。仅Windows错误32/33/1175/1176/1177、候选仍在且旧目标未变时重试，最多额外3次，等待25+50+75ms共150ms。其他错误或耗尽原异常抛出，由既有操作catch记录writing/partial/error；不删除旧回执、不退化覆盖复制、不伪造packed成功。

本修复仅局部文件锁容错，无新增生产API或重构。静态diff检查通过；辅助未调用Unity、未操作Assets、未修改原receipt。主实施统一编译后以fresh Preview/new operation执行四Atlas真实repack复验；未注入Windows扫描器锁，真实短锁时序是否发生不可保证，不声明故障注入覆盖。旧失败原ID保留并查询，不重新执行。
