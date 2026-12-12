import { $, LNX, S, call, esc, fmtB, openModal, render, renderModal, t, tf, toast } from './app';
import { EVENTS, MODALS, PAGES, PAGE_LOAD } from './features';
/* D7M Services · OS install check: which Windows and Linux this PC can run, and which fits it best.
   The host sends raw facts (os.probe); every judgement below is made here so both hosts agree. */

// ---------------------------------------------------------------- hardware judgements
export const OSX = {
  // Windows 11's CPU list, approximated from the model name: Intel 8th gen+, AMD Ryzen 2000+ (Zen+), Snapdragon.
  cpuWin11(p) {
    const c = p.cpu || '';
    if (p.arch === 'x86') return 'fail';
    if (p.arch === 'arm64') return /snapdragon|qualcomm|microsoft sq/i.test(c) ? 'pass' : 'warn';
    if (/core\(tm\)? ultra|core ultra|\bN[1-3]\d{2}\b|\bi[3579]-?N\d{3}/i.test(c)) return 'pass';
    let m = c.match(/\bi[3579]-(\d{4,5})/i);
    if (m) { const n = m[1], gen = n.length === 5 ? +n.slice(0, 2) : +n[0]; return gen >= 8 ? 'pass' : gen === 7 ? 'warn' : 'fail'; }
    if (/core\(tm\)? i[3579] cpu|core\(tm\)?2|pentium\(r\) dual|celeron\(r\) cpu|\bAtom\b/i.test(c)) return 'fail';
    if (/ryzen ai|ryzen z\d/i.test(c)) return 'pass';
    m = c.match(/ryzen (?:threadripper )?(?:pro )?\d? ?(\d)(\d{2,3})([a-z]*)/i);
    if (m) { const s = +m[1]; return s >= 3 ? 'pass' : s === 2 ? (/[guh]/i.test(m[3]) ? 'warn' : 'pass') : 'fail'; }
    if (/\b(FX|A\d+|Athlon II|Phenom|Opteron|E\d-\d{4})\b/i.test(c)) return 'fail';
    return 'warn';
  },
  // Hardware newer than what long-term-support kernels know well.
  newHw(p) {
    const g = (p.gpus || []).map(x => x.name).join(' ');
    return /core\(tm\)? ultra [579] 2\d\d|core ultra [579] 2\d\d|ryzen (ai|\d 9\d{3})|ryzen \d 9\d{3}/i.test(p.cpu || '') || /rtx 50\d\d|rx 9\d{3}|arc\(tm\)? b\d{3}|arc b\d{3}/i.test(g);
  },
  nvidia: p => (p.gpus || []).some(g => g.vendor === 'nvidia'),
  sysDisk: p => (p.disks || []).find(d => d.system) || (p.disks || [])[0] || null,
  maxDisk: p => Math.max(0, ...(p.disks || []).map(d => d.sizeGb)),
  old(p) { const d = OSX.sysDisk(p); return p.ramGb < 4 || p.threads <= 2 || (d && d.ssd === false && p.ramGb < 8); },
};

// One check line: s is pass | warn | fail | unk.
export const chk = (k, s, v, note) => ({ k, s, v, note });
export function ramChk(p, min, rec) { return chk('ram', p.ramGb >= rec ? 'pass' : p.ramGb >= min ? 'warn' : 'fail', `${p.ramGb} GB`, tf('osNeedRam', min, rec)); }
export function diskChk(p, min) {
  const sz = OSX.maxDisk(p), d = OSX.sysDisk(p);
  return chk('disk', sz >= min * 2 ? 'pass' : sz >= min ? 'warn' : sz ? 'fail' : 'unk', sz ? `${fmtGb(sz)}${d && d.ssd === false ? ' · HDD' : ''}` : '—', tf('osNeedDisk', min));
}
export const fmtGb = g => g >= 1000 ? (g / 1000).toFixed(g % 1000 ? 1 : 0) + ' TB' : Math.round(g) + ' GB';

// CPU features read with CPUID by the host (null on ARM or when unknown).
// nt6: Windows 10 needs PAE, NX and SSE2; its 64-bit edition also needs CX16 and LAHF/SAHF.
// w11: Windows 11 24H2 and later also need SSE4.2 and POPCNT.
export function featChk(p, kind: 'nt6' | 'w11') {
  const f: string[] | null = p.cpuFlags;
  if (!f || p.arch === 'arm64') return null;
  const miss = (l: string[]) => l.filter(x => !f.includes(x)), show = (l: string[]) => l.map(x => x.toUpperCase()).join(' · ');
  const base = miss(['pae', 'nx', 'sse2']);
  if (base.length) return chk('feat', 'fail', show(base), t('osFeatN'));
  if (kind === 'w11') { const m = miss(['cx16', 'lahf', 'sse4.2', 'popcnt']); return chk('feat', m.length ? 'fail' : 'pass', m.length ? show(m) : 'SSE4.2 · POPCNT', t('osFeat11N')); }
  const x = miss(['cx16', 'lahf']);
  return x.length ? chk('feat', 'warn', show(x), t('osFeat32N')) : chk('feat', 'pass', 'PAE · NX · SSE2', t('osFeatN'));
}
// Hardware from about 2017 on (what Windows 11 lists) has no Windows 7 drivers.
const modernHw = p => OSX.cpuWin11(p) === 'pass' || OSX.newHw(p);
export const monthYear = (iso: string) => new Intl.DateTimeFormat(`${S.lang || 'en'}-u-nu-latn`, { year: 'numeric', month: 'short' }).format(new Date(iso + 'T12:00:00'));
export const ended = (o, now = new Date()) => !!o.sup && new Date(o.sup + 'T23:59:59') < now;
// Support line under each name.
export function supportText(o) {
  if (o.fam === 'linux') return t(o.cycle);
  if (!o.sup) return t('osSupNow');
  return ended(o) ? tf('osSupEnded', monthYear(o.sup)) : tf(o.esu ? 'osSupEsu' : 'osSupTo', monthYear(o.sup));
}
function eolChk(o) {
  const gone = ended(o);
  if (!gone && !o.esu) return null;   // the support line under the name already says it
  return chk('eol', gone || o.esu ? 'warn' : 'pass', gone ? t('osEolV') : monthYear(o.sup), t(o.supNote));
}
const licChk = () => chk('lic', 'warn', t('osLicV'), t('osLicN'));
const keep = (l) => l.filter(Boolean);

// Windows newest first, then Linux. sup = last day of security updates; url null = Microsoft no longer offers it.
export const OS_LIST = [
  { id: 'win11', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 11', ed: 'Home · Pro', url: 'https://www.microsoft.com/software-download/windows11',
    base: 90, use: { gaming: 12, dev: 4, everyday: 6 }, old: -25,
    checks(p) {
      const cpu = OSX.cpuWin11(p);
      return keep([
        chk('cpu', cpu, `${p.cpu}`, t('osNeedCpu11')),
        chk('arch', p.arch === 'x86' ? 'fail' : 'pass', p.arch, t('osNeed64')),
        featChk(p, 'w11'),
        ramChk(p, 4, 8), diskChk(p, 64),
        chk('fw', p.firmware === 'uefi' ? 'pass' : p.firmware === 'bios' ? 'fail' : 'unk', p.firmware === 'uefi' ? 'UEFI' : p.firmware === 'bios' ? 'Legacy BIOS' : '—', t('osNeedUefi')),
        chk('sb', p.secureBoot === true ? 'pass' : p.firmware === 'bios' ? 'fail' : p.secureBoot === false ? 'warn' : 'unk', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', t('osNeedSb')),
        chk('tpm', p.tpm === '2.0' ? 'pass' : p.tpm ? 'fail' : 'warn', p.tpm ? 'TPM ' + p.tpm : t('osNoTpm'), t('osNeedTpm')),
      ]);
    } },
  { id: 'win11ltsc', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 11 LTSC 2024', ed: 'IoT Enterprise', url: 'https://www.microsoft.com/evalcenter/evaluate-windows-11-iot-enterprise-ltsc',
    sup: '2034-10-10', supNote: 'osLtsc24N', base: 76, use: { gaming: 2, dev: 6, everyday: 0 }, old: 6,
    checks(p) {
      return keep([
        chk('arch', p.arch === 'x86' ? 'fail' : 'pass', p.arch, t('osNeed64')),
        featChk(p, 'w11'),
        ramChk(p, 2, 4), diskChk(p, 32),
        chk('tpm', 'pass', p.tpm ? 'TPM ' + p.tpm : t('osNoTpm'), t('osTpmOpt')),
        eolChk(this), licChk(),
      ]);
    } },
  { id: 'win10ltsc', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 10 LTSC 2021', ed: 'IoT Enterprise', url: 'https://www.microsoft.com/evalcenter/evaluate-windows-10-enterprise',
    sup: '2032-01-13', supNote: 'osLtsc21N', base: 66, use: { gaming: 0, dev: 2, everyday: 0 }, old: 12,
    checks(p) {
      return keep([
        chk('arch', p.arch === 'arm64' ? 'warn' : 'pass', p.arch, t('osNeed64')),
        featChk(p, 'nt6'),
        ramChk(p, 2, 4), diskChk(p, 32),
        eolChk(this), licChk(),
      ]);
    } },
  { id: 'win10', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 10', ed: 'Home · Pro · 22H2', url: 'https://www.microsoft.com/software-download/windows10',
    sup: '2027-10-12', esu: true, supNote: 'osEolN', base: 55, use: { gaming: 8, dev: 0, everyday: 0 }, old: 0,
    checks(p) {
      return keep([chk('arch', p.arch === 'arm64' ? 'warn' : 'pass', p.arch, t('osNeed64')), featChk(p, 'nt6'), ramChk(p, 2, 4), diskChk(p, 32), eolChk(this)]);
    } },
  { id: 'win7', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 7', ed: 'Home Premium · Pro · SP1', url: null,
    sup: '2020-01-14', supNote: 'osEol7N', base: 26, use: { gaming: -8, dev: -12, everyday: 0 }, old: 8,
    checks(p) {
      return keep([
        chk('arch', p.arch === 'arm64' ? 'fail' : 'pass', p.arch, t('osNeedX86')),
        ramChk(p, 1, 2), diskChk(p, 20),
        modernHw(p) ? chk('drv', 'fail', t('osDrvNoV'), t('osDrv7N')) : null,
        p.secureBoot === true ? chk('sb', 'warn', t('on'), t('osSb7N')) : null,
        eolChk(this),
      ]);
    } },
  { id: 'ubuntu', fam: 'linux', icon: 'ti-brand-ubuntu', name: 'Ubuntu', ed: 'Desktop LTS', url: 'https://ubuntu.com/download/desktop',
    cycle: 'osCycUbuntu', base: 80, use: { gaming: 4, dev: 12, everyday: 8 }, old: -12,
    checks(p) { return linuxChecks(p, { ram: [4, 8], disk: 25, nv: 'pass', nvNote: 'osNvEasy', newHw: 'pass' }); } },
  { id: 'debian', fam: 'linux', icon: 'ti-brand-debian', name: 'Debian', ed: 'Stable', url: 'https://www.debian.org/download',
    cycle: 'osCycDebian', base: 72, use: { gaming: -2, dev: 8, everyday: 2 }, old: 14,
    checks(p) { return linuxChecks(p, { ram: [2, 4], disk: 20, nv: 'warn', nvNote: 'osNvDeb', newHw: 'warn' }); } },
  { id: 'fedora', fam: 'linux', icon: 'ti-brand-redhat', name: 'Fedora', ed: 'Workstation', url: 'https://fedoraproject.org/workstation/download',
    cycle: 'osCycFedora', base: 74, use: { gaming: 2, dev: 9, everyday: 2 }, old: -12, newHwBonus: 12,
    checks(p) { return linuxChecks(p, { ram: [4, 8], disk: 20, nv: 'warn', nvNote: 'osNvRpm', newHw: 'pass' }); } },
];

export function linuxChecks(p, o) {
  const nv = OSX.nvidia(p), list = [
    chk('arch', p.arch === 'x64' ? 'pass' : p.arch === 'arm64' ? 'warn' : 'fail', p.arch, t('osNeedLx64')),
    ramChk(p, o.ram[0], o.ram[1]), diskChk(p, o.disk),
    chk('sb', 'pass', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', nv && p.secureBoot ? t('osSbMok') : t('osSbOk')),
  ];
  if (nv) list.push(chk('gpu', o.nv, (p.gpus.find(g => g.vendor === 'nvidia') || {}).name, t(o.nvNote)));
  else if ((p.gpus || []).length) list.push(chk('gpu', 'pass', p.gpus[0].name, t('osGpuOpen')));
  if (OSX.newHw(p)) list.push(chk('newhw', o.newHw, t('osNewHwV'), o.newHw === 'pass' ? t('osNewHwOk') : t('osNewHwOld')));
  return list;
}

export function osEval(p, use) {
  const old = OSX.old(p), nh = OSX.newHw(p);
  return OS_LIST.map(o => {
    const checks = o.checks(p);
    const fail = checks.filter(c => c.s === 'fail').length, warn = checks.filter(c => c.s === 'warn' || c.s === 'unk').length;
    let score = o.base + (o.use[use] || 0) - warn * 6;
    if (nh && o.newHwBonus) score += o.newHwBonus;
    if (old) score += o.old;
    if (fail) score = Math.min(score, 15);
    score = Math.max(0, Math.min(100, Math.round(score)));
    return { ...o, checks, score, status: fail ? 'no' : warn ? 'warn' : 'ok' };
  });
}
// Highest score that installs; null when none does.
export const bestOf = (res, fam?) => [...res].filter(r => (!fam || r.fam === fam) && r.status !== 'no').sort((a, b) => b.score - a.score)[0] || null;

// Plain-language reasons for the top pick.
export function osWhy(r, p, use) {
  const w: string[] = [];
  const nv = OSX.nvidia(p), nh = OSX.newHw(p), old = OSX.old(p);
  const add = (k: string) => w.push(t(k));
  ({
    win11: () => { add('whyWin11'); if (use === 'gaming') add('whyGames'); },
    win11ltsc: () => add('whyWin11Ltsc'),
    win10ltsc: () => add('whyWin10Ltsc'),
    win10: () => { add('whyWin10'); if (use === 'gaming') add('whyGames'); },
    win7: () => add('whyWin7'),
    ubuntu: () => { add('whyUbuntu'); if (use === 'dev') add('whyDev'); if (nv) add('whyNvUbuntu'); },
    debian: () => { add('whyDebian'); if (old) add('whyDebianOld'); },
    fedora: () => { add('whyFedora'); if (nh) add('whyNewHw'); },
  })[r.id]?.();
  if (r.id === 'win7') add('whyOffline');
  if (r.fam === 'linux' && old) add('whyOldLx');
  if (r.fam === 'linux' && use === 'gaming') add('whyProton');
  return w;
}

// ---------------------------------------------------------------- page
PAGE_LOAD.systems = async (force) => {
  if (S.os && !force) return;
  S.os = { busy: true, probe: S.os?.probe || null };
  if (S.page === 'systems') render();
  try {
    const p = await call('os.probe');
    S.os = { probe: p, use: S.osUse && S.osUse !== 'old' ? S.osUse : 'everyday', fam: S.osFam || (p.platform === 'linux' ? 'linux' : 'windows') };
    S.osUse = S.os.use;
  } catch (e) { S.os = { error: e.message }; }
  if (S.page === 'systems') render();
};

const STATUS_IC = { pass: ['ti-circle-check', 'var(--ok)'], warn: ['ti-alert-triangle', 'var(--warn)'], fail: ['ti-circle-x', 'var(--bad)'], unk: ['ti-help-circle', 'var(--faint)'] };
const getBtn = (r, cls) => r.id === 'win7'
  ? `<button class="btn sm ${cls}" onclick="openW7()"><i class="ti ti-package"></i>${t('w7Get')}</button>`
  : `<button class="btn sm ${cls}" onclick="openUrl('${r.url}')"><i class="ti ti-download"></i>${t(r.id.endsWith('ltsc') ? 'osGetEval' : 'osGet')}</button>`;
const ring = (r) => `<div class="os-ring ${r.status}" style="--v:${r.score}"><b>${r.score}</b></div>`;
const support = (r) => `<span class="os-sup ${r.fam === 'windows' && (ended(r) || r.esu) ? 'old' : ''}"><i class="ti ${r.fam === 'linux' ? 'ti-refresh' : ended(r) ? 'ti-shield-off' : 'ti-shield-check'}"></i>${esc(supportText(r))}</span>`;

PAGES.systems = () => {
  const head = `<div class="head"><div><div class="eyebrow">${t('osEy')}</div><h1>${t('osH')}</h1><p class="lead">${t('osL')}</p></div>
    ${S.os?.busy ? '' : `<button class="btn sec" onclick="PAGE_LOAD.systems(true)"><i class="ti ti-refresh"></i>${t('osRescan')}</button>`}</div>`;
  if (!S.os || S.os.busy) return `<div class="fade">${head}<div class="card scan"><div class="radar busy"><i class="ti ti-device-desktop-analytics"></i></div><div>${t('osScanning')}</div></div></div>`;
  if (S.os.error) return `<div class="fade">${head}<div class="card empty" style="color:var(--bad)">${esc(S.os.error)}</div></div>`;
  const p = S.os.probe, use = S.os.use, fam = S.os.fam, all = osEval(p, use), res = all.filter(r => r.fam === fam);
  const best = bestOf(res), d = OSX.sysDisk(p);

  const tabs = `<div class="os-tabs" role="tablist">${['windows', 'linux'].map(f => {
    const list = all.filter(r => r.fam === f), fits = list.filter(r => r.status !== 'no').length;
    return `<button role="tab" aria-selected="${fam === f}" class="${fam === f ? 'on' : ''}" onclick="S.osFam=S.os.fam='${f}';render()"><i class="ti ${f === 'windows' ? 'ti-brand-windows' : 'ti-brand-tux'}"></i><span>${f === 'windows' ? 'Windows' : 'Linux'}</span><em>${tf('osFits', fits, list.length)}</em></button>`;
  }).join('')}</div>`;
  const uses = ['everyday', 'gaming', 'dev'];
  const toolbar = `<div class="os-bar">${tabs}<div class="seg">${uses.map(u => `<button class="${use === u ? 'on' : ''}" onclick="S.osUse=S.os.use='${u}';render()"><i class="ti ${{ everyday: 'ti-home', gaming: 'ti-device-gamepad-2', dev: 'ti-code' }[u]}"></i>${t('use_' + u)}</button>`).join('')}</div></div>`;

  const hero = best ? `<div class="card os-hero">
      <div class="os-hero-main">
        <small>${t(fam === 'windows' ? 'osBestWin' : 'osBestLx')} · ${t('use_' + use)}</small>
        <div class="os-pick-h"><div class="logo"><i class="ti ${best.icon}"></i></div><div style="flex:1;min-width:0"><h3><bdi>${esc(best.name)}</bdi> <span class="os-ed">${esc(best.ed)}</span></h3>${support(best)}</div></div>
        <ul class="os-why">${osWhy(best, p, use).map(x => `<li><i class="ti ti-check"></i>${x}</li>`).join('')}</ul>
        <div class="os-acts">${getBtn(best, 'pri')}</div>
      </div>
      <div class="os-hero-side">${ring(best)}${statusPill(best)}</div></div>`
    : `<div class="card os-hero none"><i class="ti ti-mood-sad"></i><div>${t('osNoneFits')}</div></div>`;

  const card = r => `<div class="card os-card ${best && r.id === best.id ? 'best' : ''} ${r.status}">
    <div class="os-pick-h"><div class="logo"><i class="ti ${r.icon}"></i></div><div style="flex:1;min-width:0"><h3><bdi>${esc(r.name)}</bdi></h3><p class="os-ed">${esc(r.ed)}</p></div>${ring(r)}</div>
    <div class="os-meta">${statusPill(r)}${best && r.id === best.id ? `<span class="pill pri"><i class="ti ti-star-filled"></i>${t('osBest')}</span>` : ''}${support(r)}</div>
    <div class="os-checks">${r.checks.map(c => { const [ic, col] = STATUS_IC[c.s]; return `<div class="tip" data-tip="${esc(c.note || '')}"><i class="ti ${ic}" style="color:${col}"></i><span>${t('ck_' + c.k)}</span><b title="${esc(c.v)}">${esc(c.v)}</b></div>`; }).join('')}</div>
    ${r.checks.filter(c => c.s !== 'pass' && c.note).map(c => `<div class="os-note ${c.s}"><i class="ti ${STATUS_IC[c.s][0]}"></i><span>${esc(c.note)}</span></div>`).join('')}
    <div class="os-acts">${getBtn(r, 'sec')}</div></div>`;

  const facts = [
    ['ti-cpu', t('cpu'), `${p.cpu}`, `${p.cores} ${t('osCores')} · ${p.threads} ${t('osThreads')}${p.ghz ? ' · ' + p.ghz + ' GHz' : ''}`],
    ['ti-cpu-2', t('ram'), `${p.ramGb} GB`, p.ramGb >= 16 ? t('osPlenty') : p.ramGb >= 8 ? t('osGood') : t('osLow')],
    ['ti-device-sd-card', t('osStorage'), d ? `${fmtGb(d.sizeGb)} ${d.nvme ? 'NVMe' : d.ssd ? 'SSD' : d.ssd === false ? 'HDD' : ''}` : '—', d ? `${esc(d.name)}${p.disks.length > 1 ? ' · +' + (p.disks.length - 1) : ''}` : ''],
    ['ti-device-desktop', t('gpu'), [...(p.gpus || [])].sort((x, y) => +(x.vendor === 'intel') - +(y.vendor === 'intel')).map(g => g.name).join(' · ') || '—', ''],
    ['ti-chip', t('osFirmware'), p.firmware === 'uefi' ? 'UEFI' : p.firmware === 'bios' ? 'Legacy BIOS' : '—', d?.partStyle ? d.partStyle.toUpperCase() : ''],
    ['ti-shield-lock', 'Secure Boot', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', ''],
    ['ti-lock-square', 'TPM', p.tpm ? p.tpm : t('osNoTpm'), ''],
    ['ti-box-multiple', t('osVirt'), p.virt === true ? t('on') : p.virt === false ? t('off') : '—', p.inVm ? t('osInVm') : ''],
  ];

  const bestWin = bestOf(all, 'windows'), bestLx = bestOf(all, 'linux');
  const notes = [t('prepBackup'), t('prepUsb')];
  if (bestWin && bestLx) notes.push(p.disks.length > 1 ? tf('prepDual2', esc(d?.name || ''), esc((p.disks.find(x => x !== d) || {}).name || '')) : OSX.maxDisk(p) >= 240 ? t('prepDual1') : t('prepDualSmall'));
  if (p.firmware === 'bios') notes.push(t('prepUefi'));
  if (d?.partStyle === 'mbr' && p.firmware === 'uefi') notes.push(t('prepMbr'));
  if (fam === 'windows' && !p.tpm) notes.push(t('prepTpm'));
  if (fam === 'windows' && best && !best.url) notes.push(t('prepOldWin'));
  if (p.virt === false) notes.push(t('prepVirt'));
  if (p.inVm) notes.push(t('prepVm'));

  return `<div class="fade">${head}${toolbar}
   ${hero}
   <div class="sec-title">${t(fam === 'windows' ? 'osAllWin' : 'osAllLx')}</div>
   <div class="os-grid">${res.map(card).join('')}</div>
   <div class="sec-title">${t('osThisPc')} <span class="muted" style="font-size:13px;font-weight:500;letter-spacing:0">· ${esc(p.os)}</span></div>
   <div class="hw">${facts.map(h => `<div class="card"><small><i class="ti ${h[0]}" style="font-size:15px;color:var(--primary)"></i>${h[1]}</small><b title="${esc(h[2])}">${esc(h[2])}</b>${h[3] ? `<em class="os-sub" title="${esc(h[3])}">${h[3]}</em>` : ''}</div>`).join('')}</div>
   <div class="sec-title">${t('osPrep')}</div>
   <div class="card" style="padding:6px 18px">${notes.map(n => `<div class="note" style="padding:9px 0"><i class="ti ti-point-filled" style="color:var(--primary)"></i><span>${n}</span></div>`).join('')}</div>
  </div>`;
};
export function statusPill(r) { return `<span class="pill ${r.status === 'ok' ? 'ok' : r.status === 'warn' ? 'warn' : 'bad'}">${t(r.status === 'ok' ? 'osOk' : r.status === 'warn' ? 'osWarn' : 'osNo')}</span>`; }

// ---------------------------------------------------------------- Windows 7 update pack
// D7M can't run on Windows 7, so it saves the final Windows 7 updates and an install script to a folder (or USB drive)
// that's carried over to the Windows 7 PC.
export function openW7() {
  const p = S.os?.probe || {};
  if (!S.w7?.busy) S.w7 = { arch: p.arch === 'x86' || p.ramGb < 3 ? 'x86' : 'x64', sp1: true, dir: '', info: null, busy: false, prog: null, out: '', err: '' };
  openModal('w7');
  if (!S.w7.info) w7Info();
}
async function w7Info() {
  const w = S.w7, arch = w.arch;
  try { const info = await call('w7.info', { arch }); if (S.w7 === w && w.arch === arch) w.info = info; } catch (e) { w.err = e.message; }
  if (S.modal === 'w7') renderModal();
}
export function w7Arch(a) { const w = S.w7; if (w.busy || w.arch === a) return; w.arch = a; w.info = null; w.out = ''; renderModal(); w7Info(); }
export async function w7Pick() {
  try { const d = await call('w7.pick'); if (d) { S.w7.dir = d; S.w7.out = ''; renderModal(); } } catch (e) { toast(e.message, true); }
}
export async function w7Build() {
  const w = S.w7;
  Object.assign(w, { busy: true, stop: false, err: '', out: '', prog: null }); renderModal();
  try { w.out = await call('w7.build', { arch: w.arch, sp1: w.sp1, dir: w.dir || null }); toast(t('w7Saved')); }
  catch (e) { if (!w.stop) w.err = e.message; }
  w.busy = false;
  if (S.modal === 'w7') renderModal();
}
export function w7Cancel() { S.w7.stop = true; call('w7.cancel').catch(() => { }); }
const w7Prog = d => {
  const pct = d?.total ? Math.floor(d.done * 100 / d.total) : 0;
  return `<div class="prog w7-prog" id="w7-prog"><div class="row"><span class="ph"><span class="spin"></span>${d?.kb ? tf('w7Step', `<span class="mono">${d.kb}</span>`, d.i + 1, d.n) : t('w7Prep')}</span><b>${pct}%</b></div>
    <div class="bar"><i style="width:${pct}%"></i></div><div class="row"><span style="direction:ltr">${d?.total ? `${fmtB(d.done)} / ${fmtB(d.total)}` : ''}</span></div></div>`;
};
EVENTS.w7Progress = d => { if (!S.w7) return; S.w7.prog = d; const el = $('w7-prog'); if (el) el.outerHTML = w7Prog(d); };
MODALS.w7 = () => {
  const w = S.w7, items = (w.info?.items || []).filter(x => w.sp1 || !x.sp1), size = w.info ? (w.sp1 ? w.info.size : w.info.sizeNoSp1) : 0, off = w.busy ? 'disabled' : '';
  const acts = w.busy ? `<button class="btn sec" onclick="w7Cancel()">${t('cancel')}</button>`
    : w.out ? `<button class="btn sec" onclick="call('w7.open')"><i class="ti ti-folder-open"></i>${t('w7Open')}</button><button class="btn pri" onclick="closeModal()">${t('done')}</button>`
    : `<button class="btn sec" onclick="closeModal()">${t('cancel')}</button><button class="btn pri" ${w.info ? '' : 'disabled'} onclick="w7Build()"><i class="ti ti-download"></i>${t('w7Go')}</button>`;
  return `<div class="modal" style="width:620px"><div class="m-h"><div class="logo"><i class="ti ti-package"></i></div><div style="flex:1"><h2>${t('w7T')}</h2><p>${t('w7S')}</p></div><button class="icon-btn" onclick="closeModal()"><i class="ti ti-x"></i></button></div>
   <div class="m-b">
    <div class="w7-row"><span>${t('w7Arch')}</span><div class="seg">${['x64', 'x86'].map(a => `<button class="${w.arch === a ? 'on' : ''}" ${off} onclick="w7Arch('${a}')"><bdi>${a === 'x64' ? '64-bit' : '32-bit'}</bdi></button>`).join('')}</div></div>
    <label class="hf-opt"><input type="checkbox" ${w.sp1 ? 'checked' : ''} ${off} onchange="S.w7.sp1=this.checked;S.w7.out='';renderModal()"><span>${t('w7Sp1')}</span></label>
    <div class="w7-list">${w.info ? items.map(x => `<div><b class="mono">${x.kb}</b><span>${t('w7_' + x.kb)}</span><em>${fmtB(x.size)}</em></div>`).join('') : '<div class="w7-wait"><span class="spin"></span></div>'}</div>
    ${LNX() ? `<div class="note"><i class="ti ti-folder" style="color:var(--primary)"></i><span>${t('w7SaveLx')}</span></div>`
      : `<div class="field"><label>${t('w7Dir')}</label><div class="in"><i class="ti ti-folder" style="color:var(--faint)"></i><input readonly value="${esc(w.dir || t('w7DirDef'))}"><button class="btn sm sec" ${off} onclick="w7Pick()">${t('browse')}</button></div></div>`}
    ${w.busy ? w7Prog(w.prog) : ''}
    ${w.out ? `<div class="os-note w7-done"><i class="ti ti-circle-check"></i><span>${tf('w7Done', `<bdi class="mono">${esc(w.out)}</bdi>`, '<b>Install-Updates.cmd</b>')}</span></div>` : ''}
    ${w.err ? `<div class="err">${esc(w.err)}</div>` : ''}
   </div>
   <div class="m-f"><span class="sum">${size ? tf('w7Size', fmtB(size)) : ''}</span>${acts}</div></div>`;
};

