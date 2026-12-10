// 壁纸服务：读取当前壁纸 + WorkerW 桌面嵌入（贴壁纸模式）
// 技术路线与 Rainmeter 相同：把窗口 SetParent 到桌面 WorkerW（图标之上、其他窗口之下）
const koffi = require('koffi');
const { execSync } = require('child_process');
const fs = require('fs');
const path = require('path');

// 降级保护：原生 API 加载失败（如环境缺 DLL/杀软拦截）时模块仍可 require，
// 贴壁纸相关函数返回安全默认值，应用其余功能不受影响
let _native = null;
try {
  const user32 = koffi.load('user32.dll');
  // HWND 用 int64 值语义（x64 参数槽 64 位，FFI 惯例）；koffi 参数类型必须放数组
  const FindWindowW = user32.func('__stdcall', 'FindWindowW', 'int64', ['str16', 'str16']);
  const FindWindowExW = user32.func('__stdcall', 'FindWindowExW', 'int64', ['int64', 'int64', 'str16', 'str16']);
  const SendMessageTimeoutW = user32.func('__stdcall', 'SendMessageTimeoutW', 'int64', ['int64', 'uint32', 'int64', 'int64', 'uint32', 'uint32', 'void *']);
  const SetParent = user32.func('__stdcall', 'SetParent', 'int64', ['int64', 'int64']);
  const SetWindowPos = user32.func('__stdcall', 'SetWindowPos', 'bool', ['int64', 'int64', 'int', 'int', 'int', 'int', 'uint32']);
  _native = { FindWindowW, FindWindowExW, SendMessageTimeoutW, SetParent, SetWindowPos };
} catch (err) {
  console.error('[wallpaper] native API unavailable, wallpaper features disabled:', err.message);
}

const SMTO_ABORTIFHUNG = 2;
const SWP_NOZORDER = 0x0004;
const SWP_SHOWWINDOW = 0x0040;

// ---------- 读当前壁纸路径 ----------
function getWallpaperPath() {
  try {
    const out = execSync('reg query "HKCU\\Control Panel\\Desktop" /v WallPaper', { encoding: 'utf8' });
    const m = out.match(/WallPaper\s+REG_SZ\s+(.+)/);
    if (m) {
      const p = m[1].trim();
      if (fs.existsSync(p)) return p;
    }
  } catch { /* fallthrough */ }
  // 主题缓存兜底（壁纸经系统转码时注册表路径可能失效）
  const transcoded = path.join(process.env.APPDATA || '', 'Microsoft', 'Windows', 'Themes', 'TranscodedWallpaper');
  return fs.existsSync(transcoded) ? transcoded : null;
}

// ---------- 壁纸图片转 dataURL（避免 renderer canvas 被 taint） ----------
function getWallpaperImage() {
  const p = getWallpaperPath();
  if (!p) return null;
  try {
    const buf = fs.readFileSync(p);
    let mime = 'image/jpeg';
    if (buf[0] === 0x89 && buf[1] === 0x50) mime = 'image/png';
    else if (buf[0] === 0x42 && buf[1] === 0x4d) mime = 'image/bmp';
    return { path: p, dataUrl: `data:${mime};base64,${buf.toString('base64')}` };
  } catch { return null; }
}

// ---------- WorkerW 桌面嵌入 ----------
function findWorkerW() {
  if (!_native) return null;
  const { FindWindowW, FindWindowExW, SendMessageTimeoutW } = _native;
  const progman = FindWindowW('Progman', null);
  if (!progman) return null;
  // 广播 0x0523 让系统生成新的 WorkerW（分图层）
  const resultBuf = Buffer.alloc(8);
  try { SendMessageTimeoutW(progman, 0x0523, 0, 0, SMTO_ABORTIFHUNG, 1000, resultBuf); } catch { /* ok */ }
  // 找到 SHELLDLL_DefView 所在的顶层窗口
  let defViewHost = null, h = 0;
  while (true) {
    h = FindWindowExW(0, h, null, null);
    if (!h) break;
    if (FindWindowExW(h, 0, 'SHELLDLL_DefView', null)) { defViewHost = h; break; }
  }
  if (!defViewHost) return progman; // 兜底：直接挂 Progman
  // 目标 = Z 序在 defViewHost 之后的第一个 WorkerW（壁纸层之上、图标之下）
  const workerW = FindWindowExW(0, defViewHost, 'WorkerW', null);
  return workerW || defViewHost;
}

// electronWin: Electron BrowserWindow；displayBounds: {x,y,width,height} 物理像素
function embedToDesktop(win, displayBounds) {
  if (!_native) return false;
  const { SetParent, SetWindowPos } = _native;
  const hwndBuf = win.getNativeWindowHandle();
  const hwnd = hwndBuf.readBigInt64LE(0);
  const workerW = findWorkerW();
  if (!workerW) return false;
  SetParent(Number(hwnd), workerW);
  // 置为全屏壁纸区域大小（物理像素）
  const { x = 0, y = 0, width = 1920, height = 1080 } = displayBounds || {};
  SetWindowPos(Number(hwnd), 0, x, y, width, height, SWP_NOZORDER | SWP_SHOWWINDOW);
  return true;
}

function detachFromDesktop(win) {
  if (!_native) return false;
  const { SetParent } = _native;
  const hwndBuf = win.getNativeWindowHandle();
  const hwnd = hwndBuf.readBigInt64LE(0);
  SetParent(Number(hwnd), 0);
  return true;
}

// 用物理像素定位窗口（嵌入后 Electron setBounds 坐标系不可靠）
function setWindowRect(win, x, y, w, h) {
  if (!_native) return false;
  const { SetWindowPos } = _native;
  const hwndBuf = win.getNativeWindowHandle();
  const hwnd = hwndBuf.readBigInt64LE(0);
  SetWindowPos(Number(hwnd), 0, x, y, w, h, SWP_NOZORDER | SWP_SHOWWINDOW);
}

module.exports = { getWallpaperPath, getWallpaperImage, findWorkerW, embedToDesktop, detachFromDesktop, setWindowRect };
