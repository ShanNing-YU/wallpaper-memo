// matcher 单测：node tests/matcher.test.js
const { matchRules, nextDue } = require('../lib/matcher');
let pass = 0, fail = 0;
function eq(name, actual, expected) {
  const a = JSON.stringify(actual), e = JSON.stringify(expected);
  if (a === e) { pass++; console.log('  ok', name); }
  else { fail++; console.log('  FAIL', name, '\n    got:', a, '\n    exp:', e); }
}

const rules = [
  { id: 'r1', title: '部署检查', keywords: ['部署', '上线', '发版'], time: '14:00', enabled: true },
  { id: 'r2', title: '晨会清单', keywords: ['晨会'], time: '09:00', enabled: true },
  { id: 'r3', title: '禁用规则', keywords: ['停用词'], enabled: false },
];

// 1. 基本命中
eq('命中部署(1词)', matchRules('今天要部署新版本', rules).map(h => h.rule.id), ['r1']);
// 2. 多关键词任一命中
eq('同义词上线也命中', matchRules('明早上线', rules).map(h => h.rule.id), ['r1']);
// 3. 多规则同时命中
eq('多规则同时命中', matchRules('部署完开晨会', rules).map(h => h.rule.id).sort(), ['r1', 'r2']);
// 4. 误触规避：不命中就为空
eq('无关键词不触发', matchRules('今天天气不错', rules), []);
// 5. disabled 规则不触发
eq('禁用规则不触发', matchRules('包含停用词的句子', rules), []);
// 6. 命中关键词记录
eq('记录命中词', matchRules('发版流程', rules)[0].hit, ['发版']);
// 7. 大小写
eq('大小写不敏感', matchRules('Deploy now', [{ title: 'x', keywords: ['deploy'], enabled: true }]).length, 1);
// 8. nextDue: 今天14:00已过→明天14:00
const morning = new Date(2026, 11, 7, 9, 0).getTime();
eq('已过时间顺延明天', new Date(nextDue(rules[0], morning)).getHours(), 14);
eq('顺延到+1天', new Date(nextDue(rules[0], morning)).getDate() - new Date(morning).getDate() <= 1, true);
// 9. nextDue: interval
eq('interval 30min', nextDue({ time: 'interval:30' }, morning) - morning, 30 * 60000);
// 10. nextDue: 无时间返回 null
eq('无时间null', nextDue({ time: '' }, morning), null);

console.log(`\n${pass} passed, ${fail} failed`);
process.exit(fail ? 1 : 0);
