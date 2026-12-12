/* Activity log as a virtual list: the host keeps up to 2000 lines, and only the rows near the visible part of #main
   are in the page. New lines during an install update those rows instead of rendering the whole page again. */
import { $, S, esc } from './app';

export const ROW = 33;          // px, matches .log .lr in app.css
const EXTRA = 12;               // rows kept above and below the visible part, so fast scrolling doesn't show gaps
const LV: Record<string, [string, string]> = { i: ['INFO', 'i'], s: ['OK', 's'], w: ['WARN', 'w'], e: ['ERROR', 'e'] };

function rows(first: number, last: number): string {
  const n = S.log.length;
  let html = '';
  for (let i = first; i < last; i++) {
    const l = S.log[n - 1 - i];            // newest first
    const [name, cls] = LV[l.level] || LV.i;
    html += `<div class="lr"><time>${esc(l.time)}</time><span class="lv ${cls}"${l.level === 'e' ? ' style="color:var(--bad)"' : ''}>${name}</span><span class="msg" title="${esc(l.message)}">${esc(l.message)}</span></div>`;
  }
  return html;
}

/** The rows to show: those inside #main's visible part, plus EXTRA on each side. */
function range(): [number, number] {
  const n = S.log.length, box = $('log'), main = $('main');
  if (!box || !main) return [0, Math.min(n, 40)];
  const above = main.getBoundingClientRect().top - box.getBoundingClientRect().top;
  const first = Math.max(0, Math.floor(above / ROW) - EXTRA);
  return [Math.min(first, n), Math.min(n, Math.ceil((above + main.clientHeight) / ROW) + EXTRA)];
}

/** The log card for the activity page. updateLog() fills in the right rows once it's on screen. */
export function logCard(): string {
  const [first, last] = range();
  return `<div class="card log" id="log" style="height:${Math.max(1, S.log.length) * ROW}px"><div id="log-rows" style="transform:translateY(${first * ROW}px)">${rows(first, last)}</div></div>`;
}

let shown = '';
/** Puts the rows for the current scroll position in the page. Cheap when nothing changed. */
export function updateLog() {
  const box = $('log'), win = $('log-rows');
  if (!box || !win) return;
  const n = S.log.length, [first, last] = range(), key = `${n}:${first}:${last}:${S.log[n - 1]?.time}`;
  box.style.height = Math.max(1, n) * ROW + 'px';
  if (key === shown && win.childElementCount === last - first) return;
  shown = key;
  win.style.transform = `translateY(${first * ROW}px)`;
  win.innerHTML = rows(first, last);
}

let queued = false;
/** Scrolling #main and new log lines both end here; one update per frame at most. */
export function queueLogUpdate() {
  if (queued || S.page !== 'activity') return;
  queued = true;
  requestAnimationFrame(() => { queued = false; updateLog(); });
}
