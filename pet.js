// 宠物 v5：送信小剧场（框内舞台）+ Shimeji 专业帧
// 常驻模式：150x170 小窗 + petMove 移动；演出模式：窗口临时变成框选区域大小，猫在框内走/爬墙/墙顶递信
const $id = (s) => document.getElementById(s);
const pet = $id('petImg');
const bubble = $id('bubble');
const zzz = $id('zzz');


let env = { workArea: { x: 0, y: 0, width: 1920, height: 1040 }, remindRegion: null, mode: 'reminder-only' };
let x = 1500, y = 900;           // 常驻模式的窗口位置
let state = 'hidden';
let alertReturn = null;
let onStage = false;             // 演出中（窗口=舞台）



// ---- 动作帧表（历史遗留：猫爪皮肤下不播放，保留兼容）----

// ---- 皮肤系统（常驻模式的形象；送信演出固定用送信猫造型）----
const SKIN_SETS = {
  hand:       { type: 'hand', label: '🐾 猫爪贴纸' },
};
let currentSkin = 'hand';

function applySkin(name) {
  currentSkin = SKIN_SETS[name] ? name : 'hand';
  const skin = SKIN_SETS[currentSkin];
  if (skin.type === 'hand') {
    // 猫爪皮肤无常驻形象：只在提醒时出现，平时彻底隐藏（petImg 仅作占位载体）
    stopAnim();
    pet.src = '';
    pet.style.opacity = '0';
    if (onStage) return;
    if (env.mode === 'always') { stopState(); hideSelf(); }
    return;
  }
  if (skin.type === 'static') {
    stopAnim();
    pet.src = skin.src;
    pet.style.width = '120px';
  } else if (currentSkin !== 'kuro') {
    // px/cream 多帧：换成文件名驱动播放器
    stopAnim();
  } else {
    pet.style.width = '128px';
  }
  if (onStage) return;
  if (env.mode === 'always') { stopState(); scheduleIdle(); } // 立即换装
}

// 多帧皮肤的播放（Stand/Walk/Sleep/Happy）
let animTimer = null;
function stopAnim() { if (animTimer) { clearInterval(animTimer); animTimer = null; } }


function say(text, ms = 2600, wide = false) {
  bubble.textContent = text;
  bubble.classList.toggle('wide', wide);
  bubble.hidden = false;
  clearTimeout(say._t);
  say._t = setTimeout(() => { bubble.hidden = true; }, ms);
}
function stopMove() { if (stopMove._t) { clearInterval(stopMove._t); stopMove._t = null; } }
function stopState() { if (stopState._t) { clearTimeout(stopState._t); stopState._t = null; } }

// ---- 舞台内猫的位置（left/bottom px）----
// 系统「减少动画」偏好（无障碍/观感）：所有 tween 瞬间到终态
const REDUCE_MOTION = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
function tween(dur, fn, easing = null) {
  const E = easing || ((t) => 1 - Math.pow(1 - t, 3)); // easeOutCubic
  if (REDUCE_MOTION) { fn(1, 1); return Promise.resolve(); }
  return new Promise((done) => {
    const t0 = performance.now();
    const step = (ts) => {
      const p = Math.min(1, (ts - t0) / dur);
      fn(E(p), p);
      if (p < 1) requestAnimationFrame(step); else done();
    };
    requestAnimationFrame(step);
  });
}
// 动画法则 easing 库：回弹（overshoot）/ 弹性 / 缓入缓出 / 缓出
const easeOutBack = (t) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(t - 1, 3) + c1 * Math.pow(t - 1, 2); };
const easeOutElastic = (t) => { const c4 = (2 * Math.PI) / 3; return t === 0 ? 0 : t === 1 ? 1 : Math.pow(2, -10 * t) * Math.sin((t * 10 - 0.75) * c4) + 1; };
const easeInOutCubic = (t) => (t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2);
const easeOutCubic = (t) => 1 - Math.pow(1 - t, 3);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// ============ 送信小剧场（隐形墙+动漫猫+信纸写待办） ============
// 框底边就是「隐形墙」：动漫猫从框底缓缓探出半个身子 → 爪上出现信封晃一下 → 封口翻开 → 信纸升起展开（待办写在信纸上）→ 等确认
async function onAlert(ruleTitle, noteText) {
  console.log('[pet] stage-delivery start: ' + ruleTitle);
  stopState(); stopMove(); stopAnim();
  clearTimeout(alertReturn);
  env = await window.api.petEnv();
  const curSkin = await window.api.petGetSkin(); // 实时读：用户换肤立即生效，不用重启
  if (SKIN_SETS[curSkin]) currentSkin = curSkin;
  try { await handDelivery(ruleTitle, noteText); } catch (err) { console.log('[pet] handDelivery ERROR: ' + (err && err.message)); }
}

function defaultRegion() {
  const wa = env.workArea;
  return { x: wa.x + wa.width - 420, y: wa.y + wa.height - 320, w: 340, h: 260 };
}

// 点击确认 → 纸条折回 → 猫缩回隐形墙后


// ============ 小猫爪+大纸条剧本：弹出→晃→纸条本身横向展开，待办写在纸上 ============
async function handDelivery(ruleTitle, noteText) {
  const hand = $id('hand');
  const paperG = $id('paperG'), foldLines = $id('foldLines');
  const paperText = $id('paperText');
  $id('paperTitle').textContent = ruleTitle;
  const noteEl = $id('paperNote');
  if (noteText) { noteEl.textContent = noteText; noteEl.hidden = false; }
  else noteEl.hidden = true;
  window.api.petShow();
  const region = env.remindRegion || defaultRegion();   // 没框选过提醒区域时用默认右下角（防空指针）
  const st = await window.api.petStage({ x: region.x, y: region.y, w: region.w, h: region.h });
  onStage = true;
  console.log('[pet] hand: stage ready, bgDark=' + !!(st && st.bgDark));
  document.body.classList.add('stage');
  document.body.classList.toggle('dark-bg', !!(st && st.bgDark));
  document.body.classList.toggle('light-bg', !(st && st.bgDark));
  pet.style.opacity = '0';
  // 初始折叠态：纸条压窄 + 折痕可见 + 文字隐藏
  paperG.style.transform = 'scaleX(0.42)';
  if (foldLines) foldLines.style.opacity = '.55';
  paperText.style.display = 'block';
  paperText.style.opacity = '0';
  hand.style.display = 'block';
  hand.style.opacity = '1';
  hand.style.position = 'absolute';
  hand.style.left = 'calc(50% - 100px)';
  hand.style.bottom = '-250px';           // 完全藏于框底（SVG 高 240）
  hand.style.zIndex = 6;
  state = 'rise';

  // 1. 小爪按着折叠纸条弹上来（340ms easeOutBack）
  await tween(340, (p) => {
    hand.style.bottom = (-250 + p * 250) + 'px'; // 停在 0px
  }, easeOutBack);
  await sleep(130);
  // 2. 轻晃两下
  await tween(460, (p, raw) => {
    hand.style.transform = `rotate(${Math.sin(raw * Math.PI * 4) * 4}deg)`;
    hand.style.transformOrigin = '50% 100%';
  });
  hand.style.transform = '';
  // 3. 纸条本身横向展开（同一张纸张开）+ 折痕淡出 + 待办文字浮现
  say('有一件事等你~', 1400);
  await tween(320, (p) => {
    paperG.style.transform = `scaleX(${0.42 + 0.58 * p})`;
    if (foldLines) foldLines.style.opacity = String(0.55 * (1 - p));
  }, easeOutBack);
  await tween(240, (p) => {
    paperText.style.opacity = String(p);
  }, easeOutCubic);
  state = 'alert';
  console.log('[pet] hand: paper expanded, alert state');
  alertReturn = setTimeout(() => handDismiss(), 45000);
}

async function handDismiss() {
  clearTimeout(alertReturn);
  bubble.hidden = true;
  state = 'bye';
  const hand = $id('hand'), paperG = $id('paperG'), paperText = $id('paperText');
  await tween(220, (p) => { paperText.style.opacity = String(1 - p); });
  paperText.style.display = 'none';
  await tween(260, (p) => {
    paperG.style.transform = `scaleX(${1 - 0.58 * p})`;
    const foldLines = $id('foldLines');
    if (foldLines) foldLines.style.opacity = String(0.55 * p);
  }, easeInOutCubic);
  await tween(320, (p) => {
    hand.style.bottom = (0 - p * 250) + 'px';
  }, easeInOutCubic);
  hand.style.display = 'none';
  endStage();
}

function endStage() {
  onStage = false;
  const hand = $id('hand');
  if (hand) hand.style.display = 'none';
  // 猫爪皮肤：演出结束回到隐藏，不显示任何常驻形象
  pet.src = '';
  pet.style.opacity = '0';
  document.body.classList.remove('stage');
  pet.style.left = '';
  pet.style.bottom = '';
  pet.style.transform = '';
  pet.style.opacity = '';
  state = 'hidden';
  stopAnim();
  window.api.petStage(null);
  window.api.petHideSelf();
  if (env.mode === 'always') scheduleIdle();
}

// 常驻模式：猫爪皮肤无常驻形象——直接隐藏（不排巡游/动作）
function scheduleIdle() { hideSelf(); }
// 舞台/演出中点击 → hand 剧本收尾
window.addEventListener('mouseup', () => {
  if (state === 'alert' || state === 'deliver') handDismiss();
});
document.body.addEventListener('mousedown', () => {
  if (!onStage) return;
  if (state === 'alert' || state === 'deliver') handDismiss();
});
// ============ 初始化 ============
(async () => {
  env = await window.api.petEnv();
  const savedSkin = await window.api.petGetSkin();
  applySkin(savedSkin);
  if (env.mode === 'always') {
    window.api.petShow();
    scheduleIdle();
  }
  window.api.petReady();
  window.api.onPetAlert(({ title, note }) => onAlert(title, note));
  window.api.onPetSkin((name) => { applySkin(name); });
  window.api.onPetModeChange(async () => {
    env = await window.api.petEnv();
    if (env.mode === 'always') { window.api.petShow(); scheduleIdle(); }
    else if (state !== 'alert' && state !== 'deliver') hideSelf();
  });
})();
