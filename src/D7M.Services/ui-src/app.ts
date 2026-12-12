import { logCard, queueLogUpdate, updateLog } from './vlog';
import { MODALS, PAGES } from './features';
import type { Settings, State } from './types';
import { LANGS, dirOf, fmt, meta, strings } from './i18n';
import { EVENTS, PAGE_LOAD, selfUpdateBadge, selfUpdateRow, updatable } from './features';
import { rbarInner, renderRbar, secCard } from './security';
/* D7M Services · UI. Talks to the C# backend through chrome.webview messages. */

// Elements the UI looks up by id. Typed as an input so .value and .disabled read simply; callers check for null where the element may be absent.
export const $ = (id: string) => document.getElementById(id) as HTMLInputElement;
export const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' } as Record<string, string>)[c]);
export const sleep = ms => new Promise(r => setTimeout(r, ms));
export const LOGO = `<svg viewBox="0 0 64 64"><path d="M32 3 57 17.5v29L32 61 7 46.5v-29Z" fill="#6A4CFF"/><path d="M32 7.6 53 19.8v24.4L32 56.4 11 44.2V19.8Z" fill="none" stroke="#fff" stroke-opacity=".22"/><path fill="#fff" fill-rule="evenodd" d="M19 18h14c8.8 0 14 5.8 14 14s-5.2 14-14 14H19Zm7 6v16h6.5c4.6 0 7.5-3.1 7.5-8s-2.9-8-7.5-8Z"/><path d="M41 12h5L29 52h-5Z" fill="#6A4CFF"/><path d="M43 12h3L29 52h-3Z" fill="#E7C77B" fill-opacity=".9"/></svg>`;

export const S: State = {
  lang: 'en', theme: 'light', page: 'apps', filter: 'all', q: '',
  apps: [], jobs: {}, queue: [], hw: null, tools: [], mbps: 0, online: true, admin: true, svc: [], svcAt: Date.now(),
  php: null, branches: null, pm: null, em: null, ed: null, maria: null, confirm: null,
  platform: 'windows', drv: { state: 0, wu: [], err: null }, log: [], settings: null, modal: null, mAnim: false, version: new URLSearchParams(location.search).get('v') || '', busy: {},
};
export const t = (k: string) => strings(S.lang)[k];
export const tf = (k: string, ...a: unknown[]) => fmt(S.lang, strings(S.lang)[k], a);

// ---------------------------------------------------------------- bridge
// Windows: WebView2 (chrome.webview, JSON objects). Linux: Photino/WebKitGTK (window.external, JSON strings).
export const wv2 = !!(window.chrome && window.chrome.webview);
export const photino = !wv2 && !!(window.external && typeof window.external.sendMessage === 'function');
export const hasHost = wv2 || photino;
export const pending = new Map();
let seq = 0;
export function call(cmd: string, args?: object): Promise<any> {
  if (!hasHost) return window.Mock ? window.Mock.call(cmd, args || {}) : Promise.reject(new Error('No host'));
  return new Promise((res, rej) => {
    const id = 'm' + (++seq);
    pending.set(id, { res, rej });
    const msg = { id, cmd, args: args || {} };
    wv2 ? window.chrome!.webview!.postMessage(msg) : window.external.sendMessage!(JSON.stringify(msg));
  });
}
export function onHostMessage(m) {
  if (m.id && pending.has(m.id)) {
    const p = pending.get(m.id); pending.delete(m.id);
    m.ok ? p.res(m.data) : p.rej(new Error(m.error || 'Failed'));
  } else if (m.evt) onEvent(m.evt, m.data);
}
if (wv2) window.chrome!.webview!.addEventListener('message', e => onHostMessage(e.data));
if (photino) window.external.receiveMessage!(s => { try { onHostMessage(JSON.parse(s)); } catch { } });
export const LNX = () => S.platform === 'linux';

// ---------------------------------------------------------------- light mode
/** True when this PC looks weak: 4 or fewer CPU threads, or 4 GB of memory or less (Chromium reports memory, WebKit doesn't). */
export function weakPc(): boolean {
  const mem = (navigator as Navigator & { deviceMemory?: number }).deviceMemory;
  return (navigator.hardwareConcurrency || 8) <= 4 || (mem !== undefined && mem <= 4);
}
/** Light mode drops transitions, decorative motion and blur, and polls the host less often. */
export const lite = () => S.settings?.lite === 'on' || ((S.settings?.lite ?? 'auto') === 'auto' && weakPc());
export function applyLite() { document.documentElement.toggleAttribute('data-lite', lite()); }
export function setPlatform(p) { if (p) { S.platform = p; document.documentElement.dataset.platform = p; } }
export async function act(fn, errPrefix?) {
  try { return await fn(); }
  catch (e) { toast((errPrefix ? errPrefix + ': ' : '') + e.message, true); }
}

// ---------------------------------------------------------------- helpers
export const fmtMb = mb => mb >= 1000 ? (mb / 1024).toFixed(1) + ' GB' : Math.max(1, Math.round(mb)) + ' MB';
export const fmtB = b => fmtMb(b / 1048576);
export const appById = id => S.apps.find(a => a.id === id);
export const isLive = j => j && (j.state === 'queued' || j.state === 'active');
let toastTimer = 0;
export function toast(msg, bad?) {
  const e = $('toast');
  $('toast-t').textContent = msg;
  $('toast-ic').className = 'ti ' + (bad ? 'ti-alert-circle' : 'ti-circle-check');
  $('toast-ic').style.color = bad ? 'var(--bad)' : 'var(--ok)';
  e.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => e.classList.remove('show'), bad ? 5000 : 2600);
}
export function upt(s) {
  if (s == null) return '—';
  const h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60);
  return tf('uptHM', h, m);
}
export function pill(st) {
  const m = { installed: ['ok', 'installed'], missing: ['bad', 'missing'], queued: ['q', 'queued'], download: ['run', 'downloading'],
    install: ['run', 'installing'], pkg: ['run', 'pkgPh'], failed: ['fail', 'failed'], running: ['ok', 'running'], stopped: ['bad', 'stopped'] };
  const [c, k] = m[st] || m.missing;
  return `<span class="pill ${c}">${t(k)}</span>`;
}
export function jobState(key, installed) {
  const j = S.jobs[key];
  if (j && j.state === 'queued') return 'queued';
  if (j && j.state === 'active') return j.phase;
  if (j && j.state === 'failed') return 'failed';
  return installed ? 'installed' : 'missing';
}
// winget tools, native packages and hands-free driver jobs report only an install phase
export const ONE_STEP = ['winget', 'native', 'vendor', 'wuall'];
export function jobFrac(j) {
  const w = j.kind === 'pkgs' ? { pkg: [0, 1] } : ONE_STEP.includes(j.kind) ? { download: [0, 0], install: [0, 1] }
    : j.kind === 'wu' ? { download: [0, .3], install: [.3, .7] }
    : j.hasPkgs ? { download: [0, .5], install: [.5, .3], pkg: [.8, .2] } : { download: [0, .6], install: [.6, .4] };
  const [s, l] = w[j.phase] || [0, 1];
  return s + l * Math.min(j.p, 100) / 100;
}

// ---------------------------------------------------------------- progress block
export function progHTML(j) {
  const ph = j.phase, p = Math.floor(Math.min(j.p, 100));
  let row;
  if (ph === 'download') {
    const left = j.speed > 0 && j.total > 0 ? Math.max(1, Math.ceil((j.total - j.got) / j.speed)) : null;
    row = `<span>${j.total > 0 ? `${fmtB(j.got)} ${t('of')} ${fmtB(j.total)}` : esc(j.detail || '')}</span><span style="direction:ltr">${j.speed > 0 ? (j.speed / 1048576).toFixed(1) + ' MB/s' : ''}${left ? ` · ${left > 90 ? Math.ceil(left / 60) + ' ' + t('min') : left + t('sec')} ${t('left')}` : ''}</span>`;
  } else if (ph === 'install') {
    row = `<span style="direction:ltr;overflow:hidden;text-overflow:ellipsis;white-space:nowrap">${esc(j.detail || t('silent'))}</span>`;
  } else {
    const parts = (j.detail || '').split('|');
    row = parts.length === 3 ? `<span>${tf('pkgRow', `<span class="mono">${esc(parts[0])}</span>`, parts[1], parts[2])}</span>` : '<span></span>';
  }
  const order = ['download', 'install', 'pkg'], ci = order.indexOf(ph);
  let st = j.kind === 'pkgs' ? [['pkg', 'packages']] : ONE_STEP.includes(j.kind) ? [['install', 'installing']] : [['download', 'downloading'], ['install', 'installing']];
  if (j.hasPkgs && j.kind === 'app') st.push(['pkg', 'packages']);
  const steps = st.map(s => { const k = order.indexOf(s[0]); return `<span class="${k < ci ? 'done' : k === ci ? 'now' : ''}"><i class="ti ${k < ci ? 'ti-check' : 'ti-point-filled'}"></i>${t(s[1])}</span>`; }).join('');
  const ic = ph === 'download' ? 'ti-cloud-download' : ph === 'install' ? 'ti-settings-cog' : 'ti-puzzle';
  const cancel = ph === 'download' ? `<button class="icon-btn tip" data-tip="${t('cancel')}" style="height:22px;min-width:22px;padding:0" onclick="cancelJob('${j.key}')"><i class="ti ti-x" style="font-size:14px"></i></button>` : '';
  return `<div class="prog" data-prog="${esc(j.key)}">
    <div class="row"><span class="ph"><i class="ti ${ic}" style="color:var(--cyan)"></i>${t(ph === 'download' ? 'downloading' : ph === 'install' ? 'installing' : 'pkgPh')}</span><span style="display:flex;align-items:center;gap:6px"><b>${p}%</b>${cancel}</span></div>
    <div class="bar ${ph === 'download' ? 'cy' : ''}"><i style="width:${p}%"></i></div>
    <div class="row" style="font-size:11.5px;gap:10px">${row}</div>
    <div class="steps">${steps}</div>
  </div>`;
}
export function dockHTML() {
  const q = S.queue;
  if (!q.some(isLive)) return '';
  const total = q.length, done = q.filter(j => !isLive(j)).length, active = q.find(j => j.state === 'active');
  const pct = Math.floor((done + (active ? jobFrac(active) : 0)) / total * 100);
  return `<div class="dock" id="dock"><span class="lbl"><span class="spin"></span>${tf('dockRun', Math.min(total, done + 1), total)} <small>· ${esc(active ? active.label : '')}</small></span><div class="bar"><i id="dock-bar" style="width:${pct}%"></i></div><b id="dock-p">${pct}%</b></div>`;
}

// ---------------------------------------------------------------- apps page
export function appCard(a) {
  const st = jobState(a.id, a.installed), j = S.jobs[a.id];
  const active = ['download', 'install', 'pkg'].includes(st);
  const ed = !LNX() && (a.id === 'atom' || a.id === 'pulsar'), isPhp = !LNX() && a.id === 'php';
  let foot;
  if (active) foot = progHTML(j);
  else if (st === 'queued') foot = `<div class="app-foot"><span class="ver">${fmtMb(a.sizeMb)} · ${a.kind}</span><button class="btn sm ghost" onclick="cancelJob('${a.id}')"><i class="ti ti-x"></i>${t('cancel')}</button></div>`;
  else if (a.installed) {
    const btns = isPhp ? `<button class="btn sm sec" onclick="openPhp()"><i class="ti ti-plus"></i>${t('addV')}</button>`
      : ed ? `<button class="btn sm sec" onclick="openPkg('${a.id}')"><i class="ti ti-puzzle"></i>${t('packages')}</button>${a.canOpen ? `<button class="btn sm sec" style="margin-inline-start:0" onclick="openApp('${a.id}')"><i class="ti ti-external-link"></i>${t('open')}</button>` : ''}`
      : a.canOpen ? `<button class="btn sm sec" onclick="openApp('${a.id}')"><i class="ti ti-external-link"></i>${t('open')}</button>` : '';
    const ver = isPhp || !a.version ? '' : (/^\d/.test(a.version) ? 'v' : '') + esc(a.version);
    const upd = a.updatable ? `<button class="btn sm pri" onclick="installApps(['${a.id}'],{})"><i class="ti ti-arrow-up-circle"></i>${t('update')}</button>` : '';
    foot = `<div class="app-foot"><span class="ver" title="${esc(a.path || '')}">${ver}</span>${upd ? upd.replace('btn sm pri', 'btn sm pri" style="margin-inline-start:auto') : ''}${upd ? btns.replace('btn sm sec"', 'btn sm sec" style="margin-inline-start:0"') : btns}</div>`;
  } else {
    const label = st === 'failed' ? `<i class="ti ti-refresh"></i>${t('retry')}` : isPhp ? `<i class="ti ti-versions"></i>${t('chooseV')}` : `<i class="ti ti-download"></i>${t('install')}`;
    foot = `${st === 'failed' && j?.error ? `<div class="errtxt" title="${esc(j.error)}">${esc(j.error)}</div>` : ''}<div class="app-foot"><span class="ver">${isPhp ? '7.0 → ' + esc(S.branches?.[0]?.branch || 'latest') + ' · ZIP' : fmtMb(a.sizeMb) + ' · ' + a.kind}</span><button class="btn sm pri" onclick="startApp('${a.id}')">${label}</button></div>`;
  }
  let extra = '';
  if (a.id === 'vs') extra = `<div class="meta">${(S.settings?.vsWorkloads || []).map(w => `<span class="tag">${esc(VS_WL.find(x => x[0] === w)?.[1] || w)}</span>`).join('')}</div>`;
  else if (isPhp && a.installed && S.php) extra = `<div class="meta">${S.php!.installed.map(x => `<span class="tag" style="${x.branch === S.php!.active ? 'border-color:var(--primary);color:var(--primary)' : ''}">PHP ${esc(x.version)}</span>`).join('')}</div>`;
  else if (a.legacy || (a.installed && a.updatable && a.latest))
    extra = `<div class="meta">${a.legacy ? `<span class="pill gold"><i class="ti ti-archive"></i>Legacy</span>` : ''}${a.installed && a.latest && !a.legacy ? `<span class="tag">${esc(tf('latestV', a.latest))}</span>` : ''}</div>`;
  return `<div class="card app ${active ? 'active' : ''}" data-id="${a.id}">
    <div class="app-top"><div class="logo"><i class="ti ${a.icon}"></i></div><span class="st">${a.updatable && st === 'installed' ? `<span class="pill gold" style="margin-inline-end:6px">${t('updateAvail')}</span>` : ''}${pill(st)}</span>${a.custom && !active && st !== 'queued' ? `<button class="icon-btn tip" data-tip="${t('removeFromList')}" style="height:24px;min-width:24px;padding:0;margin-inline-start:4px" onclick="removeCustom('${a.id}')"><i class="ti ti-x" style="font-size:14px"></i></button>` : ''}</div>
    <div style="min-width:0"><h3 title="${esc(a.name)}"><bdi>${esc(a.name)}</bdi></h3><p>${esc(t('desc')[a.id] || (a.custom ? 'winget · ' + a.src : ''))}</p></div>
    ${extra}${foot}</div>`;
}
export function pgApps() {
  const n = S.apps.filter(a => a.installed).length, miss = S.apps.filter(a => !a.installed);
  const pct = S.apps.length ? Math.round(n / S.apps.length * 100) : 0, C = 2 * Math.PI * 36;
  const dl = miss.filter(a => !isLive(S.jobs[a.id])).reduce((s, a) => s + a.sizeMb, 0);
  const measured = S.mbps > 1, mbps = measured ? S.mbps : 100;
  const mins = Math.max(1, Math.round(dl * 8 / mbps / 60 + miss.length * 1.2));
  const q = S.q.trim().toLowerCase();
  const list = S.apps.filter(a => (S.filter === 'all' || (S.filter === 'upd' ? a.updatable : S.filter === 'inst' ? a.installed : !a.installed)) && (!q || a.name.toLowerCase().includes(q) || (t('desc')[a.id] || '').toLowerCase().includes(q)));
  const missNotQueued = miss.filter(a => !isLive(S.jobs[a.id]));
  const failed = S.bootErr && !S.apps.length;
  return `<div class="fade">
  <div class="head"><div><div class="eyebrow">${t('appsEy')}</div><h1>${t('appsH')}</h1><p class="lead">${t('appsL')}</p></div>
  <div style="display:flex;gap:8px;flex-wrap:wrap;justify-content:flex-end">
   <button class="btn sec" onclick="openAddApp()"><i class="ti ti-plus"></i>${t('addApp')}</button>
   ${updatable().length ? `<button class="btn sec" onclick="updateAll()"><i class="ti ti-arrow-up-circle"></i>${t('updateAll')} · ${updatable().length}</button>` : ''}
   ${!LNX() && S.apps.length ? `<button class="btn sec" onclick="openHandsFree()"><i class="ti ti-robot"></i>${t('handsFree')}</button>` : ''}
   ${missNotQueued.length ? `<button class="btn pri" onclick="installAll()"><i class="ti ti-bolt"></i>${t('installAll')} · ${missNotQueued.length}</button>` : ''}</div></div>
  ${failed ? '' : `<div class="hero">
   <div class="card ring"><svg viewBox="0 0 84 84"><circle cx="42" cy="42" r="36" fill="none" stroke="var(--border)" stroke-width="8"/><circle cx="42" cy="42" r="36" fill="none" stroke="var(--primary)" stroke-width="8" stroke-linecap="round" stroke-dasharray="${C}" stroke-dashoffset="${C * (1 - pct / 100)}" style="transition:stroke-dashoffset .5s"/></svg><div><div class="big">${pct}%</div><div style="font-size:12px;color:var(--muted)">${t('ready')}</div></div></div>
   <div class="card stat"><small><i class="ti ti-circle-check" style="color:var(--ok)"></i>${t('stApps')}</small><b>${n}<span style="font-size:15px;color:var(--faint)"> / ${S.apps.length}</span></b><em>${tf('missingN', miss.length)}</em></div>
   <div class="card stat"><small><i class="ti ti-cloud-download" style="color:var(--cyan)"></i>${t('stDown')}</small><b style="direction:ltr;text-align:start">${dl ? fmtMb(dl) : '0 MB'}</b><em>${t('sequential')}</em></div>
   <div class="card stat"><small><i class="ti ti-clock" style="color:var(--gold)"></i>${t('stTime')}</small><b>~${dl ? mins : 0} <span style="font-size:14px">${t('min')}</span></b><em>${measured ? tf('atSpeed', Math.round(mbps)) : t('speedUnknown')}</em></div>
  </div>
  <div class="toolbar">${['all', 'inst', 'miss', 'upd'].filter(f => f !== 'upd' || S.apps.some(a => a.updatable)).map(f => `<button class="chip ${S.filter === f ? 'on' : ''}" onclick="S.filter='${f}';render()">${t(f === 'all' ? 'all' : f === 'inst' ? 'fInst' : f === 'upd' ? 'updatesF' : 'fMiss')}<span>${f === 'all' ? S.apps.length : f === 'inst' ? n : f === 'upd' ? S.apps.filter(a => a.updatable).length : miss.length}</span></button>`).join('')}</div>`}
  ${failed ? errCard(t('bootLoadFail'), S.bootErr, 'boot()') : list.length ? `<div class="grid">${list.map(appCard).join('')}</div>` : `<div class="card empty">${esc(tf('noMatch', S.q))}</div>`}
  ${dockHTML()}</div>`;
}
export function startApp(id) {
  if (LNX()) return installApps([id]);
  if (id === 'php') return openPhp();
  if (id === 'atom' || id === 'pulsar') return openPkg(id);
  if (id === 'maria') return openMaria([id]);
  installApps([id]);
}
export function installApps(ids, options?) {
  ids.forEach(id => { S.jobs[id] = { key: id, kind: 'app', label: appById(id)?.name || id, state: 'queued', phase: 'download', p: 0 }; });
  render();
  act(() => call('install', { ids, options: options || {} }));
}
export function installAll() {
  const ids = S.apps.filter(a => !a.installed && !isLive(S.jobs[a.id])).map(a => a.id);
  if (!ids.length) return;
  if (ids.includes('maria') && !LNX()) return openMaria(ids);
  installApps(ids, defaultOptions(ids));
}
export function defaultOptions(ids) {
  const o: Record<string, any> = {};
  if (ids.includes('php') && S.pm) {
    const inst = (S.php?.installed || []).map(x => x.branch);
    const picks = Object.entries(S.pm.sel).filter(([b]) => !inst.includes(b)).map(([branch, version]) => ({ branch, version, ts: S.pm.ts, arch: S.pm.arch }));
    if (picks.length) o.php = { picks, active: S.pm.active };
  }
  return o;
}
export function cancelJob(key) { act(() => call('cancel', { key })); }
export function openApp(id) { act(() => call('app.open', { id })); }

// ---------------------------------------------------------------- services page
export function svcOf(k) { return S.svc.find(s => s.key === k); }
// phpMyAdmin runs inside Apache at /phpmyadmin: "on" is its alias in httpd.conf, "running" means Apache is serving it.
export function pmaCard() {
  const s = svcOf('pma'), ap = svcOf('apache');
  if (!s || !s.installed) {
    const st = jobState('pma', false), j = S.jobs.pma;
    const acts = ['download', 'install'].includes(st) ? progHTML(j)
      : st === 'queued' || !ap?.installed ? '' : `<div class="acts"><button class="btn pri" onclick="startApp('pma')"><i class="ti ti-download"></i>${t('install')}</button></div>`;
    return `<div class="card svc">
      <div class="svc-h"><div class="logo"><i class="ti ti-table"></i></div><div style="flex:1;min-width:0"><h3>phpMyAdmin</h3><p>${t(ap?.installed ? 'pmaInstall' : 'pmaNeedApache')}</p></div>${pill(st)}</div>${acts}</div>`;
  }
  const on = s.autoStart, live = s.running, busy = S.busy.pma;
  const url = `http://localhost${s.ports[0] && s.ports[0] !== 80 ? ':' + s.ports[0] : ''}/phpmyadmin/`;
  const alert = !on ? `<div class="alert"><i class="ti ti-plug-connected-x"></i><span>${t('pmaOff')}</span></div>`
    : !ap?.running ? `<div class="alert"><i class="ti ti-alert-triangle"></i><span style="flex:1">${t('pmaApacheDown')}</span><button class="btn sm sec" onclick="svcDo('apache','start')">${t('start')} Apache</button></div>`
    : `<div class="alert" style="background:var(--ok-soft);color:var(--ok)"><i class="ti ti-shield-check"></i><span>${t('pmaLocal')}</span></div>`;
  const links = s.files.map(f => `<button class="tip" data-tip="${esc(f.path)}" onclick="openEd('pma','${esc(f.name)}')"><i class="ti ti-file-code"></i><span class="mono">${esc(f.name)}</span></button>`).join('');
  return `<div class="card svc">
    <div class="svc-h"><div class="logo"><i class="ti ti-table"></i></div><div style="flex:1;min-width:0"><h3>phpMyAdmin ${esc(s.version || '')}</h3><p><span class="dot ${live ? '' : 'off'}"></span>${t(live ? 'running' : 'stopped')} · <span class="mono">/phpmyadmin</span></p></div>
     <div class="svc-tools"><button class="icon-btn tip" data-tip="${esc(s.dir)}" onclick="openFolder(${JSON.stringify(s.dir).replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i></button><button class="icon-btn tip" data-tip="${t('editCfg')}" onclick="openEd('pma')"><i class="ti ti-code"></i></button></div></div>
    <div class="kv"><div><small>${t('port')}</small><b>${s.ports.join(' · ') || '—'}</b></div><div><small>${t('pmaAccess')}</small><b>${t('pmaLocalOnly')}</b></div><div><small>MariaDB</small><b>${t(svcOf('maria')?.running ? 'running' : 'stopped')}</b></div></div>
    ${alert}
    <div class="acts"><button class="btn pri" ${live ? '' : 'disabled'} onclick="openUrl('${url}')"><i class="ti ti-external-link"></i>${t('pmaOpen')}</button>
     <button class="btn sec" style="flex:1" onclick="openEd('pma','config.inc.php')"><i class="ti ti-settings"></i>${t('pmaSettings')}</button></div>
    <div class="links">${links}</div>
    <div class="toggle"><span>${t('pmaEnable')}</span>${busy ? '<span class="spin"></span>' : `<button class="sw ${on ? 'on' : ''}" onclick="pmaEnable(${!on})"></button>`}</div>
  </div>`;
}
export async function pmaEnable(on) {
  S.busy.pma = 'toggle'; render();
  try { await call('pma.enable', { on }); toast('phpMyAdmin · ' + t(on ? 'running' : 'stopped')); } catch (e) { toast(e.message, true); }
  S.busy.pma = null; await refreshSvc();
}
export function svcCard(k) {
  const s = svcOf(k) || { key: k, installed: false, files: [], ports: [] };
  const isA = k === 'apache', app = appById(isA ? 'apache' : 'maria') || { id: isA ? 'apache' : 'maria', name: isA ? 'Apache' : 'MariaDB', icon: isA ? 'ti-feather' : 'ti-database' };
  const label = isA ? 'Apache' : 'MariaDB';
  if (!s.installed) {
    const st = jobState(app.id, false), j = S.jobs[app.id];
    return `<div class="card svc">
      <div class="svc-h"><div class="logo"><i class="ti ${app.icon}"></i></div><div style="flex:1;min-width:0"><h3>${esc(app.name)}</h3><p>${tf('svcInstall', label)}</p></div>${pill(st)}</div>
      ${['download', 'install', 'pkg'].includes(st) ? progHTML(j) : st === 'queued' ? '' : `<div class="acts"><button class="btn pri" onclick="startApp('${app.id}')"><i class="ti ti-download"></i>${t('install')}</button></div>`}</div>`;
  }
  const on = s.running, busy = S.busy[k];
  const elapsed = Math.floor((Date.now() - S.svcAt) / 1000);
  const conflict = s.portConflict ? s.portConflict.split('|') : null;
  const links = s.files.map(f => `<button class="tip" data-tip="${esc(f.path)}" onclick="openEd('${k}','${esc(f.name)}')"><i class="ti ${f.readOnly ? 'ti-file-text' : 'ti-file-code'}"></i><span class="mono">${esc(f.name)}</span></button>`).join('')
    + (isA ? `<button onclick="openUrl('http://localhost${s.ports[0] && s.ports[0] !== 80 ? ':' + s.ports[0] : ''}/')"><i class="ti ti-world"></i><span class="mono">localhost</span></button><button class="tip" data-tip="${esc(s.docRoot || s.dir + '\\htdocs')}" onclick="openFolder(${JSON.stringify(s.docRoot || s.dir + '\\htdocs').replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i><span class="mono">htdocs</span></button>`
      : LNX() ? '' : `<button onclick="act(()=>call('heidi'))"><i class="ti ti-table"></i><span class="mono">HeidiSQL</span></button><button class="${on ? '' : 'tip'}" data-tip="${t('startFirst')}" ${on ? '' : 'disabled'} onclick="openMpw()"><i class="ti ti-key"></i><span>${t('mpwT')}</span></button>`);
  let alert = '';
  if (s.pending) alert = `<div class="alert"><i class="ti ti-refresh-alert"></i><span style="flex:1">${on ? tf('needRestart', label) : t('applyNext')}</span>${on ? `<button class="btn sm sec" onclick="svcDo('${k}','restart')">${t('restartNow')}</button>` : ''}</div>`;
  else if (conflict) alert = `<div class="alert"><i class="ti ti-alert-triangle"></i><span>${tf('portWarn', esc(conflict[0]), esc(conflict[1]))}</span></div>`;
  else if (isA && on) alert = `<div class="alert" style="background:var(--ok-soft);color:var(--ok)"><i class="ti ti-shield-check"></i><span>${t('testCfg')} · <span class="mono">Syntax OK</span></span></div>`;
  return `<div class="card svc">
    <div class="svc-h"><div class="logo"><i class="ti ${isA ? 'ti-feather' : 'ti-database'}"></i></div><div style="flex:1;min-width:0"><h3>${label} ${esc(s.version || '')}</h3><p><span class="dot ${on ? '' : 'off'}"></span>${t(on ? 'running' : 'stopped')} · <span class="mono">${esc(s.serviceName)}</span></p></div>
     <div class="svc-tools"><button class="icon-btn tip" data-tip="${esc(s.dir)}" onclick="openFolder(${JSON.stringify(s.dir).replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i></button><button class="icon-btn tip" data-tip="${t('editCfg')}" onclick="openEd('${k}')"><i class="ti ti-code"></i></button></div></div>
    <div class="kv"><div><small>${t('port')}</small><b>${s.ports.join(' · ')}</b></div><div><small>${t('uptime')}</small><b class="nat" id="up-${k}" data-up="${on && s.uptimeSec != null ? s.uptimeSec : ''}">${on && s.uptimeSec != null ? upt(s.uptimeSec + elapsed) : '—'}</b></div><div><small>${t('pid')}</small><b>${on && s.pid ? s.pid : '—'}</b></div></div>
    ${alert}
    <div class="acts">${on ? `<button class="btn danger" ${busy ? 'disabled' : ''} onclick="svcDo('${k}','stop')">${busy === 'stop' ? '<span class="spin"></span>' : '<i class="ti ti-player-stop"></i>'}${t('stop')}</button>`
      : `<button class="btn pri" ${busy ? 'disabled' : ''} onclick="svcDo('${k}','start')">${busy === 'start' ? '<span class="spin" style="border-color:rgba(255,255,255,.4);border-top-color:#fff"></span>' : '<i class="ti ti-player-play"></i>'}${t('start')}</button>`}
     <span class="${on ? '' : 'tip'}" data-tip="${t('startFirst')}" style="flex:1;display:flex"><button class="btn sec" style="flex:1" ${on && !busy ? '' : 'disabled'} onclick="svcDo('${k}','restart')">${busy === 'restart' ? '<span class="spin"></span>' : '<i class="ti ti-refresh"></i>'}${t('restart')}</button></span></div>
    <div class="links">${links}</div>
    <div class="toggle"><span>${t('autostart')}</span><button class="sw ${s.autoStart ? 'on' : ''}" onclick="svcAuto('${k}',${!s.autoStart})"></button></div>
  </div>`;
}
export function pgServices() {
  return `<div class="fade"><div class="head"><div><div class="eyebrow">${t('svcEy')}</div><h1>${t('svcH')}</h1><p class="lead">${t('svcL')}</p></div>
   ${LNX() ? '' : `<button class="btn sec" onclick="setSetting('trayOnClose',!S.settings.trayOnClose)"><span class="sw ${S.settings?.trayOnClose ? 'on' : ''}" style="transform:scale(.8);margin-inline-start:-6px"></span>${t('trayOn')}</button>`}</div>
   ${S.svcErr ? `<div class="alert" role="status" style="margin-bottom:14px;align-items:center"><i class="ti ti-alert-triangle"></i><span style="flex:1">${t('svcStale')} <span class="mono">${esc(S.svcErr)}</span></span><button class="btn sm sec" onclick="refreshSvc()"><i class="ti ti-refresh"></i>${t('retry')}</button></div>` : ''}
   <div class="two">${svcCard('apache')}${svcCard('maria')}${LNX() ? '' : pmaCard()}</div>${secCard()}${dockHTML()}</div>`;
}
export async function svcDo(k, what) {
  S.busy[k] = what; render();
  try { await call('svc.' + what, { key: k }); toast(`${k === 'apache' ? 'Apache' : 'MariaDB'} · ${t(what === 'stop' ? 'stopped' : what === 'restart' ? 'restart' : 'running')}`); }
  catch (e) { toast(e.message, true); }
  S.busy[k] = null;
  await refreshSvc();
}
export async function svcAuto(k, on?) { await act(() => call('svc.auto', { key: k, on })); refreshSvc(); }
export async function refreshSvc() {
  try { S.svc = await call('svc.status'); S.svcAt = Date.now(); S.svcErr = null; } catch (e) { S.svcErr = e?.message || String(e); }
  if (S.page === 'services' && S.modal !== 'ed') render(); else renderStatus();
}
export function openFolder(path) { act(() => call('open.folder', { path })); }
export function openUrl(url) { act(() => call('open.url', { url })); }

// ---------------------------------------------------------------- drivers page
export function pgDrivers() {
  const hw = S.hw;
  const cards = hw ? [['ti-cpu', t('cpu'), hw.cpu], ['ti-device-desktop', t('gpu'), hw.gpus.join(' · ') || '—'], ['ti-layout-board', t('board'), hw.board], ['ti-cpu-2', t('ram'), hw.ram]] : [];
  const toolRow = d => {
    const st = jobState(d.id, d.installed), j = S.jobs[d.id];
    const right = ['download', 'install'].includes(st) ? progHTML(j)
      : st === 'queued' ? pill('queued')
      : d.installed ? `<span class="pill ok">${t('uptodate')}</span>`
      : d.method === 'web' ? `<button class="btn sm sec" onclick="drvInstall('${d.id}')"><i class="ti ti-external-link"></i>${t('openSite')}</button>`
      : `${st === 'failed' ? `<span class="pill fail tip" data-tip="${esc(j?.error || '')}">${t('failed')}</span>` : ''}<button class="btn sm pri" onclick="drvInstall('${d.id}')"><i class="ti ti-download"></i>${st === 'failed' ? t('retry') : t('install')}</button>`;
    return `<div class="li"><div class="logo"><i class="ti ${d.icon}"></i></div><div class="t"><h4 title="${esc(d.device)}">${esc(d.device)}</h4><p>${esc(d.tool)} · ${t(d.method === 'web' ? 'viaWeb' : 'viaWinget')}</p></div>${right}</div>`;
  };
  const wuRow = w => {
    const key = 'wu-' + w.id, st = jobState(key, false), j = S.jobs[key];
    const right = ['download', 'install'].includes(st) ? progHTML(j) : st === 'queued' ? pill('queued')
      : `${st === 'failed' ? `<span class="pill fail tip" data-tip="${esc(j?.error || '')}">${t('failed')}</span>` : ''}<button class="btn sm pri" onclick="wuInstall('${w.id}')"><i class="ti ti-download"></i>${st === 'failed' ? t('retry') : t('install')}</button>`;
    return `<div class="li"><div class="logo"><i class="ti ti-brand-windows"></i></div><div class="t"><h4 title="${esc(w.title)}">${esc(w.title)}</h4><p>${esc(w.class || 'Driver')} · ${fmtMb(w.sizeMb || 1)}</p></div>${right}</div>`;
  };
  const d = S.drv;
  return `<div class="fade"><div class="head"><div><div class="eyebrow">${t('drvEy')}</div><h1>${t('drvH')}</h1><p class="lead">${t('drvL')}</p></div>
   ${d.state === 1 ? '' : `<button class="btn ${d.state === 2 ? 'sec' : 'pri'}" onclick="wuScan()"><i class="ti ${d.state === 2 ? 'ti-refresh' : 'ti-radar'}"></i>${t(d.state === 2 ? 'rescan' : 'scan')}</button>`}</div>
   <div class="hw">${cards.map(h => `<div class="card"><small><i class="ti ${h[0]}" style="font-size:15px;color:var(--primary)"></i>${h[1]}</small><b title="${esc(h[2])}">${esc(h[2])}</b></div>`).join('')}</div>
   ${hw?.missingDrivers?.length ? `<div class="alert" style="margin-bottom:14px"><i class="ti ti-alert-triangle"></i><span><b>${tf('noDriver', hw.missingDrivers.length)}</b> · ${esc(hw.missingDrivers.slice(0, 3).join(', '))}</span></div>` : ''}
   <div class="sec-title">${t('toolsT')}</div>
   <div class="card list">${S.tools.length ? S.tools.map(toolRow).join('') : `<div class="empty">—</div>`}</div>
   <div class="sec-title">${t('wuT')}</div>
   ${d.state === 1 ? `<div class="card scan"><div class="radar busy"><i class="ti ti-radar"></i></div><div>${t('scanning')}</div></div>`
     : d.state === 2 ? (d.err ? `<div class="card empty" style="color:var(--bad)">${esc(d.err)}</div>` : d.wu.length ? `<div class="card list wu-list">${d.wu.map(wuRow).join('')}</div>` : `<div class="card empty">${t('wuNone')}</div>`)
     : `<div class="card empty">${t('wuIdle')}</div>`}
   ${dockHTML()}</div>`;
}
export async function wuScan() {
  S.drv.state = 1; render();
  try {
    const r = await call('hw.scan');
    S.hw = r.hw; S.tools = r.tools; S.drv = { state: 2, wu: r.wu || [], err: r.wuError || null };
  } catch (e) { S.drv = { state: 2, wu: [], err: e.message }; }
  render();
}
export function drvInstall(id) {
  const d = S.tools.find(x => x.id === id);
  if (!d) return;
  if (d.method !== 'web') S.jobs[id] = { key: id, kind: 'winget', label: d.tool, state: 'queued', phase: 'install', p: 0 };
  render();
  act(() => call('drv.install', { id, method: d.method, target: d.target || '', label: d.tool, url: d.url || '' }));
}
export function wuInstall(id) {
  const w = S.drv.wu.find(x => x.id === id);
  if (!w) return;
  S.jobs['wu-' + id] = { key: 'wu-' + id, kind: 'wu', label: w.title, state: 'queued', phase: 'download', p: 0 };
  render();
  act(() => call('drv.install', { id: 'wu-' + id, method: 'wu', target: id, label: w.title, url: '' }));
}

// ---------------------------------------------------------------- php page
export function pgPhp() {
  const head = `<div class="head"><div><div class="eyebrow">${t('phpEy')}</div><h1>${t('phpH')}</h1><p class="lead">${t('phpL')}</p></div>${S.php?.installed?.length ? `<button class="btn sec" onclick="openPhp()"><i class="ti ti-plus"></i>${t('addV')}</button>` : ''}</div>`;
  if (!S.php) return `<div class="fade">${head}${S.phpErr ? errCard(t('phpLoadFail'), S.phpErr, 'retryPhp()') : '<div class="card empty"><span class="spin"></span></div>'}</div>`;
  const ext = S.php.external ? `<div class="alert" style="margin-bottom:14px"><i class="ti ti-info-circle"></i><span>${esc(tf('externalPhp', S.php.external.path, S.php.external.version ? ` (${S.php.external.version})` : ''))}</span></div>` : '';
  const j = S.jobs.php;
  if (!S.php!.installed.length) return `<div class="fade">${head}${ext}<div class="card scan"><div class="radar"><i class="ti ti-brand-php"></i></div><div style="font-size:16px;font-weight:600;color:var(--text)">${t('phpEmptyH')}</div><div>${t('phpEmptyL')}</div>
    ${isLive(j) ? (j.state === 'active' ? `<div style="width:340px">${progHTML(j)}</div>` : pill('queued')) : `<button class="btn pri" onclick="openPhp()"><i class="ti ti-versions"></i>${t('chooseV')}</button>`}</div>${dockHTML()}</div>`;
  const act7 = (S.php!.active || '').startsWith('7.');
  const activeBuild = S.php!.installed.find(x => x.branch === S.php!.active);
  return `<div class="fade">${head}${ext}
   <div class="grid" role="radiogroup" aria-label="${t('phpH')}">${S.php!.installed.map(x => `<div class="card php ${S.php!.active === x.branch ? 'on' : ''}" role="radio" tabindex="0" aria-checked="${S.php!.active === x.branch}" aria-label="PHP ${esc(x.version)}" onclick="setPhp('${x.branch}')" onkeydown="if(event.target===this&&(event.key==='Enter'||event.key===' ')){event.preventDefault();this.click()}"><span class="radio"></span><div style="display:flex;align-items:center;gap:10px"><div class="logo"><i class="ti ti-brand-php"></i></div>${S.php!.active === x.branch ? `<span class="pill ok">${t('active')}</span>` : ''}${S.busy.php === x.branch ? '<span class="spin"></span>' : ''}</div><div class="v" style="font-size:32px">PHP ${esc(x.branch)}</div><div style="font-size:12px;color:var(--muted);direction:ltr;text-align:start">${esc(x.version)} · ${x.ts ? 'Thread Safe' : 'NTS'} · ${x.arch} <button class="icon-btn tip" data-tip="${esc(x.dir)}" style="height:22px;min-width:22px;padding:0;display:inline-flex;vertical-align:middle" onclick="event.stopPropagation();openFolder(${JSON.stringify(x.dir).replace(/"/g, '&quot;')})"><i class="ti ti-folder" style="font-size:14px"></i></button></div></div>`).join('')}</div>
   ${isLive(j) && j.state === 'active' ? `<div class="card" style="padding:14px 16px;margin-top:14px">${progHTML(j)}</div>` : ''}
   ${activeBuild && !activeBuild.ts && S.php.apache ? `<div class="alert" style="margin-top:14px"><i class="ti ti-alert-triangle"></i><span>${t('ntsApache')}</span></div>` : ''}
   <div class="sec-title">${t('pathT')}</div>
   <div class="path">PATH → <b>C:\\php\\current</b><br>C:\\php\\current ⇢ junction ⇢ <b>C:\\php\\${esc(S.php!.active || '—')}</b><br>httpd.conf → LoadModule ${act7 ? 'php7_module' : 'php_module'} "C:/php/current/<b>php${act7 ? 7 : 8}apache2_4.dll</b>"</div>
   ${S.php.ext.length ? `<div class="sec-title">${t('ext')} · PHP ${esc(S.php!.active)}</div><p class="sec-note">${t('extNote')}</p>
   <div class="ext">${S.php.ext.map(e => `<label><input type="checkbox" ${e.on ? 'checked' : ''} onchange="phpExt('${e.name}',this.checked)">${e.name}</label>`).join('')}</div>` : ''}
   ${dockHTML()}</div>`;
}
export async function loadPhp() { try { S.php = await call('php.state'); S.phpErr = null; } catch (e) { S.phpErr = e?.message || String(e); } }
export function retryPhp() { S.phpErr = null; render(); loadPhp().then(() => { renderStatus(); render(); }); }
export async function setPhp(b) {
  if (S.php!.active === b || S.busy.php) return;
  S.busy.php = b; render();
  try { S.php = await call('php.setActive', { branch: b }); toast(`PHP ${b} · ${t('active')}`); }
  catch (e) { toast(e.message, true); }
  S.busy.php = null; render(); refreshSvc();
}
export async function phpExt(name, on) { try { S.php = await call('php.ext', { name, on }); } catch (e) { toast(e.message, true); render(); } }

// ---------------------------------------------------------------- activity + settings
export function pgActivity() {
  return `<div class="fade"><div class="head"><div><div class="eyebrow">${t('actEy')}</div><h1>${t('actH')}</h1><p class="lead">${t('actL')}</p></div><button class="btn sec" onclick="act(()=>call('open.logs'))"><i class="ti ti-folder-open"></i>${t('openLogs')}</button></div>
   ${logCard()}</div>`;
}
export const VS_WL = [['net', '.NET desktop development'], ['cpp', 'Desktop development with C++'], ['web', 'ASP.NET and web development'], ['game', 'Game development with C++'], ['unity', 'Game development with Unity'], ['data', 'Python development']];
export const OFFICE_LANGS = [['en-us', 'English'], ['ar-sa', 'العربية'], ['fr-fr', 'Français'], ['es-es', 'Español'], ['de-de', 'Deutsch'], ['tr-tr', 'Türkçe'], ['ur-pk', 'اردو']];
export function pgSettings() {
  const st = S.settings || ({} as Partial<Settings>);
  return `<div class="fade"><div class="head"><div><div class="eyebrow">${t('setEy')}</div><h1>${t('setH')}</h1><p class="lead">${t('setL')}</p></div></div>
  <div class="card set">
   <div class="set-row"><div class="t"><h4>${t('language')}</h4><p>${t('languageD')}</p></div><div class="seg wrap">${LANGS.map(l => `<button class="${S.lang === l ? 'on' : ''}" lang="${l}" dir="${dirOf(l)}" onclick="setLang('${l}')">${esc(meta(l).name)}</button>`).join('')}</div></div>
   <div class="set-row"><div class="t"><h4>${t('theme')}</h4><p>${t('themeD')}</p></div><div class="seg"><button class="${S.theme === 'light' ? 'on' : ''}" onclick="setTheme('light')"><i class="ti ti-sun"></i>${t('light')}</button><button class="${S.theme === 'dark' ? 'on' : ''}" onclick="setTheme('dark')"><i class="ti ti-moon"></i>${t('dark')}</button></div></div>
   <div class="set-row"><div class="t"><h4>${t('perfT')}</h4><p>${t('perfD')} ${t(lite() ? 'perfNowOn' : 'perfNowOff')}</p></div><div class="seg">${(['auto', 'on', 'off'] as const).map(m => `<button class="${(st.lite || 'auto') === m ? 'on' : ''}" onclick="setSetting('lite','${m}')">${t('perf_' + m)}</button>`).join('')}</div></div>
   ${LNX() ? '' : `<div class="set-row"><div class="t"><h4>${t('trayT')}</h4><p>${t('trayD')}</p></div><button class="sw ${st.trayOnClose ? 'on' : ''}" onclick="setSetting('trayOnClose',!S.settings.trayOnClose)"></button></div>`}
   ${typeof selfUpdateRow === 'function' ? selfUpdateRow() : ''}
   <div class="set-row"><div class="t"><h4>${t('replay')}</h4><p>${t('replayD')}</p></div><button class="btn sm sec" onclick="boot()"><i class="ti ti-player-play"></i>${t('replayB')}</button></div>
   <div class="set-row"><div class="t"><h4>${t('folders')}</h4><p>${t(LNX() ? 'foldersDL' : 'foldersD')}</p></div></div>
   ${LNX() ? '' : `<div class="set-row" style="display:block"><div class="t"><h4>${t('vsT')}</h4><p>${t('vsD')}</p></div>
    <div class="wl">${VS_WL.map(w => `<label class="${(st.vsWorkloads || []).includes(w[0]) ? 'on' : ''}" style="direction:ltr"><input type="checkbox" ${(st.vsWorkloads || []).includes(w[0]) ? 'checked' : ''} onchange="toggleList('vsWorkloads','${w[0]}',this.checked)">${w[1]}</label>`).join('')}</div></div>
   <div class="set-row" style="display:block"><div class="t"><h4>${t('officeT')}</h4><p>${t('officeD')}</p></div>
    <div class="lang-grid">${OFFICE_LANGS.map(l => `<label class="${(st.officeLangs || []).includes(l[0]) ? 'on' : ''}"><input type="checkbox" ${(st.officeLangs || []).includes(l[0]) ? 'checked' : ''} onchange="toggleList('officeLangs','${l[0]}',this.checked)">${l[1]} <span class="mono muted">${l[0]}</span></label>`).join('')}</div></div>`}
  </div></div>`;
}
export async function setSetting(k, v) {
  S.settings![k] = v;
  if (k === 'lite') applyLite();
  render();
  try { S.settings = await call('settings.set', S.settings!); } catch (e) { toast(e.message, true); }
}
export function toggleList(k, v, on) {
  const l = new Set(S.settings![k] || []);
  on ? l.add(v) : l.delete(v);
  if (k === 'officeLangs' && l.size === 0) l.add('en-us');
  setSetting(k, [...l]);
}
export function setLang(l: string) { S.lang = LANGS.includes(l) ? l : 'en'; if (S.settings) setSetting('lang', S.lang); else render(); }
/** The title bar's language menu. */
export function toggleLangMenu(open = !$('lang-menu')) {
  $('lang-menu')?.remove();
  $('lang-btn').setAttribute('aria-expanded', String(open));
  if (!open) return;
  const m = document.createElement('div');
  m.id = 'lang-menu'; m.className = 'menu'; m.setAttribute('role', 'menu');
  m.innerHTML = LANGS.map(l => `<button role="menuitemradio" aria-checked="${l === S.lang}" class="${l === S.lang ? 'on' : ''}" lang="${l}" dir="${dirOf(l)}" onclick="toggleLangMenu(false);setLang('${l}')">${esc(meta(l).name)}<span class="mono muted">${l}</span></button>`).join('');
  $('lang-btn').after(m);
  m.querySelector<HTMLElement>('button.on')?.focus();
}
export function setTheme(x) { S.theme = x; if (S.settings) setSetting('theme', x); else render(); }

// ---------------------------------------------------------------- modals
export function openModal(k) { S.modal = k; S.mAnim = true; renderModal(); }
export function closeModal() { S.modal = null; renderModal(); }
export function renderModal() {
  const m = $('modal');
  if (!S.modal) { m.innerHTML = ''; return; }
  const body = m.querySelector('.m-b'), sc = body ? body.scrollTop : 0;
  const ta = m.querySelector<HTMLTextAreaElement>('#ed-ta'), taSc = ta ? [ta.scrollTop, ta.selectionStart, ta.selectionEnd] : null;
  const html = { php: phpModal, pkg: pkgModal, ed: edModal, maria: mariaModal, confirm: confirmModal, ...MODALS }[S.modal]();
  m.innerHTML = `<div class="overlay ${S.mAnim ? 'anim' : ''}" onmousedown="if(event.target===this)${S.modal === 'ed' ? 'edClose()' : 'closeModal()'}">${html}</div>`;
  S.mAnim = false;
  const nb = m.querySelector('.m-b'); if (nb) nb.scrollTop = sc;
  const nta = m.querySelector<HTMLTextAreaElement>('#ed-ta');
  if (nta && taSc && S.ed && S.ed.keepCaret) { nta.scrollTop = taSc[0]; nta.setSelectionRange(taSc[1], taSc[2]); $('ed-gut').scrollTop = taSc[0]; }
  if (S.ed) S.ed.keepCaret = true;
}

// confirm
export function confirmModal() {
  const c = S.confirm!;
  return `<div class="modal" style="width:460px"><div class="m-h"><div class="logo"><i class="ti ti-alert-triangle" style="color:var(--warn)"></i></div><div style="flex:1"><h2>${esc(c.title)}</h2><p>${esc(c.text)}</p></div></div>
   <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" onclick="S.confirm.run()">${esc(c.label)}</button></div></div>`;
}

// maria password
export function openMaria(ids) { S.maria = { ids, pw: '', pw2: '', show: false, err: '' }; openModal('maria'); setTimeout(() => $('pw1')?.focus(), 50); }
export function mariaModal() {
  const m = S.maria;
  return `<div class="modal" style="width:500px"><div class="m-h"><div class="logo"><i class="ti ti-database"></i></div><div style="flex:1"><h2>${t('mariaT')}</h2><p>${t('mariaS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    <div class="field"><label for="pw1">${t('pw')}</label><div class="in"><i class="ti ti-lock" style="color:var(--faint)"></i><input id="pw1" type="${m.show ? 'text' : 'password'}" value="${esc(m.pw)}" oninput="S.maria.pw=this.value;S.maria.err='';$('pw-err').textContent=''"><button class="icon-btn" style="height:26px" onclick="S.maria.show=!S.maria.show;renderModal()"><i class="ti ${m.show ? 'ti-eye-off' : 'ti-eye'}"></i></button></div></div>
    <div class="field"><label for="pw2">${t('pw2')}</label><div class="in"><i class="ti ti-lock-check" style="color:var(--faint)"></i><input id="pw2" type="${m.show ? 'text' : 'password'}" value="${esc(m.pw2)}" oninput="S.maria.pw2=this.value;S.maria.err='';$('pw-err').textContent=''" onkeydown="if(event.key==='Enter')mariaGo()"></div></div>
    <div class="err" id="pw-err">${esc(m.err)}</div>
   </div>
   <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" onclick="mariaGo()"><i class="ti ti-download"></i>${t('install')}</button></div></div>`;
}
export function mariaGo() {
  const m = S.maria;
  if (m.pw.length < 4) { m.err = t('pwShort'); $('pw-err').textContent = m.err; return; }
  if (m.pw !== m.pw2) { m.err = t('pwMatch'); $('pw-err').textContent = m.err; return; }
  const opts = defaultOptions(m.ids);
  opts.maria = { password: m.pw };
  closeModal();
  S.maria = null;
  installApps(m.ids, opts);
}

// php versions
export function ensurePm() {
  if (S.pm || !S.branches) return;
  const inst = (S.php?.installed || []).map(x => x.branch);
  const sel = {};
  S.branches.filter(b => b.status !== 'eol' && !inst.includes(b.branch)).slice(0, 2).forEach(b => sel[b.branch] = b.patches[0]);
  S.pm = { sel, active: Object.keys(sel)[0] || S.php?.active || '', ts: true, arch: 'x64' };
}
export async function loadBranches() {
  if (S.branches) return;
  try { S.branches = await call('php.branches'); ensurePm(); } catch (e) { toast(e.message, true); }
}
export async function openPhp() {
  openModal('php');
  if (!S.php) await loadPhp();
  await loadBranches();
  ensurePm();
  if (S.modal === 'php') renderModal();
}
export function phpModal() {
  if (!S.branches || !S.pm) return `<div class="modal" style="width:780px"><div class="m-h"><div class="logo"><i class="ti ti-brand-php"></i></div><div style="flex:1"><h2>${t('phpMT')}</h2><p>${t('phpMS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div><div class="m-b"><div class="empty"><span class="spin"></span> ${t('loadingV')}</div></div></div>`;
  const pm = S.pm, inst = S.php?.installed || [], instB = inst.map(x => x.branch);
  const row = v => {
    const isInst = instB.includes(v.branch), on = isInst || !!pm.sel[v.branch];
    const stc = v.status === 'active' ? 'ok' : v.status === 'security' ? 'warn' : 'bad';
    const cur = isInst ? inst.find(x => x.branch === v.branch)!.version : (pm.sel[v.branch] || v.patches[0]);
    return `<div class="vrow ${on ? 'on' : ''} ${isInst ? 'inst' : ''}" onclick="pmToggle('${v.branch}')">
     <input type="checkbox" ${on ? 'checked' : ''} ${isInst ? 'disabled' : ''} onclick="event.stopPropagation();pmToggle('${v.branch}')">
     <div><div class="vv">${v.branch}</div>${v.latest ? `<span class="pill gold" style="margin-top:5px">${t('latest')}</span>` : ''}</div>
     <div><span class="pill ${isInst ? 'q' : stc}">${isInst ? t('installed') : t(v.status === 'active' ? 'stActive' : v.status === 'security' ? 'stSec' : 'stEol')}</span><div class="vm">${esc(v.vc)} · ${pm.ts ? 'TS' : 'NTS'} · ${pm.arch}${v.eol ? ' · EOL ' + esc(v.eol) : ''}</div></div>
     <select ${isInst ? 'disabled' : ''} onclick="event.stopPropagation()" onchange="S.pm.sel['${v.branch}']=this.value;pmFix();renderModal()">${(isInst ? [cur] : v.patches).map(x => `<option ${x === cur ? 'selected' : ''}>${x}</option>`).join('')}</select>
     <label class="act" onclick="event.stopPropagation()"><input type="radio" name="pa" ${pm.active === v.branch ? 'checked' : ''} ${on ? '' : 'disabled'} onchange="S.pm.active='${v.branch}';renderModal()">${t('makeActive')}</label>
    </div>`;
  };
  const news = Object.keys(pm.sel).filter(b => !instB.includes(b));
  return `<div class="modal" style="width:800px">
   <div class="m-h"><div class="logo"><i class="ti ti-brand-php"></i></div><div style="flex:1"><h2>${t('phpMT')}</h2><p>${t('phpMS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    <div class="opts"><span class="lbl">${t('build')}</span><div class="seg"><button class="${pm.ts ? 'on' : ''}" onclick="S.pm.ts=true;renderModal()">${t('threadSafe')}</button><button class="${!pm.ts ? 'on' : ''}" onclick="S.pm.ts=false;renderModal()">${t('nts')}</button></div>
     <span class="lbl" style="margin-inline-start:12px">${t('arch')}</span><div class="seg"><button class="${pm.arch === 'x64' ? 'on' : ''}" onclick="S.pm.arch='x64';renderModal()">x64</button><button class="${pm.arch === 'x86' ? 'on' : ''}" onclick="S.pm.arch='x86';renderModal()">x86</button></div></div>
    <div class="grp">${t('supported')}</div>${S.branches.filter(v => v.status !== 'eol').map(row).join('')}
    <div class="grp">${t('eolG')}</div><div class="note" style="margin-bottom:10px"><i class="ti ti-alert-triangle" style="color:var(--warn)"></i><span>${t('eolNote')}</span></div>${S.branches.filter(v => v.status === 'eol').map(row).join('')}
   </div>
   <div class="m-f"><span class="sum"><b>${tf('nVer', news.length)}</b> · ~${fmtMb(news.length * 32)} · ${t('makeActive')}: <b>PHP ${esc(pm.active || '—')}</b></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" onclick="pmInstall()"><i class="ti ti-download"></i>${tf('installN', news.length)}</button></div>
  </div>`;
}
export function pmFix() {
  const pm = S.pm, on = [...(S.php?.installed || []).map(x => x.branch), ...Object.keys(pm.sel)];
  if (!on.includes(pm.active)) pm.active = on.sort((a, b) => parseFloat(b) - parseFloat(a))[0] || '';
}
export function pmToggle(b) {
  if ((S.php?.installed || []).some(x => x.branch === b)) return;
  const pm = S.pm;
  if (pm.sel[b]) delete pm.sel[b]; else pm.sel[b] = S.branches!.find(v => v.branch === b)!.patches[0];
  pmFix(); renderModal();
}
export async function pmInstall() {
  const pm = S.pm, instB = (S.php?.installed || []).map(x => x.branch);
  const picks = Object.entries(pm.sel).filter(([b]) => !instB.includes(b)).map(([branch, version]) => ({ branch, version, ts: pm.ts, arch: pm.arch }));
  closeModal();
  if (!picks.length) { if (pm.active && pm.active !== S.php?.active) setPhp(pm.active); return; }
  installApps(['php'], { php: { picks, active: pm.active } });
}

// editor packages
export async function openPkg(app) {
  S.em = { app, sel: new Set(), data: null };
  openModal('pkg');
  try {
    S.em.data = await call('pkgs.list', { app });
    S.em.sel = new Set(S.em.data.presets.popular);
  } catch (e) { toast(e.message, true); closeModal(); return; }
  if (S.modal === 'pkg') renderModal();
}
export function pkgModal() {
  const em = S.em, a = appById(em.app)!, isP = em.app === 'pulsar';
  const head = `<div class="m-h"><div class="logo"><i class="ti ${a.icon}"></i></div><div style="flex:1"><h2>${tf('pkgMT', a.name)}</h2><p>${tf('pkgMS', a.name)}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>`;
  if (!em.data) return `<div class="modal" style="width:880px">${head}<div class="m-b"><div class="empty"><span class="spin"></span></div></div></div>`;
  const D = em.data, done = D.installed.map(x => x.toLowerCase());
  const item = x => {
    const core = isP && x.pulsarCore, has = done.includes(x.package.toLowerCase()), on = core || has || em.sel.has(x.id);
    return `<label class="${on ? 'on' : ''} ${core || has ? 'core' : ''}"><input type="checkbox" ${on ? 'checked' : ''} ${core || has ? 'disabled' : ''} onchange="pkToggle('${x.id}')"><span style="min-width:0"><b>${esc(x.name)}</b><small>${core ? t('builtIn') : has ? t('installed') : esc(x.package)}</small></span></label>`;
  };
  const list = D.all.filter(x => em.sel.has(x.id) && !(isP && x.pulsarCore) && !done.includes(x.package.toLowerCase()));
  const cmd = isP ? `<b>ppm</b> install ${esc(list.map(x => x.package).join(' ') || '…')}` : `<b>GitHub</b> → %USERPROFILE%\\.atom\\packages\\{${esc(list.map(x => x.package).join(', ') || '…')}}`;
  const presets = [['popular', 'pPopular'], ['web', 'pWeb'], ['game', 'pGame'], ['all', 'pAll'], ['none', 'pNone']];
  const presetIds = p => p === 'all' ? D.all.map(x => x.id) : p === 'none' ? [] : D.presets[p];
  const cur = presets.find(p => { const ids = presetIds(p[0]); return ids.length === em.sel.size && ids.every(x => em.sel.has(x)); });
  return `<div class="modal" style="width:880px">${head}
   <div class="m-b">
    <div class="opts"><span class="lbl">${t('preset')}</span><div class="seg">${presets.map(p => `<button class="${cur && cur[0] === p[0] ? 'on' : ''}" onclick="S.em.sel=new Set(${JSON.stringify(presetIds(p[0])).replace(/"/g, "'")});renderModal()">${t(p[1])}</button>`).join('')}</div></div>
    <div class="grp">${t('builtIn')}</div><div class="cores">${[...D.core, ...(isP ? ['Rust'] : [])].map(c => `<span class="tag" style="font-size:12px;padding:3px 9px">${esc(c)}</span>`).join('')}</div>
    <div class="grp">${t('langs')}</div><div class="pk">${D.all.filter(x => x.group === 'langs').map(item).join('')}</div>
    <div class="grp">${t('tools')}</div><div class="pk">${D.all.filter(x => x.group === 'tools').map(item).join('')}</div>
    <div class="cmd">${cmd}</div>
    <div class="note"><i class="ti ti-info-circle" style="color:var(--primary)"></i><span>${t(isP ? 'pulsarNote' : 'atomNote')}</span></div>
   </div>
   <div class="m-f"><span class="sum"><b>${tf('pkgT', list.length)}</b></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" onclick="pkInstall()"><i class="ti ti-download"></i>${a.installed ? tf('installN', list.length) : `${t('install')} ${esc(a.name)}${list.length ? ' + ' + list.length : ''}`}</button></div>
  </div>`;
}
export function pkToggle(id) { const s = S.em.sel; s.has(id) ? s.delete(id) : s.add(id); renderModal(); }
export function pkInstall() {
  const em = S.em, a = appById(em.app)!, isP = em.app === 'pulsar', done = em.data.installed.map(x => x.toLowerCase());
  const pkgs = em.data.all.filter(x => em.sel.has(x.id) && !(isP && x.pulsarCore) && !done.includes(x.package.toLowerCase())).map(x => x.package);
  closeModal();
  if (a.installed) {
    if (!pkgs.length) return;
    S.jobs[a.id] = { key: a.id, kind: 'pkgs', label: a.name, state: 'queued', phase: 'pkg', p: 0, hasPkgs: true };
    render();
    act(() => call('pkgs.install', { app: a.id, pkgs }));
  } else installApps([a.id], { [a.id]: { pkgs } });
}

// live config editor
export async function openEd(key, fileName) {
  const s = svcOf(key);
  if (!s || !s.files.length) return toast(t('editCfg') + ' · —', true);
  S.ed = { key, files: s.files, file: fileName || s.files.find(f => !f.readOnly)?.name || s.files[0].name, orig: {}, buf: {}, banner: null, keepCaret: false };
  openModal('ed');
  await edLoad(S.ed.file);
}
export async function edLoad(name, force?) {
  const e = S.ed, f = e.files.find(x => x.name === name);
  if (!f) return;
  if (force || e.orig[name] === undefined) {
    try { e.orig[name] = await call('file.read', { path: f.path }); } catch (err) { e.orig[name] = ''; toast(err.message, true); }
  }
  e.keepCaret = false;
  if (S.modal === 'ed') renderModal();
}
export const edDirty = n => S.ed.buf[n] !== undefined && S.ed.buf[n] !== S.ed.orig[n];
export function edModal() {
  const e = S.ed, k = e.key, f = e.files.find(x => x.name === e.file), label = k === 'maria' ? 'MariaDB' : 'Apache', title = k === 'pma' ? 'phpMyAdmin' : label;
  const loaded = e.orig[e.file] !== undefined, txt = e.buf[e.file] ?? e.orig[e.file] ?? '', n = txt.split('\n').length;
  const on = svcOf(k === 'pma' ? 'apache' : k)?.running;
  let ban = '';
  if (e.banner === 'saved' && k === 'pma' && e.savedFile === 'config.inc.php') ban = `<div class="ed-ban" style="background:var(--ok-soft)"><i class="ti ti-circle-check" style="color:var(--ok)"></i><span style="flex:1">${t('pmaSaved')}</span><button class="btn sm sec" onclick="S.ed.banner=null;renderModal()">OK</button></div>`;
  else if (e.banner === 'saved') ban = `<div class="ed-ban warn"><i class="ti ti-refresh-alert"></i><span style="flex:1">${on ? tf('savedRun', esc(e.savedFile), label) : tf('savedStop', esc(e.savedFile), label)}${e.savedFile === 'php.ini' ? ' ' + t('phpIniNote') : ''}</span>${on ? `<button class="btn sm pri" onclick="edRestart()"><i class="ti ti-refresh"></i>${t('restartNow')}</button><button class="btn sm sec" onclick="S.ed.banner=null;renderModal()">${t('later')}</button>` : `<button class="btn sm sec" onclick="S.ed.banner=null;renderModal()">OK</button>`}</div>`;
  else if (e.banner === 'ext') ban = `<div class="ed-ban warn"><i class="ti ti-file-alert"></i><span style="flex:1">${tf('extChanged', esc(e.extFile))} ${on ? tf('needRestart', label) : ''}</span>${on ? `<button class="btn sm pri" onclick="edRestart()"><i class="ti ti-refresh"></i>${t('restartNow')}</button>` : ''}<button class="btn sm sec" onclick="S.ed.banner=null;renderModal()">${t('later')}</button></div>`;
  else if (e.banner === 'testing') ban = `<div class="ed-ban"><span class="spin"></span><span style="flex:1">${t('testing')}</span></div>`;
  else if (e.banner === 'error') ban = `<div class="ed-ban warn" style="background:var(--bad-soft)"><i class="ti ti-alert-circle" style="color:var(--bad)"></i><span style="flex:1;white-space:pre-wrap;font-size:12px;user-select:text">${esc(e.error)}</span><button class="btn sm sec" onclick="S.ed.banner=null;renderModal()">OK</button></div>`;
  else if (e.banner === 'close') ban = `<div class="ed-ban warn"><i class="ti ti-alert-triangle"></i><span style="flex:1">${tf('closeAsk', esc(Object.keys(e.buf).filter(edDirty).join(', ')))}</span><button class="btn sm pri" onclick="edSaveAll()">${t('save')}</button><button class="btn sm sec" onclick="S.ed.buf={};closeModal()">${t('discard')}</button></div>`;
  return `<div class="modal ed" style="width:min(1040px,calc(100vw - 80px));height:calc(100vh - 110px)">
   <div class="m-h" style="align-items:center"><div class="logo"><i class="ti ${k === 'pma' ? 'ti-table' : k === 'apache' ? 'ti-feather' : 'ti-database'}"></i></div><div style="flex:1;min-width:0"><h2>${tf('edT', title)}</h2><p>${t('watchNote')}</p></div><button class="icon-btn" onclick="edClose()"><i class="ti ti-x"></i></button></div>
   <div class="ed-body">
    <div class="ed-files"><div class="grp" style="margin:4px 8px 8px">${t('files')}</div>${e.files.map(x => `<button class="ed-f ${x.name === e.file ? 'on' : ''} tip" data-tip="${esc(x.path)}" onclick="edSwitch('${esc(x.name)}')"><i class="ti ${x.readOnly ? 'ti-file-text' : 'ti-file-code'}"></i><span>${esc(x.name)}</span>${edDirty(x.name) ? '<span class="ed-dot"></span>' : x.readOnly ? `<span class="ed-ro">${t('readOnly')}</span>` : ''}</button>`).join('')}</div>
    <div class="ed-main">
     <div class="ed-bar"><span class="mono" style="font-weight:600">${esc(f.name)}</span><button class="icon-btn tip" data-tip="${esc(f.path)}" onclick="openFolder(${JSON.stringify(f.path).replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i></button>${f.readOnly ? `<span class="pill q">${t('readOnly')}</span><button class="icon-btn tip" data-tip="${t('reload')}" onclick="edLoad(S.ed.file,true)"><i class="ti ti-refresh"></i></button>` : ''}<span id="ed-state" class="pill warn" style="${edDirty(f.name) ? '' : 'display:none'}">${t('unsaved')}</span></div>
     ${ban}
     <div class="ed-code">${loaded ? `<pre class="ed-gut" id="ed-gut">${Array.from({ length: n }, (_, i) => i + 1).join('\n')}</pre><textarea id="ed-ta" spellcheck="false" ${f.readOnly ? 'readonly' : ''} oninput="edInput(this)" onscroll="$('ed-gut').scrollTop=this.scrollTop" onkeydown="edKey(event,this)">${esc(txt)}</textarea>` : `<div class="empty" style="flex:1"><span class="spin"></span></div>`}</div>
    </div>
   </div>
   <div class="m-f"><span class="sum mono" id="ed-meta">UTF-8 · CRLF · ${tf('lines', n)}</span><button class="btn sec" ${edDirty(f.name) ? '' : 'disabled'} id="ed-rev" onclick="delete S.ed.buf[S.ed.file];S.ed.keepCaret=false;renderModal()"><i class="ti ti-arrow-back-up"></i>${t('revert')}</button><button class="btn pri" ${edDirty(f.name) ? '' : 'disabled'} id="ed-save" onclick="edSave()"><i class="ti ti-device-floppy"></i>${t('save')} <span class="kbd">Ctrl S</span></button></div>
  </div>`;
}
export function edSwitch(name) { S.ed.file = name; if (S.ed.banner === 'close') S.ed.banner = null; S.ed.keepCaret = false; edLoad(name); renderModal(); }
export function edKey(ev, ta) {
  if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') { ev.preventDefault(); edSave(); return; }
  if (ev.key === 'Tab' && !ta.readOnly) {
    ev.preventDefault();
    const s = ta.selectionStart; ta.setRangeText('    ', s, ta.selectionEnd, 'end'); edInput(ta);
  }
}
export function edInput(ta) {
  const e = S.ed, f = e.file;
  e.buf[f] = ta.value;
  const d = edDirty(f), n = ta.value.split('\n').length;
  $('ed-state').style.display = d ? '' : 'none';
  $('ed-save').disabled = !d; $('ed-rev').disabled = !d;
  const g = $('ed-gut');
  if (g.childNodes.length !== 1 || g.dataset.n != n) { g.textContent = Array.from({ length: n }, (_, i) => i + 1).join('\n'); g.dataset.n = n; }
  $('ed-meta').textContent = `UTF-8 · CRLF · ${tf('lines', n)}`;
  const fb = document.querySelector('.ed-f.on');
  if (fb) { const dot = fb.querySelector('.ed-dot'); if (d && !dot) fb.insertAdjacentHTML('beforeend', '<span class="ed-dot"></span>'); if (!d && dot) dot.remove(); }
}
export async function edSave() {
  const e = S.ed, name = e.file, f = e.files.find(x => x.name === name);
  if (!edDirty(name) || f.readOnly) return;
  try {
    await call('file.write', { path: f.path, text: e.buf[name] });
    e.orig[name] = e.buf[name]; delete e.buf[name];
    e.banner = 'saved'; e.savedFile = name;
    await refreshSvc();
  } catch (err) { e.banner = 'error'; e.error = err.message; }
  renderModal();
}
export async function edSaveAll() {
  const e = S.ed;
  for (const name of Object.keys(e.buf).filter(edDirty)) {
    const f = e.files.find(x => x.name === name);
    try { await call('file.write', { path: f.path, text: e.buf[name] }); e.orig[name] = e.buf[name]; delete e.buf[name]; e.savedFile = name; }
    catch (err) { e.banner = 'error'; e.error = err.message; renderModal(); return; }
  }
  e.banner = 'saved'; await refreshSvc(); renderModal();
}
export function edClose() { if (Object.keys(S.ed.buf).some(edDirty)) { S.ed.banner = 'close'; renderModal(); } else closeModal(); }
export async function edRestart() {
  const k = S.ed.key === 'pma' ? 'apache' : S.ed.key;
  S.ed.banner = 'testing'; renderModal();
  try { await call('svc.restart', { key: k }); S.ed.banner = null; toast(`${k === 'apache' ? 'Apache' : 'MariaDB'} · ${t('restart')}`); }
  catch (err) { S.ed.banner = 'error'; S.ed.error = err.message; }
  await refreshSvc(); renderModal();
}

// ---------------------------------------------------------------- layout
// Patch the DOM in place instead of replacing it: only what changed is touched, so live refreshes
// (service status, sites, progress) don't flash the page, replay the fade-in, or lose hover and focus.
export function patch(el, html) {
  const tpl = document.createElement(el.tagName);
  tpl.innerHTML = html;
  patchKids(el, tpl);
}
export function patchKids(from, to) {
  const a = [...from.childNodes], b = [...to.childNodes];
  b.forEach((n, i) => {
    const o = a[i];
    if (!o) return from.appendChild(n);
    if (o.nodeType !== n.nodeType || (o.nodeType === 1 && (o.tagName !== n.tagName || o.id !== n.id || o.getAttribute('data-id') !== n.getAttribute('data-id') || o.getAttribute('data-prog') !== n.getAttribute('data-prog'))))
      return from.replaceChild(n, o);
    if (o.nodeType !== 1) { if (o.nodeValue !== n.nodeValue) o.nodeValue = n.nodeValue; return; }
    for (const at of [...o.attributes]) if (!n.hasAttribute(at.name)) o.removeAttribute(at.name);
    for (const at of n.attributes) if (o.getAttribute(at.name) !== at.value) o.setAttribute(at.name, at.value);
    if (o.tagName === 'INPUT' && o !== document.activeElement) { if (o.value !== n.value) o.value = n.value; o.checked = n.checked; }
    if (o.tagName === 'TEXTAREA') return;
    patchKids(o, n);
  });
  for (let i = b.length; i < a.length; i++) a[i].remove();
}
/** Set full before render() to replace the page instead of patching it (page changes). */
export const renderNav = { full: false };
export function render() {
  const h = document.documentElement;
  h.lang = S.lang; h.dir = dirOf(S.lang); h.dataset.theme = S.theme;
  $('search').placeholder = t('search');
  $('lang-lbl').textContent = meta(S.lang).short;
  $('lang-btn').dataset.tip = t('langSwitch');
  $('theme-ic').className = 'ti ' + (S.theme === 'light' ? 'ti-moon' : 'ti-sun');
  $('theme-btn').dataset.tip = S.theme === 'light' ? t('dark') : t('light');
  $('set-btn').className = 'icon-btn tip' + (S.page === 'settings' ? ' on' : '');
  $('set-btn').dataset.tip = t('settings');
  $('lang-btn').setAttribute('aria-label', t('langSwitch'));
  $('search').setAttribute('aria-label', t('search'));
  [['min-btn', 'minimize'], ['max-btn', 'maximize'], ['close-btn', 'close']].forEach(([id, k]) => $(id).setAttribute('aria-label', t(k)));
  const miss = S.apps.filter(a => !a.installed).length;
  const svcIssues = S.svc.filter(s => s.installed && (s.key === 'pma' ? s.autoStart && !s.running : !s.running || s.pending)).length;
  const drvIssues = S.tools.filter(d => !d.installed).length + (S.hw?.missingDrivers?.length || 0);
  const ups = S.apps.filter(a => a.updatable).length;
  const nav = ([['apps', 'ti-layout-grid', miss + ups], ['services', 'ti-server-2', svcIssues], ['sites', 'ti-world-www', 0], ['php', 'ti-brand-php', 0], ['drivers', 'ti-cpu', drvIssues], ['systems', 'ti-device-desktop-analytics', 0], ['tweaks', 'ti-adjustments-horizontal', 0], ['activity', 'ti-history', 0]] as [string, string, number][])
    .filter(x => !LNX() || !['sites', 'php', 'drivers', 'tweaks'].includes(x[0]));
  const n = S.apps.filter(a => a.installed).length, pct = S.apps.length ? Math.round(n / S.apps.length * 100) : 0;
  patch($('side'), `<div class="side-sec">${t('navMain')}</div>` + nav.map(x => `<button class="nav ${S.page === x[0] ? 'on' : ''}" ${S.page === x[0] ? 'aria-current="page"' : ''} onclick="go('${x[0]}')"><i class="ti ${x[1]}"></i>${t(x[0])}${x[2] ? `<span class="count">${x[2]}</span>` : ''}</button>`).join('')
    // The apps page already shows readiness in its ring, so the side card only appears elsewhere.
    + (S.page === 'apps' ? '' : `<div class="ready"><small>${t('ready')}</small><div class="n">${pct}%</div><div class="bar"><i style="width:${pct}%"></i></div></div>`));
  const pages: Record<string, () => string> = { apps: pgApps, services: pgServices, drivers: pgDrivers, php: pgPhp, activity: pgActivity, settings: pgSettings, ...PAGES };
  const pg = pages[S.page] || pages.apps;
  const m = $('main'), sc = m.scrollTop;
  // The restart banner sits before the page so it stays pinned at the top of every page.
  const html = `<div id="rbar">${rbarInner()}</div>` + pg();
  if (renderNav.full || !m.firstElementChild) m.innerHTML = html; else patch(m, html);
  if (!renderNav.full) m.scrollTop = sc;
  renderNav.full = false;
  if (S.page === 'activity') updateLog();
  renderStatus();
  if (S.modal) renderModal();
}
export function renderStatus() {
  const ap = svcOf('apache'), ma = svcOf('maria');
  patch($('status'), `<span><i class="ti ${S.admin ? 'ti-shield-check' : 'ti-shield-x'}" style="color:${S.admin ? 'var(--ok)' : 'var(--bad)'}"></i>${t(LNX() ? (S.admin ? 'rootOk' : 'rootNo') : S.admin ? 'admin' : 'notAdmin')}</span><span><i class="ti ${S.online ? 'ti-wifi' : 'ti-wifi-off'}"></i>${t(S.online ? 'online' : 'offline')}</span>${S.hw ? `<span><i class="ti ${osIcon(S.hw.os)}"></i>${esc(S.hw.os)}</span>` : ''}<span class="r"></span>`
    + (ap?.installed ? `<span><span class="dot ${ap.running ? '' : 'off'}"></span>Apache</span>` : '')
    + (ma?.installed ? `<span><span class="dot ${ma.running ? '' : 'off'}"></span>MariaDB</span>` : '')
    + (S.php?.active ? `<span style="direction:ltr">PHP ${esc(S.php!.active)}</span>` : '') + selfUpdateBadge() + `<span>D7M v${esc(S.version)}</span>`);
  renderRbar();
}
export function osIcon(os) {
  const o = (os || '').toLowerCase();
  return o.includes('windows') ? 'ti-brand-windows' : o.includes('ubuntu') || o.includes('mint') || o.includes('pop') ? 'ti-brand-ubuntu'
    : o.includes('debian') ? 'ti-brand-debian' : o.includes('fedora') || o.includes('red hat') || o.includes('centos') || o.includes('rocky') ? 'ti-brand-redhat' : 'ti-terminal-2';
}
export function go(p) {
  S.page = p; renderNav.full = true; render();
  if (p === 'php') loadPhp().then(() => S.page === 'php' && render());
  if (p === 'services') refreshSvc();
  PAGE_LOAD[p]?.();
  if (p === 'activity') call('log').then(l => { S.log = l; if (S.page === 'activity') render(); }).catch(() => { });
}

// ---------------------------------------------------------------- live events
export function onEvent(evt, d) {
  switch (evt) {
    case 'boot': return onBoot(d);
    case 'job': {
      const prev = S.jobs[d.key];
      S.jobs[d.key] = d;
      const qi = S.queue.findIndex(j => j.key === d.key);
      if (qi >= 0) S.queue[qi] = d;
      if (d.state === 'done') { toast(tf('toastDone', d.label)); afterJob(d); }
      else if (d.state === 'failed') toast(tf('toastFail', d.label) + ' · ' + (d.error || ''), true);
      else if (d.state === 'cancelled') { delete S.jobs[d.key]; }
      if (prev && prev.state === d.state && prev.phase === d.phase && d.state === 'active') {
        const el = document.querySelector(`[data-prog="${CSS.escape(d.key)}"]`);
        if (el) el.outerHTML = progHTML(d);
        const active = S.queue.find(j => j.state === 'active');
        if ($('dock-bar') && active) {
          const total = S.queue.length, done = S.queue.filter(j => !isLive(j)).length;
          const pct = Math.floor((done + jobFrac(active)) / total * 100);
          $('dock-bar').style.width = pct + '%'; $('dock-p').textContent = pct + '%';
        }
        return;
      }
      return render();
    }
    case 'queue':
      S.queue = d;
      d.forEach(j => { if (j.state !== 'cancelled') S.jobs[j.key] = j; else delete S.jobs[j.key]; });
      Object.keys(S.jobs).forEach(k => { if (S.jobs[k].state === 'queued' && !d.some(j => j.key === k)) delete S.jobs[k]; });
      return render();
    case 'app': {
      const i = S.apps.findIndex(a => a.id === d.id);
      if (i >= 0) S.apps[i] = d;
      if (d.installed && S.jobs[d.id]?.state === 'done') delete S.jobs[d.id];
      if (d.id === 'php') loadPhp().then(render); else render();
      return;
    }
    case 'svc': S.svc = d; S.svcAt = Date.now(); if (S.modal === 'ed') renderStatus(); else render(); return;
    case 'log':
      S.log.push(d);
      if (S.log.length > 2000) S.log.shift();
      queueLogUpdate();
      return;
    default:
      EVENTS[evt]?.(d);
      return;
    case 'cfgChanged':
      toast(tf('extChanged', d.file));
      if (S.ed && S.modal === 'ed' && S.ed.key === d.key) {
        if (!edDirty(d.file)) { delete S.ed.orig[d.file]; if (S.ed.file === d.file) edLoad(d.file, true); }
        S.ed.banner = 'ext'; S.ed.extFile = d.file; renderModal();
      }
      return;
  }
}
export function afterJob(j) {
  if (j.kind === 'winget') { const d = S.tools.find(x => x.id === j.key); if (d) d.installed = true; }
  if (j.kind === 'wu') S.drv.wu = S.drv.wu.filter(w => 'wu-' + w.id !== j.key);
  if (j.key === 'php' || j.key === 'apache') { S.pm = null; loadPhp().then(() => { ensurePm(); render(); }); }
  if (j.key === 'apache' || j.key === 'maria') refreshSvc();
}

// A load that failed says so, shows why, and offers a retry, instead of an empty list or an endless spinner.
export function errCard(title, detail, retry) {
  return `<div class="card scan" role="alert"><div class="radar" style="border-color:var(--bad-soft)"><i class="ti ti-alert-triangle" style="color:var(--bad)"></i></div>
   <div style="font-size:16px;font-weight:600;color:var(--text)">${esc(title)}</div>${detail ? `<div class="mono" style="max-width:560px;user-select:text;white-space:pre-wrap">${esc(detail)}</div>` : ''}
   <button class="btn pri" onclick="${retry}"><i class="ti ti-refresh"></i>${t('retry')}</button></div>`;
}

// ---------------------------------------------------------------- accessible names
// Icon buttons keep their name in data-tip and switches keep their state in the .on class.
// a11y() copies both into ARIA. It only writes when a value differs, so the observer settles.
export function setAttr(e, k, v) { if (v == null || v === '') return; if (e.getAttribute(k) !== v) e.setAttribute(k, v); }
export const textOf = e => (e?.textContent || '').replace(/\s+/g, ' ').trim();
export function swLabel(e) {
  const row = e.closest('.sec-row'), set = e.closest('.set-row'), tog = e.closest('.toggle'), li = e.closest('.li');
  if (row) return textOf(row.querySelector('.sec-t b'));
  if (set) return textOf(set.querySelector('.t h4'));
  if (tog) return [textOf(e.closest('.svc')?.querySelector('h3')), textOf(tog.querySelector(':scope > span'))].filter(Boolean).join(' · ');
  return [li && textOf(li.querySelector('h4')), textOf(e.parentElement)].filter(Boolean).join(' · ');
}
export function a11y() {
  document.querySelectorAll<HTMLElement>('button[data-tip]').forEach(e => { if (!textOf(e)) setAttr(e, 'aria-label', e.dataset.tip); });
  document.querySelectorAll('button.icon-btn:not([data-tip])').forEach(e => {
    if (!textOf(e) && !e.hasAttribute('aria-label') && e.querySelector('.ti-x')) setAttr(e, 'aria-label', t('close'));
  });
  document.querySelectorAll('button.sw').forEach(e => {
    setAttr(e, 'role', 'switch'); setAttr(e, 'aria-checked', String(e.classList.contains('on')));
    if (!e.hasAttribute('aria-label')) setAttr(e, 'aria-label', swLabel(e));
  });
  document.querySelectorAll('span.sw').forEach(e => {
    setAttr(e, 'aria-hidden', 'true');
    const b = e.closest('button'); if (b) setAttr(b, 'aria-pressed', String(e.classList.contains('on')));
  });
  document.querySelectorAll<HTMLInputElement>('input[placeholder]').forEach(e => { if (!e.labels?.length) setAttr(e, 'aria-label', e.placeholder); });
}

// ---------------------------------------------------------------- startup
let bootRun = 0;
export function onBoot(d) {
  if (!$('sp-st')) return;
  for (let i = 0; i < 8; i++) { const r = $('sp-' + i); if (r) r.className = i < d.i ? 'ok' : i === d.i ? 'now' : r.className === 'ok' ? 'ok' : ''; }
  $('sp-st').textContent = (t('b')[d.i] || '') + '…';
  $('sp-d').textContent = '> ' + d.line;
  $('sp-b').style.width = d.p + '%';
  $('sp-p').textContent = Math.round(d.p) + '%';
}
export async function boot() {
  const id = ++bootRun, w = $('win'), sp = $('splash');
  S.modal = null; renderModal();
  w.classList.add('booting'); sp.classList.remove('out', 'gone');
  sp.innerHTML = `<div class="sp-in"><div class="sp-logo">${LOGO}</div><div class="sp-name">D7M</div>
   <div class="sp-bar"><div class="sp-row"><span class="sp-stage" id="sp-st">${t('b')[0]}…</span><b id="sp-p">0%</b></div><div class="bar" style="height:6px"><i id="sp-b" style="width:0%"></i></div><div class="sp-detail" id="sp-d"></div></div>
   <div class="sp-list">${t('b').map((k, i) => `<div id="sp-${i}"><span class="mk"></span>${k}</div>`).join('')}</div></div>
   <div class="sp-foot">${S.version ? `<span>v${esc(S.version)}</span><span>·</span>` : ''}<span>${t('bootFoot')}</span></div>`;
  const started = Date.now();
  try {
    const r = await call('boot');
    if (id !== bootRun) return;
    if (r.resumed) setTimeout(() => toast(tf('resumed', r.resumed)), 2500);
    S.bootErr = null; setPlatform(r.platform); S.apps = r.apps; S.hw = r.hw; S.tools = r.tools || []; S.drvTool = r.drvTool || null; S.mbps = r.mbps; S.online = r.online; S.admin = r.admin; S.svc = r.svc; S.svcAt = Date.now(); S.version = r.version || S.version;
    for (let i = 0; i < 8; i++) { const e = $('sp-' + i); if (e) e.className = 'ok'; }
    $('sp-st').textContent = t('bootReady'); $('sp-d').textContent = '> ' + t('bootDone');
    $('sp-b').style.width = '100%'; $('sp-p').textContent = '100%';
  } catch (e) {
    S.bootErr = e?.message || String(e);
    $('sp-d').textContent = '> ' + t('bootFail') + ' ' + S.bootErr;
    await sleep(1600);
  }
  await sleep(Math.max(lite() ? 200 : 500, (lite() ? 600 : 1800) - (Date.now() - started)));
  if (id !== bootRun) return;
  loadPhp().then(() => { renderStatus(); if (S.page === 'php' || S.page === 'apps') render(); });
  call('log').then(l => S.log = l).catch(() => { });
  render();
  sp.classList.add('out'); w.classList.remove('booting');
  await sleep(lite() ? 0 : 700);
  if (id === bootRun) sp.classList.add('gone');
  loadBranches().then(() => S.page === 'apps' && render());
  const want = location.hash.slice(1);
  if (want && want !== S.page && ['apps', 'services', 'sites', 'drivers', 'php', 'systems', 'tweaks', 'activity', 'settings'].includes(want)) go(want);
}

// ---------------------------------------------------------------- wiring
export function wire() {
  $('lang-btn').onclick = () => toggleLangMenu();
  document.addEventListener('mousedown', e => { if (!(e.target as Element).closest('#lang-menu,#lang-btn')) toggleLangMenu(false); });
  $('theme-btn').onclick = () => setTheme(S.theme === 'light' ? 'dark' : 'light');
  $('set-btn').onclick = () => go('settings');
  $('min-btn').onclick = () => call('win.min');
  $('max-btn').onclick = () => call('win.max');
  $('close-btn').onclick = () => {
    if (S.queue.some(j => j.state === 'active') && !S.settings?.trayOnClose) {
      S.confirm = {
        title: t('closeRunT'),
        text: t('closeRunD'),
        label: t('closeRunB'),
        run: () => { closeModal(); call('exit'); },
      };
      return openModal('confirm');
    }
    call('win.close');
  };
  $('search').addEventListener('input', e => { S.q = (e.target as HTMLInputElement).value; if (S.page !== 'apps') { S.page = 'apps'; renderNav.full = true; } render(); $('search').focus(); });
  document.addEventListener('keydown', e => {
    if (e.key === 'Escape' && $('lang-menu')) { toggleLangMenu(false); $('lang-btn').focus(); return; }
    if (e.key === 'Escape' && S.modal) { S.modal === 'ed' ? edClose() : closeModal(); }
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') { e.preventDefault(); $('search').focus(); }
  });
  $('main').addEventListener('scroll', queueLogUpdate, { passive: true });
  document.addEventListener('contextmenu', e => { if (!(e.target as Element).closest('textarea,input')) e.preventDefault(); });
  // Screen-reader names and switch states follow whatever render() writes.
  let a11yQueued = false;
  new MutationObserver(() => { if (!a11yQueued) { a11yQueued = true; queueMicrotask(() => { a11yQueued = false; a11y(); }); } })
    .observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['class', 'data-tip', 'aria-label', 'role', 'aria-checked', 'aria-pressed', 'placeholder', 'aria-hidden'] });
  a11y();
  // Uptime ticks between status refreshes.
  setInterval(() => {
    ['apache', 'maria'].forEach(k => {
      const el = $('up-' + k);
      if (el && el.dataset.up !== '') el.textContent = upt(+el.dataset.up! + Math.floor((Date.now() - S.svcAt) / 1000));
    });
  }, 1000);
  // The services page refreshes every 4 s, or every 10 s in light mode.
  let polled = Date.now();
  setInterval(() => {
    if (Date.now() - polled < (lite() ? 10000 : 4000)) return;
    polled = Date.now();
    if (S.page === 'services' && !document.hidden && !S.busy.apache && !S.busy.maria && S.modal !== 'ed') refreshSvc();
  }, 1000);
}

export async function start() {
  wire();
  try {
    S.settings = await call('settings.get');
    S.lang = S.settings!.lang || 'en'; S.theme = S.settings!.theme || 'light'; setPlatform(S.settings!.platform);
  } catch { }
  const h = document.documentElement;
  h.lang = S.lang; h.dir = dirOf(S.lang); h.dataset.theme = S.theme;
  applyLite();
  boot();
  // An update downloaded before the window opened (or by an earlier check this session).
  call('self.state').then(info => { if (info?.available) { S.self = { info }; renderStatus(); } }, () => { });
}
