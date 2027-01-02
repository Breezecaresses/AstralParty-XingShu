import { useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { getLauncherModuleMeta } from '../../../pages/launcher/launcherModMeta';
import officialModules from '../../../shared/launcherModules.json';
import { ConfirmButton } from '../account/parts';
import { Choice, Swap, formatBytes } from '../controls';
import { FlipRow } from '../FlipRow';
import { useLaunch } from '../launchController';
import { modGroups, shortBrief } from '../modCopy';
import { rowKeys, useLasting } from '../ModRows';
import { SearchBox } from '../SearchBox';
import { usePhone, type Phone, type PhoneChannel, type PhoneInspection } from './usePhone';
import '../steps.css';
import './android.css';

/** 手机上没有这几项：前两项后端也不让从电脑上开；手机游戏切到后台就停住，没有“置前”可做。 */
const PHONE_ONLY = new Set(['original-artwork', 'native-anti-censor', 'bring-to-front']);
const MODULES = officialModules.filter((item) => !PHONE_ONLY.has(item.id));

const shortVersion = (value?: string | null) => (value || '').replace(/^1\.0\.0-android-/, '');

/** 手机渠道的英文叫法，后端只给了中文的。 */
const CHANNELS_EN: Record<string, string> = {
  TAPTAP: 'TapTap / Official',
  BILIBILI: 'Bilibili',
  HUAWEI: 'Huawei / HarmonyOS',
  HONOR: 'Honor',
  XIAOMI: 'Xiaomi',
  VIVO: 'vivo',
  OPPO: 'OPPO',
  M4399: '4399',
};

function channelText({ platform, packageName, label }: PhoneChannel, zh: boolean): string {
  if (zh) return label;
  // B 站有新旧两个安装包，手机上可能都有，名字要分得开。
  if (packageName === 'com.feimo.astralparty.bilibili') return 'Bilibili (new version)';
  return CHANNELS_EN[platform] ?? label;
}

function deviceStateText(state: string, zh: boolean): string {
  if (state === 'device') return zh ? '已连接' : 'connected';
  if (state === 'unauthorized') return zh ? '等待在手机上点击“允许”' : 'waiting for you to allow it on the phone';
  if (state === 'offline') return zh ? '已断开' : 'offline';
  if (state === 'no permissions') return zh ? '这台电脑无权访问' : 'this computer has no permission to reach it';
  return state;
}

/** 在哪一步点的、做的是什么。正在做、做成了、没做成，都说在点的那一步里。 */
interface Job {
  at: 'link' | 'core' | 'mods' | 'app';
  what: string;
  /** 做成以后说的话。 */
  done?: string;
  /** 要等上一会儿，按钮下面另写一句在做什么。 */
  slow?: boolean;
  /** 重新检查之前是什么样，用来看有没有变化。 */
  before?: string;
  /** 做成了没有。还在做、或者说不准时没有这一项。 */
  ok?: boolean;
}

/** 每一步都要用到的几样。 */
interface Common {
  phone: Phone;
  job: Job | null;
  /** 正在读写手机，别的先不能点。 */
  locked: boolean;
  /** 手机上的游戏现在是什么样，前后比一比就知道有没有变化。 */
  now: string;
  zh: boolean;
  begin: (job: Job | null) => void;
  act: (job: Job, label: string, extra?: Record<string, unknown>) => Promise<boolean>;
  check: (at: 'core' | 'mods') => void;
  onLog: () => void;
}

const FAILED: Record<string, [string, string]> = {
  look: ['未能查找手机。', 'Could not look for phones.'],
  'download-adb': ['未能下载 ADB 工具。', 'Could not download ADB.'],
  'set-adb-path': ['未能使用所选的 adb.exe。', 'This adb.exe could not be used.'],
  pair: ['未能与手机配对。', 'Could not pair with the phone.'],
  connect: ['未能连接手机。', 'Could not connect to the phone.'],
  check: ['未能重新检查。', 'Could not check again.'],
  install: ['未能安装星枢。', 'Could not install XingShu.'],
  restore: ['未能还原为原版。', 'Could not restore the original.'],
  'set-module': ['未能更改功能。', 'Could not change the features.'],
  'install-apk': ['未能安装星枢手机版。', 'Could not install XingShu for Android.'],
  'install-local-apk': ['未能安装所选的 APK。', 'Could not install this APK.'],
};

/**
 * 检查出来的结果：一句标题说现状，一句说接下来做什么。
 * 后端自带的说明是写给开发者看的，只在需要它说明原因时才用。
 */
function describe(found: PhoneInspection, state: string, name: string, zh: boolean): { head: string; body: string } {
  const target = shortVersion(found.targetVersion);
  switch (state) {
    case 'installed':
      return { head: zh ? `${name} 上的游戏已安装星枢。` : `XingShu is installed in the game on ${name}.`, body: '' };
    case 'upgrade':
      return {
        head: zh ? `${name} 上的星枢可以更新了。` : `XingShu on ${name} can be updated.`,
        body: zh ? `当前是 ${shortVersion(found.installedVersion)}，可以更新到 ${target}。` : `The phone has ${shortVersion(found.installedVersion)}; ${target} is available.`,
      };
    case 'vanilla':
      return {
        head: zh ? `${name} 上的游戏还没安装星枢。` : `The game on ${name} does not have XingShu yet.`,
        body: zh ? '当前是未修改的原版。安装前会先在这台电脑上保留一份原版备份。' : 'The game is untouched. A backup of the original is kept on this computer before installing.',
      };
    case 'conflict':
      return {
        head: zh ? `${name} 上有其他插件占用了星枢要用的文件。` : `Another plugin on ${name} occupies a file XingShu needs.`,
        body: zh
          ? '如果继续，星枢会先将这个文件备份到这台电脑，再安装自己的文件，原来的插件将不再生效。'
          : 'If you continue, XingShu backs that file up to this computer and installs its own. The other plugin stops working.',
      };
    case 'gameMissing':
      return {
        head: zh ? `${name} 上没有找到《吉星派对》。` : `Astral Party was not found on ${name}.`,
        body: zh ? '请先在手机上安装游戏，打开一次并进入大厅，然后回到这里重新检查。' : 'Install the game on the phone, open it once and reach the lobby, then come back and check again.',
      };
    case 'resourceMissing':
      return {
        head: zh ? `${name} 上的游戏要先打开一次。` : `The game on ${name} has to be opened once first.`,
        body: zh ? '请在手机上打开游戏，等待资源更新完成并进入大厅，再退出游戏，回到这里重新检查。' : 'Open the game on the phone, let it finish updating and reach the lobby, then quit it and check again here.',
      };
    case 'permissionDenied':
      return {
        head: zh ? `星枢无法访问 ${name} 上游戏的文件夹。` : `XingShu cannot reach the game folder on ${name}.`,
        // 手机拒绝访问和读到一半断开，后端都算这一种，断开时原因在它的说明里。
        body:
          found.message && !found.message.includes('USB 调试（安全设置）')
            ? found.message
            : zh
              ? '手机不允许电脑读取游戏的文件夹。请在手机的“开发者选项”中打开“USB 调试（安全设置）”，然后重新检查。'
              : 'The phone does not let this computer read the game folder. Turn on “USB debugging (Security settings)” in Developer options, then check again.',
      };
    case 'mismatch': {
      // 这里的版本号是星枢适配的，不是手机上的。
      const suits = [found.gameVersion && (zh ? `游戏 ${found.gameVersion}` : `game ${found.gameVersion}`), found.resourceVersion && (zh ? `资源 ${found.resourceVersion}` : `resources ${found.resourceVersion}`)]
        .filter(Boolean)
        .join(zh ? '、' : ', ');
      return {
        head: zh ? `${name} 上的游戏版本和星枢不匹配。` : `The game version on ${name} does not match XingShu.`,
        body: zh
          ? `${suits ? `当前的星枢适配${suits}。` : ''}请先在手机上将游戏更新到最新版本，再重新检查。如果已是最新版本，请等待星枢适配。`
          : `${suits ? `This XingShu is made for ${suits}. ` : ''}Update the game on the phone first, then check again. If it is already up to date, wait for XingShu to catch up.`,
      };
    }
    case 'unverified':
      return {
        head: zh ? '未能获取安卓版星枢的信息。' : 'The details of XingShu for Android could not be fetched.',
        body: zh ? '请检查这台电脑的网络，然后重新检查。' : 'Check the network on this computer, then try again.',
      };
    default:
      return {
        head: zh ? `未能识别 ${name} 上的游戏。` : `The game on ${name} was not recognised.`,
        body: found.message || (zh ? '请重新检查。' : 'Check again.'),
      };
  }
}

/** 安卓版：连手机 → 给手机上的游戏装星枢 → 开关功能，三步有先后。手机上的星枢 App 可装可不装，放在旁边。 */
export function AndroidPage() {
  const { zh } = useLaunch();
  const phone = usePhone(zh);
  const [job, setJob] = useState<Job | null>(null);
  const { status, device, busy } = phone;

  // 刚换了一部手机时，手里还是上一部的检查结果，不能算在这一部头上。
  const found = phone.inspection && phone.inspection.serial === phone.serial ? phone.inspection : null;
  const state = phone.conflict ? 'conflict' : (found?.coreState ?? '');
  const running = Boolean(found?.gameRunning);
  // 页面上看得到的都算进去，少算一样，它变了以后就会说成“没有变化”。
  const now = [phone.serial, found?.selectedPackage, state, running, found?.installedVersion, found?.channels.length, found?.helperInstalled, found?.helperVersion, status?.apkVersion, found?.activeModules, found && describe(found, state, '', true).body].join(' ');

  const begin = (next: Job | null) => {
    phone.dismissResult();
    phone.dismissError();
    setJob(next);
  };
  const act: Common['act'] = async (next, label, extra) => {
    begin(next);
    const ok = await phone.run(next.what, label, extra);
    setJob((last) => (last === next ? { ...next, ok } : last));
    return ok;
  };
  const flips = useFlips(new Set(found?.activeModules ?? []), (id, enable) => {
    const name = MODULES.find((item) => item.id === id)?.name ?? id;
    return act(
      { at: 'mods', what: 'set-module', done: zh ? `已${enable ? '启用' : '停用'}“${name}”，下次打开游戏时生效。` : `${name} is ${enable ? 'on' : 'off'} from the next time the game opens.` },
      zh ? `正在${enable ? '启用' : '停用'}“${name}”…` : `Turning ${name} ${enable ? 'on' : 'off'}…`,
      { moduleId: id, enable },
    );
  });
  const locked = Boolean(busy) || phone.inspecting || flips.left > 0;
  const common: Common = {
    phone,
    job,
    locked,
    now,
    zh,
    begin,
    act,
    check: (at) => {
      if (!locked) void act({ at, what: 'check', before: now }, zh ? '正在检查手机上的游戏…' : 'Checking the game on the phone…');
    },
    onLog: () => {
      setJob((last) => last && { ...last, ok: false });
      void phone.saveLog();
    },
  };

  const name = device ? device.model || device.serial : '';
  const told = found && describe(found, state, name, zh);
  const headline = !status
    ? busy ? (zh ? '正在查找已连接的手机…' : 'Looking for connected phones…') : zh ? '未能查找手机。' : 'Could not look for phones.'
    : !status.available
      ? zh ? '连接手机还缺一个工具。' : 'One tool is missing before a phone can connect.'
      : !device
        ? status.devices.some((item) => item.state === 'unauthorized')
          ? zh ? '手机已插上，但还没允许这台电脑调试。' : 'The phone is plugged in but has not allowed this computer yet.'
          : zh ? '还没连接手机。' : 'No phone is connected yet.'
        : told && !(phone.inspecting && !busy)
          ? running
            ? zh ? `${name} 上的游戏正在运行，请先退出。` : `The game is running on ${name}. Quit it first.`
            : told.head
          : busy || phone.inspecting
            ? zh ? `已连接 ${name}，正在检查手机上的游戏…` : `Connected to ${name}; checking the game on it…`
            : zh ? `未能检查 ${name} 上的游戏。` : `Could not check the game on ${name}.`;

  if (!phone.desktop) {
    return (
      <div className="xs-page">
        <header className="xs-look-head">
          <h1 className="xs-h-page">{zh ? '给手机安装星枢，要在星枢启动器里连接手机。' : 'Installing on a phone needs the XingShu launcher.'}</h1>
          <p className="xs-muted">{zh ? '网页版不支持这项操作。' : 'This cannot be done from the web page.'}</p>
        </header>
      </div>
    );
  }
  return (
    // 正在读写手机时，启动器不能自己更新重启。
    <div className="xs-page xs-phone" data-update-busy={locked || undefined}>
      <div className="xs-page-main">
        <header className="xs-look-head">
          <h1 className="xs-h-page">{headline}</h1>
          {!phone.ready && (
            <p className="xs-muted">
              {zh ? '通过这台电脑为手机上的《吉星派对》安装星枢，并选择启用哪些功能。' : 'Put XingShu into Astral Party on a phone from this computer, and pick which features are on.'}
            </p>
          )}
        </header>
        <ol className="xs-steps">
          <LinkStep {...common} />
          <CoreStep {...common} found={found} state={state} body={told?.body ?? ''} running={running} />
          <ModsStep {...common} found={found} state={state} running={running} flips={flips} />
        </ol>
      </div>
      {phone.ready && <PhoneApp {...common} found={found} />}
    </div>
  );
}

/** 一步。做完的是深底黄字，正在做的是粉底，还没轮到的只有框。 */
function Step({
  no,
  state,
  title,
  count,
  note,
  side,
  wide = false,
  zh,
  children,
}: {
  no: number;
  state: 'done' | 'now' | 'later';
  title: string;
  count?: string;
  note?: ReactNode;
  side?: ReactNode;
  /** 下面的内容占满整行，不跟标题对齐。 */
  wide?: boolean;
  zh: boolean;
  children?: ReactNode;
}) {
  return (
    <li className="xs-step" data-state={state} aria-current={state === 'now' ? 'step' : undefined}>
      <span className="xs-step-no" aria-hidden="true">
        {no}
      </span>
      <div className="xs-step-head">
        <div className="xs-step-title">
          <h2 className="xs-h-section xs-page-section">
            {title}
            {count && <span className="xs-muted">{count}</span>}
            {state === 'done' && <span className="xs-sr">{zh ? '，已完成' : ', done'}</span>}
          </h2>
          {note && <p className="xs-step-note">{note}</p>}
        </div>
        {side && <div className="xs-step-side">{side}</div>}
      </div>
      {children && <div className={wide ? 'xs-step-body is-wide' : 'xs-step-body'}>{children}</div>}
    </li>
  );
}

/** 点了以后怎么样了。 */
function Said({ at, job, now, phone, zh, onLog }: Common & { at: Job['at'] }) {
  if (!job || job.at !== at) return null;
  const path = phone.result.match(/：\s*([A-Za-z]:[\\/][^\n]+)/)?.[1] ?? '';
  // 选文件的那两项拿不到做成了没有，看有没有报错。
  if (job.ok === false || (job.ok === undefined && !phone.busy && phone.error)) {
    if (!phone.error) return null;
    return (
      <div className="xs-note xs-phone-failed" role="alert">
        <p>
          <strong>{(FAILED[job.what] ?? FAILED.check)[zh ? 0 : 1]}</strong> {phone.error}
        </p>
        <div className="xs-phone-actions">
          {phone.result ? (
            <span>{zh ? `诊断记录已保存${path ? `到 ${path}` : ''}` : `Log saved${path ? ` to ${path}` : ''}`}</span>
          ) : (
            <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" onClick={onLog}>
              {zh ? '保存诊断记录' : 'Save a diagnostic log'}
            </button>
          )}
          <button type="button" className="xs-btn xs-btn--quiet xs-btn--sm" onClick={phone.dismissError}>
            {zh ? '知道了' : 'Dismiss'}
          </button>
        </div>
      </div>
    );
  }
  let text = '';
  if (phone.busy) text = job.slow ? phone.busy : '';
  else if (job.what === 'look') text = phone.status && !phone.device ? (zh ? '已重新查找，没有发现可用的手机。' : 'Looked again; no usable phone was found.') : '';
  else if (job.what === 'check') text = job.before === now ? (zh ? '已重新检查，没有变化。' : 'Checked again; nothing has changed.') : zh ? '已重新检查。' : 'Checked again.';
  else if (phone.result) text = `${job.done ?? ''}${path && job.what === 'install' ? (zh ? `原来的文件备份在 ${path}` : ` The original file is kept at ${path}`) : ''}`;
  return text ? (
    <p className="xs-phone-said" role="status">
      {text}
    </p>
  ) : null;
}

/** 点了会换成“正在……”的按钮。正在做的那个照常显示，别的变淡。 */
function WorkingButton({
  job,
  busy,
  what,
  words,
  className,
  locked,
  submit = false,
  onClick,
}: {
  job: Job | null;
  busy: string;
  what: string;
  words: [string, string];
  className: string;
  locked: boolean;
  submit?: boolean;
  onClick?: () => void;
}) {
  const working = job?.what === what && Boolean(busy);
  return (
    <button
      type={submit ? 'submit' : 'button'}
      className={className}
      aria-disabled={locked || undefined}
      aria-busy={working || undefined}
      onClick={() => {
        if (!locked) onClick?.();
      }}
    >
      <Swap words={words} now={words[working ? 1 : 0]} />
    </button>
  );
}

function CheckAgain({ at, main = false, small = false, job, phone, locked, zh, check }: Common & { at: 'core' | 'mods'; main?: boolean; small?: boolean }) {
  return (
    <WorkingButton
      job={job?.at === at ? job : null}
      busy={phone.busy}
      what="check"
      words={zh ? ['重新检查', '正在检查…'] : ['Check again', 'Checking…']}
      className={`xs-btn ${main ? 'xs-btn--primary' : 'xs-btn--outline'}${small ? ' xs-btn--sm' : ''}`}
      locked={locked}
      onClick={() => check(at)}
    />
  );
}

/** 第一步：缺工具就先下载，没连上就说怎么连，连上了收成一行。 */
function LinkStep(common: Common) {
  const { phone, job, locked, zh, begin, act } = common;
  const { status, device, busy } = phone;
  const [open, setOpen] = useState(false);
  const title = zh ? '连接手机' : 'Connect a phone';
  const said = <Said {...common} at="link" />;

  if (!status) {
    return (
      <Step no={1} state="now" title={title} zh={zh} note={busy ? (zh ? '正在查找…' : 'Looking…') : undefined}>
        {!busy && (
          <>
            {phone.error && <p className="xs-phone-text">{phone.error}</p>}
            <div className="xs-phone-actions">
              <button type="button" className="xs-btn xs-btn--primary" onClick={() => void phone.refresh()}>
                {zh ? '重试' : 'Try again'}
              </button>
            </div>
          </>
        )}
      </Step>
    );
  }

  if (!status.available) {
    return (
      <Step no={1} state="now" title={title} zh={zh}>
        <p className="xs-phone-text">
          {zh
            ? '电脑要通过 ADB 工具与手机通信。星枢可以代为下载，存放在自己的文件夹中；如果电脑上已有，也可以直接指定。'
            : 'This computer talks to the phone through a tool called ADB. XingShu can download a copy into its own folder, or you can point it at one you already have.'}
        </p>
        <div className="xs-phone-actions">
          <WorkingButton
            job={job}
            busy={busy}
            what="download-adb"
            words={zh ? ['下载 ADB 工具', '正在下载…'] : ['Download ADB', 'Downloading…']}
            className="xs-btn xs-btn--primary"
            locked={locked}
            onClick={() => void act({ at: 'link', what: 'download-adb', done: zh ? 'ADB 工具已就绪。' : 'ADB is ready.' }, zh ? '正在下载 ADB 工具…' : 'Downloading ADB…')}
          />
          <WorkingButton
            job={job}
            busy={busy}
            what="set-adb-path"
            words={zh ? ['使用电脑上的 adb.exe', '正在确认…'] : ['Use adb.exe on this computer', 'Checking…']}
            className="xs-btn xs-btn--outline"
            locked={locked}
            onClick={() => {
              begin({ at: 'link', what: 'set-adb-path', done: zh ? '已使用所选的 adb.exe。' : 'Using this adb.exe.' });
              void phone.pickAdb();
            }}
          />
        </div>
        {said}
      </Step>
    );
  }

  if (!device) {
    return (
      <Step no={1} state="now" title={title} zh={zh}>
        {status.devices.length > 0 && (
          <ul className="xs-phone-seen">
            {status.devices.map((item) => (
              <li key={item.serial}>
                <strong>{item.model || item.serial}</strong>
                <span>{deviceStateText(item.state, zh)}</span>
              </li>
            ))}
          </ul>
        )}
        <Ways {...common} main onLinked={() => setOpen(false)} said={said} />
      </Step>
    );
  }

  const label = device.model || device.serial;
  return (
    <Step
      no={1}
      state="done"
      title={title}
      zh={zh}
      note={status.devices.length > 1 ? undefined : zh ? `${label}，已连接` : `${label}, connected`}
      side={
        <>
          {status.devices.length > 1 && (
            <select
              className="xs-select xs-phone-select"
              aria-label={zh ? '选择手机' : 'Choose a phone'}
              value={phone.serial}
              disabled={locked}
              onChange={(event) => {
                begin(null);
                phone.selectDevice(event.target.value);
              }}
            >
              {status.devices.map((item) => (
                <option key={item.serial} value={item.serial} disabled={item.state !== 'device'}>
                  {`${item.model || item.serial}${zh ? '，' : ', '}${deviceStateText(item.state, zh)}`}
                </option>
              ))}
            </select>
          )}
          <button type="button" className="xs-btn xs-btn--quiet" aria-expanded={open} onClick={() => setOpen(!open)}>
            <Swap words={zh ? ['连接其他手机', '收起'] : ['Connect another', 'Hide']} now={open ? (zh ? '收起' : 'Hide') : zh ? '连接其他手机' : 'Connect another'} />
          </button>
        </>
      }
    >
      {open ? <Ways {...common} main={false} onLinked={() => setOpen(false)} said={said} /> : said}
    </Step>
  );
}

/** 怎么连：数据线或 Wi-Fi，选一种，下面只写这一种的做法。 */
function Ways({
  main,
  onLinked,
  said,
  ...common
}: Common & {
  /** 现在最该做的就是连手机，按钮用实心的。 */
  main: boolean;
  onLinked: () => void;
  said: ReactNode;
}) {
  const { phone, job, locked, zh, begin, act } = common;
  const [way, setWay] = useState<'usb' | 'wifi'>('usb');
  const [pairAt, setPairAt] = useState('');
  const [code, setCode] = useState('');
  const [address, setAddress] = useState('');
  const addressBox = useRef<HTMLInputElement>(null);
  const kind = main ? 'xs-btn xs-btn--primary' : 'xs-btn xs-btn--outline';
  // 线接好了、调试也开了，只差在手机上点“允许”，前面几样不用再说。
  const asked = phone.status?.devices.some((item) => item.state === 'unauthorized');

  const pair = async (event: FormEvent) => {
    event.preventDefault();
    if (locked) return;
    const done = zh ? '配对成功。请填写连接地址，再点击“连接手机”。' : 'Paired. Now fill in the connection address and click Connect.';
    if (await act({ at: 'link', what: 'pair', done }, zh ? '正在与手机配对…' : 'Pairing with the phone…', { address: pairAt.trim(), pairingCode: code.trim() })) {
      setCode('');
      addressBox.current?.focus();
    }
  };
  const connect = async (event: FormEvent) => {
    event.preventDefault();
    if (locked) return;
    if (await act({ at: 'link', what: 'connect' }, zh ? '正在连接手机…' : 'Connecting to the phone…', { address: address.trim() })) onLinked();
  };

  return (
    <>
      <Choice<'usb' | 'wifi'>
        label={zh ? '连接方式' : 'How to connect'}
        value={way}
        onChange={setWay}
        options={[
          ['usb', zh ? '数据线' : 'Cable'],
          ['wifi', 'Wi-Fi'],
        ]}
      />
      {way === 'usb' ? (
        <>
          {asked ? (
            <p className="xs-phone-text">
              {zh
                ? '请解锁手机，在弹出的询问中点击“允许”，然后重新查找。没有看到询问时，请重新插拔数据线。'
                : 'Unlock the phone, tap Allow when it asks, then look again. If it does not ask, unplug the cable and plug it in again.'}
            </p>
          ) : (
            <ul className="xs-phone-how">
              <li>{zh ? '用数据线将手机连接到这台电脑。' : 'Connect the phone to this computer with a cable.'}</li>
              <li>{zh ? '在手机的“开发者选项”中打开“USB 调试”。' : 'Turn on USB debugging in Developer options on the phone.'}</li>
              <li>{zh ? '手机弹出询问时，点击“允许”。' : 'Tap Allow when the phone asks.'}</li>
            </ul>
          )}
          <div className="xs-phone-actions">
            <WorkingButton
              job={job}
              busy={phone.busy}
              what="look"
              words={zh ? ['重新查找手机', '正在查找…'] : ['Look again', 'Looking…']}
              className={kind}
              locked={locked}
              onClick={() => {
                begin({ at: 'link', what: 'look' });
                void phone.refresh();
              }}
            />
          </div>
        </>
      ) : (
        <>
          <p className="xs-phone-text">
            {zh
              ? '手机和电脑连接同一个 Wi-Fi，在手机的“开发者选项”中打开“无线调试”。首次连接要先配对，之后可直接连接。'
              : 'Put the phone and this computer on the same Wi-Fi and turn on Wireless debugging in Developer options. Pair once; after that, just connect.'}
          </p>
          <form className="xs-phone-form" onSubmit={pair}>
            <label>
              <span>{zh ? '配对地址' : 'Pairing address'}</span>
              <input className="xs-input" value={pairAt} onChange={(event) => setPairAt(event.target.value)} placeholder="192.168.1.8:37123" autoComplete="off" spellCheck={false} required />
            </label>
            <label className="xs-phone-code">
              <span>{zh ? '6 位配对码' : '6-digit code'}</span>
              <input className="xs-input" value={code} onChange={(event) => setCode(event.target.value)} inputMode="numeric" maxLength={6} autoComplete="off" required />
            </label>
            <WorkingButton job={job} busy={phone.busy} what="pair" words={zh ? ['配对', '正在配对…'] : ['Pair', 'Pairing…']} className="xs-btn xs-btn--outline" locked={locked} submit />
            <p>{zh ? '在手机上点击“使用配对码配对设备”，填写弹窗中显示的地址和配对码。' : 'Tap “Pair device with pairing code” on the phone and copy the address and code it shows.'}</p>
          </form>
          <form className="xs-phone-form" onSubmit={connect}>
            <label>
              <span>{zh ? '连接地址' : 'Connection address'}</span>
              <input
                ref={addressBox}
                className="xs-input"
                value={address}
                onChange={(event) => setAddress(event.target.value)}
                placeholder="192.168.1.8:35001"
                autoComplete="off"
                spellCheck={false}
                required
              />
            </label>
            <WorkingButton job={job} busy={phone.busy} what="connect" words={zh ? ['连接手机', '正在连接…'] : ['Connect', 'Connecting…']} className={kind} locked={locked} submit />
            <p>{zh ? '填写“无线调试”页面顶部的 IP 地址和端口。模拟器的地址也填在这里。' : 'Use the IP address and port at the top of the Wireless debugging page. Emulators go here too.'}</p>
          </form>
        </>
      )}
      {said}
      <details className="xs-fold">
        <summary>{zh ? '找不到“开发者选项”' : 'Where are Developer options?'}</summary>
        <p className="xs-phone-text">
          {zh
            ? '在手机的“设置”中打开“关于手机”，连续点击“版本号”7 次，之后“开发者选项”会出现在设置里。不同品牌的手机，名称和位置略有不同。'
            : 'Open About phone in Settings and tap the build number seven times. Developer options then appears in Settings. Names and places differ a little between brands.'}
        </p>
        <p className="xs-phone-text">
          {zh
            ? '华为 / 鸿蒙手机（HarmonyOS 2–4）：请在“关于手机”连续点击“HarmonyOS 版本”7 次，并同时打开“USB 调试”与“仅充电模式下允许 ADB 调试”。纯血鸿蒙 5 / NEXT（卓易通）不支持 ADB 连接，请在手机端星枢打开“鸿蒙引导”一键导出手动安装包，通过系统“文件管理”替换至“兼容应用数据”目录。'
            : 'Huawei / HarmonyOS 2–4: tap “HarmonyOS version” seven times in About phone, and enable both “USB debugging” and “Allow ADB debugging in charge only mode”. HarmonyOS 5 / NEXT (Zhuoyitong) does not expose ADB; open the HarmonyOS guide in the phone launcher to export the manual bundle and copy it with the system File Manager.'}
        </p>
      </details>
    </>
  );
}

/** 第二步：检查出来是什么情况，接下来点哪个按钮。装好了收成一行。 */
function CoreStep({ found, state, body, running, ...common }: Common & { found: PhoneInspection | null; state: string; body: string; running: boolean }) {
  const { phone, job, locked, zh, begin, act } = common;
  const { busy } = phone;
  const title = zh ? '安装星枢' : 'Install XingShu';
  const said = <Said {...common} at="core" />;

  if (!phone.ready) {
    return <Step no={2} state="later" title={title} zh={zh} note={zh ? '星枢会安装到手机上的游戏里，安装前先在电脑上备份原版。' : 'XingShu goes into the game on the phone; the original is backed up on this computer first.'} />;
  }
  if (!found) {
    const checking = Boolean(busy) || phone.inspecting;
    return (
      <Step no={2} state="now" title={title} zh={zh} note={checking ? (zh ? '正在检查手机上的游戏…' : 'Checking the game on the phone…') : undefined}>
        {!checking && (
          <>
            <p className="xs-phone-text">{phone.error || (zh ? '请确认手机仍然连接，然后重新检查。' : 'Make sure the phone is still connected, then check again.')}</p>
            <div className="xs-phone-actions">
              <CheckAgain {...common} at="core" main />
            </div>
          </>
        )}
      </Step>
    );
  }

  const channel = found.channels.length > 1 && (
    <label className="xs-phone-channel">
      <span>{zh ? '渠道' : 'Channel'}</span>
      <select
        className="xs-select xs-phone-select"
        aria-label={zh ? '选择游戏渠道' : 'Choose the game channel'}
        value={phone.pkg || found.selectedPackage}
        disabled={locked}
        onChange={(event) => {
          begin(null);
          phone.selectChannel(event.target.value);
        }}
      >
        {found.channels.map((item) => (
          <option key={item.packageName} value={item.packageName}>
            {channelText(item, zh)}
          </option>
        ))}
      </select>
    </label>
  );
  const only = found.channels.length === 1 ? channelText(found.channels[0], zh) : '';
  const restore = (
    <ConfirmButton
      // 点第一下以后换了手机或渠道，要重新点两下。
      key={`${phone.serial}:${phone.pkg}`}
      label={zh ? '卸载星枢' : 'Remove XingShu'}
      confirmLabel={zh ? '再次点击卸载' : 'Click again'}
      className="xs-btn xs-btn--quiet"
      steady
      disabled={locked || running}
      onConfirm={() =>
        void act(
          { at: 'core', what: 'restore', slow: true, done: zh ? '手机上的游戏已还原为原版。' : 'The game on the phone is back to the original.' },
          zh ? '正在将手机上的游戏还原为原版，请不要断开手机…' : 'Restoring the original game. Keep the phone connected…',
        )
      }
    />
  );

  if (state === 'installed') {
    const version = shortVersion(found.installedVersion);
    return (
      <Step
        no={2}
        state="done"
        title={title}
        zh={zh}
        note={[zh ? `已安装 ${version}` : `${version} installed`, only].filter(Boolean).join(zh ? '，' : ', ')}
        side={
          <>
            {channel}
            {!running && <CheckAgain {...common} at="core" />}
            {restore}
          </>
        }
      >
        {said}
      </Step>
    );
  }

  const update = state === 'upgrade';
  const install = update || state === 'vanilla' || state === 'conflict';
  const label = update
    ? zh ? `更新到 ${shortVersion(found.targetVersion)}` : `Update to ${shortVersion(found.targetVersion)}`
    : state === 'conflict'
      ? zh ? '备份后安装星枢' : 'Back up, then install'
      : zh ? '为游戏安装星枢' : 'Install XingShu';
  const doing = update
    ? zh ? '正在更新手机上的星枢，请不要断开手机…' : 'Updating XingShu on the phone. Keep it connected…'
    : zh ? '正在为手机上的游戏安装星枢，请不要断开手机…' : 'Installing XingShu into the game on the phone. Keep it connected…';
  return (
    <Step no={2} state="now" title={title} zh={zh} note={only || undefined} side={channel}>
      <p className="xs-phone-text">{running ? (zh ? '在手机上退出游戏后，重新检查即可继续。' : 'Quit the game on the phone, then check again to go on.') : body}</p>
      <div className="xs-phone-actions">
        {install && !running && (
          <WorkingButton
            job={job}
            busy={busy}
            what="install"
            words={[label, update ? (zh ? '正在更新…' : 'Updating…') : zh ? '正在安装…' : 'Installing…']}
            className="xs-btn xs-btn--primary"
            locked={locked}
            // 有冲突时，上面已经说清会先备份再覆盖，点下去就是同意。
            onClick={() =>
              void act(
                { at: 'core', what: 'install', slow: true, done: update ? (zh ? '更新完成。' : 'Updated.') : zh ? '安装完成。' : 'Installed.' },
                doing,
                { replaceConflicts: state === 'conflict' },
              )
            }
          />
        )}
        <CheckAgain {...common} at="core" main={!install || running} />
        {update && restore}
      </div>
      {said}
    </Step>
  );
}

interface Flips {
  on: (id: string) => boolean;
  /** 还有几个没写到手机上。 */
  left: number;
  flip: (id: string) => void;
}

/**
 * 切一个开关，写到手机上要好几秒。页面上先翻过去，后台按先后一个一个写，不用等写完再点下一个。
 * 有一个没写成，后面的也不写了，全部退回手机上实际的样子。
 */
function useFlips(active: Set<string>, write: (id: string, enable: boolean) => Promise<boolean>): Flips {
  const [wants, setWants] = useState<Map<string, boolean>>(() => new Map());
  const line = useRef(new Map<string, boolean>());
  const writing = useRef('');
  const show = () => setWants(new Map(line.current));

  const work = async () => {
    if (writing.current) return;
    while (line.current.size > 0) {
      const [id, enable] = [...line.current][0];
      writing.current = id;
      if (!(await write(id, enable))) line.current.clear();
      // 写的时候又点了一次的，留着再写一遍。
      else if (line.current.get(id) === enable) line.current.delete(id);
      show();
    }
    writing.current = '';
  };

  return {
    on: (id) => wants.get(id) ?? active.has(id),
    left: wants.size,
    flip: (id) => {
      const enable = !(line.current.get(id) ?? active.has(id));
      // 还没轮到就又点回去的，不用写了。
      if (writing.current !== id && enable === active.has(id)) line.current.delete(id);
      else line.current.set(id, enable);
      show();
      void work();
    },
  };
}

/** 第三步：手机上启用哪些功能。和模组页一样按四类排，点一下就切换。 */
function ModsStep({ found, state, running, flips, ...common }: Common & { found: PhoneInspection | null; state: string; running: boolean; flips: Flips }) {
  const { phone, job, locked, zh, act } = common;
  const [query, setQuery] = useState('');
  const [stop, setStop] = useState('');
  const box = useRef<HTMLDivElement>(null);
  const groups = useMemo(() => {
    const text = query.trim().toLowerCase();
    const shown = text ? MODULES.filter((item) => `${item.name} ${item.description}`.toLowerCase().includes(text)) : MODULES;
    return modGroups(zh)
      .map((group) => ({ ...group, items: shown.filter((item) => getLauncherModuleMeta(item.id).group === group.id) }))
      .filter((group) => group.items.length > 0);
  }, [query, zh]);
  const saving = useLasting(flips.left > 0, 400);

  const title = zh ? '启用功能' : 'Turn features on';
  // 没有网络时问不到星枢是不是最新的，但手机上启用过功能，说明装过，开关照样能改。
  const usable = state === 'installed' || state === 'upgrade' || (state === 'unverified' && Boolean(found?.activeModules.length));
  if (!usable) {
    return (
      <Step no={3} state="later" title={title} zh={zh} note={zh ? `安装星枢后，可在这里启用或停用 ${MODULES.length} 个功能。` : `Once XingShu is in the game, ${MODULES.length} features can be switched here.`} />
    );
  }

  const count = MODULES.filter((item) => flips.on(item.id)).length;
  const why = running
    ? zh ? '游戏正在手机上运行，退出后才能更改' : 'The game is running on the phone. Quit it to change this'
    : locked && flips.left === 0
      ? zh ? '正在读写手机，请稍候' : 'The phone is busy. One moment'
      : '';
  const first = groups[0]?.items[0]?.id ?? '';
  const current = groups.some((group) => group.items.some((item) => item.id === stop)) ? stop : first;
  const setAll = (enable: boolean) =>
    void act(
      {
        at: 'mods',
        what: 'set-module',
        done: enable
          ? zh ? '已启用全部功能，下次打开游戏时生效。' : 'Every feature is on from the next time the game opens.'
          : zh ? '已停用全部功能，下次打开游戏时生效。' : 'Every feature is off from the next time the game opens.',
      },
      enable ? (zh ? '正在启用全部功能…' : 'Turning every feature on…') : zh ? '正在停用全部功能…' : 'Turning every feature off…',
      { moduleId: 'all', enable },
    );
  const mine = job?.at === 'mods' ? job : null;
  const note = running
    ? zh ? '退出手机上的游戏后才能更改。' : 'Quit the game on the phone to change these.'
    : phone.busy && mine?.what === 'set-module' && (saving || flips.left === 0)
      ? flips.left > 1
        ? zh ? `正在保存到手机，还有 ${flips.left} 项…` : `Saving to the phone, ${flips.left} to go…`
        : phone.busy
      : mine?.done && mine.ok && !phone.busy
        ? mine.done
        : zh ? '更改后，下次在手机上打开游戏时生效。' : 'Changes apply the next time the game opens on the phone.';

  return (
    <Step
      no={3}
      state={state === 'installed' ? 'now' : 'later'}
      title={title}
      count={`${count} / ${MODULES.length}`}
      note={<span role="status">{note}</span>}
      wide
      zh={zh}
      side={
        <>
          <SearchBox
            value={query}
            label={zh ? '搜索功能' : 'Search features'}
            hint={zh ? '搜索功能' : 'Find a feature'}
            onChange={setQuery}
            onInto={() => box.current?.querySelector<HTMLElement>('[data-mod]')?.focus()}
          />
          <ConfirmButton
            key={`on:${phone.serial}:${phone.pkg}`}
            label={zh ? '全部启用' : 'All on'}
            confirmLabel={zh ? '再次点击启用' : 'Click again'}
            className="xs-btn xs-btn--outline"
            steady
            disabled={locked || running || count === MODULES.length}
            onConfirm={() => setAll(true)}
          />
          <ConfirmButton
            key={`off:${phone.serial}:${phone.pkg}`}
            label={zh ? '全部停用' : 'All off'}
            confirmLabel={zh ? '再次点击停用' : 'Click again'}
            className="xs-btn xs-btn--quiet"
            steady
            disabled={locked || running || count === 0}
            onConfirm={() => setAll(false)}
          />
        </>
      }
    >
      {running && state === 'installed' && (
        <div className="xs-note xs-phone-hold">
          <p role="status">
            {mine?.what === 'check' && mine.ok && !phone.busy
              ? zh ? '游戏仍在手机上运行。退出游戏后，再重新检查。' : 'The game is still running on the phone. Quit it, then check again.'
              : zh ? '游戏正在手机上运行。退出游戏后重新检查，即可更改功能。' : 'The game is running on the phone. Quit it and check again to change features.'}
          </p>
          <CheckAgain {...common} at="mods" main small />
        </div>
      )}
      {groups.length === 0 ? (
        <p className="xs-phone-text">{zh ? '没有匹配的功能。' : 'No feature matches.'}</p>
      ) : (
        <div className="xs-mm-cols xs-phone-cols" ref={box} onKeyDown={rowKeys(box, setStop)}>
          {groups.map((group) => (
            <section className="xs-mm-group" key={group.id} aria-label={group.label}>
              <h2>
                {group.label}
                <span>
                  {group.items.filter((item) => flips.on(item.id)).length} / {group.items.length}
                </span>
              </h2>
              <ul>
                {group.items.map((item) => (
                  <FlipRow
                    key={item.id}
                    id={item.id}
                    name={item.name}
                    hint={shortBrief({ id: `xingshu.launcher.${item.id}`, brief: item.description }, zh)}
                    on={flips.on(item.id)}
                    why={why}
                    stop={current === item.id}
                    onStop={setStop}
                    onFlip={flips.flip}
                  />
                ))}
              </ul>
            </section>
          ))}
        </div>
      )}
      {/* 没做成时要让人看见，清单滚到哪里都贴在下边。 */}
      {mine && phone.error && (
        <div className="xs-phone-stay">
          <Said {...common} at="mods" />
        </div>
      )}
    </Step>
  );
}

/** 手机上的星枢 App：装了以后就不用再连电脑。装不装都不影响左边三步。 */
function PhoneApp({ found, ...common }: Common & { found: PhoneInspection | null }) {
  const { phone, job, locked, zh, begin, act } = common;
  const { status, busy } = phone;
  if (!status) return null;
  const installed = Boolean(found?.helperInstalled);
  const canUpdate = Boolean(installed && status.apkVersion && found?.helperVersion && found.helperVersion !== status.apkVersion);
  const fresh = status.apkVersion ? [`v${status.apkVersion}`, status.apkSize ? formatBytes(status.apkSize) : ''].filter(Boolean).join(zh ? '，' : ', ') : '';
  const state = !status.phoneHelperAvailable
    ? zh ? '目前无法获取安装包，可使用电脑上的 APK 文件安装。' : 'The package cannot be fetched right now; you can install from an APK file on this computer.'
    : !found
      ? ''
      : canUpdate
        ? zh ? `手机上是 v${found.helperVersion}，可以更新到 ${fresh}。` : `The phone has v${found.helperVersion}; ${fresh} is available.`
        : installed
          ? found.helperVersion
            ? zh ? `手机上已安装 v${found.helperVersion}。` : `v${found.helperVersion} is on the phone.`
            : zh ? '手机上已安装。' : 'Already on the phone.'
          : fresh
            ? zh ? `最新版本 ${fresh}。` : `Latest: ${fresh}.`
            : '';
  const label = canUpdate ? (zh ? '更新手机版' : 'Update the app') : installed ? (zh ? '重新安装' : 'Install again') : zh ? '安装到手机' : 'Install on the phone';
  const working = zh ? '正在安装…' : 'Installing…';
  const done = zh ? '安装完成，可在手机桌面上打开“星枢启动器”。' : 'Installed. Open XingShu from the phone’s home screen.';
  return (
    <aside className="xs-page-side xs-card xs-phone-app" aria-labelledby="xs-phone-app">
      <h2 className="xs-h-section xs-page-section" id="xs-phone-app">
        {zh ? '星枢手机版' : 'XingShu for Android'}
        <span className="xs-tag xs-tag--plain">{zh ? '可选' : 'Optional'}</span>
      </h2>
      <p>{zh ? '安装后，可直接在手机上管理功能、工坊模组和背景，无需再连接电脑。' : 'With it installed, features, workshop mods and backgrounds can be managed on the phone itself, without this computer.'}</p>
      {state && <p className="xs-muted xs-small">{state}</p>}
      <div className="xs-phone-actions">
        {status.phoneHelperAvailable && (
          <WorkingButton
            job={job}
            busy={busy}
            what="install-apk"
            words={[label, working]}
            className="xs-btn xs-btn--outline"
            locked={locked}
            onClick={() => void act({ at: 'app', what: 'install-apk', slow: true, done }, zh ? '正在下载并安装到手机，请不要断开手机…' : 'Downloading and installing. Keep the phone connected…')}
          />
        )}
        <WorkingButton
          job={job}
          busy={busy}
          what="install-local-apk"
          words={[zh ? '使用电脑上的 APK 文件' : 'Use an APK file on this computer', working]}
          className={status.phoneHelperAvailable ? 'xs-link' : 'xs-btn xs-btn--outline'}
          locked={locked}
          onClick={() => {
            begin({ at: 'app', what: 'install-local-apk', slow: true, done });
            void phone.pickApk();
          }}
        />
      </div>
      <Said {...common} at="app" />
    </aside>
  );
}
