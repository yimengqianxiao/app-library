# 应用库 · 功能与设计笔记

> 维护约定：**每次改动功能、交互或踩到新坑，都要回来更新这份文件**。  
> 它是给未来开源时看的“为什么这样做”，不只是功能清单。

最后更新：2026-12-15

---

## 1. 它是什么

一个 Windows 全屏 Launchpad：C# WinForms 只做壳，界面是本地 HTML/CSS/JS，跑在 WebView2 里。  
目标是让桌面回归“放文件的地方”，所有入口集中在一个快捷方式仓库，打开应用库就像手机主屏。

入口：桌面上的「应用库」快捷方式  
程序：仓库根目录的 `AppLibrary.exe`

---

## 2. 仓库模型

应用库只认一个快捷方式仓库：首次启动问用户放在哪，默认 `文档\Shortcuts`。桌面、开始菜单、项目目录都默认不扫描。

开始菜单和额外目录是 `library.cfg` 里的可选项，默认不写。

---

## 3. 数据来源（library.cfg）

```ini
vault=C:\Users\<你>\Documents\Shortcuts|2   # 快捷方式仓库；首次运行由引导窗口写入
display=fullscreen                           # fullscreen | window
language=auto                                # auto | zh | en
hotkey=0                                     # .lnk 热键字（低字节 VK，高字节修饰键）

# 可选：
# programs=<开始菜单>|6
# root=C:\Users\<你>\Desktop|1
```

扫描根格式 `path|maxDepth`；路径不做环境变量展开。

> 旧配置里的 `projects=` / `.applibrary` 项目扫描仍能读，但不再默认开启、不再出现在分类栏，也不再写进公开文档。

---

## 4. 手机式文件夹

- 文件夹 = 仓库目录的真实子目录，天然和资源管理器同步
- 顶部「新建文件夹」→ 在仓库下建目录
- 把图标拖到文件夹格子中央即归类（自定义 pointer 拖拽；仓库里的文件是真移动，开始菜单 / 其他扫描目录 / 手动添加等外部条目会复制 `.lnk`/`.url` 或新建快捷方式进仓库，原件不动）；文件夹格子的左右各 25% 边缘留给排序，只有中间 50% 是归类区
- 所有来源的条目都能拖（之前只有 `source === "vault"` 绑定了 pointerdown，`MoveEntry` 也拒绝仓库外路径）
- 拖动排序（手机主屏式）：根目录的零散图标和文件夹格子混排，文件夹内拖图标，拖动时实时插入到目标格子的左/右半区，其他格子用 FLIP 位移动画让位；松手把当前顺序按上下文（根目录 / 各文件夹）写入 `%LOCALAPPDATA%\AppLibrary\layout.txt`，不改文件系统
  - 顺序 token：文件夹 `F:<名字>`，条目 `P:<完整路径>`；根目录序列表里 F/P token 混排；新条目 / 改名后的条目找不到旧 token 时按默认顺序排在后面
  - 搜索或切到非「全部」分类时暂不启用排序（此时列表是临时展开的扁平视图）
  - 拖文件夹格子只会排序，不会把文件夹拖进文件夹；拖条目到文件夹格子两侧边缘时文件夹照常让位排序，拖到中央才归类；文件夹内拖到面包屑 / 顶部投放区仍是移出
  - 拖拽期间的「移出文件夹」投放区在面包屑行高度，不盖住网格第一行图标
- 文件夹内也能拖出：拖到面包屑，或拖到拖动时出现在顶部的「拖到此处移出文件夹」投放区 → 移回仓库根目录
- 文件夹格子是半透明毛玻璃，显示前 4 个成员图标 + 数量
- 点进去有面包屑，Esc / ← 返回
- 文件夹右键：打开 / 重命名 / 打开位置 / 删除（仅空文件夹）
- 文件夹内条目右键：移出文件夹
- 搜索/切分类时临时展开文件夹内容，搜得到里面应用

---

## 5. 图标系统

### 5.1 提取顺序

- `.lnk`：`IconLocation`（带索引）→ 目标 exe → 快捷方式自身
- 优先 **PrivateExtractIcons 256px**（user32），失败才退 shell 图像列表 / `ExtractAssociatedIcon`
- 提取后 Trim 透明边，再按 94% 等比放进 96px 画布
- 图标加载后给父容器加 `has-icon`，隐藏首字母占位，避免“图标叠字”

### 5.2 Steam

- 识别 `.url` 的 `steam://rungameid/<id>` 和 `steam.exe -applaunch <id>`
- 从 `SteamPath\appcache\librarycache\<id>\library_600x900.jpg` 取封面
- 居中裁方、22% 圆角；没有封面才用小图标

### 5.3 启动 Logo

- `app.ico` 的 256 条目是 PNG 压缩的，`new Icon(ico,256,256)` 会抛异常并静默回退到 32px
- `LogoForm.LoadIcon256` 自己解析 ICONDIR，取最大条目的 PNG 字节，`Image.FromStream` 再 clone
- 显示 144px，高清

---

## 6. 启动流程

0. 首次运行（没有 `library.cfg`）：`FirstRunForm` 问仓库位置，默认 `文档\Shortcuts`；创建目录并写最小配置（只有 vault）
1. 单实例锁（Mutex `AppLibrary.SingleInstance`），热键重复启动不会开第二个
2. `LogoForm`：360×360 **逐像素透明分层窗**（`UpdateLayeredWindow`），只有 Logo + 柔光晕，没有矩形底板；加载时呼吸（scale 1±0.03）、光晕脉冲
3. `LauncherForm` 全屏但先放在屏幕外（x=-W-200）加载 WebView2
4. 等 **页面首次渲染 + 所有图标提取完成** 两个条件都满足才显示（避免全屏后再黑一段时间/字母占位）
5. 显示瞬间：`ForceForeground()`（AttachThreadInput + SetForegroundWindow + Activate）拿到焦点；Logo 自己是 topmost，`logo.BringAbove()` 保证动画在页面之上
6. Logo 320ms easeOut 放大到 1.55 倍并淡出，页面同时 240ms 淡入
7. 900ms 后释放置顶

兜底：8 秒没等到也强开。切换虚拟桌面/点到别的窗口时自动关闭：`IVirtualDesktopManager.IsWindowOnCurrentVirtualDesktop` 每 500ms 轮询 + 失焦 220ms 后检查，仍无焦点才关闭（文件/文件夹对话框期间抑制），不会跟着跑到别的桌面。  
`--test`：1200×760 小窗，不占满屏幕，测试用。

---

## 7. 显示方式

- **× 左边有一个窗口切换按钮**：最大化 ↔ 窗口，**立即生效，不用重启**（只改 Bounds，不重建 WebView2，页面状态保留）
- 「最大化」= 铺满**工作区**，底部任务栏保持可见
- 窗口是**普通窗口，不永久置顶**
- 切换虚拟桌面再回来时：VDM 每 500ms 检测到“回到本桌面”，用 `AttachThreadInput + SetForegroundWindow` 让应用库重新获得焦点、自然回到前台
- 默认**不自动关闭**（失焦/切桌面都不关）
- 窗口模式：1280×800 居中、无系统标题栏、任务栏有图标；按住顶部空白/标题区域可以拖动窗口（host 发 WM_NCLBUTTONDOWN/HTCAPTION）
- 按钮图标随之切换：窗口时显示「放大」，全屏时显示「缩小」
- 设置里的「显示方式」单选 = **启动默认**；切换按钮会同时把当前模式写进 `display=`，下次启动沿用
- 设置里的「立即重启」仍保留，用于强制重载

---

## 8. 启动快捷键

- 设置 →「启动快捷键」→「录制」→ 按组合键
- 必须含 Ctrl / Alt / Shift；Esc 取消；录制时按 Delete/Backspace（无修饰键）清除
- 写到桌面「应用库」快捷方式的快捷键属性（ShellLinkObject.Hotkey），Explorer 全局生效
- 存 `hotkey=<word>`（低字节 VK，高字节修饰键：1 Shift / 2 Ctrl / 4 Alt）
- 冲突防护：
  1. 先把自己快捷方式的热键清零（否则会和自己冲突）
  2. `RegisterHotKey` 试注册；失败 = 被别的软件或别的快捷方式占用
  3. 失败就恢复旧热键并提示；Ctrl+Alt+Del 直接拒绝
- 限制：热键依赖桌面/开始菜单里的 `.lnk`；如果删掉桌面快捷方式，下次启动会自动重建并恢复热键

---

## 9. 隐藏 / 恢复（防呆）

- 右键「从库中隐藏」：**只写 `library.cfg` 的 `hidden=`，绝不删除快捷方式文件**
- 二次确认框明确写“不会删除快捷方式文件”并显示路径
- 隐藏后 5 秒 Toast 带「撤销」
- 设置 → 库 →「已隐藏的项目›」二级页：逐项「恢复」或「恢复全部」
- 隐藏/恢复都会静默重扫，文件夹计数同步
- 全程没有删除快捷方式的入口；「移出文件夹」只是移动，「删除文件夹」只删空目录

---

## 10. 打开文件位置

- `.lnk` 会解析 `TargetPath`：
  - 目标是文件 → 在资源管理器里选中目标
  - 目标是文件夹 → 打开目标文件夹
  - 解析失败 → 退回选中 `.lnk`
- Steam 游戏（`.url` 或 `-applaunch`）：解析 appmanifest，直接打开游戏安装目录
- 普通 `.url` 没有本地位置，退回选中 `.url` 文件

---

## 11. 添加与右键入仓

- 顶层「添加文件」/「扫描目录」/「新建文件夹」
- 资源管理器右键「在应用库中创建快捷方式」（HKCU，所有文件+文件夹）
- 命令行等价：`AppLibrary.exe --add "<路径>"`
- `.lnk`/`.url` 复制进仓库；其他文件/文件夹建快捷方式；重名加 ` (2)`
- 卸载：

```bat
reg delete "HKCU\Software\Classes\*\shell\AppLibraryAdd" /f
reg delete "HKCU\Software\Classes\Directory\shell\AppLibraryAdd" /f
```

---

## 11.5 自动分组建议

- 顶部「自动分组建议」按钮（闪光图标）
- 扫描仓库**根目录**里还没分组的快捷方式，按关键词规则建议：游戏 / 设计摄影 / 网络 / 开发 / AI 工具 / 影音 / 办公学习 / 系统工具
- 弹窗列出每组数量和应用名，**每组可取消勾选**；只有 ≥2 项的组才会建议
- 点「应用所选」后 host 批量建文件夹 + 移动文件 + 一次静默重扫；不删除任何文件
- 已经分组的条目、旧配置里的项目条目、开始菜单条目不会被动
- 规则是集中式关键词表，后续可以继续补充；实际分组仍以文件系统为准，可手动再调整

## 12. 搜索与交互

- 搜索名称 + 路径，实时过滤，命中高亮
- 搜索框右侧 `×` 清空
- 分类：全部 / 应用 / 网页 / 脚本 / 项目（「项目」只在库里存在项目条目时显示）
- `Enter` 打开第一个；`↑↓←→` 选择；`/` 或 `Ctrl+F` 搜索；`Esc` 返回/清空/关闭
- 右键菜单带图标；文件夹和条目菜单不同
- 顶部按钮全部是图标按钮，悬停有提示

---

## 13. 缓存

- `%LOCALAPPDATA%\AppLibrary\library.cache.txt`（约 2-3MB）
- 行格式：`v1/v3` + 签名 + 文件夹 + 条目（路径/名字 base64，图标 raw base64）
- 启动先读缓存整包渲染，后台静默重扫；签名不变就不重绘
- 图标只补缺失的；全部完成后重写缓存
- 改图标或分类逻辑要 bump 缓存头（当前 v5），强制重建一次
- 手动排序单独存 `%LOCALAPPDATA%\AppLibrary\layout.txt`（`v1`，每行是制表符分隔的 `B64(上下文)` 和若干 `B64(token)`，上下文空串 = 根目录），和扫描缓存分开；删除它即恢复默认顺序
- `.lnk` 的 kind 已按目标解析：目标是 `.bat/.cmd/.ps1` → 脚本，`.html/.htm/.url` → 网页

---

## 14. 界面与视觉

- 深色 Launchpad，背景有缓慢的极光光斑
- **半透明桌面背景**：启动时截取一次工作区到 `web/backdrop.jpg`，页面用 CSS `blur(30px) + 半透明暗色层` 铺在底层，形成毛玻璃融入桌面的效果；这是静态快照（WebView2 + WinForms 做实时透明不可靠），每次启动覆盖
- 截图只留在本地、已被 `.gitignore` 排除（开源时不会带上用户桌面）
- 拟物按钮：上亮下暗渐变、顶部高光、内阴影、外投影、按压缩进
- 分类是凹陷轨道 + 蓝色渐变选中块
- 控件图标用 **Material Symbols Rounded（filled）**，内联 SVG sprite
  - 外层 `<svg>` viewBox 必须是 `0 0 24 24`；符号自身是 `0 -960 960 960`，两层相同会空白
- 动效遵守 `prefers-reduced-motion`；单元素 400–700ms，只动 transform/opacity

---

## 15. 调试工具

```bat
AppLibrary.exe --scan                  :: 只扫描，输出 scan_dump.txt
AppLibrary.exe --test                  :: 1200×760 小窗，不占满屏幕
AppLibrary.exe --icon "<快捷方式>" out.png  :: 导出 256px 图标
```

日志：`scan.log`（启动时间线/扫描耗时）、`add.log`（右键入仓）

---

## 16. 工程坑（踩过的）

- WebView2 虚拟主机 `https://applib.local` 在本机要 ~2 秒解析；改 `file://` 后 ~90ms
- 外链 SVG 的 CSS `mask-image` 在 file:// 下不渲染，必须内联 sprite
- `new Icon(app.ico, 256, 256)` 对该 ico 抛 Range，回退 32px 导致 Logo 糊
- 重复 `.act` CSS 规则会覆盖新样式（padding 挤偏图标、渐变失效）——样式不对先查重复 selector
- `ShowInTaskbar=false` 时 `Process.MainWindowHandle == 0`，自动化要用 EnumWindows 按 PID 找 hwnd
- PowerShell 的 `SetCursorPos/mouse_event` 前要 `SetProcessDPIAware()`，否则坐标被 DPI 虚拟化
- Windows Forms 的 `Timer` 与 `System.Threading.Timer` 同名，需写全名
- 图标提取对 `.lnk` 要解析目标；否则拿到的是快捷方式通用图标
- 控制面板 / 此电脑 / 运行这类 shell 命名空间 `.lnk` 的 `TargetPath` 为空；去重时若回退成 `.lnk` 自身路径，仓库里的副本和开始菜单原件不会合并 → `KeyFor` 对空目标 `.lnk` 取内容 SHA-256
- 拖拽排序用自定义 pointer 拖拽 + DOM 重排 + FLIP（`Element.animate` 位移），不用 HTML5 DnD；每次重排前要先取消旧的位移动画再量 `getBoundingClientRect`，否则量到的是动画中间位置。`elementFromPoint` 命中的 `.tile` 若就是被拖的格子要当成空白，否则会自己和自己比

---

## 17. 已知限制

- 启动快捷键依赖桌面 `.lnk`（或开始菜单），不是常驻全局热键
- 普通网页快捷方式没有“目标位置”，只能选中 `.url`
- 窗口模式目前固定 1280×800，暂不可调
- 图标缺失时显示首字母占位（底色按名字哈希）
- 大量图标首次提取约 3–5 秒，期间只显示 Logo（有意为之）

---

## 18. 更新日志

- 2026-12-12 初版：WebView2 + motion-kit 界面；仓库/项目/开始菜单三来源
- 2026-12-12 手机式文件夹、拖拽归类、面包屑、重命名/移出
- 2026-12-12 图标缓存、透明 Logo 启动、图标就绪后再全屏、置顶修复
- 2026-12-12 设置：全屏/窗口、启动快捷键（冲突检测）、隐藏项目二级页
- 2026-12-12 打开文件位置解析快捷方式目标；Steam 游戏目录
- 2026-12-12 单实例锁、右键入仓、隐藏防呆（确认/撤销/恢复）
- 2026-12-12 半透明毛玻璃桌面背景（启动截图 backdrop.jpg）
- 2026-12-12 自动分组建议（关键词规则 + 勾选应用）
- 2026-12-12 切换虚拟桌面自动收起；设置单选项对齐；隐藏项目二级页；启动快捷键
- 2026-12-12 全屏/窗口即时切换按钮（× 左边）+ 窗口拖动
- 2026-12-12 切桌面/失焦自动关闭（VDM 轮询 + Deactivate），修复虚拟桌面残留
- 2026-12-12 移除失焦/切桌面自动关闭（用户要求）
- 2026-12-12 启动器始终置顶，切桌面再回来仍保持最上层
- 2026-12-12 改为不永久置顶：切回桌面时重新获得焦点
- 2026-12-12 「全屏」改为「最大化工作区（不遮任务栏）」普通窗口，去掉 TOOLWINDOW/TopMost，解决虚拟桌面跟随
- 2026-12-12 开源准备（A 档）：去掉仓库路径和个人用户名硬编码，默认仓库改为 `文档\Shortcuts`；设置页显示当前仓库路径；WebView2 DLL 改由 `fetch-vendor.bat` 从 NuGet 拉取；新增英文 README、LICENSE、THIRD-PARTY、library.cfg.example
- 2026-12-12 首次运行引导：`FirstRunForm` 问仓库位置，默认 `文档\Shortcuts`，确认后建目录并写最小配置
- 2026-12-12 公开版收敛：默认只扫描仓库，不再默认扫开始菜单/用户目录项目；空库显示「把 .lnk / .url 拖进仓库」的引导；`projects=` 保留为旧配置兼容
- 2026-12-12 分类修复：`.lnk` 按目标归类（.bat/.cmd/.ps1 → 脚本，.html/.url → 网页），「脚本」从 1 条恢复到 10 条；「项目」分类改为有项目条目时才显示；缓存头 bump 到 v4
- 2026-12-12 中英文界面（A 档）：跟随系统 UI 语言，`language=auto|zh|en` 覆盖，`--lang` 单次强制；首次引导、窗口标题、设置、菜单、空状态和常见提示英文化
- 2026-12-15 拖拽修复：所有来源条目都能拖进文件夹（外部条目复制 / 新建快捷方式入仓，原件不删）；文件夹内可拖到面包屑或顶部投放区移出到根目录；缓存头 bump 到 v5
- 2026-12-15 手机式拖拽排序：文件夹格子和文件夹内图标都能拖着换位置，实时插入 + 位移动画，顺序按根目录 / 各文件夹分别持久化到 `layout.txt`；根目录零散图标与文件夹可混排互换（文件夹中央 50% 仍是归类区，两侧边缘让位排序）；搜索 / 分类过滤时不排序
- 2026-12-15 英文界面校对：运行时菜单、设置、隐藏项目、分组建议、拖拽投放区等全部走英文文案；启动快捷键桌面快捷方式按语言命名；英文 README 改用英文界面截图（`docs/app-demo-en.png`）

---

## 19. 素材与许可

- Ionicons 8.1.1（MIT）
- Material Symbols svg-400 0.50.0（Apache-2.0）
- anime.js 5.0.1、Motion 15.0.2（MIT）
- WebView2 SDK：`fetch-vendor.bat` 从 NuGet 拉 `Microsoft.Web.WebView2` 1.0.2210.55，不再从 SimHub/ImageGlass 抠 DLL

完整清单见 [THIRD-PARTY.md](THIRD-PARTY.md)。开源时请保留这些许可与来源说明。

---

## 20. 中英文界面（A 档）

- **语言判断**：`Config.SystemLanguage()` 看 `CultureInfo.CurrentUICulture`，`zh` → 中文，其他 → 英文；`library.cfg` 的 `language=auto|zh|en` 可覆盖，重启生效；`--lang en|zh` 只对本次运行生效
- **宿主文案**：`AppLibrary.cs` 里的 `L.T(zh, en)`；首次引导、窗口标题、toast、MessageBox、文件对话框都走它
- **前端文案**：静态文案在 `web/i18n.js`（`window.APP_I18N.en`）；`app.js` 的 `tr()/trf()` 翻译动态文案；`translateStatic()` 在 `settings` 消息到达时翻译静态 DOM，排除 `#grid` / `#hiddenList`
- **内部 key 仍是中文**：`state.category`、`CATS`、`kindLabel` 不做重构，只翻译显示，避免影响筛选和缓存签名
- **启动快捷键桌面快捷方式**：随界面语言命名（中文 `应用库.lnk` / 英文 `AppLibrary.lnk`）；旧版已有的 `应用库.lnk` 仍会复用，避免重复创建
- **已知**：桌面热键快捷方式仍叫 `应用库.lnk`，没有随语言改名，避免打断已有热键；首次引导的文件夹选择器使用系统语言
