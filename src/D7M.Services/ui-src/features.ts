import type { Settings } from './types';
import { $, LNX, S, act, appById, call, closeModal, defaultOptions, esc, installApps, isLive, openModal, render, renderModal, renderStatus, t, tf, toast } from './app';
/* D7M Services v1.1: updates, hands-free mode, extra apps, local sites, Windows tweaks, self-update. */

export const PAGES: Record<string, any> = {};
export const MODALS: Record<string, any> = {};
export const EVENTS: Record<string, any> = {};
export const PAGE_LOAD: Record<string, any> = {};

// ---------------------------------------------------------------- updates
export const updatable = () => S.apps.filter(a => a.updatable && !isLive(S.jobs[a.id]));
export function updateAll() {
  const ids = updatable().map(a => a.id);
  if (ids.length) installApps(ids, {});
}

// ---------------------------------------------------------------- hands-free
export function openHandsFree() {
  const miss = S.apps.filter(a => !a.installed && !isLive(S.jobs[a.id]));
  S.hf = { reboot: true, updates: true, drivers: true, pw: '', pw2: '', show: false, err: '', needPw: miss.some(a => a.id === 'maria') };
  openModal('hf');
}
MODALS.hf = () => {
  const h = S.hf, miss = S.apps.filter(a => !a.installed && !isLive(S.jobs[a.id])), ups = updatable();
  const items = [...miss, ...(h.updates ? ups : [])];
  const drv = h.drivers ? hfDriverJobs() : [], total = items.length + drv.length;
  return `<div class="modal" style="width:620px"><div class="m-h"><div class="logo"><i class="ti ti-robot"></i></div><div style="flex:1"><h2>${t('hfT')}</h2><p>${t('hfS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    ${total ? `<div class="cores" style="margin-bottom:16px">${[...drv.map(d => ({ icon: d.icon, name: d.label, installed: false })), ...items].map(a => `<span class="tag" style="font-size:12px;padding:4px 9px;display:inline-flex;gap:6px;align-items:center"><i class="ti ${a.icon}" style="font-size:14px"></i>${esc(a.name)}${a.installed ? ` <span style="color:var(--primary)">↑</span>` : ''}</span>`).join('')}</div>` : `<div class="empty">${t('hfNothing')}</div>`}
    <label class="hf-opt"><input type="checkbox" ${h.drivers ? 'checked' : ''} onchange="S.hf.drivers=this.checked;renderModal()"><span>${S.drvTool ? tf('hfDrivers', `<bdi>${esc(S.drvTool)}</bdi>`) : t('hfDriversWu')}</span></label>
    ${ups.length ? `<label class="hf-opt"><input type="checkbox" ${h.updates ? 'checked' : ''} onchange="S.hf.updates=this.checked;renderModal()">${tf('hfUpdates', ups.length)}</label>` : ''}
    <label class="hf-opt"><input type="checkbox" ${h.reboot ? 'checked' : ''} onchange="S.hf.reboot=this.checked">${t('hfReboot')}</label>
    <div class="note" style="margin:10px 0 4px"><i class="ti ti-bolt" style="color:var(--primary)"></i><span>${t('hfAwake')}</span></div>
    <div class="note" style="margin-bottom:14px"><i class="ti ti-file-report" style="color:var(--primary)"></i><span>${t('hfReport')}</span></div>
    ${h.needPw ? `<div class="sec-title" style="margin-top:6px">${t('mariaT')}</div><p class="sec-note">${t('mariaS')}</p>
     <div class="field"><label for="hf1">${t('pw')}</label><div class="in"><i class="ti ti-lock" style="color:var(--faint)"></i><input id="hf1" type="${h.show ? 'text' : 'password'}" value="${esc(h.pw)}" oninput="S.hf.pw=this.value;$('hf-err').textContent=''"><button class="icon-btn" style="height:26px" onclick="S.hf.show=!S.hf.show;renderModal()"><i class="ti ${h.show ? 'ti-eye-off' : 'ti-eye'}"></i></button></div></div>
     <div class="field"><label for="hf2">${t('pw2')}</label><div class="in"><i class="ti ti-lock-check" style="color:var(--faint)"></i><input id="hf2" type="${h.show ? 'text' : 'password'}" value="${esc(h.pw2)}" oninput="S.hf.pw2=this.value;$('hf-err').textContent=''"></div></div>
     <div class="err" id="hf-err">${esc(h.err)}</div>` : ''}
   </div>
   <div class="m-f"><span class="sum"><b>${tf('hfItems', total)}</b></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" ${total ? '' : 'disabled'} onclick="hfStart()"><i class="ti ti-player-play"></i>${t('hfStart')}</button></div></div>`;
};
// Driver jobs hands-free adds before the apps; the backend builds the same two (Bridge "install").
export function hfDriverJobs() {
  const list: { key: string; kind: string; label: string; icon: string }[] = [];
  if (S.drvTool) list.push({ key: 'drv-vendor', kind: 'vendor', label: S.drvTool, icon: 'ti-device-laptop' });
  list.push({ key: 'drv-wu', kind: 'wuall', label: t('hfDrvWu'), icon: 'ti-brand-windows' });
  return list.filter(d => !isLive(S.jobs[d.key]));
}
export function hfStart() {
  const h = S.hf;
  const miss = S.apps.filter(a => !a.installed && !isLive(S.jobs[a.id])).map(a => a.id);
  const ids = [...miss, ...(h.updates ? updatable().map(a => a.id) : [])];
  const opts = defaultOptions(ids);
  if (h.needPw) {
    if (h.pw.length < 4) { h.err = t('pwShort'); $('hf-err').textContent = h.err; return; }
    if (h.pw !== h.pw2) { h.err = t('pwMatch'); $('hf-err').textContent = h.err; return; }
    opts.maria = { password: h.pw };
  }
  if (!ids.length && !h.drivers) return;
  closeModal();
  if (h.drivers) hfDriverJobs().forEach(d => { S.jobs[d.key] = { key: d.key, kind: d.kind, label: d.label, state: 'queued', phase: 'install', p: 0 }; });
  ids.forEach(id => { S.jobs[id] = { key: id, kind: 'app', label: appById(id)?.name || id, state: 'queued', phase: 'download', p: 0 }; });
  render();
  act(() => call('install', { ids, options: opts, unattended: !!h.reboot, drivers: !!h.drivers }));
  S.hf = null;
}

// restart countdown
EVENTS.reboot = d => {
  S.rb = { left: d.seconds };
  openModal('rb');
  clearInterval(S.rbTimer);
  S.rbTimer = setInterval(() => {
    if (!S.rb) return clearInterval(S.rbTimer);
    S.rb.left = Math.max(0, S.rb.left - 1);
    const el = $('rb-left'); if (el) el.textContent = S.rb.left;
    const bar = $('rb-bar'); if (bar) bar.style.width = (S.rb.left / d.seconds * 100) + '%';
  }, 1000);
};
MODALS.rb = () => `<div class="modal" style="width:500px"><div class="m-h"><div class="logo"><i class="ti ti-rotate-clockwise-2" style="color:var(--warn)"></i></div><div style="flex:1"><h2>${t('rbT')}</h2><p>${tf('rbS', `<b id="rb-left">${S.rb.left}</b>`)}</p></div></div>
  <div class="m-b"><div class="bar"><i id="rb-bar" style="width:100%;transition:width 1s linear"></i></div></div>
  <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="rbCancel()">${t('rbCancel')}</button><button class="btn pri" onclick="act(()=>call('reboot.now'))"><i class="ti ti-rotate-clockwise-2"></i>${t('rbNow')}</button></div></div>`;
export function rbCancel() { S.rb = null; clearInterval(S.rbTimer); closeModal(); act(() => call('reboot.cancel')); }

// report at the end of a batch
EVENTS.batch = r => {
  S.report = r;
  if (r.items.length >= 2 || r.unattended || r.items.some(i => i.state === 'failed')) openModal('report');
};
MODALS.report = () => {
  const r = S.report, ok = r.items.filter(i => i.state === 'done').length, fail = r.items.filter(i => i.state === 'failed').length;
  const mins = Math.max(1, Math.round((+new Date(r.ended) - +new Date(r.started)) / 60000));
  const row = i => `<div class="li"><div class="logo" style="width:34px;height:34px;font-size:17px;color:${i.state === 'done' ? 'var(--ok)' : i.state === 'failed' ? 'var(--bad)' : 'var(--muted)'}"><i class="ti ${i.state === 'done' ? 'ti-circle-check' : i.state === 'failed' ? 'ti-alert-circle' : 'ti-player-pause'}"></i></div><div class="t"><h4 style="direction:inherit">${esc(i.label)}</h4>${i.error ? `<p style="color:var(--bad);white-space:normal;user-select:text">${esc(i.error)}</p>` : ''}</div><span class="mono muted" style="font-size:12px">${i.seconds >= 60 ? Math.round(i.seconds / 60) + ' ' + t('min') : i.seconds + t('sec')}</span></div>`;
  return `<div class="modal" style="width:640px"><div class="m-h"><div class="logo"><i class="ti ti-file-report"></i></div><div style="flex:1"><h2>${t('repT')}</h2><p>${tf('repS', ok, fail, mins)}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b"><div class="list" style="padding:0">${r.items.map(row).join('')}</div></div>
   <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="openFolder(${JSON.stringify(r.file).replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i>${t('repOpen')}</button><button class="btn pri" onclick="closeModal()">${t('done')}</button></div></div>`;
};
EVENTS.selfProgress = p => { for (const id of ['self-status', 'sb-upd-t', 'upd-st']) { const el = $(id); if (el) el.textContent = tf('selfDl', p); } };
// A background check found a new version (and in automatic mode downloaded it).
EVENTS.selfState = info => { S.self = { info }; render(); };

// ---------------------------------------------------------------- add app (winget)
export async function openAddApp() {
  S.aa = { q: '', results: null, busy: false, suggested: [], cat: 'all', added: new Set() };
  openModal('aa');
  try { S.aa.suggested = await call('winget.suggested'); } catch { }
  if (S.modal === 'aa') renderModal();
  setTimeout(() => $('aa-q')?.focus(), 50);
}
export function aaCat(c: string) { S.aa.cat = c; renderModal(); }
MODALS.aa = () => {
  const a = S.aa, prefix = LNX() ? 'f:' : 'w:';
  const row = r => {
    const has = S.apps.some(x => x.id === prefix + r.id) || a.added.has(r.id);
    const add = esc(JSON.stringify({ id: r.id, name: r.name, icon: r.icon }));
    return `<div class="li"><div class="logo" style="width:36px;height:36px;font-size:18px"><i class="ti ${esc(r.icon || 'ti-package')}"></i></div><div class="t"><h4 style="direction:inherit"><bdi>${esc(r.name)}</bdi></h4><p class="mono">${esc(r.id)}${r.version ? ' · ' + esc(r.version) : ''}</p></div>${has ? `<span class="pill ok">${t('added')}</span>` : `<button class="btn sm pri" onclick="addCustom(${add})"><i class="ti ti-plus"></i>${t('add')}</button>`}</div>`;
  };
  // The catalog comes grouped by category (apps.json); chips filter it, and "All" shows every group under its name.
  const cats: string[] = [...new Set<string>(a.suggested.map(s => s.cat).filter(Boolean))];
  const names = t('cat') || {};
  const group = (c: string) => `<div class="grp">${esc(names[c] || c)}</div><div class="list" style="padding:0">${a.suggested.filter(s => s.cat === c).map(row).join('')}</div>`;
  const chips = cats.length > 1 ? `<div class="chips" role="tablist">${['all', ...cats].map(c => `<button role="tab" aria-selected="${a.cat === c}" class="${a.cat === c ? 'on' : ''}" onclick="aaCat('${c}')">${esc(c === 'all' ? t('catAll') : names[c] || c)}</button>`).join('')}</div>` : '';
  const catalog = !a.suggested.length ? ''
    : !cats.length ? `<div class="grp">${t('suggested')}</div><div class="list" style="padding:0">${a.suggested.map(row).join('')}</div>`
    : chips + (a.cat === 'all' ? cats.map(group).join('') : group(a.cat));
  return `<div class="modal" style="width:680px"><div class="m-h"><div class="logo"><i class="ti ti-plus"></i></div><div style="flex:1"><h2>${t('addT')}</h2><p>${t(LNX() ? 'addSL' : 'addS')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    <div class="field" style="margin-bottom:10px"><div class="in"><i class="ti ti-search" style="color:var(--faint)"></i><input id="aa-q" value="${esc(a.q)}" placeholder="${t(LNX() ? 'searchWL' : 'searchW')}" style="direction:ltr" onkeydown="if(event.key==='Enter')aaSearch(this.value)"><button class="btn sm sec" onclick="aaSearch($('aa-q').value)"><i class="ti ti-search"></i></button></div></div>
    ${a.busy ? `<div class="empty"><span class="spin"></span> ${t(LNX() ? 'searchingL' : 'searching')}</div>`
      : a.results ? (a.results.length ? `<div class="list" style="padding:0">${a.results.map(row).join('')}</div>` : `<div class="empty">${t('noResults')}</div>`)
      : catalog}
   </div></div>`;
};
export async function aaSearch(q) {
  S.aa.q = q; S.aa.busy = true; renderModal();
  try { S.aa.results = await call('winget.search', { q }); } catch (e) { toast(e.message, true); S.aa.results = []; }
  S.aa.busy = false; if (S.modal === 'aa') renderModal();
}
export async function addCustom(r) {
  try {
    const dto = await call('custom.add', r);
    if (!S.apps.some(a => a.id === dto.id)) S.apps.push(dto);
    S.aa.added.add(r.id); renderModal(); render();
  } catch (e) { toast(e.message, true); }
}
export async function removeCustom(id) {
  await act(() => call('custom.remove', { id }));
  S.apps = S.apps.filter(a => a.id !== id); render();
}

// ---------------------------------------------------------------- sites page
PAGE_LOAD.sites = async () => { try { S.sites = await call('sites.list'); } catch (e) { toast(e.message, true); } if (S.page === 'sites') render(); };
PAGES.sites = () => {
  const head = `<div class="head"><div><div class="eyebrow">${t('sitesEy')}</div><h1>${t('sitesH')}</h1><p class="lead">${t('sitesL')}</p></div>${S.sites?.apache ? `<button class="btn pri" onclick="openSite()"><i class="ti ti-plus"></i>${t('newSite')}</button>` : ''}</div>`;
  if (!S.sites) return `<div class="fade">${head}<div class="card empty"><span class="spin"></span></div></div>`;
  if (!S.sites.apache) return `<div class="fade">${head}<div class="card scan"><div class="radar"><i class="ti ti-world-www"></i></div><div>${t('needApache')}</div><button class="btn pri" onclick="startApp('apache')"><i class="ti ti-download"></i>${t('install')} Apache</button></div></div>`;
  if (!S.sites!.sites.length) return `<div class="fade">${head}<div class="card scan"><div class="radar"><i class="ti ti-world-www"></i></div><div style="font-size:16px;font-weight:600;color:var(--text)">${t('sitesEmpty')}</div><div>${t('sitesEmptyL')}</div><button class="btn pri" onclick="openSite()"><i class="ti ti-plus"></i>${t('newSite')}</button></div></div>`;
  const busy = S.busy.site;
  const row = s => `<div class="li"><div class="logo"><i class="ti ${s.https ? 'ti-shield-lock' : 'ti-world-www'}" style="${s.https ? 'color:var(--ok)' : ''}"></i></div>
    <div class="t"><h4><a href="#" onclick="openUrl('${esc(s.url)}');return false" style="color:var(--text);text-decoration:none">${esc(s.name)}</a> ${busy === s.name ? '<span class="spin"></span>' : ''}</h4><p class="mono" title="${esc(s.docRoot)}">${esc(s.docRoot)}${s.docRoot !== s.root ? ' · ' + t('publicNote') : ''}${s.rootExists ? '' : ` · <span style="color:var(--bad)">${t('folderMissing')}</span>`}</p></div>
    <span style="display:flex;align-items:center;gap:8px;font-size:12.5px;color:var(--muted)">${t('https')}<button class="sw ${s.https ? 'on' : ''}" ${busy ? 'disabled' : ''} onclick="siteHttps('${esc(s.name)}',${!s.https})"></button></span>
    <button class="icon-btn tip" data-tip="${esc(s.url)}" onclick="openUrl('${esc(s.url)}')"><i class="ti ti-external-link"></i></button>
    <button class="icon-btn tip" data-tip="${esc(s.root)}" onclick="openFolder(${JSON.stringify(s.root).replace(/"/g, '&quot;')})"><i class="ti ti-folder"></i></button>
    <button class="icon-btn tip" data-tip="${t('remove')}" onclick="siteRemove('${esc(s.name)}')"><i class="ti ti-trash"></i></button></div>`;
  return `<div class="fade">${head}<div class="card list">${S.sites!.sites.map(row).join('')}</div></div>`;
};
export function openSite() { S.ns = { name: '', root: '', https: false, err: '', busy: false }; openModal('site'); setTimeout(() => $('ns-name')?.focus(), 50); }
MODALS.site = () => {
  const n = S.ns;
  return `<div class="modal" style="width:560px"><div class="m-h"><div class="logo"><i class="ti ti-world-www"></i></div><div style="flex:1"><h2>${t('newSite')}</h2><p>${t('sitesL')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    <div class="field"><label for="ns-name">${t('siteName')}</label><div class="in"><i class="ti ti-world" style="color:var(--faint)"></i><input id="ns-name" value="${esc(n.name)}" placeholder="myapp.test" oninput="S.ns.name=this.value.trim().toLowerCase();$('ns-err').textContent=''"></div></div>
    <div class="field"><label for="ns-root">${t('siteFolder')}</label><div class="in"><i class="ti ti-folder" style="color:var(--faint)"></i><input id="ns-root" value="${esc(n.root)}" placeholder="${esc(t('siteFolderPh'))}" oninput="S.ns.root=this.value"><button class="btn sm sec" onclick="pickFolder()">${t('browse')}</button></div></div>
    <label class="hf-opt"><input type="checkbox" ${n.https ? 'checked' : ''} onchange="S.ns.https=this.checked">${t('httpsOpt')}</label>
    <div class="note" style="margin-top:6px"><i class="ti ti-certificate" style="color:var(--primary)"></i><span>${t('httpsNote')}</span></div>
    <div class="err" id="ns-err" style="margin-top:10px">${esc(n.err)}</div>
   </div>
   <div class="m-f"><span class="sum"></span><button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" ${n.busy ? 'disabled' : ''} onclick="siteCreate()">${n.busy ? '<span class="spin" style="border-color:rgba(255,255,255,.4);border-top-color:#fff"></span>' : '<i class="ti ti-plus"></i>'}${t('create')}</button></div></div>`;
};
export async function pickFolder() {
  try { const p = await call('pick.folder', { start: S.ns.root || 'C:\\' }); if (p) { S.ns.root = p; renderModal(); } } catch (e) { toast(e.message, true); }
}
export async function siteCreate() {
  const n = S.ns;
  let name = n.name.trim().toLowerCase();
  if (name && !name.includes('.')) name += '.test';
  if (!/^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$/.test(name)) { n.err = t('nameErr'); $('ns-err').textContent = n.err; return; }
  n.busy = true; renderModal();
  try {
    S.sites!.sites = await call('sites.add', { name, root: n.root || null, https: n.https });
    closeModal(); toast(name); render();
  } catch (e) { n.busy = false; n.err = e.message; renderModal(); }
}
export async function siteHttps(name, on) {
  S.busy.site = name; render();
  try { S.sites!.sites = await call('sites.https', { name, on }); } catch (e) { toast(e.message, true); }
  S.busy.site = null; render();
}
export function siteRemove(name) {
  S.confirm = { title: tf('delSite', name), text: t('delSiteS'), label: t('remove') };
  S.confirm.run = async () => {
    closeModal(); S.busy.site = name; render();
    try { S.sites!.sites = await call('sites.remove', { name }); } catch (e) { toast(e.message, true); }
    S.busy.site = null; render();
  };
  openModal('confirm');
}

// ---------------------------------------------------------------- Windows tweaks page
PAGE_LOAD.tweaks = async () => {
  try { S.tw = await call('tweaks.list'); } catch (e) { toast(e.message, true); }
  if (S.page === 'tweaks') render();
  try { S.bloat = await call('bloat.list'); S.bloatSel = new Set(); } catch { S.bloat = []; }
  if (S.page === 'tweaks') render();
};
const TW_IC = { explorer: 'ti-folder', taskbar: 'ti-layout-bottombar', look: 'ti-palette', privacy: 'ti-shield-lock', system: 'ti-settings', gaming: 'ti-device-gamepad-2', dev: 'ti-code' };
PAGES.tweaks = () => {
  const head = `<div class="head"><div><div class="eyebrow">${t('twEy')}</div><h1>${t('twH')}</h1><p class="lead">${t('twL')}</p></div>${S.twExplorer ? `<button class="btn sec" onclick="restartExplorer()"><i class="ti ti-refresh"></i>${t('restartExplorer')}</button>` : ''}</div>`;
  if (!S.tw) return `<div class="fade">${head}<div class="card empty"><span class="spin"></span></div></div>`;
  const groups = ['explorer', 'taskbar', 'look', 'privacy', 'system', 'gaming', 'dev'];
  const q = (S.twQ || '').trim().toLowerCase(), hit = w => !q || (t('tw')[w.id] || []).join(' ').toLowerCase().includes(q) || t('grp')[w.group].toLowerCase().includes(q);
  const row = w => `<div class="tw-row"><div class="t"><h4>${t('tw')[w.id][0]}</h4><p>${t('tw')[w.id][1]}${w.needsSignOut ? ' · ' + t('signOutNote') : ''}${w.needsRestart ? ' · ' + t('restartPcNote') : ''}</p></div><button class="sw ${w.on ? 'on' : ''}" role="switch" aria-checked="${w.on}" aria-label="${esc(t('tw')[w.id][0])}" onclick="setTweak('${w.id}',${!w.on})"></button></div>`;
  const on = l => l.filter(w => w.on).length;
  const sel = groups.includes(S.twG || '') ? S.twG! : '';
  const chips = `<div class="tw-chips" role="tablist">${['', ...groups].map(g => {
    const l = g ? S.tw!.filter(w => w.group === g) : S.tw!;
    return `<button role="tab" aria-selected="${sel === g}" class="${sel === g ? 'on' : ''}" title="${esc(tf('twCount', on(l), l.length))}" onclick="S.twG='${g}';render()">${g ? `<i class="ti ${TW_IC[g]}"></i>` : ''}${g ? t('grp')[g] : t('all')}</button>`;
  }).join('')}</div>`;
  // Two columns of about the same height: each group, in order, goes to the shorter one.
  const cols: string[][] = [[], []], h = [0, 0];
  groups.filter(g => !sel || g === sel).map(g => [g, S.tw!.filter(w => w.group === g && hit(w))] as const).filter(([, l]) => l.length).forEach(([g, l]) => {
    const c = h[1] < h[0] ? 1 : 0;
    h[c] += l.length + 1.5;
    cols[c].push(`<section class="card tw-group"><div class="tw-gh"><i class="ti ${TW_IC[g]}"></i><h3>${t('grp')[g]}</h3><span>${tf('twCount', on(l), l.length)}</span></div>${l.map(row).join('')}</section>`);
  });
  const cards = cols[0].length ? cols.filter(c => c.length).map(c => `<div class="tw-col">${c.join('')}</div>`).join('') : '';
  const bloat = S.bloat == null ? `<div class="empty"><span class="spin"></span></div>`
    : S.bloat.length ? `<div class="ext" style="padding:4px 0 12px">${S.bloat.map(b => `<label style="direction:inherit"><input type="checkbox" ${S.bloatSel?.has(b.id) ? 'checked' : ''} onchange="S.bloatSel[this.checked?'add':'delete']('${b.id}');render()">${esc(b.name)}</label>`).join('')}</div>
       <button class="btn sm danger" ${S.bloatSel?.size ? '' : 'disabled'} onclick="removeBloat()"><i class="ti ti-trash"></i>${tf('removeSel', S.bloatSel?.size || 0)}</button>`
    : `<div class="muted" style="font-size:13px;padding:6px 0">${t('bloatNone')}</div>`;
  return `<div class="fade">${head}
   ${S.twExplorer ? `<div class="alert" style="margin-bottom:14px"><i class="ti ti-info-circle"></i><span>${t('explorerNote')}</span></div>` : ''}
   <div class="tw-bar"><div class="tw-find"><i class="ti ti-search"></i><input id="tw-q" type="search" placeholder="${esc(t('twFind'))}" value="${esc(S.twQ || '')}" oninput="S.twQ=this.value;render();const e=document.getElementById('tw-q');e.focus();e.setSelectionRange(e.value.length,e.value.length)"><span>${tf('twCount', on(S.tw!), S.tw!.length)}</span></div>${chips}</div>
   ${cards ? `<div class="tw-cols">${cards}</div>` : `<div class="card empty">${t('twNone')}</div>`}
   <div class="sec-title">${t('bloatT')}</div><p class="sec-note">${t('bloatL')}</p><div class="card" style="padding:14px 18px">${bloat}</div></div>`;
};
export async function setTweak(id, on) {
  try {
    S.tw = await call('tweaks.set', { id, on });
    if (S.tw!.find(w => w.id === id)?.needsExplorer) S.twExplorer = true;
  } catch (e) { toast(e.message, true); }
  render();
}
export async function restartExplorer() { await act(() => call('explorer.restart')); S.twExplorer = false; render(); }
export function removeBloat() {
  const ids = [...S.bloatSel];
  S.confirm = { title: tf('bloatAsk', ids.length), text: t('bloatAskS'), label: t('remove') };
  S.confirm.run = async () => {
    closeModal(); S.bloat = null; render();
    try { S.bloat = await call('bloat.remove', { ids }); } catch (e) { toast(e.message, true); S.bloat = []; }
    S.bloatSel = new Set(); render();
  };
  openModal('confirm');
}

// ---------------------------------------------------------------- settings: D7M updates
export function selfUpdateRow() {
  const u = S.self || {}, st = S.settings || ({} as Partial<Settings>);
  let status = '';
  if (u.busy) status = `<span class="spin"></span> ${t('checking')}`;
  else if (u.info?.error === 'private' && !st.hasToken) status = t('privateRepo');
  else if (u.info?.error) status = `<span style="color:var(--bad)">${esc(u.info.error === 'private' ? t('privateRepo') : u.info.error)}</span>`;
  else if (u.info?.ready) status = `<b style="color:var(--primary)">${tf('updReady', esc(u.info.latest))}</b>`;
  else if (u.info?.available) status = `<b style="color:var(--primary)">${tf('newVer', esc(u.info.latest))}</b>`;
  else if (u.info) status = t('upToDate');
  const needToken = u.info?.error === 'private';
  return `<div class="set-row" style="display:block"><div style="display:flex;align-items:center;gap:16px"><div class="t" style="flex:1"><h4>${t('selfT')}</h4><p>${tf('selfD', esc(st.version || S.version))} <span id="self-status">${status}</span></p></div>
    ${u.info?.available ? `<button class="btn sm pri" onclick="selfInstall()"><i class="ti ti-arrow-up-circle"></i>${t(u.info.ready ? 'restartUpd' : 'installUpd')}</button>` : `<button class="btn sm sec" onclick="selfCheck()"><i class="ti ti-refresh"></i>${t('check')}</button>`}</div>
    <div style="display:flex;align-items:center;gap:16px;margin-top:14px"><div class="t" style="flex:1"><h4>${t('autoUpdT')}</h4><p>${t('autoUpdD')}</p></div><div class="seg">${(['auto', 'notify', 'off'] as const).map(m => `<button class="${(st.autoUpdate || 'auto') === m ? 'on' : ''}" onclick="setSetting('autoUpdate','${m}')">${t('au_' + m)}</button>`).join('')}</div></div>
    ${needToken ? `<div class="field" style="margin:12px 0 0"><div class="in"><i class="ti ti-key" style="color:var(--faint)"></i><input id="gh-token" type="password" placeholder="${t('tokenPh')}" style="direction:ltr"><button class="btn sm sec" onclick="saveToken()">${t('saveToken')}</button></div></div>` : ''}</div>`;
}
export async function selfCheck() {
  S.self = { busy: true }; render();
  try { S.self = { info: await call('self.check') }; } catch (e) { S.self = { info: { error: e.message } }; }
  render();
}
/** The status-bar button when a new version is out: ready to install, or to download first. */
export function selfUpdateBadge() {
  const i = S.self?.info;
  if (!i?.available) return '';
  return `<button class="sb-upd" onclick="selfInstall()" title="${esc(tf(i.ready ? 'updReady' : 'newVer', i.latest))}"><i class="ti ti-arrow-up-circle"></i><span id="sb-upd-t">${esc(i.ready ? t('restartUpd') : tf('updBar', i.latest))}</span></button>`;
}
export async function selfInstall() {
  for (const id of ['self-status', 'sb-upd-t']) { const el = $(id); if (el) el.textContent = tf('selfDl', 0); }
  await act(() => call('self.install'));
}

// ---------------------------------------------------------------- update check at startup
/** Asks GitHub for a new version each time D7M opens and, if there is one, offers it in a window: update now, or skip
 * until the next start. Stays quiet when updates are off, when D7M is carrying on after a restart, or when work is running. */
export async function startupUpdateCheck(resumed = 0) {
  if ((S.settings?.autoUpdate || 'auto') === 'off' || resumed || S.online === false) return;
  let info;
  try { info = await call('self.check'); } catch { return; }
  if (!info?.available) return;
  S.self = { info }; renderStatus();
  if (S.page === 'settings') render();
  if (S.modal || S.queue.some(isLive)) return;
  S.upd = { busy: false };
  openModal('upd');
}
/** The bullet points of the release notes: the Arabic section in Arabic, otherwise the first section. */
export function updNews(notes: string | null | undefined, lang: string): string[] {
  if (!notes) return [];
  const parts = notes.split(/^###\s+/m).slice(1).map(p => ({ head: p.split('\n')[0], body: p }));
  const sec = (lang === 'ar' && parts.find(p => /[\u0600-\u06FF]/.test(p.head))) || parts.find(p => !/[\u0600-\u06FF]/.test(p.head)) || { body: notes };
  return sec.body.split('\n').filter(l => /^\s*[-*]\s+/.test(l)).slice(0, 6)
    .map(l => l.replace(/^\s*[-*]\s+/, '').replace(/\*\*|`/g, '').trim()).filter(Boolean);
}
MODALS.upd = () => {
  const i = S.self?.info || {}, u = S.upd || {}, news = updNews(i.notes, S.lang);
  return `<div class="modal" style="width:540px"><div class="m-h"><div class="logo"><i class="ti ti-arrow-up-circle" style="color:var(--primary)"></i></div><div style="flex:1"><h2>${t('updT')}</h2><p>${tf('updS', `<b>${esc(i.current || S.version || '')}</b>`, `<b>${esc(i.latest || '')}</b>`)}</p></div></div>
   ${news.length ? `<div class="m-b"><div class="upd-news"><small>${t('updNews')}</small><ul>${news.map(n => `<li><i class="ti ti-point-filled"></i><span>${esc(n)}</span></li>`).join('')}</ul></div></div>` : ''}
   <div class="m-f"><span class="sum" id="upd-st">${u.busy ? tf('selfDl', 0) : ''}</span>
    <button class="btn sec" ${u.busy ? 'disabled' : ''} onclick="closeModal()">${t('updSkip')}</button>
    <button class="btn pri" ${u.busy ? 'disabled' : ''} onclick="updNow()">${u.busy ? '<span class="spin" style="border-color:rgba(255,255,255,.4);border-top-color:#fff"></span>' : '<i class="ti ti-download"></i>'}${t('updNow')}</button></div></div>`;
};
export async function updNow() {
  S.upd = { busy: true }; renderModal();
  try { await call('self.install'); }
  catch (e) { S.upd = { busy: false }; renderModal(); toast(e.message, true); }
}
export async function saveToken() {
  const v = $('gh-token').value.trim();
  if (!v) return;
  try { S.settings = await call('settings.token', { token: v }); toast(t('tokenSaved')); selfCheck(); } catch (e) { toast(e.message, true); }
}
