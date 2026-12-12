/* Shapes of what the C# host (Bridge.cs) sends, and the UI state. Kept loose where the host adds fields freely. */

/** A language code: the name of a file in ui-src/locales. */
export type Lang = string;
export type Theme = 'light' | 'dark';

export interface App {
  id: string; name: string; icon: string; kind: string; sizeMb: number; installed: boolean;
  version: string | null; latest: string | null; legacy?: boolean; canOpen: boolean; src: string;
  updatable?: boolean; custom?: boolean; path?: string;
}

export type JobState = 'queued' | 'active' | 'done' | 'failed' | 'cancelled';
export type JobPhase = 'download' | 'install' | 'pkg';
export interface Job {
  key: string; kind: string; label: string; state: JobState; phase: JobPhase; p: number;
  got?: number; total?: number; speed?: number; detail?: string; hasPkgs?: boolean; error?: string;
}

export interface SvcFile { name: string; path: string; readOnly: boolean }
export interface Svc {
  key: string; installed: boolean; serviceName: string; running: boolean; autoStart: boolean; pid?: number;
  uptimeSec?: number | null; dir: string; version: string; ports: number[]; portConflict?: string | null; docRoot?: string; pending: boolean; pendingWhy?: string[]; files: SvcFile[];
}

export interface Hw {
  cpu: string; cpuVendor: string; gpus: string[]; board: string; boardVendor: string; ram: string; os: string; osBuild: string;
  missingDrivers: { name: string; id?: string }[];
}
export interface DriverTool { id: string; kind: string; device: string; tool: string; icon: string; method: string; target: string; installed: boolean; url?: string }
export interface WuDriver { id: string; title: string; class: string; sizeMb: number }

export interface Settings {
  version: string; hasToken: boolean; lang: Lang; theme: Theme; trayOnClose: boolean; vsWorkloads: string[]; officeLangs: string[];
  showSplash: boolean; platform?: string; lite?: 'auto' | 'on' | 'off'; autoUpdate?: 'auto' | 'notify' | 'off';
}

export interface PhpInstall { branch: string; version: string; ts: boolean; arch: string; dir: string }
export interface PhpState {
  installed: PhpInstall[]; active: string | null; external: { path: string; version: string } | null;
  ext: { name: string; on: boolean }[]; apache: boolean;
}
export interface PhpBranch { branch: string; status: string; patches: string[]; vc: string; latest: boolean; eol: string | null }

export interface Site { name: string; root: string; docRoot: string; https: boolean; rootExists: boolean; url: string }
export interface Tweak { id: string; group: string; on: boolean; needsExplorer: boolean; needsSignOut: boolean; needsRestart?: boolean }
export interface SecOption { id: string; key: string; on: boolean; restart: boolean }

/** Modal and page-local state: each feature keeps its own fields here while its modal or page is open. */
// eslint-disable-next-line @typescript-eslint/no-explicit-any
export type Loose = any;

export interface State {
  lang: Lang; theme: Theme; page: string; filter: string; q: string;
  apps: App[]; jobs: Record<string, Job>; queue: Job[]; hw: Hw | null; tools: DriverTool[]; mbps: number; online: boolean; admin: boolean;
  svc: Svc[]; svcAt: number; svcErr?: string | null;
  php: PhpState | null; phpErr?: string | null; branches: PhpBranch[] | null;
  platform: string; drv: { state: number; wu: WuDriver[]; err: string | null }; drvTool?: string | null;
  log: Loose[]; settings: Settings | null; modal: string | null; mAnim: boolean; version: string; busy: Record<string, string | null>;
  bootErr?: string | null; confirm: { title: string; text: string; label: string; run?: () => void } | null;
  sites?: { sites: Site[]; apache: boolean; mkcert: boolean } | null; tw?: Tweak[] | null; twExplorer?: boolean; twQ?: string; twG?: string;
  bloat?: Loose; bloatSel?: Set<string> | Loose; sec?: SecOption[] | null; secBusy?: Loose;
  pm: Loose; em: Loose; ed: Loose; maria: Loose; aa?: Loose; ns?: Loose; mpw?: Loose; hf?: Loose; rb?: Loose; rbTimer?: number;
  os?: Loose; osUse?: string; osFam?: string; w7?: Loose; upd?: Loose; self?: Loose; report?: Loose;
}
