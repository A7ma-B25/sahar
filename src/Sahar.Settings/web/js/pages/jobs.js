// «شغلي» (0.27 spec §10, §11): the research jobs (his question, state, steps, requests, time; «وقّف», «اكتب يلي عندك», «افتح
// النتيجة», each its own op by job id). Final fix wave S1: the page is in the sidebar only once Hermes is set up, and «هيرمز»'s
// settings (switch, keys, budget, the check) live on «العقل أونلاين» (js/hermes-ui.js), reachable before that; a line here says
// where. Western digits; text via textContent only; nothing Hermes wrote is ever shown.
import { h, title, sub, section, note, ghost, switchRow, select, row } from '../controls.js';
import { card, chip, meta } from '../mind-ui.js';
import { getLang } from '../i18n.js';
import { shown } from '../digits.js';
import { startPoll, stopPoll } from '../poll.js';
import '../strings/jobs.js';
import { CHECKS } from '../hermes-ui.js';

let gen = 0;
export function leave() {
  gen++;
  stopPoll('jobs');
}

const num = (n) => (getLang() === 'ar' ? shown(String(n)) : String(n));
const STOPPABLE = new Set(['queued', 'running', 'verifying', 'paused-quota']);
const OPENABLE = new Set(['ready', 'decided', 'failed', 'paused-quota']);
const ERRORS = new Set(['loop', 'velocity', 'approval', 'killed', 'interrupted', 'bad-report', 'bad-output', 'timeout', 'local-failed', 'quota', 'crowded', 'local-only', 'no-brain', 'local-busy']);
const HELD = new Set(['local-only', 'no-brain', 'local-busy']);   // a waiting job says why when no brain may take it

export async function render({ S, tx, ask, set }) {
  leave();
  const myGen = gen;
  let jobs = await ask('jobs.list', { refresh: 'true' });   // once: her Mind sends every job again

  // ---- the jobs ----
  const list = h('div', { class: 'jb-list', id: 'jb-list' });
  const jobNote = h('p', { class: 'jb-note', id: 'jb-note', role: 'status', 'aria-live': 'polite' });
  const secScore = h('p', { class: 'jb-note', id: 'jb-sec-score' });   // 2هـ-1: the last mark of the security department, when there is one
  const memScore = h('p', { class: 'jb-note', id: 'jb-mem-score' });   // 2هـ-2: the same for the memory department
  const memState = h('p', { class: 'note', id: 'jb-mem-state' });   // Ahmed's decision 7: why it stands still (only then)

  const act = (op, id) => async () => {
    jobNote.textContent = '';
    const r = await ask(`jobs.${op}`, { job: id });   // «id» is the request's own: the job travels as «job»
    if (!r.ok) jobNote.textContent = r.error === 'no-card' ? tx('jbOpenFailed') : tx('jbActFailed');
    await refresh();
  };

  function whyText(code) {
    if (CHECKS.has(code)) return tx(`hmCheck_${code}`);
    return ERRORS.has(code) ? tx(`jbErr_${code}`) : tx('jbErr_other', { code });
  }

  function jobRow(j) {
    const id = j.id;
    const buttons = [];
    if (STOPPABLE.has(j.state)) buttons.push(ghost(tx('jbStop'), act('stop', id), { id: `jb-stop-${id}` }));
    if (j.state === 'running' && !j.team) buttons.push(ghost(tx('jbFinish'), act('finish', id), { id: `jb-finish-${id}` }));
    if (OPENABLE.has(j.state)) buttons.push(ghost(tx('jbOpen'), act('open', id), { id: `jb-open-${id}` }));
    const stateKey = `jbState_${j.state}`;
    // final fix wave F1: a department run (team) is its label and «وقّف» only — its parts and numbers stay hidden
    const facts = j.team ? null : h('div', { class: 'jb-facts' },
      meta(tx('jbSteps', { n: num(j.steps ?? 0) }), { id: `jb-steps-${id}` }),
      meta(tx('jbReq', { n: num(j.used ?? 0) }), { id: `jb-req-${id}` }),
      meta(tx('jbTime', { n: num(j.minutes ?? 0) }), { id: `jb-time-${id}` }));
    const stateChip = chip(tx(stateKey) === stateKey ? j.state : tx(stateKey), j.state === 'failed' ? 'warn' : j.state === 'ready' || j.state === 'decided' ? 'accent' : null);
    stateChip.id = `jb-state-${id}`;
    const head = h('div', { class: 'jb-head' },
      h('p', { class: 'jb-q', id: `jb-q-${id}`, dir: 'auto', text: shown(j.question || '') }),
      h('span', { class: 'm-chips' }, stateChip, j.brain ? chip(tx(`jbBrain_${j.brain}`)) : null));
    const row = card(head, facts,
      j.error && (j.state === 'failed' || (j.state === 'queued' && HELD.has(j.error))) ? h('p', { class: 'jb-why', id: `jb-why-${id}`, text: whyText(j.error) }) : null,
      buttons.length ? h('div', { class: 'jb-actions' }, ...buttons) : null);
    row.classList.add('jb-row');
    row.id = `jb-row-${id}`;
    return row;
  }

  function drawJobs() {
    const rows = jobs.ok && Array.isArray(jobs.jobs) ? jobs.jobs : [];
    const kids = rows.map(jobRow);
    if (!rows.length) {
      // never «none» for «unknown»: with her Mind asleep an empty list says nothing about her jobs
      if (jobs.ok && jobs.engine !== false && jobs.mind === false) kids.push(h('p', { class: 'note', id: 'jb-mind-off', text: tx('jbMindOff') }));
      else if (jobs.ok && jobs.engine !== false && jobs.mind === true && jobs.listed === false) kids.push(h('p', { class: 'note', id: 'jb-loading', text: tx('jbLoading') }));   // asked, not answered yet: never «none»
      else kids.push(h('p', { class: 'note', id: 'jb-empty', text: jobs.ok && jobs.engine === false ? tx('jbEngineOff') : tx('jbEmpty') }));
    }
    list.replaceChildren(...kids);
    secScore.textContent = jobs.ok && Number.isInteger(jobs.securityScore) ? tx('jbSecScore', { n: String(jobs.securityScore) }) : '';
    memScore.textContent = jobs.ok && Number.isInteger(jobs.memoryScore) ? tx('jbMemScore', { n: String(jobs.memoryScore) }) : '';
    const why = jobs.ok ? { 'off-learning': 'jbMemOffLearning', 'off-brain': 'jbMemOffBrain' }[jobs.memoryState] : undefined;
    memState.textContent = why ? tx(why) : '';
    memState.hidden = !why;
  }
  drawJobs();

  // ---- the poll: the jobs, every 3 s ----
  let unlisted = 0;   // M1: polls in a row with her Mind up and its list answer not arrived
  async function refresh() {
    if (myGen !== gen) return;
    let next = await ask('jobs.list');
    if (myGen !== gen) return;
    const woke = next.ok && jobs.ok && next.mind === true && jobs.mind !== true;
    unlisted = next.ok && next.mind === true && next.listed === false ? unlisted + 1 : 0;
    // her Mind woke while the page is open (it had nothing to send before), or its list answer is lost (final fix wave M1:
    // «عم جيب القائمة…» forever): the list is asked again — at most every 3rd poll while it stays unanswered
    if (woke || unlisted >= 3) {
      unlisted = 0;
      const again = await ask('jobs.list', { refresh: 'true' });
      if (myGen !== gen) return;
      if (again.ok) next = again;
    }
    jobs = next;
    drawJobs();
  }
  if (myGen === gen) startPoll('jobs', refresh, 3000);

  // ---- 2د: the leaders' meeting and the exam (existing page, no new one) ----
  const meetOn = switchRow(tx('jbMeetOn'), tx('jbMeetOnHint'), S.value.meetingOn !== false, async (on) => { const r = await set('meetingOn', on); if (!r.ok) meetOn.set(!on); }, 'meetingOn');
  const meetDay = select('jb-meet-day', [0, 1, 2, 3, 4, 5, 6].map((d) => [String(d), tx(`jbDay_${d}`)]), String(S.value.meetingDay ?? 5), async (v) => { await set('meetingDay', Number(v)); });
  const examNote = h('p', { class: 'jb-note', id: 'jb-exam-note', role: 'status', 'aria-live': 'polite' });
  const exam = ghost(tx('jbExam'), async () => {
    examNote.textContent = '';
    const r = await ask('jobs.exam');   // her line comes from the department's own answer, in the chat
    examNote.textContent = r.ok ? tx('jbExamAsked') : tx('jbExamFailed');
  }, { id: 'jb-exam' });

  // 2هـ-1: the security department's exam — the same ask, with the department named; her line comes in the chat
  const secNote = h('p', { class: 'jb-note', id: 'jb-sec-note', role: 'status', 'aria-live': 'polite' });
  const secExam = ghost(tx('jbSecExam'), async () => {
    secNote.textContent = '';
    const r = await ask('jobs.exam', { dept: 'security' });
    secNote.textContent = r.ok ? tx('jbExamAsked') : tx('jbExamFailed');
  }, { id: 'jb-sec-exam' });

  // 2هـ-2: the memory department's exam — the same ask with its own department; her line comes in the chat
  const memNote = h('p', { class: 'jb-note', id: 'jb-mem-note', role: 'status', 'aria-live': 'polite' });
  const memExam = ghost(tx('jbMemExam'), async () => {
    memNote.textContent = '';
    const r = await ask('jobs.exam', { dept: 'memory' });
    memNote.textContent = r.ok ? tx('jbExamAsked') : tx('jbExamFailed');
  }, { id: 'jb-mem-exam' });

  // 2هـ-1 Task 7: the page is always there; the research parts (the job list, its exam, the Hermes line) only once Hermes is set up
  // (caps.hermes; unknown shows them). The meeting switch, its day and «قسم الأمن» always show.
  const research = S.caps?.hermes !== false;
  return [title(tx('pageJobs')), sub(tx('jbSub')),
    ...(research ? [section(tx('jbList')), list, jobNote] : []),
    section(tx('jbMeetSection')), meetOn, row(tx('jbMeetDay'), meetDay, { forId: 'jb-meet-day' }),
    ...(research ? [row(tx('jbExam'), exam, { desc: tx('jbExamHint') }), examNote] : []),
    section(tx('jbSecSection')), row(tx('jbSecExam'), secExam, { desc: tx('jbSecExamHint') }), secScore, secNote,
    section(tx('jbMemSection')), memState, row(tx('jbMemExam'), memExam, { desc: tx('jbMemExamHint') }), memScore, memNote,
    ...(research ? [note(tx('jbHermesWhere'))] : [])];
}
