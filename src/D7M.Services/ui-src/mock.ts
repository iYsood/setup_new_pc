// @ts-nocheck: test fixture that mirrors the host loosely; the host types live in types.ts.
// Stand-in backend, bundled apart as mock.js: the page loads it only outside the app (design previews, UI tests).
declare const onEvent: (evt: string, data: any) => void;
(window as any).Mock = (() => {
  const emit = (evt, data) => setTimeout(() => onEvent(evt, data), 0);
  let w7Stop = false;
  const apps = [
    ['rt', 'All-in-One Runtimes', 'ti-packages', 'ZIP', 755, false], ['py', 'Python + pip', 'ti-brand-python', 'EXE', 36, true, '3.14.7', '3.15.2'],
    ['node', 'Node.js + npm', 'ti-brand-nodejs', 'MSI', 35, true, '26.9.0', '26.13.1 LTS'], ['git', 'Git', 'ti-brand-git', 'EXE', 64, true, '2.56.1', '2.56.1'],
    ['maria', 'MariaDB + HeidiSQL', 'ti-database', 'MSI', 91, false], ['apache', 'Apache Lounge', 'ti-feather', 'ZIP', 14, true, '2.4.71', '2.4.71'],
    ['php', 'PHP', 'ti-brand-php', 'ZIP', 32, false],
    ['atom', 'Atom', 'ti-atom', 'EXE', 190, false, null, '1.60.0', true],
    ['vs', 'Visual Studio Community', 'ti-brand-visual-studio', 'Bootstrapper', 7800, false], ['steam', 'Steam', 'ti-brand-steam', 'EXE', 2, true],
    ['office', 'Microsoft 365 Apps', 'ti-brand-office', 'ODT', 3400, false],
    ['composer', 'Composer', 'ti-package', 'PHAR', 3, false], ['pma', 'phpMyAdmin', 'ti-table', 'ZIP', 15, false],
  ].map(a => ({ id: a[0], name: a[1], icon: a[2], kind: a[3], sizeMb: a[4], installed: a[5], version: a[6] || null, latest: a[7] || null, legacy: !!a[8], canOpen: a[5], src: '', updatable: ['py', 'node'].includes(a[0]) }));
  let sites = [{ name: 'myapp.test', root: 'C:\sites\myapp', docRoot: 'C:\sites\myapp\public', https: true, rootExists: true, url: 'https://myapp.test/' }, { name: 'shop.test', root: 'C:\sites\shop', docRoot: 'C:\sites\shop', https: false, rootExists: true, url: 'http://shop.test/' }];
  let tw = 'extensions:explorer hidden:explorer classicMenu:explorer openThisPc:explorer noRecent:explorer fullPath:explorer compact:explorer noGrouping:explorer taskbarLeft:taskbar hideSearch:taskbar hideTaskView:taskbar noWidgets:taskbar endTask:taskbar clockSeconds:taskbar noStartRecs:taskbar noWebSearch:taskbar darkMode:look noTransparency:look accentTitle:look noAds:privacy noAdId:privacy minTelemetry:privacy noCopilot:privacy noRecall:privacy clipHistory:system storageSense:system noFastStartup:system noHibernate:system noAutoReboot:system numLock:system gameMode:gaming noGameDvr:gaming hags:gaming mouseAccel:gaming noStickyKeys:gaming highPerf:gaming longPaths:dev devMode:dev psScripts:dev'.split(' ').map((x, i) => ({ id: x.split(':')[0], group: x.split(':')[1], on: i % 3 === 0, needsExplorer: x.endsWith(':explorer'), needsSignOut: /^(mouseAccel|noStickyKeys)/.test(x), needsRestart: x.startsWith('hags') }));
  const settings = { version: '1.0.0', hasToken: false, lang: 'en', theme: 'light', trayOnClose: false, vsWorkloads: ['net', 'cpp'], officeLangs: ['en-us', 'ar-sa'], showSplash: true, lite: 'auto' };
  const hw = { cpu: 'Intel(R) Core(TM) i9-14900K', cpuVendor: 'GenuineIntel', gpus: ['NVIDIA GeForce RTX 5080'], board: 'MSI MAG Z790 TOMAHAWK MAX WIFI', boardVendor: 'Micro-Star', ram: '64 GB DDR5-4000', os: 'Windows 11 Pro 26H2', osBuild: '26300.10075', missingDrivers: [] };
  const tools = [{ id: 'gpu-nvidia', kind: 'gpu', device: 'NVIDIA GeForce RTX 5080', tool: 'NVIDIA App', icon: 'ti-device-desktop', method: 'winget', target: 'XP8CLZL93F5Z4P', installed: true },
    { id: 'board-msi', kind: 'board', device: 'MSI MAG Z790 TOMAHAWK MAX WIFI', tool: 'MSI Center', icon: 'ti-layout-board', method: 'winget', target: 'MSI.MSICenter', installed: false }];
  let svc = [
    { key: 'apache', installed: true, serviceName: 'Apache2.4', running: true, autoStart: true, pid: 6412, uptimeSec: 8040, dir: 'C:\\Apache24', version: '2.4.71', ports: [80], pending: false,
      files: [{ name: 'httpd.conf', path: 'C:\\Apache24\\conf\\httpd.conf', readOnly: false }, { name: 'httpd-vhosts.conf', path: 'C:\\Apache24\\conf\\extra\\httpd-vhosts.conf', readOnly: false }, { name: 'error.log', path: 'C:\\Apache24\\logs\\error.log', readOnly: true }] },
    { key: 'maria', installed: true, serviceName: 'MariaDB', running: true, autoStart: true, pid: 5120, uptimeSec: 7900, dir: 'C:\\Program Files\\MariaDB 12.1', version: '12.1.2', ports: [3306], pending: false,
      files: [{ name: 'my.ini', path: 'C:\\Program Files\\MariaDB 12.1\\data\\my.ini', readOnly: false }] },
    { key: 'pma', installed: true, serviceName: 'Alias /phpmyadmin', running: true, autoStart: true, dir: 'C:\\phpmyadmin', version: '5.2.3', ports: [80], pending: false,
      files: [{ name: 'config.inc.php', path: 'C:\\phpmyadmin\\config.inc.php', readOnly: false }, { name: 'd7m-phpmyadmin.conf', path: 'C:\\Apache24\\conf\\extra\\d7m-phpmyadmin.conf', readOnly: false }] }];
  let php = { installed: [], active: null, external: { path: 'C:\\php8.3\\php.exe', version: '8.3.14' }, ext: [], apache: true };
  const branches = [['8.6', 'active', ['8.6.0']], ['8.5', 'active', ['8.5.13', '8.5.12']], ['8.4', 'active', ['8.4.28', '8.4.27']], ['8.3', 'security', ['8.3.37']], ['8.2', 'security', ['8.2.36']],
    ['8.1', 'eol', ['8.1.34']], ['8.0', 'eol', ['8.0.30']], ['7.4', 'eol', ['7.4.33']], ['7.3', 'eol', ['7.3.33']], ['7.2', 'eol', ['7.2.34']], ['7.1', 'eol', ['7.1.33']], ['7.0', 'eol', ['7.0.33']]]
    .map((b, i) => ({ branch: b[0], status: b[1], patches: b[2], vc: i < 3 ? 'VS17' : 'VS16', latest: i === 0, eol: null }));
  const files = { 'C:\\phpmyadmin\\config.inc.php': "<?php\n$cfg['blowfish_secret'] = '…';\n$i = 1;\n$cfg['Servers'][$i]['auth_type'] = 'cookie';\n$cfg['Servers'][$i]['host'] = '127.0.0.1';",'C:\\Apache24\\conf\\httpd.conf': 'Define SRVROOT "C:/Apache24"\nServerRoot "${SRVROOT}"\nListen 80\nServerName localhost:80\nDocumentRoot "${SRVROOT}/htdocs"', 'C:\\Apache24\\conf\\extra\\httpd-vhosts.conf': '<VirtualHost *:80>\n    ServerName localhost\n</VirtualHost>', 'C:\\Apache24\\logs\\error.log': '[mpm_winnt:notice] AH00455: Apache/2.4.71 (Win64) configured' };
  const LX = /[?&]linux(&|$)/.test(location.search);
  const sec = [['ap.fw', 'apache', false], ['ap.local', 'apache', true], ['ap.hide', 'apache', false, true], ['ap.headers', 'apache', false, true], ['ap.index', 'apache', true, true], ['ma.fw', 'maria', false], ['ma.local', 'maria', false, true], ['ma.infile', 'maria', false, true]]
    .map(([id, key, on, restart]) => ({ id, key, on, restart: !!restart || id.endsWith('local') }));
  const pend = (key, why) => { const s = svc.find(x => x.key === key); s.pending = true; s.pendingWhy = [...(s.pendingWhy || []).filter(w => w !== why), why]; emit('svc', svc.map(x => ({ ...x }))); };
  const probe = LX
    ? { platform: 'linux', os: 'Ubuntu 26.04 LTS', arch: 'x64', cpu: 'Intel(R) Core(TM) i5-6500 CPU @ 3.20GHz', cpuVendor: 'GenuineIntel', cores: 4, threads: 4, ghz: 3.2, virt: true, ramGb: 8, firmware: 'bios', secureBoot: false, tpm: null,
        gpus: [{ name: 'NVIDIA GeForce GTX 1060 6GB', vendor: 'nvidia' }], disks: [{ name: 'WDC WD10EZEX', sizeGb: 1000, ssd: false, nvme: false, system: true, partStyle: 'mbr' }], systemFreeGb: 420, board: 'ASUS H110M-K', inVm: false, cpuFlags: ['pae', 'nx', 'sse2', 'cx16', 'lahf', 'sse4.2', 'popcnt'] }
    : { platform: 'windows', os: 'Windows 11 Pro 26H2', arch: 'x64', cpu: 'Intel(R) Core(TM) i9-14900K', cpuVendor: 'GenuineIntel', cores: 24, threads: 32, ghz: 3.2, virt: true, ramGb: 64, firmware: 'uefi', secureBoot: true, tpm: '2.0',
        gpus: [{ name: 'Intel(R) UHD Graphics 770', vendor: 'intel' }, { name: 'NVIDIA GeForce RTX 5080', vendor: 'nvidia' }],
        disks: [{ name: 'INTEL SSDPEKNW010T8', sizeGb: 1024, ssd: true, nvme: true, system: true, partStyle: 'gpt' }, { name: 'KINGSTON SNVS2000G', sizeGb: 2000, ssd: true, nvme: true, system: false, partStyle: 'gpt' }],
        systemFreeGb: 834, board: 'MSI MAG Z790 TOMAHAWK MAX WIFI', inVm: false, cpuFlags: ['pae', 'nx', 'sse2', 'cx16', 'lahf', 'sse4.2', 'popcnt'] };
  // ?pc=old: a 2008 laptop (Core 2 Duo, 2 GB, HDD, BIOS). ?pc=nonx: the same with NX turned off and 1 GB.
  const pcq = new URLSearchParams(location.search).get('pc');
  if (pcq === 'old' || pcq === 'nonx') Object.assign(probe, { os: 'Windows 7 Professional SP1', cpu: 'Intel(R) Core(TM)2 Duo CPU T7500 @ 2.20GHz', cores: 2, threads: 2, ghz: 2.2, virt: false,
    ramGb: pcq === 'old' ? 2 : 1, firmware: 'bios', secureBoot: null, tpm: null, gpus: [{ name: 'Mobile Intel(R) 965 Express Chipset', vendor: 'intel' }],
    disks: [{ name: 'Hitachi HTS541616J9SA00', sizeGb: 160, ssd: false, nvme: false, system: true, partStyle: 'mbr' }], systemFreeGb: 61, board: 'Dell Latitude D630',
    cpuFlags: pcq === 'old' ? ['pae', 'nx', 'sse2', 'cx16', 'lahf'] : ['pae', 'sse2', 'cx16', 'lahf'] });
  if (LX) settings.platform = 'linux';
  const log = [];
  const queue = [];
  let running = false;
  async function work() {
    if (running) return; running = true;
    while (queue.some(j => j.state === 'queued')) {
      const j = queue.find(x => x.state === 'queued'); j.state = 'active'; emit('queue', queue.map(x => ({ ...x })));
      const phases = j.kind === 'pkgs' ? ['pkg'] : ['winget', 'vendor', 'wuall'].includes(j.kind) ? ['install'] : j.hasPkgs ? ['download', 'install', 'pkg'] : ['download', 'install'];
      const size = (apps.find(a => a.id === j.key)?.sizeMb || 30) * 1048576;
      for (const ph of phases) {
        j.phase = ph;
        for (let p = 0; p <= 100; p += 4 + Math.random() * 5) {
          j.p = p; j.got = size * p / 100; j.total = ph === 'download' ? size : 0; j.speed = 9e6 + Math.random() * 3e6; j.detail = ph === 'pkg' ? `language-lua|${1 + Math.floor(p / 25)}|4` : ph === 'install' ? 'Silent setup' : j.label;
          emit('job', { ...j }); await new Promise(r => setTimeout(r, 90));
        }
      }
      j.state = 'done'; j.p = 100; emit('job', { ...j });
      const a = apps.find(x => x.id === j.key);
      if (a) { a.installed = true; a.canOpen = true; if (a.id === 'php') { php.installed = [{ branch: '8.5', version: '8.5.13', ts: true, arch: 'x64', dir: 'C:\\php\\8.5' }, { branch: '8.4', version: '8.4.28', ts: true, arch: 'x64', dir: 'C:\\php\\8.4' }]; php.active = '8.5'; php.ext = ['curl', 'gd', 'intl', 'mbstring', 'mysqli', 'openssl', 'pdo_mysql', 'zip', 'xsl'].map((n, i) => ({ name: n, on: i < 7 })); } emit('app', { ...a }); }
      emit('queue', queue.map(x => ({ ...x })));
    }
    running = false;
  }
  async function bootSeq() {
    const lines = [[0, 'D7M Services ' + (new URLSearchParams(location.search).get('v') || '1.0.0')], [1, 'Administrator · yes'], [2, 'Windows 11 Pro 26H2'], [3, 'CPU · ' + hw.cpu], [3, 'GPU · ' + hw.gpus[0]], [4, 'github.com · 18 ms'], ...apps.map(a => [5, (a.installed ? 'found  ' : 'missing') + ' · ' + a.name]), [6, 'Apache · running'], [7, 'windows.php.net · 12 branches']];
    for (let i = 0; i < lines.length; i++) { emit('boot', { i: lines[i][0], line: lines[i][1], p: (i + 1) / lines.length * 100 }); await new Promise(r => setTimeout(r, 140)); }
    return { apps, hw: LX ? { ...hw, os: probe.os } : hw, tools, drvTool: new URLSearchParams(location.search).get('drv'), mbps: 94, online: true, admin: true, svc, settings, version: new URLSearchParams(location.search).get('v') || '1.0.0', platform: LX ? 'linux' : 'windows' };
  }
  return {
    async call(cmd, a) {
      switch (cmd) {
        case 'settings.get': return settings;
        case 'settings.set': Object.assign(settings, a); return settings;
        case 'boot': return bootSeq();
        case 'svc.status': return svc;
        case 'svc.start': case 'svc.restart': { const s = svc.find(x => x.key === a.key); s.running = true; s.pending = false; s.pendingWhy = []; s.uptimeSec = 0; await new Promise(r => setTimeout(r, 600)); return null; }
        case 'svc.stop': { const s = svc.find(x => x.key === a.key); s.running = false; await new Promise(r => setTimeout(r, 400)); return null; }
        case 'pma.enable': { const s = svc.find(x => x.key === 'pma'); s.autoStart = a.on; s.running = a.on; await new Promise(r => setTimeout(r, 500)); return null; }
        case 'svc.auto': svc.find(x => x.key === a.key).autoStart = a.on; return null;
        case 'php.state': return php;
        case 'php.branches': await new Promise(r => setTimeout(r, 300)); return branches;
        case 'php.setActive': php.active = a.branch; return php;
        case 'php.ext': php.ext.find(e => e.name === a.name).on = a.on; pend('apache', `ext|${a.name}|${a.on ? 'on' : 'off'}`); return php;
        case 'sec.status': await new Promise(r => setTimeout(r, 250)); return sec.map(o => ({ ...o }));
        case 'sec.set': { const o = sec.find(x => x.id === a.id); o.on = a.on; await new Promise(r => setTimeout(r, 500)); if (o.restart) pend(o.key, 'sec|' + o.id); return sec.map(x => ({ ...x })); }
        case 'maria.password': await new Promise(r => setTimeout(r, 600)); if (a.current !== 'root') throw new Error('The current password is wrong'); return null;
        case 'pkgs.list': return { core: ['JavaScript', 'TypeScript', 'Python', 'PHP', 'HTML', 'CSS'], all: [['lua', 'Lua', 'language-lua'], ['rust', 'Rust', 'language-rust'], ['kotlin', 'Kotlin', 'language-kotlin'], ['vue', 'Vue', 'language-vue'], ['icons', 'File icons', 'file-icons', false, 'tools']].map(x => ({ id: x[0], name: x[1], package: x[2], group: x[4] || 'langs' })), presets: { popular: ['lua', 'rust', 'vue', 'icons'], web: ['vue', 'icons'], game: ['lua'] }, installed: [] };
        case 'install': if (a.drivers) { const dt = new URLSearchParams(location.search).get('drv'); if (dt) queue.push({ key: 'drv-vendor', kind: 'vendor', label: dt, state: 'queued', phase: 'install', p: 0 }); queue.push({ key: 'drv-wu', kind: 'wuall', label: 'Windows Update drivers', state: 'queued', phase: 'install', p: 0 }); } a.ids.forEach(id => queue.push({ key: id, kind: 'app', label: apps.find(x => x.id === id).name, state: 'queued', phase: 'download', p: 0, hasPkgs: id === 'atom' })); emit('queue', queue.map(x => ({ ...x }))); work(); return null;
        case 'pkgs.install': queue.push({ key: a.app, kind: 'pkgs', label: 'packages', state: 'queued', phase: 'pkg', p: 0, hasPkgs: true }); work(); return null;
        case 'drv.install': if (a.method !== 'web') { queue.push({ key: a.id, kind: a.method, label: a.label, state: 'queued', phase: 'install', p: 0 }); work(); } return null;
        case 'hw.scan': await new Promise(r => setTimeout(r, 1500)); return { hw, tools, wu: [{ id: 'abc', title: 'Realtek - Net - 10.71.1003.2024', class: 'Net', sizeMb: 4 }] };
        case 'file.read': return files[a.path] || '';
        case 'file.write': { files[a.path] = a.text; const s = svc.find(s => s.files.some(f => f.path === a.path)); pend(s.key, 'file|' + a.path.split(/[\\/]/).pop()); return { key: s.key, running: true }; }
        case 'log': return log;
        case 'cancel': { const i = queue.findIndex(j => j.key === a.key && j.state === 'queued'); if (i >= 0) queue.splice(i, 1); emit('queue', queue.map(x => ({ ...x }))); return null; }
        case 'sites.list': return { sites, apache: true, mkcert: true };
        case 'sites.add': sites.push({ name: a.name, root: a.root || 'C:/sites/' + a.name.split('.')[0], docRoot: a.root || 'C:/sites/' + a.name.split('.')[0], https: a.https, rootExists: true, url: (a.https ? 'https://' : 'http://') + a.name + '/' }); await new Promise(r => setTimeout(r, 700)); return sites;
        case 'sites.remove': sites = sites.filter(x => x.name !== a.name); return sites;
        case 'sites.https': sites.find(x => x.name === a.name).https = a.on; await new Promise(r => setTimeout(r, 500)); return sites;
        case 'tweaks.list': return tw;
        case 'tweaks.set': tw.find(x => x.id === a.id).on = a.on; return tw;
        case 'bloat.list': await new Promise(r => setTimeout(r, 600)); return [{ id: 'Microsoft.BingNews', name: 'News', installed: true }, { id: 'Clipchamp.Clipchamp', name: 'Clipchamp', installed: true }, { id: 'Microsoft.GetHelp', name: 'Get Help', installed: true }];
        case 'winget.suggested': return [['Google.Chrome', 'Google Chrome', 'ti-brand-chrome', 'browsers'], ['Mozilla.Firefox', 'Firefox', 'ti-brand-firefox', 'browsers'], ['Microsoft.VisualStudioCode', 'Visual Studio Code', 'ti-brand-vscode', 'dev'], ['Postman.Postman', 'Postman', 'ti-api', 'dev'], ['VideoLAN.VLC', 'VLC media player', 'ti-brand-vlc', 'media'], ['7zip.7zip', '7-Zip', 'ti-file-zip', 'utils']].map(x => ({ id: x[0], name: x[1], icon: x[2], cat: x[3] }));
        case 'winget.search': await new Promise(r => setTimeout(r, 800)); return [{ name: 'Mozilla Firefox', id: 'Mozilla.Firefox', version: '140.0' }, { name: 'Firefox Developer Edition', id: 'Mozilla.Firefox.DeveloperEdition', version: '141.0b2' }];
        case 'custom.add': { const d = { id: 'w:' + a.id, name: a.name, icon: a.icon || 'ti-package', kind: 'winget', src: a.id, sizeMb: 80, installed: false, custom: true }; apps.push(d); return d; }
        case 'os.probe': await new Promise(r => setTimeout(r, 700)); return probe;
        case 'w7.info': { const x64 = a.arch !== 'x86', items = [['KB976932', x64 ? 947070088 : 563934504, true], ['KB3020369', x64 ? 9575735 : 4229968], ['KB3125574', x64 ? 500046015 : 331377414], ['KB4490628', x64 ? 9543846 : 4217422], ['KB4474419', x64 ? 55853327 : 35919018], ['KB4536952', x64 ? 9583079 : 4224043], ['KB4534310', x64 ? 329224110 : 215140627]].map(([kb, size, sp1]) => ({ kb, size, sp1: !!sp1 }));
          const size = items.reduce((n, x) => n + (x.size as number), 0); return { arch: x64 ? 'x64' : 'x86', items, size, sizeNoSp1: size - (items[0].size as number) }; }
        case 'w7.pick': return 'E:\\';
        case 'w7.build': {
          w7Stop = false; const n = a.sp1 ? 7 : 6, total = 1000;
          for (let i = 0; i <= 20; i++) { if (w7Stop) throw new Error('cancelled'); emit('w7Progress', { kb: i < 20 ? 'KB3125574' : '', i: Math.min(n - 1, Math.floor(i * n / 20)), n, done: i * 50, total }); await new Promise(r => setTimeout(r, 60)); }
          return (a.dir || 'C:\\Users\\you\\Downloads') + '\\D7M-Win7-Updates-' + a.arch;
        }
        case 'w7.cancel': w7Stop = true; return null;
        case 'self.state': return { current: '1.0.0', latest: null, available: false };
        case 'self.check': await new Promise(r => setTimeout(r, 600));
          // ?upd=1 has a new version waiting, so the startup check offers it.
          return new URLSearchParams(location.search).get('upd') ? { current: '1.0.0', latest: '1.0.1', available: true, notes: '## D7M Services 1.0.1\n\n### What\'s new\n- **Windows 7 final updates** in a folder or USB drive.\n- Windows tweaks: 38 settings.\n\n### المميزات الجديدة بالعربي\n- آخر تحديثات Windows 7.\n- 38 إعداد لويندوز.\n\n### Download\n| a | b |' } : { current: '1.0.0', latest: null, available: false, error: 'private' };
        case 'self.install': await new Promise(r => setTimeout(r, 300)); emit('selfProgress', 40); await new Promise(r => setTimeout(r, 300)); return null;
        default: return null;
      }
    }
  };
})();
