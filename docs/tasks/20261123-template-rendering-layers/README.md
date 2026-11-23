# 模板部署自动配置背景模糊图层

更新日期：2026-11-23（Asia/Shanghai）。简化单对话实施、自检。

**当前状态：框架修复及本地验证完成，修复纳入0.28.3补丁发布，待消费端验收。** 用户随后明确授权发布，包版本已按正式脚本更新为0.28.3；发布核验与远端身份条件见[发布记录](release.md)。未升级或修改UnityFarm。原消费端截图中的成功配置用于确认需求，不作为本次修复已接入消费端的证据。

## 问题、归属与基线

首次部署/模板升级会复制 `EUIBackdropInstallation.asset`，但 `ProjectSettings/TagManager.asset` 不在模板五业务根内，因此项目可能缺少 `EUIBackdrop0`—`EUIBackdrop3`。后端无法建立保留层池，背景模糊回退为 Solid。用户提供的 UnityFarm 截图确认，28—31号空闲槽位可承载这些名称，无需改变农场相机掩码和UI。

按 UnityFarm 改动分流归为“框架升级”：所有消费项目共用的部署事务修复，产品业务和模板初始内容不变。

- 维护工程：ember-unity-framework；Git 分支 `codex/release-0.26.0`，起始提交 `5c2a4dc1f64b9f5543d06800b23e770e56dabdfd`。
- UPM：manifest `file:com.ember`，本地包 `0.28.2`；Unity `6000.5.4f1`。
- 正式编辑身份：base `0.13.1`；未切换模板，未Save/Bump，未修改 Templates~/ParentSnapshot~。
- 既有字体、Build Settings、Quality Settings、slnx及其他未提交内容保留。验证前后比对TagManager、两份项目设置及9份UI字体，共12份文件的SHA-256，全部一致。
- 用户授权：明确选择简化模式，当前对话完成修复和验证；随后明确要求“帮我发布补丁版本”，授权本次选择性提交、annotated标签和推送。消费端升级不包含在本轮授权中。

## 实际实现与决策

实现位于 `Packages/com.ember/Core/Editor/EmberProjectSetup.RenderingLayers.cs`，在 `EmberProjectSetup.AISkills.cs` 和 `EmberProjectSetup.Patch.cs` 的消费部署事务接入。首次部署、相同版本/hash补缺、完整重新部署和模板补丁更新共用逻辑。编辑Load、技能独立更新不改变项目图层。

1. 读取暂存后的最终安装配置及 FrameworkScene 相机掩码，保留补缺/补丁中的本地配置。
2. 按名称复用已有图层及索引；缺失名称只填8—31的空槽，优先高位，并避开 FrameworkScene 中Camera的剔除掩码。不固定占用8—11。
3. 重复名称、内建槽位、相机冲突、槽位不足或不可识别的序列化格式在提交前阻止并给出原因。
4. 仅替换TagManager的空槽名称，保留UTF-8/BOM、换行、标签、业务层、排序层、Rendering Layer和其他内容；不改相机、场景或UI资产。
5. TagManager作为附加事务目标；写前核对原文件指纹，提交失败随业务、部署身份和基线回滚。无安装或空池不处理。

当前自动读取Unity普通文本YAML，安装图层名支持字母/数字/下划线及名称内空格；其他格式明确停止，不猜测修补。检查覆盖FrameworkScene中序列化的Camera；运行时创建或修改的自定义相机仍由运行后端校验，不承诺仅补Layer就能修复所有管线、Renderer或相机装配问题。

用户说明已更新到随包 [Popup背景文档](../../../Packages/com.ember/Documentation~/ui/popup-backdrop.md)。

## 逐项自检

| AC | 检查及结论 |
| --- | --- |
| AC01 自动补齐 | 通过：隔离临时项目首次部署生成4个专用层；无安装不创建TagManager；Unity实际项目新增临时层经普通Refresh后立即解析为31，finally恢复原文件和原层状态。 |
| AC02 保留项目内容 | 通过：已有业务层、已有同名层复用、相机可见槽位跳过；CRLF及非layers文本精确对比；真实设置/字体12份指纹无变化。 |
| AC03 部署路径与幂等 | 通过：首次、补缺、完整替换、补丁更新实际事务用例；重复补缺保留consumer自定义文件，源模板hash不变。开发Load分支只读检查确认不调用配置逻辑。 |
| AC04 冲突与回滚 | 通过：槽位不足实际部署阻止、内建/重复/相机同名冲突；首次、完整替换及Patch在设置提交后注入故障，验证设置和业务回滚，再成功提交。 |
| AC05 编译与测试 | 通过：显式MCP编译、域重载、新程序集和Console检查；35个不同的相关EditMode用例最终通过，未全量重测。 |
| 消费端效果 | 待验证：本次代码未发布和安装到消费工程；见下方交接。 |

Unity实例始终固定为 `ember-unity-framework@b23e9b768e85ed30`。首次新增文件通过MCP调用普通 `AssetDatabase.Refresh()` 后显式 `CompilationPipeline.RequestScriptCompilation()`；后续测试调整使用 `refresh_unity(scope=scripts, compile=request)`，未请求ForceUpdate资源强刷。

最终编译状态：开始1795405349438、结束1795405354868、域重载后1795405362048（Unix毫秒），idle且无pending reload；Core MVID `8e060f24-8cc1-4f46-99f6-fdff9795c2fc`，最终测试程序集MVID `0a455d48-8d7d-46f5-a58a-9a516905f219`，新增测试API已加载。最终Console错误/警告查询均0条。

有效测试结果：

- 首轮31/31：25个既有部署测试 + 6个新增图层测试，17.01秒。
- 补充轮9/10通过，新增完整替换和空间耗尽测试通过；Patch故障注入夹具在原文件被临时移到事务备份后误读路径，已加存在性判断。
- 修正后只复跑受影响Patch测试1/1通过，14.33秒。合计35个不同用例最终通过。
- 中途一次测试方法插入位置错误导致测试程序集编译失败，已修正；失败期间旧程序集的7项运行结果不计验收。以上失败和定向复验保留在证据包，不以旧结果替代最终结果。

## 消费端验收交接与发布建议

本次是向后兼容的部署遗漏修复，按框架patch 0.28.3交付；远端0.28.2与当前基线一致，0.28.3标签初检不存在。模板Assets未变，无需为此Bump模板。消费端仅在[发布身份条件](release.md)满足后安装v0.28.3，不安装未发布草稿。

发布后由消费项目通过 `Ember/UPM Manager` 获取包含本修复的版本，不手改manifest/lock，不修PackageCache。消费端后续分别验证：

1. 空白消费项目首次部署所需模板（原问题模板source3d-2p5d），确认自动创建4个专用名称、部署完成后LayerMask可立即解析。
2. 有自定义业务层的项目确认业务层索引不变、相机掩码/UI布局/字体不变；空闲层足够时无需手动配置。
3. 相同模板版本/hash用“补齐缺失”验证幂等和保留本地业务；不为测试直接完整重新部署有定制的UnityFarm。
4. 实际打开设置等玻璃页面，确认Blur ready、有模糊输出；关闭后临时相机和纹理正常释放。自定义相机不满足隔离时按明确诊断处理。
5. 反馈消费工程、实际包版本/tag、模板版本、四个Layer索引及上述结果到当前主对话；通过后再将整体任务收束。截图中旧消费验证不自动代替本轮验收。

## 证据与恢复

完整本地证据包：`.utmp/ember-task-archives/20261123-template-rendering-layers/evidence.zip`。

- SHA-256：`93522e117c04281fda305efc5e9254453248cca0b9e144dad453dedd009da43d`。
- 已校验ZIP完整性；项目根 `.gitignore` 第13行 `.utmp/` 生效；归档根无Git跟踪文件。
- 包含编译状态/MVID/Console、逐项测试JSON、故障与复验、原生层识别检查、源码指纹/差异和新增源文件、12文件保留核对。
- 从该维护工作区取得此ZIP；尚未上传共享文件库，不承诺跨机器自动可用。
- 可恢复入口保留于 `.utmp/ember-workflow/20261123-template-rendering-layers/handoff.md`。本地验证完成，但待消费端获取修复和反馈，故不清理任务临时资料、不标整体完成。
