# CAD插件 PureCS（V3.0.0）

> 当前版本：**V3.0.0（开发联调中 / 未封版）**
> 运行目标：Windows XP SP3 · AutoCAD 2007 · JDPaint 5.21 · `.NET Framework 2.0`（x86）
> 交付形态：纯 C# 2.0 单文件便携版 `dist\CAD插件.exe`（内嵌 `PureCS.Engine.dll`，SHA256 校验按需释放）

## 项目简介

`CAD插件_PureCS` 是对只读基准仓 `CAD插件_V1.7.16_T3交接独立版`（V2.0.0 Python/Tkinter 版）的 **1:1 纯 C# 2.0 / .NET 2.0 重构版**：
- 零 Python 运行时依赖、零第三方 DLL 依赖、免安装、免管理员权限；
- 完整复刻 **8 张 CAD 核心任务卡**（闭合多段线、图形内缩、手动选图切割、水平对齐、排版对齐、一键标注尺寸、删除重叠线/图形、一键净图隔离）与 **2 张精雕 5.21 同色刀路任务卡**（设起点并生成刀路、模板悬浮窗）；
- 统一 12 页非模态“参数设置”窗口（3 档字号、浅/深双主题、实时自动保存、纯中文报错兜底）；
- 内置 12 条防走样契约（[`PARITY_CONTRACT.md`](PARITY_CONTRACT.md)）与统一门禁体系。

## 快速构建与门禁

```powershell
# 一键编译（先编引擎 DLL，再内嵌编译单文件 EXE，并自动跑 parity_gate.ps1）
.\build.bat
# 或
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1

# 统一门禁入口
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 fast
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 verify
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\gate.ps1 release
```

## 目录结构

```text
CAD插件_PureCS/
  src/
    Contracts/      # L0 契约：版本、默认值、设置模型、纯中文报错格式化
    Infra/          # L1 基础设施：AutoCAD 原生命令/守卫/日志、GDI 文字、原子 JSON
    Core/           # L2 纯几何与业务算法：Bh/Inset/Cut/Align/Layout/Dimension/Overlap/Impurity
    Tasks/          # L3 8 张 CAD 任务卡编排（Tasks/Common/ 存放跨任务只读/扫描桥接）
    App/            # L4 应用状态机、设置服务、引擎命令入口与单 EXE 宿主（Host）
    Jdpaint/        # 精雕 5.21 独立特性域（刀库、模板、向导、热键、Win32）
    Ui/             # L5 WinForms UI（主窗、8 卡网格、设置页、排错窗、精雕界面）
  tests/golden/     # V2.0 黄金 JSON 对拍基线
  tools/            # 门禁、防走样、静态检查、对拍脚本与编译/回归测试集
  build/            # 编译中间产物（PureCS.Engine.dll、生成哈希）
  dist/             # 最终单文件产物（CAD插件.exe）
```

## 文档导航

- [`AGENTS.md`](AGENTS.md) — AI 协作与开发硬性规范（13 条硬性规则）
- [`START_HERE_FOR_AI.md`](START_HERE_FOR_AI.md) — AI 快速接手代码地图
- [`AI_HANDOFF.md`](AI_HANDOFF.md) — 当前版本交接状态与下一步
- [`PRODUCT_SPEC_AND_BOUNDARIES.md`](PRODUCT_SPEC_AND_BOUNDARIES.md) — 产品功能全景、能力边界与永久移除项
- [`PARITY_CONTRACT.md`](PARITY_CONTRACT.md) — V2 1:1 防走样 12 条死规矩
- [`DESIGN.md`](DESIGN.md) — UI 设计系统与 WinForms 渲染规范
- [`README_ARCHITECTURE.md`](README_ARCHITECTURE.md) — 两段式架构与阶段实测结论
- [`VERSION_SUMMARY.md`](VERSION_SUMMARY.md) / [`CHANGELOG.md`](CHANGELOG.md) / [`BUGFIX_LOG.md`](BUGFIX_LOG.md) — 版本摘要、变更日志与纯缺陷台账
