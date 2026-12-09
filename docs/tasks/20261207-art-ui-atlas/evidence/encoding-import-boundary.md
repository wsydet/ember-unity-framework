# 自动脚本编码导入边界

2026-12-07；实施辅助 encoding_import_boundary；归属：仅框架修复（Basic.Editor），不含模板变化。

## 只读调查结论

原 ScriptEncodingPostprocessor.OnPostprocessAllAssets 对全部 importedAssets 中 .cs 调用 Path.GetFullPath、HasBOM、ConvertToUTF8BOM，并在写后重新导入。没有 Assets/包来源/物理根限制。catch 注释称 PackageCache 不可写时跳过，但可写依赖不会抛异常，因此存在对非自有包源码写入的真实代码路径。

该结论是源码边界缺失，不是对历史字节变化的归因。不能从 Unity 的 package/cache 警告直接认定 Ember 曾改某个缓存文件；未取得逐文件写入跟踪或可靠导入前基线，不恢复未知缓存字节，不修改任何 PackageCache 或外部 Local 依赖。

## 修复

- 自动导入仅允许明确自有脚本根 Assets/Game、Assets/GameResource、Assets/Ember/Editor、Assets/Editor。后两类用途按目录规范为自有编辑工具/生成代码保留；此次只读 rg 未在 GameResource/Editor/Ember/Editor 发现现存 .cs，不因此自动扩大到未知 Assets 目录。第三方应位于 ThirdParty/Plugins 或独立包；未知根自动跳过，可由作者显式调用既有编码工具。
- Packages 只允许 com.ember，且真实 UPM PackageInfo.name/source 为 com.ember/Embedded；resolvedPath 必须精确匹配当前工程 Packages/com.ember。Local/Git/Registry/BuiltIn 等所有其他来源均跳过。
- ~ 快照、隐藏目录、空/./.. 段、绝对路径、反斜线及冒号拒绝。仅处理实际存在的 .cs。
- 文件及所有物理祖先若为 ReparsePoint（symlink/junction）则跳过，避免自有逻辑路径映射外部。
- FileEncodingUtility 未修改；禁止缓存/未知文件自动恢复。本修复仅限制自动导入写入权限。

## 验证交接

新增 Packages/com.ember/Basic/Tests/Editor/EmberScriptEncodingBoundaryTests.cs，程序集 Ember.Basic.Editor.Tests；完整类型 Ember.Basic.Editor.Tests.EmberScriptEncodingBoundaryTests，共 20 个参数展开用例：

- ExplicitProjectRootsAllowExistingScriptsWithoutWriting（4）
- UnknownDependenciesAndSnapshotsKeepOriginalBytes（8）
- FrameworkRequiresEmbeddedIdentityAndExactInProjectLocation（1）
- AmbiguousOrMissingPathsAreRejected（6）
- AbsolutePathIsRejected（1）

辅助未调用 Unity、编译或执行测试，由唯一主实施串行完成本轮 Unity MCP 普通 Refresh + 显式编译、域重载、Console 和该类型定向测试。上述为待运行测试源码，不能描述为通过。测试只在随机系统临时目录写自身夹具，不写真实依赖、缓存或 Assets。

静态检查：git diff --check 针对已修改后处理通过；新增测试经人工核对，未运行。真实 UPM 解析身份及 symlink/junction 拒绝走生产守卫，定向测试未创建系统链接（避免平台权限/环境依赖），不能称该场景已实测。无 Player、隔离新项目或消费项目验证；用户已取消这些验证。
