# 任务：WPF 备忘录更新批次（透明度规则 / Alt+N / 托盘图标 / 尾巴收尾）

> **[已完结 2026-12-16]** 用户验收通过（WPF 定位朴素备忘录），终检全绿后 push；结论与证据见 findings.md

## Goal
把 wallpaper-memo 的 WPF lite 版克隆回本地，按用户 2026-12-16 指令更新：
1. 透明度特殊规则：待办列表 + 输入框 = 重点元素，透明度默认减半（不太透明），其他部分正常；
2. Alt+N = 把窗口变回正常（不是调出窗口）；贴桌面后除待办+输入框外全隐藏，且贴桌面状态下待办/输入框/文字也不能太透明；
3. 托盘图标重绘（更好看）+ 未完成待办标记处理；
4. 上次遗留尾巴（设置/规则贴边定位、关闭/设置按钮、窗口缩放——初读疑似已修，读码确认）。
约束：C#5 语法上限；本地 commit，用户验收前不 push。

## 进度索引
- 模式：fallback（延续已完结项目的迭代修复批次，无 spec-kit 基建）
- 最新产物：~/workspace/wallpaper-memo/wpf/
- 断点：已完结（2026-12-16 push）；重启条件=用户新需求
- 切回条件：不适用（迭代会话，沿用上轮项目形态）

## Phases

### Phase 1: 环境恢复 + 读码摸底 — status: complete
- Step 1: clone 仓库到 ~/workspace/wallpaper-memo ✅
- Step 2: 建 logs 三文件 + codegraph 索引 ✅
- Step 3: 读 Shell.cs（主窗/贴桌面布局/缩放抓手/弹窗定位）✅
- Step 4: 读 Program.cs（入口/离屏渲染 harness）✅
- Step 5: 读 Skin.cs + Theme.cs（皮肤/透明度现状）
- Step 6: 读 Tray.cs + Icons.cs（托盘图标/角标现状）
- Step 7: 读 Extras.cs + Data.cs（设置窗/透明度滑条/Settings 字段）
- Step 8: 读 Wallpaper.cs + Todos.cs + Rules.cs（贴桌面切换/待办面板/规则窗）
- Step 9: findings.md 汇总现状与差距清单

### Phase 2: 透明度特殊规则（待办+输入框减半） — status: complete
（读码后拆到原子步）

### Phase 3: Alt+N 恢复正常 + 贴桌面极简+重点元素保清晰 — status: complete
（读码后拆到原子步）

### Phase 4: 托盘图标重绘 + 未完成标记 — status: complete
（读码后拆到原子步）

### Phase 5: 尾巴确认（贴边定位/按钮/缩放是否已修，缺则补） — status: complete

### Phase 6: 编译 + 离屏渲染验证 + 回归 — status: complete

### Phase 7: 本地 commit，交用户实测（验收后 push） — status: complete
