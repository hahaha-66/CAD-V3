# DESIGN.md — CAD插件 PureCS（V3.0.0）UI 设计系统规范

> 本文件继承 V2.0 双主题工业设计系统（浅色 **IBM Carbon / SAP** 工程风、暗色 **Linear** 深炭黑风），并针对 **Windows XP SP3 + `.NET Framework 2.0` + WinForms** 补充具体渲染与防走样硬约束。

---

## 1. 设计原则与 WinForms 硬性约束

1. **快捷、稳定、零卡顿优先**：界面服从高频一键直达，严禁为视觉装饰阻塞 UI 主线程。
2. **高分屏与 XP 零发虚（强制）**：
   - 全部核心窗体与自绘网格控件必须设置 **`AutoScaleMode = AutoScaleMode.None`**：`MainForm.cs`、`SettingsForm.cs`、`QuickParamDialog.cs`、`LogViewerForm.cs`、`FaultAdvisorForm.cs`、`CadHomeGrid.cs`、`JdpaintFloatingBarForm.cs`、`JdpaintSchemeEditorForm.cs`、`JdpaintHomePanel.cs`；
   - `CadHomeGrid.cs` 与 `SideRail.cs` 自绘文字强制使用 **`TextRenderingHint.ClearTypeGridFit`**，杜绝半像素发虚与锯齿。
3. **三档字号统一管理（`src\Ui\ThemePalette.cs`）**：
   - 支持 **`standard`（标准）**、**`large`（大字）**、**`xlarge`（超大护眼，常量 `FONT_SCALE_XLARGE = "xlarge"`）** 三档；
   - 所有控件字号统一通过 `ThemePalette` 获取，CAD 与精雕联动，禁止孤立硬编码字号。
4. **交互零跳动、零闪烁、零遮挡**：
   - 悬停态与完成态切换严禁改变控件几何尺寸；
   - 启用双缓冲绘制，严禁高频全量重建子控件树；
   - 兼容 Windows XP `800×600` / `1024×768` 工作区，所有文案零截断零遮挡。
5. **WCAG AA 对比度要求**：所有正文、提示字、齿轮图标与饱和色徽标文字对比度均须 **≥ 4.5:1**（浅色与暗色双主题均须达标）。
6. **纯中文视觉提示与图标规范**：所有错误/状态文案经 `ChineseErrorFormatter` 转为纯中文，日志窗禁止暴露 `+ "pt"` 等英文单位；所有图标采用纯 GDI+ 矢量绘制（`src\Ui\VectorIcons.cs`），**严禁在生产 UI 文本中出现 XP 宋体易缺字/变方框的 Unicode 图标符号（如 `⚙`、`▾`、`▸`、`↻`、`⌖`、`✓`、`⚠` 等）**。

---

## 2. 双主题语义色板（单源定义：`src\Ui\ThemePalette.cs`）

### 2.1 浅色模式（IBM Carbon + SAP 工程风）

| 语义角色 | Hex | 用途 |
| :--- | :--- | :--- |
| 窗口画布底 | `#f4f5f7` | 主窗口与设置页底色 |
| 顶栏 / 底栏 / 卡片底 | `#ffffff` | 顶栏、底栏、8 张任务卡与设置分组卡 |
| 卡片悬停底 | `#f7faff` | 极淡工程蓝悬停反馈 |
| 卡片常态 / 悬停边框 | `#d5d9e0` / `#78a9ff` | 1px 清晰轮廓线 |
| 主强调色（加工主链 1–5） | `#0f62fe` | 工程蓝主按钮、主链左侧 3px 强调条 |
| 辅助强调色（清理标注 6–8） | `#0f766e` | 工程青辅助卡左侧 3px 强调条 |
| 运行中 / 完成语义色 | `#d97706` / `#18794e` | 琥珀橙运行中、森绿完成态 |
| 主正文 / 次级字 / 提示字 | `#16181d` / `#3e4451` / `#5c6370` | 清晰阅读层级（WCAG AA ≥ 4.5:1） |

### 2.2 暗色模式（Linear 深炭黑风）

| 语义角色 | Hex | 用途 |
| :--- | :--- | :--- |
| 窗口画布底 / 顶底栏 | `#0f1012` / `#15171c` | 深炭黑低眩光表面阶梯 |
| 卡片底 / 悬停底 | `#181a1f` / `#1f2229` | 清晰层次 |
| 卡片常态 / 悬停边框 | `#272a32` / `#6e8efb` | 细锐边框 |
| 主强调色 / 辅助强调色 | `#6e8efb` / `#2dd4bf` | 蓝紫高亮与高对比工程青 |
| 主正文 / 提示字 | `#f5f6f8` / `#9199a8` | 锐利对比度 |

---

## 3. 核心组件交互与布局规范

### 3.1 首页 4×2 八张任务卡（`src\Ui\CadHomeGrid.cs` & `src\Ui\MainForm.cs`）
- 左侧 3px 强调条：常态任务 1–5 为主强调色、6–8 为辅助工程青；运行中切琥珀橙；刚完成切森绿。
- **底部芯片动态刷新（强制）**：`MainForm.RefreshQuickParamChips` 必须实时刷新全部 8 个任务卡 ID：
  - `"bh"`（含 `"同色匹配"`）、`"inset"`、`"cut"`、`"align"`、`"layout"`（含 `layout_material` / `layout_quantity` / `layout_customer`）、`"dimension"`（含 `"整数"`）、`"overlap"`、`"clean_impurity"`。
- 可点击快捷改参芯片与只读展示芯片在配色与边框上清晰区分。

### 3.2 快捷参数弹窗（`src\Ui\QuickParamDialog.cs`）
- 重写 `OnDeactivate` 实现失焦自动收回，且必须检查 `IsAnyComboDroppedDown`——下拉列表展开期间不得误关弹窗。
- 任务 5（`layout`）快捷编辑精简为 `layout_material`、`layout_quantity`、`layout_customer` 三项，禁止塞入策略/板宽等低频项。

### 3.3 统一 11 页参数设置窗（`src\Ui\SettingsForm*.cs`）
- 左侧纵向分组导航（`1 通用设置`、`2 轮廓切割`、`3 精雕`），内容超出高度时自动滚动。
- **实时自动保存（强制）**：参数修改后在 `SettingsForm.AutoSave.cs` 实时落盘并显示 `"已自动保存"` 反馈，无需反复点确定；禁止回流冗余导航项。

### 3.4 字体与间距栅格
- 字体回退链：`Microsoft YaHei UI` → `Microsoft YaHei` → `SimHei` → `SimSun`（WinXP 安全回退）。
- 间距统一采用 4px 倍数（`4 / 8 / 12 / 16`），保证小屏与 `xlarge` 字号下均无拥挤与裁切。

### 3.5 纯 GDI+ 矢量图标（`src\Ui\VectorIcons.cs`）
- 所有图标由 24×24 虚拟栅格横平竖直 + 45° 工业矢量路径绘制，换肤与状态切换原地改色，零图片资源依赖、零缺字方框。
- **禁止缺字 Unicode 符号**：严禁在可见生产 UI 控件文本中引入 XP 宋体缺字/变方框的 Unicode 图标符号（`⚙`、`▾`、`▸`、`↻`、`⌖`、`✓`、`⚠` 等）。
