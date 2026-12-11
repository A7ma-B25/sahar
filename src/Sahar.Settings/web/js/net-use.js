// 0.25 (bug 21): what of her goes online right now, from his settings — so «عقلي» and «الخصوصية» never say «بلا نت» or
// «كل شي بيضل على جهازك» while an online brain, Groq's voice and hearing or the online vision are on (each only when
// she needs it). Pure: the settings value in, the parts out.
import { addStrings, getLang } from './i18n.js';

addStrings({
  ar: {
    netPartBrain: 'العقل أونلاين',
    netPartGroq: 'الصوت والسمع من Groq',
    netPartVision: 'الرؤية أونلاين',
    netPartResearch: 'البحث مع هيرمز',
    netPartWeb: 'صفحات الويب يلي بفتحها',
    netPartFind: 'بحثها بالنت',
    brainOnLocal: 'عم فكّر من جوّا جهازك، بلا نت',
    brainOnNet: 'عم فكّر من جوّا جهازك. بطلع عالنت بس لما يلزم: {parts}',
    privacySubLocal: 'كل شي بيضل على جهازك.',
    privacySubNet: 'كل شي بيضل على جهازك، إلا يلي بطلبه أونلاين لما يلزم: {parts}.',
  },
  en: {
    netPartBrain: 'the online brain',
    netPartGroq: "Groq's voice and hearing",
    netPartVision: 'online vision',
    netPartResearch: 'research with Hermes',
    netPartWeb: 'the web pages I open',
    netPartFind: 'Her web search',
    brainOnLocal: 'Thinking inside your PC, offline',
    brainOnNet: 'Thinking inside your PC. Online only when needed: {parts}',
    privacySubLocal: 'Everything stays on your PC.',
    privacySubNet: 'Everything stays on your PC, except what I ask online when needed: {parts}.',
  },
});

/** The online parts in use: 'brain' (an online brain he consented to, not «محلي فقط», chats not kept local), 'groq'
 *  (his Groq key: her voice clips and her hearing after «سحر»), 'vision' (an online vision model with his OpenRouter key),
 *  'research' (0.27: Hermes is set up — caps.hermes; before 2هـ-1 «شغلي» listed — and on: his question goes to the web),
 *  'web' (0.32: «محلي فقط» with «اسمحيلي افتح صفحات الويب»; the only part left under «محلي فقط»),
 *  'find' (0.32.1: «دوّري», her brain on and the web allowed: her search goes out when he asks; with her brain off a
 *  find is refused, FindGateRules.Start). */
export function onlineParts(v, caps) {
  if (!v) return [];
  const find = v.mindEnabled === true ? ['find'] : [];
  if (v.mindLocalOnly) return v.mindWebUnderLocalOnly ? ['web', ...find] : [];
  const keys = v.mindOnlineKeys || [];
  const parts = [];
  if (v.mindOnlineConsent && keys.length > 0 && v.mindChatBrain !== 'local') parts.push('brain');
  if (keys.includes('groq')) parts.push('groq');
  if (keys.includes('openrouter') && v.eyesOnlineModel) parts.push('vision');
  if ((caps?.hermes ?? caps?.pages?.includes('jobs')) && v.hermesEnabled !== false) parts.push('research');
  return [...parts, ...find];
}

const WORD = { brain: 'netPartBrain', groq: 'netPartGroq', vision: 'netPartVision', research: 'netPartResearch', web: 'netPartWeb', find: 'netPartFind' };

/** One line from a local key and a net key ({parts}), in his language's list form. */
export function netLine(v, tx, localKey, netKey, caps) {
  const parts = onlineParts(v, caps);
  if (!parts.length) return tx(localKey);
  return tx(netKey, { parts: parts.map((p) => tx(WORD[p])).join(getLang() === 'en' ? ', ' : '، ') });
}
