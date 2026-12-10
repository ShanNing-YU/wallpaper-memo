# Wallpaper Memo · WPF 纯源码版

功能与 Electron 版对齐的 **C# WPF 重写**，专为「不能装软件、白名单拦外来 exe」的公司电脑设计：

- 编译器 csc.exe 和 WPF 框架 **Windows 系统自带**（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`），零安装、零下载
- 全程只运行系统里已有的程序；编译出的 Memo.exe 是本机产物
- 数据存 `data/` 目录，与 Electron 版 JSON 格式互通

## 编译运行

```bat
build.bat
Memo.exe
```

公司电脑有 Visual Studio 也可以直接打开本目录按 F5 调试运行。

## 功能清单（与 Electron 版一致）

待办增删改 / 自然语言提醒（明天 15:00 交周报）/ 重复提醒（每天/每周/工作日，顺延到未来）/ 置顶 / 搜索 / 回收站（30 天）/ 本周小结 / 触发词规则+连带清单 / 贴壁纸模式（壁纸主色 k-means 自适应 + 动态鼠标穿透 + Alt+N 极简）/ 托盘常驻 / 开机自启 / 备份导入导出 / 猫爪送信演出（WPF 动画）

## 结构

| 文件 | 说明 |
|---|---|
| `Program.cs` | 入口：单实例互斥 + 异常落盘 |
| `Theme.cs` | 深色配色与字体常量 |
| `Shell.cs` | 主窗口：无框圆角布局 + toast + mini 切换 |
| `Data.cs` | JSON 存储（JavaScriptSerializer + 原子写 + 每日备份 + 自愈） |
| `Todos.cs` | 待办面板：渲染/添加/勾选/置顶/拖拽/搜索 |
| `Remind.cs` | 自然语言时间 + 15s 扫描 + 重复顺延 + 猫爪演出动画 |
| `Extras.cs` | 回收站 + 本周小结 |
| `Rules.cs` | 触发词匹配 + 建议条 + 规则管理 |
| `Wallpaper.cs` | 贴壁纸模式：壁纸主色取色 + click-through 轮询 + Alt+N 热键 |
| `Tray.cs` | NotifyIcon 托盘 + 开机自启 + 设置窗口 + 备份 |

## 性能（实测）

启动 1.6-2.0s（WPF 冷启动 JIT）· 稳态内存 83-86MB · 待机 CPU ≈0.5% 单核

## 已知限制

- 未买代码签名证书，首次运行可能弹 SmartScreen（更多信息→仍要运行）
- 贴壁纸模式是「就地融合」方案（窗口保持普通 Z 序、视觉融入壁纸），非 WorkerW 真嵌入——Electron 版实测真嵌入会黑窗，WPF 版沿用融合方案
- 猫爪演出是独立置顶小窗（不抢焦点），非嵌在主面板内
