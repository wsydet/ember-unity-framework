# 字体皮肤

入口：`Ember/UI 工具/字体皮肤`。所有模板都可使用，字体随 `com.ember` 交付。

## 配置

首次打开选择“从框架预设创建项目字体皮肤库”。项目配置保存在
`Assets/GameResource/Resources/Config/FontSkins/EmberFontSkins.asset`，可随模板保存。
包内默认库提供源配方。需要动态补字的项目应创建项目库，由工具生成一组项目自有字体资源；不按 UI 复制字库。

预设为皮肤 1「思源宋体」、皮肤 2「钉钉进步体」、皮肤 3「阿里妈妈东方大楷」及可选皮肤 5「阿里巴巴普惠体 3.0」。
ID 4 保留给项目已有的 DefaultLightSans，不重排旧 ID；新增预设不改变默认皮肤 1。
每套预设有正文、标题、特殊文字三个字体选项，前三套分别使用该皮肤的同一款字体，皮肤 5 按下方字重分配。
可在面板添加/删除皮肤和字体选项，为同一皮肤的不同选项指定不同的 TMP Font Asset。
“为此皮肤添加字体选项”只加入该皮肤，各皮肤允许不同数量的字体；顶部的“添加字体枚举”可一次加入所有皮肤。
缺字回退通过对应 TMP Font Asset 的 `Fallback Font Assets` 配置；自动回退用于缺失字形，
不是强制指定某个字符的字体。主动使用不同字体的文字应放在独立 TMPEx 中选择字体选项。

“保存配置并生成皮肤 / 字体枚举”生成 `Game.Fonts.FontSkinId` 和 `FontSlotId`，
位置为 `Assets/Game/Generated/FontSkins/EmberFontSkinIds.cs`。
ID 不随重命名或列表排序改变，删除后不复用；删除仍被使用的选项后需重新配置相关 TMPEx。
缺失映射时保留原字体，Inspector 显示缺失项，不擅自改用另一个选项。

## TMPEx

面板顺序为多语言 Key、TMP 原生文本编辑、语言预览、字体皮肤、TMP 原生其他设置。
不需要多语言时 Key 留空。文本编辑区只绘制一次，仍保留 RTL、文本样式和链接文本限制。

选择“跟随全局皮肤”后，“字体皮肤”区域分别列出所有皮肤。**每行单独选择该皮肤下此文本使用的字体**。
选择“固定字体”时，在下方 TMP 的 Font Asset 设置字体；已有皮肤映射保留，重新跟随时继续使用。
多选对象的切换方式或字体映射不一致时显示混合值；只有主动选择新值时才同时修改所选文本。
例如皮肤 1 选择“正文”、皮肤 2 选择“标题”、皮肤 3 选择“特殊文字”。
新增皮肤还未单独配置时，使用该文本的默认字体槽位（初始为正文）。

- **跟随全局皮肤**：切换时读取此文本对目标皮肤的选择。
- **固定字体（不跟随皮肤）**：使用 TMP 面板上直接指定的 Font Asset；保留但不应用各皮肤映射。
- 多语言 Key 可留空。换肤不改写 Key、原文、字号、颜色、对齐和布局。
- 更换字体时匹配新字体的材质；原字体的自定义描边等材质效果不会跨字体复制。

## 一键切换

编辑模式的“一键切换并设为项目默认”保存默认皮肤并刷新已启用的 TMPEx。
未打开的场景/Prefab 及隐藏文字会在下一次启用时使用新默认，无需逐个改写字体引用。
运行模式按钮仅切换当前会话，不修改项目默认；若游戏需要跨启动记忆，由游戏存档保存皮肤 ID。

```csharp
EmberFontSkins.SetSkin((int)Game.Fonts.FontSkinId.DingTalk);
text.SetFontForSkin((int)Game.Fonts.FontSkinId.Serif, (int)Game.Fonts.FontSlotId.Title);
text.SetFontSkin(0, (int)Game.Fonts.FontSlotId.Body); // 跟随全局
text.SetFontSkin(-1, (int)Game.Fonts.FontSlotId.Body); // 固定当前字体
```

运行时注册表只刷新已启用的文本；禁用或池化对象重新启用时自动跟上当前皮肤。
`EmberFontSkins.Reload()` 重新读取项目配置并恢复配置中的默认皮肤。

## 接入旧 UI

面板提供指定 `Assets` 目录下的 Prefab 转换：普通 TextMeshProUGUI 原位转换为 TMPEx，
保持组件身份和输入框等引用；原有 TMPEx 的固定/跟随选择及多语言 Key 保持不变。
新转换文本自动跟随全局，Key 留空。EUI 绑定由 UI 中心重新生成。
保存前备份到 `Library/EmberFontSkinBackups/<批次>/`，该目录不随模板发布。

旧版 `UnityEngine.UI.Text` 仅在没有其他组件引用它时自动转换，按显示属性逐项迁移；
存在引用则停止并报告位置，需要先迁移调用方。第三方 TMP 派生组件不自动替换。
此入口处理 Prefab，场景对象应在对应源 Prefab 中接入，或在其 TMPEx Inspector 中配置。

## 思源宋体迁移

思源宋体源文件、TMP 资源及许可证现位于 `Packages/com.ember/SharedAssets/Fonts/NotoSerifSC/`，
保留原资源 GUID。视觉小说模板不再复制同 GUID 的字体到项目 Assets。
旧消费项目升级时必须同时处理模板字体迁移：旧 Assets 中同 GUID 的字体不能与包内版本并存。
本次属于框架与模板配套变更；经 `Ember/UPM Manager` 升级后按模板迁移流程处理本地业务修改，
不要通过手改 PackageCache 或仅复制新字体来完成升级。

## 动态字体的可写归属（0.24.3）

TMP 动态补字会修改字形表和 Atlas；Font Asset 本体 dirty=false 时，Atlas 子资源仍可能已被标脏。
包内字体作为共享源保留 Dynamic、源 TTF、材质参数、fallback 和字重配方，但关闭源上的
Clear Dynamic Data On Build，避免 TMP 的全工程构建预处理清空包资产。动态显示应使用项目生成资源。
只关闭源构建清理不能替代引用迁移，也不能证明旧工程已经安全。

创建项目库、或在字体皮肤窗口执行“保存配置并生成皮肤 / 字体枚举”，现在会调用
`EmberWritableFonts.EnsureProjectFonts(catalog, outputFolder)`。默认输出：
`Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated/<源文件名>`。
文件名保留空格、扩展名和 ` SDF` 后缀，不再创建每源 GUID 子目录。
生成副本的 `.meta` 通过 `AssetImporter.userData` 保存 `ember-font:<32位源GUID>`；
CopyAsset 后覆盖源 userData，以 `WriteImportSettingsIfDirty` 持久化并由 Importer 读回验证，不进行整包重导。
生成前扫描输出目录内 TMP_FontAsset，仅按源身份复用；多个同源副本会报告歧义，需人工决定保留对象，工具不任意选择或删除。
同名被其他身份或未知身份占用时，改用 `<文件名去扩展名> (<源GUID前8位>).asset`；
回退名仍被占用则抛出包含源路径、目标路径与身份的异常。无标记资产按未知身份处理，不按名称静默复用。
同一源 GUID 在项目中共享一份资源；TTF 和许可证继续引用包内源，不重复复制。
生成器复制字体及其 Atlas/材质子资源，递归重定向共享 fallback 和字重引用，保持皮肤/槽位 ID。
Assets 中的字体若间接依赖包内共享 fallback 或字重，也会生成隔离副本；原 Assets 字体不被重写，循环引用按源身份复用。
已有项目生成资源不会被覆盖。生成资源保持 Dynamic 和 Multi Atlas 设置，并启用构建清理；
Editor 动态缓存、构建清空及 Player 内存中的运行状态均由这些项目资产及 TMP 原有生命周期管理。

普通保存经过 OnWillSaveAssets 时，如果 EmberGenerated 下已有动态字体只有当前图集页标脏且源字体有效，编辑器跳过该文件，保留内存缓存。字体主资产、材质或其他子资源一起标脏时照常保存。直接指定资产保存、构建清理和已有磁盘差异不由此回调处理。
不额外手动销毁共享源材质/Atlas，不引入每帧刷新或第二套字体渲染器。

已有工程定向迁移，先备份项目字体库与待迁移 Prefab：

旧布局 `outputFolder/<源GUID>/<源文件名>` 在 GUID 能解析到真实源、文件名及源字体文件一致、
副本材质/Atlas 确认为自有子资源时，通过 `AssetDatabase.MoveAsset` 迁到扁平目标并写身份标记。
Catalog 已经引用旧生成副本时同样执行这一步，早于普通项目字体的直接返回；
移动保留字体 GUID、材质/Atlas FileID 及 Prefab/Catalog 引用，不重写既有字库数据。
同名冲突遵循上述短 GUID 回退；迁移后只删除已经验证为空的旧 GUID 目录。
输出目录中的普通自有字体保持原位且不打标；无法确认来源的旧布局对象明确报告为人工处理项，不能猜测覆盖。
再次执行不会重复移动、复制或写字体/meta。当前使用 userData 身份；没有证据表明导入覆盖该标记时，不引入 `.ember-fontmap.json`。

```csharp
// Editor-only；先迁移库，再迁移指定目录内的固定字体/普通 TMP 引用。
var catalog = AssetDatabase.LoadAssetAtPath<EmberFontSkinCatalog>(
    "Assets/GameResource/Resources/Config/FontSkins/EmberFontSkins.asset");
EmberWritableFonts.EnsureProjectFonts(catalog);
EmberWritableFonts.MakePrefabsWritable("Assets/GameResource/Resources/UI");
EmberFontSkins.Reload();
```

`MakePrefabsWritable` 只处理指定 Assets 目录，修改前备份 Prefab/meta 到
`Library/EmberFontSkinBackups/<批次>/`，路径见 `LastBackupPath`。保持组件/FileID、输入框/Binding
引用、文本、颜色、字号和材质预设参数；自定义材质也生成项目副本并绑定对应项目 Atlas。
未替换组件或 Binding，不需要重新制作 UI。场景内独立固定字体、其他自定义字体调用方及 TMP Settings
全局 fallback 不在该 Prefab API 的迁移范围，必须定向核对其引用是否仍指向包源。

TMPEx 在 TMP 的 Awake/OnEnable 准备之前选择映射字体，避免先用 Prefab 中遗留的包源准备字形。
当字体没有变化时保留已有自定义材质。固定字体仍遵循其明确引用，须完成上述迁移。
没有项目库、继续直接使用包内动态 Font Asset 的工程不在资产保护验收范围内；不要只升级代码就宣称字体迁移完成。

本轮只在框架夹具生成资源并定向验证，未更改、重部署或升级 Windward。消费项目应通过正式 UPM Manager
取得0.24.3或后续包含该能力的版本，再执行资源差异迁移，保留活动模板部署身份，无需全量重新部署。
详见[三项独立回归记录](../../../../docs/implementation/b03-player-exit-font-20261028.md)。

## 阿里巴巴普惠体 3.0 可选皮肤

源字体和真实 TMP 资源位于 SharedAssets/Fonts/AlibabaPuHuiTi3/。正文 Body（1）及特殊文字 Special（3）
使用 AlibabaPuHuiTi-3-55-Regular.ttf；标题 Title（2）使用 AlibabaPuHuiTi-3-75-SemiBold.ttf。
回退链为 Regular → RegularL3 → NotoSansSymbols2，SemiBold → Regular。
RegularL3 是扩展汉字补充库，本身不包含常用汉字和拉丁字符，不应单独作为正文主字体。
这里的 Special 沿用一般文字槽位；项目独立的图标/符号槽位应保留其专用字体。

三份源 TTF 保持原字节，并通过源字体引用在构建中保留动态补字所需数据。三份 SDF 使用 Dynamic、
90 点采样、9 像素 padding、1024×1024、多图集；项目应使用工具生成的可写字体、材质、图集和完整回退链。
完整原授权在同目录 LICENSE.txt，归属与来源记录在 NOTICE.txt，字体授权不由框架许可证替代。
来源记录来自用户提供的离线发行资料，不表示本轮重新完成官网在线核验。

升级既有项目时，在项目库添加皮肤 5 后调用 SaveAndGenerate，确认 ID 无冲突并保留原默认。
为跟随全局的 TMPEx 按其原语义调用 SetFontForSkin(5, 对应槽位)，即可使用运行时
EmberFontSkins.SetSkin(5) 或字体皮肤窗口的会话切换验证，再切回原选择。
固定字体（-1）、指定其他固定皮肤及普通 TMP 保持原外观；新增皮肤不会把它们强制改为全局跟随。
当前 base 的既有 UI 使用固定字体或固定皮肤，不能把可选皮肤登记理解为现有页面已全部参与全局换肤。
确需让某个文本参与时，通过 TMPEx 的“跟随全局皮肤”配置及对应槽位接入。
