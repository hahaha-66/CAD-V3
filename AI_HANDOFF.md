# AI_HANDOFF — PureCS V3.0.5 当前交接状态

> **当前版本**：`V3.0.5`（**开发联调中 / 未封版**）
> **更新日期**：2026-12-30
> **独立项目路径**：`C:\Users\HaHa\Desktop\AI\CAD插件`（已与 V2.0 历史仓切割，不再要求同级摆放；旧 V2.0 参考仓永久只读）

## 1. 最新构建产物信息

<!-- AUTO_BUILD_INFO:BEGIN -->
| 产物 | 路径 | 体积 | 校验值 |
| :--- | :--- | ---: | :--- |
| 单文件便携版主程序 | `dist\CAD插件_V3.0.5_测试版_20261231.exe` | `1,896,448` 字节 | MD5：`bf46576d70ab2e9646426d97cdfc096f`<br>SHA256：`4C56C0AE9157AB503C61D14E56AB416773D390A5EBE99A824CDDA1D54E89E48F` |
| 内嵌 CAD 引擎 DLL | `build\PureCS.Engine.dll` | `1,032,192` 字节 | MD5：`7267f21fa68c183b2f13de792c857650`<br>SHA256：`1AA91CDE624C73C55D6F6810771BBB630BAA3B9E65A4DF9105DF9C37360DF432` |

- 源码规模：202 个 `.cs` 源文件（共 140,525 行），全 `src\` 单文件严格 `≤ 1,200` 行，零超限、零编译警告（`/warn:4 /warnaserror+`）。
- 构建信息：构建时间（UTC）`2026-12-31T15:34:28Z` · 源码指纹 `b116753e802440eabe1297f99aea7895cea58ca469284a721a6cb3ca24b82ab4`
<!-- AUTO_BUILD_INFO:END -->
> 注：同号零重编转正后，正式版 EXE 与上表测试版构建指纹字节级一致；代码定位速查见 [CODE_INDEX.md](docs/CODE_INDEX.md)。
- 目标环境：Windows XP SP3 · AutoCAD 2007 · JDPaint 5.21 · `.NET Framework 2.0`（x86）。

## 2. 已完成并验证的能力与门禁

- **Phase 0（门禁与离线测试脱钩）**：新增 `tools\capability_baseline.json` 棘轮基线与文档同步单源化（`tools\_common.ps1` 联动 `build.ps1` / `bump_version.ps1` / `release.ps1` / `static_check.ps1`）；补齐 14 组离线单元测试脱钩，离线测试达 **24/24（0 SKIP）**。
- **Phase 1（四大统一底座与首批痛点迁移）**：新增 9 个源码文件（`Core\Common\{GeometryMath,MTextNormalizer}.cs`、`JdpaintWaitOps.cs`、`Tasks\Common\{CadTaskRunner,CadLayerOps,CadPickOps}.cs`、`Ui\Controls\{ThemedMessageDialog,InlineBanner}.cs`、`JdpaintSchemeEditorForm.Layout.cs`）；`capability_baseline.json` 从 **154** 压低至 **103**，全库 `message_box` 与 `dup_ensure_layer` 归零；`JdpaintSchemeEditorForm.cs` 从 **1,200** 降至 **828** 行（移出 ≥1,100 行高危区）。随后提交 `24d5dbb` 将 `capability_baseline.json` 进一步压低至 **80**（`154 → 103 → 80`）：全库 `regex_compiled` `21 → 0` 清零、`dll_import` `4 → 2`（仅剩 `SettingsSchema.cs` 原子落盘，4/7 类归零）；`Win32WindowHelper.cs` 收口 UI 剩余 2 处 `DllImport`（`SetCueBanner` / `MoveTopMostNoActivate`）；`tools\jdpaint_regression_live.ps1` 移除旧 V2 Python 路径，切至离线 `jd_data_unit`。
- **基础架构与历史基线**：纯 C# 2.0 两段式单文件架构、`PureCS.Engine.dll` SHA256 释放、14/14 V2 黄金对拍 0 差异、11 项 1:1 找茬清零与 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 12 条防走样契约均保持生效。
- **工程护栏与文档底座**：[`AGENTS.md`](AGENTS.md)（13 条硬性规则 + 四大统一底座/能力基线/一 Bug 一守门用例）、[`CONSTRAINTS.md`](CONSTRAINTS.md)（事前预防与质量底线契约）、[`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)、[`docs\CODE_INDEX.md`](docs/CODE_INDEX.md)、[`CHANGELOG.md`](CHANGELOG.md)、[`VERSION_SUMMARY.md`](VERSION_SUMMARY.md)、`release_history.json`（已封版 `V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3`、`V3.0.4`），统一门禁走 `tools\gate.ps1 fast|verify|release`。

## 3. 当前状态与下一步待办

1. **当前版本状态**：`V3.0.4`（已封版正式版 · `2026-12-30`）已完成 4 项核心能力迭代，通过全量离线门禁（**26/26**）、UI 全矩阵巡检（0 失败）及 **Windows XP SP3 端到端实测（21/21 + 4 截图人工验图）**，已完成同号零重编转正封版：
   - **排版方向硬约束与纯直边异形刚体旋转**（`4c21d7b`、`ee31f3b`）：三大排版模式（`box_select_order`、`tail_reorder`、`compact`）统一强制左凸朝向（`A1+B1`），圆弧/弯件 100% 锁左凸、零镜像；纯直边非矩形异形件开放刚体旋转提升嵌套空间；
   - **排版紧凑度五大算法升级 + 68 件压测套件**（`d876953`）：新增 `CompactLayoutHeuristics.cs` 与 `TailRepackOps.cs`（`PackingStrategy.cs` 瘦身至 798 行），落地 Y 轴 Top-K 多尺度精搜、前沿死角废料贴合度决胜评分、纯直边斜切件 OBB 主轴旋转、策略层尾板面积门槛合并/末 2 更窄重排/末 3 并 2/450ms 溢出置顶重试与 `compact` ≤150 件 `1.0mm` 动态精细步长；68 件压测 `tail_reorder` 省 1 板 / 5.4%、`compact` 省 1 板 / 16.2%（`minGap ≥ 15.00mm`，圆弧左凸 26/26）；
   - **精雕多源路径自动发现与实时跟随**（`bbbcb93`）：新增 `JdpaintPathDiscovery.cs` / `.Probes.cs` / `.Parsers.cs`（运行进程反查 + 注册表含 `.jdp`/Uninstall/MUICache + 纯 C# 2.0 `MS-SHLLINK` `.lnk` 解析 + 非系统盘优先受控浅层扫描），自动跟随当前运行精雕实时切换 `Method.mth` 与 `ToolLib.tst`（含 `VirtualStore` 新旧择优、当前实例手动选择防覆盖保护与后台异步“重新探测”恢复自动跟随）；
   - **工程与发布优化**（`5cb325b`）：`upload_release.ps1` 支持 `~/.github_token` 兜底；离线单测扩充至 **26/26 全绿**（`test_jdpaint_data` **21/21**、`test_layout_part2` **29/29**）。
2. **下一步待办**：
   - 后续如开启新功能或源码修复周期，先执行 `tools\bump_version.ps1` 升版本号后再改码；
   - 纯文档/门禁/测试改动禁止升版本号，验通后走 `tools\static_check.ps1` / `tools\gate.ps1 fast` 核验。
3. **历史已封版**：`V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3`、`V3.0.4` 均已在 `release_history.json` 封版。

## 4. 风险提醒

- `V3.0.4` 及历史版本 `V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3` 均已在 `release_history.json` 锁定为正式版，严禁覆盖已封版产物；
- 下一轮修改 `src\` 或 `build.ps1` 前必须先运行 `tools\bump_version.ps1` 升版本号；
- 本项目已与 V2.0 历史仓独立切割，不再绑定旧 V2 远端；如需查阅旧 V2 参考仓须保持零修改。
