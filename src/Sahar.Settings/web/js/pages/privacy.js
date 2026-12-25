// الخصوصية (plan 0.10c Task 7; mockup PSettingsPrivacy): clear what you copied, the one thing that uses the internet by
// itself (the weather), and «المسح النهائي» (0.41): «فضّي الأرشيف», «انسي كل شي» and «امسح كل شي عني» (Ruling 9).
import { h, title, sub, section, group, switchRow, note, pri, dng, ghost } from '../controls.js';
import '../strings/mind-memory.js';
import '../strings/diag-capture.js';
import { netLine } from '../net-use.js';
import { shown } from '../digits.js';
import { getLang } from '../i18n.js';
import { forgotten } from './you.js';

// Which «أكيد؟» is open and what each action last said: kept across a redraw (the window coming back redraws).
const kept = { open: null, status: {} };

/** Going to another page closes an open «أكيد؟». */
export function away() { kept.open = null; }

export function render({ S, tx, set, ask, reload }) {
  // An action row that asks «أكيد؟» in place: [yes] [لا].
  function confirmable({ id, label, hint, danger, confirmText, yes, run, extra }) {
    const holder = h('div', { id });
    function ask0() {
      kept.open = kept.open === id ? null : kept.open;
      const labelEl = h('span', { class: danger ? 'action-label danger' : 'action-label', text: label });
      const btn = h('button', { class: 'action-row hv', type: 'button', id: `${id}-ask` }, labelEl,
        h('span', { class: 'desc', 'aria-live': 'polite', id: `${id}-status`, text: kept.status[id] ?? hint }));
      btn.addEventListener('click', confirm);
      holder.replaceChildren(btn);
    }
    function confirm() {
      kept.open = id;
      const yesBtn = (danger ? dng : pri)(yes, async () => {
        yesBtn.disabled = true;
        kept.open = null;
        kept.status[id] = await run();
        ask0();
        document.getElementById(`${id}-ask`)?.focus();
      }, { id: `${id}-yes`, class: danger ? 'dng' : 'pri' });
      holder.replaceChildren(h('div', { class: 'row', role: 'group', 'aria-label': label },
        h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('confirmTitle') }), h('span', { class: 'desc pr', text: confirmText })),
        h('span', { class: 'btn-row' }, yesBtn, ghost(tx('no'), () => { kept.open = null; ask0(); document.getElementById(`${id}-ask`)?.focus(); }, { id: `${id}-no` }))),
        ...(extra ? [extra()] : []));
      yesBtn.focus();
    }
    if (kept.open === id) confirm(); else ask0();
    return holder;
  }

  const clip = confirmable({
    id: 'clip', label: tx('clipClear'), hint: tx('clipHint'), confirmText: tx('clipConfirmText'), yes: tx('clipYes'),
    run: async () => {
      const r = await ask('clipboard-clear');
      return tx(r.ok ? 'clipDone' : r.error === 'in-use' ? 'clipLeft' : 'engineOff');
    },
  });
  // 0.14: the Mind's data goes too (crypto-shredded: its key first); the downloaded model only if he ticks it (default
  // keep: it holds nothing about him).
  const erase = confirmable({
    id: 'erase', label: tx('eraseAll'), hint: tx('eraseHint'), danger: true, confirmText: tx('eraseConfirmMind'), yes: tx('eraseYes'),
    extra: () => h('label', { class: 'mm-check', for: 'erase-model' },
      h('input', { type: 'checkbox', id: 'erase-model' }), h('span', { text: tx('eraseModelToo') })),
    run: async () => {
      const model = !!document.getElementById('erase-model')?.checked;
      await ask('mind-forget', { model });
      localStorage.clear();   // 2أ: what the pages kept (the number of the last report he opened)
      const wasRunning = !!S.caps.engine;
      const r = await ask('erase');
      if (!r.ok) return tx('engineOff');
      const left = r.left ?? [];
      let line = left.length ? tx('eraseLeft', { names: left.join('، ') }) : tx('eraseDone');
      if (wasRunning && r.restarted === false) line += ' ' + tx('eraseNoRestart');
      kept.status.erase = line;
      await reload();   // the page shows her as she is now: nothing about you
      return line;
    },
  });
  // ---- 0.41 «المسح النهائي»: «فضّي الأرشيف» (it names what goes, by kind, before), and «انسي كل شي» moved here from «عنك» ----
  const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
  const KINDS = [['items', 'purgeKindItems'], ['chats', 'purgeKindChats'], ['messages', 'purgeKindMessages'], ['samples', 'purgeKindSamples'], ['songs', 'purgeKindSongs']];
  const what = (c) => KINDS.filter(([k]) => c[k] > 0).map(([k, s]) => `${tx(s)}: ${num(c[k])}`).join('، ');
  const purgeAll = h('div', { id: 'purge-all' });
  let empty = false;   // privacy review note 4: an empty archive shows a closed button from the start
  function purgeAllAsk() {
    purgeAll.replaceChildren(h('div', { class: 'row' },
      h('span', { class: 'label-col' }, h('span', { class: 'action-label danger', text: tx('purgeAll') }),
        h('span', { class: 'desc', id: 'purge-all-status', 'aria-live': 'polite', text: kept.status.purgeAll ?? tx('purgeAllHint') })),
      dng(tx('purgeAllBtn'), purgeAllConfirm, { id: 'purge-all-ask', disabled: empty })));
  }
  async function purgeAllConfirm() {
    const c = await ask('mind-purge-counts');
    if (!c.ok) { kept.status.purgeAll = tx('purgeFailed'); purgeAllAsk(); return; }
    const list = what(c);
    if (!list) { kept.status.purgeAll = tx('purgeEmpty'); purgeAllAsk(); return; }
    const yes = dng(tx('purgeYes'), async () => {
      yes.disabled = true;
      // note 1: what goes is what was shown; changed meanwhile → the new counts and «أكيد؟» again
      const r = await ask('mind-purge-all', { items: c.items, chats: c.chats, messages: c.messages, samples: c.samples, songs: c.songs });
      if (r.error === 'changed') { purgeAllConfirm(); return; }
      kept.status.purgeAll = r.ok ? tx('purgeAllDone', { what: what(r) || '—' })
        : r.error === 'busy' ? tx('youPurgeBusy') : what(r) ? tx('purgePartial', { what: what(r) }) : tx('purgeFailed');
      purgeAllAsk();
      document.getElementById('purge-all-ask')?.focus();
    }, { id: 'purge-all-yes' });
    purgeAll.replaceChildren(h('div', { class: 'row', role: 'group', 'aria-label': tx('purgeAll') },
      h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('confirmTitle') }),
        h('span', { class: 'desc pr', id: 'purge-all-counts', text: list }),
        h('span', { class: 'desc pr', text: tx('purgeGone') })),
      h('span', { class: 'btn-row' }, yes, ghost(tx('no'), () => { purgeAllAsk(); document.getElementById('purge-all-ask')?.focus(); }, { id: 'purge-all-no' }))));
    yes.focus();
  }
  purgeAllAsk();
  ask('mind-purge-counts').then((c) => {
    if (!c || !c.ok || what(c)) return;   // something to go: the button stays open
    empty = true;
    kept.status.purgeAll = tx('purgeEmpty');
    purgeAllAsk();
  }, () => {});

  // «انسي كل شي» (spec §7.8), as it was on «عنك»: same ids, same words, same «أكيد؟» in place.
  const forget = h('div', { id: 'forget' });
  function forgetAsk() {
    forget.replaceChildren(h('div', { class: 'row' },
      h('span', { class: 'label-col' }, h('span', { class: 'm-danger-label', text: tx('youForget') }),
        h('span', { class: 'desc', id: 'forget-status', 'aria-live': 'polite', text: kept.status.forget ?? tx('youForgetHint') })),
      dng(tx('youForgetBtn'), forgetConfirm, { id: 'forget-ask' })));
  }
  function forgetConfirm() {
    const yes = dng(tx('youForgetBtn'), async () => {
      yes.disabled = true;
      const res = await ask('mind-forget', {});
      localStorage.clear();
      kept.status.forget = res.ok ? tx('youForgetDone') : tx('youForgetFailed');
      if (res.ok) forgotten();
      forgetAsk();
      document.getElementById('forget-ask')?.focus();
    }, { id: 'forget-yes' });
    forget.replaceChildren(h('div', { class: 'row', role: 'group', 'aria-label': tx('youForget') },
      h('span', { class: 'label-col' }, h('span', { class: 'label', text: tx('confirmTitle') }), h('span', { class: 'desc pr', text: tx('youForgetConfirm') }),
        h('span', { class: 'desc pr', id: 'forget-diary', text: tx('youForgetDiary') }),   // 0.26 (owner 30/11): the diary goes too
        h('span', { class: 'desc pr', id: 'forget-work', text: tx('youForgetWork') })),   // 0.32: and the reminders and the research
      h('span', { class: 'btn-row' }, yes, ghost(tx('no'), () => { forgetAsk(); document.getElementById('forget-ask')?.focus(); }, { id: 'forget-no' }))));
    yes.focus();
  }
  forgetAsk();

  const weather = switchRow(tx('swWeatherNet'), tx('swWeatherNetHint'), !!S.value.weatherEnabled, async (on, btn) => {
    const r = await set('weatherEnabled', on);
    if (!r.ok) {
      btn.set(!on);
      if (r.error === 'needs-city') window.sahar.nav('sahar');   // she needs your city: it is asked on her own page
    }
  }, 'weatherEnabled');
  weather.id = 'sw-weather-net';
  // 0.15 T8 «اسمح بتصويرها»: off, Windows leaves her windows out of recordings and screenshots; she follows it live.
  const capture = switchRow(tx('swCapture'), tx('swCaptureHint'), !!S.value.allowCapture, async (on, btn) => {
    const r = await set('allowCapture', on);
    if (!r.ok) btn.set(!on);
  }, 'allowCapture');
  capture.id = 'sw-capture';
  return [
    title(tx('pagePrivacy')),
    sub(netLine(S.value, tx, 'privacySubLocal', 'privacySubNet', S.caps)),   // 0.25 bug 21: truthful for his settings
    section(tx('groupClip')),
    group(clip),
    section(tx('groupNet')),
    group(weather, note(tx('netNote'))),
    section(tx('groupCapture')),
    group(capture),
    section(tx('groupPurge')),
    group(purgeAll, forget, erase),
  ];
}
