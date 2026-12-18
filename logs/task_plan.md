# Task Plan: WPF 桌面备忘录（公司电脑白名单绕行 · 第四形态）

> **[挂起 2026-12-17]** Phase 1-6 早已全部交付并多轮真机验证（下文 status 字段是原始计划残留，未逐项回写，实际以本行为准）。当前采用=第八轮版本（master d3d55b7，已推 GitHub+Release；第九轮 Win+D 修复真机翻车已回退，代码留在历史 e758f08）。挂起项=已知缺点「开着应用点桌面，墙跳到应用上方」——再修必须先出「只记日志不改行为」诊断版拿真机数据（appsVisible 信号被常驻窗口骗过+疑 DWM cloak，纪律见 wpf-portable-apps skill）。恢复条件=用户要求修该缺点或报出新问题。项目现行入口=~/workspace/桌面宠物备忘录调研/INDEX.md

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
- 最新产物：/mnt/c/Users/YUZQ/AppData/Local/Temp/wpf-dev/（实跑）与 git wpf/ 已在 12-12 P14 收口对齐（commit abfa08f），源码单点风险解除
- 断点：**项目收官（12-12）：已推送 GitHub（master=9b4ab2a 后续含 docs/logs 提交），双 tag 区分主版本/极简版；挂起 P5/P6/P7 按极简版定位暂不做，重新开工入口=本文件+logs/handoff-下次.md**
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

---

## Phase 10: 完全复刻打磨（12-11 用户反馈驱动，status: paused）

> 为什么做：用户两轮反馈「还是很丑」「不如原来的那一版」，且明确「如果没办法完全复刻，那就不好弄」。目标是把 WPF 版做到与 Electron 版肉眼无差。以下问题均来自用户 2026-12-11 实测反馈 + 并排对比诊断。
> **12-11 下午项目暂停**：P1-P4 已 complete（见 progress.md 12-12 07:45 条，日期实为 12-11），P5-P7 未动，新增「用户反馈轮4」P8-P14 挂起。下次开工入口 = logs/handoff-下次.md。

### 用户指出的问题（P0）

- [ ] P1 贴壁纸模式视觉不如普通窗口（核心差距）
  - 根因：Electron 版贴壁纸 = 壁纸模糊纹理垫底（#wpBg blur 7px brightness .82 saturate 1.2 + scale 1.03）+ 主色薄罩，有氛围；WPF 版只做了 k-means 主色平涂 + 半透明，没有壁纸纹理层 → 死板。
  - 改法：贴壁纸模式加载当前壁纸（注册表 Control Panel\Desktop\WallPaper），裁到窗口区域 → 预模糊（WPF BlurEffect 或提前用 WriteableBitmap 做降采样模糊）→ brightness 0.82 遮罩 → 主色薄罩。参考 Electron style.css body.wallpaper-mode 段。
- [ ] P2 贴壁纸模式仍可拖动（bug）
  - 先查证 Electron 版贴壁纸模式是否可拖（renderer.js titlebar drag 逻辑 + wallpaper-mode 下的行为），再对齐：大概率应锁死 DragMove（贴壁纸=桌面的一部分，不该动）。
- [ ] P3 提醒演出用户没能亲眼看到
  - 客观障碍：备忘录窗口在另一个虚拟桌面 / 全屏应用盖住 Topmost 弹窗。
  - 办法（学 Electron 版）：在设置窗口/标题栏加「🔔 测试提醒」按钮（Electron 版有同名按钮），用户自己点、当场看演出，不依赖远程种提醒。按钮触发 DeliveryAnimation.Show(shell, "测试提醒", "到点啦…")。
- [ ] P4 演出动画节奏未完全复刻
  - Electron 版：纸条「折叠态 → 横向张开」（foldLines 折痕淡出）+ 爪按住 → 纸展开；WPF 版做的是「升起+弹跳」。需改成：爪按下按住 → 纸条从折叠（窄）横向展开到全宽（scaleX 动画）→ 折痕线淡出 → 文字浮现。

### 附加差距清单（并排对比诊断，P1）

- [ ] P5 待办数红徽章（Electron 版 todoBadge 挂在「✅ 待办」上，WPF 版没有）
- [ ] P6 猫爪常驻宠物窗口 + 皮肤（Electron 版 petSetSkin/petGetSkin，WPF 版未做）
- [ ] P7 贴壁纸模式文字/线条颜色自适应的逐项核对（对比 body.dark-bg / light-bg 的 CSS 变量表逐条过）

### 用户反馈轮4（12-11 下午，暂停时全部挂起，优先级见 handoff-下次.md）

- [ ] P8 调字体大小→全部待办消失需重新录入（**新 P0 数据 bug**：疑 RebuildUi/Reconcile 链路；先查 todos.json+backup 数据是否真丢再谈渲染）
- [ ] P9 贴壁纸模式隐藏最小化/关闭按钮（用户原话「贴桌面为什么要留下缩小和关闭按钮」，退出留托盘菜单口）
- [ ] P10 托盘区「只留下角标」（用户原话「底下资源栏的也不留，只留下角标」，两种解读开工前先确认：托盘图标角标 vs 贴角窗体只留待办徽章）
- [ ] P11 用户仍无法拉伸窗口（UU远程拖拽通道可疑 → 给不依赖拖拽的尺寸控制：预设尺寸按钮/滑条；抓手加大）
- [ ] P12 提醒卡「还是很丑」（毛玻璃 9.5 分版仍被否 → 要新方向：让用户给参考截图，别再链式微调）
- [ ] P13 「无法添加待办」验证（RebindInputs 修复后用户始终没能实际输入验证；用户确认能打字 → 环境=UU远程，注入测试不可靠，验收靠用户实操）
- [ ] P14 **源码双份分叉收口**：Temp/wpf-dev（实跑，多 PetStage/Skin/Icons.cs+data）与 git wpf/（旧版）12 文件全 DIFF，下次开工第一步先备份/合回仓库（Temp 目录有被清理风险）

### 验收标准

- 用户在自己屏幕上亲眼看到：贴壁纸模式与 Electron 版并排无肉眼差、点「测试提醒」当场看到演出、贴壁纸后窗口不可拖动。
- 全部通过 + 用户点头后才推送 GitHub。

### 明日执行顺序（已过期，12-11 暂停时取代）

> 12-11 下午暂停时的最新执行顺序见 **logs/handoff-下次.md**（P14 源码收口 → P8 字体丢待办 → P11 拉伸 → P9/P10 壁纸按钮 → P12 提醒卡方向 → P5-P7 扫尾）。

1. P1 贴壁纸纹理层（最大视觉差距）
2. P2 拖动锁死（小改）
3. P3 测试提醒按钮（小改，让用户能自测）
4. P4 纸条展开动画（中等）
5. P5-P7 逐项扫尾
