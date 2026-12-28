# CAD插件 PureCS（V3.0.0）— 功能全景、能力边界与核心原则规范

> 当前版本：**V3.0.0（开发联调中 / 未封版）**。
> 本文件继承只读基准仓 `CAD插件_V1.7.16_T3交接独立版` 的全部产品边界，并适配纯 C# 2.0 / `.NET 2.0` 单文件便携版架构；自动化防走样细则见 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)。

---

## 一、程序功能全景

### 1. 第一页：轮廓切割（AutoCAD 2007 — 8 大核心任务卡）

首页固定为 4×2 网格 8 张任务卡，支持数字键 `1`～`8` 启动、`Esc` 中断，点击任务卡默认切换至 AutoCAD。**全部 8 张任务卡均统一为手动框选区域（只处理框选范围），且每步选图须按回车/空格确认**；全部 8 处入口必须先调用 `CadSelectionGuard.ClearImpliedSelection` 清理隐含预选，并通过 `LayerFilter` 排除锁定层与隔离层。选图全程支持视觉反馈（默认 **AutoCAD 原生虚线高亮** `dash`，可在设置中切换为 **虚线 + 临时变色** `dash_color`，结束或 `Esc` 自动还原）。

| 编号 | 任务名称 | 核心功能摘要 | 默认输出图层（均支持自定义） |
| :---: | :--- | :--- | :--- |
| **1** | **闭合多段线** | 先点选基准取色再框选处理区域；保凸度清洗、Z 归零、多阶段 `PEDIT _J` 合并、样条/椭圆转换 | 原图层 |
| **2** | **图形内缩** | 先点选基准取色再框选范围；等效壁厚预判（局部细笔画自动预跳过降级，不误报整批失败）；自定义内缩距离与颜色；内外孔精准判定 | `内缩图形` |
| **3** | **手动选图切割** | 先点选基准取色再框选区域；`ResolveInputs` 必须早于 `UndoGuard.Begin()` 与关闭 `HIGHLIGHT`；自定义切割留量（默认 `3mm`）；平面图重构与弧线切割 | `切割图层` |
| **4** | **水平对齐** | 先点选基准取色再框选区域；轮廓 Z 归 0，无编号自动补号 `BH*` 仅写入输出层；旋转卡壳摆正、内孔保护、`-NGE`/`-N个` 数量展开 | `水平对齐图层` |
| **5** | **排版对齐** | 直接框选排版区域；3 种固定策略（按编号顺序 / 板尾智能重排 / 紧凑优先）；默认开启复制特征识别（默认 `P`，留空关闭），支持 `-N<特征>` 独立新图框与 `重复: N套` 合并；快捷弹窗精简为 `layout_material`、`layout_quantity`、`layout_customer` 三项 | `排版对齐图层` + `排版板框` |
| **6** | **一键标注尺寸** | 先点选基准取色再框选区域；普通模式与切割线分段标注（0～3 位小数）、文字错层避让、`%%c` 直径前缀 | `尺寸标注层` |
| **7** | **删除重叠线/图形** | 直接框选检查区域；跨图元等价去重（`LINE`/`CIRCLE`/`ARC`/`LWPOLYLINE`）、区间包含消除与删除复核 | 原图层 |
| **8** | **一键净图隔离** | 先选特征样本 → 再框选局部匹配 → 左键自由增减选 → 回车固定原图层保留已选（含尺寸标注与标题/客户文字）；未选杂质移入隔离层变灰置底锁定；支持全局快捷键 `Alt+Q` | 隔离层 `杂质隔离层` |

#### 全工序默认色系分工（单源定义：`src\Contracts\Defaults.cs`，均支持自定义）
- **1 闭合多段线**：绿色（ACI `3`） | **2 图形内缩**：青色（ACI `4`） | **4/5 对齐与排版成品轮廓**：白色（ACI `7`）
- **4 自动补号**：橙色（ACI `30`） | **6 一键标注尺寸**：黄色（ACI `2`） | **8 杂质隔离层**：暗灰（ACI `8`）
- **选图视觉反馈**：默认原生虚线（`dash`）；变色备用默认洋红（ACI `6`）

### 2. 第二页：精雕 5.21 同色刀路（2 大任务卡）

- 提供 **1 设起点并生成刀路** 与 **2 模板悬浮窗**（竖向迷你侧边卡）两大任务卡，以及「核对精雕」向导校准。
- **桥接与异步硬约束**：`PathTemplateWizardOps.cs` 与 `JdpaintWorkspaceController.cs` 均须注册 `ToolpathWizardBridge.Register()`；方案同步操作走 `ThreadPool.QueueUserWorkItem` 异步执行不阻塞 UI；取消时通过 `FindOpenWizard` 清理残留路径向导；严禁在执行路径调用阻断式大弹窗 `RaiseFaultAdvice(..., true)`。
- 自动同步 `Method.mth` 与真实刀具库 `ToolLib.tst`；`src\Jdpaint\SchemeStore.cs` 必须保留。

### 3. 统一 12 页非模态参数设置窗与辅助窗口

- 轮廓切割与精雕共用统一 12 页非模态“参数设置”窗口（左侧纵向分组导航，实时自动保存并提示 `"已自动保存"`）：
  - `1 通用设置`（选图反馈、临时变色、界面字号、界面主题）
  - `2 轮廓切割`（`2.1 闭合多段线`～`2.8 净图隔离`）
  - `3 精雕`（`3.1 设起点并生成刀路`、`3.2 真实刀具库`、`3.3 精雕模板库`）
- 独立日志窗口（`LogViewerForm.cs`）、任务故障排错窗口（`FaultAdvisorForm.cs`）与快捷参数弹窗（`QuickParamDialog.cs`，重写 `OnDeactivate` 且下拉框展开时不误关）。

---

## 二、能力与运行边界

### 1. 运行环境与工具链边界
- **目标环境**：Windows XP SP3、AutoCAD 2007、JDPaint 5.21、`.NET Framework 2.0`（x86）。
- **编译工具链**：`C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe`，参数 `/platform:x86 /warn:4 /warnaserror+ /optimize+ /codepage:65001`。
- **语法与依赖红线**：严禁 C# 3.0+ 语法/库（`var`、lambda `=>`、LINQ、自动属性、`async`/`await`、`$""`、`.NET 3.5+` API）；零第三方 DLL。
- **便携安全边界**：不写 `Program Files`、不写 `HKLM`、不申请管理员权限；引擎 DLL 释放至当前用户目录并做 SHA256 校验。

### 2. 永久禁止与永久移除项
- **绝不自动保存 CAD 图纸**：所有写操作只修改内存图纸并包在 `UndoGuard` 内。
- **绝不擅自缩放、拉伸或拆分原图形**；**排版对齐绝不跨选区擅自扩选**。
- **永久移除且禁止恢复**：
  - CAD 侧“工艺方案”栏（精雕侧 `src\Jdpaint\SchemeStore.cs` 必须保留）；
  - CAD 配置 JSON 导出/导入；
  - 首页“快速删除对象”与“清空闭合内图形”入口；
  - 主窗口悬浮小窗与主窗口置顶模式（任务故障排错窗口的按需置顶切换不在此列）；
  - 已淘汰旧文案与冗余导航项（由 `tools\parity_gate.ps1` 与 `tools\static_check.ps1` 拦截）。

---

## 三、PARITY_CONTRACT 12 条防走样契约摘要

全部 12 条硬性规则以 [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) 为准，由 `tools\parity_gate.ps1` 在每次 `build.ps1` 构建时强校验：
1. `src\` 全部 `.cs` 单文件行数 `<= 1200`；
2. 零静默空 `catch` 块；
3. 只读基准仓 `CAD插件_V1.7.16_T3交接独立版` 零污染（`git status --short` 必须为空）；
4. 精雕向导桥接 `ToolpathWizardBridge.Register()` 双处必注册；
5. 精雕异常零自动大弹窗（禁 `RaiseFaultAdvice(..., true)`）；
6. 精雕同步后台异步（`ThreadPool.QueueUserWorkItem`）& 取消清理残留向导（`FindOpenWizard`）；
7. 全 8 张 CAD 卡调用 `CadSelectionGuard.ClearImpliedSelection` & 卡 3 `ResolveInputs(` 早于 `UndoGuard.Begin()` / `SetWorkingValue("HIGHLIGHT", 0)`；
8. 全 9 个 CAD 命令接入 `CadRunning` / `AppendRunElapsed` 耗时统计；
9. 快捷参数弹窗 `OnDeactivate` 防下拉误关 & 卡 5 快捷编辑精简为 3 项；
10. 首页 `RefreshQuickParamChips` 覆盖全部 8 张任务卡芯片动态刷新；
11. 字体清晰度（`AutoScaleMode.None`、`ClearTypeGridFit`、`FONT_SCALE_XLARGE`）、实时自动保存 `"已自动保存"`、禁回流冗余导航项；
12. 全界面纯中文报错兜底（`ChineseErrorFormatter` 全覆盖，日志窗无 `+ "pt"` 等英文单位暴露）。

---

## 四、版本与发布红线

- 唯一版本源：`src\Contracts\Version.cs`，执行“测试版与正式版同号，验收通过后转正封版”。
- 未完成 Windows XP SP3 虚拟机实测并产出 `build\state\xp_pass_receipt.json` 前，当前版本 `V3.0.0` 必须标注“开发联调中 / 未封版”，严禁提前发布。
- 发布包与 AI 交接存档不得包含本机用户配置 `gui_settings_*.json` 及其 `.bak`、`logs\`、临时 `.tmp` 文件。
