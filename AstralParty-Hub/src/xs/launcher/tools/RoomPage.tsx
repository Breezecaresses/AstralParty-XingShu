import { useEffect, useMemo, useRef, useState, type FormEvent, type InputHTMLAttributes, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import {
  DIFFICULTY_OPTIONS,
  EXTREME_DIFFICULTY,
  OFFICIAL_MAPS,
  OFFICIAL_MODES,
  SPEED_OPTIONS,
  THINK_TIME_OPTIONS,
  UPGRADE_PLAN_OPTIONS,
  applyModeSelection,
  buildInviteCopyText,
  clampDifficulty,
  getModeSpec,
  type LobbyRoomSummary,
  type OfficialRoomDraft,
} from '../../../pages/room/roomTemplateData';
import { plainRichGameName } from '../../../shared/richGameName';
import { ConfirmButton } from '../account/parts';
import { Choice, Swap, SwitchRow } from '../controls';
import { Mark } from '../Glyph';
import { useLaunch } from '../launchController';
import { LaunchHere } from '../LaunchKey';
import { useLaunchNotes } from '../launchNotes';
import { pluginBlocks } from '../pluginIssue';
import { useRoom, type RoomController, type RoomNotice, type RoomPlayer, type RoomSnapshot } from './useRoom';
import './tools.css';

/** 点一下复制，结果写在点的地方，过一会儿恢复。 */
function useCopy(text: string) {
  const [result, setResult] = useState<'ok' | 'failed' | ''>('');
  const timer = useRef(0);
  useEffect(() => () => window.clearTimeout(timer.current), []);
  const copy = () => {
    const say = (next: 'ok' | 'failed') => {
      setResult(next);
      window.clearTimeout(timer.current);
      timer.current = window.setTimeout(() => setResult(''), 1800);
    };
    navigator.clipboard.writeText(text).then(
      () => say('ok'),
      () => say('failed'),
    );
  };
  return { result, copy };
}

function CopyButton({ text, label, done, className, zh }: { text: string; label: string; done: string; className: string; zh: boolean }) {
  const { result, copy } = useCopy(text);
  return (
    <button type="button" className={className} onClick={copy}>
      <Swap words={[label, done]} now={result === 'ok' ? done : result === 'failed' ? (zh ? '未能复制' : 'Not copied') : label} />
    </button>
  );
}

/** 成功的回话说一会儿，就让位给“现在怎么样了”；没成功的一直留着，直到下一次操作。 */
function useSaid({ notice }: RoomController) {
  const [past, setPast] = useState<RoomNotice | null>(null);
  useEffect(() => {
    if (!notice || notice.bad) return;
    const timer = window.setTimeout(() => setPast(notice), 8000);
    return () => window.clearTimeout(timer);
  }, [notice]);
  return notice === past ? null : notice;
}

/** 指令在发送或等这一次的回话时，按钮一直写着“正在…”，不会被再点一次。 */
function useAsk(room: RoomController) {
  const [last, setLast] = useState('');
  const doing = room.waiting || room.busy;
  const ask = (key: string, run: () => unknown) => {
    if (doing) return;
    room.setNotice(null);
    setLast(key);
    void run();
  };
  /** last 是上一次点的是哪个按钮，结果就说在那个按钮旁边。 */
  return { doing, last, ask };
}

type Ask = ReturnType<typeof useAsk>;

/** 单子里的一行：左边是它叫什么，控件或者现在的值紧跟在后。 */
function Row({ name, note, text, children }: { name: string; note?: ReactNode; text?: boolean; children: ReactNode }) {
  return (
    <div className="xs-sheet-row" data-text={text || undefined}>
      <span className="xs-sheet-name">{name}</span>
      <div className="xs-sheet-body">
        {children}
        {note && <span className="xs-sheet-note">{note}</span>}
      </div>
    </div>
  );
}

function InputRow({ name, note, ...input }: { name: string; note?: string } & InputHTMLAttributes<HTMLInputElement>) {
  return (
    <label className="xs-sheet-row">
      <span className="xs-sheet-name">{name}</span>
      <span className="xs-sheet-body">
        <input className="xs-input" {...input} />
        {note && <span className="xs-sheet-note">{note}</span>}
      </span>
    </label>
  );
}

const seatCount = (maxPlayers: number) => Math.max(4, maxPlayers || 4);

/** 规则的编号都是数字，Choice 只认字符串。grid 是选项多的那两条，排成对齐的三列。 */
function Options({ label, value, options, grid, onChange }: { label: string; value: number; options: Array<[number, string, string?]>; grid?: boolean; onChange: (id: number) => void }) {
  const choice = (
    <Choice label={label} value={String(value)} options={options.map(([id, text, hint]) => [String(id), text, hint])} onChange={(id) => onChange(Number(id))} />
  );
  return grid ? <div className="xs-room-grid">{choice}</div> : choice;
}

/** “简单 (15/30/50)”拆成名字和数字，数字写成选项后面的灰色小字。 */
const upgradePlans = (zh: boolean) =>
  UPGRADE_PLAN_OPTIONS.map((option): [number, string, string] => {
    const [name, numbers = ''] = (zh ? option.label : option.enLabel).replace(')', '').split(' (');
    return [option.id, name, numbers];
  });

/** 一句话说清要开一间什么样的房。 */
function describe({ draft, mode, map }: RoomController, zh: boolean): string {
  const difficulty = mode.hasDifficulty ? DIFFICULTY_OPTIONS.find((option) => option.id === draft.difficulty) : undefined;
  const plan = mode.hasUpgrade ? upgradePlans(zh).find(([id]) => id === draft.upgradePlan) : undefined;
  const locked = draft.password.trim() !== '';
  const words = [
    zh ? mode.name : mode.enName,
    zh ? map.name : map.enName,
    difficulty && (zh ? difficulty.label : difficulty.enLabel),
    plan && (zh ? `升级星币 ${plan[2]}` : `star coins ${plan[2]}`),
    zh ? (locked ? '需要密码' : '公开房') : locked ? 'password needed' : 'public room',
  ].filter(Boolean);
  return zh ? `${words.join('，')}。` : `${words.join(', ')}.`;
}

/** 房间里差什么：前一句是现在的样子，后一句是接下来怎么办。 */
function whoIsMissing({ players, maxPlayers, isHost }: RoomSnapshot, fillBots: boolean, zh: boolean): [string, string] {
  if (!isHost) {
    return players.some((player) => player.isSelf && !player.ready)
      ? zh ? ['你尚未准备。', '请在游戏中点击“准备”，等待房主开始对局。'] : ['You are not ready yet.', 'Press Ready in the game, then wait for the host.']
      : zh ? ['你已准备。', '正在等待房主开始对局。'] : ['You are ready.', 'Waiting for the host to start.'];
  }
  const unready = players.filter((player) => !player.isHost && !player.ready).length;
  if (unready > 0) return zh ? [`${unready} 人尚未准备。`, '全部准备后才能开始。'] : [`${unready} not ready yet.`, 'Everyone has to be ready to start.'];
  const empty = seatCount(maxPlayers) - players.length;
  if (empty > 0) {
    const next = fillBots ? (zh ? '开始时由人机补满。' : 'Bots will fill them on start.') : zh ? '可以继续等待，也可用人机补满。' : 'Keep waiting, or fill them with bots.';
    return [zh ? `还有 ${empty} 个空位。` : `Open seats: ${empty}.`, next];
  }
  return zh ? ['人已到齐。', '全部成员准备就绪，可以开始对局。'] : ['Everyone is here.', 'All ready; you can start the match.'];
}

/** 新房间的规则。进了房间以后房主可以接着改，只有玩法和房间名改不了。 */
function Rules({ room, zh }: { room: RoomController; zh: boolean }) {
  const { draft, mode, maps, map, inRoom, extremeOpen, extremeReported, modeOpen } = room;
  const set = (next: Partial<OfficialRoomDraft>) => room.setDraft((previous) => ({ ...previous, ...next }));
  const named = (options: ReadonlyArray<{ id: number; label: string; enLabel: string }>) =>
    options.map((option): [number, string] => [option.id, zh ? option.label : option.enLabel]);

  const pickMode = (id: number) => {
    room.pickMode(id);
    // 没有升级方案的玩法用的是自己的编号，切到有方案的玩法时会一起带过来，三项里就一项都没选中。
    if (getModeSpec(id).hasUpgrade) {
      room.setDraft((previous) => (UPGRADE_PLAN_OPTIONS.some((plan) => plan.id === previous.upgradePlan) ? previous : { ...previous, upgradePlan: UPGRADE_PLAN_OPTIONS[0].id }));
    }
  };

  const labels = zh
    ? { mode: '玩法', map: '地图', difficulty: '难度', upgrade: '升级星币', think: '思考时间', speed: '对局速度', tag: '房间标签', story: '开场剧情', name: '房间名', password: '密码' }
    : { mode: 'Mode', map: 'Map', difficulty: 'Difficulty', upgrade: 'Star coins', think: 'Think time', speed: 'Speed', tag: 'Room tag', story: 'Intro', name: 'Name', password: 'Password' };

  return (
    <>
      {!inRoom && (
        <Row
          name={labels.mode}
          note={
            modeOpen[mode.id] === false
              ? zh ? '官方目前未开放这个玩法，创建时会被游戏拒绝。' : 'This mode is closed right now, so the game will refuse to create it.'
              : mode.seasonal
                ? zh ? '官方限时活动，只有开放期间才能创建。' : 'A limited official event; it only works while the event is on.'
                : undefined
          }
        >
          <Options
            grid
            label={labels.mode}
            value={mode.id}
            options={OFFICIAL_MODES.map((option) => [
              option.id,
              zh ? option.name : option.enName,
              modeOpen[option.id] === false ? (zh ? '未开放' : 'closed') : option.seasonal ? (zh ? '限时' : 'event') : undefined,
            ])}
            onChange={pickMode}
          />
        </Row>
      )}
      {maps.length > 1 ? (
        <Row
          name={labels.map}
          note={
            draft.mapId !== map.id
              ? zh ? `房间现在的地图不在列表中，应用改动时会切换为“${map.name}”。` : `The room uses a map that is not listed; applying changes switches it to ${map.enName}.`
              : undefined
          }
        >
          <Options
            grid
            label={labels.map}
            value={draft.mapId}
            options={maps.map((option) => [option.id, zh ? option.name : option.enName])}
            onChange={(id) =>
              room.setDraft((previous) => ({ ...previous, mapId: id, skipStory: maps.find((item) => item.id === id)?.hasStory ? previous.skipStory : false }))
            }
          />
        </Row>
      ) : (
        <Row text name={labels.map} note={zh ? '这个玩法只有一张地图。' : 'The only map in this mode.'}>
          {zh ? map.name : map.enName}
        </Row>
      )}
      {map.hasStory && (
        <Row name={labels.story}>
          <Choice
            label={zh ? `“${map.name}”的开场剧情` : `Story intro on ${map.enName}`}
            value={draft.skipStory ? 'skip' : 'play'}
            options={zh ? [['play', '播放'], ['skip', '跳过']] : [['play', 'Play'], ['skip', 'Skip']]}
            onChange={(next) => set({ skipStory: next === 'skip' })}
          />
        </Row>
      )}
      {mode.hasDifficulty && (
        <Row
          name={labels.difficulty}
          note={
            mode.id !== 4 || (extremeOpen && extremeReported)
              ? undefined
              : extremeOpen
                ? zh ? '“极限”限时开放，且账号需要先在游戏里解锁。进入游戏大厅后，以游戏内的实际情况为准。' : 'Extreme is open for a limited time and has to be unlocked in the game first. Once the game is in the lobby, what it reports counts.'
                : zh ? '这张地图目前没有“极限”。它只在部分地图的限时开放期内提供。' : 'This map has no Extreme right now. It is open on some maps for a limited time.'
          }
        >
          <Options
            label={labels.difficulty}
            value={draft.difficulty}
            options={DIFFICULTY_OPTIONS.filter((option) => extremeOpen || option.id !== EXTREME_DIFFICULTY).map((option) => [
              option.id,
              zh ? option.label : option.enLabel,
              option.id === EXTREME_DIFFICULTY ? (zh ? '限时' : 'event') : undefined,
            ])}
            onChange={(id) => set({ difficulty: id })}
          />
        </Row>
      )}
      {mode.hasUpgrade && (
        <Row name={labels.upgrade}>
          <Options label={zh ? '升级星币方案' : 'Star coin plan'} value={draft.upgradePlan} options={upgradePlans(zh)} onChange={(id) => set({ upgradePlan: id })} />
        </Row>
      )}
      <div className="xs-sheet-pair">
        <Row name={labels.think}>
          <Options label={labels.think} value={draft.timePlan} options={named(THINK_TIME_OPTIONS)} onChange={(id) => set({ timePlan: id })} />
        </Row>
        <Row name={labels.speed}>
          <Options label={labels.speed} value={draft.speedType} options={named(SPEED_OPTIONS)} onChange={(id) => set({ speedType: id })} />
        </Row>
      </div>
      <Row name={labels.tag} note={zh ? '显示在大厅列表中。' : 'Shown in the lobby list.'}>
        <Options label={labels.tag} value={draft.roomLabel} options={named(mode.labels)} onChange={(id) => set({ roomLabel: id })} />
      </Row>
      <div className="xs-sheet-pair">
        {!inRoom && (
          <InputRow
            name={labels.name}
            value={draft.roomName}
            maxLength={36}
            placeholder={zh ? '留空则按你的昵称命名' : 'Your nickname by default'}
            onChange={(event) => set({ roomName: event.target.value })}
          />
        )}
        <InputRow
          name={labels.password}
          value={draft.password}
          maxLength={12}
          placeholder={zh ? '留空即为公开房' : 'Empty for a public room'}
          note={zh ? '最多 12 位' : 'Up to 12'}
          onChange={(event) => set({ password: event.target.value.slice(0, 12) })}
        />
      </div>
    </>
  );
}

/** 已经定下来、在这里改不了的那几项。不能改规则时，把游戏报上来的都列出来。 */
function Facts({ snapshot, editable, zh }: { snapshot: RoomSnapshot; editable: boolean; zh: boolean }) {
  const say = (item: { name: string; enName: string } | undefined, id: number) => (item ? (zh ? item.name : item.enName) : zh ? `编号 ${id}` : `No. ${id}`);
  const mode = OFFICIAL_MODES.find((option) => option.id === snapshot.mode);
  const difficulty = mode?.hasDifficulty && DIFFICULTY_OPTIONS.find((option) => option.id === snapshot.difficulty);
  const plan = mode?.hasUpgrade && upgradePlans(zh).find(([id]) => id === snapshot.upgradePlan);
  const think = THINK_TIME_OPTIONS.find((option) => option.id === snapshot.timePlan);
  const modeName = say(mode, snapshot.mode);
  return (
    <>
      <div className="xs-sheet-pair">
        <Row text name={zh ? '房间号' : 'Number'}>
          {snapshot.roomId}
          <CopyButton
            className="xs-btn xs-btn--outline xs-btn--sm"
            text={String(snapshot.roomId)}
            label={zh ? '复制房间号' : 'Copy number'}
            done={zh ? '已复制' : 'Copied'}
            zh={zh}
          />
        </Row>
        <Row text name={zh ? '房间名' : 'Name'}>
          {snapshot.name || (zh ? '未命名' : 'Unnamed')}
        </Row>
      </div>
      {editable ? (
        <Row text name={zh ? '玩法' : 'Mode'} note={zh ? '退出房间后才能更换玩法。' : 'Leave the room to switch mode.'}>
          {modeName}
        </Row>
      ) : (
        <>
          <div className="xs-sheet-pair">
            <Row
              text
              name={zh ? '玩法' : 'Mode'}
              note={
                snapshot.isHost
                  ? zh ? '这个玩法的规则需要在游戏中修改。' : 'Its rules can only be changed in the game.'
                  : zh ? '只有房主可以更改规则。' : 'Only the host can change the rules.'
              }
            >
              {modeName}
            </Row>
            <Row text name={zh ? '地图' : 'Map'}>
              {say(OFFICIAL_MAPS.find((option) => option.id === snapshot.mapId), snapshot.mapId)}
            </Row>
          </div>
          <div className="xs-sheet-pair">
            {difficulty && (
              <Row text name={zh ? '难度' : 'Difficulty'}>
                {zh ? difficulty.label : difficulty.enLabel}
              </Row>
            )}
            {plan && (
              <Row text name={zh ? '升级星币' : 'Star coins'}>
                {plan[1]} {plan[2]}
              </Row>
            )}
            {think && (
              <Row text name={zh ? '思考时间' : 'Think time'}>
                {zh ? think.label : think.enLabel}
              </Row>
            )}
          </div>
          <Row text name={zh ? '密码' : 'Password'}>
            {snapshot.hasPwd ? snapshot.roomPwd || (zh ? '有密码' : 'Locked') : zh ? '没有密码，任何人都可加入' : 'None, anyone can join'}
          </Row>
        </>
      )}
    </>
  );
}

/** 旧版游戏没有报齐的规则。 */
type Unreported = Pick<OfficialRoomDraft, 'speedType' | 'roomLabel' | 'skipStory'>;

/** 只记成功回话和游戏明确报过的值。回话可能先于新快照，旧快照没变时不覆盖回话。 */
let known: { roomKey: string; confirmed: Partial<Unreported>; seen: Unreported } | null = null;

/** 游戏报上来的规则。报 0 是“不知道”，不写进来；难度例外，0 是普通。 */
function reported({ mode, mapId, difficulty, upgradePlan, timePlan, roomPwd }: RoomSnapshot): Partial<OfficialRoomDraft> {
  return {
    difficulty: clampDifficulty(difficulty),
    password: roomPwd,
    ...(mode > 0 && { modeId: mode }),
    ...(mapId > 0 && { mapId }),
    ...(upgradePlan > 0 && { upgradePlan }),
    ...(timePlan > 0 && { timePlan }),
  };
}

/** 比规则一不一样时，密码两头的空格不算。 */
const plain = (rules: Partial<OfficialRoomDraft>) => ({ ...rules, password: rules.password?.trim() });

/**
 * 房间的规则从 before 变成了 now：单子上没动过的几项跟着变，玩家在这里改过的留着。
 * asked 是点应用那一刻的单子：等游戏确认时又改过的也留着，哪怕正好改回了房间原来的样子。
 * 刚进房（没有 before），或者单子上还是别的玩法，就整张换成房间的。
 */
function follow(draft: OfficialRoomDraft, before: Partial<OfficialRoomDraft> | null, now: Partial<OfficialRoomDraft>, asked?: OfficialRoomDraft | null): OfficialRoomDraft {
  if (!before || (now.modeId && now.modeId !== draft.modeId)) return { ...draft, ...now };
  const [sheet, old, clicked] = [plain(draft), plain(before), plain(asked ?? draft)];
  const moved = (Object.keys(now) as Array<keyof OfficialRoomDraft>).filter(
    (key) => now[key] !== before[key] && (before[key] === undefined || (sheet[key] === old[key] && sheet[key] === clicked[key])),
  );
  return moved.length > 0 ? { ...draft, ...Object.fromEntries(moved.map((key) => [key, now[key]])) } : draft;
}

/**
 * 房主在这里改了规则、还没应用到房间。在游戏里改的不算，单子会跟着变；这里改不了规则的房间（editable 为 false）也不算。
 * undo 把单子改回房间现在的样子，track 记下发出去的是什么，speed 是房间的对局速度，不知道是 0。
 */
function useChanges(room: RoomController, editable: boolean) {
  const { draft, setDraft, mode, map, snapshot, inLobby, inRoom, isHost, state, roomKey, answer, waiting, busy } = room;
  const { speedType, roomLabel, skipStory } = draft;
  const roomId = inRoom && snapshot ? snapshot.roomId : 0;
  /** 房间现在的规则。和单子一起换，不会闪一下“改动尚未应用”。 */
  const [base, setBase] = useState<{ roomKey: string; rules: Partial<OfficialRoomDraft>; confirmed: Partial<Unreported> } | null>(null);
  /** 点应用那一刻的单子，之后房间变了它也跟着变。单子上和它不一样的，就是点了以后又改过的。 */
  const asked = useRef<OfficialRoomDraft | null>(null);
  const handled = useRef('');
  useEffect(() => {
    if (room.checkingPlayer) return;
    if (!busy && !waiting && !answer?.ok) asked.current = null;
    if (!snapshot || !roomId) {
      // 在大厅里、没在房间里，才是离开了；对局中只是暂时看不到房间。
      if (inLobby || !state) {
        if (inLobby) known = null;
        setBase(null);
        asked.current = null;
        // 那间房的玩法或地图不在这张单子上，单子上选着的就和写着的对不上，换回能开的。
        if (inLobby && (draft.modeId !== mode.id || draft.mapId !== map.id)) {
          room.syncDraft(previous => applyModeSelection(previous, mode.id));
        }
      }
      return;
    }
    // Rust 把旧版缺少的三项补成 0、0、false。它们不能证明玩家撤掉了已确认的设置。
    const seen = { speedType: snapshot.speedType ?? 0, roomLabel: snapshot.roomLabel ?? 0, skipStory: snapshot.skipStory ?? false };
    const prior = known?.roomKey === roomKey ? known : null;
    const confirmed = { ...prior?.confirmed };
    if (seen.speedType > 0 && seen.speedType !== prior?.seen.speedType) confirmed.speedType = seen.speedType;
    if (seen.roomLabel > 0 && seen.roomLabel !== prior?.seen.roomLabel) confirmed.roomLabel = seen.roomLabel;
    if (seen.skipStory && !prior?.seen.skipStory) confirmed.skipStory = true;
    // 创建的回话可能先于房间快照到达。只认期限内第一次进入的、自己当房主的匹配房间。
    if (answer?.rules && answer.requestId !== handled.current) {
      handled.current = answer.requestId;
      if (answer.ok && isHost && (!answer.roomId || answer.roomId === roomId) && Date.now() < answer.until) {
        Object.assign(confirmed, answer.rules);
      }
    }
    known = { roomKey, confirmed, seen };
    const before = base?.roomKey === roomKey ? base.rules : null;
    const next = { roomKey, confirmed, rules: {
      speedType: before?.speedType ?? speedType,
      roomLabel: before?.roomLabel ?? roomLabel,
      skipStory: before?.skipStory ?? skipStory,
      ...reported(snapshot), ...confirmed,
    } };
    const clicked = asked.current;
    room.syncDraft((previous) => follow(previous, before, next.rules, clicked));
    if (clicked) asked.current = follow(clicked, before, next.rules);
    setBase((last) => (JSON.stringify(last) === JSON.stringify(next) ? last : next));
    // 指令编号和回话可能先后到达，房间快照不变时也要核对。
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [state, answer, waiting, busy, roomKey, room.checkingPlayer]);

  const here = base?.roomKey === roomKey ? base : null;
  const [mine, now] = [plain(draft), plain({ ...draft, ...here?.rules })];
  const changed =
    editable &&
    (mine.mapId !== now.mapId ||
      (mode.hasDifficulty && mine.difficulty !== now.difficulty) ||
      (mode.hasUpgrade && mine.upgradePlan !== now.upgradePlan) ||
      mine.timePlan !== now.timePlan ||
      mine.password !== now.password ||
      mine.speedType !== now.speedType ||
      mine.roomLabel !== now.roomLabel ||
      (map.hasStory && mine.skipStory !== now.skipStory));
  const track = async (run: () => Promise<string> | undefined) => {
    asked.current = draft;
    const id = await run();
    if (!id && asked.current === draft) asked.current = null;
  };
  const undo = () => {
    asked.current = null;
    setDraft((previous) => ({ ...previous, ...here?.rules }));
  };
  const speed = here?.confirmed.speedType ?? 0;
  const label = here?.confirmed.roomLabel;
  const roomLabelName = OFFICIAL_MODES.find(option => option.id === room.invite?.mode)?.labels.find(option => option.id === label)?.label ?? '';
  return { changed, undo, track, speed, roomLabelName };
}

function Seat({ index, player, room, ask, zh }: { index: number; player: RoomPlayer | undefined; room: RoomController; ask: Ask; zh: boolean }) {
  if (!player) {
    return (
      <li className="xs-seat" data-empty="true">
        <span className="xs-tile" aria-hidden="true">
          {index + 1}
        </span>
        <span className="xs-seat-text">{zh ? '空位' : 'Open seat'}</span>
      </li>
    );
  }
  // 人机没有自己的编号，游戏不认“移出人机”这条指令，所以不给按钮。
  const kickable = room.isHost && !player.isSelf && !player.isHost && player.playerId > 0;
  const key = `kick:${player.playerId}`;
  const facts = [
    player.isHost ? (zh ? '房主' : 'Host') : player.ready ? (zh ? '已准备' : 'Ready') : zh ? '未准备' : 'Not ready',
    player.isBot && (zh ? '人机' : 'bot'),
    player.playerId > 0 && `UID ${player.playerId}`,
  ].filter(Boolean);
  return (
    <li className="xs-seat">
      <span className={`xs-tile${player.isSelf ? ' xs-tile--on' : ''}`} aria-hidden="true">
        {index + 1}
      </span>
      <span className="xs-seat-text">
        <span className="xs-seat-name">
          <span>{plainRichGameName(player.name, zh ? `玩家 ${player.playerId}` : `Player ${player.playerId}`)}</span>
          {player.isSelf && <small data-you="true">{zh ? '你' : 'you'}</small>}
          {player.level > 0 && <small>Lv.{player.level}</small>}
        </span>
        <span className="xs-seat-line">
          {player.ready && !player.isHost && <Mark name="check" />}
          {facts.join(zh ? '，' : ', ')}
        </span>
      </span>
      {kickable && (
        <ConfirmButton
          // 点第一下以后这个座位换了人，要重新点两下，不能把刚坐下的人移出去。
          key={`${room.roomKey}:${player.playerId}`}
          className="xs-btn xs-btn--quiet xs-btn--sm"
          label={ask.doing === key ? (zh ? '正在移出…' : 'Removing…') : zh ? '移出' : 'Remove'}
          confirmLabel={zh ? '再次点击，移出' : 'Click again'}
          disabled={Boolean(ask.doing)}
          busy={ask.doing === key}
          onConfirm={() => ask.ask(key, () => room.kick(player))}
        />
      )}
    </li>
  );
}

/** 右栏：谁在房间里，还差几个。 */
function Seats({ room, ask, said, zh }: { room: RoomController; ask: Ask; said: RoomNotice | null; zh: boolean }) {
  const { snapshot, isHost } = room;
  if (!snapshot) return null;
  return (
    <section aria-labelledby="xs-room-people">
      <h2 className="xs-h-section" id="xs-room-people">
        {zh ? '房间成员' : 'Who is here'}
      </h2>
      <ul className="xs-rows xs-seats">
        {Array.from({ length: seatCount(snapshot.maxPlayers) }, (_, index) => (
          <Seat key={index} index={index} player={snapshot.players.find((player) => player.slot === index)} room={room} ask={ask} zh={zh} />
        ))}
      </ul>
      {said && <Said said={said} />}
      {isHost && (
        <div className="xs-rows xs-seat-fill">
          <SwitchRow
            title={zh ? '开始时用人机补满空位' : 'Fill empty seats with bots on start'}
            note={zh ? '人数不足时也可直接开始。' : 'Start even when seats are empty.'}
            checked={room.fillBots}
            onChange={room.setFillBots}
          />
        </div>
      )}
    </section>
  );
}

/** 一句结果。没成功的前面加黄色小方点。 */
function Said({ said, children }: { said: { text: string; bad?: boolean }; children?: ReactNode }) {
  return (
    <p className="xs-tool-said" role={said.bad ? 'alert' : 'status'}>
      {said.bad && <span className="xs-preset-mark" aria-hidden="true" />}
      <span>
        {said.text}
        {children}
      </span>
    </p>
  );
}

/** 大厅里的规则，服务器只给中文名：英文界面换成单子上的叫法，认不出的照原样写。 */
const LOBBY_WORDS = new Map<string, string>(
  [...DIFFICULTY_OPTIONS, ...SPEED_OPTIONS, ...OFFICIAL_MODES.flatMap((mode) => mode.labels)].map((word) => [word.label, word.enLabel]),
);

/** 官方大厅里的一间房。整行都能点，点了复制房间号。 */
function LobbyRoom({ item, zh }: { item: LobbyRoomSummary; zh: boolean }) {
  const { result, copy } = useCopy(item.roomId);
  const number = `#${item.roomId}`;
  const done = zh ? '已复制' : 'Copied';
  const say = (word: string) => (zh ? word : (LOBBY_WORDS.get(word) ?? word));
  const map = zh ? undefined : OFFICIAL_MAPS.find((option) => option.id === item.mapId);
  // 名字太长时截掉的是后面几项，要不要密码最要紧，排在最前。
  const rules = [
    item.hasPwd && (zh ? '需要密码' : 'locked'),
    map?.enName ?? item.mapName,
    say(item.difficultyName),
    item.speedName && (zh ? `${item.speedName}局` : `${say(item.speedName)} speed`),
    item.roomLabelName !== '无标签' && say(item.roomLabelName),
  ].filter(Boolean);
  return (
    <li>
      <button type="button" className="xs-room-item" onClick={copy}>
        <span className="xs-sr">{zh ? '复制房间号：' : 'Copy number: '}</span>
        <span className="xs-room-item-name">{item.name || (zh ? `房间 ${item.roomId}` : `Room ${item.roomId}`)}</span>
        <span className="xs-room-item-count">
          {item.playerCount}/{item.maxPlayers}
        </span>
        <span className="xs-room-item-rules">{rules.join(zh ? '，' : ', ')}</span>
        <span className="xs-room-item-id">
          <Swap words={[number, done]} now={result === 'ok' ? done : result === 'failed' ? (zh ? '未能复制' : 'Not copied') : number} />
        </span>
      </button>
    </li>
  );
}

/** 找别人的房间。只能看和复制房间号，进房间还是在游戏里进。 */
function Others({ room, zh }: { room: RoomController; zh: boolean }) {
  const { account } = useLaunch();
  const [query, setQuery] = useState('');
  // 换玩法、刚进来时的读取不动按钮上的字，自己点的才写“正在刷新…”。
  const [refreshing, setRefreshing] = useState(false);
  const { search, lobbyLoading, lobbyRooms, lobbyError } = room;
  // 输入房名、密码或查房号时，右侧的大厅列表没有变。复制结果仍由每行自己更新。
  const lobbyRows = useMemo(() => lobbyRooms.map((item) => (
    <LobbyRoom key={item.roomId} item={item} zh={zh} />
  )), [lobbyRooms, zh]);
  useEffect(() => setRefreshing(false), [account?.uid]);

  if (account === undefined) return <p className="xs-muted xs-small">{zh ? '正在读取登录状态…' : 'Checking your sign-in…'}</p>;
  if (!account) {
    return (
      <div className="xs-room-signin">
        <p className="xs-muted">
          {zh ? '登录游戏账号后，可以查看官方大厅中等待玩家的房间。未登录也不影响自己开房。' : 'Sign in to a game account to browse the official lobby. Opening your own room works without it.'}
        </p>
        <Link className="xs-btn xs-btn--outline" to="/player/accounts">
          {zh ? '登录游戏账号' : 'Sign in'}
        </Link>
      </div>
    );
  }

  const find = zh ? ['查找', '正在查找…'] : ['Look up', 'Looking…'];
  const refresh = zh ? ['刷新', '正在刷新…'] : ['Refresh', 'Refreshing…'];
  return (
    <>
      <form
        className="xs-room-find"
        onSubmit={(event) => {
          event.preventDefault();
          void room.find(query);
        }}
      >
        <input
          className="xs-input"
          inputMode="numeric"
          value={query}
          placeholder={zh ? '输入房间号' : 'Room number'}
          aria-label={zh ? '要查找的房间号' : 'Room number to look up'}
          onChange={(event) => setQuery(event.target.value)}
        />
        <button type="submit" className="xs-btn xs-btn--outline" aria-disabled={room.busy === 'search' || undefined} aria-busy={room.busy === 'search' || undefined}>
          <Swap words={find} now={find[room.busy === 'search' ? 1 : 0]} />
        </button>
      </form>
      {search && (
        <div className="xs-room-found" role="status">
          <span>
            {search.found
              ? zh
                ? `房间 #${search.roomId} 正在等待玩家，${search.isPwd ? '需要密码' : '无需密码'}。`
                : `Room #${search.roomId} is waiting, ${search.isPwd ? 'password needed' : 'no password'}.`
              : search.error || (zh ? `未找到房间 #${search.roomId}，可能已开始对局或已解散。` : `Room #${search.roomId} was not found. It may have started or closed.`)}
          </span>
          {search.found && (
            <CopyButton
              key={search.roomId}
              className="xs-btn xs-btn--quiet xs-btn--sm"
              text={search.roomId}
              label={zh ? '复制房间号' : 'Copy number'}
              done={zh ? '已复制' : 'Copied'}
              zh={zh}
            />
          )}
        </div>
      )}

      <div className="xs-room-lobby">
        <p className="xs-muted xs-small">
          {zh ? '官方大厅中等待玩家的房间。点击即可复制房间号，再到游戏中加入。' : 'Rooms waiting in the official lobby. Click one to copy its number, then join from inside the game.'}
        </p>
        <div className="xs-room-find">
          <select
            className="xs-select"
            aria-label={zh ? '选择要查看的玩法' : 'Mode to browse'}
            value={room.lobbyMode}
            onChange={(event) => {
              setRefreshing(false);
              room.setLobbyMode(Number(event.target.value));
            }}
          >
            {OFFICIAL_MODES.map((option) => (
              <option key={option.id} value={option.id}>
                {zh ? option.name : option.enName}
              </option>
            ))}
          </select>
          <button
            type="button"
            className="xs-btn xs-btn--outline"
            aria-disabled={lobbyLoading || undefined}
            aria-busy={lobbyLoading || undefined}
            onClick={() => {
              if (lobbyLoading) return;
              setRefreshing(true);
              void room.reloadLobby();
            }}
          >
            <Swap words={refresh} now={refresh[refreshing && lobbyLoading ? 1 : 0]} />
          </button>
        </div>
        {lobbyError ? (
          <div className="xs-look-empty">
            <Said said={{ text: zh ? `未能读取大厅列表：${lobbyError}` : `Could not load the lobby: ${lobbyError}`, bad: true }} />
          </div>
        ) : !room.lobbyReady ? (
          <p className="xs-look-empty xs-muted">{zh ? '正在读取大厅列表…' : 'Loading the lobby…'}</p>
        ) : lobbyRooms.length === 0 ? (
          <p className="xs-look-empty xs-muted">{zh ? '这个玩法暂无等待玩家的公开房。' : 'No public rooms are waiting in this mode right now.'}</p>
        ) : (
          <ul className="xs-rows xs-room-list">{lobbyRows}</ul>
        )}
      </div>
    </>
  );
}

/**
 * 星枢开房：在正在运行的游戏里直接建房、改规则、移人、开局。
 * 标题说现在卡在哪一步；左边是一张规则单子，底下固定的操作行只有一个主按钮，写着下一步做什么：
 * 启动游戏、创建房间、开始对局。右边没在房间里时用来找别人的房间，在房间里就是各个座位。
 */
export function RoomPage() {
  const launch = useLaunch();
  const { zh, installationId } = launch;
  const room = useRoom(installationId, String(launch.account?.uid ?? ''), zh);
  const { state, snapshot, inLobby, inRoom, isHost, draft } = room;
  // 游戏里还能开这张单子上没有的玩法，那样的房间只看不改。
  const editable = isHost && OFFICIAL_MODES.some((option) => option.id === snapshot?.mode);
  const ask = useAsk(room);
  const said = useSaid(room);
  const { changed, undo, track, speed, roomLabelName } = useChanges(room, editable);
  const notes = useLaunchNotes();
  const connected = Boolean(state?.connected);
  const running = connected || (launch.action === 'running' && !launch.busy);
  // 游戏开着，但还没读到它在不在大厅、在不在房间里：先不下结论，免得单子闪一下又换成房间。
  const reading = room.checkingPlayer || (room.desktop && !state && running);
  // 开房要靠游戏里的星枢插件。游戏已经连上星枢的，说明插件在起作用。
  const issue = connected ? null : (launch.pluginIssue ?? (launch.conflict ? launch.blocker : null));
  // 插件只差文件认不认得、或者差进一次大厅的，启动游戏还有用；其余的启动了也开不了房，或者会被拦下。
  const launchHelps = !issue || issue.kind === 'files' || issue.kind === 'resource';
  // 游戏开着，插件却还没装：这一次的游戏里没有星枢，等不到连接，要退出重开。
  const startedWithout = running && !connected && launch.disk?.state === 'installable';
  // 进了大厅也开不了的，不能再说“先让游戏进入大厅”。
  const cannot = startedWithout || (issue !== null && issue.kind !== 'files');
  const failed = running || launch.busy || launch.conflict ? null : notes.error;

  const people = snapshot ? `${snapshot.players.length}/${snapshot.maxPlayers || 4}` : '';
  const full = snapshot !== null && snapshot.players.length >= seatCount(snapshot.maxPlayers);
  const headline = !room.desktop
    ? zh
      ? '开房要在电脑上的星枢里用。'
      : 'Rooms are run from the desktop app.'
    : reading
      ? zh
        ? '正在读取游戏状态…'
        : 'Checking on the game…'
      : inRoom && snapshot
        ? isHost
          ? zh
            ? `你的房间 #${snapshot.roomId} 开着，现在 ${people} 人。`
            : `Your room #${snapshot.roomId} is open, ${people} players.`
          : zh
            ? `你在房间 #${snapshot.roomId} 里，现在 ${people} 人。`
            : `You are in room #${snapshot.roomId}, ${people} players.`
        : inLobby
          ? zh
            ? '游戏已经在大厅了，开个什么房？'
            : 'The game is in the lobby. What room shall we open?'
          : connected
            ? zh
              ? '游戏现在不在大厅，回到大厅才能开房。'
              : 'The game is not in the lobby. Go back there to open a room.'
            : cannot
              ? zh
                ? '现在还不能开房。'
                : 'Rooms are not available right now.'
              : zh
                ? '先让游戏进入大厅，才能开房。'
                : 'Get the game to the lobby first.';

  const lead = inRoom ? (
    full ? (
      zh ? `座位已满，全部准备后${isHost ? '在这里' : '由房主'}开始对局。` : `Every seat is taken; ${isHost ? 'start here' : 'the host starts'} once everyone is ready.`
    ) : (
      zh ? `将邀请发给朋友，人到齐后${isHost ? '在这里' : '由房主'}开始对局。` : `Send the invite to friends; ${isHost ? 'start here' : 'the host starts'} once everyone is in.`
    )
  ) : issue ? (
    <>
      {pluginBlocks(issue, { zh: '开房', en: 'rooms' }, zh)}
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
  ) : running && !connected ? (
    zh ? '游戏正在运行。在游戏中登录并回到大厅后，即可在这里开房。' : 'The game is running. Once you sign in there and return to the main lobby, you can open a room here.'
  ) : (
    zh
      ? '房间直接在游戏中创建：星枢将你选择的规则发送给正在运行的游戏，创建完成后这里会显示房间号和各个座位。'
      : 'Rooms are created inside the running game: XingShu sends your rules to it, then shows the room number and seats here.'
  );

  // 移出成员的结果说在座位表下面，别的都说在操作行里。
  const aboutSeats = inRoom && ask.last.startsWith('kick:');
  const next = inLobby
    ? state?.playerId
      ? zh ? `游戏当前登录的是 UID ${state.playerId}。` : `The game is signed in as UID ${state.playerId}.`
      : ''
    : launch.busy
      ? launch.progressText
      : issue
        ? ''
        : startedWithout
          ? zh ? '需要先退出正在运行的游戏。' : 'Quit the running game first.'
          : running
            ? zh ? '游戏进入大厅后才能创建。' : 'Available once the game is in the lobby.'
            : !installationId && !launch.target.busy
              ? zh ? '选择游戏位置后，即可从这里启动游戏。' : 'Pick the game folder, then launch it from here.'
              : zh ? '启动时会带上星枢插件，进入大厅后即可创建房间。' : 'It starts with the XingShu plugin; once in the lobby you can create the room.';
  /** 操作行左边的两句：要开的是什么房、现在差什么；进了房间说的是人。 */
  const [summary, hint] = !inRoom || !snapshot
    ? [describe(room, zh), next]
    : changed
      ? zh ? ['改动尚未应用。', '房间仍使用原来的规则。'] : ['Changes not applied yet.', 'The room still has the old rules.']
      : whoIsMissing(snapshot, room.fillBots, zh);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (inRoom) {
      if (changed) ask.ask('modify', () => track(room.modify));
    } else if (inLobby) ask.ask('create', () => track(room.create));
  };

  const creating = ask.doing === 'create';
  const createWords = zh ? ['在游戏中创建房间', '正在创建房间…'] : ['Create the room in game', 'Creating…'];
  const applyWords = zh ? ['应用改动', '正在应用…'] : ['Apply changes', 'Applying…'];
  const startWords = zh ? ['开始对局', '正在开始…'] : ['Start the match', 'Starting…'];

  return (
    <div className="xs-page xs-duo xs-room" data-in={inRoom || undefined}>
      <header className="xs-look-head">
        <h1 className="xs-h-page">{headline}</h1>
        {room.desktop && !reading && (
          <p className="xs-muted" id="xs-room-lead">
            {lead}
          </p>
        )}
      </header>

      {room.desktop && !reading && (
        <form className="xs-room-form" onSubmit={submit}>
          <section className="xs-sheet" aria-labelledby="xs-room-rules">
            <h2 className="xs-sr" id="xs-room-rules">
              {inRoom ? (zh ? '房间规则' : 'Room rules') : zh ? '新房间的规则' : 'What kind of room'}
            </h2>
            {inRoom && snapshot && <Facts snapshot={snapshot} editable={editable} zh={zh} />}
            {(!inRoom || editable) && <Rules room={room} zh={zh} />}
          </section>

          <footer className="xs-room-foot">
            <div className="xs-room-say">
              <p className="xs-room-sum">{summary}</p>
              {said && !aboutSeats ? (
                <Said said={said}>
                  {said.modeClosed && draft.modeId !== 4 && !inRoom && (
                    <button
                      type="button"
                      className="xs-link xs-inline-link"
                      onClick={() => room.pickMode(4)}
                    >
                      {zh ? '切换为合作挑战' : 'Switch to Co-op'}
                    </button>
                  )}
                </Said>
              ) : failed ? (
                <Said said={{ text: failed.line, bad: true }}>
                  {failed.also && (
                    <Link className="xs-inline-link" to={failed.also.to}>
                      {failed.also.label}
                    </Link>
                  )}
                </Said>
              ) : (
                hint && (
                  <p className="xs-tool-said xs-muted" id="xs-room-hint">
                    <span>{hint}</span>
                  </p>
                )
              )}
            </div>

            <div className="xs-room-do">
              {inRoom ? (
                <>
                  <ConfirmButton
                    key={room.roomKey}
                    steady
                    className="xs-btn xs-btn--quiet"
                    label={ask.doing === 'exit' ? (zh ? '正在退出…' : 'Leaving…') : zh ? '退出房间' : 'Leave the room'}
                    confirmLabel={zh ? '再次点击，退出' : 'Click again to leave'}
                    disabled={Boolean(ask.doing)}
                    busy={ask.doing === 'exit'}
                    onConfirm={() => ask.ask('exit', room.exit)}
                  />
                  {/* 邀请只写这间房已确认的速度和标签。 */}
                  {changed ? (
                    <button type="button" className="xs-btn xs-btn--outline" aria-disabled={Boolean(ask.doing) || undefined} onClick={() => !ask.doing && undo()}>
                      {zh ? '撤销改动' : 'Undo'}
                    </button>
                  ) : room.invite && (
                    <CopyButton
                      className="xs-btn xs-btn--outline"
                      text={buildInviteCopyText({ ...room.invite, roomLabelName, speedName: SPEED_OPTIONS.find((option) => option.id === speed)?.label ?? '' }, zh)}
                      label={zh ? '复制邀请' : 'Copy invite'}
                      done={zh ? '邀请已复制' : 'Invite copied'}
                      zh={zh}
                    />
                  )}
                  {/* 有改动时先应用：这时直接开始，用的还是旧规则。 */}
                  {isHost && changed && (
                    <button key="apply" type="submit" className="xs-btn xs-btn--primary" aria-disabled={Boolean(ask.doing) || undefined} aria-busy={ask.doing === 'modify' || undefined}>
                      <Swap words={applyWords} now={applyWords[ask.doing === 'modify' ? 1 : 0]} />
                    </button>
                  )}
                  {isHost && !changed && (
                    <button
                      key="start"
                      type="button"
                      className="xs-btn xs-btn--primary"
                      aria-disabled={Boolean(ask.doing) || undefined}
                      aria-busy={ask.doing === 'start' || undefined}
                      onClick={() => ask.ask('start', room.start)}
                    >
                      <Swap words={startWords} now={startWords[ask.doing === 'start' ? 1 : 0]} />
                    </button>
                  )}
                </>
              ) : inLobby || (running && launchHelps) ? (
                <button
                  key="create"
                  type="submit"
                  className="xs-btn xs-btn--primary"
                  aria-disabled={!inLobby || Boolean(ask.doing) || undefined}
                  aria-busy={creating || undefined}
                  aria-describedby={inLobby ? undefined : next ? 'xs-room-hint' : 'xs-room-lead'}
                >
                  <Swap words={createWords} now={createWords[creating ? 1 : 0]} />
                </button>
              ) : launchHelps ? (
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
            </div>
          </footer>
        </form>
      )}

      {room.desktop && !reading && (
        <aside className="xs-room-side">
          {inRoom ? (
            <>
              <Seats room={room} ask={ask} said={aboutSeats ? said : null} zh={zh} />
              <details className="xs-fold">
                <summary>{zh ? '查找其他房间' : 'Find other rooms'}</summary>
                <div className="xs-room-others">
                  <Others room={room} zh={zh} />
                </div>
              </details>
            </>
          ) : (
            <section className="xs-room-others" aria-labelledby="xs-room-others">
              <h2 className="xs-h-section" id="xs-room-others">
                {zh ? '查找其他房间' : 'Find other rooms'}
              </h2>
              <Others room={room} zh={zh} />
            </section>
          )}
        </aside>
      )}
    </div>
  );
}
