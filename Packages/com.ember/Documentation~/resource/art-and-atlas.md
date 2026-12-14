# 美术资源与 SpriteAtlas

入口：`Ember/资源工具/美术与图集管理`。公共 Editor API 位于 `Ember.Resource.Editor`；UI 制作、BUI 和表图片导入引用此程序集，运行时不依赖它。图集解决纹理合并，当前默认加载后端仍是 Resources，不提供 Bundle 分包、下载或 Addressables/YooAsset 适配，也不承诺未经测量的批次、内存和包体收益。

## 所有权与目录

先记录 owner 模板/业务模块、实际用途、来源、交付角色、静态引用或配置选择、加载地址、释放所有者和共同使用周期，再选择目录。路径默认兼容 `Assets/GameResource/Resources/UI`，不是所有项目的强制根。

| 内容 | 维护位置与规则 |
| --- | --- |
| 正式 Page/Item 逻辑 | `Assets/Game/UI/Runtime/Module/<职责模块>`；绑定和注册由 EUI 中心生成 |
| 正式 UI Prefab | 规则根下 `Common/Prefabs` 或 `Module/<模块>/Prefabs` |
| 固定小图 | `Atlas/<共同使用组>`，按共同出现和生命周期登记，不机械按页或全工程合成一集 |
| 固定独立大图 | `StaticTexture/<用途组>`，保留原图尺寸；不为入集降采样 |
| 由 ID/表/配置选择的内容 | `DynamicTexture/<内容组>`，独立加载/切换/释放；不会自动收进普通 Atlas |
| 公共组件库 | Catalog 和制作元数据在 `Assets/Ember/Editor/UILibrary`；实际复用的运行组件与依赖仍按 Common/模块归属 |
| 示例 | `Assets/GameResource/Samples/<模块>`，通过专用场景或显式依赖选择，不靠默认运行 Resources 隐式带入 |
| 测试夹具 | 所属模块 Tests/Fixtures；退出默认运行 Resources |
| 制作源 | `Assets/GameResource/ArtSource/<模块>/<来源>`，与运行产物分开；已有玩法专属制作源由其真实工具维护 |
| 字体/特效/Shader 数据 | 使用原子系统规则，禁止普通 UI 图集服务重制 TMP/SDF、材质、RenderTexture 等特殊纹理 |

目录名不证明用途，零静态引用不证明无用，Catalog 位于 Editor 也不证明所引用运行 Prefab 的依赖不会出包。运行 Resources 是潜在出包输入；移出 Resources 的资源仍可能通过场景或 Prefab 引用进入构建。

## 单一规则与只读预览

项目配置为 `Assets/Ember/Editor/SOs/EmberArtResourceRules.asset`，schema 1。保存输出根、扫描根的路径及 GUID、显式 Atlas 组（owner、group、lifetime、目录、目标图集、预算例外）与新资产默认尺寸。GUID 失效时阻断，不静默退回保存的旧路径。多个根必须互不重叠，输出根必须明确登记为扫描根。

`EmberArtRules.ReadSnapshot(legacyRoot)` 不写资源、不初始化配置。无规则的旧项目只读解析原根；有规则且旧 `CSharpLogicImplementationData.uiResourceRoot` 不一致时报告 `LEGACY_ROOT_CONFLICT`。第一次初始化使用 `EmberArtRulesMigration.Preview(currentLegacyRoot)`，检查无冲突后显式 Apply；第二次返回 `no_change`。不得在静态构造、OnEnable、导入回调或只读检查时创建配置。

`ResolveOutput(module, category, group, fileName)` 解析目标路径；`ResourcesAddress(path)` 输出最后一个 Resources 根后的无扩展地址。PSD/BUI 上游保留资源类别、模块和来源等语义，Unity 决定最终路径，避免两端各维护一份路径规范。

```csharp
var snapshot = EmberArtRules.ReadSnapshot(legacyRoot);
var plan = EmberAtlasService.Preview(new[] { explicitGroupFolder });
// 查看 plan.issues / targets / fingerprint；CanApply=false 时不执行。
var operationId = EmberAtlasService.Apply(plan, pack: true);
```

空 scope 不默认扫描/修改全工程。Preview 不导入、不保存、不标 dirty、不创建资产、不打包；读现有 AssetDatabase 对象并计算文件/meta、规则和正式身份指纹。输入变化必须重新预览。导出报告应写任务 `.utmp`，不能把导出行为称为资源零写入。

检查包括无效根/失效 GUID、不完整扫描、owner/组目录重叠、跨图集重复成员、遗漏组目录、无效 packable、错误类型/分类、源尺寸复核、Resources 大小写/扩展冲突、Atlas Sprite 名称冲突和目标占用。Variant/V2 未适配时明确阻断，不能静默转换。超过预算的源图需明确例外或迁出决定，不自动缩图。

## 导入、更新和打包

`EmberArtImportService.Preview/Apply` 供 BUI、表图片和脚本调用。新资源依据实际 Image/Sprite 或 RawImage/Texture2D 消费类型初始化；RawImage 不得放 Atlas。已有资源要求类型一致并保留 GUID、切片、border、PPU、尺寸和平台配置；不能借一次图片导入把全部既有资源重设为 Single、4096 或 Uncompressed。

Atlas 首次创建默认2048、padding4、rotation/tight关闭、sRGB、无mipmap/readable；项目可明确新资产尺寸。已有唯一合法图集沿用路径/GUID，更新只增补登记组目录，保留有效显式成员及所有已有平台/packing/includeInBuild设置。无效成员和未包含构建状态需要明确修复，不无声删除或强制覆盖。新组必须互不重叠。图集内新增图片由目录 packable 自动收录。

生成/保存与打包分开记录。仅重打模式不修改 packables；只调用具名图集的 `SpriteAtlasUtility.PackAtlases` 与当前平台，不调用 PackAllAtlases 或切换全平台。保存前备份和回执位于 `.utmp/EmberArt/<operationId>`。保存成功但打包失败时先查现场和回执，仅重打，不重建图集。

## 迁移与回退

资产移动使用 `EmberArtMigrationService.Preview/Apply`，显式给出 GUID、原/目标路径、用途和消费者证据。Preview 返回文件/meta指纹、Sprite子资产标识、人工项与阻断。目标必须不存在且父目录已导入，拒绝符号链接、脏资源、变化后的输入和重复目标。执行通过 AssetDatabase.MoveAsset 保留 GUID/fileID，逐步写 journal，出错只回退本轮已完成且未被作者改变的内容。

`EmberArtAudit.InspectConsumers(path)` 列出 Assets 内准确路径、GUID和完整 Resources 地址在代码、表源、配置、Catalog、Prefab、场景和制作文件中的候选命中。二进制/未知编码、拼接地址、反射、存档、服务端和外部内容是人工项，不能用未命中证明没有消费者。必须先复核真实 loader/字段。

已确认的普通调用方文件可以作为 `EmberArtFileChange` 同批提交：精确原SHA256、完整新字节Base64和审阅依据。这样保留原编码/BOM/换行并可逆；不做任意全工程字符串Replace。Binding/Generated目录拒绝泛用替换，由其正式服务重新生成；表运行产物须从真实表源烘焙，不手改bytes冒充生成。地址改变没有消费者证据时保留原地址，不默认加全局旧根回退。

同operationId、同请求返回原回执；不同请求拒绝。新的Preview对已达到目标的GUID与调用方字节返回空变更。结果未知先 `GetReceipt(id)` 和核当前GUID，不重发。`PreviewRollback(id)` 复核目标仍等于本轮after状态，再用同一Apply执行反向计划；后续作者变更阻断而不覆盖。`partial/recovery_required` 保留资料并人工核对，不能伪称完整回滚。迁移后普通Refresh；代码/生成变化通过MCP主动编译并核本轮域重载与Console。

## 构建验证

`EmberArtAudit.ResourcesInventory()` 从当前实际UPM已注册包与Assets枚举全部Resources，排除隐藏和`~`快照目录，分列Editor排除与潜在运行输入。以具体BuildReport及依赖清单确认实际出包，不以文件数量推断包体。

EditorUIResourceProvider 的 AssetDatabase 直载与 DefaultUIResourceProvider/ResourcesProvider 不同。需要验收消费端实际加载表现时，应包含实际Player：Page/Item、Atlas Sprite、StaticTexture、配置DynamicTexture切换释放及Atlas绑定，并输出地址/类型/非空/缺图策略/退出码。另用Authoring资产做Editor可直载、Player Resources不可直载的负向对照。编译成功、Editor Play截图或Build success均不能代替exe真实运行。

模板只在Assets维护，通过项目中心正式Save/Bump/父同步传播；消费端先做模板升级Patch保护业务，再做规则迁移和资源迁移。发布、消费升级与本地维护是独立步骤。
