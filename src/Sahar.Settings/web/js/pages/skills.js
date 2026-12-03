// «مهاراتي» (0.28, spec 2026-11-30 Mark IV §4.3; owner 30/11): a link or a file of his to study, the sources with their
// progress and summary, and her skills with stage, test mark, what works and what fails. Deleting and «انسي هالمهارة» ask
// first. The file picker is Windows' own (no path reaches this page); text via textContent only.
import { h, title, sub, section, group, note, ghost, pri, dng, input } from '../controls.js';
import { card, chip, chips, meta, bar } from '../mind-ui.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { startPoll, stopPoll } from '../poll.js';
import '../strings/learn.js';

let gen = 0;
export function leave() {
  gen++;
  stopPoll('skills');
}

const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
const PASS = 4;   // StudyRunner.Pass: under it she did not understand it
const ADD_ERRORS = { already: 'skAlready', 'bad-link': 'skBadLink', kind: 'skBadKind' };

export async function render({ tx, ask }) {
  leave();
  const myGen = gen;
  let data = null;
  let key = '';
  let asking = null;   // the one delete or forget that waits for his yes

  const status = h('p', { class: 'sk-status', id: 'sk-status', role: 'status', 'aria-live': 'polite' });
  const sources = h('div', { class: 'sk-list', id: 'sk-sources' });
  const skills = h('div', { class: 'sk-list', id: 'sk-skills' });
  const say = (text) => { status.textContent = text; };

  // ---- a new thing to study ----
  const link = input({ id: 'sk-link', placeholder: 'https://', label: tx('skLink') });
  link.setAttribute('dir', 'ltr');
  async function give(type, args) {
    say('');
    const r = args ? await ask(type, args) : await ask(type);
    if (r.ok) say(tx('skAdded'));
    else if (r.error !== 'cancelled') say(tx(ADD_ERRORS[r.error] || 'skFailed'));
    await refresh();
    return r.ok;
  }
  async function giveLink() {
    const v = link.value.trim();
    if (v && await give('mind-learn-link', { link: v })) link.value = '';
  }
  link.addEventListener('keydown', (e) => { if (e.key === 'Enter') giveLink(); });
  const add = group(
    h('div', { class: 'sk-add' }, link, h('span', { class: 'btn-row' },
      pri(tx('skAddLink'), giveLink, { id: 'sk-add-link' }),
      ghost(tx('skAddFile'), () => give('mind-learn-file'), { id: 'sk-add-file' }))),
    note(tx('skKinds')), status);

  // ---- a button that asks first ----
  function sure(id, label, question, yes, act) {
    if (asking !== id) return ghost(tx(label), () => { asking = id; draw(); document.getElementById(`${id}-no`)?.focus(); }, { id });
    return h('span', { class: 'sk-sure', role: 'group' },
      h('span', { class: 'desc', text: tx(question) }),
      dng(tx(yes), async () => {
        asking = null;
        const r = await act();
        say(r.ok || r.error === 'not-found' ? '' : tx('skFailed'));
        await refresh(true);
      }, { id: `${id}-yes` }),
      ghost(tx('skNo'), () => { asking = null; draw(); document.getElementById(id)?.focus(); }, { id: `${id}-no` }));
  }

  function sourceCard(s) {
    const label = tx(`skState_${s.state}`);
    const passed = s.state === 'ready' && s.quiz >= PASS;
    const state = chip(s.state === 'ready' && s.quiz !== null ? tx(passed ? 'skDone' : 'skQuiz', { n: num(s.quiz) }) : label, s.state === 'failed' ? 'warn' : passed ? 'accent' : null);
    const problem = `skProblem_${s.problem}`;
    const open = s.state === 'studying' || s.state === 'queued';
    const [part, words] = !open ? [0, null]
      : s.total > 0 ? [s.done / s.total, tx('skProgress', { n: num(s.done), total: num(s.total) })]
        : s.readTotal > 0 ? [s.read / s.readTotal, tx('skReading', { n: num(Math.floor((s.read / s.readTotal) * 100)) })] : [0, null];
    const progress = words ? bar(part * 100, words) : null;
    const el = card(
      h('div', { class: 'sk-head' }, h('p', { class: 'sk-name', dir: 'auto', text: s.label }),
        chips(chip(tx(`skKind_${s.kind}`)), chip(tx(s.his ? 'skHis' : 'skPublic'), s.his ? 'moon' : null), state)),
      progress,
      words ? meta(words) : null,
      s.state === 'failed' ? h('p', { class: 'sk-why', text: tx(tx(problem) === problem ? 'skProblem_other' : problem) }) : null,
      s.summary ? h('p', { class: 'sk-text', dir: 'auto', text: s.summary }) : null,
      h('div', { class: 'btn-row' },
        s.state === 'failed' || (s.state === 'ready' && !passed) ? ghost(tx('skRetry'), () => give('mind-learn-retry', { source: s.id }), { id: `sk-retry-${s.id}` }) : null,
        sure(`sk-delete-${s.id}`, 'skDelete', 'skDeleteAsk', 'skDeleteYes', () => ask('mind-learn-delete', { source: s.id }))));
    el.id = `sk-source-${s.id}`;
    return el;
  }

  const lines = (head, list) => (list.length
    ? [h('h3', { class: 'sk-sub', text: tx(head) }), h('ul', { class: 'sk-lines' }, ...list.map((l) => h('li', { dir: 'auto', text: l })))]
    : []);

  function skillCard(s) {
    const el = card(
      h('div', { class: 'sk-head' }, h('p', { class: 'sk-name', dir: 'auto', text: s.name }),
        chips(chip(tx(`skStage_${s.stage}`), s.stage === 'studying' ? null : 'accent'), s.help ? chip(tx('skHelp'), 'warn') : null)),
      s.description ? h('p', { class: 'sk-text', dir: 'auto', text: s.description }) : null,
      meta([tx(`skOrigin_${s.origin}`), s.quiz === null ? null : tx('skQuiz', { n: num(s.quiz) })].filter(Boolean).join(' · ')),
      ...lines('skWorks', s.works), ...lines('skFails', s.fails),
      h('div', { class: 'btn-row' }, sure(`sk-forget-${s.slug}`, 'skForget', 'skForgetAsk', 'skForgetYes', () => ask('mind-learn-forget', { skill: s.slug }))));
    el.id = `sk-skill-${s.slug}`;
    return el;
  }

  const none = (id, text) => h('p', { class: 'note', id, text: tx(text) });
  function draw() {
    const src = (data && data.sources) || [];
    const sk = (data && data.skills) || [];
    sources.replaceChildren(...(src.length ? src.map(sourceCard) : [none('sk-sources-empty', 'skSourcesEmpty')]));
    skills.replaceChildren(...(sk.length ? sk.map(skillCard) : [none('sk-skills-empty', 'skSkillsEmpty')]));
  }

  async function refresh(force = false) {
    const r = await ask('mind-learn');
    if (myGen !== gen || !r.ok) return;
    const now = JSON.stringify([r.skills, r.sources]);
    data = r;
    if (now === key && !force) return;   // nothing changed: his place and focus stay
    key = now;
    draw();
  }
  await refresh(true);
  if (!data) draw();
  if (myGen === gen) startPoll('skills', () => refresh(), 3000);

  return [title(tx('skTitle')), sub(tx('skSub')),
    section(tx('skNew')), add,
    section(tx('skSources')), sources,
    section(tx('skSkills')), skills];
}
