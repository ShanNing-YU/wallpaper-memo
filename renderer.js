// 渲染进程：待办备忘录（纯本地）
const $ = (s) => document.querySelector(s);
const searchBox = $('#searchBox');

// —— 鼠标穿透：贴桌面模式下，鼠标在空白处=直接点到桌面，在交互元素上=正常操作 ——
let lastClickThrough = null;
let ctPending = false;
document.addEventListener('mousemove', (e) => {
  if (!document.body.classList.contains('wallpaper-mode')) return;
  if (ctPending) return;              // rAF 节流：一帧最多算一次
  ctPending = true;
  requestAnimationFrame(() => {
    ctPending = false;
    const el = document.elementFromPoint(e.clientX, e.clientY);
    const interactive = el && el.closest('input, textarea, button, .todo-item, .side-tab, .tb-btn, .tb-mode, #suggestBar, ul, .todo-done-head');
    const want = !interactive;
    if (want !== lastClickThrough) {   // 状态没变不发 IPC
      lastClickThrough = want;
      window.api.setClickThrough(want);
    }
  });
}, { passive: true });
document.addEventListener('mouseleave', () => { window.api.setClickThrough(true); lastClickThrough = true; });

// —— 设置弹窗：开机自启 + 备份导出/导入 ——
// —— 标题栏溢出自检（启动+缩放时实测 DOM，写日志不靠目测）——
function checkTitlebarOverflow() {
  requestAnimationFrame(() => {
    const tb = $('#titlebar');
    if (!tb) return;
    if (tb.offsetParent === null || tb.clientWidth === 0) return;   // 隐藏状态（贴壁纸极简）不测，防 0/0 误报
    const overflow = tb.scrollWidth > tb.clientWidth + 1;
    console.log('[layout-check] titlebar scroll=' + tb.scrollWidth + ' client=' + tb.clientWidth + (overflow ? ' ❌ OVERFLOW' : ' ✅ OK') + ' @window ' + window.innerWidth);
  });
}
window.addEventListener('resize', checkTitlebarOverflow);
checkTitlebarOverflow();

$('#btnSettings').onclick = async () => {
  $('#settingsModal').hidden = false;
  const st = await window.api.loginItemGet();
  const btn = $('#btnLoginItem');
  const sync = (on) => {
    btn.textContent = on ? '已开启' : '已关闭';
    btn.style.background = on ? 'rgba(120,200,120,.3)' : 'rgba(255,255,255,.12)';
  };
  sync(st.openAtLogin);
  btn.onclick = async () => {
    const next = !(btn.dataset.on === '1');
    const after = await window.api.loginItemSet(next);
    btn.dataset.on = after.openAtLogin ? '1' : '0';
    sync(after.openAtLogin);
    toast(after.openAtLogin ? '已开启开机自启' : '已关闭开机自启');
  };
  btn.dataset.on = st.openAtLogin ? '1' : '0';
};
const opRange = $('#opacityRange');
  window.api.getSettings().then((s) => { opRange.value = s.opacity || 1; });
  opRange.oninput = async () => {
    window.api.setOpacity(parseFloat(opRange.value));
  };
  opRange.onchange = async () => {
    const s = await window.api.getSettings();
    s.opacity = parseFloat(opRange.value);
    await window.api.saveSettings(s);
    toast('透明度 ' + Math.round(s.opacity * 100) + '%');
  };
  $('#btnSettingsClose').onclick = () => { $('#settingsModal').hidden = true; };
$('#settingsModal').addEventListener('click', (e) => { if (e.target === $('#settingsModal')) $('#settingsModal').hidden = true; });
$('#btnExport').onclick = async () => {
  const res = await window.api.backupExport();
  if (res.ok) toast('备份已导出到：' + res.path);
};
$('#btnImport').onclick = async () => {
  const res = await window.api.backupImport();
  if (!res.ok && res.msg) toast(res.msg);
};

// —— 搜索：输入即过滤笔记+待办列表 ——
let searchDebounce = null;
searchBox.addEventListener('input', () => {
  clearTimeout(searchDebounce);
  searchDebounce = setTimeout(renderTodos, 150);
});
window.addEventListener('keydown', (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    searchBox.focus();
    searchBox.select();
  }
});

// —— 回收站：列表/恢复/彻底删除 ——

// —— 本周小结：新增/完成/未完成/过期 统计（周一起算）——
function weekStartTs() {
  const d = new Date();
  const offset = (d.getDay() + 6) % 7;   // 周一=0
  const ws = new Date(d);
  ws.setDate(d.getDate() - offset);
  ws.setHours(0, 0, 0, 0);
  return ws.getTime();
}
function computeWeekStats() {
  const alive = todos.filter(t => !t.deletedAt);
  const ws = weekStartTs();
  const now = Date.now();
  const added = alive.filter(t => t.createdAt >= ws).length;
  const doneThisWeek = alive.filter(t => t.status === 'done' && t.doneAt && t.doneAt >= ws);
  const undone = alive.filter(t => t.status === 'pending');
  const overdue = undone.filter(t => t.remindAt && t.remindAt < now);
  return { added, doneCount: doneThisWeek.length, undoneCount: undone.length, overdueCount: overdue.length, doneThisWeek, undone };
}
let weekBarSeq = 0;
let weekBarLast = '';
function renderWeekBar() {
  // 直接向主进程拉最新待办再算；序号防乱序（慢的旧响应不允许覆盖新响应）
  const seq = ++weekBarSeq;
  window.api.listTodos().then((latest) => {
    if (seq !== weekBarSeq || !Array.isArray(latest)) return;
    todos = latest;
    const s = computeWeekStats();
    const txt = `📊 本周：新增 ${s.added} · 完成 ${s.doneCount} · 未完成 ${s.undoneCount}` + (s.overdueCount ? `（${s.overdueCount} 条过期）` : '');
    if (txt !== weekBarLast) { weekBarLast = txt; $('#weekBar').textContent = txt; }
  }).catch(() => {});
}
// 静默对账：每 10s 拉一次最新数据，数字变了才更新（兜住所有漏刷路径：主进程写回/外部改文件）
setInterval(() => { try { renderWeekBar(); } catch {} }, 10000);
function openStatsModal() {
  const s = computeWeekStats();
  const rate = s.undoneCount + s.doneCount > 0 ? Math.round(s.doneCount / (s.undoneCount + s.doneCount) * 100) : 0;
  const fmtDay = (ts) => { const d = new Date(ts); return `${d.getMonth() + 1}/${d.getDate()}`; };
  let html = `<div>这周你添加了 <b>${s.added}</b> 件事，完成了 <b>${s.doneCount}</b> 件，还有 <b>${s.undoneCount}</b> 件没做完${s.overdueCount ? `（<span style="color:#e8a">其中 ${s.overdueCount} 件提醒时间已过</span>）` : ''}。</div>`;
  // 本周 7 天完成分布（只到今天）
  const days = [];
  const now = new Date();
  for (let i = 0; i < 7; i++) {
    const d = new Date(weekStartTs());
    d.setDate(d.getDate() + i);
    if (d > now) break;
    days.push(d);
  }
  const dayNames = ['一', '二', '三', '四', '五', '六', '日'];
  const rows = days.map((d, i) => {
    const ds = new Date(d); ds.setHours(0, 0, 0, 0);
    const de = ds.getTime() + 86400e3;
    const n = s.doneThisWeek.filter(t => t.doneAt >= ds.getTime() && t.doneAt < de).length;
    const label = i === days.length - 1 ? '今天' : `周${dayNames[d.getDay() === 0 ? 6 : d.getDay() - 1]}`;
    return `<div style="display:flex;justify-content:space-between"><span>${label}（${fmtDay(ds.getTime())}）</span><span>${n ? '✅ ' + n + ' 件' : '—'}</span></div>`;
  }).join('');
  html += `<div style="border-top:1px solid rgba(255,255,255,.1);padding-top:6px"><b>每天完成</b>${rows}</div>`;
  // 最近完成（最多 5 条）
  const recent = s.doneThisWeek.sort((a, b) => b.doneAt - a.doneAt).slice(0, 5);
  if (recent.length) {
    html += `<div style="border-top:1px solid rgba(255,255,255,.1);padding-top:6px"><b>最近完成</b>${recent.map(t => `<div style="opacity:.85">✅ ${escapeHtml(t.title)}</div>`).join('')}</div>`;
  }
  $('#statsBody').innerHTML = html;
  $('#statsModal').hidden = false;
}
$('#weekBar').onclick = openStatsModal;
$('#btnStatsClose').onclick = () => { $('#statsModal').hidden = true; };
$('#btnTrash').onclick = async () => { await renderTrash(); $('#trashModal').hidden = false; };
$('#btnTrashClose').onclick = () => { $('#trashModal').hidden = true; };
$('#trashModal').addEventListener('click', (e) => { if (e.target === $('#trashModal')) $('#trashModal').hidden = true; });
async function renderTrash() {
  const box = $('#trashList');
  box.innerHTML = '';
  const trash = await window.api.trashList();
  const items = [
    ...trash.notes.map(n => ({ kind: 'note', id: n.id, label: '📝 ' + (n.title || '无标题'), at: n.deletedAt })),
    ...trash.todos.map(t => ({ kind: 'todo', id: t.id, label: '✅ ' + (t.title || '无内容'), at: t.deletedAt }))
  ].sort((a, b) => b.at - a.at);
  if (!items.length) { box.innerHTML = '<div style="opacity:.5;font-size:12px">回收站是空的</div>'; return; }
  for (const it of items) {
    const row = document.createElement('div');
    row.style.cssText = 'display:flex;justify-content:space-between;align-items:center;gap:8px;padding:6px 8px;border-radius:8px;background:var(--faint-fill,rgba(255,255,255,.06))';
    const name = document.createElement('span');
    name.style.cssText = 'flex:1;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:12px';
    const days = Math.floor((Date.now() - it.at) / 86400000);
    name.textContent = `${it.label}（${days} 天前删）`;
    const btnRestore = document.createElement('button');
    btnRestore.textContent = '恢复';
    btnRestore.style.cssText = 'background:rgba(255,255,255,.14);border:none;border-radius:6px;color:var(--fg);padding:3px 10px;cursor:pointer;font-size:12px';
    btnRestore.onclick = async () => { await window.api.trashRestore(it.kind, it.id); await renderTrash(); todos = await window.api.listTodos(); renderTodos(); };
    const btnPurge = document.createElement('button');
    btnPurge.textContent = '彻底删除';
    btnPurge.style.cssText = 'background:rgba(220,80,80,.25);border:none;border-radius:6px;color:var(--fg);padding:3px 10px;cursor:pointer;font-size:12px';
    btnPurge.onclick = async () => { await window.api.trashPurge(it.kind, it.id); await renderTrash(); };
    row.appendChild(name); row.appendChild(btnRestore); row.appendChild(btnPurge);
    box.appendChild(row);
  }
}

// 窗口控制
$('#btnMin').onclick = () => window.api.minimize();
$('#btnHide').onclick = () => window.api.hideToTray();
$('#btnClose').onclick = () => window.api.hideToTray();

// ================= Phase 3: 触发系统（实时匹配 + 勾选建议 + 规则管理） =================
let rules = [];
const suggestBar = $('#suggestBar');
const matchedShown = new Set(); // 已展示过建议的 (noteId+ruleId)，勾选或换内容前不重复刷

function fmtDue(due) {
  const d = new Date(due);
  const pad = (n) => String(n).padStart(2, '0');
  return `${d.getMonth() + 1}/${d.getDate()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function escapeHtml(s) { return String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c])); }
function toast(msg, ms = 2600) {
  const t = $('#toast');
  t.textContent = msg;
  t.hidden = false;
  clearTimeout(toast._tm);
  toast._tm = setTimeout(() => { t.hidden = true; }, ms);
}

// 输入实时匹配 → 浮出建议条
let rulesScanTimer = null;
todoInput.addEventListener('input', () => { clearTimeout(rulesScanTimer); rulesScanTimer = setTimeout(scanSuggestionsTodo, 350); });

async function scanSuggestionsTodo() {
  const text = todoInput.value;
  const hits = window.Matcher.matchRules(text, rules);
  const fresh = hits.filter(h => !matchedShown.has('todo:' + h.rule.id));
  if (!fresh.length) { if (!suggestBar.dataset.pinned) suggestBar.hidden = true; return; }
  suggestBar.innerHTML = '';
  const label = document.createElement('span');
  label.className = 'suggest-title';
  label.textContent = '生成待办：';
  suggestBar.appendChild(label);
  for (const h of fresh) {
    const item = document.createElement('span');
    item.className = 'suggest-item';
    const nItems = (h.rule.items || []).length;
    item.textContent = `☐ ${h.rule.title}（${h.hit.join('/')}）${nItems ? ` 带出${nItems}项` : ''}`;
    item.title = '点击确认 → 加入待办清单';
    item.onclick = async () => {
      const todo = {
        id: 'td' + Date.now().toString(36),
        title: h.rule.title,
        noteId: null,
        subitems: h.rule.items || [],
        createdAt: Date.now(),
        remindAt: null, remindFiredAt: null, doneAt: null,
        status: 'pending'
      };
      todos = await window.api.saveTodo(todo);
      matchedShown.add('todo:' + h.rule.id);
      item.classList.add('checked');
      item.textContent = `☑ ${h.rule.title} → 已加入待办${nItems ? `（含${nItems}项清单）` : ''}`;
      toast(`「${h.rule.title}」已加入待办，去设提醒时间`);
      updateTodoBadge();
      todoInput.value = '';
      setTimeout(() => { item.remove(); if (!suggestBar.children.length) suggestBar.hidden = true; }, 2500);
    };
    suggestBar.appendChild(item);
  }
  suggestBar.hidden = false;
}

// 提醒到点（待办驱动）
window.api.onReminderFire(({ todo }) => {
  console.log('[reminder-fire] todo=' + (todo && todo.title) + ' id=' + (todo && todo.id));
  toast(`🐾 到点啦：${todo ? todo.title : '提醒'}`, 5000);
  renderTodos();
  updateTodoBadge();
});

// ================= Phase 4.6: 待办系统（创建/提醒/完成三时间戳） =================
let todos = [];
const todoListEl = $('#todoList');
const todoDoneListEl = $('#todoDoneList');

function fmtTs(ts) {
  if (!ts) return '';
  const d = new Date(ts);
  const pad = (n) => String(n).padStart(2, '0');
  return `${d.getMonth() + 1}/${d.getDate()} ${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function updateTodoBadge() {
  const n = todos.filter(t => t.status === 'pending').length;
  const badge = $('#todoBadge');
  badge.textContent = n || '';
  badge.hidden = !n;
}

function renderTodos() {
  todoListEl.innerHTML = '';
  todoDoneListEl.innerHTML = '';
  try { renderWeekBar(); } catch {}
  try { updateTodoBadge(); } catch {}
  const q = (searchBox && searchBox.value || '').trim().toLowerCase();
  const inScope = (t) => !q || (t.title || '').toLowerCase().includes(q);
  const pendingAll = todos.filter(t => t.status === 'pending' && inScope(t));
  const pending = [...pendingAll.filter(t => t.pin), ...pendingAll.filter(t => !t.pin)];  // 置顶优先
  const done = todos.filter(t => t.status === 'done' && inScope(t));
  for (const t of pending) todoListEl.appendChild(buildTodoItem(t, false));
  for (const t of done) todoDoneListEl.appendChild(buildTodoItem(t, true));
  $('#doneHead').textContent = `已完成 (${done.length}) ▾`;
  updateTodoBadge();
}

function buildTodoItem(t, isDone) {
  const li = document.createElement('li');
  li.className = 'todo-item' + (isDone ? ' done' : '');
  const row = document.createElement('div'); row.className = 't-row';
  const check = document.createElement('span'); check.className = 't-check'; check.textContent = '✓';
  check.title = isDone ? '取消完成' : '标记完成';
  check.onclick = async () => {
    t.status = isDone ? 'pending' : 'done';
    t.doneAt = isDone ? null : Date.now();
    todos = await window.api.saveTodo(t);
    renderTodos();
  };
  const title = document.createElement('span'); title.className = 't-title'; title.textContent = t.title + ((t.subitems && t.subitems.length) ? `（${t.subitems.length}项）` : '');
  title.title = (t.subitems && t.subitems.length) ? ('清单：' + t.subitems.join('、')) : '点击打开关联笔记';
  title.style.cursor = 'pointer';

  const del = document.createElement('span'); del.className = 't-del'; del.textContent = '✕';
  del.onclick = async () => { todos = await window.api.deleteTodo(t.id); renderTodos(); };
  row.append(check, title, del);
  li.appendChild(row);

  // 时间戳行：创建 | 提醒(可设) | 提醒过 | 完成
  const time = document.createElement('div'); time.className = 't-time';
  const created = document.createElement('span');
  created.textContent = `建 ${fmtTs(t.createdAt)}`;
  time.appendChild(created);
  if (t.status === 'pending') {
    const remind = document.createElement('span');
    remind.className = 'remind';
    remind.textContent = t.remindAt ? `提 ${fmtTs(t.remindAt)}` : '+ 设提醒';
    remind.title = '点击设置/修改提醒时间';
    remind.onclick = () => editRemind(t, remind);
    time.appendChild(remind);
    if (t.remindFiredAt) {
      const fired = document.createElement('span'); fired.className = 'fired';
      fired.textContent = `已提醒 ${fmtTs(t.remindFiredAt)}`;
      time.appendChild(fired);
    }
  } else {
    const doneTs = document.createElement('span');
    doneTs.textContent = `完 ${fmtTs(t.doneAt)}`;
    time.appendChild(doneTs);
  }
  // 置顶按钮（hover 显示；已置顶常显）
  if (!isDone) {
    const pin = document.createElement('span');
    pin.className = 't-pin' + (t.pin ? ' pinned' : '');
    pin.textContent = '📌';
    pin.title = t.pin ? '取消置顶' : '置顶（排到最上面）';
    pin.onclick = async (e) => {
      e.stopPropagation();
      t.pin = !t.pin;
      todos = await window.api.saveTodo(t);
      renderTodos();
      toast(t.pin ? '已置顶' : '已取消置顶');
    };
    li.appendChild(pin);
    // 删除按钮（→回收站 30 天可找回）
    const del = document.createElement('span');
    del.className = 't-pin t-del';
    del.textContent = '✕';
    del.title = '删除（30 天内可在回收站找回）';
    del.onclick = async (e) => {
      e.stopPropagation();
      todos = await window.api.deleteTodo(t.id);
      renderTodos();
      toast('已删除，30 天内可在回收站找回');
    };
    li.appendChild(del);
    // 拖拽排序
    li.draggable = true;
    li.ondragstart = (e) => { dragTodoId = t.id; li.classList.add('dragging'); e.dataTransfer.effectAllowed = 'move'; };
    li.ondragend = () => { li.classList.remove('dragging'); };
    li.ondragover = (e) => e.preventDefault();
    li.ondrop = async (e) => {
      e.preventDefault();
      if (!dragTodoId || dragTodoId === t.id) return;
      const from = todos.findIndex(x => x.id === dragTodoId);
      let to = todos.findIndex(x => x.id === t.id);
      if (from < 0 || to < 0) return;
      const [moved] = todos.splice(from, 1);
      to = todos.findIndex(x => x.id === t.id);  // 删除后重算
      if (t.pin && !moved.pin) to += 1;          // 拖到置顶项后面
      todos.splice(to, 0, moved);
      todos = await window.api.reorderTodos(todos);
      dragTodoId = null;
      renderTodos();
    };
  }
  li.appendChild(time);
  return li;
}

let dragTodoId = null;

function editRemind(t, el) {
  // 快捷时间面板 + 自定义兜底（点选择比手输不易错）
  const panel = document.createElement('div');
  panel.style.cssText = 'display:flex;flex-wrap:wrap;gap:4px;padding:4px 0 2px 22px;';
  const mk = (label, ts) => {
    const b = document.createElement('button');
    b.textContent = label;
    b.style.cssText = 'font-size:10px;padding:3px 8px;border-radius:6px;border:1px solid rgba(127,184,255,.35);background:rgba(127,184,255,.12);color:var(--fg);cursor:pointer;';
    b.onclick = async () => {
      t.remindAt = ts;
      t.remindFiredAt = null;
      todos = await window.api.saveTodo(t);
      renderTodos();
      toast(ts ? `提醒已设：${fmtTs(ts)}` : '提醒已清除');
    };
    return b;
  };
  const now = Date.now();
  const tomorrow9 = new Date(); tomorrow9.setDate(tomorrow9.getDate() + 1); tomorrow9.setHours(9, 0, 0, 0);
  const tomorrow14 = new Date(); tomorrow14.setDate(tomorrow14.getDate() + 1); tomorrow14.setHours(14, 0, 0, 0);
  panel.append(
    mk('5分钟后', now + 5 * 60e3),
    mk('30分钟后', now + 30 * 60e3),
    mk('1小时后', now + 60 * 60e3),
    mk('明天 09:00', tomorrow9.getTime()),
    mk('明天 14:00', tomorrow14.getTime()),
    mk('自定义…', '__custom__'),
  );
  if (t.remindAt) panel.append(mk('清除提醒', null));
  // 重复提醒：点击循环切换 不重复→每天→每周→工作日
  const REP_LABELS = { '': '🔁 不重复', daily: '🔁 每天', weekly: '🔁 每周', weekdays: '🔁 工作日' };
  const repOrder = ['', 'daily', 'weekly', 'weekdays'];
  const repBtn = document.createElement('button');
  repBtn.textContent = REP_LABELS[t.repeat || ''];
  repBtn.title = '点击切换重复方式：到点提醒后自动顺延到下一个周期';
  repBtn.style.cssText = 'font-size:10px;padding:3px 8px;border-radius:6px;border:1px solid rgba(160,200,160,.35);background:rgba(160,200,160,.12);color:var(--fg);cursor:pointer;';
  repBtn.onclick = async () => {
    const cur = repOrder.indexOf(t.repeat || '');
    t.repeat = repOrder[(cur + 1) % repOrder.length];
    if (!t.repeat) delete t.repeat;
    todos = await window.api.saveTodo(t);
    renderTodos();
    toast(`重复方式：${REP_LABELS[t.repeat || ''].slice(2)}${t.repeat ? '（提醒后自动顺延）' : ''}`);
  };
  panel.append(repBtn);
  const skip = document.createElement('button');
  skip.textContent = '暂不设置';
  skip.style.cssText = 'font-size:10px;padding:3px 8px;border-radius:6px;border:1px solid rgba(160,160,160,.3);background:transparent;color:var(--fg);opacity:.7;cursor:pointer;';
  skip.onclick = () => { panel.replaceWith(el); renderTodos(); };
  panel.append(skip);
  el.replaceWith(panel);
  // 自定义 → 换成 datetime-local 选择器（原生日历选择，不易输错格式）
  panel.querySelectorAll('button').forEach(b => {
    if (b.textContent === '自定义…') b.onclick = () => {
      const input = document.createElement('input');
      input.type = 'datetime-local';
      input.style.cssText = 'font-size:10px;background:rgba(0,0,0,.3);color:var(--fg);border:1px solid var(--accent);border-radius:4px;padding:1px 3px;';
      if (t.remindAt) {
        const d = new Date(t.remindAt);
        const pad = (n) => String(n).padStart(2, '0');
        input.value = `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
      }
      panel.replaceWith(input);
      input.focus();
      const commit = async () => {
        const v = input.value ? new Date(input.value).getTime() : null;
        t.remindAt = v;
        t.remindFiredAt = null;
        todos = await window.api.saveTodo(t);
        renderTodos();
        toast(v ? `提醒已设：${fmtTs(v)}` : '提醒已清除');
      };
      input.addEventListener('change', commit);
      input.addEventListener('blur', () => { if (document.body.contains(input)) commit(); });
    };
  });
}

// —— 自然语言时间识别：「明天 15:00 交周报」→ 标题「交周报」+ 提醒明天 15:00 ——
function parseNaturalTime(text) {
  let day = null, hour = null, minute = 0;
  if (/今天|今晚/.test(text)) day = 0;
  else if (/明天|明早/.test(text)) day = 1;
  else if (/后天/.test(text)) day = 2;
  else {
    const map = { '日': 0, '天': 0, '一': 1, '二': 2, '三': 3, '四': 4, '五': 5, '六': 6 };
    const cur = new Date().getDay();
    const wdNext = text.match(/下(?:周|星期)([一二三四五六日天])/);
    if (wdNext) {
      day = ((map[wdNext[1]] - cur + 7) % 7) + 7;  // 下周X=下周的同一天
    } else {
      const wd = text.match(/(?:周|星期)([一二三四五六日天])/);
      if (wd) day = (map[wd[1]] - cur + 7) % 7 || 7;  // 今天是周X则推到下周X
    }
  }
  const hm = text.match(/(\d{1,2})[:：]\s*(\d{1,2})/);
  if (hm) { hour = +hm[1]; minute = +hm[2]; }
  else {
    const hd = text.match(/(\d{1,2})点半/); if (hd) { hour = +hd[1]; minute = 30; }
    else { const h = text.match(/(\d{1,2})点/); if (h) hour = +h[1]; }
  }
  if (hour !== null && /下午|晚上/.test(text) && hour < 12) hour += 12;
  if (day === null && hour === null) return null;
  const d = new Date();
  if (day !== null) d.setDate(d.getDate() + day);
  if (hour !== null) {
    d.setHours(hour, minute, 0, 0);
    if (d.getTime() <= Date.now()) d.setDate(d.getDate() + 1);  // 时间已过→顺延明天
  } else {
    d.setHours(9, 0, 0, 0);
    if (d.getTime() <= Date.now()) d.setDate(d.getDate() + 1);
  }
  const title = text
    .replace(/(今天|今晚|明天|明早|后天|下?(?:周|星期)[一二三四五六日天]|早上|上午|下午|晚上|凌晨)/g, '')
    .replace(/\d{1,2}[:：]\d{1,2}/g, '')
    .replace(/\d{1,2}点半/g, '')
    .replace(/\d{1,2}点/g, '')
    .replace(/^[，,。\s]+|[，,。\s]+$/g, '').trim() || text.trim();
  return { title, remindAt: d.getTime() };
}

$('#todoInput').addEventListener('keydown', async (e) => {
  if (e.key !== 'Enter') return;
  const rawText = $('#todoInput').value.trim();
  if (!rawText) return;
  const parsed = parseNaturalTime(rawText);
  const title = parsed ? parsed.title : rawText;
  const todo = { id: 'td' + Date.now().toString(36), title, noteId: null, createdAt: Date.now(), remindAt: parsed ? parsed.remindAt : null, remindFiredAt: null, doneAt: null, status: 'pending' };
  todos = await window.api.saveTodo(todo);
  $('#todoInput').value = '';
  renderTodos();
  // 添加后立刻引导设提醒：自动展开快捷时间面板（含「暂不设置」跳过）
  if (parsed) {
    renderTodos();
    const d = new Date(parsed.remindAt);
    const pad = (n) => String(n).padStart(2, '0');
    toast(`已添加「${title}」，提醒已设：${d.getMonth() + 1}/${d.getDate()} ${pad(d.getHours())}:${pad(d.getMinutes())}`);
    return;
  }
  setTimeout(() => {
    const saved = todos.find(x => x.id === todo.id);
    if (!saved) return;
    const item = [...document.querySelectorAll('.todo-item')].find(li => li.textContent.includes(title));
    const remind = item && item.querySelector('.remind');
    if (remind) { remind.scrollIntoView({ block: 'nearest' }); editRemind(saved, remind); }
  }, 60);
});

// tab 切换
function switchTab(tab) {
  document.querySelectorAll('.side-tab').forEach(b => b.classList.toggle('active', b.dataset.tab === tab));
  if (tab === 'todos') renderTodos();
}
document.querySelectorAll('.side-tab').forEach(b => b.onclick = () => switchTab(b.dataset.tab));

// ---- 规则管理面板 ----
const rulesModal = $('#rulesModal');
const ruleListEl = $('#ruleList');
$('#btnRules').onclick = async () => { rules = await window.api.listRules(); renderRules(); rulesModal.hidden = false; };
$('#btnRulesClose').onclick = () => { rulesModal.hidden = true; };
rulesModal.addEventListener('click', (e) => { if (e.target === rulesModal) rulesModal.hidden = true; });

let editingRuleId = null;   // 正在编辑的规则 id（null=新增模式）
function renderRules() {
  ruleListEl.innerHTML = '';
  for (const r of rules) {
    const li = document.createElement('li');
    li.style.cursor = 'pointer';
    li.title = '点击修改这条规则（触发词/清单内容）';
    const rt = document.createElement('span'); rt.className = 'rt'; rt.textContent = r.title;
    const rk = document.createElement('span'); rk.className = 'rk'; rk.textContent = (r.keywords || []).join(' / ') + (r.items && r.items.length ? `（连带 ${r.items.length} 项）` : '');
    const del = document.createElement('span'); del.className = 'del'; del.textContent = '✕';
    del.onclick = async (e) => { e.stopPropagation(); rules = await window.api.deleteRule(r.id); if (editingRuleId === r.id) editingRuleId = null; renderRules(); };
    li.onclick = () => {
      editingRuleId = r.id;
      document.querySelector('#ruleTitle').value = r.title;
      document.querySelector('#ruleKeywords').value = (r.keywords || []).join(',');
      document.querySelector('#ruleItems').value = (r.items || []).join('\n');
      document.querySelector('#btnRuleAdd').textContent = '💾 保存修改';
      toast('已载入「' + r.title + '」，改完点保存');
    };
    li.append(rt, rk, del);
    ruleListEl.appendChild(li);
  }
  if (!rules.length) {
    const li = document.createElement('li');
    li.textContent = '还没有规则，在下面添加一条试试';
    li.style.color = 'var(--fg-dim)';
    ruleListEl.appendChild(li);
  }
}

$('#btnRuleAdd').onclick = async () => {
  const title = $('#ruleTitle').value.trim();
  const kws = $('#ruleKeywords').value.split(/[,，]/).map(s => s.trim()).filter(Boolean);
  if (!title || !kws.length) { toast('事项名和至少一个触发词都要填'); return; }
  const items = $('#ruleItems').value.split(/\n/).map(s => s.trim()).filter(Boolean);
  const rule = editingRuleId
    ? { id: editingRuleId, title, keywords: kws, items, enabled: true }
    : { id: 'r' + Date.now().toString(36), title, keywords: kws, items, enabled: true };
  rules = await window.api.saveRule(rule);
  $('#ruleTitle').value = ''; $('#ruleKeywords').value = ''; $('#ruleItems').value = '';
  editingRuleId = null;
  $('#btnRuleAdd').textContent = '＋ 添加规则';
  renderRules();
  toast(`规则「${title}」已${editingRuleId !== null ? '更新' : '添加'}`.replace('已更新', '已更新'));
};

// 宠物皮肤切换（像素猫为默认帧动画皮肤）
$('#skinRow').addEventListener('click', async (e) => {
  const img = e.target.closest('img[data-skin]');
  if (!img) return;
  await window.api.petSetSkin(img.dataset.skin);
  document.querySelectorAll('#skinRow img').forEach(i => i.classList.toggle('picked', i === img));
  toast('宠物已换成：' + img.title);
});
(async () => {
  const cur = await window.api.petGetSkin();
  document.querySelectorAll('#skinRow img').forEach(i => i.classList.toggle('picked', i.dataset.skin === cur));
})();

// 提醒弹出位置框选（确认后主进程当场试演一次）
$('#btnPickRegion').onclick = () => {
  rulesModal.hidden = true;
  window.api.pickRegion();
};
window.api.onRegionSaved((r) => {
  rulesModal.hidden = false;
  toast('位置已保存，猫马上在那里试演一次');
});
// 测试提醒按钮（测试期用）
$('#btnTestAlert').onclick = () => window.api.testAlert();

// ================= Phase 2: 壁纸融合（自动匹配色系和透明度） =================
const btnMode = $('#btnMode');

// k-means 提主色（在 32x32 缩略图上）
function kmeansMainColor(data, k = 5, iters = 8) {
  const px = [];
  for (let i = 0; i < data.length; i += 4) {
    if (data[i + 3] < 125) continue; // 跳过透明
    px.push([data[i], data[i + 1], data[i + 2]]);
  }
  if (!px.length) return { r: 30, g: 34, b: 44 };
  // 初始中心：均匀取样
  let centers = Array.from({ length: k }, (_, i) => px[Math.floor(px.length * (i + 0.5) / k)].slice());
  let assign = new Array(px.length).fill(0);
  for (let it = 0; it < iters; it++) {
    for (let i = 0; i < px.length; i++) {
      let best = 0, bd = Infinity;
      for (let c = 0; c < k; c++) {
        const d = (px[i][0] - centers[c][0]) ** 2 + (px[i][1] - centers[c][1]) ** 2 + (px[i][2] - centers[c][2]) ** 2;
        if (d < bd) { bd = d; best = c; }
      }
      assign[i] = best;
    }
    const sums = Array.from({ length: k }, () => [0, 0, 0, 0]);
    for (let i = 0; i < px.length; i++) {
      const a = assign[i];
      sums[a][0] += px[i][0]; sums[a][1] += px[i][1]; sums[a][2] += px[i][2]; sums[a][3]++;
    }
    for (let c = 0; c < k; c++) {
      if (sums[c][3] > 0) centers[c] = [sums[c][0] / sums[c][3], sums[c][1] / sums[c][3], sums[c][2] / sums[c][3]];
    }
  }
  // 取最大簇
  const counts = new Array(k).fill(0);
  assign.forEach(a => counts[a]++);
  const best = counts.indexOf(Math.max(...counts));
  return { r: Math.round(centers[best][0]), g: Math.round(centers[best][1]), b: Math.round(centers[best][2]) };
}

function rgbToHsl(r, g, b) {
  r /= 255; g /= 255; b /= 255;
  const max = Math.max(r, g, b), min = Math.min(r, g, b);
  let h = 0, s = 0;
  const l = (max + min) / 2;
  if (max !== min) {
    const d = max - min;
    s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
    if (max === r) h = ((g - b) / d + (g < b ? 6 : 0));
    else if (max === g) h = (b - r) / d + 2;
    else h = (r - g) / d + 4;
    h /= 6;
  }
  return { h: h * 360, s, l };
}

async function applyWallpaperTheme(imgObj) {
  if (!imgObj || !imgObj.dataUrl) return;
  try {
    const img = new Image();
    img.src = imgObj.dataUrl;
    await img.decode();
    const c = new OffscreenCanvas(32, 32);
    const ctx = c.getContext('2d', { willReadFrequently: true });
    ctx.drawImage(img, 0, 0, 32, 32);
    const data = ctx.getImageData(0, 0, 32, 32).data;
    const { r, g, b } = kmeansMainColor(data);
    const { h, s, l } = rgbToHsl(r, g, b);
    // 壁纸主色 → 备忘录底色：保色相、降饱和、亮度适配
    const newL = l < 0.5 ? Math.min(0.22, l + 0.12) : 0.16;      // 暗壁纸提亮一点，亮壁纸压暗
    const newS = Math.max(0.12, Math.min(0.45, s * 0.75));        // 降饱和保文字可读
    // 贴壁纸模式=薄着色（底下是壁纸区域的模糊图，透出壁纸纹理），普通模式=半透明透壁纸
    const isWpMode = document.body.classList.contains('wallpaper-mode');
    const alpha = isWpMode ? 0.22 : 0.52 + (1 - newL) * 0.18;
    const hsl2rgb = (hh, ss, ll) => {
      const C = (1 - Math.abs(2 * ll - 1)) * ss;
      const X = C * (1 - Math.abs(((hh / 60) % 2) - 1));
      const m = ll - C / 2;
      let rgb = [0, 0, 0];
      if (hh < 60) rgb = [C, X, 0]; else if (hh < 120) rgb = [X, C, 0];
      else if (hh < 180) rgb = [0, C, X]; else if (hh < 240) rgb = [0, X, C];
      else if (hh < 300) rgb = [X, 0, C]; else rgb = [C, 0, X];
      return rgb.map(v => Math.round((v + m) * 255));
    };
    const [rr, gg, bb] = hsl2rgb(h, newS, newL);
    const root = document.documentElement.style;
    root.setProperty('--bg', `rgba(${rr}, ${gg}, ${bb}, ${alpha.toFixed(2)})`);
    root.setProperty('--bg2', `rgba(${Math.round(rr * 0.82)}, ${Math.round(gg * 0.82)}, ${Math.round(bb * 0.82)}, ${Math.min(1, alpha + 0.05).toFixed(2)})`);
    root.setProperty('--accent', `hsl(${Math.round(h)}, 70%, 68%)`);
    toast('已匹配壁纸配色');
  } catch (err) { toast('配色失败: ' + (err.message || err)); }
}

// 模式切换
btnMode.onclick = async () => {
  const cur = await window.api.getMode();
  const next = cur === 'wallpaper' ? 'normal' : 'wallpaper';
  await window.api.setMode(next);
  updateModeBtn(next);
};
function updateModeBtn(mode) {
  btnMode.innerHTML = mode === 'wallpaper' ? '🪟<span class="label"> 普通窗口</span>' : '📌<span class="label"> 贴壁纸</span>';
  btnMode.classList.toggle('wallpaper-on', mode === 'wallpaper');
  document.body.classList.toggle('wallpaper-mode', mode === 'wallpaper');
  // 贴壁纸模式默认 mini（只留待办+输入），Alt+N 切换完整功能
  if (mode === 'wallpaper') document.body.classList.add('mini-mode');
  else document.body.classList.remove('mini-mode');
  // 模式切换后重算配色（alpha 策略不同）
  window.api.getWallpaperImage().then(applyWallpaperTheme);
}

// Alt+N：贴壁纸面板 mini ↔ 完整功能
window.api.onToggleFullUi(() => {
  console.log('[toggle-ui] received, wallpaper-mode =', document.body.classList.contains('wallpaper-mode'));
  if (!document.body.classList.contains('wallpaper-mode')) { toast('快捷键在贴壁纸模式下生效'); return; }
  const toFull = document.body.classList.toggle('mini-mode') === false;
  if (toFull) switchTab('todos');
  else switchTab('todos');
  toast(toFull ? '完整功能已展开（Alt+N 收起）' : '已收起，只显示待办（Alt+N 展开）');
});
window.api.onModeChanged(updateModeBtn);
window.api.onWallpaperChanged(applyWallpaperTheme);

// 贴壁纸模式：面板背景 = 壁纸对应区域的模糊暗化版（视觉上与壁纸无缝延续）
async function applyPanelBg() {
  try {
    const rect = await window.api.getPanelRect();
    let el = document.getElementById('wpBg');
    if (!rect) { if (el) el.style.display = 'none'; return; }
    const wp = await window.api.getWallpaperImage();
    if (!wp || !wp.dataUrl) return;
    if (!el) { el = document.createElement('div'); el.id = 'wpBg'; document.body.appendChild(el); }
    el.style.backgroundImage = `url(${wp.dataUrl})`;
    // 壁纸按整个屏幕尺寸铺，面板截取自己在屏幕中的那块区域
    // 普通透明窗口下壁纸直接透过窗口显示（真实无缝），wpBg 图层不再需要
    el.style.display = 'none';
    // 文字明暗自适应：采样面板区域的壁纸平均亮度
    const img2 = new Image();
    img2.onload = () => {
      try {
        const cv = document.createElement('canvas');
        cv.width = 64;
        cv.height = Math.max(8, Math.round(64 * rect.h / Math.max(1, rect.w)));
        const ctx = cv.getContext('2d');
        ctx.drawImage(img2, 0, 0, cv.width, cv.height);
        const sx = Math.max(0, Math.min(cv.width - 1, Math.round(rect.x / rect.screenW * cv.width)));
        const sy = Math.max(0, Math.min(cv.height - 1, Math.round(rect.y / rect.screenH * cv.height)));
        const sw2 = Math.max(1, Math.round(rect.w / rect.screenW * cv.width));
        const sh2 = Math.max(1, Math.round(rect.h / rect.screenH * cv.height));
        const d = ctx.getImageData(sx, sy, sw2, sh2).data;
        let lum = 0;
        for (let i = 0; i < d.length; i += 4) lum += 0.299 * d[i] + 0.587 * d[i + 1] + 0.114 * d[i + 2];
        const light = (lum / (d.length / 4)) / 255 > 0.45;
        document.body.classList.toggle('light-bg', light);
        document.body.classList.toggle('dark-bg', !light);
        console.log('[wpBg] luminance =', (lum / (d.length / 4) / 255).toFixed(2), light ? 'light' : 'dark');
      } catch (e) { console.log('[wpBg] lum failed: ' + e.message); }
    };
    img2.src = wp.dataUrl;
    console.log('[wpBg] applied at', Math.round(rect.x), Math.round(rect.y), 'size', Math.round(rect.screenW), Math.round(rect.screenH));
  } catch (err) { console.log('[wpBg] failed: ' + (err.message || err)); }
}
window.api.onModeChanged(() => setTimeout(applyPanelBg, 1200)); // 模式切换等 applyMode 落定后再拉

// 初始化
(async () => {
  // 壁纸配色（异步，不阻塞笔记加载）
  window.api.getWallpaperImage().then(applyWallpaperTheme);
  const mode = await window.api.getMode();
  updateModeBtn(mode);
  setTimeout(applyPanelBg, 1500); // 面板就位后拉一次壁纸背景

  try {
    const [rulesRes, todosRes, recs] = await Promise.all([
      window.api.listRules(),
      window.api.listTodos(),
      window.api.recoveryEvents().catch(() => [])
    ]);
    rules = rulesRes; todos = todosRes;
    updateTodoBadge();
    renderTodos();
    if (recs && recs.length) toast('检测到数据文件异常，已自动从备份恢复', 6000);
  } catch (err) { console.error('[init] 数据加载失败:', err); toast('数据加载失败，请重启应用'); }
})();

// ---- 键盘：Esc 逐层关闭弹窗（设置/统计/回收站/规则） ----
document.addEventListener('keydown', (e) => {
  if (e.key !== 'Escape' || e.isComposing) return;
  const open = [...document.querySelectorAll('#settingsModal, #statsModal, #trashModal, #rulesModal')]
    .filter(m => !m.hidden)
    .sort((a, b) => (+b.style.zIndex || 0) - (+a.style.zIndex || 0));
  if (open.length) { open[0].hidden = true; e.preventDefault(); return; }
  // 无弹窗时 Esc = 收起输入框焦点
  if (document.activeElement && document.activeElement.blur) document.activeElement.blur();
});
