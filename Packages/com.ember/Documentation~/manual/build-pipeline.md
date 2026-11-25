# Ember 构建管线

入口为 `Ember/Build/构建管线`，打开 Project Settings 的 `Ember/Build` 独立页。入口及实际操作要求正式项目身份下 `ember.core` 有效。身份失效时保留当前窗口草稿；不会因此自动保存或丢弃内容。

## 配置与版本

共享项目配置为 `ProjectSettings/EmberBuildPipeline.json`，schema 1。首次打开只创建内存默认值，显式保存才写文件；文件损坏、未知 schema 或外部修改时拒绝覆盖并显示路径。环境列表默认 `dev / Dev`，稳定 ID `dev` 不可删除/改名；可添加 `test`、`staging`、`prod` 等任意合法 ID。ID 格式为 `[a-z][a-z0-9_-]{0,31}`，区分大小写且唯一；显示名去首尾空白后非空。字符串参数只作为数据传递点，不接管 SDK、服务器或凭据。

Environment 与 Build Type 是两个独立选择。任意环境都可以选择 Dev 或 Release。选中的环境删除后必须重新选择；不会默默退回 Dev。选项与输出覆盖等非关键偏好保存在项目本机 `ProjectLocalPrefs`，编号及恢复日志使用严格的独立存储。

| 字段 | 含义 |
| --- | --- |
| AppVersion | 严格三段无符号十进制，各段 0—65535，无前导零，例如 `1.2.3` |
| ResourceRevision | 0—Int32.MaxValue 的资源人工修订号，例如 `4`，不自动递增 |
| ResourceVersion / BuildVersion | 自动组合 `1.2.3.4`；第四段不是流水号 |
| BuildNo | 全项目独立成功编号序列，初始种子 0，首次候选 1，上限 2,100,000,000 |

无热更阶段的 ResourceRevision 表示同一 AppVersion 下随包资源内容的人工修订，不代表远端补丁、Baseline 或资源 hash 比较。Unity `bundleVersion` / `Application.version` 及 Android `versionName` 采用三段 AppVersion；Android `versionCode` 采用独立 BuildNo，APK/AAB 一致。Windows 文件版本沿 Unity 原生生成规则：本轮 6000.5.4f1 实际 exe 的 PE FileVersion/ProductVersion 保留 Unity 引擎版本，而 Player 内 `Application.version` 为项目 AppVersion；不承诺修改 PE 版本资源。开启按架构拆 APK 时，BuildNo 必须小于 100000。

`ProjectSettings/EmberBuildState.json` 同一笔原子写入同时保存编号高水位、成功 attempt ID 和完整成功结果。页面可显式设置初始种子或提高高水位，不能降低。提高高水位不伪造一条成功构建。候选在拿到锁后重新分配；失败/取消不推进，可被后续新 attempt 复用。删除 Library 不重置编号；跨机器/分支并行分配及商店已用最大编号由项目协调，本功能不是服务器编号服务。

## Unity 配置与支持范围

场景、平台后端、签名、质量、图形及其他 Player 配置仍由 Unity 管理。当前有效场景复用 `EmberBuildSceneRegistry`：活动独立 Profile 开启 override 时使用它的场景，否则使用全局场景。FrameworkScene 必须是首个启用场景，失效引用明确失败；不会自动同步或补场景。未保存的场景/Profile 会阻止构建。

有活动独立 Profile 时调用 `BuildPipeline.BuildPlayer(BuildPlayerWithProfileOptions)` 保留 Profile 覆盖；没有独立 Profile 时使用显式非空场景列表的 `BuildPlayerOptions`。Runner 不切平台/Profile，目标必须已经活动；切换请使用 Unity Build Profiles 并等待导入与编译。首版不支持 Server、多目标 Profile 或导出 Gradle/Split Application Binary。

| 目标 | 实现 | 验证边界 |
| --- | --- | --- |
| Windows64 Player | exe/Data，沿 Unity 当前 Mono/IL2CPP 后端 | Unity 6000.5.4f1 / Mono 已完成两个环境 × Dev/Release 及原生非 Development + GAME_DEBUG 的真实构建/运行；含无 Profile 与实际 Player/Quality 覆盖的独立 Profile。Windows IL2CPP 未实测 |
| Android | APK / AAB，沿当前架构、SDK/NDK/JDK、签名 | 本轮未执行实际 IL2CPP 构建或设备运行；实现与定向 Editor 验证不能替代产物实测 |
| Windows32、macOS、Linux、iOS、WebGL、Server、其他 | 首版拒绝执行 | 不宣称已支持或已实测 |

Dev 使用 Development 与 Lz4；脚本调试、Profiler、Deep Profiling 默认关闭并须显式选择。Release 使用 Lz4HC，拒绝所有调试位。最终 `PrepareForBuild` 再检查 Unity 实际算出的目标、子目标、场景、输出与 options；Profile 遗留 Development 等附加位无法以“请求没带该位”绕过。BuildReport 的 options 在成功提交前再次校验。表格及多语言处理器仍由 Unity 原生构建调用一次，Runner 不重复手动调用。

Unity 6000.5 没有公开的 Profile target/isMultiTarget/compression 读取入口或压缩设置 API。本适配只通过 `SerializedObject` 只读核对拓扑与压缩，字段契约变化时拒绝执行；不会写私有字段。独立 Profile 的 Compression 若与本次类型冲突，预检要求先在 Unity 对齐到 Dev=Lz4、Release=Lz4HC（或 None，让附加 options 决定），然后重试。Build Scripts Only、Symlink Sources、Code Coverage 等本工具未支持的附加位也须先在 Unity 关闭。Player/Quality 覆盖继续由 Profile 专用重载保留，不在本工具复制编辑。

输出根默认 `Builds/Ember`，每次创建 `<target>/<environment>/<type>/<resourceVersion>-b<BuildNo>-<attemptId>/` 私有目录。输出禁止项目根、项目祖先、Assets/Packages/ProjectSettings/Library/Temp/.git 内路径及 junction/symlink。不会覆盖已有目录或删除旧包。

## 事务、结果与恢复

每次尝试先创建 `Library/EmberBuildPipeline/attempts/<attemptId>/result.json`，非法版本等预检失败也有原始输入和诊断。记录无法写入时不会进入改 Unity 设置的阶段。输出目录含 request/result，失败路径仅为诊断残留；只有权威 State 提交的 Succeeded 才是成功产物。

临时变更限于实际需要的 bundleVersion、Android code/APK/AAB 和公开开发选项。先持久化 journal 的原值/拟应用值和项目/Profile/目标身份，再逐项应用回读。执行后逐项恢复；一个字段失败仍尝试其他字段，恢复失败最终 Failed 并禁止提交编号。Player 成功、产物存在、恢复完成、输入及状态未漂移后，才原子提交成功结果与编号。提交后的结果镜像失败保留 journal/警告，由恢复入口修复镜像，不回退或再次增加已提交编号。

重载/中断后存在 journal 会阻止新构建。设置页显示具名“恢复本次临时设置”；恢复先取得项目锁，要求回到原 Profile/目标，不自动切换。字段当前等于原值视为已恢复，等于本次应用值才可写回；第三值保留现场并报字段冲突。恢复不会重放 Player 构建；未提交的中断尝试记 Failed，已提交的 attempt 只修结果镜像。日志损坏或上下文冲突时保留路径供人工处理，不删除未知文件。

Profile 的临时值可能被既有构建回调合法保存。journal 保存每个临时字段的原值/应用值，以及其他全部序列化内容的规范化 SHA-256；恢复同时核对活动对象和从磁盘读取的独立序列化对象，接受原值/应用值的合法组合。PlayerSettings 覆盖单独核对其真实对象内容，Profile 内的 YAML 缓存不单独授予覆盖权限。磁盘还保留文本不变量，仅遮蔽明确临时标量的值，额外注释和编码变化也会阻断覆盖。引用以 GUID/local ID 规范化，journal 不保存整份 PlayerSettings 或密码。第三值或其他内容变化会阻断自动覆盖；保存前仍核对刚读取的精确文件指纹，防止读取后发生磁盘变化。

若磁盘仍是合法应用态，恢复会先持久化 `PersistRestoration` 阶段，再只对本次 Profile 调用 `SaveAssetIfDirty`，保存恢复后的平台字段及 PlayerSettings 覆盖，并重新读取磁盘验证原值，最后恢复原 dirty 状态。不会为此调用全局 `SaveAssets`。保存期间中断后，具名恢复从同一份 journal 重新判断原态/应用态，不依赖原进程的静态状态；已完成恢复可重复核对。旧 journal 若没有新的安全持久化基线，明确要求人工复核，不猜测或清除未知记录。

Unity 6000.5 加载 Profile 时会为非空宏数组派生 `m_HasScriptingDefines=true`，只对这一确定缓存情况做规范化；完整宏数组及空数组时的标记仍参与保护。第三方初始化若在构建中新增宏，也属于额外内容变化，会保留 journal 并阻止自动覆盖。

取消在预检后、应用前和调用 Unity 前的边界响应；底层同步 BuildPlayer 期间使用 Unity 自带 Cancel，并以真实 BuildReport.Cancelled 为准，不承诺 UI 可抢占编译器/Gradle。恢复和提交阶段不接受新的取消破坏一致性。

构建信息通过 `BuildPlayerProcessor` 将工作目录 JSON 附加到 StreamingAssets 的 `Ember/build-info.json`，不往 Assets 生成临时 C#/Resources。`EmberBuildInfo.LoadAsync` 显式读取安装包并返回数据或缺失/无效状态，包含环境、类型、版本、编号、平台/Profile、时间及 Unity/Ember 版本，不含本机路径或预知的成功状态。原生入口不虚构 Environment/BuildNo，也不推进 Ember 编号；metadata 缺失不影响 GM 资格。

## GM 边界

`EmberDevelopmentPolicy.IsEnabled` 在 Editor 为 true，Player 必须有真实 DEVELOPMENT_BUILD 分支且 `Debug.isDebugBuild` 为 true。环境名、metadata、PlayerPrefs 与 GAME_DEBUG 都不授予 GM。GM 具体业务接线属于 base，见当前模板的 soft-glass-ui 文档。

Release 将注册/执行、provider 枚举、确认回调、时间修改、收藏 I/O、手势和旧/新 GM 页执行体编译排除；保留 DTO/interface、Binding partial、GUID、MonoBehaviour 序列化字段和无副作用接口。GM Prefab、字体、图片等资源首版仍可能进入产物，不承诺全面裁剪或包体缩减。普通 UI 初始化、背景和设置页帧率策略不因 Release 被停用。

I1 的编译、定向测试及真实 Player 签收状态由本轮实施证据单独记录。Editor 中的条件编译/模拟执行器测试不能作为非 Development Player 已验证的证明。
