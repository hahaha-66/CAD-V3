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
