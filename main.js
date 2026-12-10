// 桌面备忘录 · 主进程
// Phase 1: 备忘录核心（托盘 + 多笔记 + JSON 存储 + 单实例）
const APP_VERSION = 'v2.3';
const { app, BrowserWindow, Tray, Menu, ipcMain, nativeImage, screen, Notification, globalShortcut, dialog } = require('electron');
const path = require('path');
const fs = require('fs');
const wallpaper = require('./wallpaper');
const { nextDue } = require('./lib/matcher');

// 数据目录解析（按运行形态）：
// - portable exe（0.2.0 遗留）：解压跑在 %TEMP%，用 electron-builder 注入的
//   PORTABLE_EXECUTABLE_DIR 定位 exe 真实位置
// - 打包形态（nsis 安装版 / zip 免安装版）：__dirname 在 app.asar 内部（只读虚拟文件系统，
//   v0.2.0/v0.2.1 在此启动即炸：ensureDataDir 的 mkdirSync 抛错 → 无窗口无托盘），
//   数据放 exe 旁（zip=解压目录，Setup=用户级安装目录）；exe 旁不可写才回退 Roaming userData
// - 开发形态（npm start）：项目目录下 data/
function resolveDataDir() {
  if (process.env.PORTABLE_EXECUTABLE_DIR) return path.join(process.env.PORTABLE_EXECUTABLE_DIR, 'data');
  if (__dirname.includes('app.asar')) {
    const beside = path.join(path.dirname(app.getPath('exe')), 'data');
    try { fs.mkdirSync(beside, { recursive: true }); return beside; } catch {}
    return path.join(app.getPath('userData'), 'data');
  }
  return path.join(__dirname, 'data');
}
const DATA_DIR = resolveDataDir();
const ASSETS = path.join(__dirname, 'assets');
let wallpaperMode = false; // 贴壁纸模式标记

// 内存说明（Phase 22 实测过，勿再试）：
// app.disableHardwareAcceleration() 对多 transparent 窗口 + 截图解码场景无正收益，
// GPU 进程由 Electron 骨架 spawn，不去动进程模型（single-process 会一崩全崩）。
// 真正有效的是 backgroundThrottle（隐藏窗口渲染挂起），已加在窗口 webPreferences 里。

// ---------- 数据层（纯本地 JSON） ----------
function ensureDataDir() { if (!fs.existsSync(DATA_DIR)) fs.mkdirSync(DATA_DIR, { recursive: true }); }
const recoveryEvents = [];   // 本次运行内发生的数据自愈记录（渲染层启动时查询并提示）
function readJSON(name, fallback) {
  const p = path.join(DATA_DIR, name);
  try { return JSON.parse(fs.readFileSync(p, 'utf8')); }
  catch (err) {
    // 文件不存在=首次使用，静默用默认值；文件存在但损坏=从最近备份自愈
    if (err.code === 'ENOENT') return fallback;
    const bdir = path.join(DATA_DIR, 'backup');
    try {
      if (!fs.existsSync(bdir)) return fallback;
      const days = fs.readdirSync(bdir).filter(d => /^\d{4}-\d{2}-\d{2}$/.test(d)).sort().reverse();
      for (const d of days) {
        const bp = path.join(bdir, d, name);
        if (!fs.existsSync(bp)) continue;
        try {
          const data = JSON.parse(fs.readFileSync(bp, 'utf8'));
          try { fs.copyFileSync(bp, p); } catch {}   // 自愈：把好备份写回主文件
          recoveryEvents.push({ file: name, day: d, ts: Date.now() });
          console.error('[data-recovery] ' + name + ' was corrupted, restored from backup ' + d);
          return data;
        } catch {}
      }
    } catch {}
    return fallback;
  }
}
function writeJSON(name, data) {
  ensureDataDir();
  const p = path.join(DATA_DIR, name);
  const tmp = p + '.tmp';
  fs.writeFileSync(tmp, JSON.stringify(data, null, 2), 'utf8');
  fs.renameSync(tmp, p); // 原子写，防损坏
}

// 启动备份：每天第一次启动把核心数据拷到 data/backup/<日期>/，滚动保留最近 3 天
function backupSnapshot() {
  try {
    const bdir = path.join(DATA_DIR, 'backup');
    const today = new Date().toISOString().slice(0, 10);
    const dayDir = path.join(bdir, today);
    if (!fs.existsSync(dayDir)) {
      fs.mkdirSync(dayDir, { recursive: true });
      for (const f of ['todos.json', 'notes.json', 'rules.json', 'settings.json']) {
        const src = path.join(DATA_DIR, f);
        if (!fs.existsSync(src)) continue;
        try { JSON.parse(fs.readFileSync(src, 'utf8')); } catch { continue; }   // 坏文件不进备份（备份里必须是好数据）
        fs.copyFileSync(src, path.join(dayDir, f));
      }
      const days = fs.readdirSync(bdir).filter(d => /^\d{4}-\d{2}-\d{2}$/.test(d)).sort();
      while (days.length > 3) { const old = days.shift(); fs.rmSync(path.join(bdir, old), { recursive: true, force: true }); }
    }
  } catch (err) { console.error('[backup] failed:', err.message); }
}

// 日志轮转：超过 1MB 的 .log 清空重写（防无限增长）
function rotateLogs() {
  try {
    for (const f of fs.readdirSync(DATA_DIR)) {
      if (!f.endsWith('.log')) continue;
      const p = path.join(DATA_DIR, f);
      try { if (fs.statSync(p).size > 1024 * 1024) fs.writeFileSync(p, '[' + new Date().toISOString() + '] log rotated (exceeded 1MB)\n'); } catch {}
    }
  } catch {}
}

let mainWindow = null;
let petWindow = null;
let petVisible = true;
let tray = null;
let quitting = false;

// ---------- 单实例 ----------
const gotLock = app.requestSingleInstanceLock();
if (!gotLock) { app.quit(); }
else {
  app.on('second-instance', () => { showMain(); });

  app.whenReady().then(() => {
    ensureDataDir();
    backupSnapshot();   // 每日滚动备份（留最近 3 天）
    rotateLogs();       // 日志超 1MB 清空重写
    createMainWindow();
    createPetWindow();
    createTray();
    registerIpc();
    syncPetMode(); // 宠物模式（reminder-only 默认隐藏 / always 常驻）
    try {
      const ok = globalShortcut.register('Alt+N', () => {
        try { fs.appendFileSync(path.join(DATA_DIR, 'main.log'), `[${new Date().toISOString()}] Alt+N fired\n`, 'utf8'); } catch {}
        if (mainWindow && !mainWindow.isDestroyed()) mainWindow.webContents.send('toggle-full-ui');
      });
      try { fs.appendFileSync(path.join(DATA_DIR, 'main.log'), `[${new Date().toISOString()}] Alt+N registered = ${ok}\n`, 'utf8'); } catch {}
    } catch (e) {
      try { fs.appendFileSync(path.join(DATA_DIR, 'main.log'), `register failed: ${e.message}\n`, 'utf8'); } catch {}
    }
    // 恢复上次的窗口模式
    const savedMode = readJSON('settings.json', {}).mode;
    if (savedMode === 'wallpaper') setTimeout(() => applyMode('wallpaper'), 800);
  });
}

function createMainWindow() {
  mainWindow = new BrowserWindow({
    width: 380, height: 560,
    minWidth: 300, minHeight: 380,
    frame: false,                 // 自绘标题栏
    transparent: true,
    show: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      backgroundThrottle: true  // 缩托盘后窗口隐藏→渲染挂起
    }
  });
  mainWindow.loadFile('index.html');
  { const st = readJSON('settings.json', {}); if (st.opacity) mainWindow.setOpacity(Math.max(0.3, Math.min(1, +st.opacity || 1))); }
  // 渲染进程 console 落盘（调试）
  mainWindow.webContents.on('console-message', (e, level, message, line, sourceId) => {
    try {
      ensureDataDir();
      fs.appendFileSync(path.join(DATA_DIR, 'renderer.log'),
        `[L${level}] ${message} (${sourceId}:${line})\n`, 'utf8');
    } catch { /* ignore */ }
  });
  mainWindow.once('ready-to-show', () => mainWindow.show());
  // 关窗 = 缩托盘，不退出
  mainWindow.on('close', (e) => {
    if (!quitting) { e.preventDefault(); mainWindow.hide(); }
  });
}

function showMain() {
  if (!mainWindow) createMainWindow();
  if (mainWindow.isMinimized()) mainWindow.restore();
  mainWindow.show();
  mainWindow.focus();
}

// ---- 宠物窗口（Phase 4）----
function createPetWindow() {
  petWindow = new BrowserWindow({
    width: 150, height: 170,
    frame: false, transparent: true, resizable: false,
    skipTaskbar: true, show: false, hasShadow: false,
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      backgroundThrottle: true  // 平时隐藏→渲染挂起省 CPU/内存
    }
  });
  petWindow.setAlwaysOnTop(true, 'screen-saver');
  petWindow.loadFile('pet.html');
  petWindow.webContents.on('console-message', (e, level, message, line, sourceId) => {
    try {
      ensureDataDir();
      fs.appendFileSync(path.join(DATA_DIR, 'pet.log'),
        `[L${level}] ${message} (${sourceId}:${line})\n`, 'utf8');
    } catch { /* ignore */ }
  });
  petWindow.once('ready-to-show', () => {
    if (petVisible) petWindow.show();
  });
}

function getWorkArea() {
  const d = screen.getPrimaryDisplay();
  return d.workArea; // DIP 坐标（宠物窗口用 DIP 体系）
}

function createTray() {
  const iconPath = path.join(ASSETS, 'icon.png');
  const icon = fs.existsSync(iconPath) && nativeImage.createFromPath(iconPath).isEmpty() === false
    ? nativeImage.createFromPath(iconPath)
    : nativeImage.createFromDataURL('data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAACAAAAAgCAYAAABzenr0AAAAT0lEQVRYw+3XsQ0AIAwDwYT9d5IgEKEB51THbp7fWurjBxiAmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZmZ4YcCzvoHXgGZrWkAAAAASUVORK5CYII=');
  tray = new Tray(icon);
  tray.setToolTip(`桌面备忘录 ${APP_VERSION}`);
  rebuildTrayMenu();
  tray.on('double-click', showMain);
}

// ---------- IPC ----------
// 重复提醒：从当前 remindAt 顺延到下一周期（保持时分秒，只推进天）
function nextRepeatTime(fromTs, repeat) {
  const d = new Date(fromTs);
  if (repeat === 'daily') { d.setDate(d.getDate() + 1); return d.getTime(); }
  if (repeat === 'weekly') { d.setDate(d.getDate() + 7); return d.getTime(); }
  if (repeat === 'weekdays') {
    do { d.setDate(d.getDate() + 1); } while (d.getDay() === 0 || d.getDay() === 6);
    return d.getTime();
  }
  return null;
}

function registerIpc() {
  ipcMain.handle('notes:list', () => readJSON('notes.json', []).filter(n => !n.deletedAt));
  ipcMain.handle('notes:save', (e, note) => {
    const notes = readJSON('notes.json', []);
    const i = notes.findIndex(n => n.id === note.id);
    note.updatedAt = Date.now();
    if (i >= 0) notes[i] = note; else notes.unshift(note);
    writeJSON('notes.json', notes);
    return notes;
  });
  ipcMain.handle('notes:delete', (e, id) => {
    const notes = readJSON('notes.json', []);
    const n = notes.find(x => x.id === id);
    if (n) { n.deletedAt = Date.now(); writeJSON('notes.json', notes); }  // 软删除：30天回收站
    return readJSON('notes.json', []).filter(x => !x.deletedAt);
  });
  ipcMain.handle('trash:list', () => {
    const THIRTY_DAYS = 30 * 24 * 3600 * 1000;
    const cutoff = Date.now() - THIRTY_DAYS;
    // 过期彻底清除（超30天）
    let notes = readJSON('notes.json', []), todos = readJSON('todos.json', []);
    const nKeep = notes.filter(n => !n.deletedAt || n.deletedAt >= cutoff);
    const tKeep = todos.filter(t => !t.deletedAt || t.deletedAt >= cutoff);
    if (nKeep.length !== notes.length) writeJSON('notes.json', nKeep);
    if (tKeep.length !== todos.length) writeJSON('todos.json', tKeep);
    return {
      notes: nKeep.filter(n => n.deletedAt),
      todos: tKeep.filter(t => t.deletedAt)
    };
  });
  ipcMain.handle('trash:restore', (e, { kind, id }) => {
    const file = kind === 'note' ? 'notes.json' : 'todos.json';
    const arr = readJSON(file, []);
    const it = arr.find(x => x.id === id);
    if (it) { delete it.deletedAt; writeJSON(file, arr); }
    return true;
  });
  ipcMain.handle('trash:purge', (e, { kind, id }) => {
    const file = kind === 'note' ? 'notes.json' : 'todos.json';
    writeJSON(file, readJSON(file, []).filter(x => x.id !== id));
    return true;
  });
  ipcMain.handle('win:opacity', (e, v) => {
    if (mainWindow && !mainWindow.isDestroyed()) mainWindow.setOpacity(Math.max(0.3, Math.min(1, +v || 1)));
    return true;
  });
  ipcMain.handle('win:click-through', (e, on) => {
    if (mainWindow && !mainWindow.isDestroyed()) mainWindow.setIgnoreMouseEvents(!!on, { forward: true });
    return true;
  });
  ipcMain.handle('settings:get', () => readJSON('settings.json', {}));
  // ---- 备份：导出=整个 data/ 拷到用户选的位置；导入=选备份文件夹拷回并重启 ----
  // （DATA_DIR 用顶部的模块级定义，含 portable 感知）
  ipcMain.handle('backup:export', async () => {
    const r = await dialog.showSaveDialog(mainWindow, {
      title: '导出备份',
      defaultPath: '桌面备忘录-backup-' + new Date().toISOString().slice(0, 10),
      properties: ['createDirectory']
    });
    if (r.canceled || !r.filePath) return { ok: false };
    // 零依赖：在所选位置创建备份文件夹，拷贝数据文件
    const dir = r.filePath + '-data';
    fs.mkdirSync(dir, { recursive: true });
    for (const f of ['notes.json', 'todos.json', 'rules.json', 'settings.json']) {
      const src = path.join(DATA_DIR, f);
      if (fs.existsSync(src)) fs.copyFileSync(src, path.join(dir, f));
    }
    return { ok: true, path: dir };
  });
  ipcMain.handle('backup:import', async () => {
    const r = await dialog.showOpenDialog(mainWindow, {
      title: '导入备份（选择之前导出的备份文件夹）',
      properties: ['openDirectory']
    });
    if (r.canceled || !r.filePaths || !r.filePaths[0]) return { ok: false };
    const dir = r.filePaths[0];
    let n = 0;
    for (const f of ['notes.json', 'todos.json', 'rules.json', 'settings.json']) {
      const src = path.join(dir, f);
      if (fs.existsSync(src)) { fs.copyFileSync(src, path.join(DATA_DIR, f)); n++; }
    }
    if (!n) return { ok: false, msg: '所选文件夹里没有备忘录备份文件' };
    app.relaunch();
    app.exit(0);
    return { ok: true, restored: n };
  });
  // ---- 开机自启 ----
  ipcMain.handle('login-item:get', () => app.getLoginItemSettings());
  ipcMain.handle('login-item:set', (e, on) => {
    app.setLoginItemSettings({ openAtLogin: !!on, path: process.execPath });
    return app.getLoginItemSettings();
  });
  ipcMain.handle('data:recovery-events', () => recoveryEvents.splice(0));
  ipcMain.handle('settings:save', (e, s) => { writeJSON('settings.json', s); if (mainWindow && !mainWindow.isDestroyed() && s.opacity) mainWindow.setOpacity(Math.max(0.3, Math.min(1, +s.opacity || 1))); return true; });
  ipcMain.handle('window:minimize', () => mainWindow.minimize());
  ipcMain.handle('window:hide', () => mainWindow.hide());

  // ---- Phase 2: 壁纸融合 ----
  ipcMain.handle('wallpaper:image', () => wallpaper.getWallpaperImage());
  ipcMain.handle('mode:set', (e, mode) => {
    const s = readJSON('settings.json', {});
    s.mode = mode;
    writeJSON('settings.json', s);
    applyMode(mode);
    return true;
  });
  ipcMain.handle('mode:get', () => readJSON('settings.json', {}).mode || 'normal');

  // 壁纸变更轮询（30s）：路径变了推给 renderer 重算配色
  let lastWp = wallpaper.getWallpaperPath();
  setInterval(() => {
    const cur = wallpaper.getWallpaperPath();
    if (cur && cur !== lastWp) {
      lastWp = cur;
      if (mainWindow && !mainWindow.isDestroyed()) {
        mainWindow.webContents.send('wallpaper-changed', wallpaper.getWallpaperImage());
      }
    }
  }, 30000);

  // ---- Phase 3: 规则 ----
  // 首次启动给一条示例规则（可删）
  if (readJSON('rules.json', null) === null) {
    writeJSON('rules.json', [{ id: 'demo1', title: '喝水提醒', keywords: ['喝水'], enabled: true }]);
  }
  ipcMain.handle('rules:list', () => readJSON('rules.json', []));
  ipcMain.handle('rules:save', (e, rule) => {
    const rules = readJSON('rules.json', []);
    const i = rules.findIndex(r => r.id === rule.id);
    if (i >= 0) rules[i] = rule; else rules.push(rule);
    writeJSON('rules.json', rules);
    return rules;
  });
  ipcMain.handle('rules:delete', (e, id) => {
    const rules = readJSON('rules.json', []).filter(r => r.id !== id);
    writeJSON('rules.json', rules);
    return rules;
  });

  // ---- Phase 4.6: 待办系统（时间戳：创建/提醒/完成）----
  ipcMain.handle('todos:list', () => readJSON('todos.json', []).filter(t => !t.deletedAt));
  ipcMain.handle('todos:reorder', (e, list) => { writeJSON('todos.json', list); return list.filter(t => !t.deletedAt); });
  ipcMain.handle('todos:save', (e, todo) => {
    const list = readJSON('todos.json', []);
    const i = list.findIndex(t => t.id === todo.id);
    if (i >= 0) {
      // merge 语义：显式传入的字段覆盖，undefined 不抹掉已有字段（防旧闭包对象丢字段）
      const existing = list[i];
      const patch = Object.fromEntries(Object.entries(todo).filter(([k, v]) => v !== undefined));
      list[i] = { ...existing, ...patch };
    } else list.unshift(todo);
    writeJSON('todos.json', list);
    return list.filter(t => !t.deletedAt);
  });
  ipcMain.handle('todos:delete', (e, id) => {
    const list = readJSON('todos.json', []);
    const t = list.find(x => x.id === id);
    if (t) { t.deletedAt = Date.now(); writeJSON('todos.json', list); }  // 软删除：30天回收站
    return readJSON('todos.json', []).filter(x => !x.deletedAt);
  });

  // 到点扫描（15s）：提醒时间挂在待办上（remindAt<=now && 未提醒过 → 提醒一次并记 remindFiredAt）
  setInterval(() => {
    const list = readJSON('todos.json', []);
    let changed = false;
    const now = Date.now();
    for (const todo of list) {
      if (todo.status === 'pending' && todo.remindAt && todo.remindAt <= now && !todo.remindFiredAt) {
        todo.remindFiredAt = now;
        changed = true;
        // 提醒本体=宠物送信演出（pet-alert）；系统通知只做宠物窗口不在时的兜底
        try {
          if (!petWindow || petWindow.isDestroyed()) {
            new Notification({ title: `⏰ ${todo.title}`, body: (todo.subitems && todo.subitems.length) ? todo.subitems.join('、') : '到点啦，做完记得勾掉' }).show();
          }
        } catch { /* 通知失败不影响 */ }
        if (mainWindow && !mainWindow.isDestroyed()) {
          mainWindow.webContents.send('reminder-fire', { todo });
        }
        if (petWindow && !petWindow.isDestroyed()) {
          petWindow.webContents.send('pet-alert', { title: todo.title, note: (todo.subitems && todo.subitems.length) ? todo.subitems.join('\n') : '' });
        }
        // 重复提醒：触发后顺延到下一周期（不置 done，一直循环提醒）
        if (todo.repeat) {
          const next = nextRepeatTime(todo.remindAt, todo.repeat);
          if (next) { todo.remindAt = next; todo.remindFiredAt = null; }
        }
      }
    }
    if (changed) writeJSON('todos.json', list);
  }, 15000);
}

// ---- 宠物 IPC（Phase 4.5：帧动画 + 平时隐藏 + 指定弹出区域）----
function petSettings() { return readJSON('settings.json', {}); }

ipcMain.handle('pet:move', (e, x, y) => {
  if (petWindow && !petWindow.isDestroyed()) petWindow.setPosition(x, y);
  return true;
});
ipcMain.handle('pet:env', () => ({
  workArea: getWorkArea(),
  remindRegion: petSettings().remindRegion || null,
  mode: petSettings().petMode || 'reminder-only'
}));
ipcMain.handle('pet:ready', () => true);
ipcMain.handle('pet:show', () => { if (petWindow && !petWindow.isDestroyed()) petWindow.showInactive(); return true; });
ipcMain.handle('pet:hide-self', () => {
  if (petWindow && !petWindow.isDestroyed()) petWindow.hide();
  return true;
});
ipcMain.handle('pet:set-skin', (e, file) => {
  writeJSON('settings.json', { ...petSettings(), petSkin: file });
  if (petWindow && !petWindow.isDestroyed()) {
    petWindow.webContents.send('pet-skin', file);
  }
  return true;
});
ipcMain.handle('pet:get-skin', () => petSettings().petSkin || 'cream');

function syncPetMode() {
  const mode = petSettings().petMode || 'reminder-only';
  petVisible = mode === 'always';
  if (petWindow && !petWindow.isDestroyed()) {
    if (mode === 'always') petWindow.show();
    else petWindow.hide(); // reminder-only：宠物窗平时藏，提醒时由 pet:show 拉出
    petWindow.webContents.send('pet-mode-change', mode);
  }
  if (tray) rebuildTrayMenu();
}

// 托盘菜单（可重建，反映勾选态）
function rebuildTrayMenu() {
  const mode = petSettings().petMode || 'reminder-only';
  tray.setContextMenu(Menu.buildFromTemplate([
    { label: '打开备忘录', click: showMain },
    { label: '平时也显示宠物', type: 'checkbox', checked: mode === 'always',
      click: (mi) => { writeJSON('settings.json', { ...petSettings(), petMode: mi.checked ? 'always' : 'reminder-only' }); syncPetMode(); } },
    { label: '退出', click: () => { quitting = true; app.quit(); } }
  ]));
}

// 提醒弹出区域框选（全屏透明选择窗）
let selWindow = null;
ipcMain.handle('pet:pick-region', () => { startRegionPicker(); return true; });

function startRegionPicker() {
  if (selWindow && !selWindow.isDestroyed()) { selWindow.focus(); return true; }
  const wa = getWorkArea();
  selWindow = new BrowserWindow({
    x: wa.x, y: wa.y, width: wa.width, height: wa.height,
    frame: false, transparent: true, resizable: false,
    alwaysOnTop: true, skipTaskbar: true,
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true }
  });
  selWindow.loadFile('selector.html');
  selWindow.webContents.on('console-message', (e, level, message, line, sourceId) => {
    try {
      ensureDataDir();
      fs.appendFileSync(path.join(DATA_DIR, 'selector.log'),
        `[L${level}] ${message} (${sourceId}:${line})\n`, 'utf8');
    } catch { /* ignore */ }
  });
  selWindow.show();
  return true;
}
ipcMain.handle('sel:confirm', (e, region) => {
  writeJSON('settings.json', { ...petSettings(), remindRegion: region });
  if (selWindow && !selWindow.isDestroyed()) selWindow.close();
  if (mainWindow && !mainWindow.isDestroyed()) mainWindow.webContents.send('region-saved', region);
  // 当场试演：宠物立刻在框的位置弹出，所见即所得
  if (petWindow && !petWindow.isDestroyed()) {
    setTimeout(() => {
      petWindow.webContents.send('pet-alert', { title: '就是这里！位置已保存', note: '以后提醒都从这弹出' });
    }, 350);
  }
  return true;
});
ipcMain.handle('sel:cancel', () => { if (selWindow && !selWindow.isDestroyed()) selWindow.close(); return true; });
ipcMain.handle('sel:screen', () => getWorkArea());

// 测试提醒（测试期按钮，验证完整弹出链路）
ipcMain.handle('dev:test-alert', () => {
  if (petWindow && !petWindow.isDestroyed()) {
    petWindow.webContents.send('pet-alert', { title: '测试提醒', note: '如果你看到猫弹出举牌，链路就是通的' });
  }
  return true;
});

// 送信小剧场：演出时宠物窗口临时变成框选区域大小（舞台），结束恢复
function regionLuminance(rect) {
  // 按壁纸在面板区域内的平均亮度判断明暗（0~1），给宠物窗口做黑白自适应
  try {
    const wp = wallpaper.getWallpaperImage();
    if (!wp || !wp.dataUrl) return 0.3;
    const img = nativeImage.createFromDataURL(wp.dataUrl);
    const sz = img.getSize();
    const sx = Math.max(0, Math.min(sz.width - 2, Math.floor(rect.x / rect.screenW * sz.width)));
    const sy = Math.max(0, Math.min(sz.height - 2, Math.floor(rect.y / rect.screenH * sz.height)));
    const sw = Math.max(2, Math.floor(rect.w / rect.screenW * sz.width));
    const sh = Math.max(2, Math.floor(rect.h / rect.screenH * sz.height));
    const buf = img.crop({ x: sx, y: sy, width: sw, height: sh }).toBitmap();
    let lum = 0, n = 0;
    for (let i = 0; i < buf.length - 4; i += 4 * 89) {
      lum += 0.299 * buf[i + 2] + 0.587 * buf[i + 1] + 0.114 * buf[i];
      n++;
    }
    return n ? lum / n / 255 : 0.3;
  } catch { return 0.3; }
}

ipcMain.handle('pet:stage', (e, rect) => {
    const bgDark = regionLuminance(rect) < 0.45;
  if (!petWindow || petWindow.isDestroyed()) return false;
  if (rect) {
    const wa = getWorkArea();
    // 最小舞台尺寸，保证墙+猫演得开
    const w = Math.max(rect.w, 300), h = Math.max(rect.h, 240);
    const sx = Math.min(Math.max(rect.x + rect.w / 2 - w / 2, wa.x + 4), wa.x + wa.width - w - 4);
    const sy = Math.min(Math.max(rect.y + rect.h / 2 - h / 2, wa.y + 4), wa.y + wa.height - h - 4);
    petWindow.setBounds({ x: Math.round(sx), y: Math.round(sy), width: Math.round(w), height: Math.round(h) });
  } else {
    petWindow.setBounds({ width: 150, height: 170 });
  }
  return { ok: true, bgDark };
});

// Alt+N toggle 在全局快捷键里直接走 toggle-full-ui（panel:toggle-mini 无人调用已移除）

// ---- 模式切换：normal 普通窗口 / wallpaper 贴壁纸 ----
let lastPanelRect = null; // 当前面板位置（DIP），renderer 主动拉取
ipcMain.handle('panel-rect:get', () => lastPanelRect);

function applyMode(mode) {
  if (!mainWindow || mainWindow.isDestroyed()) return;
  if (mode === 'wallpaper') {
    wallpaperMode = true;
    const disp = screen.getPrimaryDisplay();
    const sf = disp.scaleFactor || 1;
    const b = disp.bounds;
    // 就地融合：保持用户拖放的位置和尺寸，不跳转、不嵌入桌面层（嵌入层会变黑）
    const cur = mainWindow.getBounds();
    wallpaper.detachFromDesktop(mainWindow);
    mainWindow.setAlwaysOnTop(false);
    mainWindow.show();
    // 面板当前位置（DIP）：渲染层用它对齐壁纸区域，实现「就地融入壁纸」
    lastPanelRect = {
      x: cur.x, y: cur.y, w: cur.width, h: cur.height,
      screenW: b.width, screenH: b.height
    };
  } else {
    lastPanelRect = null;
    wallpaperMode = false;
    wallpaper.detachFromDesktop(mainWindow);
    mainWindow.setAlwaysOnTop(false);
    if (mainWindow.getBounds().width < 500) mainWindow.setBounds({ width: 900, height: 620 });
    mainWindow.show();
  }
  if (mainWindow && !mainWindow.isDestroyed()) {
    mainWindow.webContents.send('mode-changed', mode);
  }
}

function getWallpaperMode() { return wallpaperMode; }

app.on('window-all-closed', () => { /* 托盘常驻，不退出 */ });
app.on('before-quit', () => { try { globalShortcut.unregisterAll(); } catch {} });
app.on('before-quit', () => { quitting = true; });

// 错误落盘（调试用）
process.on('uncaughtException', (err) => {
  try {
    ensureDataDir();
    fs.appendFileSync(path.join(DATA_DIR, 'main-error.log'),
      `[${new Date().toISOString()}] ${err.stack || err.message}\n`, 'utf8');
  } catch { /* ignore */ }
});
