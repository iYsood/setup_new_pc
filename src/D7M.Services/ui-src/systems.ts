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

