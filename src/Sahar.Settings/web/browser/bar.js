// 0.32.1 her browser window's bar: our own page, apart from the page she reads. It says what she does and holds «وقّفي».
export const strings = {
  ar: { title: 'سحر عم تدوّر', stop: 'وقّفي' },
  en: { title: 'Sahar is searching', stop: 'Stop' },
};

function apply(lang, dark) {
  const s = strings[lang] ?? strings.ar;
  document.documentElement.lang = lang === 'en' ? 'en' : 'ar';
  document.documentElement.dir = lang === 'en' ? 'ltr' : 'rtl';
  document.documentElement.dataset.theme = dark ? 'dark' : 'light';
  document.getElementById('title').textContent = s.title;
  document.getElementById('stop').textContent = s.stop;
}

if (typeof document !== 'undefined') {
  apply('ar', false);
  document.getElementById('stop').addEventListener('click', () => window.chrome?.webview?.postMessage('stop'));
  window.chrome?.webview?.addEventListener('message', (e) => apply(e.data?.lang, e.data?.dark === true));
}
