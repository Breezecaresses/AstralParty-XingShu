import { useCallback, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../../shared/api/tauri';
import { isTauriRuntime } from '../../../shared/runtime';
import type { BridgeConnectionState, BridgeLogEntry } from '../../../shared/types';
import { ConfirmButton } from '../account/parts';
import { Swap } from '../controls';
import { errorText } from '../errorText';
import { useLaunch, useWatchGame } from '../launchController';
import { LaunchHere } from '../LaunchKey';
import { useLaunchNotes } from '../launchNotes';
import { pluginBlocks } from '../pluginIssue';
import './tools.css';

function clock(timestamp: number, millis = false): string {
  const date = new Date(timestamp);
  const time = date.toTimeString().split(' ')[0];
  return millis ? `${time}.${String(date.getMilliseconds()).padStart(3, '0')}` : time;
}

function ago(timestamp: number, zh: boolean): string {
  const seconds = Math.max(0, Math.floor((Date.now() - timestamp) / 1000));
  if (seconds < 5) return zh ? '刚刚' : 'just now';
  if (seconds < 60) return zh ? `${seconds} 秒前` : `${seconds}s ago`;
  return zh ? `${Math.floor(seconds / 60)} 分钟前` : `${Math.floor(seconds / 60)}m ago`;
}

function pretty(raw: string): string {
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return raw;
  }
}

function requestId(entry: BridgeLogEntry): string {
  try {
    return String((JSON.parse(entry.rawJson) as { requestId?: unknown }).requestId ?? '');
  } catch {
    return '';
  }
}

/** 游戏用了多少毫秒回应最后一条测试消息，还没回应是 null。一发一收两条用的是同一个编号。 */
function answerTime(messages: BridgeLogEntry[]): number | null {
  const tests = messages.filter((entry) => entry.messageType === 'TEST_EVENT');
  const sent = tests.filter((entry) => entry.direction === 'OUT').pop();
  const id = sent && requestId(sent);
  const answer = id ? tests.find((entry) => entry.direction === 'IN' && requestId(entry) === id) : undefined;
  return sent && answer ? Math.max(0, answer.timestamp - sent.timestamp) : null;
}

const DIRECTION: Record<BridgeLogEntry['direction'], [string, string]> = {
  IN: ['来自游戏', 'From game'],
  OUT: ['发往游戏', 'To game'],
  SYS: ['连接', 'Link'],
};

function Fact({ name, aside, children }: { name: string; aside?: ReactNode; children: ReactNode }) {
  return (
    <div className="xs-sheet-row" data-text="true">
      <dt className="xs-sheet-name">{name}</dt>
      <dd className="xs-sheet-body">
        {children}
        {aside && <span className="xs-sheet-note">{aside}</span>}
      </dd>
    </div>
  );
}

/** 连接的地址，点一下复制。 */
function Address({ value, zh }: { value: string; zh: boolean }) {
  const words = zh ? ['复制', '已复制', '未能复制'] : ['Copy', 'Copied', 'Not copied'];
  const [now, setNow] = useState(0);
  const timer = useRef(0);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const say = (next: number) => {
    setNow(next);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setNow(0), 1800);
  };
  return (
    <>
      <code>{value}</code>
      <button
        type="button"
        className="xs-btn xs-btn--quiet xs-btn--sm"
        aria-label={now ? undefined : zh ? '复制地址' : 'Copy address'}
        onClick={() => {
          navigator.clipboard.writeText(value).then(
            () => say(1),
            () => say(2),
          );
        }}
      >
        <Swap words={words} now={words[now]} />
      </button>
    </>
  );
}

/** 连接的两头现在是什么样。没连上时只剩“连接方式”和“收发统计”，别的都要游戏报上来才知道。 */
function LinkFacts({ status, zh }: { status: BridgeConnectionState; zh: boolean }) {
  const connected = status.runtimeConnected;
  // 没连上时两种方式都在等，游戏里的插件用的是 TCP。
  const tcp = connected ? status.activeTransport === 'LOOPBACK_TCP' || Boolean(status.tcpConnected) : Boolean(status.tcpAddr) || !status.namedPipe;
  const address = (tcp ? status.tcpAddr : status.namedPipe) || '';
  const unknown = <span className="xs-sheet-note">{zh ? '尚未获取' : 'Not known yet'}</span>;
  return (
    <dl className="xs-sheet">
      <Fact name={zh ? '连接方式' : 'Transport'}>
        {tcp ? (zh ? '本机 TCP' : 'Local TCP') : zh ? '本机命名管道' : 'Local named pipe'}
        {address && <Address value={address} zh={zh} />}
      </Fact>
      {connected && (
        <>
          <Fact name={zh ? '延迟' : 'Latency'} aside={status.lastHeartbeatTimestamp ? (zh ? `上次心跳：${ago(status.lastHeartbeatTimestamp, zh)}` : `last heartbeat ${ago(status.lastHeartbeatTimestamp, zh)}`) : undefined}>
            {status.lastHeartbeatLatencyMs != null ? (zh ? `${status.lastHeartbeatLatencyMs} 毫秒` : `${status.lastHeartbeatLatencyMs} ms`) : unknown}
          </Fact>
          <Fact name={zh ? '游戏进程' : 'Game process'}>{status.gamePid ? `PID ${status.gamePid}` : unknown}</Fact>
          <Fact name={zh ? '游戏版本' : 'Game version'}>{status.gameVersion || unknown}</Fact>
          <Fact name={zh ? '星枢插件' : 'XingShu plugin'} aside={zh ? `协议 ${status.protocolVersion}` : `protocol ${status.protocolVersion}`}>
            {status.runtimeVersion || unknown}
          </Fact>
        </>
      )}
      <Fact name={zh ? '收发统计' : 'Traffic'} aside={connected && status.connectedAt ? (zh ? `${clock(status.connectedAt)} 建立连接` : `connected at ${clock(status.connectedAt)}`) : undefined}>
        {zh ? `收到 ${status.totalMessagesReceived} 条，发出 ${status.totalMessagesSent} 条` : `${status.totalMessagesReceived} received, ${status.totalMessagesSent} sent`}
      </Fact>
    </dl>
  );
}

/** 一条消息：平时一行，点开看原文。收发的那些，说明里只是把类型又写了一遍，只有连接方面的才列出来。 */
function Message({ entry, open, onOpen, zh }: { entry: BridgeLogEntry; open: boolean; onOpen: () => void; zh: boolean }) {
  const said = entry.direction === 'SYS' ? entry.summary : '';
  return (
    <li>
      <button type="button" className="xs-tool-log-row" aria-expanded={open} onClick={onOpen}>
        <time>{clock(entry.timestamp, true)}</time>
        <span className="xs-tag xs-tag--plain">{DIRECTION[entry.direction]?.[zh ? 0 : 1] ?? entry.direction}</span>
        <code>{entry.messageType}</code>
      </button>
      {open && <pre className="xs-tool-code">{entry.rawJson ? pretty(entry.rawJson) : said || (zh ? '这条消息不含内容。' : 'This message had no body.')}</pre>}
    </li>
  );
}

/**
 * 星枢网桥：启动器和游戏里的星枢插件之间那条本机连接。
 * 玩家来这里只想知道“连上没有”；排查问题的人还要看收发了什么、发一条测试消息。
 */
export function BridgePage() {
  const launch = useLaunch();
  useWatchGame();
  const { zh } = launch;
  const desktop = isTauriRuntime();
  /** undefined 是还没读到，null 是没读成。 */
  const [status, setStatus] = useState<BridgeConnectionState | null | undefined>(undefined);
  const [live, setLive] = useState(true);
  const [retrying, setRetrying] = useState(false);
  const [message, setMessage] = useState(zh ? '来自星枢启动器的测试消息' : 'Test message from the XingShu launcher');
  const [sending, setSending] = useState(false);
  const [test, setTest] = useState<{ text: string; bad: boolean } | null>(null);
  const [open, setOpen] = useState('');
  const liveSwitch = useRef<HTMLButtonElement>(null);

  const load = useCallback(async () => {
    const next = await api.getBridgeStatus();
    // 偶尔一次没读到，先留着上一次的。
    setStatus((previous) => next ?? previous ?? null);
    return next;
  }, []);

  useEffect(() => {
    void load();
    if (!live) return;
    const timer = window.setInterval(() => void load(), 1500);
    return () => window.clearInterval(timer);
  }, [live, load]);

  const messages = status?.recentMessages ?? [];
  const connected = Boolean(status?.runtimeConnected);
  // 连接的另一头是游戏里的星枢插件：插件没装上，启动游戏也连不上。
  const issue = launch.blocker;
  const running = launch.action === 'running' && !launch.busy;
  const startedWithout = running && launch.disk?.state === 'installable';
  // 另一个程序占着端口时，星枢收不到连接，后台每隔几秒会自己再试。
  const deaf = Boolean(status) && !status?.isRunning;
  const notes = useLaunchNotes();
  const failed = running || launch.busy || launch.conflict ? null : notes.error;
  // 插件只差文件认不认得、或者差进一次大厅的，启动游戏还有用；其余的启动了也连不上，或者会被拦下。
  const launchHelps = !issue || issue.kind === 'files' || issue.kind === 'resource';

  const headline = !desktop
    ? zh
      ? '网桥要在电脑上的星枢里看。'
      : 'The bridge is shown in the desktop app.'
    : status === undefined
      ? zh
        ? '正在检查星枢和游戏是否已连接…'
        : 'Checking the link to the game…'
      : status === null
        ? zh
          ? '未能读取连接状态。'
          : 'Could not read the link status.'
        : connected
          ? zh
            ? '星枢和游戏已连接。'
            : 'XingShu is connected to the game.'
          : zh
            ? '还没连接游戏。'
            : 'Not connected to the game yet.';

  const lead = !desktop || status === undefined ? null : status === null ? (
    zh ? '星枢没有返回结果，请重试。' : 'XingShu did not answer. Try again.'
  ) : connected ? (
    zh ? '启动器通过这条连接向游戏发送消息，游戏里的星枢插件也通过它回报状态。' : 'The launcher uses this link to send messages into the game, and the in-game plugin reports back over it.'
  ) : deaf ? (
    zh
      ? '连接用的本机端口被其他程序占用，星枢暂时收不到游戏的连接。请退出占用它的程序，例如另一个正在运行的星枢，之后会自动恢复。'
      : 'Another program is using the local port, so XingShu cannot hear the game. Quit that program, for example a second copy of XingShu, and it recovers by itself.'
  ) : issue ? (
    <>
      {pluginBlocks(issue, { zh: '连接游戏', en: 'the link' }, zh)}
      {zh ? '' : ' '}
      {issue.note}
      {/* 主按钮去的就是模组页时，不再写一遍。 */}
      {(launchHelps || notes.plugin) && (
        <Link className="xs-inline-link" to="/extensions/launcher">
          {zh ? '前往模组页查看' : 'See the Mods page'}
        </Link>
      )}
    </>
  ) : startedWithout ? (
    zh ? '正在运行的游戏没有安装星枢插件。请退出游戏，再从这里启动。' : 'The running game does not have the XingShu plugin. Quit it, then launch it from here.'
  ) : running ? (
    zh ? '游戏正在运行，正在等待它连接星枢，无需手动操作。这条连接只在本机内部，不经过网络。' : 'The game is running and should connect by itself. The link stays inside this computer and never touches the network.'
  ) : (
    zh ? '启动游戏后会自动连接，无需手动操作。这条连接只在本机内部，不经过网络。' : 'It connects by itself once the game starts. The link stays inside this computer and never touches the network.'
  );

  const mountedRef = useRef(true);
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const send = async (event: FormEvent) => {
    event.preventDefault();
    if (!connected || sending || !message.trim()) return;
    setSending(true);
    setTest(null);
    try {
      await api.sendBridgeTestEvent(message);
      // 游戏平时几毫秒就回应，载入画面时会慢一些。
      let took: number | null = null;
      for (let i = 0; i < 20 && took === null && mountedRef.current; i += 1) {
        await new Promise((done) => window.setTimeout(done, 250));
        if (!mountedRef.current) return;
        took = answerTime((await load())?.recentMessages ?? []);
      }
      if (!mountedRef.current) return;
      setTest(
        took === null
          ? { text: zh ? '已发送，但 5 秒内没有收到游戏的回应。' : 'Sent, but the game did not answer within 5 seconds.', bad: true }
          : { text: zh ? `游戏已回应，用时 ${took} 毫秒。` : `The game answered in ${took} ms.`, bad: false },
      );
    } catch (error) {
      if (!mountedRef.current) return;
      const reason = errorText(error, zh);
      const gone = reason.includes('No XingShu Runtime client');
      setTest({ text: zh ? `未能发送：${gone ? '游戏的连接刚刚断开。' : reason}` : `Could not send: ${gone ? 'the game has just disconnected.' : reason}`, bad: true });
    } finally {
      if (mountedRef.current) setSending(false);
    }
  };

  const retryWords = zh ? ['重试', '正在重试…'] : ['Try again', 'Trying…'];
  const sendWords = zh ? ['发送测试消息', '正在等待回应…'] : ['Send test message', 'Waiting for an answer…'];
  const testLine = !connected
    ? zh ? '尚未连接游戏，连接后才能发送。' : 'Available once the game is connected.'
    : test
      ? test.text
      : message.trim()
        ? ''
        : zh ? '请先填写要发送的内容。' : 'Type something to send first.';

  return (
    <div className="xs-page xs-duo xs-bridge">
      <header className="xs-look-head">
        <h1 className="xs-h-page">{headline}</h1>
        {lead && <p className="xs-muted">{lead}</p>}
        {status === null && desktop && (
          <div className="xs-look-actions">
            <button
              type="button"
              className="xs-btn xs-btn--primary"
              aria-disabled={retrying || undefined}
              aria-busy={retrying || undefined}
              onClick={() => {
                if (retrying) return;
                setRetrying(true);
                void load().finally(() => setRetrying(false));
              }}
            >
              <Swap words={retryWords} now={retryWords[retrying ? 1 : 0]} />
            </button>
          </div>
        )}
        {/* 端口被占、游戏里没有插件时，上面那句已经写明要先退出什么，再点启动没有用。 */}
        {status && !connected && !deaf && !startedWithout && (
          <div className="xs-look-actions">
            {launchHelps ? (
              <LaunchHere />
            ) : notes.plugin ? (
              <button type="button" className="xs-btn xs-btn--primary" aria-disabled={notes.plugin.waiting || undefined} aria-busy={notes.plugin.waiting || undefined} onClick={() => !notes.plugin?.waiting && notes.plugin?.run()}>
                {notes.plugin.action}
              </button>
            ) : (
              <Link className="xs-btn xs-btn--primary" to="/extensions/launcher">
                {zh ? '前往模组页处理' : 'Open the Mods page'}
              </Link>
            )}
            {launch.busy ? (
              <span className="xs-muted xs-small" role="status">
                {launch.progressText}
              </span>
            ) : (
              !issue && (
                <span className="xs-muted xs-small">
                  {zh ? '游戏正在运行却始终无法连接？前往' : 'Game running but still not connected? Open '}
                  <Link className="xs-look-foot-link" to="/diagnostics">
                    {zh ? '检查问题' : 'Diagnostics'}
                  </Link>
                  {zh ? '页，查看是哪个环节未连通。' : ' to see which part is failing.'}
                </span>
              )
            )}
          </div>
        )}
        {failed && !connected && (
          <p className="xs-tool-said" role="alert">
            <span className="xs-preset-mark" aria-hidden="true" />
            <span>{failed.line}</span>
          </p>
        )}
      </header>

      {status && (
        <div className="xs-bridge-main">
          <section aria-labelledby="xs-bridge-link">
            <h2 className="xs-h-section" id="xs-bridge-link">
              {zh ? '连接信息' : 'This link'}
            </h2>
            <LinkFacts status={status} zh={zh} />
          </section>

          <section aria-labelledby="xs-bridge-test">
            <h2 className="xs-h-section" id="xs-bridge-test">
              {zh ? '发送测试消息' : 'Send a test message'}
            </h2>
            <p className="xs-muted xs-tool-lead">
              {zh ? '模组功能在游戏里无反应时使用：向游戏里的星枢插件发一条消息，检查是否回应。' : 'For when a mod does nothing in game: send the in-game plugin a line and see whether it answers.'}
            </p>
            <form className="xs-tool-send" onSubmit={(event) => void send(event)}>
              <input className="xs-input" value={message} aria-label={zh ? '测试消息内容' : 'Test message text'} onChange={(event) => setMessage(event.target.value)} />
              <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={!connected || sending || !message.trim() || undefined} aria-busy={sending || undefined} aria-describedby="xs-bridge-reply">
                <Swap words={sendWords} now={sendWords[sending ? 1 : 0]} />
              </button>
            </form>
            <p className={`xs-tool-said${test && connected ? '' : ' xs-muted'}`} id="xs-bridge-reply" role={test?.bad ? 'alert' : 'status'}>
              {connected && test?.bad && <span className="xs-preset-mark" aria-hidden="true" />}
              <span>{testLine}</span>
            </p>
          </section>
        </div>
      )}

      {status && (
        <section className="xs-bridge-log" aria-labelledby="xs-bridge-log">
          <div className="xs-look-section-head">
            <h2 className="xs-h-section" id="xs-bridge-log">
              {zh ? '最近的消息' : 'Recent messages'}
              {messages.length > 0 && <span className="xs-tool-count">{messages.length}</span>}
            </h2>
            {messages.length > 0 && (
              <ConfirmButton
                className="xs-btn xs-btn--quiet xs-btn--sm"
                label={zh ? '清空记录' : 'Clear log'}
                confirmLabel={zh ? '再次点击，清空记录' : 'Click again to clear'}
                onConfirm={() => {
                  // 清空以后这个按钮就没了，键盘焦点先交给旁边的开关。
                  liveSwitch.current?.focus({ preventScroll: true });
                  void api.clearBridgeLogs().catch(() => undefined).then(load);
                }}
              />
            )}
            {/* 没有消息时也要在，不然关掉以后就打不开了。 */}
            <label className="xs-tool-live">
              {zh ? '自动刷新' : 'Auto refresh'}
              <button
                ref={liveSwitch}
                type="button"
                className="xs-switch"
                role="switch"
                aria-checked={live}
                aria-label={zh ? '自动刷新，每 1.5 秒读取一次' : 'Auto refresh, every 1.5 seconds'}
                onClick={() => setLive(!live)}
              >
                <span className="xs-switch-track" />
              </button>
            </label>
          </div>
          {messages.length === 0 ? (
            <p className="xs-look-empty xs-muted">
              {connected
                ? zh ? '暂无消息。收发的消息会显示在这里。' : 'No messages yet. Anything sent or received shows up here.'
                : zh ? '暂无消息。连接游戏后，收发的消息会显示在这里。' : 'No messages yet. They show up here once the game is connected.'}
            </p>
          ) : (
            <ul className="xs-rows xs-tool-log">
              {messages
                .slice()
                .reverse()
                .map((entry) => (
                  <Message key={entry.id} entry={entry} open={open === entry.id} onOpen={() => setOpen(open === entry.id ? '' : entry.id)} zh={zh} />
                ))}
            </ul>
          )}
        </section>
      )}
    </div>
  );
}
