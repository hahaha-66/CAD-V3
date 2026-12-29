# CAD 插件 PureCS — V2 1:1 防走样契约（PARITY_CONTRACT.md）

本文件固化 PureCS 版与只读基准仓 `CAD插件_V1.7.16_T3交接独立版` 之间 **1:1 对齐的 12 条生产死规矩**。
所有规则由 [`tools/parity_gate.ps1`](tools/parity_gate.ps1) 在每次执行 `build.ps1` 构建末尾（与 `arch_rules.ps1`、`static_check.ps1` 组成三重门禁）自动强校验；任一违例直接 `throw` 并以非零退出码拦截打包。

## 12 条硬性防走样契约

1. **单文件行数红线**：`src\` 下全部 `.cs` 源文件行数严格 `<= 1200` 行，禁止单文件堆叠多卡逻辑。
2. **零静默 catch 红线**：`src\` 下全部 `.cs` 严禁空 `catch` 块（正则 `catch\s*(\([^)]*\))?\s*\{\s*(//[^\r\n]*\s*)*\}`），异常必须记录日志、提示用户或显式降级。
3. **只读基准仓零污染**：若 `CAD插件_V1.7.16_T3交接独立版` 存在，其 `git status --short` 必须为空，严禁任何回写或覆盖。
4. **精雕向导桥接必注册**：`src\Jdpaint\PathTemplateWizardOps.cs` 与 `src\Ui\Jdpaint\JdpaintWorkspaceController.cs` 均必须调用 `ToolpathWizardBridge.Register()`。
5. **精雕异常零自动大弹窗**：`src\Ui\Jdpaint\JdpaintWorkspaceController.Execution.cs` 严禁出现 `RaiseFaultAdvice(..., true)`，避免车间操作被强阻断大弹窗打断。
6. **精雕同步后台异步 & 取消清理残留向导**：
   - `src\Ui\Jdpaint\JdpaintSchemeEditorForm.cs` 必须使用 `ThreadPool.QueueUserWorkItem` 异步执行同步操作，不阻塞 UI；
   - `src\Ui\Jdpaint\JdpaintWorkspaceController.Execution.cs` 的 `RequestCancel` 必须通过 `FindOpenWizard` 检查并关闭残留路径向导。
7. **全 8 张 CAD 卡预选清理 & 卡 3 选图高亮顺序**：
   - `PluginCommands.cs`、`Task02Inset.Scan.cs`、`Task03Cut.Select.cs`、`Task04Align.Part3.cs`、`Task05Layout.Select.cs`、`Task06Dimension.Part2.cs`、`Task07Dedup.cs`、`Task08CleanImpurity.Pick.cs` 全部 8 处必须调用 `CadSelectionGuard.ClearImpliedSelection`；
   - `src\Tasks\Task03Cut.cs` 中 `ResolveInputs(` 必须早于 `UndoGuard.Begin()` 与 `SetWorkingValue("HIGHLIGHT", 0)`，确保交互选图前高亮正常可见。
8. **全 9 个 CAD 命令耗时统计**：`PluginCommands.cs` 与 `PluginCommands.Part2.cs` 必须接入 `CadRunning` / `AppendRunElapsed`，向 CAD 命令行反馈运行中状态与实际耗时。
9. **快捷参数弹窗失焦收回 & 卡 5 精简 3 项**：
   - `src\Ui\QuickParamDialog.cs` 必须重写 `OnDeactivate` 并检查 `IsAnyComboDroppedDown`（展开下拉列表时不得误关弹窗）；
   - `layout` 快捷编辑仅允许 `layout_material`、`layout_quantity`、`layout_customer` 三项，严禁重新加入 `layout_strategy` 或 `layout_board_width`。
10. **首页 8 张卡芯片动态刷新**：`src\Ui\MainForm.cs` 的 `RefreshQuickParamChips` 必须覆盖 `"bh"`（含 `"同色匹配"`）、`"inset"`、`"cut"`、`"align"`、`"layout"`（含 `layout_material` / `layout_quantity` / `layout_customer`）、`"dimension"`（含 `"整数"`）、`"overlap"`、`"clean_impurity"` 全部 8 个任务 ID。
11. **字体清晰度、3 档字号与设置页实时自动保存**：
    - `src\Ui\ThemePalette.cs` 必须定义 `FONT_SCALE_XLARGE = "xlarge"`；
    - `MainForm.cs`、`SettingsForm.cs`、`QuickParamDialog.cs`、`LogViewerForm.cs`、`FaultAdvisorForm.cs`、`CadHomeGrid.cs` 均必须设置 `AutoScaleMode = AutoScaleMode.None`；
    - `CadHomeGrid.cs` 与 `SideRail.cs` 必须设置 `ClearTypeGridFit`；
    - `src\Ui\SettingsForm.AutoSave.cs` 必须包含 `"已自动保存"`，且 `src\Ui\SettingsForm.cs` 严禁重新出现冗余导航项 `"1.1 通用参数"`。
12. **全界面纯中文报错兜底**：`src\Contracts\ChineseErrorFormatter.cs` 必须存在并被 `AcadComLauncher.cs`、`HostCoordinator.cs`、`LogViewerForm.cs`、`QuickParamDialog.cs`、`SettingsForm.AutoSave.cs` 全部调用；`LogViewerForm.cs` 严禁出现 `+ "pt"` 英文单位。

## 门禁调用方式

```powershell
# 单独运行防走样门禁
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\parity_gate.ps1

# 完整构建（构建末尾自动执行 parity_gate.ps1 + arch_rules.ps1 + static_check.ps1 三重门禁）
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## 系统性防复发契约（能力白名单 + 棘轮基线 + 统一底座优先）

- **能力白名单与棘轮基线**：`tools\capability_baseline.json` 记录 `dll_import`、`regex_compiled`、`start_transaction`、`thread_sleep`、`message_box`、`dup_ensure_layer`、`create_graphics` 等敏感/易重复能力的存量计数，由门禁脚本自动校验，严格执行**只减不增**；每消除一批存量调用，必须通过 `-UpdateBaseline` 同步收紧基线（禁止手动调高基线放行新违例）。
- **统一底座优先**：新功能与缺陷修复优先收口复用四大统一底座——`src\Core\Common\`（`GeometryMath`、`MTextNormalizer`）、`src\Jdpaint\JdpaintWaitOps.cs`、`src\Tasks\Common\`（`CadTaskRunner`、`CadLayerOps`、`CadPickOps`）与 `src\Ui\Controls\`（`ThemedMessageDialog`、`InlineBanner`），严禁绕过底座新增零散 `MessageBox`、重复 `EnsureLayer`、裸事务或硬编码睡眠轮询。
- **一 Bug 一自动化守门用例**：每次真实缺陷修复后，须补充至少 1 条对应的离线单元测试（`tools\run_tests.ps1`）或门禁静态断言，确保同类问题无法回流。
