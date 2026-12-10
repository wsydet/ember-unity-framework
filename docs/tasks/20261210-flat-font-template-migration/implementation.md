# 实施记录

- 任务：`20261210-flat-font-template-migration`（简化模式，当前对话完成）
- 日期：2026-12-10（Asia/Shanghai），Unity 6000.5.4f1，框架包 0.30.3
- 授权来源：用户选择“框架端根治：迁移框架工程 Assets 的旧布局 + 重封存模板”与“保存 + Bump（patch）”；消费端由用户自行处理，不在本任务范围

## 实际步骤

1. 基线核对：工程编辑副本为 visual-novel 0.23.6；工作区仅有 9 个字体 `.asset` 的 Unity 重序列化改动；8 个模板字库均为 `<源GUID>/<字体>.asset` 旧布局。
2. 通过项目中心无模态协议加载 `base`（operation `2ad90ddb9b0f4d41b2b3e5b5b8fe3b87`）：文件提交后停在 `awaiting_scene_restore`。
3. `scene_restore` 首次预览被 `scene_business_changed` 阻断：Unity 导入时给 3 个空夹具目录自动生成 15 个 `.meta`（22:56:34），改变了业务指纹。经用户明确授权一次例外：`AssetDatabase.DisallowAutoRefresh()` → 15 个 meta 移入 `.utmp/font-flat-20261210/meta-backup` → `scene_restore`（operation `91e95cc6483c4b458d6254dff6b9b1a8`，completed）→ meta 原样放回 → `AllowAutoRefresh()`。
4. 在 base 工程 Assets 执行 `EmberWritableFonts.EnsureProjectFonts(catalog)`：8 个副本一次迁移为扁平名，写入 `userData: ember-font:<源GUID>`，GUID 全部保持不变，空 GUID 目录被删除。
5. 项目中心 `save`（operation `6b191d17b03147b6957f7abfdea1ce14`）→ `bump` patch（`f1b573503be140d4a741e49917c4635a`）：base 0.13.6 → **0.13.7**，`contentHash == versionedContentHash`。
6. 按父先子后做 `parent_sync`：
   - ui-game 0.3.7 → **0.3.8**（`f2363aeb50064cfbb5c90fd49316a0e8`）
   - hidden-object 0.1.5 → **0.1.6**（`b20eb834499147d2a90850b89e74995b`，结果为 `committed_postprocess_failed`：文件已提交；复跑预览返回 `no_change`，确认内容已落盘且幂等）
   - topdown-2d 0.2.5 → **0.2.6**（`cc6b647332d04208b29521cf6691b9b4`）
   - platformer-2d 0.14.5 → **0.14.6**（`6a626c5c8fae4813ad44914dae90e9b7`）
   - source3d-2p5d 0.7.7 → **0.7.8**（`d681ed678f4a4b849604849da03434fa`）
   - lane-defense-2d 0.2.5 → **0.2.6**（`ee7bdf03ff0749ebae0c6077c7793a45`）
   - visual-novel 0.23.6 → **0.23.7**（`af21d2530c964683b9393579bb0751e6`）
7. 恢复工程编辑副本：加载 visual-novel 0.23.7（operation `eb19d072af744c99b0655619199cdbdd`）+ `scene_restore`（`ba8c8e91c365480b99b665021cf1e68d`，completed），本次未再触发 meta 指纹问题。

## 冲突裁决

`parent_sync` 分类器先判 GUID 再判改动来源，模板间既有的目录/资源 GUID 分歧会以 `ConflictGuidMismatch` 出现。裁决原则：

- 目录与皮肤库资源（`Game/Generated`、`Game/Generated/FontSkins`、`Game/UI/Runtime/Module`、`.../Config/FontSkins`、`.../FontSkins/EmberFontSkins.asset`、`.../UI/Common/Fonts`）：`KeepChild`，保留子模板自己的 GUID 与皮肤库内容。
- 旧布局字体目录与文件（visual-novel 的 `a32ba8ab…`、`c7a84069…`；lane-defense-2d 的 `521ea884…`、`a32ba8ab…`、`c2f8d501…`）：`AcceptParent`，删除子模板被本地改写过的旧路径副本，改用父模板扁平新文件。这些本地差异只是 TMP 重序列化字节，语义相同。

## 落盘结果

| 模板 | 版本 | 父级 | 封存 | GUID 目录 | 扁平字体 |
| --- | --- | --- | --- | --- | --- |
| base | 0.13.7 | — | 是 | 0 | 8 |
| ui-game | 0.3.8 | 0.13.7 | 是 | 0 | 8 |
| hidden-object | 0.1.6 | ui-game 0.3.8 | 是 | 0 | 8 |
| lane-defense-2d | 0.2.6 | 0.13.7 | 是 | 0 | 8 |
| platformer-2d | 0.14.6 | 0.13.7 | 是 | 0 | 8 |
| source3d-2p5d | 0.7.8 | 0.13.7 | 是 | 0 | 8 |
| topdown-2d | 0.2.6 | 0.13.7 | 是 | 0 | 8 |
| visual-novel | 0.23.7 | 0.13.7 | 是 | 0 | 8 |

- 全部 8 个模板与 7 个 `ParentSnapshot~` 均为扁平字库；每个模板的 `EmberFontSkins.asset` 字体引用 100% 可解析（missing=0）。
- 各模板 `parentContentHash` 与新父 `contentHash` 一致。
- 视觉小说工程编辑副本恢复为 visual-novel 0.23.7，工程 Assets 字库同为扁平布局。
- 附带变化：Unity 在导入期为 3 个空夹具目录生成的 15 个 `.meta` 已随 base 模板封存并同步到各子模板（空目录 meta，无资源引用）。

## 未完成 / 边界

- 已按用户单独授权完成框架发布：版本 **0.30.4**，提交 `63c1f0561`，annotated tag `v0.30.4`（peeled commit 与提交一致），`origin/main` 已核对。
- 发布资料：`docs/dev/release-0.30.4.md`、`Packages/com.ember/CHANGELOG.md`、`Dependencies~/release-0.30.4.json` 与 `manifest-0.30.4.json`；版本指针同步至 README、`framework-progress.md`、`upm-migration-plan.md`。
- 发布前检查：`check-shared-binaries.py --revision : --checkout`、`check-shared-font-config.py --revision :`、`build-ai-skill-bundle.ps1 -Check`（14 技能 / 38 文件）全部通过。
- 消费端 `Call-Me-Heartless` 的既有 GUID 布局仍由用户自行迁移（本任务明确排除）；升级到 v0.30.4 后跑一次字体生成入口或补丁部署即可懒迁移。
- `docs/dev/release-0.30.0.md` 属历史发布文件，按维护约定保持不可变；其“其余模板旧布局字库未批量迁移”的表述已由 0.30.4 发布说明覆盖。
