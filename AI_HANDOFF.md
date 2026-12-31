# AI_HANDOFF — PureCS V3.0.5 当前交接状态

> **当前版本**：`V3.0.5`（**开发联调中 / 未封版**）
> **更新日期**：2027-01-01
> **独立项目路径**：`C:\Users\HaHa\Desktop\AI\CAD插件`（已与 V2.0 历史仓切割，不再要求同级摆放；旧 V2.0 参考仓永久只读）

## 1. 最新构建产物信息

<!-- AUTO_BUILD_INFO:BEGIN -->
| 产物 | 路径 | 体积 | 校验值 |
| :--- | :--- | ---: | :--- |
| 单文件便携版主程序 | `dist\CAD插件_V3.0.5_测试版_20270101.exe` | `1,904,640` 字节 | MD5：`0369a4603af2e0ea9e6ec4a662540f9b`<br>SHA256：`F00C08705B0E39D470DC0343920FFBB7D13BAB673D6E821E33A58BF757ED9B65` |
| 内嵌 CAD 引擎 DLL | `build\PureCS.Engine.dll` | `1,032,192` 字节 | MD5：`91e18160ac074414135d80d36a0f65f9`<br>SHA256：`7C748AC6957893FAD9D5AFE60B9A930E6966795260072E37932DBD761B755876` |

- 源码规模：202 个 `.cs` 源文件（共 141,025 行），全 `src\` 单文件严格 `≤ 1,200` 行，零超限、零编译警告（`/warn:4 /warnaserror+`）。
- 构建信息：构建时间（UTC）`2026-12-31T16:10:09Z` · 源码指纹 `790f89ad8c86a17740644f1712a220551d8c6dd52b35caf271dfd0aff08cdd5b`
<!-- AUTO_BUILD_INFO:END -->
> 注：同号零重编转正后，正式版 EXE 与上表测试版构建指纹字节级一致；代码定位速查见 [CODE_INDEX.md](docs/CODE_INDEX.md)。
- 目标环境：Windows XP SP3 · AutoCAD 2007 · JDPaint 5.21 · `.NET Framework 2.0`（x86）。

## 2. 已完成并验证的能力与门禁

- **Phase 0（门禁与离线测试脱钩）**：新增 `tools\capability_baseline.json` 棘轮基线与文档同步单源化（`tools\_common.ps1` 联动 `build.ps1` / `bump_version.ps1` / `release.ps1` / `static_check.ps1`）；补齐 14 组离线单元测试脱钩，离线测试达 **24/24（0 SKIP）**。
- **Phase 1（四大统一底座与首批痛点迁移）**：新增 9 个源码文件（`Core\Common\{GeometryMath,MTextNormalizer}.cs`、`JdpaintWaitOps.cs`、`Tasks\Common\{CadTaskRunner,CadLayerOps,CadPickOps}.cs`、`Ui\Controls\{ThemedMessageDialog,InlineBanner}.cs`、`JdpaintSchemeEditorForm.Layout.cs`）；`capability_baseline.json` 从 **154** 压低至 **103**，全库 `message_box` 与 `dup_ensure_layer` 归零；`JdpaintSchemeEditorForm.cs` 从 **1,200** 降至 **828** 行（移出 ≥1,100 行高危区）。随后提交 `24d5dbb` 将 `capability_baseline.json` 进一步压低至 **80**（`154 → 103 → 80`）：全库 `regex_compiled` `21 → 0` 清零、`dll_import` `4 → 2`（仅剩 `SettingsSchema.cs` 原子落盘，4/7 类归零）；`Win32WindowHelper.cs` 收口 UI 剩余 2 处 `DllImport`（`SetCueBanner` / `MoveTopMostNoActivate`）；`tools\jdpaint_regression_live.ps1` 移除旧 V2 Python 路径，切至离线 `jd_data_unit`。
- **基础架构与历史基线**：纯 C# 2.0 两段式单文件架构、`PureCS.Engine.dll` SHA256 释放、14/14 V2 黄金对拍 0 差异、11 项 1:1 找茬清零与 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 12 条防走样契约均保持生效。
- **工程护栏与文档底座**：[`AGENTS.md`](AGENTS.md)（13 条硬性规则 + 四大统一底座/能力基线/一 Bug 一守门用例）、[`CONSTRAINTS.md`](CONSTRAINTS.md)（事前预防与质量底线契约）、[`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)、[`docs\CODE_INDEX.md`](docs/CODE_INDEX.md)、[`CHANGELOG.md`](CHANGELOG.md)、[`VERSION_SUMMARY.md`](VERSION_SUMMARY.md)、`release_history.json`（已封版 `V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3`、`V3.0.4`），统一门禁走 `tools\gate.ps1 fast|verify|release`。

## 3. 当前状态与下一步待办

1. **当前版本状态**：`V3.0.5`（开发联调中 / 未封版 · `2027-01-01`）已完成两项核心闭环修复，通过全量离线门禁（**28/28 PASS**）及 **Windows XP SP3 端到端实测（21/21 + 4 截图人工验图通过）**，待执行 `tools\release.ps1 -Promote -Archive` 同号零重编转正封版：
   - **大图聚合分批框选安全与全 8 卡跨层隔离**（`b7fe36e`）：新增 `AlignBatchSafety.cs`、`LayoutBatchSafety.cs` 与 `TaskBatchIsolation.cs`，修复水平对齐在目标层已有旧图形时的 `contour/label set mismatch` 误报回滚并支持向下避让与 `BH*` 续号；修复自动排版叠盖与板号重号并补齐文字空间邻域过滤与超板隔离回滚；全部 8 卡注入上下游安全排除层、`DimAssocProtector` 局部化、`Task06Dimension` 防重标及 `Task08CleanImpurity` 保留隔离层关闭/冻结态；新增 `tools\test_batch_safety\`（180 断言）；
   - **宿主进程退出死锁与 XP COM 残留修复**（`7c23d06`）：消除 `StartPointClickMonitor.Stop()` 持锁 `Join` 死锁与 `CadHotkeyController` 交叉锁 AB-BA 互锁；`HotkeyManager`/`StartPointClickMonitor` 改用 `PeekMessageW` + `MsgWaitForMultipleObjects(80ms)` 与 `MarkShuttingDown()` 消除 `GetMessageW` 永挂与启停竞态；`AcadComLauncher` 退出即刻排空积压队列防 `.NET 2.0`/XP COM RCW Finalizer 挂起；`HostCoordinator` 改并行停机信号 + 共享短预算（正常 800ms / 关机 400ms）；`MainForm` `_themeSaveLock` 改限时 `Monitor.TryEnter`；`Program.cs` 退出期静默抑制弹窗并在释放 `Mutex`/刷盘日志后兜底 `Environment.Exit(0)`；新增 `tools\test_host_exit\`（5 用例全绿 `0~613ms`）。
2. **下一步待办**：
   - 执行 `tools\release.ps1 -Promote -Archive` 校验指纹零重编同号转正封版并生成双 zip；
   - 后续如开启新功能或源码修复周期，先执行 `tools\bump_version.ps1` 升版本号后再改码；纯文档/门禁/测试改动禁止升版本号。
3. **历史已封版**：`V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3`、`V3.0.4` 均已在 `release_history.json` 封版。

## 4. 风险提醒

- `V3.0.4` 及历史版本 `V3.0.0`、`V3.0.1`、`V3.0.2`、`V3.0.3` 均已在 `release_history.json` 锁定为正式版，严禁覆盖已封版产物；
- 下一轮修改 `src\` 或 `build.ps1` 前必须先运行 `tools\bump_version.ps1` 升版本号；
- 本项目已与 V2.0 历史仓独立切割，不再绑定旧 V2 远端；如需查阅旧 V2 参考仓须保持零修改。
