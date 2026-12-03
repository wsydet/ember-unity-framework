# 发布候选独立 A1：0.29.1 / hidden-object 0.1.1

2026-11-30（Asia/Shanghai）。复用独立对话 `01a22bf7-2ab8-7062-b2a1-88bcf40aabef`，按本任务 scope、04-release-candidate-review 提示与发布技能完成只读审查。

**结论：P01–P05 发布候选通过，无阻断问题，可继续已授权的 P06 选择性提交、annotated tag 与 atomic push。当前仍未提交/打 tag/推送，不称已发布。** 本报告只审候选，根负责后续调度和最终发布核验。

## 审查身份与精确候选

- 框架 `0.29.1`，寻物模板 `hidden-object 0.1.1`（preview）；baseCommit/当前HEAD仍 `f0e347a69a5f7cbd502ad47ff99f1a076d147635`，分支仍 `codex/release-0.26.0`。
- `candidate-files.json` SHA-256 **980f36ad433d5edbfb3f2bc10424e9039791cdb6a4777ac78ef5d055be146321**，2563文件、73,266,718原始字节，**2557新增＋6修改，无删除**。
- 组成：完整新模板及ParentSnapshot 2548文件、正式玩法任务文档6文件、发行资料9文件。对完整实际文件集合、全部工作区raw SHA/长度、全部Git对象SHA-1及blob SHA-256逐项独立核对，无差异。
- 直接用现存私有 index/objects 运行只读Git diff/cat-file；候选私有index差异恰好等于上述清单，没有额外路径。主index SHA首尾均 `141061eca9977760b8a37cdc5e7754a4630347fc990c90de17b205d25e16ffce`，私有index SHA均 `4d81e92f894dcba24c017e6258e1577ad51e0f31966520d91bd5a341452763de`，主暂存0、HEAD未变。没有创建新候选index、写objects、暂存或commit。

## P01–P05 逐项结论

| 项 | 结论 | 独立证据与边界 |
| --- | --- | --- |
| P01 基线/身份/保护 | 通过 | 读取capabilities、native-before、templates-before与baseline，工程路径/embedded包、原暂存0及正式editing身份一致。重新核3332项开场文件/删除状态，仅3项已授权变化：正式Bump更新metadata及编辑记录、formal delivery文档更新。778排除路径当前SHA/缺失状态与清单一致且不在候选；其中777保留原件，编辑记录为唯一授权更新排除项。直接比较native-before/after：24字体、761组件、场景dirty、Input/devices均一致。49用户文件的R1证明仅是对归档基线核对，没有fresh user-before，不冒称本轮fresh前后比较。A1无Unity操作或写档。 |
| P02 正式模板封存 | 通过 | Bump原件唯一operation `b93a5b44c825431eb36aca55482df4f7`，completed/filesCommitted/cleanup completed，import/compile not_required，目标0.1.1。当前metadata、发行声明、正式内容校验原件一致：child current/sealed `af8546053deae55359a463e0f159d4d1`；parent ui-game0.3.2/`e0cdcc1f8db23a24b444ed4a188660b2`。graph issues0、Synced/no conflicts/WillChangeChildContent=false；Synced时CanApply=false不视作失败。其他七模板metadata对开场SHA不变，全部sealed，声明字段逐项匹配。模板Skill Preview no_change/零差异，无需Apply。未重新Save/Bump或手改快照。 |
| P03 版本/发行声明 | 通过 | 官方版本脚本Check/正式写入原件与actual package0.29.1相符；manifest57依赖只有com.ember tag变化，其他字段及第三方声明/可选安装目标均与0.29.0相同。CHANGELOG、包README、Dependencies README、framework-progress、upm-migration-plan和当版说明指向0.29.1，历史条目保留。说明区分候选与远端发布身份、preview模板部署和业务迁移；新release说明5个本地链接可读。bundle sourceCommit `3e20e2e9890d7d1e8728f111aa82a65f3cf814cc` 为实际已存在commit，bundle记录38文件/14技能，不伪造新源身份。 |
| P04 验证/复用 | 通过限定范围 | 直接核MCP compile-request/confirmed原件：普通Refresh＋显式编译10:56:07Z请求，started1796036169159 / finished1796036172366 / domainAfter1796036223801，Console error0、ready、实际embedded com.ember0.29.1，Runtime MVID `410b5fb9-8a6f-4a03-ab32-3f20f10a279f`、Editor `8e060f24-8cc1-4f46-99f6-fdff9795c2fc`。这是R1本轮编译证据，A1未发新编译请求。共享二进制具名重试、字体静态策略、bundle Check原日志/exit0有效，首次清理失败和工具错误保留。最终候选在9项检查输入scope相对HEAD零差异，故复用对应检查；两层attributes工作字节仅CRLF与HEAD不同。独立复核归档614源/资源当前exact，378源同时与正式快照exact，复用原已验收编辑器V01–V08而非重测三关。 |
| P05 候选可审查性 | 通过 | 所有raw与Git blob清单一致，完整2548模板raw=blob、无LFS pointer；模板实际磁盘集合完整。独立读取R1已留的autocrlf=false/true两份完整检出，2548×2全部SHAexact，正式校验器四根原件均给出原child/parent hash。其余11个普通文本raw/blob差异全部仅CRLF归一化，不把归一化SHA混作模板hash。新模板专用既有attributes禁止filter/text，不能用SharedAssets检查代替此证明。 |

## 范围与潜在风险核对

当前根Assets属于加载寻物后的开发副本，含既存夹具删除、本机设置和字体状态；候选不含任何根Assets、ProjectSettings、SharedAssets草稿、脚本缓存或未知删除。候选仅完整包快照和必要ParentSnapshot承载消费实现，沿已发布ui-game同类交付方式，不依赖开发副本才能取得寻物源码。

新模板含三个继承父UI制作工具的 `.utmp` 字面量，R1原件已逐项与ParentSnapshot核对相同，属于可选制作回执输出/显式resume；不是本任务临时路径输入。正式寻物产品源不依赖旧任务私有工具。共享资源/脚本/技能源/bundle的候选内容未变，必要依赖由完整模板及包基线交付。A1没有将“当前Assets编译成功”外推为全消费端部署认证。

旧玩法归档仅读取freeze及两个小manifest和必要源指纹；没有重hash/复制/改写5GB证据包，也没有重建旧工作目录。保护和tooling原件清楚保留自动导入次数unknown、首次OS临时清理残留状态unknown。字体检查只证明静态策略，不新增渲染/PlayMode认证；完整矩阵/性能、自然补空及取消回滚仍延期。

**旧seed -1413436804在64M下仍AdaptiveQualityUnmet，未修复；另一次正常新局-1133619150成功只代表该次恢复，随机成功率未知。9.5708/8.8907ms仍超过8ms。** 当版说明、release JSON、CHANGELOG和正式backlog均保留，未声称全部33AC、Windows/真机/消费部署通过。发布不解除这些限制。

## 问题与后续

本轮未发现需要建立返工问题ID的新增缺陷；无阻断/非阻断产品改动建议。旧问题和延期继续由正式backlog承接。

审查仅绑定本报告SHA的2563文件及对应blob集合；后续候选/提交改变需检查受影响项。P06仍须fresh核远端main、选择性提交准确清单、核实际commit、创建唯一annotated v0.29.1并atomic推送main和单tag，最后核main/tag peeled commit相同。现有授权已具备，不重复请求用户批准；A1不代执行这些操作或预签远端成功。

证据：[evidence/release-a1/README.md](../../../.utmp/ember-task-archives/20261130-release-hidden-object/evidence/release-a1/README.md)。本阶段正常结束交根，无反向消息/新阶段/自行归档。

## 根收取后的发布结果

根已收本候选审查并续派R2正式发布。框架0.29.1与寻物0.1.1 preview已通过实际origin/main和annotated v0.29.1发布，commit为cbc1354aecad970873ece66bed55cba1e19ac3bf；root独立远端和提交blob核对通过。此段承接后续结果，不把原A1候选审查冒称为推送执行。最终网络/归档回执见[发布记录](README.md)。
