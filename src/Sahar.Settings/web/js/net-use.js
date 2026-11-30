// 0.25 (bug 21): what of her goes online right now, from his settings — so «عقلي» and «الخصوصية» never say «بلا نت» or
// «كل شي بيضل على جهازك» while an online brain, Groq's voice and hearing or the online vision are on (each only when
// she needs it). Pure: the settings value in, the parts out.
import { addStrings, getLang } from './i18n.js';

addStrings({
  ar: {
    netPartBrain: 'العقل أونلاين',
    netPartGroq: 'الصوت والسمع من Groq',
    netPartVision: 'الرؤية أونلاين',
    brainOnLocal: 'عم فكّر من جوّا جهازك، بلا نت',
    brainOnNet: 'عم فكّر من جوّا جهازك. بطلع عالنت بس لما يلزم: {parts}',
    privacySubLocal: 'كل شي بيضل على جهازك.',
    privacySubNet: 'كل شي بيضل على جهازك، إلا يلي بطلبه أونلاين لما يلزم: {parts}.',
  },
  en: {
    netPartBrain: 'the online brain',
    netPartGroq: "Groq's voice and hearing",
    netPartVision: 'online vision',
    brainOnLocal: 'Thinking inside your PC, offline',
    brainOnNet: 'Thinking inside your PC. Online only when needed: {parts}',
    privacySubLocal: 'Everything stays on your PC.',
    privacySubNet: 'Everything stays on your PC, except what I ask online when needed: {parts}.',
  },
});

/** The online parts in use: 'brain' (an online brain he consented to, not «محلي فقط», chats not kept local), 'groq'
 *  (his Groq key: her voice clips and her hearing after «سحر»), 'vision' (an online vision model with his OpenRouter key). */
export function onlineParts(v) {
  if (!v || v.mindLocalOnly) return [];
  const keys = v.mindOnlineKeys || [];
  const parts = [];
  if (v.mindOnlineConsent && keys.length > 0 && v.mindChatBrain !== 'local') parts.push('brain');
  if (keys.includes('groq')) parts.push('groq');
  if (keys.includes('openrouter') && v.eyesOnlineModel) parts.push('vision');
  return parts;
}

const WORD = { brain: 'netPartBrain', groq: 'netPartGroq', vision: 'netPartVision' };

/** One line from a local key and a net key ({parts}), in his language's list form. */
export function netLine(v, tx, localKey, netKey) {
  const parts = onlineParts(v);
  if (!parts.length) return tx(localKey);
  return tx(netKey, { parts: parts.map((p) => tx(WORD[p])).join(getLang() === 'en' ? ', ' : '، ') });
}
