# 应用库 AppLibrary

简体中文 [English](README.md)

> 借助Claude code+Deepseek所做的个人项目，按源码公开。设计取舍、踩坑记录和更新日志都在 **[FEATURES.md](FEATURES.md)**。

全屏 Launchpad。将快捷方式都收录在应用库里，让Windows拥有和macOS一样清爽的桌面。C# WinForms 只做壳和扫描，界面是 `web/` 里的 HTML/CSS/JS，跑在 WebView2 里。

![桌面只留壁纸和「应用库」一个图标](docs/desktop-clean.jpg)

*桌面只留壁纸和「应用库」，所有快捷方式都在一个仓库文件夹里。*

![应用库界面：开发工具和几款游戏](docs/app-demo.png)

*开发工具和几款游戏，都从一个仓库启动。*

## 仓库模型

应用库只认一个快捷方式仓库：首次启动会问你放在哪，默认 `文档\Shortcuts`。往这个文件夹里丢 `.lnk` / `.url` 就会出现在库中；子文件夹就是界面里的文件夹。

- 桌面**默认不扫描**，可以只留壁纸和「应用库」一个图标
- 开始菜单、额外目录都是可选项，默认不开启；想加就在 `library.cfg` 里自己写
- 仓库是普通文件夹：备份、同步、在资源管理器里整理都行

## 首次运行

第一次启动会弹一个窗口问仓库位置（默认 `文档\Shortcuts`），确认后创建文件夹并写 `library.cfg`：

```ini
vault=C:\Users\<你>\Documents\Shortcuts|2
display=fullscreen
language=auto
hotkey=0
```

界面默认跟随 Windows 显示语言：中文系统显示中文，其他系统显示英文。想固定一种，在 `library.cfg` 里写 `language=zh` 或 `language=en`，重启生效。临时测试可以用 `AppLibrary.exe --lang en`。

想同时显示开始菜单或其他目录，照着 [library.cfg.example](library.cfg.example) 加可选行：

```ini
# programs=<开始菜单>|6         # 只收 .lnk，并过滤安装器/帮助/更新程序
# root=C:\Users\<你>\Desktop|1  # 再扫一个放零散快捷方式的目录
```

路径不做环境变量展开，写绝对路径。

## 手机式文件夹

- 顶部「新建文件夹」→ 输入名字，会在「快捷方式仓库」下建同名子文件夹
- 把图标**拖到文件夹中央**即归类（仓库里的文件真的移动，外部条目复制 / 新建快捷方式进仓库，原件不动）；拖的是自定义指针拖拽，不依赖 HTML5 DnD
- **拖动排序**：零散图标和文件夹混排，文件夹内也能拖；实时插入 + 其他格子位移动画让位，顺序自动保存；文件夹格子左右两边留给排序，中间才是归类区
- 文件夹内把图标拖到面包屑或顶部「拖到此处移出文件夹」投放区即可移出
- 文件夹格子是半透明毛玻璃，显示前 4 个成员的图标 + 总数
- 点文件夹进入，顶部出现「← 文件夹名 · N 项」；`Esc` 或 ← 返回
- 文件夹右键：打开 / 重命名 / 打开文件位置 / 删除（仅空文件夹）
- 文件夹里的图标右键：移出文件夹（移回仓库根目录）
- 空文件夹显示「+」，新建后还没放东西也能看到
- 搜索或切换分类时会临时展开文件夹内容，按名字搜得到里面的应用

## 右键「在应用库中创建快捷方式」

已注册到 HKCU（当前用户，不需要管理员），对**所有文件**和**文件夹**生效：

- 文件：`.lnk`/`.url` 直接复制进仓库；其他文件建快捷方式
- 文件夹：建指向该文件夹的快捷方式
- 重名自动加 ` (2)`
- 命令行入口：`AppLibrary.exe --add "<路径>"`，日志在 `add.log`

卸载：

```bat
reg delete "HKCU\Software\Classes\*\shell\AppLibraryAdd" /f
reg delete "HKCU\Software\Classes\Directory\shell\AppLibraryAdd" /f
```

## 启动与缓存

- 图标/数量有缓存：`%LOCALAPPDATA%\AppLibrary\library.cache.txt`（约 2MB）
- 第二次起启动直接读缓存渲染（含图标），约 0.4–0.6 秒；后台再扫描，签名没变就不重绘
- 首次运行或增删条目后才重新提取图标（约 1–2 秒），完成后自动写缓存
- 界面背景是启动时截取的桌面快照（`web/backdrop.jpg`，已 gitignore），CSS 模糊 + 半透明暗色层，形成毛玻璃融入桌面
- 启动时只有一个 **360×360 的透明浮窗**，里面是 144px 绘制的高清 Logo + 柔和光晕 + 呼吸动画；没有矩形底板
- Logo 直接从 `app.ico` 解析最大条目的 PNG 字节（256px）；**别用 `new Icon(ico,256,256)`**，这个 ico 的 256 是 PNG 条目，会抛异常并回退到 32px
- WebView2 在屏幕外（-2760,0）加载；**等页面首次渲染 + 所有图标提取完成**才显示启动器，Logo 用 320ms easeOut 放大并淡出，页面同时 240ms 淡入
- 显示全屏的那一瞬间启动器置顶（TopMost），并把 Logo 再抬到它上面；700ms 后释放置顶
- 主窗体在加载期间不抢前台；8 秒兜底强开
- 右上角 × 左边的按钮：**最大化 ↔ 窗口 即时切换**（不重启，页面状态保留）；最大化铺满工作区、保留任务栏；窗口模式可拖顶部移动
- 设置里的「显示方式」是启动默认（最大化不遮任务栏 / 窗口）；切换按钮也会写入 `library.cfg` 的 `display=`
- `scan.log` 里有 `boot xxxms` 时间线

## 图标来源（v3）

- `.lnk`：`IconLocation`（带索引）→ 目标 exe → 快捷方式本身
- 优先 **PrivateExtractIcons 256px**（user32），拿到高清大图；失败才退回 SHGetImageList/ExtractAssociatedIcon
- 提取后裁掉透明边（Trim），再按 94% 等比放进 96px 画布，避免图标忽大忽小
- Steam 游戏（`steam://rungameid/<id>` 的 `.url`，或 `steam.exe -applaunch <id>` 的 .lnk）：从 `SteamPath\appcache\librarycache\<id>\library_600x900.jpg` 取封面，居中裁方、22% 圆角；没有封面就用小图标
- 图标加载后隐藏底下的首字母占位，避免「图标叠字」
- 改图标逻辑后记得把缓存头 `v3` 往上 bump，强制重建一次

## 图标素材

- 控件图标改用 **Material Symbols Rounded（filled，Apache-2.0）**，实心、笔画粗、光学居中；素材来自 motion-kit 项目的 `assets/icons/material-rounded/`
- Ionicons 8.1.1（MIT）仍保留在 `assets/icons/ionicons/` 备用
- 以 SVG sprite 内联在 `web/index.html`，用 `<use>` 引用；外层 `viewBox` 必须是 `0 0 24 24`，符号自带 `0 -960 960 960`，否则会因二次映射而空白
- 注意：外链 SVG 的 CSS `mask-image` 在 file:// 下没渲染，必须内联 sprite

## 自动分组建议

顶部闪光图标 → 按关键词给出「游戏 / 设计摄影 / 网络 / 开发 / AI 工具 / 影音 / 办公学习 / 系统工具」建议；每组可取消勾选，点「应用所选」才真正建文件夹并移动快捷方式（不删文件，已分组的不会动）。

## 操作

- `Enter` 打开第一个结果，`Esc` 关闭/返回，`↑↓←→` 选择，`/` 或 `Ctrl+F` 搜索
- 搜索框右侧 `×` 清空当前输入
- 右上角图标按钮（悬停有提示）：添加文件 / 扫描目录 / 新建文件夹 / 刷新 / 关闭
- 右键图标：打开 / 打开文件位置 / 移出文件夹 / 从库中隐藏
- 「从库中隐藏」只写 `library.cfg` 的 `hidden=`，**绝不删除快捷方式文件**；有二次确认、5 秒「撤销」、设置里还能「恢复所有已隐藏的项目」

## 往库里加东西

1. **推荐**：把 `.lnk` / `.url` 直接丢进仓库目录（默认 `文档\Shortcuts`，可建子文件夹，深度 2）
2. 免安装软件：给主 exe 在仓库里建个快捷方式即可，软件本身放哪都行
3. 任意文件/文件夹右键 →「在应用库中创建快捷方式」
4. 顶部「添加文件」/「扫描目录」

## 构建

```bat
fetch-vendor.bat
build.bat
```

- `fetch-vendor.bat` 从 NuGet 下载 `Microsoft.Web.WebView2` 1.0.2210.55，把三个 DLL 放进 `vendor/`（该目录不进 git）
- `csc`（.NET Framework 4.x），`/platform:x64`，C# 5 语法；不需要 Visual Studio
- 构建时把 `vendor/` 里的 DLL 复制到根目录，运行时必须和 exe 同目录
- 依赖系统已装的 WebView2 Runtime（Win11/Edge 自带）
- `AppLibrary.exe --scan` 只扫描，输出 `scan_dump.txt`，调试用
- `AppLibrary.exe --test` 用 1200×760 小窗运行，不占满屏幕，测试用
- `AppLibrary.exe --icon "<快捷方式>" out.png` 单独导出一个图标的 256px PNG，排查图标用

## 已知

- 界面用 `file://` 直接加载 `web/index.html`。别改回 `https://applib.local` 虚拟主机：WebView2 在本机解析这个假域名要 ~2 秒，`file://` 只要 ~90ms。启动到可交互约 0.4 秒（`scan.log` 里有 `boot xxxms` 时间线）
- 图标：SHGetImageList JUMBO → 缩到 96px PNG，首次约 1–2 秒，之后走缓存秒出
- 扫描：约 190 条约 500ms
- 窗体 DPI-aware；截屏脚本必须先 `SetProcessDPIAware()`，否则只截到 2048×1152
- WebView2 用户数据在 `%LOCALAPPDATA%\AppLibrary\WebView2`
