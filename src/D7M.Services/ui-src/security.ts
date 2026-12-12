import { $, LNX, S, call, closeModal, esc, openModal, patch, refreshSvc, render, renderModal, svcOf, t, tf, toast } from './app';
import { MODALS, PAGE_LOAD } from './features';
/* D7M Services · restart banner, Apache/MariaDB security options (Windows Firewall, local-only, hardening)
   and the MariaDB root password. */

// ---------------------------------------------------------------- restart banner
// Pinned at the top of every page while a running service has changes that only apply after a restart.
export function whyText(w) {
  const [k, a, b] = String(w).split('|');
  if (k === 'ext') return tf(b === 'on' ? 'whyExtOn' : 'whyExtOff', a);
  if (k === 'file') return tf('whyFile', a);
  if (k === 'extfile') return tf('whyExtFile', a);
  if (k === 'sec') return t('sec_' + a.replace('.', '_'));
  return w;
}
export function rbarInner() {
  const list = (S.svc || []).filter(s => s.installed && s.pending && s.running && s.key !== 'pma');
  return list.map(s => {
    const label = s.key === 'apache' ? 'Apache' : 'MariaDB', busy = S.busy[s.key];
    const why = (s.pendingWhy || []).map(whyText);
    return `<div class="rbar" data-id="rb-${s.key}"><i class="ti ti-refresh-alert"></i>
      <div class="rb-t"><b>${tf('rbarT', label)}</b>${why.length ? `<small>${why.map(esc).join(' · ')}</small>` : ''}</div>
      <button class="btn sm pri" ${busy ? 'disabled' : ''} onclick="svcDo('${s.key}','restart')">${busy === 'restart' ? '<span class="spin" style="border-color:rgba(255,255,255,.4);border-top-color:#fff"></span>' : '<i class="ti ti-refresh"></i>'}${t('restartNow')}</button></div>`;
  }).join('');
}
export function renderRbar() { const r = $('rbar'); if (r) patch(r, rbarInner()); }

// ---------------------------------------------------------------- security card
export const SEC = {
  apache: [['ap.fw', 'ti-wall'], ['ap.local', 'ti-home-shield'], ['ap.hide', 'ti-eye-off'], ['ap.headers', 'ti-shield-lock'], ['ap.index', 'ti-folder-off']],
  maria: [['ma.fw', 'ti-wall'], ['ma.local', 'ti-home-shield'], ['ma.infile', 'ti-file-off']],
};
export async function loadSec() {
  if (LNX()) return;
  try { S.sec = await call('sec.status'); } catch (e) { S.sec = []; }
  if (S.page === 'services' && S.modal !== 'ed') render();
}
export async function secSet(id, on) {
  S.secBusy = id; render();
  try { S.sec = await call('sec.set', { id, on }); toast(t('sec_' + id.replace('.', '_')) + ' · ' + t(on ? 'secOn' : 'secOff')); }
  catch (e) { toast(e.message, true); }
  S.secBusy = null; await refreshSvc();
}
export function secCol(key) {
  const label = key === 'apache' ? 'Apache' : 'MariaDB';
  const opts = (S.sec || []).filter(o => o.key === key);
  const s = svcOf(key);
  if (!s?.installed || !opts.length) return `<div class="sec-col"><h4><i class="ti ${key === 'apache' ? 'ti-feather' : 'ti-database'}"></i>${label}</h4><p class="sec-none">${S.sec ? tf('secMissing', label) : '<span class="spin"></span>'}</p></div>`;
  const on = opts.filter(o => o.on).length;
  const rows = SEC[key].map(([id, ic]) => {
    const o = opts.find(x => x.id === id);
    if (!o) return '';
    const n = id.replace('.', '_');
    return `<div class="sec-row"><i class="ti ${ic}"></i><div class="sec-t"><b>${t('sec_' + n)}</b><small>${t('secD_' + n)}${o.restart ? ` <span class="sec-tag">${t('secRestart')}</span>` : ''}</small></div>
      ${S.secBusy === id ? '<span class="spin"></span>' : `<button class="sw ${o.on ? 'on' : ''}" ${S.secBusy ? 'disabled' : ''} onclick="secSet('${id}',${!o.on})"></button>`}</div>`;
  }).join('');
  const pw = key === 'maria' ? `<div class="sec-row"><i class="ti ti-key"></i><div class="sec-t"><b>${t('mpwT')}</b><small>${t('mpwD')}</small></div>
      <button class="btn sm sec" ${s.running ? '' : 'disabled'} onclick="openMpw()">${t('mpwBtn')}</button></div>` : '';
  return `<div class="sec-col"><h4><i class="ti ${key === 'apache' ? 'ti-feather' : 'ti-database'}"></i>${label}<span class="pill ${on === opts.length ? 'ok' : ''}">${on}/${opts.length}</span></h4>${rows}${pw}</div>`;
}
export function secCard() {
  if (LNX()) return '';
  return `<div class="card svc sec-card" style="margin-top:14px">
    <div class="svc-h"><div class="logo"><i class="ti ti-shield-half"></i></div><div style="flex:1;min-width:0"><h3>${t('secH')}</h3><p>${t('secL')}</p></div>
     ${S.sec?.length ? `<button class="btn sm sec" ${S.secBusy ? 'disabled' : ''} onclick="secAll()"><i class="ti ti-shield-check"></i>${t('secAll')}</button>` : ''}</div>
    <div class="two">${secCol('apache')}${secCol('maria')}</div>
    <div class="alert" style="background:var(--surface-2);color:var(--muted)"><i class="ti ti-info-circle"></i><span>${t('secNote')}</span></div>
  </div>`;
}
// Turns on every option that is off, one at a time (each one is tested before the next).
export async function secAll() {
  for (const o of (S.sec || []).filter(o => !o.on)) {
    S.secBusy = o.id; render();
    try { S.sec = await call('sec.set', { id: o.id, on: true }); }
    catch (e) { toast(e.message, true); break; }
  }
  S.secBusy = null; await refreshSvc();
  toast(t('secAllDone'));
}

// ---------------------------------------------------------------- MariaDB root password
export function openMpw() { S.mpw = { cur: '', pw: '', pw2: '', show: false, err: '', busy: false }; openModal('mpw'); setTimeout(() => $('mpw0')?.focus(), 50); }
MODALS.mpw = () => {
  const m = S.mpw, ty = m.show ? 'text' : 'password';
  const field = (id, label, ic, key, enter?) => `<div class="field"><label for="${id}">${label}</label><div class="in"><i class="ti ${ic}" style="color:var(--faint)"></i><input id="${id}" type="${ty}" value="${esc(m[key])}" autocomplete="off" oninput="S.mpw.${key}=this.value;S.mpw.err='';$('mpw-err').textContent=''" ${enter ? `onkeydown="if(event.key==='Enter')mpwGo()"` : ''}>${id === 'mpw0' ? `<button class="icon-btn" style="height:26px" onclick="S.mpw.show=!S.mpw.show;renderModal()"><i class="ti ${m.show ? 'ti-eye-off' : 'ti-eye'}"></i></button>` : ''}</div></div>`;
  return `<div class="modal" style="width:500px"><div class="m-h"><div class="logo"><i class="ti ti-key"></i></div><div style="flex:1"><h2>${t('mpwT')}</h2><p>${t('mpwS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    ${field('mpw0', t('mpwCur'), 'ti-lock-open', 'cur')}
    ${field('mpw1', t('mpwNew'), 'ti-lock', 'pw')}
    ${field('mpw2', t('pw2'), 'ti-lock-check', 'pw2', true)}
    <div class="err" id="mpw-err">${esc(m.err)}</div>
    <div class="alert" style="background:var(--surface-2);color:var(--muted)"><i class="ti ti-info-circle"></i><span>${t('mpwNote')}</span></div>
   </div>
   <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" ${m.busy ? 'disabled' : ''} onclick="mpwGo()">${m.busy ? '<span class="spin" style="border-color:rgba(255,255,255,.4);border-top-color:#fff"></span>' : '<i class="ti ti-check"></i>'}${t('mpwBtn')}</button></div></div>`;
};
export async function mpwGo() {
  const m = S.mpw;
  const fail = msg => { m.err = msg; $('mpw-err').textContent = msg; };
  if (m.pw.length < 4) return fail(t('pwShort'));
  if (m.pw !== m.pw2) return fail(t('pwMatch'));
  if (m.pw === m.cur) return fail(t('mpwSame'));
  m.busy = true; renderModal();
  try {
    await call('maria.password', { current: m.cur, next: m.pw });
    S.mpw = null; closeModal(); toast(t('mpwDone'));
  } catch (e) { m.busy = false; m.err = e.message; renderModal(); }
}

PAGE_LOAD.services = loadSec;

