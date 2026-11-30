// The pages (spec §6; 0.13 adds النشاطات; 0.14 adds her brain's four as their own group, mockups «الإصدار 14 —
// الذكاء»; 0.16 adds «شخصية سحر» after عقلي; 0.17 «العقل أونلاين» after شخصية سحر; 0.19 «الأدوات» after it), grouped by spacing; two stay hidden until they work (plan Ruling 1). Group 5 is the foot (about).
export const pages = [
  { id: 'sahar', group: 1, icon: 'sparkle', available: true, title: 'pageSahar' },
  { id: 'menu', group: 1, icon: 'squares-four', available: true, title: 'pageMenu' },
  { id: 'brain', group: 2, icon: 'brain', available: true, title: 'pageBrain' },
  { id: 'persona', group: 2, icon: 'smiley', available: true, title: 'pagePersona' },
  { id: 'heart', group: 2, icon: 'heart', available: true, title: 'pageHeart' },   // 0.22 «قلبها» (heart H1)
  { id: 'journal', group: 2, icon: 'book-open', available: true, title: 'pageJournal' },   // 0.26 «دفتري»
  { id: 'online', group: 2, icon: 'globe-simple', available: true, title: 'pageOnline' },
  { id: 'tools', group: 2, icon: 'wrench', available: true, title: 'pageTools' },
  { id: 'models', group: 2, icon: 'cpu', available: true, title: 'pageModels' },
  { id: 'you', group: 2, icon: 'user-circle', available: true, title: 'pageYou' },
  { id: 'today', group: 2, icon: 'clock-counter-clockwise', available: true, title: 'pageToday' },
  { id: 'sounds', group: 3, icon: 'speaker-high', available: false, title: 'pageSounds' },
  { id: 'prayer', group: 3, icon: 'moon-stars', available: true, title: 'pagePrayer' },
  { id: 'listen', group: 3, icon: 'headphones', available: true, title: 'pageListen' },
  { id: 'activities', group: 3, icon: 'pulse', available: true, title: 'pageActivities' },
  { id: 'general', group: 4, icon: 'sliders-horizontal', available: true, title: 'pageGeneral' },
  { id: 'privacy', group: 4, icon: 'shield-check', available: true, title: 'pagePrivacy' },
  { id: 'claude', group: 4, icon: 'terminal-window', available: true, title: 'pageClaude' },   // 0.21 «باب Claude»
  { id: 'about', group: 5, icon: 'info', available: true, title: 'aboutTitle' },
];

/** The pages shown: available ones the host lists (caps.pages), in sidebar order. */
export function visiblePages(caps) {
  const listed = new Set((caps && caps.pages) || []);
  return pages.filter((p) => p.available && listed.has(p.id));
}
