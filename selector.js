// 提醒弹出位置框选
const mask = document.getElementById('mask');
const tip = document.getElementById('tip');
const box = document.getElementById('box');
const confirmBtn = document.getElementById('confirm');
let start = null, rect = null;

window.addEventListener('keydown', (e) => { if (e.key === 'Escape') window.api.selCancel(); });
console.log('[sel] selector loaded');

mask.addEventListener('mousedown', (e) => {
  console.log('[sel] mousedown at ' + e.screenX + ',' + e.screenY);
  start = { x: e.screenX, y: e.screenY };
  box.style.display = 'block';
  box.style.left = e.screenX + 'px';
  box.style.top = e.screenY + 'px';
  box.style.width = '0px'; box.style.height = '0px';
});

window.addEventListener('mousemove', (e) => {
  if (!start) return;
  const x = Math.min(start.x, e.screenX), y = Math.min(start.y, e.screenY);
  const w = Math.abs(e.screenX - start.x), h = Math.abs(e.screenY - start.y);
  box.style.left = x + 'px'; box.style.top = y + 'px';
  box.style.width = w + 'px'; box.style.height = h + 'px';
  box.style.borderWidth = '2px';
  box.style.borderStyle = 'dashed';
  rect = { x, y, w, h };
  confirmBtn.style.display = w > 30 && h > 30 ? 'block' : 'none';
  // 确认按钮 clamp 在屏幕内（拖大框时按钮不跑出屏幕）
  const bx = Math.min(Math.max(x + w / 2 - 70, 10), window.screen.width - 170);
  const by = Math.min(y + h + 14, window.screen.height - 90);
  confirmBtn.style.left = bx + 'px';
  confirmBtn.style.top = by + 'px';
});

// 松手锁定框（bug 修复：之前 start 不清空导致框跟着鼠标飘，确认按钮点不到）
window.addEventListener('mouseup', () => {
  if (rect && start) {
    start = null;
    console.log('[sel] mouseup LOCKED, rect=' + JSON.stringify(rect));
    box.style.borderWidth = '3px';
    box.style.borderStyle = 'solid';
    tip.textContent = '框已锁定 — 点下面的绿色按钮确认，或重新拖动调整';
  }
});

confirmBtn.addEventListener('click', () => {
  console.log('[sel] confirm clicked, rect=' + JSON.stringify(rect));
  if (rect) window.api.selConfirm({ x: rect.x, y: rect.y, w: rect.w, h: rect.h });
});
document.getElementById('cancel').addEventListener('click', () => window.api.selCancel());
