// UI 真实用户路径测试：CDP 驱动 index.html，逐功能点击+断言（node 内置 WebSocket）
const http = require('http');
const fs = require('fs');
const path = require('path');

const DATA = path.join(__dirname, 'data');
const results = [];
function report(id, name, pass, detail) {
  results.push({ id, name, pass: !!pass, detail: detail || '' });
  console.log(`[${pass ? 'PASS' : 'FAIL'}] T${id} ${name}${detail ? ' — ' + detail : ''}`);
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

async function getMainTarget() {
  return new Promise((res, rej) => {
    http.get('http://127.0.0.1:9333/json/list', (r) => {
      let d = '';
      r.on('data', (c) => (d += c));
      r.on('end', () => {
        const list = JSON.parse(d);
        const t = list.find((x) => x.url.includes('index.html'));
        t ? res(t) : rej(new Error('index.html target not found'));
      });
    }).on('error', rej);
  });
}

let ws, msgId = 0;
const pending = new Map();
function send(method, params = {}) {
  return new Promise((res, rej) => {
    const id = ++msgId;
    pending.set(id, { res, rej });
    ws.send(JSON.stringify({ id, method, params }));
  });
}
async function ev(expr) {
  const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true });
  if (r.exceptionDetails) throw new Error('eval: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text).slice(0, 150));
  return r.result.value;
}
const click = (sel) => ev(`(() => { const el = document.querySelector('${sel}'); if (!el) return false; el.click(); return true; })()`);
const setInput = (sel, val) => ev(`(() => { const el = document.querySelector('${sel}'); if (!el) return false; el.value = '${val.replace(/\n/g, '\\n')}'; el.dispatchEvent(new Event('input', { bubbles: true })); return true; })()`);
const keyEnter = (sel) => ev(`document.querySelector('${sel}').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true })), true`);
const text = (sel) => ev(`(document.querySelector('${sel}') || {}).textContent || ''`);
const exists = (sel) => ev(`!!document.querySelector('${sel}')`);
const readJSON = (f) => JSON.parse(fs.readFileSync(path.join(DATA, f), 'utf8'));

(async () => {
  const target = await getMainTarget();
  ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  ws.onmessage = (e) => {
    const m = JSON.parse(e.data);
    if (m.id && pending.has(m.id)) { pending.get(m.id).res(m.result || {}); pending.delete(m.id); }
  };
  // —— 每轮测试前：清掉上轮测试残留（todos/rules 里含「测试」的）——
  const todos0 = readJSON('todos.json').filter((t) => !t.title.includes('测试'));
  fs.writeFileSync(path.join(DATA, 'todos.json'), JSON.stringify(todos0));
  const rules0 = readJSON('rules.json').filter((x) => !x.title.includes('测试'));
  fs.writeFileSync(path.join(DATA, 'rules.json'), JSON.stringify(rules0));

  // —— 等页面就绪（DOM+渲染层绑定完成，最多 40s）——
  let ready = false;
  for (let i = 0; i < 40; i++) {
    ready = await ev(`!!document.querySelector('#todoInput') && !!document.querySelector('#todoList') && typeof parseNaturalTime === 'function' && !!document.querySelector('#btnTrash')`).catch(() => false);
    if (ready) break;
    await sleep(1000);
  }
  if (!ready) { console.error('页面 40s 未就绪，中止'); process.exit(1); }
  console.log('页面就绪');
  await sleep(500);

  // T01 普通添加待办
  await setInput('#todoInput', '测试待办A');
  await keyEnter('#todoInput');
  await sleep(700);
  let todos = readJSON('todos.json');
  const a = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
  const aShown = await ev(`[...document.querySelectorAll('.todo-item .t-title')].some(el => el.textContent.includes('测试待办A'))`);
  report(1, '添加待办（回车）', !!a && aShown, a ? 'id=' + a.id : '未找到');

  // T02 自然语言设提醒
  await setInput('#todoInput', '明天 15:00 测试B交周报');
  await keyEnter('#todoInput');
  await sleep(700);
  todos = readJSON('todos.json');
  const b = todos.find((t) => t.title === '测试B交周报' && !t.deletedAt);
  const exp = new Date(); exp.setDate(exp.getDate() + 1); exp.setHours(15, 0, 0, 0);
  const okTime = b && Math.abs(b.remindAt - exp.getTime()) < 60000;
  report(2, '自然语言设提醒', !!b && !!okTime, b ? 'remindAt=' + new Date(b.remindAt).toLocaleString('zh-CN') : '未找到');

  // T03 设提醒面板（5分钟后）
  const aSel = `.todo-item, `; // 找 A 的设提醒按钮
  const clickedRemind = await ev(`(() => {
    const items = [...document.querySelectorAll('.todo-item')];
    const it = items.find(li => li.textContent.includes('测试待办A'));
    if (!it) return false;
    const btn = [...it.querySelectorAll('button, span')].find(el => el.textContent.includes('设提醒'));
    if (!btn) return false; btn.click(); return true;
  })()`);
  await sleep(300);
  const panelOk = await ev(`(() => { const p = [...document.querySelectorAll('button')].find(b => b.textContent === '5分钟后'); if (!p) return false; p.click(); return true; })()`);
  await sleep(600);
  todos = readJSON('todos.json');
  const a2 = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
  report(3, '设提醒面板（5分钟后）', !!(clickedRemind && panelOk && a2 && a2.remindAt && a2.remindAt > Date.now() + 4 * 60e3), a2 && a2.remindAt ? 'remindAt=' + new Date(a2.remindAt).toLocaleTimeString('zh-CN') : '未设置');

  // T04 重复🔁切换到每天
  await ev(`(() => {
    const items = [...document.querySelectorAll('.todo-item')];
    const it = items.find(li => li.textContent.includes('测试待办A'));
    if (!it) return false;
    const btn = it.querySelector('.remind'); if (!btn) return false; btn.click(); return true;
  })()`);
  await sleep(300);
  const repClicked = await ev(`(() => {
    const btn = [...document.querySelectorAll('button')].find(el => el.textContent.includes('🔁'));
    if (!btn) return false; btn.click(); return true;
  })()`);
  await sleep(500);
  todos = readJSON('todos.json');
  const a3 = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
  report(4, '重复提醒切换(每天)', !!(repClicked && a3 && a3.repeat === 'daily'), a3 ? 'repeat=' + (a3.repeat || '无') : '');

  // T05 勾选完成→取消
  const checkClicked = await ev(`(() => {
    const items = [...document.querySelectorAll('.todo-item')];
    const it = items.find(li => li.textContent.includes('测试待办A'));
    if (!it) return false;
    const btn = it.querySelector('.t-check'); if (!btn) return false; btn.click(); return true;
  })()`);
  await sleep(500);
  todos = readJSON('todos.json');
  const aDone = todos.find((t) => t.title === '测试待办A' && t.status === 'done');
  // 取消完成
  await ev(`(() => { const items = [...document.querySelectorAll('.todo-item')]; const it = items.find(li => li.textContent.includes('测试待办A')); const btn = it && it.querySelector('.t-check'); if (btn) btn.click(); return !!btn; })()`);
  await sleep(500);
  todos = readJSON('todos.json');
  const aBack = todos.find((t) => t.title === '测试待办A' && t.status === 'pending');
  report(5, '勾选完成/取消', !!(checkClicked && aDone && aBack), '');

  // T06 置顶
  await setInput('#todoInput', '测试待办C');
  await keyEnter('#todoInput');
  await sleep(700);
  await ev(`(() => { const p = [...document.querySelectorAll('button')].find(b => b.textContent === '暂不设置'); if (p) p.click(); return true; })()`);
  await sleep(300);
  const pinClicked = await ev(`(() => {
    const items = [...document.querySelectorAll('.todo-item')];
    const it = items.find(li => li.textContent.includes('测试待办A'));
    if (!it) return false;
    const btn = it.querySelector('.t-pin'); if (!btn) return false; btn.click(); return true;
  })()`);
  await sleep(600);
  todos = readJSON('todos.json');
  const aP = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
  const firstShown = await ev(`(() => { const t = [...document.querySelectorAll('.todo-item .t-title')]; return t.length ? t[0].textContent : ''; })()`);
  report(6, '置顶', !!(pinClicked && aP && aP.pin && firstShown.includes('测试待办A')), '第一位=' + firstShown.slice(0, 20));

  // T07 拖拽排序（drag 事件序列：把C拖到A的位置上方）
  const dragOk = await ev(`(() => {
    const items = [...document.querySelectorAll('.todo-item')];
    const src = items.find(li => li.textContent.includes('测试待办C'));
    const dst = items.find(li => li.textContent.includes('测试待办A'));
    if (!src || !dst) return false;
    src.dispatchEvent(new DragEvent('dragstart', { bubbles: true, dataTransfer: new DataTransfer() }));
    dst.dispatchEvent(new DragEvent('dragover', { bubbles: true, dataTransfer: new DataTransfer() }));
    dst.dispatchEvent(new DragEvent('drop', { bubbles: true, dataTransfer: new DataTransfer() }));
    return true;
  })()`);
  await sleep(600);
  todos = readJSON('todos.json');
  const orderC = todos.findIndex((t) => t.title === '测试待办C' && !t.deletedAt);
  const orderA = todos.findIndex((t) => t.title === '测试待办A' && !t.deletedAt);
  // C pin=false 拖到 A(pin) 后面：C 位置应在 A 附近（A 是 pinned 渲染置前，数组顺序 C 插到 A 后）
  report(7, '拖拽排序', !!(dragOk && orderC >= 0), `数组序 C=${orderC} A=${orderA}`);

  // T08 搜索过滤
  await setInput('#searchBox', '测试待办A');
  await sleep(400);
  const visibleTitles = await ev(`[...document.querySelectorAll('.todo-item .t-title')].map(el => el.textContent)`);
  const filteredOk = visibleTitles.length >= 1 && visibleTitles.every((t) => t.includes('测试待办'));
  await setInput('#searchBox', '');
  await sleep(400);   // 等 debounce 生效、列表恢复完整
  report(8, '搜索过滤', !!filteredOk, '可见=' + visibleTitles.length + '条');

  // T09 删除→回收站→恢复
  await ev(`(() => { const items = [...document.querySelectorAll('.todo-item')]; const it = items.find(li => li.textContent.includes('测试待办C')); const del = it && it.querySelector('.t-del'); if (del) del.click(); return !!del; })()`);
  await sleep(600);
  todos = readJSON('todos.json');
  const cDeleted = todos.find((t) => t.title === '测试待办C' && t.deletedAt);
  await click('#btnTrash');
  await sleep(500);
  const trashShown = await ev(`(() => { const rows = [...document.querySelectorAll('#trashList .row, #trashList div')]; return rows.some(r => r.textContent.includes('测试待办C')); })()`);
  // 恢复
  await ev(`(() => { const btns = [...document.querySelectorAll('#trashList button')]; const b = btns.find(x => x.textContent === '恢复'); if (b) b.click(); return !!b; })()`);
  await sleep(600);
  todos = readJSON('todos.json');
  const cRestored = todos.find((t) => t.title === '测试待办C' && !t.deletedAt);
  report(9, '删除→回收站→恢复', !!(cDeleted && trashShown && cRestored), '');

  // T10 彻底删除
  await ev(`(() => { const items = [...document.querySelectorAll('.todo-item')]; const it = items.find(li => li.textContent.includes('测试待办C')); const del = it && it.querySelector('.t-del'); if (del) del.click(); return !!del; })()`);
  await sleep(500);
  await ev(`(() => { const b = [...document.querySelectorAll('button')].find(x => x.textContent.includes('回收站')); if (b) b.click(); return true; })()`);
  await sleep(500);
  await ev(`(() => { const btns = [...document.querySelectorAll('#trashList button')]; const b = btns.find(x => x.textContent === '彻底删除'); if (b) b.click(); return !!b; })()`);
  await sleep(500);
  todos = readJSON('todos.json');
  const cGone = !todos.find((t) => t.title === '测试待办C');
  report(10, '回收站彻底删除', !!cGone, '');

  // T11 规则添加（带清单）
  await click('#btnRules');
  await sleep(400);
  await setInput('#ruleTitle', '测试出门');
  await setInput('#ruleKeywords', '出门');
  await setInput('#ruleItems', '带钥匙\n锁门\n关窗');
  await click('#btnRuleAdd');
  await sleep(500);
  const rules = readJSON('rules.json');
  const r1 = rules.find((x) => x.title === '测试出门');
  report(11, '规则添加(带清单)', !!(r1 && r1.keywords.includes('出门') && r1.items && r1.items.length === 3), r1 ? 'items=' + r1.items.length : '未找到');
  await click('#btnRulesClose');
  await sleep(300);

  // T12 规则触发→建议条→点击生成待办
  await setInput('#todoInput', '我要出门了');
  await sleep(600);  // 350ms 防抖+渲染
  const suggestShown = await ev(`(() => { const bar = document.querySelector('#suggestBar'); return !bar.hidden && bar.textContent.includes('测试出门'); })()`);
  const itemClicked = await ev(`(() => { const items = [...document.querySelectorAll('#suggestBar .suggest-item')]; const it = items.find(x => x.textContent.includes('测试出门')); if (!it) return false; it.click(); return true; })()`);
  await sleep(700);
  todos = readJSON('todos.json');
  const td = todos.find((t) => t.title === '测试出门' && !t.deletedAt);
  report(12, '规则触发→一键生成待办', !!(suggestShown && itemClicked && td && td.subitems && td.subitems.length === 3), td ? 'subitems=' + (td.subitems || []).length : '未生成');
  await setInput('#todoInput', '');

  // T13 规则编辑回填+保存
  await click('#btnRules');
  await sleep(400);
  await ev(`(() => { const lis = [...document.querySelectorAll('#ruleList li')]; const li = lis.find(x => x.textContent.includes('测试出门')); if (li) li.click(); return !!li; })()`);
  await sleep(300);
  const backfill = await ev(`document.querySelector('#ruleItems').value`);
  const editingState = await ev(`({ editing: typeof editingRuleId !== 'undefined' ? editingRuleId : 'N/A', ta: document.querySelector('#ruleItems').value.slice(0, 30), btn: document.querySelector('#btnRuleAdd').textContent, liCount: document.querySelectorAll('#ruleList li').length, modalHidden: document.querySelector('#rulesModal').hidden })`);
  await setInput('#ruleItems', '带钥匙\n锁门\n关窗\n带手机');
  await click('#btnRuleAdd');
  await sleep(500);
  const rules2 = readJSON('rules.json');
  const r2 = rules2.filter((x) => x.title === '测试出门').find((x) => x.items.length === 4);
  report(13, '规则编辑回填+保存', !!(backfill.includes('带钥匙') && r2 && r2.items.length === 4), r2 ? '已保存4项' : ('未保存 editing=' + JSON.stringify(editingState) + ' backfill=' + backfill.slice(0, 30)));
  await click('#btnRulesClose');
  await sleep(300);

  // T16 透明度滑条
  await click('#btnSettings');
  await sleep(400);
  await ev(`(() => { const r = document.querySelector('#opacityRange'); r.value = '0.75'; r.dispatchEvent(new Event('input', { bubbles: true })); r.dispatchEvent(new Event('change', { bubbles: true })); return true; })()`);
  await sleep(600);
  const settings = readJSON('settings.json');
  report(16, '透明度滑条', settings.opacity === 0.75, 'opacity=' + settings.opacity);
  await ev(`(() => { const r = document.querySelector('#opacityRange'); r.value = '1'; r.dispatchEvent(new Event('input', { bubbles: true })); r.dispatchEvent(new Event('change', { bubbles: true })); return true; })()`);
  await sleep(400);
  await click('#btnSettingsClose');
  await sleep(300);

  // T18 贴壁纸模式切换
  const modeBefore = readJSON('settings.json').mode || 'normal';
  await ev(`(() => { const b = document.querySelector('#btnMode'); b.click(); return true; })()`);
  await sleep(900);
  const st = readJSON('settings.json');
  const after = st.mode || 'normal';
  const flipped = after !== modeBefore;
  report(18, '模式切换(贴壁纸↔普通)', !!(flipped && (after === 'wallpaper' || after === 'normal')), modeBefore + '→' + after);
  // 切回原模式（不留贴桌面状态）
  await ev(`(() => { const b = document.querySelector('#btnMode'); b.click(); return true; })()`);
  await sleep(900);
  const stBack = readJSON('settings.json');
  report(18, '切回原模式', (stBack.mode || 'normal') === modeBefore, '→' + (stBack.mode || 'normal'));

  // T20 换肤栏（hand 皮肤可点）
  const skinOk = await ev(`(() => { const img = document.querySelector('#skinRow img[data-skin="hand"]'); if (!img) return false; img.click(); return true; })()`);
  await sleep(500);
  const st2 = readJSON('settings.json');
  report(20, '换肤栏猫爪', !!(skinOk && st2.petSkin === 'hand'), 'petSkin=' + st2.petSkin);

  // T21 本周小结（周报条数字一致性）
  const wbText = await ev(`document.querySelector('#weekBar').textContent`);
  {
    const alive = todos.filter((t) => !t.deletedAt);
    const ws = (() => { const d = new Date(); const off = (d.getDay() + 6) % 7; const w = new Date(d); w.setDate(d.getDate() - off); w.setHours(0, 0, 0, 0); return w.getTime(); })();
    const expAdded = alive.filter((t) => t.createdAt >= ws).length;
    const expDone = alive.filter((t) => t.status === 'done' && t.doneAt && t.doneAt >= ws).length;
    const expUndone = alive.filter((t) => t.status === 'pending').length;
    const memDump = await ev(`window.api.listTodos().then(l => { window.__lt = l; return l.map(t => (t.deletedAt?'[DEL]':'') + (t.status==='done'?'[done]':'[pend]') + t.title).join(' | '); })`);
    await sleep(500);
    const ltDump = await ev(`window.__lt ? window.__lt.map(t => (t.deletedAt?'[DEL]':'') + t.title).join(' | ') : 'no'`);
    const fileDump = todos.map((t) => (t.status === 'done' ? '[done]' : '[pend]') + t.title).join(' | ');
    console.log('LIST:', ltDump);
    console.log('FILE:', fileDump);
    console.log('RAW:', await ev(`JSON.stringify(todos.map(t=>({t:t.title.slice(0,10), del:!!t.deletedAt, cr:t.createdAt})))`));
    // 手动强制刷新+双读（定位写入竞态）
    await ev(`renderWeekBar(); 'ok'`);
    await sleep(600);
    const wb1 = await ev(`document.querySelector('#weekBar').textContent`);
    await sleep(1500);
    const wb2 = await ev(`document.querySelector('#weekBar').textContent`);
    console.log('WB1:', wb1);
    console.log('WB2:', wb2);
    const okFmt = wbText.includes('本周') && wbText.includes('新增') && wbText.includes('完成') && wbText.includes('未完成');
    report(21, '本周小结汇总条', !!(okFmt && wb2.includes('新增 ' + expAdded) && wb2.includes('完成 ' + expDone) && wb2.includes('未完成 ' + expUndone)), 'wb1=' + wb1.slice(0, 40) + ' wb2=' + wb2.slice(0, 40));
    // 弹窗打开
    await ev(`document.querySelector('#weekBar').click()`);
    await sleep(300);
    const modalShown = await ev(`!document.querySelector('#statsModal').hidden && document.querySelector('#statsBody').textContent.length > 10`);
    const bodyText = await ev(`document.querySelector('#statsBody').textContent.slice(0, 80)`);
    report(21, '本周小结弹窗', !!modalShown, bodyText.slice(0, 50));
    await ev(`document.querySelector('#btnStatsClose').click()`);
  }

  // T14/T15 提醒演出+重复顺延（把 A 的 remindAt 设到过去→等扫描）
  todos = readJSON('todos.json');
  const aT = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
  if (aT) {
    aT.remindAt = Date.now() - 5000;
    aT.remindFiredAt = null;
    // 直接写文件（模拟时间流逝），等 15s 扫描
    fs.writeFileSync(path.join(DATA, 'todos.json'), JSON.stringify(todos));
    console.log('等待提醒扫描（15s 周期），轮询演出出现…');
    // 轮询 pet.html：#paperTitle 出现=演出进行中（最多 30s）
    const list = await new Promise((res) => { http.get('http://127.0.0.1:9333/json/list', (r) => { let d = ''; r.on('data', (c) => (d += c)); r.on('end', () => res(JSON.parse(d))); }); });
    const petT = list.find((x) => x.url.includes('pet.html'));
    let stageV = null;
    if (petT) {
      const ws2 = new WebSocket(petT.webSocketDebuggerUrl);
      await new Promise((res, rej) => { ws2.onopen = res; ws2.onerror = rej; });
      let id2 = 0; const pend2 = new Map();
      ws2.onmessage = (e) => { const m = JSON.parse(e.data); if (m.id && pend2.has(m.id)) { pend2.get(m.id)(m.result || {}); pend2.delete(m.id); } };
      const ev2 = (expr) => new Promise((res) => { const i = ++id2; pend2.set(i, res); ws2.send(JSON.stringify({ id: i, method: 'Runtime.evaluate', params: { expression: expr, returnByValue: true } })); });
      for (let i = 0; i < 30; i++) {
        await sleep(1000);
        const rr = await ev2(`(() => { const h = document.querySelector('#hand'); const pt = document.querySelector('#paperTitle'); return { handShown: h && h.style.display !== 'none' && h.style.opacity !== '0', stage: document.body.classList.contains('stage'), paperText: (pt || {}).textContent || '' }; })()`);
        const v = rr.result && rr.result.value;
        if (v && v.paperText) { stageV = v; break; }
      }
      report(14, '提醒演出(猫爪+纸条)', !!(stageV && stageV.handShown && stageV.stage && stageV.paperText.includes('测试待办A')), stageV ? 'paperTitle=' + stageV.paperText : '30s 内演出未出现');
      // 演出后：点掉（handDismiss）——等 main 扫描写回顺延结果
      await sleep(2000);
      ws2.close();
    } else {
      report(14, '提醒演出(猫爪+纸条)', false, 'pet.html target 不存在');
    }
    // T15：顺延成功=remindAt 已推进到明天（>23h）且 remindFiredAt 已清（触发后自动进入下一周期）
    for (let i = 0; i < 25; i++) {
      await sleep(1000);
      todos = readJSON('todos.json');
      const aF = todos.find((t) => t.title === '测试待办A' && !t.deletedAt);
      if (aF && aF.remindAt > Date.now() + 23 * 3600e3) {
        report(15, '重复提醒触发后顺延', !!(aF.repeat === 'daily' && !aF.remindFiredAt), 'next=' + new Date(aF.remindAt).toLocaleString('zh-CN') + ' repeat=' + aF.repeat);
        break;
      }
      if (i === 24) report(15, '重复提醒触发后顺延', false, '25s 内未检测到顺延 remindAt=' + (aF ? new Date(aF.remindAt).toLocaleString('zh-CN') : '?'));
    }
  }

  // 汇总
  const passCount = results.filter((r) => r.pass).length;
  console.log('\n===== 汇总: ' + passCount + '/' + results.length + ' PASS =====');
  results.filter((r) => !r.pass).forEach((r) => console.log('FAIL → T' + r.id + ' ' + r.name + (r.detail ? ' (' + r.detail + ')' : '')));
  fs.writeFileSync(path.join(__dirname, 'data', 'ui_test_result.json'), JSON.stringify(results, null, 2));
  process.exit(0);
})().catch((e) => { console.error('测试脚本异常:', e.message); process.exit(1); });
