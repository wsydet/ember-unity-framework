# Call-Me-Heartless 后续升级交接

本轮仅维护 Ember 框架和模板。消费项目的升级、业务修改与表现验收由项目使用者自行执行；本轮未修改该项目或其 PackageCache，也未在消费项目运行迁移。任务内临时隔离副本已删除，未构建或运行 Player。

## 获取修复

只读调查基线：Unity 工程位于 `Call-Me-Heartless/Program`，UPM 使用 Ember `v0.29.1`，正式部署模板为 `visual-novel 0.23.2`，该部署记录的 frameworkVersion 为 `0.29.0`。这些是调查时的记录，升级前须重新读取本项目实际状态。

本轮候选框架为 `0.30.0`；visual-novel 已通过正式保存/封存及本轮遗漏归属返工的父同步到 `0.23.5`，父 base `0.13.6`，框架声明 `0.30.0`，独立复验已通过。后续获取仍以实际发布包内 `template.json` 为准。此文档不表示已经提交、打 tag、上传或发布。正式获取方式应由后续发布提供的新框架 tag/包地址确定，不能把不存在的 `v0.30.0` 当作已可下载版本。

更新 UPM 包不会自动合并已部署到 Assets 的模板。不要修改消费项目的 PackageCache，也不要直接将框架开发工程的 Assets 覆盖到消费项目。

## 建议执行顺序

1. 备份项目工作区、未提交内容、`Packages/manifest.json`/lock、正式部署记录、旧模板原稿基线、资源及 meta；确认备份可读。保留私有剧情、立绘、背景、小游戏和制作来源，不能以无静态引用或文件名判断删除。
2. 在取得正式发布后，使用既有 UPM 升级流程获取包，核实际 resolvedPath、包版本及来源。不要为测试候选而修补缓存。
3. 通过项目中心的正式模板升级/Patch 预览，对比旧模板、新模板和本地修改。处理并记录三方冲突，保护消费端业务和自定义 UI。模板中的 Sample、字体和 Catalog 变化不能一律选父或子；同 GUID 的旧/新路径须作为同一资源迁移，不能同时保留两份。
4. 完成本轮升级后重新编译，核正式部署模板身份、版本、父基线与封存状态。需要完整替换时先核删除影响和本地保护，不以复制目录代替正式升级。
5. 阅读包内 `Documentation~/resource/art-and-atlas.md`。先只读解析原 UI 根；未有规则时用 `EmberArtRulesMigration.Preview(currentLegacyRoot)`，审阅后才显式 Apply。有规则与旧 `uiResourceRoot` 不一致时先解决 `LEGACY_ROOT_CONFLICT`，不静默选根。
6. 逐资源核真实用途、消费者与地址，再预览资产迁移。确认后的普通调用方变更与资源移动同批；Binding、注册、Catalog、表运行产物必须使用各自正式服务重新生成。先完成这一批并核验，再继续下一批。
7. 在 `Ember/资源/美术与图集管理` 选择已登记的具体组目录，只读检查并预览，再明确执行保存/当前平台打包。修复重复成员、无效目录、错误分类、名称/Resources 地址冲突，不把所有私有图片纳入单一大图集。
8. 查询操作回执，复核 GUID、Sprite 子资源标识、Prefab/配置/表/动态地址和成员；重复预览已完成移动应无变化。消费端场景、UI 和 Player 表现由使用者自行验收，本任务不声称已通过。

## 私有图片的分类判断

调查时 `Narrative/Atlas/CMH/Backgrounds` 下有 8 张 `1980×1080` 背景，另有较大立绘。这是待分类线索，不是已执行迁移清单。

| 实际使用方式 | 建议归属 |
|---|---|
| 固定引用的大背景、插图、CG | 对应模块 `StaticTexture/<用途组>`，默认独立纹理 |
| 按剧情、ID、表或配置切换的背景、立绘 | 对应模块 `DynamicTexture/<内容组>`，明确加载及释放所有者 |
| 共同使用且生命周期一致的小图 | 对应模块 `Atlas/<共同使用组>`，登记组边界与 owner |
| PSD/BUI/制作原稿 | 制作源目录，与运行产物分开 |
| TMP/SDF、特效及 Shader 数据贴图 | 保留专用规则，不交普通 UI 图集服务处理 |

不为入集改变原画尺寸，不把来源（下载/生成/手绘）等同加载分类。产品剧情与美术始终属于消费项目，不回收到通用模板。

## 可执行迁移、重跑与回退

共享 Editor API 位于 `Ember.Resource.Editor`：

- `EmberArtAudit.InspectConsumers(path)`：列候选消费者；未命中不等于没有动态调用。
- `EmberArtMigrationService.Preview(moves, operationId, fileChanges)`：显式 GUID、原/目标路径、用途、消费者依据及已审阅地址变化；预览不移动资源。目标父目录须已导入，目标不可占用。
- `Apply(plan)`：仅执行有效且未过期计划。保留原 operationId 和 `.utmp/EmberArt/<id>/` 回执/备份，不能结果未知就重发或新建 ID。
- `GetReceipt(id)`：查询原结果；新预览对已到目标 GUID 返回无移动。
- `PreviewRollback(id)` 后通过同一 `Apply` 执行反向计划：先核目标仍是本次 after 状态；后续作者修改会阻断，不覆盖。

规则迁移、资源迁移和模板 Patch 是独立步骤，回退某一步不会自动还原另两步或 UPM 依赖。整体回退按反向次序核对各步骤回执及备份，通过正式流程恢复包/模板基线，保留未被本次操作拥有的业务修改。`partial/recovery_required` 必须先读原回执和实际文件，不将部分回退当完整成功。

## 人工判断项与边界

- 拼接/反射地址、存档、服务端下发、DLC、外部内容、未知编码和二进制表必须人工核对；不能只凭 GUID 不变就跳过。
- 从 Resources 移出会改变字符串加载契约。不能依赖 EditorUIResourceProvider 的 AssetDatabase 直载证明 DefaultUIResourceProvider/ResourcesProvider 可加载。
- 大图用途不明确或调用方未核全时保留原地址，并记录待处理项；不自动加全局旧根回退，也不复制同图规避冲突。
- 模板历史制作图 `Module/UIFoundation/Atlas/BuiPilot/Progress.png` 已按其固定进度纹理来源保 GUID 移到对应 `StaticTexture/BuiPilot/Progress.png`；若消费项目曾按旧 Resources 字符串自行加载，需要单独复核并迁移该地址。Checkmark 保原路径/GUID，已登记公共 Selection 图集；不要将有正式组件消费者的它误归为 Sample。
- 图集合并不等于 AssetBundle 分包；默认后端仍为 Resources。本轮不引入 YooAsset/Addressables，不承诺未经测量的包体、内存或批次收益。
- 正式公共组件、示例、制作资源应分别处理；Sample 注册常量存在不等于资源应回到默认 Resources，重新生成必须保留显式 Delivery。

## 使用者检查清单

- [ ] 实际取得已发布版本，记录包来源、模板版本/封存 hash 和本地备份。
- [ ] 正式三方 Patch 已审阅，私有资源/剧情保留，无同工程重复 GUID。
- [ ] 规则初始化/根冲突已处理，目录用途及动态图地址有消费者依据。
- [ ] 预览未写资源，执行保 GUID/子资产，代码、表、配置、Catalog、Prefab 地址同步。
- [ ] 图集组范围明确，重复归属/遗漏/超尺寸/地址冲突已处理，原平台设置保持。
- [ ] 重跑无变化，回退计划可核且备份未删。
- [ ] 用户自行完成消费项目编译、运行和美术表现验收。

具体问题可带实际发布基线、操作 ID、复现步骤及相关回执反馈；不要只提供“升级失败”的摘要。最终发布与获取版本由用户另行安排。
