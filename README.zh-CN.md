# MDreader

[English](README.md) · **简体中文**

**Windows · WinForms · WebView2 · 中文界面**

保留仓库根目录的程序、依赖 DLL 和资源。可先用一张临时表格试改一个单元格，拖动行柄调整顺序，按 Ctrl+S 保存后重新打开，核对 Markdown 源文。

MDreader 是一个轻量 Windows 桌面 Markdown 编辑器，目标是接近 Typora / Obsidian 的连续渲染写作体验，同时保留本地文件、快速启动和离线可用的简单感。

## 快速开始

普通用户直接运行根目录的 `MDreader.exe` 即可。

- `文件 > 打开` 打开单个 Markdown 文件。
- `文件 > 打开工作文件夹` 打开一个文档工作区。
- 左侧导航器包含 `文件`、`大纲`、`搜索` 三页。
- 右侧是连续渲染编辑视图：点击正文行可就地编辑，表格单元格可直接改文字。

## 主要功能

- 连续渲染编辑：正文按 Markdown 渲染，点击当前行或当前块进入编辑。
- 代码块编辑：在 ` ```语言 ` 围栏中实时区分关键字、字符串、注释、数字、函数和运算符；支持 C/C++、Java、C#、JavaScript/TypeScript、Python、Go、Rust、Ruby、Shell、PowerShell、SQL、JSON、HTML/XML、CSS、YAML 等常用语言。
- 代码块专属编辑辅助：只有进入 ` ```语言 … ``` ` 围栏代码编辑框后，才会自动补全 `()`、`[]`、`{}`、单双引号和反引号；普通 Markdown 正文不补全。再次输入右符号会直接越过，空符号对可一次退格删除；代码正文支持 Tab/Shift+Tab 缩进和 Enter 保持缩进，围栏首尾行不改写。
- 表格可视化编辑：直接改单元格；底部添加正文行，右侧添加列；顶部六点柄拖动列，左侧六点柄拖动正文行；所有结构操作直接改写 Markdown 原文。
- 表格安全操作：单击六点柄可选择整行或整列；按住 `Ctrl` 多选，按住 `Shift` 连续选择；`Delete` / `Backspace` 删除所选内容。表头行承担 Markdown 表头语义，不参与正文行拖动或删除。
- 宽表格平移：按住表格内容并用鼠标左键横向拖动即可平移；底部滚动条仍可使用，新增行按钮位于滚动条下方，不互相覆盖。
- 文件工作区：树状目录、最近文件、多文档标签、会话恢复、文件重命名/删除/拖拽移动和后台刷新。
- 搜索替换：当前文档或工作区搜索，支持大小写、整词和正则选项。
- Obsidian 式安全 HTML：常用 HTML、SVG 和 MathML 会在清洗危险内容后直接渲染；`script`、事件属性和危险 URL 会被移除。
- 外部嵌入：支持沙箱 `iframe`，并识别 Markdown 嵌入语法中的 YouTube、Vimeo、Bilibili、X/Twitter、音频、视频和 PDF。
- 图片、增强 MathJax、Mermaid、HTML/PDF 导出、深色模式、专注模式和打字机模式。
- 保存策略：已打开文件只在用户明确保存时写回；有未保存修改时，关闭窗口会询问“保存 / 不保存 / 取消”。未命名文档仍保留后台草稿安全网。

## 常用快捷键

| 快捷键 | 功能 |
| --- | --- |
| `Ctrl+O` | 打开文件 |
| `Ctrl+Shift+O` | 打开工作文件夹 |
| `Ctrl+S` | 保存 |
| `Ctrl+Shift+S` | 另存为 |
| `Ctrl+F` | 聚焦搜索页 |
| `Ctrl+H` | 聚焦替换输入 |
| `Ctrl+W` | 关闭当前标签 |
| `F5` | 隐藏/显示左侧导航器 |
| `Ctrl+D` | 切换深色模式 |
| `Ctrl+E` | 导出 HTML |
| `Ctrl+Shift+E` | 导出 PDF |
| `Ctrl` + `+` / `-` | 调整内容缩放 |
| `Ctrl+0` | 重置缩放到 120% |
| `Ctrl+Shift+F` | 专注模式 |
| `Ctrl+Shift+T` | 打字机模式 |
| `Ctrl+Shift+A` | 开关代码块符号自动补全 |
| `Ctrl+Shift+M` | 插入表格 |
| `Ctrl+Alt+T` | 网格编辑当前表格 |
| `Ctrl+Alt+L` | 格式化当前表格 |
| `Ctrl+Alt+R` | 当前表格下方添加行 |
| `Ctrl+Alt+C` | 当前表格右侧添加列 |
| `Ctrl+Shift+I` | 只执行图片粘贴 |

## Markdown 支持情况

已支持：

- 标题、段落、引用、列表、任务列表、代码块、分割线
- 表格、表格对齐和正文内结构编辑
- `[TOC]` 目录与标题锚点
- GitHub 风格提示块：`NOTE`、`TIP`、`IMPORTANT`、`WARNING`、`CAUTION`
- 脚注和 `==高亮==`
- 行内 `$...$`、块级 `$$...$$`、MathML，以及 `ams`、`mathtools`、`mhchem`、`physics`、`color`、`html` 等 MathJax 扩展
- `mermaid` 代码块图表
- 清洗后的原生 HTML、内联 SVG、音视频和沙箱网页嵌入
- `![](网址)` 形式的 YouTube、Vimeo、Bilibili、X/Twitter、音频、视频和 PDF 外部嵌入
- 图片粘贴、拖入、放大查看和坏图提示

HTML 渲染沿用 Obsidian 的安全边界：笔记中的 `<script>` 不会执行，`onload` / `onclick` 等事件属性和 `javascript:` URL 会被删除。需要交互网页时请使用 `<iframe src="https://..."></iframe>`；iframe 会强制使用沙箱，目标网站若通过 CSP 或 `X-Frame-Options` 禁止嵌入，MDreader 也无法绕过。

仍在追平：

- 完整 Typora 式逐字级所见即所得编辑
- 非 Markdown 标准表格列宽/行高的可选持久化
- 历史备份批量清理、筛选和更精细的冲突处理
- Word/Pandoc 导出和 PDF 高级设置
- 离线 MathJax/Mermaid 资源包
- 外部主题包和更多用户自定义选项

路线图见 [TYPORA_PARITY.md](TYPORA_PARITY.md)。

## 构建与验证

普通用户只需要运行 `MDreader.exe`，不需要构建。

开发或修改代码后，使用一键脚本生成根目录正式入口：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -SmokeTest
```

这个命令会：

- 使用 .NET Framework `csc.exe` 编译 `MDreader.exe`
- 引用同目录的 WebView2 依赖
- 检查预览 JavaScript 语法并嵌入 CSS/JS 资源
- 执行 Markdown、表格、备份、保存策略和样式菜单相关测试
- 执行代码块实时高亮、语言规则、符号补全和缩进交互契约测试

如果 `MDreader.exe` 正在运行，脚本会输出 `MDreader.updated.exe`，待旧窗口关闭后再替换正式入口。

也可以用 `MDreader.csproj` 在 Visual Studio 或兼容 MSBuild 的 IDE 中打开项目；发布根目录正式入口仍以 `build.ps1 -SmokeTest` 为准。

## 项目结构

```text
MDreader.exe                         最终可运行入口
MDreader.csproj                      Visual Studio / MSBuild 工程入口
Program.cs                           程序入口与 DPI 初始化
MainForm.cs                          主窗口、工作区、预览和编辑交互
FluentControls.cs                    圆角卡片、输入框、按钮和筛选胶囊
MarkdownTableMutation.cs             Markdown 表格行列结构变更
TableEditorForm.cs                   表格网格编辑窗口
Markdown.cs                          Markdown 到 HTML 的轻量转换器
HtmlSanitizer.cs                     HTML/SVG/MathML 白名单清洗与 iframe 沙箱
MarkdownStyle.cs                     Markdown 样式菜单与选区规则
SavedFileBackupStore.cs              已保存文件覆盖前历史备份
BackupDiffBuilder.cs                 历史备份差异预览构建器
BackupHistoryForm.cs                 历史备份浏览与恢复窗口
Resources/preview.css                右侧预览和导出共用样式
Resources/preview.js                 连续渲染与表格交互脚本
Resources/copy-code.js               代码块复制按钮脚本
MDreader.manifest                    DPI 与权限声明
Microsoft.Web.WebView2.*.dll         WebView2 WinForms 依赖
WebView2Loader.dll                   WebView2 loader
build.ps1                            一键编译和烟测脚本
tests/                               自动化测试与黄金样例
TYPORA_PARITY.md                     Typora 追平路线
```

## 许可证

当前仓库暂未声明开源许可证。下载、分发或商用前请先联系仓库所有者确认授权方式。
