# Task Plan: WPF 桌面备忘录（公司电脑白名单绕行 · 第四形态）

## Goal
用 C# WPF 重写桌面备忘录，功能与 Electron 版一致；美观（深色圆角半透明，每阶段截图过目）、
效率（启动<0.5s、操作即时）、占用（内存<80MB、待机CPU≈0）。
交付形态：源码 .cs + build.bat（csc 一条命令，Windows 自带编译器），公司电脑零安装零下载，
VS F5 调试运行或本地编译，全程不碰「外来 exe」。

## 背景（方案演进）
- v0.2.x Electron 版在公司电脑被内部安全系统白名单拦（用户确认「需要白名单」）
- 绿色包方案（/tmp/wm-srcportable/ 已组装）被否：公司电脑不能装 Node → Electron 全路线断
- 浏览器版被否：用户要贴壁纸桌面体验
- 用户拍板（2026-12-10）：WPF 重写，公司电脑有 VS/VC++ 环境，「Wpf可以用的，我做过」
- 用户验收四条：功能一致 / 美观 / 效率 / 占用

## 验收标准
1. 功能一致：待办/自然语言提醒/重复提醒/置顶/拖拽排序/搜索/回收站/本周小结/规则连带清单/贴壁纸/透明度/鼠标穿透/Alt+N/托盘/开机自启/备份
2. 美观：深色圆角半透明面板 + 猫爪送信演出（WPF 动画重做），每 Phase 截图给用户过目
3. 效率：启动 <0.5s，操作即时响应
4. 占用：内存 <80MB，待机 CPU ≈0（DispatcherTimer 15s + 事件驱动渲染）

## 已验证前提（2026-12-10 本机实测）
- csc.exe + WPF 程序集（PresentationFramework/Core/WindowsBase + System.Xaml）系统自带 ✓
- interop 启动 Windows GUI + 截图 vision 验证链路 ✓（0.2.x zip 实测走通）
- Electron 版提醒扫描逻辑（15s + remindFiredAt + repeat 顺延）已在 main.js 读清 ✓
- renderer.js 827 行全量读过，功能面清楚 ✓

## 技术决策
- 纯 C# 代码构建 UI（无 XAML 文件）→ csc 一条命令可编译，无 msbuild 依赖
- JSON 序列化：System.Web.Extensions.dll 的 JavaScriptSerializer（系统自带）
- 托盘：System.Windows.Forms.NotifyIcon（系统自带）
- 贴壁纸：P/Invoke SetParent → WorkerW（与 JS 版 wallpaper.js 同源原理）
- 数据文件：todos/notes/rules/settings.json 与 Electron 版同格式（data/，原子写+备份滚动+自愈）
- 目录：仓库 wpf/ 子目录（wpf/Memo.cs + wpf/build.bat）

## 进度索引
- 模式：fallback:WPF 重写（spec-kit 不适用）
- 最新产物：wpf/（10 .cs + build.bat + icon.ico + README）已 push master
- 断点：无（全部完成）
- 切回条件：不适用

## Phases
### Phase 1: 骨架窗口（深色圆角无边框 + 布局三区） — status: pending
<!-- 1a build.bat 编译脚本 → 1b Memo.cs 骨架（无框窗口/圆角/深色配色/标题栏+侧栏+列表区） → 1c 编译 → 1d interop 运行截图 vision 自检 -->
### Phase 2: 数据层 + 待办 CRUD — status: pending
<!-- 2a JSON 读写(JavaScriptSerializer+原子写+备份滚动+自愈) → 2b 待办列表渲染(添加/勾选/删除/置顶) → 2c 输入框+回车添加 → 2d 编译运行截图+功能自测 -->
### Phase 3: 提醒系统 — status: pending
<!-- 3a 自然语言时间解析(移植 parseNaturalTime) → 3b 15s 扫描+repeat 顺延+remindFiredAt → 3c 快捷时间面板+自定义+重复切换 → 3d 送信演出(WPF 动画猫爪+纸条) → 3e 编译截图+提醒触发实测 -->
### Phase 4: 搜索/拖拽排序/回收站/本周小结 — status: pending
<!-- 4a 搜索过滤 → 4b 拖拽排序 → 4c 回收站(30天+恢复+彻底删) → 4d 本周小结统计 → 4e 编译截图自测 -->
### Phase 5: 规则系统 — status: pending
<!-- 5a 触发词匹配+建议条 → 5b 规则管理面板(增删改+连带清单) → 5c 编译截图自测 -->
### Phase 6: 贴壁纸模式 — status: pending
<!-- 6a WorkerW 嵌入+就地融合 → 6b 透明度+鼠标穿透 → 6c Alt+N mini/full → 6d 壁纸明暗自适应配色 → 6e 编译截图自测 -->
### Phase 7: 托盘/自启/备份 — status: pending
<!-- 7a NotifyIcon 托盘(常驻+菜单) → 7b 开机自启(注册表Run) → 7c 备份导出/导入 → 7d 编译截图自测 -->
### Phase 8: 性能与打磨 — status: complete
<!-- 8a 启动时间/内存实测 → 8b 待机CPU实测 → 8c 视觉细节(字体/间距/动画手感) → 8d 全功能回归清单 → 8e 用户过目截图包 -->
### Phase 9: 交付 — status: complete
<!-- 9a 源码+build.bat 入仓 → 9b README 第四形态说明(公司电脑使用指引) → 9c commit+push → 9d 记录收尾 -->
