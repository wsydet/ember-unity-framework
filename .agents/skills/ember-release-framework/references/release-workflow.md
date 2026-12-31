# 发布操作细节

以下路径相对仓库根；API 调用前按当前源码确认签名，Unity 自动化需读取 unity-mcp-orchestrator 技能。

## 发布资料

- 正式流程：`docs/dev/upm-migration-plan.md`
- 模板路由与版本规则：`Packages/com.ember/Documentation~/maintenance/unityfarm-change-routing.md`
- API：`docs/dev/ember-api-reference.md`
- 技能源与分发：`Packages/com.ember/Documentation~/maintenance/ai-skills.md`
- 包：`Packages/com.ember/package.json`、`Packages/com.ember/CHANGELOG.md`
- 发布声明：`Packages/com.ember/Dependencies~/release-<版本>.json` 与 `manifest-<版本>.json`
- 发布说明：`docs/dev/release-<版本>.md`
- 当前指针：检查包 README、Dependencies README、`docs/dev/framework-progress.md` 等实际引用，勿全仓替换历史版本。

## Unity 模板事务

优先按实际包内 [项目中心无模态协议](../../../../Packages/com.ember/Documentation~/maintenance/project-operations.md)使用Preview/Apply/GetOperation。具名授权正常动作不再依赖人工点窗；真实冲突、dirty及owner问题结构化返回。模板Skill与通用Skill两类均有独立入口。恢复先查原operationId，不重复版本动作；仍使用旧GUI时按原弹窗规则处理。

候选/证据复用和时间分类见 [发布提效](../../../../Packages/com.ember/Documentation~/maintenance/release-efficiency.md)。网络账本分别记录push完成和远端核验完成；工具不可得的纯上传字节/时间写unknown。历史23.605463秒仅是旧push+核验包络。

纯编译用MCP `scope=scripts, compile=request`，资源或源码恢复先普通`AssetDatabase.Refresh()`（不传ForceUpdate），再显式编译；同一MCP execute_code内普通刷新后调用`CompilationPipeline.RequestScriptCompilation()`也可。先核实际MCP实现，不默认用all/assets强刷，也不把if_dirty名称视为温和刷新。导入账本区分实际刷新参数、零显式字体Import调用、零新增诊断图和未测量的引擎导入次数；后者写unknown，不重启字体诊断补数字。完整规则见[Unity验证](../../../../Packages/com.ember/Documentation~/maintenance/unity-validation.md)。

先从 MCP instances 和 project info 核对 projectRoot，必要时切 active instance。编辑模板前先查询当前编辑记录，保护项目 Assets。

`Ember.Core.Editor.EmberProjectSetup` 提供：

- `GetTemplates()`、`GetEditingTemplate()`：确定当前模板、description 和封存状态。
- `SaveTemplate(id, displayName, description)`：保留原完整描述，通过正式事务保存。
- `BumpTemplateVersion(id, field)`：0/1/2 分别为 major/minor/patch。只有内容需要发布且尚未封存时调用。
- `GetFrameworkVersion()`、`DeclareFrameworkVersion(id)`：声明只能从根/独立模板开始。若 package.json 已更新但 PackageInfo 缓存仍旧，可请求一次 `UnityEditor.PackageManager.Client.Resolve()`，再有界确认，不能改 hash 绕过。
- `ComputeParentSyncPlan(id)`：检查 `CanApply`、`HasConflicts`、`WillChangeChildContent`、实际内容 hash 和父快照。
- `ApplyParentSync(plan, choices, versionBumpField)`：正式应用；仅兼容声明变化且内容无变更可传空选择与 null bump。有冲突按差异处理，不默认 AcceptParent 覆盖子模板。

模板 metadata 自洽不等于磁盘内容真实。发布前通过正式模板校验确认实际内容 hash、父快照、父指针及编辑记录。跨版本同步失败不能用手写 JSON 修复。

## 验证候选提交

```powershell
python scripts/check-shared-binaries.py --revision : --checkout
python scripts/check-shared-font-config.py --revision :
powershell -NoProfile -File scripts/build-ai-skill-bundle.ps1 -Check
```

提交后对 HEAD 运行仓库规定的相应检查。出现新变更或失败才扩大/重复验证。

bundle 的 sourceCommit 必须对应已经提交的源。构建器可能因 `.agents/skills` 下无关未跟踪目录而拒绝；不要删除或提交无关文件来过关。先调查，必要时使用干净候选提交环境。CRLF 导致指纹差异时，必须证明 bundle 目标原始字节符合 manifest，源提交与工作区文本仅换行不同；不能对二进制归一化或仅凭猜测忽略失败。检查限制应如实记录。

Unity MCP 不可用时按 CLAUDE 停止编译尝试；最终必须写：

> 当前 Unity MCP 未连接或不可用，本次未完成 Unity 编译验证。请在 Unity 中手动触发编译；如果仍有报错，请将首条编译错误及其完整堆栈发回当前对话。

## Ember Starter 交付

每次正式发布在候选提交完成后、打 tag 前，从仓库根执行以下步骤。准备发布阶段尚未提交时，运行脚本只会得到旧 HEAD 的预览，不能将其作为候选交付物。使用 Python 3.11+、Git 和本地只读的第三方镜像，默认位置为同级 `ember-thirdparty-upm`，可在两个命令中分别传入 `--third-party <镜像目录>`。先确认镜像含目标版本声明所列的正式标签。首次构建需从官方 CoplayDev/unity-mcp 拉取 v10.3.0，固定提交并缓存到 upm-stage/unity-mcp.git。除 Ember、Odin、DOTween、UniRx 外，Unity MCP、Rainbow Folders、Rainbow Hierarchy 和 Console Pro 必须作为本地 tgz 交付。Unity MCP 连接需另行配置。

```powershell
$tools = ".agents/skills/ember-release-framework/scripts"
$version = (git show HEAD:Packages/com.ember/package.json | ConvertFrom-Json).version
python -B "$tools/build_starter.py"
if ($LASTEXITCODE -ne 0) { throw "Starter 构建失败" }
python -B "$tools/test_build_starter.py" "upm-stage/com.ember.template.starter-$version.tgz"
if ($LASTEXITCODE -ne 0) { throw "Starter 验证失败" }
```

脚本只读取 Git 对象，直接写归档流。框架取 HEAD 的 `Packages/com.ember`，Odin Inspector、DOTween、UniRx 取同版 `Dependencies~/release-<版本>.json` 与消费 manifest 共同指定的标签。按各自 package.json 的版本生成 `Packages/EmberPackages/<包名>-<版本>.tgz` 和 `file:EmberPackages/…` 引用。保留 Unity Registry 版本和已核准的 OpenUPM 范围，首次解析 Unity 依赖需要网络。开发机的 Assets、项目身份、锁文件、可选插件和 Git 凭据不参与组装。Assets 初始为空，使用最小项目设置并开启新输入系统，业务模板随后通过项目中心部署。

验证脚本逐项核对外层目录、版本、依赖清单和八个内包的 Git 文件内容。保存命令输出中的八个包的来源提交、版本、归档位置及 SHA256，核对框架提交与最终 tag 一致。发现同名不同内容时停止，保留原件并调查来源，必要时用 `--output-dir` 指定新的私有产物目录后重新核验。不要提交产物、上传公开附件或随 tag 推送。归档含授权插件，只交付给具备相应许可的内部成员，单独对外发送须获授权。

### 同步发布机 Starter

正式发布完成远端核验后必须执行下面的同步步骤。使用发布用户的真实 Hub 环境，沿用实际推送的远端、分支和同一次构建的归档。下例在仓库根运行，按本机情况替换参数。若 PATH 中没有 unity，给 `--cli` 传入 Hub 安装目录下的 `resources/unity.exe` 完整路径。自定义产物、镜像路径分别追加 `--archive` 和 `--third-party`。

```powershell
python -B .agents/skills/ember-release-framework/scripts/sync_starter.py --remote origin --branch main --cli unity
if ($LASTEXITCODE -ne 0) { throw "框架已发布，发布机 Starter 同步未完成" }
```

脚本再次核对 HEAD、远端分支与注解标签的提交，复验八包字节，按 `unity templates location` 查找用户模板目录。只接管 `Ember Starter <版本>/com.ember.template.starter-<版本>.tgz` 且内部身份匹配的归档。同版同摘要只验证，不重复写。拒绝降级、多个受管版本、同版异内容和备份冲突。旧包保留为原目录中的 `.tgz.bak`，不进入 Hub 模板列表。仅在对应 Unity 版本下确认唯一 READY 的 CUSTOM Starter 且路径版本一致才算完成。安装或更新不修改已有项目。

Hub 核验失败自动撤回本轮新包并恢复旧包。异常退出后先检查实际目录和 Hub 列表，若有多个版本，先核实归属和摘要并保留备份，禁止批量删除。发布账户读不到构建账户生成的归档时，用校验过的可读交付副本指定 `--archive`。同步失败不撤回远端，不重复提交、推送或升版。

### 成员安装和验收

发布机同步时会把 `scripts/starter-preview.png`（运行蓝图离线页的 E 立方体）以归档同名 PNG 安装到 Hub，校验 previewImage。同版缺图时只补图，保留已有归档。遇到同名不同内容的 PNG 则停止并保留原图。

1. 用 Hub 配套 CLI 的 `unity templates location` 查看自定义模板目录。在该目录下为 Starter 版本建独立子目录，复制发布机安装目录中通过 SHA256 核验的 tgz 和同名 png，避免相邻 package.json 干扰模板识别。无需解包或修改编辑器安装目录。仅复制 tgz 时 Hub 使用默认封面。
2. 使用与发布声明完全相同的编辑器版本，运行 `unity templates list --editor 6000.5.4f1 --custom` 检查 Ember Starter，示例版本换成当版完整 `unityBaseline`。自定义模板包头的 `unity` 也填写完整版本，包含补丁和发行后缀。
3. 成员在 Hub 新项目入口选 Ember Starter。仅在本地建项时，若源代码管理提供程序预选 GitHub，点击该行的 × 取消选择，无需填写令牌。创建后等待依赖解析和编译完成。核对八个本地包、Unity Registry、Console 及项目中心的消费身份，再按需部署业务模板。已有项目按原升级入口操作，不用 Starter 覆盖项目。
4. 首次通过 Ember/UPM Manager 升级需要 Git、网络和框架私库读取权限。选择更新的稳定版本，确认框架切换到对应 Git tag，其余三个本地包和项目依赖保持原样。归档检查不能替代 Unity 编译或消费端验收。

## 恢复中断的发布

检查 package/release 版本、当前 HEAD、工作区、local tag 与 remote branch/tag。已经创建的正确提交或 tag 直接复用。远端已一致时只续做发布机 Starter 同步与核验，缺少归档时从对应提交重建。网络错误不意味着推送没成功，先 `git ls-remote`。tag 对比使用 peeled commit（`refs/tags/v<版本>^{}`），而非 annotated tag 对象 SHA。禁止 force，禁止批量推送所有本地 tag。

元数据脚本仅生成候选声明，不证明编译、真实模板 hash、bundle 字节、依赖兼容或远端发布成功。覆盖范围、验证证据、status 必须由当前工作填写，不能把历史通过结果沿用。
