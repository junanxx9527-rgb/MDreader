# MDreader

MDreader 是一个轻量 Windows 桌面 Markdown 阅读与编辑器。它的目标不是做一个复杂的文档平台，而是让用户可以快速打开 `.md` 文档，流畅阅读，顺手编辑，并保留接近 Typora/Obsidian Live Preview 的连续渲染体验。

当前版本使用 WinForms + WebView2 构建，启动快，依赖少，最终入口是 `MDreader.exe`。

## 快速开始

1. 下载仓库内容或 Release 压缩包。
2. 保持下面几个文件在同一目录：
   - `MDreader.exe`
   - `Microsoft.Web.WebView2.Core.dll`
   - `Microsoft.Web.WebView2.WinForms.dll`
   - `WebView2Loader.dll`
3. 双击 `MDreader.exe` 启动。
4. 使用 `Ctrl+O` 打开 Markdown 文件，或把 `.md` 文件拖入窗口。

> PDF、数学公式和 Mermaid 图表依赖 WebView2 预览效果。Windows 10/11 通常已经带有 WebView2 Runtime；如果预览内核不可用，程序会回退到旧 WebBrowser，但现代渲染体验会下降。

## 主要功能

- 连续渲染编辑：右侧是一个连续阅读面，点击当前行或结构块后进入源码编辑，其它内容保持渲染状态。
- 左侧导航器：文件、大纲、搜索三页合一。
- 多文档标签：支持多个 Markdown 文件同时打开，标签可点击关闭，也支持鼠标中键关闭。
- 会话恢复：空启动会恢复上次工作区、打开标签和当前标签。
- 当前文档搜索与工作区全局搜索：结果可跳转并在右侧正文高亮。
- WebView2 现代预览：支持清晰的 HTML、表格、图片、数学公式和 Mermaid 图表渲染。
- 深色模式：覆盖标题栏、菜单、文档标签、左侧导航和 WebView 正文，适合长时间写作。
- 图片资源管理：粘贴或拖入图片时自动复制到资源目录，并插入相对 Markdown 链接。
- 表格工具：插入表格、网格化编辑表格、格式化表格、添加行列。
- 导出：支持 HTML 导出和基于 WebView2 渲染结果的 PDF 导出。
- 写作辅助：专注模式、打字机模式、括号/引号/反引号/美元符号自动补全。
- 换行兼容：支持 CRLF、LF、CR；行尾两个空格或反斜杠会渲染为硬换行。

## 常用快捷键

| 快捷键 | 功能 |
| --- | --- |
| `Ctrl+O` | 打开文件 |
| `Ctrl+Shift+O` | 打开工作文件夹 |
| `Ctrl+S` | 保存 |
| `Ctrl+Shift+S` | 另存为 |
| `Ctrl+F` | 聚焦搜索页 |
| `Ctrl+W` | 关闭当前标签 |
| `F5` | 隐藏/显示左侧导航器 |
| `Ctrl+D` | 切换深色模式 |
| `Ctrl+E` | 导出 HTML |
| `Ctrl+Shift+E` | 导出 PDF |
| `Ctrl` + `+` / `-` | 调整内容缩放 |
| `Ctrl+0` | 重置缩放到 120% |
| `Ctrl+Shift+F` | 专注模式 |
| `Ctrl+Shift+T` | 打字机模式 |
| `Ctrl+Shift+A` | 自动补全符号 |
| `Ctrl+Shift+M` | 插入表格 |
| `Ctrl+Alt+T` | 网格编辑当前表格 |
| `Ctrl+Alt+L` | 格式化当前表格 |
| `Ctrl+Alt+R` | 当前表格下方添加行 |
| `Ctrl+Alt+C` | 当前表格右侧添加列 |
| `Ctrl+Shift+I` | 只执行图片粘贴 |

## Markdown 支持情况

已支持：

- 标题、段落、引用、列表、任务列表、代码块、分割线
- 表格与表格对齐
- `[TOC]` 目录与标题锚点
- GitHub 风格提示块：`NOTE`、`TIP`、`IMPORTANT`、`WARNING`、`CAUTION`
- 脚注
- `==高亮==`
- 行内 `$...$` 与块级 `$$...$$` 数学公式
- `mermaid` 代码块图表
- 图片粘贴、拖入、放大查看和坏图提示

仍在追平：

- 完整 Typora 式逐字级所见即所得编辑
- 正文内表格所见即所得编辑和拖拽列宽
- 未命名文档快照与崩溃恢复
- Word/Pandoc 导出和 PDF 高级设置
- 离线 MathJax/Mermaid 资源包
- 外部主题包和更多用户自定义选项

路线图见 [TYPORA_PARITY.md](TYPORA_PARITY.md)。

## 构建与验证

普通用户只需要运行 `MDreader.exe`，不需要构建。

开发或修改代码后，可以运行：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -SmokeTest
```

这个命令会：

- 使用 .NET Framework `csc.exe` 编译 `MDreader.exe`
- 引用同目录的 WebView2 依赖
- 执行 `tests/MarkdownSmokeTest.cs`，验证标题、TOC、硬换行、任务列表、表格对齐、Mermaid 和行内数学

如果 `MDreader.exe` 正在运行，脚本会输出 `MDreader.updated.exe`，待旧窗口关闭后再替换正式入口。

## 项目结构

```text
MDreader.exe                         最终可运行入口
Program.cs                           程序入口与 DPI 初始化
MainForm.cs                          主窗口、文件工作区、WebView2 预览和编辑交互
Markdown.cs                          Markdown 到 HTML 的轻量转换器
TableEditorForm.cs                   表格网格编辑窗口
MDreader.manifest                    DPI 与权限声明
Microsoft.Web.WebView2.*.dll         WebView2 WinForms 依赖
WebView2Loader.dll                   WebView2 loader
build.ps1                            一键编译和烟测脚本
tests/MarkdownSmokeTest.cs           Markdown 核心能力烟测
TYPORA_PARITY.md                     Typora 追平路线
```

## 许可证

当前仓库暂未声明开源许可证。下载、分发或商用前请先联系仓库所有者确认授权方式。