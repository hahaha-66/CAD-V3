# CAD插件 PureCS — Bug 修复台账（BUGFIX_LOG.md）

> **硬性规则**：每次修复任何真实缺陷，必须在本文件顶部追加记录（包含：日期、版本、所属任务/模块、问题现象、根本原因、修改文件、验证方式）。本文件严守纯缺陷台账边界，不混入纯功能迭代或重构计划。

---

## 记录模板
```markdown
### [日期] 版本号 — 简短标题
- **所属任务/模块**：
- **问题现象**：
- **根本原因**：
- **修改文件**：
- **验证方式**：
```

---

## 修复记录（按时间倒序）

### [2026-12-29] V3.0.1（开发联调中 / 未封版） — 修复精雕悬浮窗每 1.2s 重复重建下拉框、折叠态滚轮/ToolTip 失灵及直点按钮文案硬编码 `(免Alt)`
- **所属任务/模块**：精雕模板悬浮窗与状态轮询（`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.Floating.cs`）。
- **问题现象**：（1）精雕运行且悬浮窗显示时，每 1.2s 轮询重复调用 `SyncFloatingBarState()` → `SetChoices()` 执行 `Items.Clear()` 并重建下拉项导致潜在闪烁与重绘；（2）悬浮窗折叠成小条后滚轮切模板失效，且切换模板后折叠态悬停提示停留在旧模板名；（3）直点按钮未开启文案写死 `开启左键直点 (免Alt)`，不随自定义触发键更新。
- **根本原因**：`HandleJdpaintPresenceProbeResult` 未判断 `_floatingBar.Visible` 已为真直接复用 `SyncFloatingBarVisibility(true)`，`SetChoices` 缺少内容与选中项脏检查；`_gripIcon`/`_titleLabel`/`_collapsedBadgeLabel` 未挂载 `MouseWheel`，`StepChoice` 未刷新 `_toolTip`；`UpdateDirectClickButtonState` 硬编码了 `Alt`。
- **修改文件**：`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`（`SetChoices` 增脏检查、折叠态 3 控件补挂 `MouseWheel`、`StepChoice` 同步刷新 `UpdateChoiceToolTips()`、新增 `FormatDirectClickOffText()` 跟随 `_triggerKey`）、`src/Ui/Jdpaint/JdpaintHomePanel.Floating.cs`（悬浮窗已显示跳过重复刷新、精雕未开且不在精雕页时降频轮询与跳过 `.mth` 文件检查）、`tools/test_jdpaint_ui/OffscreenJdpaintUiTest.cs`（补充动态触发键、幂等 `SetChoices` 与折叠态切换断言）。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify`（23/23 通过）、`dist\CAD插件_V3.0.1_测试版_20261229.exe --ui-smoke`（120 视图 PASS）及 `tools\jdpaint_regression_live.ps1`（本机 JDPaint 5.21 全量真机 7/7 通过）。

### [2026-12-29] V3.0.1（开发联调中 / 未封版） — 修复 `static_check.ps1` Check 4 未封版校验误扫 `VERSION_SUMMARY.md` 历史封版段落
- **所属任务/模块**：离线静态门禁（`tools/static_check.ps1`）。
- **问题现象**：升号至未封版 `V3.0.1` 并在 `VERSION_SUMMARY.md` 顶部新增 `## V3.0.1（开发联调中 / 未封版）` 段落后，执行 `tools\gate.ps1 verify` 仍在 Check 4 报 `VERSION_SUMMARY.md header incorrectly marks unsealed V3.0.1 as '已封版正式版'`。
- **根本原因**：`tools/static_check.ps1` Check 4 读取 `VERSION_SUMMARY.md` 前 25 行做全文包含判断，当顶部最新未封版段落较短时，前 25 行会跨入下方历史段落 `## V3.0.0（已封版正式版）` 触发误报。
- **修改文件**：`tools/static_check.ps1`（对 `VERSION_SUMMARY.md` 仅截取首个 `## V\d` 段落至下一个 `## V\d` 标题前再做未封版标记校验）。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify`（Check 4 通过且全套离线门禁退出码 0）。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复精雕 5.21 首次点击设起点误命中假 `Ena=1` 导致起刀点落在左上角默认角点
- **所属任务/模块**：精雕点击设起点（`src/Jdpaint/StartpointClick.Part2.cs`）。
- **问题现象**：全新打开精雕 5.21 后，启用生成刀路（左键直点/点击设起点）点击第 1 个图形时，起刀点大概率落在左上角默认角点；第 2 次及以后恢复正常。
- **根本原因**：实机逐毫秒探测证实，首次进入节点编修（`CMD_NODE_EDIT_TOOL = 40901`）时，右侧面板按钮 `1525`（`[&I]插入节点`）与 `1537`（`[&T]定为起点`）先以资源默认态 `Vis=1, Ena=1` 出现（伴随短暂隐藏重排闪烁 `Vis=1->0->1`），持续 `123~138ms` 后精雕才完成初始化将其置灰为 `Vis=1, Ena=0`。原逻辑仅等待按钮可见就发送拾取点击并轮询 `IsWindowEnabled(1537)`，导致首击误命中假 `Ena=1` 并抢先 `BM_CLICK(1537)`。
- **修改文件**：`src/Jdpaint/StartpointClick.Part2.cs`（新增 `NodeEditButtonsStateProbe`、`WaitNodeEditButtonsHidden`、`WaitNodeEditButtonsReady`，在 `CMD_SELECT_TOOL` 后先等待旧节点编修按钮隐藏，在 `CMD_NODE_EDIT_TOOL` 后等待按钮可见且双双置灰完成后再发拾取点击，并保留 `0.50s` 超时兜底日志）、`tools/test_jdpaint_win32/JdpaintWin32UnitRunner.cs`（新增 `TestNodeEditButtonsWait` 离线单测覆盖冷启动闪烁重排、热启动零等待、超时兜底、持续不可见与隐藏等待）。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\test_jdpaint_win32\test_compile_and_unit.ps1`（`/platform:x86 /warn:4 /warnaserror+` 零警告编译及全量单测通过）。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复 `--ui-smoke` 2 主题 × 3 字号（126 视图）矩阵审计检出的 8 类真实 UI 布局重叠、越界与截断缺陷
- **所属任务/模块**：主窗壳体（`src/Ui/MainForm.cs`）、参数设置窗（`src/Ui/SettingsForm.cs`、`src/Ui/SettingsForm.GeneralAndCad1.cs`、`src/Ui/SettingsForm.Cad2.cs`、`src/Ui/SettingsForm.Jdpaint.cs`）、精雕方案编辑器（`src/Ui/Jdpaint/JdpaintSchemeEditorForm.cs`）及离线 UI 冒烟泵帧（`src/App/Host/Program.cs`）。
- **问题现象**：执行 `CAD插件.exe --ui-smoke`（`light`/`dark` × `standard`/`large`/`xlarge`，126 视图 / 30,956 项几何检查 / 22 项像素检查）报 `UI_AUDIT=FAIL count=246`，集中为 8 类真实缺陷：（1）`MainForm` 切换字号至 `standard` 后中部 `_pageStackHost` 与底部 `_bottomBar` 纵向重叠 3~7px；（2）`SettingsForm` 左侧分组导航 `NavRowPanel` 编号与标题重叠 2px；（3）`SettingsForm:p10`（真实刀具库）标题与右上角「如何找到刀具库？」按钮重叠；（4）`SettingsForm:p11`（精雕模板库）标题与右上角「如何找到模板文件？」按钮重叠；（5）`SchemeEditor:tab4`（核对预览）`SurfaceCard` 右越界 236px、下越界 184px；（6）`SchemeEditor:tab2`（切削用量）`主轴转速 (r/min)` 标签单行截断（`large`/`xlarge`）；（7）`SettingsForm:p4`（水平对齐）提示标签“如 BH -> BH1、BH2（仅写入对齐图层）”在 `xlarge` 截断 27px；（8）`SettingsForm:p8`（净图隔离）提示标签“存盘重开后也可还原原图层与原颜色”在 `xlarge` 截断 13px。
- **根本原因**：（1）`MainForm.ApplyTheme` 在 `SuspendLayout()` 内修改 Dock 子控件高度后调用 `ResumeLayout(false)` 跳过 Dock 重新布局；（2）`SettingsForm` 分组导航编号右界 `S(8+18)=S(26)` 大于标题起点 `S(24)`；（3）（4）`BuildJdpaintFileLibraryPage` 创建分组卡标题后未按右侧 `card_header_right` 帮助按钮实际位置收紧标题宽且切字号未重算帮助按钮宽；（5）`BuildVerifyPage` 在 `TabPage` 未加入 `TabControl`（默认 `ClientSize=200×100`）时强设 `420×220` 并绑定四向 `Anchor`，导致 WinForms 记录负锚定偏移（`-236` / `-184`）；（6）`BuildCuttingPage` 左列标签沿用默认 `110px` 宽且紧邻输入框 `x=140`；（7）`p4` 提示标签固定宽 `240` 不足以容纳 `xlarge` 文本；（8）`p8` 提示标签固定宽 `220` 且重排逻辑未按可用宽度自适应夹紧。
- **修改文件**：`src/Ui/MainForm.cs`（`ResumeLayout(true)` + `PerformLayout()`）、`src/Ui/SettingsForm.cs`（`AddNavEntry` 与 `LayoutNavEntries` 按 `e.NumLabel.Right + S(2)` 对齐标题）、`src/Ui/SettingsForm.Jdpaint.cs`（动态重测帮助按钮宽并收缩 `g1` 标题宽至按钮左侧 `-S(8)`）、`src/Ui/Jdpaint/JdpaintSchemeEditorForm.cs`（移除 `tab4` 负偏移 `Anchor` 并改用 `LayoutVerifyPage()` 随 `Resize`/切页/换肤响应；`tab2` `主轴转速 (r/min)` 标签加宽至 `134` 且左列输入框统一右移至 `158` 宽 `140`）、`src/Ui/SettingsForm.GeneralAndCad1.cs`（`p4` 提示标签宽 `240 -> 300`，净增 0 行维持 1,200 行）、`src/Ui/SettingsForm.Cad2.cs`（`p8` 提示标签宽 `220 -> 260` 并在重排中按可用宽度夹紧）、`src/App/Host/Program.cs`（矩阵审计使用无 `Thread.Sleep` 的 `PumpFramesFast()` 提速，截图仍保留 `PumpFrames()`）。未放宽 `UiSmokeAuditor.cs` 任何检测阈值或屏蔽规则。
- **验证方式**：`build.ps1`（0 警告、3 重门禁全通）、`CAD插件.exe --ui-smoke`（`UI_AUDIT=PASS combos=6 views=126 geometry_checks=30956 pixel_checks=22`，耗时由 49s 降至 30.22s，EXIT=0）、`tools\test_host_assembly\compile_check.ps1`、`tools\test_ui_part2\compile_check.ps1` 及 `tools\gate.ps1 fast`。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复 CAD 任务结束/ESC 取消后主窗回焦 Z 序被压在 AutoCAD 下方，及 125% DPI 精雕页状态文本空白
- **所属任务/模块**：主窗 Win32 回焦与宿主日志（`src/Ui/Win32WindowHelper.cs`、`src/App/Host/HostCoordinator.cs`）；精雕刀路窄栏顶部连接状态区（`src/Ui/Jdpaint/JdpaintHomePanel.cs`）。
- **问题现象**：（1）在 AutoCAD 2007 中触发任务并按 `ESC` 取消后，插件主窗尝试回焦但仍被压在 AutoCAD 窗口 Z 序下方，用户不可见；（2）125% DPI（120 DPI）真机下切到“精雕刀路”页签后，顶部状态卡片左侧仅显示灰圆点、旁侧“未检测到窗口”文字出现空白。
- **根本原因**：（1）`Win32WindowHelper.BringWindowToFrontSafe` 仅调用 `SetForegroundWindow`/`form.Activate()`，未在 `AttachThreadInput` 保护下执行瞬态 Z 序抬升脉冲（`SetWindowPos(HWND_TOPMOST -> HWND_NOTOPMOST)`）与 `BringWindowToTop`/`form.BringToFront()`，当 AutoCAD 刚处理 `ESC` 触发前景锁时主窗无法抬升至 Z 序上方；同时 `HostCoordinator.FinishActiveCadTask` 回焦后未写宿主日志留痕；（2）`JdpaintHomePanel.cs` 原 `211-212` 行使用原生 `Label` 并开启 `AutoEllipsis = true` 置于启用了 `DoubleBuffered` 的 `_statusRow` 容器内，且 `statusH = S(GetTierPx(20, 22, 24))`（`385` 行）在 125% DPI 粗体下余量偏紧；切页首帧绘制时原生 `Label` 未输出文字（与 `repro_jdpaint_before.png` 实测一致，点右侧 `x=285..307` 空白而 `_connDotBox` 自绘圆点正常显示）。
- **修改文件**：`src/Ui/Win32WindowHelper.cs`、`src/App/Host/HostCoordinator.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`（另将 `_connTextLabel` 改为双缓冲自绘 `Panel _connTextBox`，采用 `UiDrawHelper.ConfigureHighQuality` `ClearTypeGridFit` + `TextRenderer.DrawText` 渲染并适当提高 `statusH` 至 `GetTierPx(22, 24, 26)`，完整保留 `ConnectionText` 属性与窄栏无滚动条约束）。
- **验证方式**：`build.ps1`、`tools\gate.ps1 verify` 及本机 AutoCAD 2007 125% DPI 真机复测（验证 `精雕刀路` 顶部状态截图、`BH` + `ESC` 取消后 `CAD插件` Z 序严格在 AutoCAD 之前且 `TOPMOST=False`、`host.log` 回焦记录）。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复 `SettingsForm` 大字号标签与输入框重叠及 `CadHomeGrid.InlineEditor` 字体引用缓存规范
- **所属任务/模块**：UI 设置窗与主窗快改面板（`src/Ui/SettingsForm.cs`、`src/Ui/SettingsForm.GeneralAndCad1.cs`、`src/Ui/SettingsForm.Cad2.cs`、`src/Ui/SettingsForm.Jdpaint.cs`、`src/Ui/CadHomeGrid.InlineEditor.cs`、`src/Ui/CadHomeGrid.cs`）。
- **问题现象**：参数设置窗写死 `GRID_LABEL_W = 100` 与 `GRID_CTRL_X = 114`（`16 + 100 = 116 > 114`），在 `xlarge` 大字号下 6 字标签与输入框重叠；`BuildPageGeneral` 以 `g1.Controls[5]` 硬编码索引控制提示显隐；设置窗初始/最小尺寸未复用 `ThemePalette.SETTINGS_WIN_*` 常量；`CadHomeGrid.InlineEditor` 每次重建快改面板均直接调用 `CreateSizedFont` 获取字体引用且未做实例字段缓存。
- **根本原因**：早期布局常量未随字号档位动态计算且切字号时未重排既有卡片标签与控件 X 偏移；`BuildPageGeneral` 未保存提示 `Label` 显式字段；快改面板未按字号档位缓存字体字段（注：`ThemePalette.CreateSizedFont` 已使用进程级 `_fontCache` 统一持有句柄，故缓存引用并在 `Dispose` 中置空引用，避免误释放全局共享 `Font` 导致 GDI 异常）。
- **修改文件**：`src/Ui/SettingsForm.cs`、`src/Ui/SettingsForm.GeneralAndCad1.cs`、`src/Ui/SettingsForm.Cad2.cs`、`src/Ui/SettingsForm.Jdpaint.cs`、`src/Ui/CadHomeGrid.InlineEditor.cs`、`src/Ui/CadHomeGrid.cs`。
- **验证方式**：见下方 `build.ps1` 与 `tools\gate.ps1 verify` 回归结果。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复 `JdpaintSchemeEditorForm` 最小宽度下顶栏右侧按钮被裁切及精雕下拉框双框缺边
- **所属任务/模块**：精雕方案编辑器、精雕窄条页与悬浮条（`src/Ui/Jdpaint/JdpaintSchemeEditorForm.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`、`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`、`src/Ui/MainForm.cs`）。
- **问题现象**：`JdpaintSchemeEditorForm` 最小宽度为 `620px`，而顶栏固定坐标 `deleteBtn` 右缘达 `698px`，导致最小宽度下按钮被裁切出窗外；精雕窄条页默认字号下底部辅助按钮需垂直滚动才能看到；悬浮条 `_comboFrame` 外框与 `ModernComboBox` 叠加双层边框且原生 `ComboBox` `PreferredHeight` 与容器不匹配导致底部缺边；精雕页空闲时底栏仍显示 CAD 文案 `就绪 · 按1~8`。
- **根本原因**：方案编辑器顶栏采用固定绝对坐标且最小宽小于内容总宽；精雕窄条页垂直留白偏松；悬浮条外层额外绘制圆角框并对 `ModernComboBox` 做 `Region` 裁切；`MainForm` 切页未按当前页刷新底栏空闲提示。
- **修改文件**：`src/Ui/Jdpaint/JdpaintSchemeEditorForm.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`、`src/Ui/Jdpaint/JdpaintFloatingBarForm.cs`、`src/Ui/MainForm.cs`。
- **验证方式**：见下方 `build.ps1` 与 `tools\gate.ps1 verify` 回归结果。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复浅色/深色主题切换延迟高、逐控件慢慢刷新及运行态边框撞色
- **所属任务/模块**：UI 主题切换链路与绘制调度（`src/Ui/Win32WindowHelper.cs`、`src/Ui/ThemePalette.cs`、`src/Ui/MainForm.cs`、`src/Ui/SettingsForm.cs`、`src/Ui/SettingsForm.GeneralAndCad1.cs`、`src/Ui/CadHomeGrid.cs`、`src/Ui/SideRail.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`、`src/Ui/LogViewerForm.cs`、`src/Ui/FaultAdvisorForm.cs`、`src/Ui/QuickParamDialog.cs`）。
- **问题现象**：在参数设置 1.3 切换“浅色工程 / 深色护眼”时响应延迟明显，界面呈现逐控件分批慢刷闪烁；同时运行态边框色 `running_border` 误与主强调蓝同色。
- **根本原因**：（1）`ApplyTitleBarTheme` 每次换肤连发两次 `WM_NCACTIVATE` 并带 `RDW_UPDATENOW` 同步强刷，`FreezeRedraw` 缺少嵌套计数且解锁时强发 `RDW_ERASE|RDW_UPDATENOW`；（2）`CadHomeGrid`/`SideRail`/`JdpaintHomePanel` 各自独立订阅 `ThemeChanged` 脱离主窗单次锁重绘；（3）`SetThemeOption` 紧接重复无保护刷第 0 页且同步写盘并触发 8 张任务卡重排；（4）`SettingsForm` 对全部已构建（含不可见）页签逐控件 `MeasureText` 重排；`JdpaintHomePanel` 换肤直接销毁并重建整个预览 `TableLayoutPanel`。
- **修改文件**：`src/Ui/Win32WindowHelper.cs`、`src/Ui/ThemePalette.cs`、`src/Ui/MainForm.cs`、`src/Ui/SettingsForm.cs`、`src/Ui/SettingsForm.GeneralAndCad1.cs`、`src/Ui/CadHomeGrid.cs`、`src/Ui/SideRail.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`、`src/Ui/LogViewerForm.cs`、`src/Ui/FaultAdvisorForm.cs`、`src/Ui/QuickParamDialog.cs`（同期建立 `src/Ui/Controls/` 统一组件底座并接线至 `build.ps1` 与 4 处 `compile_check.ps1`）。
- **验证方式**：`powershell -ExecutionPolicy Bypass -File .\build.ps1` exit=0（`warnings=0`、`embedded_engine_sha256 match=OK`）；`powershell -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify` exit=0（`STATIC_CHECK_OK (files=178)`、`ARCH_RULES_OK (files=178, max_class=Task04Align:4844/5000)`、`PARITY_GATE_ALL_OK rules=12`、`TOTAL=23 PASSED=23 FAILED=0 SKIPPED=0`）。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — 修复 `SpatialAndGeometry.Part2.cs` 中 `ShapeContains` 外包框 `ox1`/`oy1` 笔误
- **所属任务/模块**：核心几何算法（`src/Core/Align/SpatialAndGeometry.Part2.cs`）。
- **问题现象**：`ShapeContains` 在构建外环候选边 X/Y 范围时，`ox1`、`oy1` 误取较小数导致边界过滤条件失效（可能漏检或错误裁剪候选边）。
- **根本原因**：三元表达式比较分支笔误，将 `ox1`/`oy1` 的 `max` 误写为 `min` 逻辑；重构合并为显式 `if/else` 同时计算 `ox0/ox1` 与 `oy0/oy1` 时一并修正。
- **修改文件**：`src/Core/Align/SpatialAndGeometry.Part2.cs`。
- **验证方式**：`powershell -ExecutionPolicy Bypass -File .\build.ps1` exit=0（0 warnings、`BUILD_VERIFY ... match=OK`）；`tools\gate.ps1 verify` exit=0（`STATIC_CHECK_OK (files=172)`、`ARCH_RULES_OK (files=172, max_class=Task04Align:4844/5000)`、`PARITY_GATE_ALL_OK rules=12`、`TOTAL=23 PASSED=23 FAILED=0 SKIPPED=0`）。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — Wave 2 集中修复 27 项 P1 缺陷、清理迁移脚本与仓库噪音并实现 Golden 瘦身及测试 4 并发提速
- **所属任务/模块**：宿主与引擎（`src/App/`）、核心算法（`src/Core/Align/`、`src/Core/Cut/`、`src/Core/Dimension/`、`src/Core/Impurity/`、`src/Core/Layout/`、`src/Core/Overlap/`）、基础设施（`src/Infra/Cad/`、`src/Infra/Graphics/`、`src/Infra/Storage/`）、精雕 5.21（`src/Jdpaint/`）、任务 1～8（`src/Tasks/`）、UI（`src/Ui/`）、构建/发版/门禁/测试工具链（`build.ps1`、`tools/*.ps1`、`tools/test_*`、`.gitattributes`、`.gitignore`）与文档（`AGENTS.md`、`README*.md`、`DESIGN.md` 等）。
- **问题现象**：Wave 2 审计识别出 27 项 P1 缺陷及工程噪音（含残留的早期迁移/探针/临时编译检查脚本、空目录 `.gitkeep`、冗余截图与对比报告、Golden 基线体积过大及串行离线测试耗时偏长）；总装跑 `build.ps1` 写 `last_test_build.json` 时进一步暴露 PowerShell 5.1 原子替换缺陷：`[System.IO.File]::Replace($tmp, $Path, $null)` 将 `$null` 隐式转为空串 `""`，抛出 `ArgumentException: The path is not of a legal form.`（同类写法共存在于 6 个 `.ps1` 脚本）。
- **根本原因**：早期分阶段移植与调试阶段遗留了多项 P1 细节偏差与临时迁移脚本；PowerShell 5.1 对 `.NET` `[string]` 参数传 `$null` 会按空串 `""` 绑定而非真实 `null` 引用，必须显式传入 `[System.Management.Automation.Language.NullString]::Value`。
- **修改文件**：Wave 2 全量 P1 修复与清理文件（共 117 处修改、39 项旧脚本/噪音删除，新增 `.gitattributes` 统一换行规范）；本次总装一并修复 6 个脚本中的 PS 5.1 `File.Replace` 缺陷：`build.ps1`、`tools/bump_version.ps1`、`tools/ensure_fixtures.ps1`、`tools/make_ai_archive.ps1`、`tools/release.ps1`、`tools/xp_receipt.ps1`（全部保持 UTF-8 with BOM + CRLF）；同步更新 `package_info.json` 与 `AI_HANDOFF.md` 构建指纹。
- **验证方式**：`powershell -ExecutionPolicy Bypass -File .\build.ps1` exit=0（0 warnings、`PARITY_GATE_ALL_OK rules=12`、`ARCH_RULES_OK (files=170)`、`STATIC_CHECK_OK (files=170)`、`last_test_build.json` 成功原子写入，`dist\CAD插件.exe` 1,638,400 字节 / `build\PureCS.Engine.dll` 1,007,616 字节）；`tools\gate.ps1 verify` exit=0（`parallel=4, strict=True`，`TOTAL=23 PASSED=23 FAILED=0 SKIPPED=0 UNEXPECTED_SKIPPED=0`，总耗时 122.51s）；`tools\release.ps1 -Promote -DryRun`（`RELEASE_DRY_RUN_OK`）、`tools\xp_full_suite.ps1 -DryRun`（`XP_FULL_SUITE_DRY_RUN_OK`）及 `tools\jdpaint_regression_live.ps1 -Offline`（`PASSED=6 FAILED=0 SKIPPED=1`，`JDPAINT_REGRESSION_OK`）均 exit=0。

### [2026-12-29] V3.0.0（开发联调中 / 未封版） — Wave 1 集中修复 23 项 P0 Critical 缺陷及总装集成收口
- **所属任务/模块**：基础设施（`Infra\Cad`、`Infra\Storage`）、宿主与引擎入口（`App\Engine`、`App\Host`）、核心算法（`Core\Align`、`Core\Layout`）、任务 8（`Task08CleanImpurity`）、精雕 5.21（`Jdpaint`）、UI（`Ui`）、构建/发版/XP/门禁与对比测试工具链（`build.ps1`、`tools\*.ps1`、`tools\xp_tests\run_xp_exe_e2e.py`、`tools\test_align_part1\compare_v2.py`）。
- **问题现象**：Wave 1 审查识别出跨层 23 项 P0 Critical 缺陷（覆盖 CAD 系统变量/撤销/XData/原生命令守卫、MiniJson 序列化、宿主 COM 启动与崩溃/Trace 日志接管、对齐与排版标签/间隙校验边界、任务 8 净图隔离、精雕辅助功能/刀库/方法库/起点点击/Win32 输入、UI 渲染与主题色板、PE 版本元数据与构建指纹缺失、升版/发版/上传/XP 回执与 E2E 驱动缺口及 `test_align_part1` 对比脚本问题）；总装实测同时暴露 3 项集成问题：（1）`build.ps1` 将带 `V` 前缀的 `VERSION` 写入 `AssemblyInformationalVersion` 触发 `CS1607`（`/warnaserror+`）；（2）`PluginCommands.cs` 与 `Program.cs` 中 4 处 `TraceListener` 相关 `catch` 仅含注释，被 `parity_gate.ps1` 规则 2 拦截；（3）`static_check.ps1` `-DiffGuard` 在 `$ErrorActionPreference = "Stop"` 下被 Git 的 CRLF 告警触发 `NativeCommandError` 中断。
- **根本原因**：早期 V3 移植与脚本搭建遗留了底层异常/状态恢复、UI/精雕细节及发版闭环脚本缺口；总装时 `AssemblyInformationalVersion` 未改用 `PRODUCT_VERSION`（`3.0.0`），`TraceListener` 防递归兜底未输出至 `Console.Error`，`static_check.ps1` 调用 `git diff 2>&1` 未降级 `ErrorActionPreference` 且未禁用 `core.safecrlf` 告警。
- **修改文件**：`build.ps1`、`src/App/Engine/PluginCommands.cs`、`src/App/Host/AcadComLauncher.cs`、`src/App/Host/HostCoordinator.cs`、`src/App/Host/Program.cs`、`src/Core/Align/LabelsAndProbe.cs`、`src/Core/Layout/GapBandsAndVerify.Part2.cs`、`src/Core/Layout/Labels.cs`、`src/Core/Layout/OptionsAndPieces.Part2.cs`、`src/Core/Layout/OrchestrateAndValidate.cs`、`src/Infra/Cad/AcadNativeCmd.cs`、`src/Infra/Cad/SysVarGuard.cs`、`src/Infra/Cad/UndoGuard.cs`、`src/Infra/Cad/XDataIc.cs`、`src/Infra/Storage/MiniJson.cs`、`src/Jdpaint/Accessibility.cs`、`src/Jdpaint/MethodLibrary.cs`、`src/Jdpaint/PathTemplateDialogs.cs`、`src/Jdpaint/StartpointClick.Part2.cs`、`src/Jdpaint/ToolLibrary.cs`、`src/Jdpaint/Win32Input.Part2.cs`、`src/Tasks/Task08CleanImpurity.Ops.cs`、`src/Tasks/Task08CleanImpurity.cs`、`src/Ui/CadHomeGrid.cs`、`src/Ui/Jdpaint/JdpaintHomePanel.cs`、`src/Ui/LogViewerForm.cs`、`src/Ui/SideRail.cs`、`src/Ui/ThemePalette.cs`、`tools/bump_version.ps1`、`tools/release.ps1`、`tools/static_check.ps1`、`tools/test_align_part1/compare_v2.py`、`tools/upload_release.ps1`、`tools/xp_full_suite.ps1`、`tools/xp_receipt.ps1`、`tools/xp_tests/run_xp_exe_e2e.py`。
- **验证方式**：`build.ps1` exit=0（零警告，`dist\CAD插件.exe` 与 `build\PureCS.Engine.dll` PE 均为 `FileVersion=3.0.0.0`、`ProductVersion=3.0.0`、`ProductName=CAD插件`，生成含 `version`/`source_sha256`/`engine_sha256`/`host_sha256` 的 `build\state\last_test_build.json`）；`tools\gate.ps1 verify` exit=0（`STATIC_CHECK_OK (files=170)`、`ARCH_RULES_OK (files=170)`、`PARITY_GATE_ALL_OK rules=12`、`TOTAL=29 PASSED=29 FAILED=0 SKIPPED=0` 含 `test_align_part1/compare_v2.py`）；`tools\release.ps1 -Promote -DryRun`（`RELEASE_DRY_RUN_OK`）与 `tools\xp_full_suite.ps1 -DryRun`（`XP_FULL_SUITE_DRY_RUN_OK`）均 exit=0。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复 `tools\static_check.ps1` `-DiffGuard` 参数数组扁平化报错（工具维护，未升号）
- **所属任务/模块**：工程门禁工具（`tools\static_check.ps1`）。
- **问题现象**：执行 `tools\gate.ps1 verify`（启用 `-DiffGuard` 且存在 `.git` 目录）时，`static_check.ps1` 报 `git: 'd' is not a git command` 并中断退出。
- **根本原因**：`$diffArgsList += @(@("diff", ...))` 在 PowerShell 5.1 中将二维参数数组扁平化为字符串元素，`@dargs` 展开字符串时按字符拆分传给 `git`。
- **修改文件**：`tools\static_check.ps1`（改用 `System.Collections.Generic.List[object]` 保存参数组）。
- **验证方式**：重跑 `powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify`，`STATIC_CHECK_OK (files=170)`、`ARCH_RULES_OK (files=170)`、`PARITY_GATE_ALL_OK rules=12`、`TOTAL=29 PASSED=29 FAILED=0 SKIPPED=0` 全通。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复 `CadScanner` 置于 `Infra\Cad` 导致的 `Infra -> Core` 分层倒挂
- **所属任务/模块**：架构分层 / 跨任务只读扫描桥接（`CadScanner.cs` / `CadScanner.Part2.cs` 已归位至 `src\Tasks\Common\`）。
- **问题现象**：`CadScanner.cs` 与 `CadScanner.Part2.cs` 位于 L1 `src\Infra\Cad\`，但其实现直接依赖 L2 `Core` 几何/业务类型，违反 `Contracts(0) -> Infra(1) -> Core(2) -> Tasks(3) -> App(4) -> Ui(5)` 六层单向依赖红线。
- **根本原因**：移植早期将多任务共享的 CAD 图元扫描辅助类暂放在基础设施目录 `Infra\Cad`，未独立收敛到任务层共享子目录 `Tasks\Common`。
- **修改文件**：已将 `src\Infra\Cad\CadScanner.cs`、`src\Infra\Cad\CadScanner.Part2.cs` 迁移至 `src\Tasks\Common\`，并同步 `build.ps1` 与架构门禁规则 `tools\arch_rules.ps1`。
- **验证方式**：`powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify` 校验六层单向依赖零倒挂且编译通过。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复高分屏与 XP 缩放下 WinForms 字体发虚及缩放失衡
- **所属任务/模块**：L5 WinForms UI（`src\Ui\ThemePalette.cs`、`src\Ui\MainForm.cs`、`src\Ui\SettingsForm.cs`、`src\Ui\QuickParamDialog.cs`、`src\Ui\LogViewerForm.cs`、`src\Ui\FaultAdvisorForm.cs`、`src\Ui\CadHomeGrid.cs`、`src\Ui\SideRail.cs`）。
- **问题现象**：高分屏或非 100% DPI 缩放环境下，部分窗体触发 WinForms 自动缩放及半像素文本渲染，导致卡片与导航文字发虚、控件比例偏移，且缺少与 V2.0 一致的 `xlarge` 超大护眼档位。
- **根本原因**：窗体未统一锁定 `AutoScaleMode = AutoScaleMode.None`，自绘文字未显式指定 `TextRenderingHint.ClearTypeGridFit`，字号体系缺少 `FONT_SCALE_XLARGE`。
- **修改文件**：`src\Ui\ThemePalette.cs`、`src\Ui\MainForm.cs`、`src\Ui\SettingsForm.cs`、`src\Ui\QuickParamDialog.cs`、`src\Ui\LogViewerForm.cs`、`src\Ui\FaultAdvisorForm.cs`、`src\Ui\CadHomeGrid.cs`、`src\Ui\SideRail.cs`。
- **验证方式**：`tools\parity_gate.ps1` 第 11 条防走样契约强校验通过，构建产物 `dist\CAD插件.exe` 零警告。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复任务 3 手动选图前误关虚线高亮与提前开启撤销组
- **所属任务/模块**：任务 3 手动选图切割（`src\Tasks\Task03Cut.cs`、`src\Tasks\Task03Cut.Select.cs`）。
- **问题现象**：启动任务 3 后，在交互选图阶段对象不显示虚线高亮反馈，且用户在选图阶段按 `Esc` 取消也会留下空撤销组记录。
- **根本原因**：`Task03Cut.cs` 中 `UndoGuard.Begin()` 与 `SetWorkingValue("HIGHLIGHT", 0)` 调用早于交互选图 `ResolveInputs(...)`，导致选图阶段高亮已被关闭且提前进入撤销事务。
- **修改文件**：`src\Tasks\Task03Cut.cs`、`src\Tasks\Task03Cut.Select.cs`。
- **验证方式**：`tools\parity_gate.ps1` 第 7 条防走样契约强校验（验证 `ResolveInputs(` 早于 `UndoGuard.Begin()` 与 `SetWorkingValue("HIGHLIGHT", 0)`，且全 8 张卡调用 `CadSelectionGuard.ClearImpliedSelection`）。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复精雕 `ToolpathWizardBridge` 未注册、同步阻塞 UI 及取消残留向导
- **所属任务/模块**：精雕 5.21 模块与 UI 控制（`src\Jdpaint\PathTemplateWizardOps.cs`、`src\Ui\Jdpaint\JdpaintWorkspaceController.cs`、`src\Ui\Jdpaint\JdpaintWorkspaceController.Execution.cs`、`src\Ui\Jdpaint\JdpaintSchemeEditorForm.cs`）。
- **问题现象**：模板与向导桥接在部分入口未完成注册导致联动失效；方案编辑窗执行同步操作阻塞 WinForms UI 主线程；执行取消时可能残留未关闭的精雕路径向导对话框，且异常曾以阻断式大弹窗打断操作。
- **根本原因**：缺少统一的 `ToolpathWizardBridge.Register()` 双处调用；同步操作直接在 UI 线程执行；`RequestCancel` 未探测并关闭残留向导；异常上报路径传入了强阻断弹窗标记。
- **修改文件**：`src\Jdpaint\PathTemplateWizardOps.cs`、`src\Ui\Jdpaint\JdpaintWorkspaceController.cs`、`src\Ui\Jdpaint\JdpaintWorkspaceController.Execution.cs`、`src\Ui\Jdpaint\JdpaintSchemeEditorForm.cs`。
- **验证方式**：`tools\parity_gate.ps1` 第 4、5、6 条防走样契约强校验通过（验证双处注册、`ThreadPool.QueueUserWorkItem` 异步执行、`FindOpenWizard` 取消清理及禁止 `RaiseFaultAdvice(..., true)`）。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复引擎 DLL 被占用时报错英文及 `.tmp` 临时文件残留
- **所属任务/模块**：单 EXE 宿主释放缓存（`src\App\Host\EmbeddedPluginCache.cs`、`src\App\Host\AcadComLauncher.cs`、`src\App\Host\HostCoordinator.cs`、`src\Contracts\ChineseErrorFormatter.cs`）。
- **问题现象**：AutoCAD 进程已加载并锁定旧版 `PureCS.Engine.dll` 时，更新释放失败向用户暴露底层英文 `IOException` / `UnauthorizedAccessException` 文案，并在缓存目录残留 `.tmp` 临时文件。
- **根本原因**：宿主释放逻辑未在异常路径清理临时写入文件，且未统一通过 `ChineseErrorFormatter` 映射为用户可读的纯中文排障提示。
- **修改文件**：`src\App\Host\EmbeddedPluginCache.cs`、`src\App\Host\AcadComLauncher.cs`、`src\App\Host\HostCoordinator.cs`、`src\Contracts\ChineseErrorFormatter.cs`。
- **验证方式**：`tools\parity_gate.ps1` 第 12 条防走样契约强校验（验证 `ChineseErrorFormatter` 全覆盖）与 `build.ps1` 编译零警告。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复任务 2 局部细笔画失败误报 `NS_STATUS=FAILED` 与英文报错暴露
- **所属任务/模块**：任务 2 图形内缩（`src\Tasks\Task02Inset.cs`、`src\Tasks\Task02Inset.Ops.cs`、`src\Contracts\ChineseErrorFormatter.cs`）。
- **问题现象**：批量内缩包含局部极细笔画或退化图形时，虽然其余图形已正常产出内缩结果，但状态仍误报为整体 `NS_STATUS=FAILED`，且部分异常消息直接暴露英文异常文本。
- **根本原因**：局部跳过/退化分支与整批致命错误未做区分，违背“任务 100% 完成优先、异常件隔离降级”原则；错误输出未统一经过中文格式化兜底。
- **修改文件**：`src\Tasks\Task02Inset.cs`、`src\Tasks\Task02Inset.Ops.cs`、`src\Contracts\ChineseErrorFormatter.cs`。
- **验证方式**：`build.ps1` 编译零警告、`tools\parity_gate.ps1` 通过，验证局部细笔画降级回报与中文提示符合契约。

### [2026-12-28] V3.0.0（开发联调中 / 未封版） — 修复任务 8 一键净图隔离全局热键未接线
- **所属任务/模块**：宿主热键控制器（`src\App\Host\CadHotkeyController.cs`、`src\App\Host\HostCoordinator.cs`）。
- **问题现象**：设置中配置的净图隔离全局快捷键（默认 `Alt+Q`）在 AutoCAD 窗口激活时按下无响应，无法快速触发任务 8。
- **根本原因**：宿主侧缺少与设置项同步的全局热键注册与派发接线，未将按键回调转发到任务 8 命令入口。
- **修改文件**：`src\App\Host\CadHotkeyController.cs`、`src\App\Host\HostCoordinator.cs`。
- **验证方式**：`build.ps1` 两段式编译与 `tools\parity_gate.ps1` 全部 12 条防走样契约通过。
