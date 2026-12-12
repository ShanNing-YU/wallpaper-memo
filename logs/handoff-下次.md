# 交接文档：WPF 桌面备忘录（下次开工入口）

> 2026-12-11 15:20 用户拍板暂停，只做记录。本文件 = 下次开工第一份要读的东西。
> 六问速答：
> - **这是什么**：公司电脑白名单环境下的桌面备忘录第四形态（C# WPF 单文件编译，源码+build.bat 零安装），复刻 Electron 版功能+视觉。Electron 版在仓库根目录（main.js/renderer.js/pet.css），WPF 版在「实跑目录」（见下）。
> - **现在在哪**：Phase 1-9 完成、Phase 10 P1-P4 完成；用户反馈轮4（P8-P14）全部挂起，项目暂停。
> - **下一步去哪**：按下文「开工顺序」做。
> - **目标**：用户原话「完全复刻，做不到就不好弄」→ 与 Electron 版肉眼无差 + 用户在自己屏幕（UU远程）上逐项点头。
> - **学到什么**：见「铁律/教训」段。
> - **做到什么**：progress.md 46→50 条全量打卡（12-10 任务建立 → 12-11 暂停）。

## 一、环境事实（不读这段会重踩 1.5h 的坑）

1. **实跑工作目录 = `/mnt/c/Users/YUZQ/AppData/Local/Temp/wpf-dev/`**（Windows Temp！有被磁盘清理/重启清掉的风险）。
   当前在跑 Memo.exe、数据在 `Temp/wpf-dev/data/`（todos.json/settings.json/reminders...+backup/）。
   用户实际用的就是这份，git 仓库的 `wpf/` 子目录是旧版。
2. **双份源码已分叉（12-11 15:00 核对）**：git wpf/ 缺 `PetStage.cs / Skin.cs / Icons.cs`（dev 独有）+ `data/ / Memo.exe`；**共有 12 个文件全部 DIFF**（dev 侧 mtime 12-11 08:43~14:22，git 侧是 12-11 中午前旧版）。
   → **开工第 0 步：先把 dev 目录完整备份到仓库（wpf/ 覆盖 + 新增 4 文件），commit。之后再改，杜绝单点丢在 Temp 里。**
3. **用户全程用 UU远程 操作本机，且明说「不能关」**。由此推论（已实证）：
   - 键盘/鼠标**注入测试不可靠**：keybd_event、PostMessage WM_CHAR、记事本打字测试全都到不了用户交互会话（12-11 下午白查 1.5h 的根因；当时误判「系统键盘坏了」，用户 15:15 澄清「我能打字！」）。
   - **验收只认两条路**：①用户 UU远程 实操作 + 他口头/截图反馈；②离屏渲染（`--petrender`/`--uirender`）+ vision 打分。UIA SetValue 读回空≠已输入（12-11 实测坑）。
   - 拖拽在 UU远程 下可能不生效 → 涉及「拉伸窗口」类交互要给**非拖拽替代途径**（P11）。
4. **构建链**：dev 目录 `cmd /c build.bat`（csc 全系统自带引用，约 5s，BUILD OK）；旧进程 `taskkill /IM Memo.exe /F` 后再编；跑 `cmd /c start "" Memo.exe`（cwd=dev 目录，从 WSL 经 Popen start_new_session 起，别在 terminal 前台起 GUI——会被 180s 超时连杀）。
5. 数据文件与 Electron 版同 JSON 格式（原子写+每日 backup 滚动），备份在 `data/backup/<日期>/`。

## 二、挂起项清单（用户反馈轮4，12-11 下午原话）

| # | 用户原话 | 定性 | 根因线索 | 优先级 |
|---|---|---|---|---|
| P8 | 「只要调整字体大小，就会消失全部待办，需要重新录入才有」 | **新 P0 数据 bug** | 字体滑条→ApplyUiScale(防抖350ms)→RebuildUi 整树重建；疑点：RebuildUi 后 TodoListPane 未重渲染（显示层消失）或 Reconcile/Store 重载误清数据。查法：复现一次后看 todos.json mtime/内容 + backup/；再读 Todos.cs Render/Reconcile/RebindInputs 调用链 | ★最高 |
| P11 | 「我没办法拉伸窗口」 | 交互 bug | 12-11 中午已实测 432×642 拖拽+持久化恢复 ✓，但用户在 UU远程 下仍拉不动。线索：①UU远程 拖拽通道不稳；②抓手 16×16 太小；③winRect 启动恢复把用户拖的位置顶回去了。**正解=加不依赖拖拽的尺寸控制**（设置窗：宽度/高度滑条或 S/M/L 预设按钮），抓手加大到 24×24 | 高 |
| P9 | 「贴桌面为什么要留下缩小和关闭按钮」 | 需求 | wallpaper 模式标题栏隐藏最小化/关闭（保留功能岛+🪟切回普通），退出改走托盘菜单 | 中 |
| P10 | 「底下资源栏的也不留，只留下角标」 | 需求（语义待确认） | 两种解读：a) 托盘图标只显示待办数角标、不要最小化/关闭窗口项；b) 贴屏幕下角的窗体只留待办金色徽章。开工先问用户一句定 | 中 |
| P12 | 「提醒还是很丑」 | 审美否决 | 毛玻璃通知卡（自评 9.5 分版）仍被否 → **教训：链式微调已被用户否过两次（10:40 回滚事件），这次必须换新方向：先让用户截一张「他觉得好看的提醒/通知」（微信通知/系统通知/某 App）当标杆，照着复刻，不再自嗨调参** | 高 |
| P13 | 「无法添加待办」 | 待验证 | 12-11 13:52 已修 TodoPane.RebindInputs()（RebuildUi 后 KeyDown 绑定丢失真 bug）但用户从未实际输入验证（注入通道不可靠）；P8 修完一并验证：用户自己打一条带自然语言的待办看是否落盘 | 随 P8 |
| P5-P7 | （Phase 10 原有：红徽章/宠物窗口+皮肤/壁纸颜色逐项核对） | 扫尾 | 见 task_plan.md Phase 10 | 低 |

**开工顺序**：P14(源码收口,§一.2) → P8+P13(数据 bug,一次修一次验) → P11(尺寸控制) → P9+P10(按钮,顺手) → P12(先要标杆截图再动手) → P5-P7 扫尾 → 全部用户点头后推 GitHub（本地 3 个 commit 未推送，见下）。

## 三、未推送的本地 commit（3 个）

- 内容：12-11 白天 07:45~14:15 全部修复（P1-P4/Skin 融合/宠物舞台/提醒卡毛玻璃/RebindInputs/winRect 持久化/弹窗单例等）。
- 位置：`~/workspace/wallpaper-memo` 仓库本地（wpf/ 旧版目录 + 日志）。dev 目录的 4 个新文件（PetStage/Skin/Icons）还没进过 git。
- 处理：P14 收口时一起入库，**不要中途推**（用户铁律：全部验收点头后才 push）。

## 四、铁律/教训（这次踩出来的）

1. 环境里用户在用 UU远程 → 一切键盘注入/拖拽自动化测试作废，先问「用户现在怎么操作这台机器」再设计验证方案。
2. 「改了没反应」先测用户侧基线（他能不能打字/他看到的版本是不是新编译的——12-11 09:05 条：旧二进制白查三轮假 bug），再查代码。
3. RebuildUi 整树重建会把「构造函数里绑定的事件」全丢（12-11 三连：BtnMode/BtnSettings/BtnTest/输入框 KeyDown 都是这个坑）→ 所有事件绑定进 BuildUi，或重建后 Rebind（现已有 RebindInputs 范式）。
4. 布局参数链式微调两次翻车（10:40 回滚事件）：动多参数 → 用户否决 → 回滚已知好版本；被否两次的方向必须换参考标杆，不许第三次调参。
5. WPF 坑速查：AllowsTransparency（带 s）、PropertyTrigger 须进 Style、C#5 无局部函数/无 out 简写、lambda 变量重名 CS0136、TransformGroup 换包装后全文件搜强转。
6. 进度文件只追加（heredoc >>），禁止整写覆盖。

## 五、快速开工脚本（复制即用）

```bash
# 0) 备份 dev 目录到仓库（P14 第 0 步）
cp -a /mnt/c/Users/YUZQ/AppData/Local/Temp/wpf-dev/{PetStage.cs,Skin.cs,Icons.cs} ~/workspace/wallpaper-memo/wpf/
# 1) 把 dev 侧 12 个 DIFF 文件同步进仓库 wpf/（逐个 diff 确认 dev 新，整体覆盖）
# 2) 构建
cd /mnt/c/Users/YUZQ/AppData/Local/Temp/wpf-dev && /mnt/c/Windows/System32/cmd.exe /c build.bat
# 3) 重启
/mnt/c/Windows/System32/taskkill.exe /IM Memo.exe /F; cd /mnt/c/.../wpf-dev && /mnt/c/Windows/System32/cmd.exe /c start "" Memo.exe
# 4) 验证 P8：用户调字体 → 看 data/todos.json + backup/
```
