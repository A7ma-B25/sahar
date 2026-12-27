// The pages (spec §6; 0.13 adds النشاطات; 0.14 adds her brain's four as their own group, mockups «الإصدار 14 —
// الذكاء»; 0.16 adds «شخصية سحر» after عقلي; 0.17 «العقل أونلاين» after شخصية سحر; 0.19 «الأدوات» after it; 0.27 «شغلي» after «الأدوات»), grouped by spacing; two stay hidden until they work (plan Ruling 1). Group 5 is the foot (about).
import { HER } from '../../browser/her-name.js';

export const pages = [
  { id: 'sahar', group: 1, icon: 'sparkle', available: true, title: 'pageSahar', fallback: { ar: HER.pet, en: HER.latin } },
  { id: 'menu', group: 1, icon: 'squares-four', available: true, title: 'pageMenu', fallback: { ar: 'القائمة', en: 'Menu' } },
  { id: 'brain', group: 2, icon: 'brain', available: true, title: 'pageBrain', fallback: { ar: 'عقلي', en: 'Mind' } },
  { id: 'persona', group: 2, icon: 'smiley', available: true, title: 'pagePersona', fallback: { ar: 'شخصيتي', en: 'My personality' } },
  { id: 'heart', group: 2, icon: 'heart', available: true, title: 'pageHeart', fallback: { ar: 'قلبي', en: 'My heart' } },   // 0.22 «قلبها» (heart H1)
  { id: 'journal', group: 2, icon: 'book-open', available: true, title: 'pageJournal', fallback: { ar: 'دفتري', en: 'My diary' } },   // 0.26 «دفتري»
  { id: 'skills', group: 2, icon: 'graduation-cap', available: true, title: 'pageSkills', fallback: { ar: 'مهاراتي', en: 'My skills' } },   // 0.28 «مهاراتي»
  { id: 'online', group: 2, icon: 'globe-simple', available: true, title: 'pageOnline', fallback: { ar: 'العقل أونلاين', en: 'Online brain' } },
  { id: 'tools', group: 2, icon: 'wrench', available: true, title: 'pageTools', fallback: { ar: 'الأدوات', en: 'Tools' } },
  { id: 'jobs', group: 2, icon: 'briefcase', available: true, title: 'pageJobs', fallback: { ar: 'شغلي', en: 'My work' } },   // 0.27 «شغلي» (Jarvis jobs and «هيرمز»)
  { id: 'hq', group: 2, icon: 'planet', available: true, title: 'pageHq', fallback: { ar: 'المقر', en: 'Headquarters' } },   // 2أ «المقر»: the living island
  { id: 'models', group: 2, icon: 'cpu', available: true, title: 'pageModels', fallback: { ar: 'النماذج', en: 'Models' } },
  { id: 'you', group: 2, icon: 'user-circle', available: true, title: 'pageYou', fallback: { ar: 'عنك', en: 'About you' } },
  { id: 'freedom', group: 2, icon: 'toggle-right', available: true, title: 'pageFreedom', fallback: { ar: 'استقلاليتي', en: 'My freedom' } },   // 0.31
  { id: 'today', group: 2, icon: 'clock-counter-clockwise', available: true, title: 'pageToday', fallback: { ar: 'شو عملت اليوم', en: 'Today' } },
  { id: 'approvals', group: 2, icon: 'shield-check', available: true, title: 'pageApprovals', fallback: { ar: 'الصندوق', en: 'Inbox' } },   // 2ب «الصندوق»
  { id: 'sounds', group: 3, icon: 'speaker-high', available: false, title: 'pageSounds', fallback: { ar: 'الأصوات', en: 'Sounds' } },
  { id: 'prayer', group: 3, icon: 'moon-stars', available: true, title: 'pagePrayer', fallback: { ar: 'الصلاة', en: 'Prayer' } },
  { id: 'listen', group: 3, icon: 'headphones', available: true, title: 'pageListen', fallback: { ar: 'الاستماع', en: 'Listening' } },
  { id: 'activities', group: 3, icon: 'pulse', available: true, title: 'pageActivities', fallback: { ar: 'النشاطات', en: 'Activities' } },
  { id: 'general', group: 4, icon: 'sliders-horizontal', available: true, title: 'pageGeneral', fallback: { ar: 'عام', en: 'General' } },
  { id: 'privacy', group: 4, icon: 'shield-check', available: true, title: 'pagePrivacy', fallback: { ar: 'الخصوصية', en: 'Privacy' } },
  { id: 'claude', group: 4, icon: 'terminal-window', available: true, title: 'pageClaude', fallback: { ar: 'باب Claude', en: 'Claude door' } },   // 0.21 «باب Claude»
  { id: 'about', group: 5, icon: 'info', available: true, title: 'aboutTitle', fallback: { ar: `عن ${HER.plain}`, en: 'About' } },
];

/** A page's sidebar title: its string when the tables have it, else its own fallback — never the raw key
 * (the «دفتري» string lives in a page module that may load after the sidebar draws). `tr` is i18n's t. */
export function pageTitle(p, tr, lang) {
  const s = tr(p.title);
  return typeof s === 'string' && s !== p.title ? s : p.fallback[lang === 'en' ? 'en' : 'ar'];
}

/** The pages shown: available ones the host lists (caps.pages), in sidebar order. */
export function visiblePages(caps) {
  const listed = new Set((caps && caps.pages) || []);
  return pages.filter((p) => p.available && listed.has(p.id));
}
