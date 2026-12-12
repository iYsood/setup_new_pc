import { T } from './i18n';
import { $, S, call, esc, render, t, tf } from './app';
import { PAGES, PAGE_LOAD } from './features';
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

export const OS_LIST = [
  { id: 'win11', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 11', url: 'https://www.microsoft.com/software-download/windows11',
    base: 90, use: { gaming: 12, dev: 4, everyday: 6, old: -25 },
    checks(p) {
      const cpu = OSX.cpuWin11(p);
      return [
        chk('cpu', cpu, `${p.cpu}`, t('osNeedCpu11')),
        chk('arch', p.arch === 'x86' ? 'fail' : 'pass', p.arch, t('osNeed64')),
        ramChk(p, 4, 8), diskChk(p, 64),
        chk('fw', p.firmware === 'uefi' ? 'pass' : p.firmware === 'bios' ? 'fail' : 'unk', p.firmware === 'uefi' ? 'UEFI' : p.firmware === 'bios' ? 'Legacy BIOS' : '—', t('osNeedUefi')),
        chk('sb', p.secureBoot === true ? 'pass' : p.firmware === 'bios' ? 'fail' : p.secureBoot === false ? 'warn' : 'unk', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', t('osNeedSb')),
        chk('tpm', p.tpm === '2.0' ? 'pass' : p.tpm ? 'fail' : 'warn', p.tpm ? 'TPM ' + p.tpm : t('osNoTpm'), t('osNeedTpm')),
      ];
    } },
  { id: 'win10', fam: 'windows', icon: 'ti-brand-windows', name: 'Windows 10', url: 'https://www.microsoft.com/software-download/windows10',
    base: 50, use: { gaming: 8, dev: 0, everyday: 0, old: 0 },
    checks(p) {
      return [chk('arch', p.arch === 'arm64' ? 'warn' : 'pass', p.arch, t('osNeed64')), ramChk(p, 2, 4), diskChk(p, 32), chk('eol', 'warn', t('osEolV'), t('osEolN'))];
    } },
  { id: 'ubuntu', fam: 'linux', icon: 'ti-brand-ubuntu', name: 'Ubuntu LTS', url: 'https://ubuntu.com/download/desktop',
    base: 78, use: { gaming: 2, dev: 12, everyday: 4, old: -12 },
    checks(p) { return linuxChecks(p, { ram: [4, 8], disk: 25, nv: 'pass', sb: true, newHw: 'warn' }); } },
  { id: 'mint', fam: 'linux', icon: 'ti-leaf', name: 'Linux Mint', url: 'https://linuxmint.com/download.php',
    base: 77, use: { gaming: 0, dev: 3, everyday: 13, old: 4 },
    checks(p) { return linuxChecks(p, { ram: [2, 4], disk: 20, nv: 'pass', sb: true, newHw: 'warn' }); } },
  { id: 'fedora', fam: 'linux', icon: 'ti-brand-redhat', name: 'Fedora Workstation', url: 'https://fedoraproject.org/workstation/download',
    base: 74, use: { gaming: 2, dev: 9, everyday: 2, old: -12 }, newHwBonus: 12,
    checks(p) { return linuxChecks(p, { ram: [4, 8], disk: 20, nv: 'warn', sb: true, newHw: 'pass' }); } },
  { id: 'pop', fam: 'linux', icon: 'ti-rocket', name: 'Pop!_OS', url: 'https://system76.com/pop/',
    base: 72, use: { gaming: 12, dev: 5, everyday: 2, old: -12 }, nvidiaBonus: 12,
    checks(p) { return linuxChecks(p, { ram: [4, 8], disk: 20, nv: 'pass', sb: false, newHw: 'pass' }); } },
  { id: 'xubuntu', fam: 'linux', icon: 'ti-feather', name: 'Xubuntu', url: 'https://xubuntu.org/download/',
    base: 48, use: { gaming: -10, dev: 0, everyday: 0, old: 40 },
    checks(p) { return linuxChecks(p, { ram: [1, 2], disk: 9, nv: 'pass', sb: true, newHw: 'warn' }); } },
];

export function linuxChecks(p, o) {
  const nv = OSX.nvidia(p), list = [
    chk('arch', p.arch === 'x64' ? 'pass' : p.arch === 'arm64' ? 'warn' : 'fail', p.arch, t('osNeedLx64')),
    ramChk(p, o.ram[0], o.ram[1]), diskChk(p, o.disk),
  ];
  if (!o.sb) list.push(chk('sb', p.secureBoot === true ? 'warn' : 'pass', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', t('osSbOff')));
  else list.push(chk('sb', 'pass', p.secureBoot === true ? t('on') : p.secureBoot === false ? t('off') : '—', nv && p.secureBoot ? t('osSbMok') : t('osSbOk')));
  if (nv) list.push(chk('gpu', o.nv, (p.gpus.find(g => g.vendor === 'nvidia') || {}).name, o.nv === 'pass' ? t('osNvEasy') : t('osNvRpm')));
  else if ((p.gpus || []).length) list.push(chk('gpu', 'pass', p.gpus[0].name, t('osGpuOpen')));
  if (OSX.newHw(p)) list.push(chk('newhw', o.newHw, t('osNewHwV'), o.newHw === 'pass' ? t('osNewHwOk') : t('osNewHwOld')));
  return list;
}

export function osEval(p, use) {
  const old = OSX.old(p), nv = OSX.nvidia(p), nh = OSX.newHw(p);
  return OS_LIST.map(o => {
    const checks = o.checks(p);
    const fail = checks.filter(c => c.s === 'fail').length, warn = checks.filter(c => c.s === 'warn' || c.s === 'unk').length;
    let score = o.base + (o.use[use] || 0) - warn * 6;
    if (nv && o.nvidiaBonus) score += o.nvidiaBonus;
    if (nh && o.newHwBonus) score += o.newHwBonus;
    if (old && use !== 'old') score += o.use.old / 2;
    if (o.id === 'xubuntu' && !old && p.ramGb >= 8) score -= 12;
    if (fail) score = Math.min(score, 15);
    score = Math.max(0, Math.min(100, Math.round(score)));
    return { ...o, checks, score, status: fail ? 'no' : warn ? 'warn' : 'ok' };
  }).sort((a, b) => b.score - a.score);
}

// Plain-language reasons for the top pick.
export function osWhy(r, p, use) {
  const w: string[] = [];
  const nv = OSX.nvidia(p), nh = OSX.newHw(p), old = OSX.old(p);
  if (r.id === 'win11') { w.push(t('whyWin11')); if (use === 'gaming') w.push(t('whyGames')); }
  if (r.id === 'win10') w.push(t('whyWin10'));
  if (r.id === 'ubuntu') { w.push(t('whyUbuntu')); if (use === 'dev') w.push(t('whyDev')); }
  if (r.id === 'mint') w.push(t('whyMint'));
  if (r.id === 'fedora') { w.push(t('whyFedora')); if (nh) w.push(t('whyNewHw')); }
  if (r.id === 'pop') { w.push(t('whyPop')); if (nv) w.push(t('whyNvidia')); }
  if (r.id === 'xubuntu') w.push(t('whyLite'));
  if (r.fam === 'linux' && old) w.push(t('whyOldLx'));
  if (r.fam === 'linux' && use === 'gaming') w.push(t('whyProton'));
  return w;
}

// ---------------------------------------------------------------- page
PAGE_LOAD.systems = async (force) => {
  if (S.os && !force) return;
  S.os = { busy: true, probe: S.os?.probe || null };
  if (S.page === 'systems') render();
  try {
    const p = await call('os.probe');
    S.os = { probe: p, use: S.osUse || (OSX.old(p) ? 'old' : 'everyday') };
    S.osUse = S.os.use;
  } catch (e) { S.os = { error: e.message }; }
  if (S.page === 'systems') render();
};

PAGES.systems = () => {
  const head = `<div class="head"><div><div class="eyebrow">${t('osEy')}</div><h1>${t('osH')}</h1><p class="lead">${t('osL')}</p></div>
    ${S.os?.busy ? '' : `<button class="btn sec" onclick="PAGE_LOAD.systems(true)"><i class="ti ti-refresh"></i>${t('osRescan')}</button>`}</div>`;
  if (!S.os || S.os.busy) return `<div class="fade">${head}<div class="card scan"><div class="radar busy"><i class="ti ti-device-desktop-analytics"></i></div><div>${t('osScanning')}</div></div></div>`;
  if (S.os.error) return `<div class="fade">${head}<div class="card empty" style="color:var(--bad)">${esc(S.os.error)}</div></div>`;
  const p = S.os.probe, use = S.os.use, res = osEval(p, use);
  const best = res[0], bestWin = res.find(r => r.fam === 'windows' && r.status !== 'no'), bestLx = res.find(r => r.fam === 'linux' && r.status !== 'no');
  const d = OSX.sysDisk(p);

  const uses = ['everyday', 'gaming', 'dev', 'old'];
  const toolbar = `<div class="toolbar">${uses.map(u => `<button class="chip ${use === u ? 'on' : ''}" onclick="S.osUse=S.os.use='${u}';render()"><i class="ti ${{ everyday: 'ti-home', gaming: 'ti-device-gamepad-2', dev: 'ti-code', old: 'ti-hourglass' }[u]}" style="margin-inline-end:5px"></i>${t('use_' + u)}</button>`).join('')}</div>`;

  const pick = (r, lbl, big?) => r ? `<div class="card os-pick ${big ? 'big' : ''}">
      <small>${lbl}</small>
      <div class="os-pick-h"><div class="logo"><i class="ti ${r.icon}"></i></div><div style="flex:1;min-width:0"><h3>${esc(r.name)}</h3>${statusPill(r)}</div><div class="os-score">${r.score}<span>/100</span></div></div>
      ${big ? `<ul class="os-why">${osWhy(r, p, use).map(x => `<li><i class="ti ti-check"></i>${x}</li>`).join('')}</ul>` : ''}
      <div class="os-acts"><button class="btn sm ${big ? 'pri' : 'sec'}" onclick="openUrl('${r.url}')"><i class="ti ti-download"></i>${t('osGet')}</button></div></div>`
    : `<div class="card os-pick"><small>${lbl}</small><div class="muted" style="font-size:13px;margin-top:10px">${t('osNoneFits')}</div></div>`;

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

  const icon = s => ({ pass: ['ti-circle-check', 'var(--ok)'], warn: ['ti-alert-triangle', 'var(--warn)'], fail: ['ti-circle-x', 'var(--bad)'], unk: ['ti-help-circle', 'var(--faint)'] }[s]);
  const card = r => `<div class="card os-card ${r.id === best.id ? 'best' : ''}">
    <div class="os-pick-h"><div class="logo"><i class="ti ${r.icon}"></i></div><div style="flex:1;min-width:0"><h3>${esc(r.name)}</h3><p class="muted" style="font-size:12px">${r.fam === 'windows' ? 'Windows' : 'Linux'}${r.id === best.id ? ` · <b style="color:var(--primary)">${t('osBest')}</b>` : ''}</p></div>${statusPill(r)}</div>
    <div class="bar" style="margin:12px 0 4px"><i style="width:${r.score}%;${r.status === 'no' ? 'background:var(--bad)' : ''}"></i></div>
    <div class="os-checks">${r.checks.map(c => { const [ic, col] = icon(c.s); return `<div class="tip" data-tip="${esc(c.note || '')}"><i class="ti ${ic}" style="color:${col}"></i><span>${t('ck_' + c.k)}</span><b title="${esc(c.v)}">${esc(c.v)}</b></div>`; }).join('')}</div>
    ${r.checks.filter(c => c.s !== 'pass' && c.note).map(c => `<div class="os-note">${esc(c.note)}</div>`).join('')}
    <div class="os-acts"><span class="mono muted" style="font-size:12px">${r.score}/100</span><button class="btn sm sec" onclick="openUrl('${r.url}')"><i class="ti ti-external-link"></i>${t('osGet')}</button></div></div>`;

  const notes = [t('prepBackup'), t('prepUsb')];
  if (bestWin && bestLx) notes.push(p.disks.length > 1 ? tf('prepDual2', esc(d?.name || ''), esc((p.disks.find(x => x !== d) || {}).name || '')) : OSX.maxDisk(p) >= 240 ? t('prepDual1') : t('prepDualSmall'));
  if (p.firmware === 'bios') notes.push(t('prepUefi'));
  if (d?.partStyle === 'mbr' && p.firmware === 'uefi') notes.push(t('prepMbr'));
  if (!p.tpm) notes.push(t('prepTpm'));
  if (p.virt === false) notes.push(t('prepVirt'));
  if (p.inVm) notes.push(t('prepVm'));

  return `<div class="fade">${head}${toolbar}
   <div class="os-picks">${pick(best, t('osBestFor') + ' · ' + t('use_' + use), true)}${pick(bestWin, t('osBestWin'))}${pick(bestLx, t('osBestLx'))}</div>
   <div class="sec-title">${t('osThisPc')} <span class="muted" style="font-size:13px;font-weight:500;letter-spacing:0">· ${esc(p.os)}</span></div>
   <div class="hw">${facts.map(h => `<div class="card"><small><i class="ti ${h[0]}" style="font-size:15px;color:var(--primary)"></i>${h[1]}</small><b title="${esc(h[2])}">${esc(h[2])}</b>${h[3] ? `<em class="os-sub" title="${esc(h[3])}">${h[3]}</em>` : ''}</div>`).join('')}</div>
   <div class="sec-title">${t('osAll')}</div>
   <div class="os-grid">${res.map(card).join('')}</div>
   <div class="sec-title">${t('osPrep')}</div>
   <div class="card" style="padding:6px 18px">${notes.map(n => `<div class="note" style="padding:9px 0"><i class="ti ti-point-filled" style="color:var(--primary)"></i><span>${n}</span></div>`).join('')}</div>
  </div>`;
};
export function statusPill(r) { return `<span class="pill ${r.status === 'ok' ? 'ok' : r.status === 'warn' ? 'warn' : 'bad'}">${t(r.status === 'ok' ? 'osOk' : r.status === 'warn' ? 'osWarn' : 'osNo')}</span>`; }

// ---------------------------------------------------------------- strings
// Linux host wording for shared screens.
Object.assign(T.en, {
  addSL: 'Add any app from Flathub. It joins your list and installs like the rest.', searchWL: 'Search Flathub, for example "firefox"', searchingL: 'Searching Flathub…',
  foldersDL: "Apps come from your distribution's package manager (apt, dnf, pacman or zypper) and Flathub. Settings and logs live in ~/.config/d7m-services.",
  rootOk: 'Root through pkexec', rootNo: 'pkexec not found',
});
Object.assign(T.ar, {
  addSL: 'أضف أي برنامج من Flathub. ينضاف لقائمتك ويتثبت مثل الباقي.', searchWL: 'ابحث في Flathub، مثلًا "firefox"', searchingL: 'نبحث في Flathub…',
  foldersDL: 'البرامج تنزل من مدير حزم التوزيعة (apt أو dnf أو pacman أو zypper) ومن Flathub. الإعدادات والسجل في ‎~/.config/d7m-services.',
  rootOk: 'صلاحية root عبر pkexec', rootNo: 'pkexec غير موجود',
});
Object.assign(T.en, {
  systems: 'Systems',
  osEy: 'Install check', osH: 'Which OS fits this PC', osL: 'D7M checks your firmware, Secure Boot, TPM, CPU, memory, disks and graphics, then tells you which Windows and Linux will run well here.',
  osRescan: 'Check again', osScanning: 'Reading firmware, TPM, disks and graphics…', osGet: 'Official download',
  use_everyday: 'Everyday', use_gaming: 'Gaming', use_dev: 'Development', use_old: 'Older PC',
  osBestFor: 'Best for this PC', osBestWin: 'Best Windows', osBestLx: 'Best Linux', osBest: 'Best pick', osNoneFits: 'None of these fits this PC officially.',
  osOk: 'Ready', osWarn: 'Works, with notes', osNo: 'Not supported',
  osThisPc: 'This PC', osAll: 'Every option, checked', osPrep: 'Before you install',
  osCores: 'cores', osThreads: 'threads', osStorage: 'Storage', osFirmware: 'Firmware', osVirt: 'Virtualization', osInVm: 'Running inside a virtual machine',
  osPlenty: 'Plenty for anything', osGood: 'Good for most uses', osLow: 'Tight for modern systems', osNoTpm: 'Not found', on: 'On', off: 'Off',
  ck_cpu: 'Processor', ck_arch: 'Architecture', ck_ram: 'Memory', ck_disk: 'Storage', ck_fw: 'UEFI', ck_sb: 'Secure Boot', ck_tpm: 'TPM 2.0', ck_eol: 'Support', ck_gpu: 'Graphics', ck_newhw: 'New hardware',
  osNeedRam: (min, rec) => `Needs ${min} GB, ${rec} GB or more recommended`, osNeedDisk: g => `Needs at least ${g} GB of disk`,
  osNeedCpu11: 'Windows 11 needs Intel 8th gen or newer, AMD Ryzen 2000 or newer, or Snapdragon',
  osNeed64: 'Needs a 64-bit processor', osNeedLx64: 'Most desktop Linux builds are made for x64 PCs',
  osNeedUefi: 'Windows 11 needs UEFI. If your board supports it, switch from Legacy/CSM to UEFI in the firmware settings',
  osNeedSb: 'Windows 11 needs a Secure Boot capable PC. Turn it on in the firmware settings',
  osNeedTpm: 'Windows 11 needs TPM 2.0. On most boards it is Intel PTT or AMD fTPM in the firmware settings',
  osEolV: 'Ended', osEolN: 'Free security updates ended on 14 October 2025. Only paid Extended Security Updates remain',
  osSbOk: 'Installs with Secure Boot on', osSbMok: 'With Secure Boot on, the NVIDIA driver asks you to enroll a key (MOK) on the next boot',
  osSbOff: 'Pop!_OS does not support Secure Boot: turn it off in the firmware settings before installing',
  osNvEasy: 'NVIDIA driver installs in one click (or comes preinstalled)', osNvRpm: 'NVIDIA driver comes from RPM Fusion after install',
  osGpuOpen: 'Open-source driver works out of the box',
  osNewHwV: 'Very recent', osNewHwOk: 'Ships a recent kernel that knows this hardware', osNewHwOld: 'Its kernel may be older than this hardware: use the latest point release or HWE kernel',
  whyWin11: 'Meets every Windows 11 requirement: TPM 2.0, Secure Boot, UEFI and a supported CPU',
  whyGames: 'Every game and anti-cheat runs on Windows, and your drivers and tools are here',
  whyWin10: 'Runs here, but it no longer gets free security updates',
  whyUbuntu: 'The most supported Linux: long-term support, huge community, Snap and apt',
  whyDev: 'Docker, Node, Python, PHP and most dev tooling target Ubuntu first',
  whyMint: 'Feels familiar coming from Windows, stable, with a driver manager and a friendly app store',
  whyFedora: 'Newest kernel and desktop, released every six months',
  whyNewHw: 'Your CPU or GPU is very recent, and new kernels support it best',
  whyPop: 'Tuned for gaming and creators, with a tiling desktop',
  whyNvidia: 'Has a dedicated ISO with the NVIDIA driver already installed',
  whyLite: 'Light desktop that stays fast on limited memory and older disks',
  whyOldLx: 'Linux keeps this PC fast and secure where newer Windows will not',
  whyProton: 'Steam with Proton runs most Windows games, but some anti-cheat titles will not',
  prepBackup: 'Back up your files first. A clean install erases the disk you choose.',
  prepUsb: 'You need a USB stick of 8 GB or more. Write the ISO with Rufus, balenaEtcher or Ventoy.',
  prepDual2: (a, b) => `Dual boot is easy here: keep Windows on ${a} and install Linux on ${b}.`,
  prepDual1: 'Dual boot works: shrink the Windows partition by about 100 GB in Disk Management, then install Linux in the free space.',
  prepDualSmall: 'The disk is small for two systems. Pick one, or add a second disk for dual boot.',
  prepUefi: 'This PC boots in Legacy BIOS mode. Switch to UEFI (and GPT) in the firmware settings for Windows 11 and Secure Boot.',
  prepMbr: 'The system disk uses MBR. A clean install converts it to GPT, or use mbr2gpt to keep your data.',
  prepTpm: 'No TPM was found. It is often only switched off: look for Intel PTT or AMD fTPM in the firmware settings.',
  prepVirt: 'Hardware virtualization is off. Turn on Intel VT-x or AMD SVM in the firmware settings for WSL, Docker and VMs.',
  prepVm: 'This is a virtual machine. The results describe the VM, not the real PC.',
});
Object.assign(T.ar, {
  systems: 'أنظمة التشغيل',
  osEy: 'فحص التثبيت', osH: 'وش أنسب نظام لجهازك', osL: 'D7M يفحص البيوس و Secure Boot و TPM والمعالج والذاكرة والأقراص وكرت الشاشة، ويقولك أي ويندوز وأي لينكس يشتغل عليه زين.',
  osRescan: 'افحص مرة ثانية', osScanning: 'نقرأ البيوس و TPM والأقراص وكرت الشاشة…', osGet: 'التحميل الرسمي',
  use_everyday: 'استخدام يومي', use_gaming: 'ألعاب', use_dev: 'برمجة', use_old: 'جهاز قديم',
  osBestFor: 'الأفضل لجهازك', osBestWin: 'أفضل ويندوز', osBestLx: 'أفضل لينكس', osBest: 'الاختيار الأفضل', osNoneFits: 'ولا واحد منها مدعوم رسميًا على هذا الجهاز.',
  osOk: 'جاهز', osWarn: 'يشتغل مع ملاحظات', osNo: 'غير مدعوم',
  osThisPc: 'هذا الجهاز', osAll: 'كل الخيارات بعد الفحص', osPrep: 'قبل التثبيت',
  osCores: 'أنوية', osThreads: 'مسارات', osStorage: 'التخزين', osFirmware: 'البيوس', osVirt: 'المحاكاة الافتراضية', osInVm: 'يشتغل داخل جهاز افتراضي',
  osPlenty: 'تكفي لأي شيء', osGood: 'تكفي لأغلب الاستخدامات', osLow: 'قليلة على الأنظمة الحديثة', osNoTpm: 'غير موجود', on: 'مفعّل', off: 'مطفأ',
  ck_cpu: 'المعالج', ck_arch: 'المعمارية', ck_ram: 'الذاكرة', ck_disk: 'التخزين', ck_fw: 'UEFI', ck_sb: 'Secure Boot', ck_tpm: 'TPM 2.0', ck_eol: 'الدعم', ck_gpu: 'كرت الشاشة', ck_newhw: 'قطع جديدة',
  osNeedRam: (min, rec) => `يحتاج ${min} جيجا، والأفضل ${rec} جيجا أو أكثر`, osNeedDisk: g => `يحتاج ${g} جيجا على الأقل`,
  osNeedCpu11: 'ويندوز 11 يحتاج Intel الجيل الثامن أو أحدث، أو AMD Ryzen 2000 أو أحدث، أو Snapdragon',
  osNeed64: 'يحتاج معالج 64-بت', osNeedLx64: 'أغلب نسخ لينكس المكتبية مصنوعة لأجهزة x64',
  osNeedUefi: 'ويندوز 11 يحتاج UEFI. إذا اللوحة تدعمه، حوّل من Legacy/CSM إلى UEFI في إعدادات البيوس',
  osNeedSb: 'ويندوز 11 يحتاج جهاز يدعم Secure Boot. فعّله من إعدادات البيوس',
  osNeedTpm: 'ويندوز 11 يحتاج TPM 2.0. في أغلب اللوحات اسمه Intel PTT أو AMD fTPM في البيوس',
  osEolV: 'انتهى', osEolN: 'التحديثات الأمنية المجانية انتهت في 14 أكتوبر 2025، وما بقى إلا التحديثات الممتدة المدفوعة',
  osSbOk: 'يتثبت و Secure Boot مفعّل', osSbMok: 'مع تفعيل Secure Boot، تعريف NVIDIA يطلب تسجيل مفتاح (MOK) في الإقلاع الجاي',
  osSbOff: 'Pop!_OS ما يدعم Secure Boot: اطفه من البيوس قبل التثبيت',
  osNvEasy: 'تعريف NVIDIA ينزل بضغطة (أو يجي مثبت)', osNvRpm: 'تعريف NVIDIA ينزل من RPM Fusion بعد التثبيت',
  osGpuOpen: 'التعريف المفتوح يشتغل مباشرة',
  osNewHwV: 'حديثة جدًا', osNewHwOk: 'يجي بنواة حديثة تعرف هذي القطع', osNewHwOld: 'نواته ممكن تكون أقدم من قطعك: استخدم آخر إصدار فرعي أو نواة HWE',
  whyWin11: 'يحقق كل متطلبات ويندوز 11: TPM 2.0 و Secure Boot و UEFI ومعالج مدعوم',
  whyGames: 'كل الألعاب وأنظمة مكافحة الغش تشتغل على ويندوز، وتعريفاتك وأدواتك موجودة',
  whyWin10: 'يشتغل هنا، بس ما عاد ينزل له تحديثات أمنية مجانية',
  whyUbuntu: 'أكثر لينكس مدعوم: دعم طويل ومجتمع ضخم و apt و Snap',
  whyDev: 'Docker و Node و Python و PHP وأغلب أدوات البرمجة تستهدف أوبونتو أول',
  whyMint: 'قريب من ويندوز، مستقر، فيه مدير تعريفات ومتجر برامج سهل',
  whyFedora: 'أحدث نواة وأحدث واجهة، ينزل كل ستة أشهر',
  whyNewHw: 'معالجك أو كرتك حديث جدًا، والنواة الحديثة تدعمه أفضل',
  whyPop: 'مضبوط للألعاب وصناع المحتوى، مع واجهة نوافذ مرتبة',
  whyNvidia: 'له نسخة خاصة فيها تعريف NVIDIA جاهز',
  whyLite: 'واجهة خفيفة تبقى سريعة مع ذاكرة قليلة وأقراص قديمة',
  whyOldLx: 'لينكس يخلي الجهاز سريع وآمن، والويندوز الجديد ما يدعمه',
  whyProton: 'Steam مع Proton يشغل أغلب ألعاب ويندوز، بس بعض ألعاب مكافحة الغش ما تشتغل',
  prepBackup: 'خذ نسخة احتياطية من ملفاتك. التثبيت النظيف يمسح القرص اللي تختاره.',
  prepUsb: 'تحتاج فلاش 8 جيجا أو أكثر. اكتب ملف ISO عليه بـ Rufus أو balenaEtcher أو Ventoy.',
  prepDual2: (a, b) => `الإقلاع المزدوج سهل هنا: خل ويندوز على ${a} وثبت لينكس على ${b}.`,
  prepDual1: 'الإقلاع المزدوج ممكن: صغّر قسم ويندوز تقريبًا 100 جيجا من إدارة الأقراص، وثبت لينكس في المساحة الفاضية.',
  prepDualSmall: 'القرص صغير على نظامين. اختر واحد، أو ركّب قرص ثاني للإقلاع المزدوج.',
  prepUefi: 'الجهاز يقلع بوضع Legacy BIOS. حوّل إلى UEFI (و GPT) من البيوس عشان ويندوز 11 و Secure Boot.',
  prepMbr: 'قرص النظام MBR. التثبيت النظيف يحوله GPT، أو استخدم mbr2gpt عشان تحافظ على بياناتك.',
  prepTpm: 'ما لقينا TPM. غالبًا بس مطفأ: دوّر على Intel PTT أو AMD fTPM في البيوس.',
  prepVirt: 'المحاكاة الافتراضية مطفأة. فعّل Intel VT-x أو AMD SVM من البيوس عشان WSL و Docker والأجهزة الافتراضية.',
  prepVm: 'هذا جهاز افتراضي. النتائج توصف الجهاز الافتراضي، مو الجهاز الحقيقي.',
});
