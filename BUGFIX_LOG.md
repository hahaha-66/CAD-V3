# CAD插件 PureCS — Bug 修复台账（BUGFIX_LOG.md）

> **硬性规则**：每次修复任何真实缺陷，必须在本文件顶部追加记录（包含：日期、版本、所属任务/模块、问题现象、根本原因、修改文件、验证方式）。本文件严守纯缺陷台账边界，不混入纯功能迭代或重构计划。每项字段精炼表述（建议单条 ≤ 600 字节），避免堆砌长日志。

## 记录模板

```markdown
### [YYYY-MM-DD] VX.Y.Z — 简短标题
- **模块**：`src/...`
- **现象**：一句话描述复现现象
- **根因**：一句话定位直接原因
- **修改**：`file1`、`file2`（简述改动）
- **验证**：执行的命令/测试及通过结果
```

## 修复记录（按时间倒序）

### [2027-01-01] V3.0.5 — 修复 `CAD插件.exe` 关窗/XP 关机时多处持锁死锁与 COM 残留导致无法关闭进程
- **模块**：`src/Jdpaint/StartpointClick.Part2.cs`、`src/Jdpaint/HotkeyManager.cs`、`src/App/Host/CadHotkeyController.cs`、`src/App/Host/AcadComLauncher.cs`、`src/App/Host/HostCoordinator.cs`、`src/App/Host/Program.cs`、`src/Ui/MainForm.cs`、`src/Ui/Jdpaint/JdpaintWorkspaceController*.cs`
- **现象**：Windows XP 下关闭 `CAD插件.exe` 或关机时进程长时间卡死甚至窗口消失后仍在后台残留，导致无法删除 EXE 文件并触发 XP 关机阻断提示。
- **根因**：`StartPointClickMonitor.Stop()` 持 `_lock` 调 `Join(1000)` 与 `finally` 抢 `_lock` 必然死锁；`HotkeyManager` 在 `useHook == true` 时阻塞无超时 `GetMessageW` 忽略 `stopEvent`；`CadHotkeyController.Dispose()` 持 `_sync` 调 `Stop()` 与 `OnManagerError` 交叉锁互锁；`AcadComLauncher` 退出未清空积压队列且挂起 STA 线程的 COM RCW 在 `.NET 2.0` CLR 关闭阶段引发 Finalizer 挂起；`HostCoordinator.Dispose()` 串行 4 处 `Join` 叠加主题写盘锁超 XP 5s 关机阈值，且 `OnUiThreadException` 在退出期仍弹模态 `MessageBox`。
- **修改**：全面消除持锁 `Join` 并为 `StartPointClickMonitor` 补每线程独立停止令牌与加锁写 `_threadId`；`HotkeyManager`/`StartPointClickMonitor` 改用 `PeekMessageW` + `MsgWaitForMultipleObjects(80ms)` 响应停止信号并新增 `MarkShuttingDown()` 消除启动/关闭竞态；`AcadComLauncher` 退出即刻排空取消积压队列并幂等记录挂起 STA 态；`HostCoordinator` 改为并行发停机信号 + 共享短预算（正常 800ms / 关机 400ms）统一回收；`MainForm` 对 `_themeSaveLock` 改用限时 `Monitor.TryEnter`；`Program.cs` 退出期静默抑制 UI 异常弹窗，释放单实例 `Mutex` 并刷盘日志后若仍有外部 COM/钩子线程挂死则兜底 `Environment.Exit(0)`；新增离线单测 `tools/test_host_exit/`（5 用例）。
- **验证**：先红后绿——修复前 `tools\test_host_exit\test_compile_and_unit.ps1` 0/5 复现全部 5 处死锁/挂起；修复后 5/5 全绿（`0~613ms`）；`tools\gate.ps1 verify`（**28/28 PASS**）、`build.ps1` 零警告及新版测试 EXE 连续 3 轮本机启动 → `WM_CLOSE` 退出（`~100ms`、退出码 0）→ 零延迟立即删文件全部通过。

### [2026-12-31] V3.0.5 — 修复大图聚合分批框选下水平对齐 `contour set mismatch` 报错及全 8 张任务卡同类/跨卡冲突
- **模块**：`src/Core/Align/AlignBatchSafety.cs`、`src/Core/Layout/LayoutBatchSafety.cs`、`src/Core/Common/TaskBatchIsolation.cs`、`src/Tasks/Task01Bh*.cs`、`Task02Inset*.cs`、`Task03Cut*.cs`、`Task04Align*.cs`、`Task05Layout*.cs`、`Task06Dimension*.cs`、`Task08CleanImpurity*.cs`、`src/Tasks/Common/{DimAssocProtector,CadEntityUtils}.cs`、`src/App/Engine/PluginCommands*.cs`
- **现象**：用户将多批图纸聚合于同一 DWG 并分批局部框选操作时：（1）`Task04Align` 在 `水平对齐图层` 已有旧图形时触发 `contour/label set mismatch` 回滚或旧守卫拦截，且相邻分批坐标叠盖、`BH1` 撞号；（2）`Task05Layout` 分批板材叠盖、默认矢量字模式下板号固定从 `板1` 重号、同层区外文字可窜入配对；（3）全 8 卡交互入口未按上下游隔离终态输出层，`Task02Inset` 易误选前批内缩图形，`Task01Bh`/`Task03Cut` 关联标注保护波及选区外全图，`Task06Dimension` 重框重复叠标（受 AutoCAD 2007 `TextPosition` 挪移 `DimLinePoint` 影响）且 cutline 全图扫切割线，`Task08CleanImpurity` 二次清理强制重新打开已关闭的 `杂质隔离层`。
- **根因**：`Task04Align` 复核做全图层句柄集合严格相等校验且规划器未按选图放行守卫、未读取既有包围盒/编号；`Task05Layout` 未扫描既有板框包围盒与顶层外框数、交互扫描未按选区邻域过滤文字；各卡入口仅排 `clean_layer` 且缺乏局部范围约束与既有状态快照。
- **修改**：新增 3 个纯 C# 2.0 决策模块（`AlignBatchSafety`、`LayoutBatchSafety`、`TaskBatchIsolation`）与 `CadEntityUtils.TryReadEntityBounds2D`（含 `FixDbTextZeroOriginExtents` 与冻结层兜底）；落地水平对齐增量复核/向下避让/`BH*` 续号与分批放行、自动排版向右避让/顶层板框计数续接板号/文字邻域过滤/超板避让与回滚、全 8 卡上下游防自排除图层矩阵、`DimAssocProtector` 选区局部化、`Task06Dimension` 含 `TextPosition` 双坐标与圆心直径防重标/cutline 局部化及 `Task08CleanImpurity` 保留隔离层关闭/冻结态（带 `!IsLayerCurrent` 保护）；新增离线单测 `tools/test_batch_safety/`（180 断言）。
- **验证**：先红后绿——`tools\test_batch_safety\test_compile_and_unit.ps1` **180/180** 通过；`build.ps1` 零警告、`static_check` / `floor_guard` / `arch_rules` / `parity_gate` 全绿；`tools\run_tests.ps1` **27/27 PASS**；`tools\test_ui_matrix\compile_check.ps1` **168 视图 0 失败**；本机独立 AutoCAD 2007 空白图 4 场景端到端实测（DQ 11+4=15 避让与 `BH2..BH12`、PB 避让 600mm 与矢量字 `板2` 续接、BZ 二次运行跳过 4 个重复尺寸、JT 保留隔离层关闭与锁定）**4/4 全部 PASS**。

### [2026-12-30] V3.0.3 — 清零 3 处存量 UI 布局缺陷（FaultAdvisorForm 重叠、LogViewerForm 与 QuickParamDialog 标签截断）
- **模块**：`src/Ui/FaultAdvisorForm.cs`、`src/Ui/LogViewerForm.cs`、`src/Ui/QuickParamDialog.cs`
- **现象**：（1）`FaultAdvisorForm` 列表中 `CAD定位` 按钮与左侧文本容器在全部 2 主题×3 字号×2 项共 12 处重叠；（2）`LogViewerForm` 的 `搜索：` 在 `large`/`xlarge` 截断、`11号` 在 `xlarge` 截断（共 6 处）；（3）`QuickParamDialog:inset` 的 `自定义：` 在 `xlarge` 截断（2 处）。
- **根因**：`BuildItemRow` 先加 `DockStyle.Right` 后加 `DockStyle.Fill` 导致 Dock 顺序反转；`LogViewerForm` 的 `_searchLbl`/`_zoomLbl` 与 `QuickParamDialog` 的 `customLbl` 使用固定像素宽未随当前字体测量。
- **修改**：`src/Ui/FaultAdvisorForm.cs`（先加 `textCol` 后加 `locBtn` 并加右侧 `S(8)` 内边距）、`src/Ui/LogViewerForm.cs`（新增 `SyncDynamicLabelWidths()` 于 `RefreshFonts()` 中按 `TextRenderer.MeasureText` 更新 `_searchLbl` 与 `_zoomLbl` 宽度）、`src/Ui/QuickParamDialog.cs`（按字体测量放大 `customLbl` 并联动调整输入框、按钮与窗体宽度）、`tools/test_ui_matrix/ui_layout_baseline.tsv`（清零全部 20 条基线）。
- **验证**：先红后绿——清空基线后 `tools\test_ui_matrix\compile_check.ps1` 实测 `Failures=20`（退出码 1）；修复后重跑 `MATRIX=0, EXTRA=0, TOTAL=168 Views / 36348 GeometryChecks / Failures=0`（退出码 0）。

### [2026-12-29] V3.0.1 — 修复精雕悬浮窗每 1.2s 重复重建下拉框、折叠态滚轮/ToolTip 失灵及直点按钮文案硬编码 `(免Alt)`
- **所属任务/模块**：精雕模板悬浮窗与状态轮询（`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.Floating.cs`）。
- **问题现象**：（1）精雕运行且悬浮窗显示时，每 1.2s 轮询重复调用 `SyncFloatingBarState()` → `SetChoices()` 执行 `Items.Clear()` 并重建下拉项导致潜在闪烁与重绘；（2）悬浮窗折叠成小条后滚轮切模板失效，且切换模板后折叠态悬停提示停留在旧模板名；（3）直点按钮未开启文案写死 `开启左键直点 (免Alt)`，不随自定义触发键更新。
- **根本原因**：`HandleJdpaintPresenceProbeResult` 未判断 `_floatingBar.Visible` 已为真直接复用 `SyncFloatingBarVisibility(true)`，`SetChoices` 缺少内容与选中项脏检查；`_gripIcon`/`_titleLabel`/`_collapsedBadgeLabel` 未挂载 `MouseWheel`，`StepChoice` 未刷新 `_toolTip`；`UpdateDirectClickButtonState` 硬编码了 `Alt`。
- **修改文件**：`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`（`SetChoices` 增脏检查、折叠态 3 控件补挂 `MouseWheel`、`StepChoice` 同步刷新 `UpdateChoiceToolTips()`、新增 `FormatDirectClickOffText()` 跟随 `_triggerKey`）、`src/Ui/Jdpaint/JdpaintHomePanel.Floating.cs`（悬浮窗已显示跳过重复刷新、精雕未开且不在精雕页时降频轮询与跳过 `.mth` 文件检查）、`tools/test_jdpaint_ui/OffscreenJdpaintUiTest.cs`（补充动态触发键、幂等 `SetChoices` 与折叠态切换断言）。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify`（23/23 通过）、`dist\CAD插件_V3.0.1_测试版_20261229.exe --ui-smoke`（120 视图 PASS）及 `tools\jdpaint_regression_live.ps1`（本机 JDPaint 5.21 全量真机 7/7 通过）。

### [2026-12-29] V3.0.1 — 修复 `static_check.ps1` Check 4 未封版校验误扫 `VERSION_SUMMARY.md` 历史封版段落
- **所属任务/模块**：离线静态门禁（`tools/static_check.ps1`）。
- **问题现象**：升号至未封版 `V3.0.1` 并在 `VERSION_SUMMARY.md` 顶部新增 `## V3.0.1（开发联调中 / 未封版）` 段落后，执行 `tools\gate.ps1 verify` 仍在 Check 4 报 `VERSION_SUMMARY.md header incorrectly marks unsealed V3.0.1 as '已封版正式版'`。
- **根本原因**：`tools/static_check.ps1` Check 4 读取 `VERSION_SUMMARY.md` 前 25 行做全文包含判断，当顶部最新未封版段落较短时，前 25 行会跨入下方历史段落 `## V3.0.0（已封版正式版）` 触发误报。
- **修改文件**：`tools/static_check.ps1`（对 `VERSION_SUMMARY.md` 仅截取首个 `## V\d` 段落至下一个 `## V\d` 标题前再做未封版标记校验）。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify`（Check 4 通过且全套离线门禁退出码 0）。

## 历史归档

- V3.0.0 全部历史缺陷修复记录已原样归档至：[docs/archive/BUGFIX_LOG_V3.0.0.md](docs/archive/BUGFIX_LOG_V3.0.0.md)。
