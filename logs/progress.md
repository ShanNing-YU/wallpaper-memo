# Progress

[2026-12-10 17:51] 任务建立：公司电脑白名单拦截 exe → 源码绿色包方案拍板（用户确认公司电脑有 VS Code 环境）
[2026-12-10 17:51] 情报：electron 锁定 45.6.1；koffi 3.4.1 + @koromix/koffi-win32-x64 3.4.1；run.vbs 原依赖便携 node + .bin/electron.cmd
[2026-12-10 17:53] Phase 1 ✅：源码24文件 + electron-v45.6.1-win32-x64 dist(151MB) + koffi@3.4.1 + @koromix/koffi-win32-x64(koffi.node ✓) 组装到 /tmp/wm-srcportable/
[2026-12-10 17:57] 🔄 用户否决绿色包方案（原话「不要这么复杂，说不定我有环境，只是拦截了来路不明的exe」）→ 改走最简路：公司电脑已有 Node 的话 npm install + npm start 即可（electron.exe 官方签名，大概率不拦）。绿色包 Phase 1-2 已组装完（/tmp/wm-srcportable/），暂存不再推进，作兜底。
[2026-12-10 18:05] 确认公司电脑不能装 Node → 绿色包转正为第一方案（免安装免npm，纯签名exe），恢复 Phase 3。
[2026-12-10 18:12] Phase 3 ✅：zip(152MB) 解压 C 盘实跑 → run.vbs(wscript) 启动成功、5 个 electron.exe 进程、data/ 落源码目录旁、截屏见备忘录面板；测试进程已杀、临时目录已清。
[2026-12-10 18:20] WPF 版开工：task_plan 重写（9 Phase，验收四条：功能一致/美观/效率/占用）
[2026-12-10 18:35] Phase 1 ✅：build.bat(csc 全系统自带引用) + Program/Theme/Shell 骨架。修 3 处（C#5 out 语法/WPF无StartPosition/Grid.ColumnDefinitions只读）；踩坑：Application.Run() 不自动显示窗口，补 win.Show()。编译 OK，窗口出现（vision 确认深色圆角+全部标题栏元素），Memo.exe 31→70MB（启动 JIT 峰值，Phase 8 复测稳态）。
[2026-12-10 18:35] Phase 1 → complete；Phase 2（数据层+待办CRUD）→ in_progress
[2026-12-10 19:10] Phase 2 ✅：Data.cs(JSON兼容Electron格式+原子写File.Replace+每日备份滚动3天+损坏自愈) + Todos.cs(渲染/添加/勾选/删除/置顶/hover行) + Shell toast。踩坑2：Element.Triggers只收EventTrigger(PropertyTrigger须进Style)删死代码；Todo无1参构造删残留。实测：渲染3条待办✓(vision确认置顶标记/子项计数/已完成折叠)、SendKeys回车添加落盘✓(3→4条)、备份目录建立✓。补启动聚焦输入框。
[2026-12-10 19:10] Phase 2 → complete；Phase 3（提醒系统）→ in_progress
[2026-12-10 19:20] Phase 3 ✅：Remind.cs 全量(NaturalTime解析/15s扫描+repeat顺延/快捷时间面板+重复切换/猫爪送信演出WPF动画+toast兜底+anim-error落盘)。踩坑：WPF Window无StartPosition又犯一次(已记)。实测：扫描fire+daily顺延✓(remindAt滚动到下一周期)、演出vision确认出现(🐾纸条+带钥匙锁门)、自然语言「明天 15:00 交周报」→标题清洗+remindAt=次日15:00✓。
[2026-12-10 19:20] Phase 3 → complete；Phase 4（搜索/拖拽/回收站/周小结）→ in_progress
[2026-12-10 19:35] Phase 4 ✅：搜索过滤(Phase2已含)+拖拽排序(DoDragDrop+pin修正Reorder)+回收站(30天过期清理/恢复/彻底删/刷新)+本周小结(Compute+每天分布+最近完成+完成率)+WeekBar文案+10s静默对账(Reload内容hash防闪烁)。踩坑：Shell漏using System.Collections.Generic。实测：UIA点回收站→窗口+列表+按钮✓(vision确认)；拖拽/小结窗口代码就位,实机交互回归排Phase 8。
[2026-12-10 19:35] Phase 4 → complete；Phase 5（规则系统）→ in_progress
[2026-12-10 19:50] Phase 5 ✅：Rules.cs(RuleMatcher匹配/RulesPane建议条350ms防抖+matchedShown防重/规则管理窗口列表+载入编辑+删改+连带清单)。踩坑：C#5闭包自引用须先 Action=null 再赋值。实测：UIA点⚡规则→面板+「出门」规则+触发词+连带3项+添加按钮✓(vision确认)。建议条交互排Phase 8回归。
[2026-12-10 19:50] Phase 5 → complete；Phase 6（贴壁纸模式）→ in_progress
[2026-12-10 19:58] Phase 6 ✅：Wallpaper.cs（就地融合=Electron版同款,WorkerW真嵌入被Electron实测变黑弃用；SetMode+Opacity0.92+k-means壁纸主色自适应HSL调和+动态click-through WS_EX_TRANSPARENT+Alt+N全局热键RegisterHotKey+mini模式）。踩坑2：byte[]→int[]显式声明、doneOpen跨类引用。实测：UIA切模式✓ settings.mode=wallpaper✓ 窗口截图(vision)：按钮已变「🪟 普通窗口」+背景半透明透出壁纸色✓+列表正常✓。发现打磨项：过期remindAt+repeat会每15s连弹演出（Electron同款逻辑）→Phase 8加顺延到未来。
[2026-12-10 19:58] Phase 6 → complete；Phase 7（托盘/自启/备份）→ in_progress
[2026-12-10 20:10] Phase 7 ✅：Tray.cs(NotifyIcon托盘+双击/菜单+关窗缩托盘Closing拦截+退出菜单) + Autostart(HKCU Run键) + SettingsWindow(开机自启开关/透明度滑条/导出SaveFileDialog/导入FolderBrowser+重启生效)。踩坑：Cursors缺using System.Windows.Input。实测：UIA开设置→四行设置项全渲染✓(vision确认,开机自启状态「已关闭」正确)；icon.ico已入包。
[2026-12-10 20:10] Phase 7 → complete；Phase 8（性能与打磨）→ in_progress
[2026-12-11 09:50] Phase 8 ✅：回归 13 项全过——勾选toggle双向✓(像素分析定位check圆心30,195/218) 置顶toggle✓(hover后📌@335,192) 删除→回收站✓(alive=0 trashed=1) 搜索过滤✓(搜「买菜」只剩「买菜做饭」) + 昨晚已验证的添加/自然语言/提醒演出/贴壁纸/回收站/规则/设置。踩坑(重大)：click-through状态下窗口收不到MouseMove→永远无法自解穿透，改为GetCursorPos全局轮询120ms(Electron同款设计)。性能终测：启动1.6-2.0s/内存83-86MB/待机CPU≈0.5%。打磨：repeat顺延到未来(防连弹)、Toast去DropShadow。人工项：托盘双击/拖拽/备份对话框。
[2026-12-11 09:50] Phase 8 → complete；Phase 9（交付入仓）→ in_progress
[2026-12-11 10:00] Phase 9 ✅：wpf/ 入仓（10个.cs+build.bat+icon.ico+wpf/README.md 使用与结构说明），README 主文档加「公司电脑/受限环境」段落（第四形态），commit+push 成功。WPF 版正式交付。
[2026-12-11 10:00] 全部 Phase complete。用户公司电脑使用路径：拷 wpf/ 到公司电脑 → build.bat → Memo.exe（或 VS F5）。
[2026-12-11 22:30] UI/演出美化（用户批「没有之前版本好看」后）：①主窗——窗口阴影(CSS 0 8px 40px 对应 DropShadow)+标题栏 bg2 分隔线+窄条图标化(📌⚡⚙)+输入框圆角深底+placeholder+焦点accent边+toast accent边框；②卡片——字号13.5/圆角8/方形勾选框(accent实底)/置顶金底/「+设提醒」胶囊/已提醒金色✓胶囊(时间戳去重)；③演出重做——Twemoji🐾专业path(Apache2.0,同Electron pet.html)+线描纸条(卷边+折痕)+爪按→纸弹跳(关键帧过冲)→文字浮现节奏；④颜色全部随壁纸明暗自适应(新增 IsWallpaperBright 亮度判定)。验收：离屏渲染(新 --animrender/--uirender 模式)→UI 8.5/10 演出 7.5/10，剩余扣分项均为 Electron 原版同款特征。踩坑：离屏渲染 DropShadow 软件渲染极慢(RTB前摘除)；Border模板单Child限制(placeholder套Grid)；C#5 无 Canvas.Left 初始化器/BackEase 争议(关键帧替代)。实测：演出弹8s正常(anim-debug.log证实)，用户全屏应用时Topmost被盖+虚拟桌面切换导致此前抓拍失败。
[2026-12-11 22:30] 本地 commit（不推送，等用户本地验证点头）
