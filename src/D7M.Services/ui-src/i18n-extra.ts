import { T } from './i18n';
// Strings for v1.1 features. Merged into T.
Object.assign(T.en, {
  phpLoadFail: "Couldn't read the installed PHP versions.", bootLoadFail: "Couldn't check which apps are installed.",
  svcStale: "Couldn't refresh the service status, so what you see may be out of date.", speedUnknown: 'Assumes 100 Mbps (speed not measured)',
  sites: 'Sites', tweaks: 'Windows',
  update: 'Update', updateAvail: 'Update available', updatesF: 'Updates', updateAll: 'Update all', addApp: 'Add app', handsFree: 'Hands-free',
  removeFromList: 'Remove from list',
  descExtra: { composer: 'PHP dependency manager, added to PATH', pma: 'Database admin in the browser at /phpmyadmin' },
  // hands-free
  hfT: 'Hands-free install', hfS: 'D7M installs everything below one after another. You can walk away.',
  hfReboot: 'Restart Windows automatically when an installer needs it, then continue after I sign in',
  hfAwake: 'Keeps the PC awake until the queue is done', hfReport: 'Shows a report with what installed and what failed at the end',
  hfUpdates: n => `Also update ${n} app(s) that have newer versions`, hfStart: 'Start', hfNothing: 'Everything is already installed.',
  hfItems: n => `${n} item(s)`,
  hfDrivers: tool => `Install drivers first: ${tool} for this PC, then Windows Update`, hfDriversWu: 'Install drivers from Windows Update first',
  hfDrvWu: 'Windows Update drivers',
  rbT: 'Restarting Windows', rbS: s => `An installer needs a restart. Windows restarts in ${s} seconds and D7M continues after you sign in.`,
  rbNow: 'Restart now', rbCancel: "Don't restart, keep going",
  repT: 'Install report', repS: (ok, fail, m) => `${ok} installed, ${fail} failed · ${m} min`, repOpen: 'Open report file', done: 'Done',
  resumed: n => `Continuing after restart · ${n} item(s) left`,
  // add app
  addT: 'Add an app', addS: 'Add any app from the Windows Package Manager (winget). It joins your list and installs like the rest.',
  suggested: 'Popular', searchW: 'Search winget, for example "firefox"', searching: 'Searching winget…', noResults: 'No packages found.', add: 'Add', added: 'Added',
  // sites
  sitesEy: 'Local development', sitesH: 'Sites', sitesL: 'Give each project its own address like myapp.test, with optional HTTPS.',
  newSite: 'New site', siteName: 'Address', siteFolder: 'Project folder', siteFolderPh: 'Leave empty to create C:\\sites\\<name>', browse: 'Browse',
  httpsOpt: 'HTTPS with a trusted local certificate (mkcert)', httpsNote: 'The first time, Windows asks you to trust D7M\'s local certificate authority.',
  create: 'Create site', sitesEmpty: 'No sites yet', sitesEmptyL: 'Create one and D7M sets up the Apache virtual host and the hosts file entry for you.',
  needApache: 'Install Apache first to create local sites.', publicNote: 'Serving the public folder (Laravel/Symfony detected)', folderMissing: 'Folder not found',
  nameErr: 'Use a name like myapp.test', delSite: n => `Remove ${n}?`, delSiteS: 'Its Apache config and hosts entry are removed. The project folder stays.',
  remove: 'Remove', https: 'HTTPS',
  // tweaks
  twEy: 'Windows setup', twH: 'Windows tweaks', twL: 'Settings worth changing after a fresh install. Every switch can be turned back.',
  grp: { explorer: 'File Explorer and taskbar', look: 'Look', gaming: 'Gaming', dev: 'Development' },
  tw: {
    extensions: ['Show file extensions', 'See .exe, .php, .zip and so on in File Explorer'],
    hidden: ['Show hidden files', 'Shows folders like AppData and .git'],
    classicMenu: ['Classic right-click menu', 'Skip "Show more options" on Windows 11'],
    taskbarLeft: ['Taskbar on the left', 'Start button and icons aligned left'],
    noWebSearch: ['No web results in Start search', 'Start searches your PC only'],
    darkMode: ['Dark mode', 'Windows and apps use the dark theme'],
    gameMode: ['Game Mode', 'Windows prioritizes the game you are playing'],
    mouseAccel: ['Raw mouse input', 'Turns off "Enhance pointer precision" for consistent aim'],
    highPerf: ['High performance power plan', 'CPU stays at full speed; uses more power'],
    longPaths: ['Long file paths', 'Allows paths longer than 260 characters (node_modules)'],
    devMode: ['Developer Mode', 'Symlinks without admin and sideloading apps'],
  },
  restartExplorer: 'Restart File Explorer', explorerNote: 'Some changes show after File Explorer restarts.', signOutNote: 'Applies after you sign out and back in',
  bloatT: 'Preinstalled apps', bloatL: 'Remove Microsoft apps you never use. You can reinstall any of them from the Microsoft Store.',
  bloatNone: 'None of the usual preinstalled apps are left.', removeSel: n => `Remove ${n}`, bloatAsk: n => `Remove ${n} app(s)?`, bloatAskS: 'They are removed for your account. The Microsoft Store can bring them back.',
  // self update
  selfT: 'D7M Services updates', selfD: v => `You have version ${v}.`, check: 'Check for updates', checking: 'Checking…',
  upToDate: 'You have the latest version.', newVer: v => `Version ${v} is available.`, installUpd: 'Update D7M',
  privateRepo: 'The release repository is private. Add a GitHub token with read access to its contents so D7M can see new versions.',
  tokenPh: 'GitHub token', saveToken: 'Save token', tokenSaved: 'Token saved (encrypted for your Windows account).', selfDl: p => `Downloading update · ${p}%`,
});
Object.assign(T.ar, {
  phpLoadFail: 'ما قدرنا نقرأ إصدارات PHP المثبتة.', bootLoadFail: 'ما قدرنا نفحص البرامج المثبتة.',
  svcStale: 'ما قدرنا نحدّث حالة الخدمات، فاللي تشوفه ممكن يكون قديم.', speedUnknown: 'بافتراض 100 ميجابت (السرعة ما انقاست)',
  sites: 'المواقع', tweaks: 'ويندوز',
  update: 'تحديث', updateAvail: 'يوجد تحديث', updatesF: 'التحديثات', updateAll: 'تحديث الكل', addApp: 'إضافة برنامج', handsFree: 'تثبيت تلقائي',
  removeFromList: 'إزالة من القائمة',
  descExtra: { composer: 'مدير حزم PHP، ومضاف للـ PATH', pma: 'إدارة قواعد البيانات من المتصفح على /phpmyadmin' },
  hfT: 'التثبيت التلقائي الكامل', hfS: 'D7M يثبت كل اللي تحت واحد ورا الثاني، وتقدر تتركه وتروح.',
  hfReboot: 'إعادة تشغيل ويندوز تلقائيًا إذا احتاجها أي برنامج، ويكمل بعد ما أسجل دخول',
  hfAwake: 'الجهاز ما ينام لين تخلص القائمة', hfReport: 'يعرض تقرير في الأخير باللي تثبت واللي فشل',
  hfUpdates: n => `وحدّث بعد ${n} برنامج عندها إصدار أحدث`, hfStart: 'ابدأ', hfNothing: 'كل شي مثبت.',
  hfItems: n => `${n} عنصر`,
  hfDrivers: tool => `ثبّت التعريفات أول: ${tool} لهالجهاز، وبعدها Windows Update`, hfDriversWu: 'ثبّت تعريفات Windows Update أول',
  hfDrvWu: 'تعريفات Windows Update',
  rbT: 'إعادة تشغيل ويندوز', rbS: s => `برنامج يحتاج إعادة تشغيل. ويندوز بيعيد التشغيل بعد ${s} ثانية، و D7M يكمل بعد ما تسجل دخول.`,
  rbNow: 'أعد التشغيل الحين', rbCancel: 'لا تعيد التشغيل، كمّل',
  repT: 'تقرير التثبيت', repS: (ok, fail, m) => `${ok} تثبت، ${fail} فشل · ${m} دقيقة`, repOpen: 'فتح ملف التقرير', done: 'تم',
  resumed: n => `يكمل بعد إعادة التشغيل · باقي ${n}`,
  addT: 'إضافة برنامج', addS: 'أضف أي برنامج من مدير حزم ويندوز (winget)، وينضاف لقائمتك ويتثبت مثل الباقي.',
  suggested: 'الأشهر', searchW: 'ابحث في winget، مثلًا "firefox"', searching: 'جارٍ البحث في winget…', noResults: 'ما لقيت حزم.', add: 'إضافة', added: 'تمت الإضافة',
  sitesEy: 'التطوير المحلي', sitesH: 'المواقع', sitesL: 'كل مشروع له عنوان خاص مثل myapp.test، مع HTTPS إذا تبي.',
  newSite: 'موقع جديد', siteName: 'العنوان', siteFolder: 'مجلد المشروع', siteFolderPh: 'خله فاضي عشان ينشأ C:\\sites\\<الاسم>', browse: 'استعراض',
  httpsOpt: 'HTTPS بشهادة محلية موثوقة (mkcert)', httpsNote: 'أول مرة، ويندوز بيسألك توثق جهة الشهادات المحلية حقت D7M.',
  create: 'إنشاء الموقع', sitesEmpty: 'ما فيه مواقع', sitesEmptyL: 'أنشئ موقع، و D7M يجهز إعداد Apache وسطر ملف hosts عنك.',
  needApache: 'ثبّت Apache أول عشان تنشئ مواقع محلية.', publicNote: 'يعرض مجلد public (لقيت Laravel/Symfony)', folderMissing: 'المجلد غير موجود',
  nameErr: 'استخدم اسم مثل myapp.test', delSite: n => `حذف ${n}؟`, delSiteS: 'ينحذف إعداد Apache وسطر hosts، ومجلد المشروع يبقى.',
  remove: 'حذف', https: 'HTTPS',
  twEy: 'تجهيز ويندوز', twH: 'إعدادات ويندوز', twL: 'إعدادات تستاهل تتغير بعد الفورمات، وكل مفتاح تقدر ترجعه.',
  grp: { explorer: 'مستكشف الملفات وشريط المهام', look: 'الشكل', gaming: 'الألعاب', dev: 'التطوير' },
  tw: {
    extensions: ['إظهار امتدادات الملفات', 'تشوف .exe و .php و .zip وغيرها في مستكشف الملفات'],
    hidden: ['إظهار الملفات المخفية', 'تظهر مجلدات مثل AppData و .git'],
    classicMenu: ['قائمة الزر اليمين الكلاسيكية', 'بدون "إظهار المزيد من الخيارات" في ويندوز 11'],
    taskbarLeft: ['شريط المهام على اليسار', 'زر ابدأ والأيقونات على اليسار'],
    noWebSearch: ['بدون نتائج الويب في بحث ابدأ', 'البحث يكون في جهازك بس'],
    darkMode: ['الوضع الداكن', 'ويندوز والبرامج بالثيم الداكن'],
    gameMode: ['وضع الألعاب', 'ويندوز يعطي الأولوية للعبة اللي تلعبها'],
    mouseAccel: ['حركة ماوس خام', 'يطفي "تحسين دقة المؤشر" عشان تصويبك يكون ثابت'],
    highPerf: ['خطة طاقة الأداء العالي', 'المعالج يشتغل بأقصى سرعة، ويستهلك طاقة أكثر'],
    longPaths: ['مسارات الملفات الطويلة', 'يسمح بمسارات أطول من 260 حرف (node_modules)'],
    devMode: ['وضع المطور', 'روابط رمزية بدون صلاحية المسؤول وتثبيت تطبيقات خارجية'],
  },
  restartExplorer: 'إعادة تشغيل مستكشف الملفات', explorerNote: 'بعض التغييرات تظهر بعد إعادة تشغيل مستكشف الملفات.', signOutNote: 'يتطبق بعد تسجيل الخروج والدخول',
  bloatT: 'التطبيقات المثبتة مسبقًا', bloatL: 'احذف تطبيقات مايكروسوفت اللي ما تستخدمها، وتقدر ترجع أي وحدة من متجر مايكروسوفت.',
  bloatNone: 'ما بقى شي من التطبيقات المعتادة.', removeSel: n => `حذف ${n}`, bloatAsk: n => `حذف ${n} تطبيق؟`, bloatAskS: 'تنحذف من حسابك، ومتجر مايكروسوفت يقدر يرجعها.',
  selfT: 'تحديثات D7M Services', selfD: v => `عندك الإصدار ${v}.`, check: 'البحث عن تحديثات', checking: 'جارٍ البحث…',
  upToDate: 'عندك آخر إصدار.', newVer: v => `الإصدار ${v} متوفر.`, installUpd: 'تحديث D7M',
  privateRepo: 'مستودع الإصدارات خاص. أضف GitHub token يقدر يقرأ محتواه عشان D7M يشوف الإصدارات الجديدة.',
  tokenPh: 'GitHub token', saveToken: 'حفظ', tokenSaved: 'تم حفظ الـ token (مشفّر لحساب ويندوز حقك).', selfDl: p => `جارٍ تحميل التحديث · ${p}%`,
});
Object.assign(T.en.desc, T.en.descExtra);
Object.assign(T.ar.desc, T.ar.descExtra);

// phpMyAdmin on the Services page
Object.assign(T.en, {
  pmaInstall: 'Database admin in the browser, served by Apache at /phpmyadmin', pmaNeedApache: 'Install Apache first: phpMyAdmin runs on it.',
  pmaOpen: 'Open phpMyAdmin', pmaSettings: 'Settings', pmaEnable: 'Serve at /phpmyadmin', pmaAccess: 'Access', pmaLocalOnly: 'This PC only',
  pmaOff: 'phpMyAdmin is turned off. Turn it on below to serve it at /phpmyadmin.',
  pmaApacheDown: 'Apache is stopped, so phpMyAdmin is not reachable.',
  pmaLocal: 'Reachable from this PC only (Require local).',
  pmaSaved: 'Saved. phpMyAdmin reads config.inc.php on every page load, so reload it in the browser.',
});
Object.assign(T.ar, {
  pmaInstall: 'إدارة قواعد البيانات من المتصفح، يشغلها Apache على ‎/phpmyadmin', pmaNeedApache: 'ثبّت Apache أول: phpMyAdmin يشتغل عليه.',
  pmaOpen: 'افتح phpMyAdmin', pmaSettings: 'الإعدادات', pmaEnable: 'تشغيله على ‎/phpmyadmin', pmaAccess: 'الوصول', pmaLocalOnly: 'هذا الجهاز فقط',
  pmaOff: 'phpMyAdmin مطفأ. شغّله من تحت عشان يشتغل على ‎/phpmyadmin.',
  pmaApacheDown: 'Apache موقف، فما تقدر توصل لـ phpMyAdmin.',
  pmaLocal: 'يفتح من هذا الجهاز فقط (Require local).',
  pmaSaved: 'تم الحفظ. phpMyAdmin يقرأ config.inc.php مع كل تحميل للصفحة، حدّث الصفحة في المتصفح.',
});

// Settings > Performance (light mode).
Object.assign(T.en, {
  perfT: 'Performance', perfD: 'Light mode turns off animations and blur and refreshes less often, so D7M stays smooth on older PCs.',
  perf_auto: 'Auto', perf_on: 'Light', perf_off: 'Full',
  perfNow: (on: boolean) => on ? 'Light mode is on now.' : 'Light mode is off now.',
});
Object.assign(T.ar, {
  perfT: 'الأداء', perfD: 'الوضع الخفيف يوقف الحركات والتمويه ويحدّث أقل، عشان يظل D7M سلس على الأجهزة القديمة.',
  perf_auto: 'تلقائي', perf_on: 'خفيف', perf_off: 'كامل',
  perfNow: (on: boolean) => on ? 'الوضع الخفيف شغال الحين.' : 'الوضع الخفيف مطفي الحين.',
});
