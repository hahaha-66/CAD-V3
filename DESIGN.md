# DESIGN.md — CAD插件 PureCS（V3.0.5，开发联调中 / 未封版）UI 设计系统规范

> 本文件定义 V3.0.3（开发联调中 / 未封版） **四层立体色阶双主题设计系统**（浅色 **Cool Slate Studio**、暗色 **Deep Graphite Studio**），并针对 **Windows XP SP3 + `.NET Framework 2.0` + WinForms** 约束渲染、字体与交互边界。

---

## 1. 设计原则与 WinForms 硬性约束

1. **快捷、稳定、零卡顿优先**：界面服从高频一键直达，严禁为视觉装饰阻塞 UI 主线程。
2. **高分屏与 XP 零发虚（强制）**：
   - 全部核心窗体与自绘列表控件必须设置 **`AutoScaleMode = AutoScaleMode.None`**：`MainForm.cs`、`SettingsForm.cs`、`QuickParamDialog.cs`、`LogViewerForm.cs`、`FaultAdvisorForm.cs`、`CadHomeGrid.cs`、`JdpaintFloatingBarForm.cs`、`JdpaintSchemeEditorForm.cs`、`JdpaintHomePanel.cs`；
   - `CadHomeGrid.cs` 与 `SideRail.cs` 自绘文字强制使用 **`TextRenderingHint.ClearTypeGridFit`**，杜绝半像素发虚与锯齿。
3. **三档字号统一管理（`src\Ui\ThemePalette.cs`）**：
   - 支持 **`standard`（标准）**、**`large`（大字，默认）**、**`xlarge`（超大护眼，常量 `FONT_SCALE_XLARGE = "xlarge"`）** 三档；
   - 所有控件字号统一通过 `ThemePalette` 获取并缓存复用，CAD 与精雕联动，禁止孤立硬编码字号。
4. **交互零跳动、零闪烁、零遮挡与零定时器动画**：
   - 悬停态、展开/折叠态与完成态切换严禁改变相邻控件或外框的意外几何跳动；
   - **零定时器动画原则**：禁用 `Timer` 逐帧补间/呼吸动画，状态变化通过快照严格 diff 触发最小化重绘，兼顾 XP 性能与零闪烁；
   - 启用双缓冲绘制（`Win32WindowHelper.EnableDoubleBuffer`），换肤走 `IThemeAwareControl.ApplyTheme` 强类型路径，严禁高频反射遍历或全量重建子控件树；
   - 兼容 Windows XP `800×600` / `1024×768` 工作区，所有文案零截断零遮挡。
5. **WCAG AA 对比度要求**：所有正文、提示字、齿轮图标与饱和色徽标文字对比度均须 **≥ 4.5:1**（浅色与暗色双主题均须达标）。
6. **纯中文视觉提示与图标规范**：所有错误/状态文案经 `ChineseErrorFormatter` 转为纯中文，日志窗禁止暴露 `+ "pt"` 等英文单位与技术黑话；所有图标采用纯 GDI+ 矢量绘制（`src\Ui\VectorIcons.cs`），**严禁在生产 UI 文本中出现 XP 宋体易缺字/变方框的 Unicode 图标符号（如 `⚙`、`▾`、`▸`、`↻`、`⌖`、`✓`、`⚠` 等）**。

---

## 2. 双主题语义色板（单源定义：`src\Ui\ThemePalette.cs`）

扩展至 **92 个语义色键**（在原有 84 键基础上新增 `FocusRing*` / `KeyCap*` / `Toggle*` 三组语义色键），升级为四层立体色阶（浅色 **Cool Slate Studio** / 暗色 **Deep Graphite Studio**，由画布底 → 侧栏/凹槽 → 卡片/顶底栏 → 描边与高亮逐层区分，仅在交互强调与语义状态处引入饱和色）。

### 2.0 V3.0.3 新增语义色键组（`84 -> 92`）

- **`FocusRing*`**：AntdUI / PowerToys 风格双层键盘焦点环（外柔光环 + 内锐利高对比边），用于全键盘导航时的清晰焦点定位；
- **`KeyCap*`**：快捷键键帽底色、描边与文字色（适配数字键帽 `1~8` 与折叠态键帽提示）；
- **`Toggle*`**：`ModernToggleSwitch` 胶囊开关的开启/关闭轨道与滑块语义色。

### 2.1 浅色模式（Cool Slate Studio · 四层立体色阶）

| 语义角色 | 键名 | Hex | 用途 |
| :--- | :--- | :--- | :--- |
| 窗口画布底 | `bg` | `#FAFAFA` | 主窗口、设置页与日志终端底色 |
| 卡片底 / 顶栏底 | `card_bg` / `head_bg` | `#FFFFFF` | 顶栏、分组细线列表容器、设置行式卡片 |
| 侧栏 / 凹槽底 | `rail_bg` | `#F4F4F6` | 设置页左导航、分段停靠槽、状态底栏 |
| 卡片 / 细线边框 | `card_border` | `#E4E4E9` | 1px 清晰轮廓与内部分割基准 |
| 主强调色 | `accent` | `#18181B` | 主按钮、选中徽标与高对比品牌标识 |
| 品牌蓝 | `brand_blue` | `#2563EB` | 加工主链强调、可编辑芯片与焦点框 |
| 辅助强调色 | `aux_accent` | `#0F766E` | 标注与清理（6–8）辅助强调 |
| 主正文 | `text` | `#111114` | 一级标题与正文 |
| 提示字 | `hint` | `#5F5F6B` | 次级说明、快捷键与辅助提示 |
| 强调底反白字 | `badge_on_accent_fg` | `#FAFAFA` | `accent` 实色底上的高对比前景色 |

### 2.2 暗色模式（Deep Graphite Studio · 四层立体色阶）

| 语义角色 | 键名 | Hex | 用途 |
| :--- | :--- | :--- | :--- |
| 窗口画布底 | `bg` | `#09090B` | 深曜黑主画布与日志终端底色 |
| 卡片底 | `card_bg` | `#141418` | 列表容器与设置行式卡片 |
| 侧栏 / 顶底栏 | `rail_bg` / `head_bg` | `#0F0F12` | 设置左导航、顶栏与状态底栏 |
| 卡片 / 细线边框 | `card_border` | `#24242D` | 锐利低噪 1px 轮廓线 |
| 主强调色 | `accent` | `#FAFAFA` | 主按钮与高对比反色标识 |
| 品牌蓝 | `brand_blue` | `#60A5FA` | 加工主链高亮、交互焦点与可编辑芯片 |
| 辅助强调色 | `aux_accent` | `#2DD4BF` | 标注与清理（6–8）高对比青色强调 |
| 主正文 | `text` | `#FAFAFA` | 一级标题与正文 |
| 提示字 | `hint` | `#94949F` | 次级说明与辅助提示 |
| 强调底反黑字 | `badge_on_accent_fg` | `#09090B` | `accent` 实色底上的高对比深字 |

---

## 3. 核心组件交互与布局规范

### 3.1 窄条 3 段式主工作台（`src\Ui\MainForm.cs` & `MainForm.DockAndFocus.cs`）
- **顶栏**：品牌蓝标 + 加粗标题 + **CAD 连接状态胶囊** | 右侧分段停靠切换 **`[左][中][右]`** + 浅/深主题切换按钮。
- **双主 Tab 栏**：`轮廓切割` | `精雕刀路` 双工作区一键切换，配备 **Tab 矢量图标 + 底部 2px 蓝条**指示当前激活页。
- **极简底栏**：左侧单行运行状态与提示（点击直达运行日志窗），右侧精简 **图标三键**，去除多余按钮噪声。

### 3.2 CAD 8 张独立圆角任务卡与无缝内联展开（`src\Ui\CadHomeGrid.cs` & `CadHomeGrid.InlineEditor.cs`）
- 由旧版分组细线容器升级为 **8 张独立圆角任务卡（`CadTaskCardControl`）**，保留两组语义分区：
  - **分组 1（`核心加工`）**：任务 1–5（`bh`、`inset`、`cut`、`align`、`layout`）；
  - **分组 2（`标注与清理`）**：任务 6–8（`dimension`、`overlap`、`clean_impurity`）。
- **全圆角胶囊下拉与无缝 0 重叠内联展开**：
  - 任务卡内下拉选择统一采用**全圆角胶囊下拉**风格，与卡片圆角和四层色阶协调；
  - `MainForm.DockAndFocus.cs` 与 `CadHomeGrid.cs` 补齐 `ProcessCmdKey` 全键盘导航、数字键帽 **`1~8`** 直达、展开编辑区时的**左侧引导条**与自动焦点流转；
  - 点击任务 2（内缩）、任务 3（切割）、任务 5（排版）的可编辑芯片在对应卡片下方**无缝 0 重叠内联展开**编辑区，无需弹出独立模态框（`QuickParamDialog.cs` 仅作为兼容保留，失焦关闭时保护展开下拉框）：
  - **任务 2 / 3（`inset` / `cut`）**：**不设常用值预设按钮**，直接输入数值并支持回车保存/校验；
  - **任务 5（`layout`）**：精简聚焦 `layout_material`、`layout_quantity`、`layout_customer` 三项。
- **底部芯片动态刷新（强制）**：`MainForm.RefreshQuickParamChips` 必须实时刷新全部 8 个任务卡 ID：`"bh"`（含 `"同色匹配"`）、`"inset"`、`"cut"`、`"align"`、`"layout"`、`"dimension"`（含 `"整数"`）、`"overlap"`、`"clean_impurity"`。

### 3.3 精雕首页与迷你模板悬浮窗（`src\Ui\Jdpaint\`）
- **精雕首页（`JdpaintHomePanel.cs`）**：同步对齐同一套 V2 视觉语言——顶部「精雕任务」分组小标题下采用 **`JdpaintTaskCardControl` 独立分卡**（与 CAD 8 张独立圆角任务卡同源），含 2 张任务卡：任务 1「`设起点并生成刀路`」（左侧状态点 + 序号 `1` + 标题 + 右侧热键提示与设置齿轮，下方**模板区与卡片一体衔接**，常驻内嵌「`模板`」标签与全圆角胶囊 `ModernComboBox` 模板下拉框，无左右箭头切换按钮）、任务 2「`模板悬浮窗`」（左侧状态点 + 序号 `2` + 标题 + 右侧「`已开启`」/「`已关闭`」全圆角状态胶囊与设置齿轮）；内容超出窗口高度时采用内部滚轮滚动，不预扣滚动条宽度以免缩窄卡片；底部保留仅在运行/告警/错误时显示的瞬态运行栏。已彻底移除顶部精简连接状态条（「`未检测到窗口`」+ 右侧热键徽标）、首页冗余按钮（`暂停触发`、`刷新模板`、`精雕设置`）、独立参数展示与核对/方案编辑入口。
- **迷你模板悬浮窗（`JdpaintFloatingBarForm.cs`）**：无边框顶置窄条，同步对齐 V2 视觉语言——采用**标题栏/正文分层**设计，搭配**全圆角状态/热键胶囊**；**移除易产生锯齿的 `Region` 硬裁切**，改用清晰 1px `BorderStrong` 矩形外框 + 顶部 2px 强调线；支持折叠/展开双态且切换零跳动、零轮询重建闪烁；与 `JdpaintHomePanel.cs` 均通过 **`BarVisualState` 状态快照严格 diff** 触发零闪烁最小重绘，折叠态展示状态圆点与 KeyCap 键帽提示。

### 3.4 统一 13 页参数设置窗（`src\Ui\SettingsForm*.cs`）
- **页面清单（13 页，已移除旧 `3.2 真实刀具库`）**：
  - `1 通用设置`（纯分组标题，下拆 3 项：`1.1 选图反馈`、`1.2 界面字号`、`1.3 界面主题`）；
  - `2.1–2.8 轮廓切割`（闭合多段线、图形内缩、手动切割、水平对齐、排版对齐、标注尺寸、删除重叠、净图隔离）；
  - `3.1 设起点并生成刀路`、`3.2 精雕模板库`。
- **左导航交互**：无边框平铺列表，选中项配 **3px 高亮竖条**（`SideRail` 同步补齐聚焦环与键盘切页）；顶部搜索框带自绘清空按钮 `SearchClearButton`，输入关键词后**自动隐藏空分组**，无匹配时展示**搜索无结果空态**；支持 **`Ctrl+F`（聚焦搜索）/`Alt+Up`/`Alt+Down`（上下切页）** 键盘导航；`Esc` 优先收起展开的下拉框再关闭窗口；`Ctrl+0` 一键回到 `1 通用设置`。
- **右侧内容区（T3 布局）**：外置分组小标题 + 1px 细线行式卡片（`SurfaceCard`）；主开关接入 `ModernCheckBox.ToggleStyle` 胶囊开关（保留 `CheckBox` 兼容）；`2.5 排版对齐` 按 **3 分组**呈现（`1. 板材规格与四边留白`、`2. 排件间距、策略、复制特征与输出图层`、`3. 板下显示参数词库`）；`3.2 精雕模板库` 使用无边框自绘 `OwnerDrawFixed` 清单（`DrawMode.OwnerDrawFixed`），自适应深浅主题。
- **实时自动保存与校验**：修改参数后经 `SettingsForm.AutoSave.cs` 实时落盘并提示 `"已自动保存"`；校验失败时**顶部提示条动态测高**（防长文案裁切）并调用 `HighlightErrorInput` **红框高亮、自动滚位并聚焦出错控件**；点击 `"恢复本页默认"` 弹出二次确认对话框。
- **精雕方案编辑器（`JdpaintSchemeEditorForm*.cs`）**：全部 5 Tab 统一 `SurfaceCard` 分组卡片体系与顶部圆角状态胶囊，支持 `Ctrl+S`（保存）、`Esc`（取消/关闭）、`Ctrl+Tab`（切 Tab）键盘流。

### 3.5 独立运行日志窗、异常排查窗与轻量弹窗/提示条
- **运行日志窗（`LogViewerForm.cs`）**：T3 无接缝终端视图，画布底色与主窗体 `bg` 一致，顶部紧凑单行工具栏 + 细分割线，配备**胶囊级别筛选**与**标题行微提粗**，去除多余边框嵌套。
- **异常排查窗（`FaultAdvisorForm.cs`）**：统一使用 **「异常排查」** 称谓（默认标题 `"任务异常排查"`），窗口顶部绘制 **2px 严重度细线色条**（危险/警告/信息），异常项卡片配语义色条、圆角代码徽标与纯 GDI+ 矢量圆徽；修复按钮获焦按 `Enter` 误关窗问题；技术细节默认折叠且不直接暴露英文黑话。
- **快捷参数弹窗（`QuickParamDialog.cs`）**：标题分割线、预设实时联动与 3 字段排版卡片，兼容保留并保护展开下拉框。
- **主题弹窗与内联提示条（`ThemedMessageDialog.cs` & `InlineBanner.cs`）**：`ThemedMessageDialog` 顶部绘制 2px 语义强调线并显式聚焦默认按钮；`InlineBanner` 左侧绘制 3px 语义强调竖条，关闭按钮悬停显示细框。

### 3.6 字体、间距栅格、矢量图标与现代基础控件
- 字体回退链：`Microsoft YaHei UI` → `Microsoft YaHei` → `SimHei` → `SimSun`（WinXP 安全回退）。
- 间距统一采用 4px 倍数（`4 / 8 / 12 / 16`），保证小屏与 `xlarge` 字号下均无拥挤与裁切。
- 图标统一使用 `src\Ui\VectorIcons.cs` 的 24×24 虚拟栅格 GDI+ 矢量路径，换肤原地改色，零图片依赖、零缺字方框。
- **双层焦点环、键帽与胶囊开关**：`UiDrawHelper.cs` 提供 AntdUI / PowerToys 风格双层焦点环、KeyCap 键帽徽标与左侧选中指示条绘制原语；`RoundedButton.cs`、`ModernInputs.cs`、`SurfaceCard.cs` 统一接入该焦点与引导规范；提供 `ModernToggleSwitch.cs` 无边框胶囊开关控件及 `ModernCheckBox.ToggleStyle` 胶囊开关模式（保留 `CheckBox` 兼容，基于 `Toggle*` 语义色键与双缓冲静态绘制，零定时器动画）。
