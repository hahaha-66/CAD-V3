# CAD插件 — 版本速览（VERSION_SUMMARY.md）

> 根目录仅保留最近 5 版极简摘要；每版未完成 XP SP3 虚拟机终验封版前须标注“开发联调中 / 未封版”。

## V3.0.5（开发联调中 / 未封版）

- **大图聚合 + 分批框选 + 多卡连续操作全面防冲突加固**：
  - **水平对齐（`Task04Align`）**：新增 `src\Core\Align\AlignBatchSafety.cs`，执行前快照 `水平对齐图层` 既有实体句柄/标签/包围盒，复核阶段仅校验本次净新增集合（彻底解决既有图形导致 `contour/label set mismatch` 误报回滚），自动向下避让防叠盖、自动补号 `BH*` 顺延防撞号；`FilterScanToRegion` 补齐文字层过滤。
  - **自动排版（`Task05Layout`）**：新增 `src\Core\Layout\LayoutBatchSafety.cs`，执行前快照 `排版对齐图层`/`排版板框` 既有包围盒与最大板号，冲突时自动向右避让防叠盖、板号 `板N` 顺延不重号，交互模式按选区空间邻域隔离同层区外文字，超板材隔离异常补齐回滚清理。
  - **全 8 卡跨层隔离与局部化防误伤**：新增 `src\Core\Common\TaskBatchIsolation.cs`，为全部 8 卡交互入口注入上下游工艺安全图层排除矩阵（保护 `尺寸标注层`/`排版板框`/`排版对齐图层`/`水平对齐图层` 且不阻断正常上下游流转）；`Task02Inset` 参考点选默认排除自身 `内缩图形`；`Task01Bh`/`Task03Cut` 关联标注保护局部化至选区范围；`Task06Dimension` 增加既有重合标注防重复叠标与 cutline 选区空间过滤；`Task08CleanImpurity` 二次清理忠实保留 `杂质隔离层` 原有隐藏/冻结状态。
- **宿主进程退出死锁与 XP COM 残留修复（`7c23d06`）**：修复 `CAD插件.exe` 关窗/XP 关机时多处持锁 `Join` 死锁（`StartPointClickMonitor` 独立停止令牌 + 消除持锁 `Join`）、`HotkeyManager` 阻塞无超时 `GetMessageW` 忽略停止信号（改用 `PeekMessageW` + `MsgWaitForMultipleObjects(80ms)` + `MarkShuttingDown()`）、`CadHotkeyController` 交叉锁 AB-BA 互锁、`AcadComLauncher` `.NET 2.0`/XP COM STA 队列积压与 Finalizer 残留、`HostCoordinator` 串行关机超时（改并行信号 + 共享短预算正常 800ms / 关机 400ms）、`MainForm` `_themeSaveLock` 限时 `TryEnter` 与 `Program.cs` 退出期抑制弹窗并兜底 `Environment.Exit(0)`；新增 `tools/test_host_exit/` 5 项回归单测（`0~613ms` 全绿）。
- **当前状态**：开发联调中 / 未封版（已完成全量离线门禁 **28/28 PASS** 及 Windows XP SP3 端到端实测 **21/21 + 4 截图人工验图**，待执行 `release.ps1 -Promote -Archive` 同号零重编转正封版）。

## V3.0.4（已封版正式版）

- **排版方向硬约束与纯直边异形刚体旋转**（`4c21d7b`、`ee31f3b`）：三大排版模式（`box_select_order`、`tail_reorder`、`compact`）统一强制左凸朝向（`A1+B1`），圆弧/弯件（含微弯精确矩形与显式 `Bulge`/`AcDbArc`/`AcDbSpline`/`AcDbEllipse`）100% 锁左凸、零镜像；超板高 `B1` 四顺位阶梯兜底（竖直左凸 → `1°~45°` 倾斜左凸 → 顺时针 `90°` 横放 → `46°~89°` 极限兜底）；纯直边非矩形异形件开放刚体旋转以提升嵌套空间，精确矩形保留 `0°/90°` 填缝。
- **排版紧凑度五大算法升级 + 68 件复杂异形三策略压测套件**（`d876953`）：新增 `src\Core\Layout\CompactLayoutHeuristics.cs` 与 `src\Core\Layout\TailRepackOps.cs`（`PackingStrategy.cs` 瘦身至 798 行），落地 Y 轴 Top-K 多尺度坐标精搜、前沿死角废料贴合度决胜评分、纯直边斜切件 OBB 主轴旋转、策略层尾板面积门槛合并/末 2 更窄重排/末 3 并 2/450ms 溢出置顶重试，以及 `compact` ≤150 件 `1.0mm` 动态精细步长；68 件压测 `tail_reorder` 省 1 板 / 5.4%、`compact` 省 1 板 / 16.2%（`minGap ≥ 15.00mm`，圆弧左凸 26/26）。
- **精雕多源路径自动发现 + 实时跟随当前运行精雕**（`bbbcb93`）：新增 `JdpaintPathDiscovery.cs` / `.Probes.cs` / `.Parsers.cs`（运行中进程反查 + 注册表含 `.jdp`/Uninstall/MUICache + 纯 C# 2.0 `MS-SHLLINK` `.lnk` 解析 + 非系统盘优先受控浅层扫描），兼容非 C 盘与任意自建目录；后台轮询自动跟随当前运行精雕实时切换 `Method.mth` 与 `ToolLib.tst`（含 `VirtualStore` 新旧择优、当前实例手动选择防覆盖保护、后台异步“重新探测”恢复自动跟随）。
- **工程与发布优化**（`5cb325b`）：`upload_release.ps1` 支持 `~/.github_token` 兜底；离线单测扩充覆盖全部新能力（**26/26 全绿**，`test_jdpaint_data` **21/21**、`test_layout_part2` **29/29**）。
- **当前状态**：已完成全量离线门禁（26/26）、UI 168 视图全矩阵巡检（0 失败）与 WinXP SP3 端到端实测（21/21 + 4 截图人工验图），已于 `2026-12-30` 同号零重编转正封版。

## V3.0.3（已封版正式版）

- **阶段 1a 已完成**：修复 `FaultAdvisorForm` Dock 顺序重叠、`LogViewerForm` 与 `QuickParamDialog` 大字号标签截断，`test_ui_matrix` 168 视图存量告警从 `20 -> 0` 清零。
- **阶段 1b 已完成**：`ThemePalette` 扩展至 92 语义色键（新增 `FocusRing*`/`KeyCap*`/`Toggle*`），`UiDrawHelper` 新增焦点环/键帽/左侧选中指示条，升级 `RoundedButton`/`ModernInputs`/`SurfaceCard`，新增 `ModernToggleSwitch` 胶囊开关。
- **阶段 2a/2b 已完成**：`MainForm` + `CadHomeGrid` 补齐 `ProcessCmdKey` 全键盘导航、数字键帽 `1~8`、手风琴左侧引导条与自动焦点流转；`JdpaintHomePanel` 与 `JdpaintFloatingBarForm` 实现 `BarVisualState` 状态快照严格 diff 零闪烁渲染、折叠态状态圆点与键帽提示。
- **阶段 3a 已完成**：`ModernCheckBox.ToggleStyle` 胶囊开关（保留 `CheckBox` 兼容）接入设置窗主开关；`SettingsForm` 左导航增加 3px 高亮竖条、搜索无结果空态及 `Ctrl+F`/`Alt+Up`/`Alt+Down` 键盘导航；`SideRail` 补齐聚焦环与键盘切页。
- **阶段 3b 已完成**：`JdpaintSchemeEditorForm` 全部 5 Tab 统一 `SurfaceCard` 分组卡片体系与顶部圆角状态胶囊，新增 `Ctrl+S`/`Esc`/`Ctrl+Tab` 键盘流。
- **阶段 4 已完成**：`LogViewerForm` 胶囊级别筛选与标题行微提粗；`FaultAdvisorForm` 异常项卡片语义色条、圆角代码徽标、纯 GDI+ 矢量圆徽并修复按钮获焦按 `Enter` 误关窗；`QuickParamDialog` 标题分割线、预设实时联动与 3 字段排版卡片；`ThemedMessageDialog` 顶部 2px 语义强调线与默认按钮显式聚焦；`InlineBanner` 左侧 3px 语义强调竖条与关闭按钮悬停细框。
- **V2 视觉语言统一已完成**：主窗升级四层立体色阶（Cool Slate Studio / Deep Graphite Studio）、顶栏品牌蓝标+CAD 连接状态胶囊、双主 Tab 图标+底部 2px 蓝条、底栏图标三键；CAD 首页升级为 8 张独立圆角任务卡（`CadTaskCardControl` + 全圆角胶囊下拉 + 无缝 0 重叠内联展开）；精雕首页（`JdpaintTaskCardControl` 独立分卡 + 模板区一体衔接）与悬浮条（标题栏/正文分层 + 全圆角状态/热键胶囊）同步对齐 V2 视觉语言。
- **当前状态**：已完成全量离线门禁（26/26）、UI 168 视图全矩阵巡检（0 失败）与 WinXP SP3 端到端实测（21/21 + 4 截图人工验图），已于 `2026-12-30` 同号零重编转正封版。

## V3.0.2（已封版正式版 · 2026-12-29）

- **Phase 0 已完成**：新增能力白名单棘轮基线（`tools\capability_baseline.json`）、文档同步单源化（`tools\_common.ps1` / `static_check.ps1` / `bump_version.ps1` / `release.ps1` / `build.ps1`）及 14 组离线单元测试脱钩，离线测试达 **24/24（0 SKIP）**。
- **Phase 1 已完成**：落地四大统一底座（新增 9 个源码文件：`Core\Common\{GeometryMath,MTextNormalizer}.cs`、`JdpaintWaitOps.cs`、`Tasks\Common\{CadTaskRunner,CadLayerOps,CadPickOps}.cs`、`Ui\Controls\{ThemedMessageDialog,InlineBanner}.cs`、`JdpaintSchemeEditorForm.Layout.cs`）并完成首批痛点迁移；能力基线存量从 **154** 压低至 **103**，全库 `message_box` 与 `dup_ensure_layer` 归零；`JdpaintSchemeEditorForm.cs` 从 **1,200** 降至 **828** 行（移出 ≥1,100 行高危表）。随后提交 `24d5dbb` 将基线进一步压低至 **80**（`154 → 103 → 80`）：`regex_compiled` 21 处清零（4/7 类归零）、`Win32WindowHelper.cs` 收口 UI 剩余 2 处 `DllImport`（`dll_import` 4→2 仅剩 `SettingsSchema.cs` 原子落盘）、`tools\jdpaint_regression_live.ps1` 移除旧 V2 Python 路径并切至离线 `jd_data_unit`。
- **当前状态**：已完成本机与 Windows XP SP3 全自动端到端实测 21/21 + 4 截图人工验图，已于 `2026-12-29T16:16:22Z` 同号转正封版并完成 GitHub / Gitee 双端双包发布。

## V3.0.1（已封版正式版 · 2026-12-29）

- **精雕页精简与 T3 任务卡列表对齐**：去除精雕首页模板参数显示（2×2 参数仪表盘与 3 行工艺摘要）、顶部连接状态条及「核对精雕」「方案编辑」等冗余按钮，首页统一为与轮廓切割一致的 T3 分组细线列表与 2 张任务卡（常驻内嵌模板下拉框与悬浮窗状态胶囊）。
- **原生模板与起刀点提速**：`OpenTemplateDialog` 合并单次子窗口遍历；`TemplateDialog` 支持复用外部 `RemoteMemory` 并以纯托管缓冲零 `AllocHGlobal` 打包 `TVITEMW`；`WaitComputation` 缩短 settle 至 `0.12s`、前 `0.5s` 用 `15ms` 步长并降低稳定期弹窗全扫描频率（进/出 settle 必扫）；`MethodLibrary` 增加 `.mth` 解析结果缓存、校准 JSON 文件戳缓存与优先短路；起刀点探测增加 `(mainHwnd, btnStart, btnInsert)` 句柄缓存并改用 `ThreadPool` 派发，执行入口复用缓存主窗口句柄并精简重复前台校验。
- **悬浮窗毛刺修复、主题切换提速与设置页结构统一**：`JdpaintFloatingBarForm.SetChoices` 增加脏检查跳过无效重建、折叠态补挂滚轮切模板、同步刷新折叠态 ToolTip 并动态跟随触发键；移除 `Region` 硬裁切改用 1px 矩形外框；切换为 T3 纯中性 Zinc 双主题色板并优化换肤速度与冷启动；统一运行日志窗与异常排查窗为 T3 极简风；统一参数设置窗精简为 **13 页**并将通用设置拆分为 `1.1`/`1.2`/`1.3` 三个子页以统一侧栏层级；修复原地展开卡片缩窄问题。
- **独立迁移与桌面图标**：将 V3 独立迁至 `C:\Users\HaHa\Desktop\AI\CAD插件` 并与历史 V2 仓库解耦；新增 `#26` 激光斜切（Laser Beam）多尺寸应用图标（`resources\app.ico`、`resources\app_icon.svg`、`tools\build_app_icon.py`）并接入 EXE 与全部 WinForms 窗体（`AppIconHelper.cs`）。
- **当前状态**：本机及 Windows XP SP3 全自动端到端实测 21/21 + 4 截图人工验图已通过。

## V3.0.0（已封版正式版 · 2026-12-29）

- **架构升级**：纯 C# 2.0 / `.NET Framework 2.0` x86 单文件便携版（内嵌 `build\PureCS.Engine.dll`），产物按版本/渠道/日期命名（`dist\CAD插件_V3.0.0_测试版_YYYYMMDD.exe` / `CAD插件_V3.0.0_正式版_YYYYMMDD.exe`）并与窗口标题自动同步；零 Python 依赖、零第三方 DLL、免管理员权限。
- **1:1 复刻与对拍**：完整复刻 V2.0.0 全部 8 张 CAD 核心任务卡 + 2 张精雕 5.21 刀路任务卡与统一 12 页参数设置窗，14/14 V2 黄金对拍 0 差异。
- **质量与护栏**：11 项 1:1 找茬清零（含任务 8 热键、任务 2 局部细笔画降级与全中文回报、精雕桥接异步化、任务 3 选图顺序、高分屏字体清晰度）；新增精雕左键直点开关并修复首击节点编修假可用竞态（`f9ba921`）；上线 `--ui-smoke` 126 视图纯 C# 硬检测并修复 8 项真实 UI 布局缺陷；补齐与 V2.0 同级的 13 条硬性规则、12 条防走样契约、纯缺陷台账与统一门禁体系对接。
- **当前状态**：Windows XP SP3 全自动端到端实测 21/21 + 4 截图人工验图已通过，已同号转正封版。
