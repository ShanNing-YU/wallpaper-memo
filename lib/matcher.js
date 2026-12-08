// 规则匹配引擎（纯函数，node 单测 + renderer 共用）
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.Matcher = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  // 匹配输入文本命中的规则。返回 [{rule, hit:[关键词]}]
  function matchRules(text, rules) {
    if (!text || !text.trim()) return [];
    const t = text.toLowerCase();
    const hits = [];
    for (const rule of rules || []) {
      if (!rule.enabled) continue;
      const hit = [];
      for (const kw of rule.keywords || []) {
        const k = String(kw).toLowerCase().trim();
        if (k && t.includes(k)) hit.push(kw);
      }
      if (hit.length) hits.push({ rule, hit });
    }
    return hits;
  }

  // 解析时间字段：支持 "HH:MM"（每天）/"interval:分钟数"（每 N 分钟）
  function nextDue(rule, from = Date.now()) {
    const t = rule.time || '';
    const m = /^(\d{1,2}):(\d{2})$/.exec(t.trim());
    if (m) {
      const d = new Date(from);
      const due = new Date(d.getFullYear(), d.getMonth(), d.getDate(), +m[1], +m[2], 0, 0);
      if (due.getTime() <= from) due.setDate(due.getDate() + 1); // 已过 → 明天
      return due.getTime();
    }
    const iv = /^interval:(\d+)$/.exec(t.trim());
    if (iv) return from + (+iv[1]) * 60000;
    return null; // 无时间=仅手动/勾选后立即提醒
  }

  return { matchRules, nextDue };
});
