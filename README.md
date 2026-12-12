# Wallpaper Memo · 贴在壁纸上的备忘录

> A local-first desktop memo that lives on your wallpaper — sticky notes, todos and natural-language reminders. A cute cat paw delivers your reminders as paper notes.

一个贴在壁纸上的本地备忘录：便签、待办、自然语言提醒都在桌面上；提醒到点时，一只小猫爪会把写着待办的纸条从屏幕上「递」给你。

纯本地运行，数据只存在你电脑的 `data/` 目录，没有任何网络上报。

## 版本说明：两条线

| 版本线 | tag | 技术栈 | 定位 |
|---|---|---|---|
| **简约版（当前主线，v1.0 起）** | `v1.0.0-wpf-lite` | C# WPF（系统自带编译器） | **零安装、零依赖、不跑外来 exe**，内存约 1/3，启动更快；面向禁止安装软件的公司电脑，也是作者日常使用的版本 |
| 完整版（历史线） | `v0.2.2-electron` | Electron / Node.js | 功能相同但更重（~250MB 内存），需要 npm 构建；安装包见旧 [Releases](../../releases) |

两条线的数据格式互通（`data/` 目录同一套 JSON schema），可互换使用。

## 特性

- **贴壁纸模式**：面板视觉与壁纸无缝融合，像长在桌面上；Alt+N 一键在「完整功能 / 极简待办」之间切换
- **自然语言设提醒**：输入框直接写「明天 15:00 交周报」「5 分钟后喝水」，自动识别时间
- **猫爪送信演出**：提醒弹出时小猫爪按着折叠纸条升起、晃两下、纸条展开露出待办；点击纸条即收起（不抢你当前窗口的焦点）
- **重复规则**：关键词触发提醒（如「喝水」每 60 分钟），支持启用/停用
- **回收站**：删除的待办进回收站，30 天内可恢复，到期自动清除
- **本周小结**：一键看这周新增/完成/未完成的统计
- **数据安全**：启动时自动备份（滚动保留 3 天）；数据文件损坏自动从备份恢复；原子写入防止写坏
- **托盘常驻**：关闭窗口缩到托盘，后台提醒不中断
- **观感自适应**：自动检测壁纸区域明暗，演出与面板自动切换深/浅配色；尊重系统「减少动画」设置

## 下载安装（Electron 完整版，历史线）

到 [Releases](../../releases) 页下载旧版安装包（`v0.2.x` 系列，自动构建）：

- **`Wallpaper.Memo.Setup.x.y.z.exe`（安装版）**：双击后按向导「下一步」安装，可选择安装位置，装完自动启动。
- **`Wallpaper.Memo-x.y.z-win.zip`（免安装版）**：右键「全部解压缩」到任意文件夹，进入文件夹双击 `Wallpaper Memo.exe` 即可。数据存在解压目录的 `data/` 里，整个文件夹拷到别的电脑也能直接用。**不要只把 exe 拖出来单独放**，必须保留文件夹完整结构。

> 首次运行若弹出「Windows 已保护你的电脑」（应用未购买代码签名证书），点「更多信息」→「仍要运行」。
> 0.2.0 的便携单文件版已废弃（静默解压慢、数据曾写临时目录），换用上面两种。

## 简约版（当前主线）：零安装、零依赖、不跑外来 exe

`wpf/` 目录是 **C# WPF 简约版**：编译器和 WPF 框架都是 Windows 系统自带的，**不需要装 Node、不需要 npm、不需要下载任何东西**，全程只运行系统里已有的程序——适合禁止安装软件、白名单拦截外来 exe 的公司电脑。

```bat
cd wpf
build.bat        :: 用系统自带 csc.exe 编译出 Memo.exe，双击运行
```

- 公司有 Visual Studio 的话，也可以直接打开 `wpf/` 按 F5 调试运行
- 数据同样存 `data/` 目录，与 Electron 版格式互通
- 功能与 Electron 版一致（待办/自然语言提醒/重复/置顶/搜索/回收站/规则/贴壁纸/托盘/自启/备份），猫爪送信演出用 WPF 动画重做
- 内存占用约 1/3（~85MB vs 250MB+），启动更快

## 从源码运行（Electron 完整版，历史线）

需要 Node.js 18+（Windows / macOS / Linux 均可，Windows 体验最完整）。

```bash
git checkout v0.2.2-electron   # 历史版本代码在 tag 上
npm install
npm start
```

Windows 用户也可以直接双击 `run.vbs`（需先 `npm install`）。

## 开发（简约版）

```bat
cd wpf
build.bat        :: 改完 .cs 后重新编译，双击 Memo.exe 运行
```

WPF 版的回归方式：`Memo.exe --uirender --rebuild`（离屏渲染出 PNG 供检查）。
简约版按「桌面常驻小工具」定位维护：只做待办 + 自然语言提醒 + 贴壁纸 + 托盘，不加新模块。

## 数据与隐私

- 所有数据（待办/规则/便签/设置）存于本地 `data/` 目录，纯 JSON
- 备份在 `data/backup/<日期>/`，滚动保留 3 天
- 应用不做任何网络请求，不含统计/遥测

## 结构

| 路径 | 说明 |
|---|---|
| `wpf/` | **简约版（当前主线）**：`Shell.cs` 等 C# 源码 + `build.bat`（系统 csc 编译，零依赖） |
| `main.js` | 完整版主进程：窗口/托盘/提醒扫描/IPC/备份自愈（历史线） |
| `renderer.js` | 完整版待办界面（历史线） |
| `pet.js / pet.html / pet.css` | 完整版提醒演出窗口：猫爪送纸条（历史线） |
| `wallpaper.js` | 完整版壁纸读取与区域明暗分析（koffi FFI，历史线） |
| `selector.js` | 完整版提醒区域框选（历史线） |
| `lib/matcher.js` | 自然语言时间解析（历史线；简约版实现在 `wpf/Remind.cs`） |

## 致谢

- 猫爪图形来自 [Twemoji](https://github.com/twitter/twemoji) 的 🐾，版权所有 © X (Twitter)，以 [CC-BY 4.0](https://creativecommons.org/licenses/by/4.0/) 授权使用（本项目内做了单色化处理）

## 许可证

[MIT](LICENSE)

## 归档登记

| 日期 | 目录/文件 | 原因 | 原引用者 |
|---|---|---|---|
| 2026-12-12 | assets/hand_icon.png、assets/paper_icon.png | 猫爪改矢量绘制（Icons.cs）后零引用的孤儿位图 | 无（grep C#/JS 双零） |
| 2026-12-12 | ui_test.js、data/ui_test_result.json | Electron 退役版的 CDP UI 测试脚本及产物，测试对象已不存在 | 无（仅自引用） |
| 2026-12-12 | data/main.log、data/pet.log、data/renderer.log | Electron 退役日志（12-10 后不再写入，WPF 版零引用） | main.js（Electron 版） |
