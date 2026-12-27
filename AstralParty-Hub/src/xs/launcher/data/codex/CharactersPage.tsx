import { memo, useCallback, useEffect, useMemo, useRef, type ReactNode } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { gameCatalog, isPreviewCharacter, libraryCharacterName } from '../../../../shared/gameLibrary';
import type { HeroProgress, LibrarySkill, LibrarySkin } from '../../../../shared/gameLibrary';
import { Choice, Swap } from '../../controls';
import { Mark } from '../../Glyph';
import { useLaunch, useWatchGame } from '../../launchController';
import { usePluginGate } from '../../launchNotes';
import type { PluginIssue } from '../../pluginIssue';
import { useCameBack } from '../../trail';
import { accountChoices, cloudStage, libraryError, syncNote } from '../AccountBar';
import { LibraryGate } from '../LibraryGate';
import { sinceWords, whenWords } from '../matchWords';
import { loginExpired, saysExpired, useLibrary, type Library } from '../useLibrary';
import {
  ArtInstallation,
  characters,
  CodexCell,
  CodexNothing,
  CodexPage,
  CodexSide,
  CodexWall,
  Fact,
  GameArt,
  GameProse,
  isTyping,
  ModArt,
  ModArtBar,
  ModNote,
  near,
  ranked,
  useArtMods,
  useCells,
  useCodex,
  useKept,
  type ArtMods,
  type CodexCharacter,
} from './art';

type Section = 'skills' | 'growth' | 'bond' | 'skins' | 'archive' | 'emotes' | 'preview';
type Filter = 'all' | 'owned' | 'preview';

const released = characters.filter((character) => !isPreviewCharacter(character));
const releasedIds = new Set(released.map(character => character.id));
const maxBond = Math.max(...gameCatalog.favorLevels.map((level) => level.Id || 0), 0);
const defaultSkin = (character: CodexCharacter) => character.skins.find((skin) => skin.default) || character.skins[0];
const itemWords = (items: Record<string, number> | undefined, zh: boolean) =>
  Object.entries(items ?? {})
    .map(([id, count]) => `${gameCatalog.itemNames?.[id] || (zh ? `道具 #${id}` : `Item #${id}`)} × ${count}`)
    .join('、');

// 墙上按方向键只移动焦点，其他格不用重新找正在穿的皮肤和对应的模组图。
const CharacterTile = memo(function CharacterTile({
  character, hero, hasProgress, mods, needle, line, zh, open, ...cell
}: ReturnType<ReturnType<typeof useCells>['cell']> & {
  character: CodexCharacter; hero?: HeroProgress; hasProgress: boolean; mods: ArtMods;
  needle: string; line: string; zh: boolean; open: (id: number) => void;
}) {
  const skin = character.skins.find(entry => entry.index === hero?.skin) || defaultSkin(character);
  const image = skin?.image || character.image;
  const name = libraryCharacterName(character);
  const preview = isPreviewCharacter(character);
  return (
    <CodexCell
      shape="tall"
      name={name}
      needle={needle}
      note={
        line
          ? near(line, needle)
          : preview
            ? zh ? '未上线' : 'Unreleased'
            : !hasProgress
              ? character.title
              : hero
                ? zh ? `羁绊 ${hero.level} 级` : `Bond ${hero.level}`
                : zh ? '未拥有' : 'Not owned'
      }
      data-off={(hasProgress && !hero && !preview) || undefined}
      onClick={() => open(character.id)}
      {...cell}
    >
      <ModArt mods={mods} override={mods.pick(null, image)} asset={image} name={name} />
    </CodexCell>
  );
});

/** 角色图鉴：先是所有角色的一面墙，点一个进去看技能、成长、羁绊、皮肤和档案。 */
export function CharactersPage() {
  const codex = useCodex('characters');
  const { zh, hits } = codex;
  const blocker = usePluginGate();
  const library = useLibrary(false, 'inventory');
  const mods = useArtMods('character');
  const cameBack = useCameBack();
  const [params, setParams] = useSearchParams();
  const [filter, setFilter] = useKept<Filter>('characters.filter', 'all');

  const progress = library.account?.snapshot.heroes;
  const heroes = useMemo(() => {
    const index = new Map<number, HeroProgress>();
    for (const hero of progress ?? []) if (!index.has(hero.id)) index.set(hero.id, hero);
    return index;
  }, [progress]);
  const { pick, onlyReplaced } = mods;
  const replaced = useMemo(() => characters.filter(character => pick(character.id)), [pick]);
  const visible = useMemo(() => {
    const rows = ranked(onlyReplaced ? replaced : characters, hits?.character);
    if (filter === 'owned') return rows.filter(character => heroes.has(character.id));
    if (filter === 'preview') return rows.filter(isPreviewCharacter);
    return rows;
  }, [onlyReplaced, replaced, hits, filter, heroes]);

  const detailId = params.get('id');
  const detail = detailId ? characters.find(character => String(character.id) === detailId) : undefined;
  const open = useCallback((id: number, replace = false) => setParams({ id: String(id) }, { replace }), [setParams]);

  // 从一个角色返回来时，键盘接着从刚才看的那一格走。
  const keys = useMemo(() => visible.map(character => String(character.id)), [visible]);
  const cells = useCells(keys, '');
  const seen = useRef(0);
  const opened = detail?.id ?? 0;
  useEffect(() => {
    if (opened) seen.current = opened;
    else if (seen.current && cameBack) cells.comeBack(String(seen.current));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [opened]);

  if (detail) {
    const order = visible.length > 1 && visible.includes(detail) ? visible : characters;
    return (
      <ArtInstallation.Provider value={codex.installationId}>
        <Character detail={detail} hero={heroes.get(detail.id)} library={library} mods={mods} needle={codex.needle} order={order} zh={zh} onOpen={(id) => open(id, true)} />
      </ArtInstallation.Provider>
    );
  }

  const ownedCount = progress?.filter(hero => releasedIds.has(hero.id)).length;
  const filters: Array<[Filter, string]> = [
    ['all', zh ? '全部' : 'All'],
    ['owned', zh ? '已拥有' : 'Owned'],
  ];
  if (characters.length > released.length) filters.push(['preview', zh ? '未上线' : 'Unreleased']);
  // 没有账号资料，就不知道拥有哪些。
  const unknown = filter === 'owned' && !progress;

  return (
    <CodexPage
      codex={codex}
      title={
        ownedCount !== undefined
          ? zh ? `${released.length} 个角色里，你有 ${ownedCount} 个。` : `You own ${ownedCount} of ${released.length} characters.`
          : zh ? `一共 ${released.length} 个角色。` : `${released.length} characters.`
      }
      // 资料读不到、登录过期时也要说一声：点一下同步，标出的“已拥有”就全没了，不说原因会以为是坏了。
      corner={(progress || (!unknown && (library.error || loginExpired(library.notice)))) && <SyncCorner library={library} issue={blocker} zh={zh} />}
      mods={<ModArtBar mods={mods} count={replaced.length} unit="个" zh={zh} />}
      filters={<Choice<Filter> label={zh ? '显示范围' : 'Show'} value={filter} options={filters} onChange={setFilter} />}
      hint={zh ? '搜索名称、称号或技能' : 'Search names, titles, skills'}
      count={unknown ? '' : zh ? `${visible.length} 个` : `${visible.length}`}
      view={`${filter} ${mods.onlyReplaced}`}
      onEnter={(key) => {
        if (key === 'Enter' && hits && visible.length) open(visible[0].id);
        else cells.enter();
      }}
    >
      {unknown ? (
        <Unknown library={library} issue={blocker} zh={zh} />
      ) : visible.length ? (
        <div {...cells.area}>
          <CodexWall
            rows={visible}
            hits={hits?.character}
            label={zh ? '角色' : 'Characters'}
            mentioned={zh ? '技能中提到' : 'Mentioned in skills'}
            className="xs-codex-grid xs-codex-grid--tall"
          >
            {(character, line) => (
              <CharacterTile
                character={character}
                hero={heroes.get(character.id)}
                hasProgress={!!progress}
                mods={mods}
                needle={codex.needle}
                line={line}
                zh={zh}
                open={open}
                {...cells.cell(String(character.id))}
              />
            )}
          </CodexWall>
        </div>
      ) : (
        <CodexNothing
          codex={codex}
          what={zh ? '角色' : 'characters'}
          behind={hits?.character.size ?? 0}
          onReset={() => {
            setFilter('all');
            mods.setOnlyReplaced(false);
          }}
        />
      )}
    </CodexPage>
  );
}

/** 同步过以后，标题右边写着上次是什么时候同步的，旁边一个不抢眼的按钮再同步一次。没读到资料时，只说原因和下一步。 */
function SyncCorner({ library, issue, zh }: { library: Library; issue: PluginIssue | null; zh: boolean }) {
  const { account, busy, notice, session, isCloud, retry, retrying } = library;
  const { action } = useLaunch();
  useWatchGame();
  const choices = accountChoices(library, zh);
  const several = choices.length > 1;
  // 有好几个账号，但还没选过，或者选的那个这次没读到：说不出看的是谁，就请人去选。
  const current = choices.find((choice) => choice.key === library.key);
  const canSync = Boolean(session) || isCloud;
  const how = syncNote(library, zh, issue);
  // 现在同步不了，或者游戏正开着、从云端同步又要代为登录：不等人指过来，一直写着。
  const warn = !canSync || (!session && action === 'running');
  const error = libraryError(library);
  const said = notice || cloudStage(library, zh) || error || (warn ? how : '');
  // 登录过期以后，刷新多少次也读不到云端，要先重新登录。游戏连着时还能从游戏同步，先把那次同步的结果说完。
  const expired = saysExpired(notice) || ((Boolean(error) || !account) && loginExpired(notice) && !(session && notice));
  const words = zh ? ['同步游戏数据', '正在同步…'] : ['Sync game data', 'Syncing…'];
  const again = zh ? ['刷新', '正在刷新…'] : ['Refresh', 'Refreshing…'];
  return (
    <div className="xs-codex-sync">
      <p data-brief={!said || undefined}>
        <span>
          {several && current && `${current.name}${zh ? '，' : ', '}`}
          {account && (zh ? `上次同步于${sinceWords(account.observedAt)}` : `${several && current ? 'last' : 'Last'} synced ${whenWords(account.observedAt, false)}`)}
          {several && (
            <Link className="xs-link xs-inline-link" to="/player/profile">
              {current ? (zh ? '更换账号' : 'Change') : zh ? '选择账号' : 'Pick an account'}
            </Link>
          )}
        </span>
        <span id="xs-codex-sync-line" role="status">
          {expired ? (
            <>
              <span className="xs-codex-sync-long">
                {zh ? '游戏账号的登录已过期，重新登录后才能从云端同步。' : 'The game account sign-in has expired.'}
              </span>
              <span className="xs-codex-sync-short">{zh ? '登录已过期' : 'Sign-in expired'}</span>
              <Link className="xs-link xs-inline-link" to="/player/accounts">
                {zh ? '重新登录' : 'Sign in again'}
              </Link>
            </>
          ) : (
            said || how
          )}
          {!busy && !expired && (!account || said.includes('刷新') || (error && said === error)) && (
            <button type="button" className="xs-link xs-inline-link" aria-disabled={retrying || undefined} aria-busy={retrying || undefined} onClick={() => void retry()}>
              <Swap words={again} now={again[retrying ? 1 : 0]} />
            </button>
          )}
        </span>
      </p>
      {(account || canSync) && (
        <button
          type="button"
          className="xs-btn xs-btn--quiet"
          aria-describedby="xs-codex-sync-line"
          aria-disabled={busy || !canSync || undefined}
          aria-busy={busy || undefined}
          onClick={() => !busy && canSync && void library.sync()}
        >
          <Swap words={words} now={words[busy ? 1 : 0]} />
        </button>
      )}
    </div>
  );
}

/** 选了“已拥有”，但还没有账号资料：先说到哪一步了，再给一条走得下去的路。 */
function Unknown({ library, issue, zh }: { library: Library; issue: PluginIssue | null; zh: boolean }) {
  const titles: Record<Library['phase'], [string, string]> = {
    reading: ['正在读取你的账号资料…', 'Reading your account data…'],
    failed: ['未能读取账号资料。', 'Your account data could not be read.'],
    none: ['还不知道你拥有哪些角色。', 'Your characters are not known yet.'],
    sync: ['这个账号还没有同步过。', 'This account has not been synced yet.'],
    pick: ['请选择要看哪个账号。', 'Pick an account to look at.'],
    ready: ['', ''],
  };
  const reading = library.phase === 'reading';
  return (
    <section className="xs-codex-unknown" data-wait={reading || undefined}>
      <h2 className="xs-figure-line">{titles[library.phase][zh ? 0 : 1]}</h2>
      {!reading && <LibraryGate library={library} zh={zh} issue={issue} />}
    </section>
  );
}

// -- 一个角色 -------------------------------------------------------------------

function Character({
  detail,
  hero,
  library,
  mods,
  needle,
  order,
  zh,
  onOpen,
}: {
  detail: CodexCharacter;
  hero?: HeroProgress;
  library: Library;
  mods: ArtMods;
  needle: string;
  /** 上一个、下一个照这个顺序走。 */
  order: CodexCharacter[];
  zh: boolean;
  onOpen: (id: number) => void;
}) {
  const { account } = library;
  const [section, setSection] = useKept<Section>('characters.section', 'skills');
  const [picked, setPicked] = useKept<number>('characters.skin', 0);

  const name = libraryCharacterName(detail);
  const preview = isPreviewCharacter(detail);
  const skin = detail.skins.find((entry) => entry.id === picked) || detail.skins.find((entry) => entry.index === hero?.skin) || defaultSkin(detail);
  const image = skin?.image || detail.image;
  const skinMod = mods.pick(null, image);
  // 皮肤都叫“某某-角色名”，在这一页里后半截是多余的。
  const skinName = (entry: LibrarySkin) => (entry.name.endsWith(`-${name}`) ? entry.name.slice(0, -name.length - 1) : entry.name);
  const skinOwned = (entry: LibrarySkin) =>
    !account
      ? ''
      : account.snapshot.skins.includes(entry.id) || (!!hero && (entry.default || hero.skin === entry.index))
        ? zh ? '已拥有' : 'Owned'
        : zh ? '未拥有' : 'Not owned';

  const at = order.indexOf(detail);
  const beside = (by: number) => order[(at + by + order.length) % order.length];
  const step = (by: number) => onOpen(beside(by).id);
  const latest = useRef(step);
  useEffect(() => {
    latest.current = step;
  });
  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      const by = { ArrowLeft: -1, ArrowRight: 1 }[event.key];
      if (!by || event.defaultPrevented || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return;
      if (isTyping(event.target) || document.querySelector('.xs-dialog-backdrop')) return;
      event.preventDefault();
      latest.current(by);
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const sections: Array<[Section, string, string?]> = [
    ['skills', zh ? '技能' : 'Skills'],
    ['growth', zh ? '成长' : 'Growth'],
    ['bond', zh ? '羁绊' : 'Bond'],
    ['skins', zh ? '皮肤' : 'Skins', String(detail.skins.length)],
    ['archive', zh ? '档案' : 'Story'],
  ];
  if (detail.emotes?.length) sections.push(['emotes', zh ? '表情' : 'Emotes', String(detail.emotes.length)]);
  if (detail.preview) sections.push(['preview', zh ? '预装配置' : 'Preloaded data']);
  const shown = sections.some(([id]) => id === section) ? section : 'skills';

  const neighbour = (by: -1 | 1) => {
    const one = libraryCharacterName(beside(by));
    const words = zh ? `${by < 0 ? '上' : '下'}一个角色：${one}` : `${by < 0 ? 'Previous' : 'Next'} character: ${one}`;
    return (
      <button
        type="button"
        className="xs-btn xs-btn--outline"
        aria-label={words}
        title={zh ? `${words}（${by < 0 ? '左' : '右'}方向键）` : `${words} (${by < 0 ? 'left' : 'right'} arrow key)`}
        onClick={() => step(by)}
      >
        {by < 0 && <Mark name="back" />}
        <span>{one}</span>
        {by > 0 && <Mark name="arrow" />}
      </button>
    );
  };

  return (
    <div className="xs-page xs-page--pick xs-codex-one">
      <div className="xs-page-main">
        <header>
          <h1 className="xs-h-page">
            {preview
              ? zh ? `${name}，还没上线。` : `${name}, not released yet.`
              : !account
                ? detail.title ? `${name}，${detail.title}。` : name
                : hero
                  ? zh ? `${name}，羁绊 ${hero.level} 级${hero.level >= maxBond ? '，已经满了' : ''}。` : `${name}, bond level ${hero.level}.`
                  : zh ? `${name}，你还没有这个角色。` : `${name}. You do not own this character yet.`}
          </h1>
          <dl className="xs-codex-stats">
            {!!account && !preview && detail.title && (
              <div>
                <dt className="xs-sr">{zh ? '称号' : 'Title'}</dt>
                <dd>{detail.title}</dd>
              </div>
            )}
            <Stat name={zh ? '攻击' : 'Attack'} value={detail.attack} />
            <Stat name={zh ? '防御' : 'Defense'} value={detail.defense} />
            <Stat name={zh ? '生命' : 'HP'} value={detail.hp} />
          </dl>
          {preview && (
            <p className="xs-note xs-look-note">
              {zh
                ? '这是游戏预装的角色。以下数值、技能和成长均为预装内容，名称和完整效果尚未公布，正式上线前可能调整。'
                : 'This character is preloaded ahead of release. Everything below is preliminary and may change.'}
            </p>
          )}
        </header>
        <Choice<Section> label={zh ? '显示内容' : 'Show'} value={shown} options={sections} onChange={setSection} />

        {shown === 'skills' && <Skills detail={detail} preview={preview} needle={needle} zh={zh} />}
        {shown === 'growth' && <Growth detail={detail} hero={hero} zh={zh} />}
        {shown === 'bond' && <Bond detail={detail} hero={hero} zh={zh} />}
        {shown === 'skins' && (
          <Skins
            detail={detail}
            hero={hero}
            mods={mods}
            shown={skin}
            words={(entry) => [skinName(entry), skinOwned(entry)]}
            zh={zh}
            onPick={(entry) => setPicked(entry.id)}
          />
        )}
        {shown === 'archive' && (
          <section className="xs-codex-stack">
            <GameProse text={detail.biography || detail.comment} empty={zh ? '游戏尚未提供这个角色的档案。' : 'No profile yet.'} />
            {detail.biography && <GameProse text={detail.comment} />}
          </section>
        )}
        {shown === 'emotes' && (
          <ul className="xs-codex-grid xs-codex-grid--emotes">
            {detail.emotes?.map((emote) => (
              <li key={emote.id} className="xs-codex-still">
                <span className="xs-codex-thumb" aria-hidden="true">
                  <GameArt asset={emote.image} name={emote.name} />
                </span>
                {/* 名字都是“称号＋表情几”，这里只留后半截。 */}
                <span className="xs-codex-note">{emote.name.replace(detail.title, '')}</span>
              </li>
            ))}
          </ul>
        )}
        {shown === 'preview' && <Preloaded detail={detail} zh={zh} />}
      </div>

      <CodexSide id={String(detail.id)} label={zh ? `${name}的立绘` : `${name} art`}>
        <div className="xs-codex-figure xs-codex-figure--tall">
          <ModArt key={`${detail.id}:${skin?.id}`} mods={mods} override={skinMod} asset={image} name={skin?.name || name} preview />
        </div>
        {/* 紧挨着立绘：立绘高矮不变，一直点“下一个”，按钮也不会从指针底下跑掉。 */}
        <div className="xs-codex-beside">
          {neighbour(-1)}
          {neighbour(1)}
        </div>
        {skin && (
          <p className="xs-codex-skin">
            <strong>{skinName(skin)}</strong>
            <span>{skinOwned(skin)}</span>
          </p>
        )}
        {skin?.description && skin.description !== skinName(skin) && <GameProse text={skin.description} />}
        <ModNote override={skinMod} other={mods.pick(detail.id)} showing={mods.showMod} zh={zh} />
      </CodexSide>
    </div>
  );
}

function Stat({ name, value }: { name: string; value: number }) {
  return (
    <div>
      <dt>{name}</dt>
      <dd>
        <b>{value}</b>
      </dd>
    </div>
  );
}

/** 两栏里的一栏：一条粗线带标题，下面是内容。 */
function Column({ title, aside, children }: { title: string; aside?: ReactNode; children: ReactNode }) {
  return (
    <section className="xs-codex-column">
      <h2>
        {title}
        {aside && <span>{aside}</span>}
      </h2>
      {children}
    </section>
  );
}

const sameSkill = (a?: LibrarySkill, b?: LibrarySkill) =>
  !!a && !!b && a.name === b.name && a.description === b.description && a.cooldown === b.cooldown && a.kind === b.kind;

/**
 * 两种模式的技能并排放：很多角色只有一两处不同，切来切去看不出差在哪。
 * 完全一样的合成一份，个别一样的在右边写明“与标准模式相同”。
 */
function Skills({ detail, preview, needle, zh }: { detail: CodexCharacter; preview: boolean; needle: string; zh: boolean }) {
  const { skills, pveSkills } = detail;
  const names = zh ? ['标准模式', '合作挑战'] : ['Standard', 'Co-op'];
  const list = (rows: LibrarySkill[], twin?: LibrarySkill[]) =>
    rows.length ? (
      rows.map((skill, index) => (
        <Skill
          key={skill.id}
          skill={skill}
          same={sameSkill(skill, twin?.[index])}
          before={rows.slice(0, index).map((one) => one.description).join('')}
          preview={preview}
          needle={needle}
          zh={zh}
        />
      ))
    ) : (
      <p className="xs-codex-text xs-muted">{zh ? '游戏未提供这个模式下的技能。' : 'No skills listed for this mode.'}</p>
    );
  if (skills.length && skills.length === pveSkills.length && skills.every((skill, index) => sameSkill(skill, pveSkills[index]))) {
    return (
      <Column title={zh ? `${names[0]}和${names[1]}` : `${names[0]} and ${names[1]}`} aside={zh ? '两种模式的技能相同' : 'Same in both'}>
        {list(skills)}
      </Column>
    );
  }
  return (
    <div className="xs-codex-pair xs-codex-pair--rows" style={{ '--rows': Math.max(skills.length, pveSkills.length, 1) + 1 } as object}>
      <Column title={names[0]}>{list(skills)}</Column>
      <Column title={names[1]}>{list(pveSkills, skills)}</Column>
    </div>
  );
}

function Skill({
  skill,
  same,
  before,
  preview,
  needle,
  zh,
}: {
  skill: LibrarySkill;
  same: boolean;
  /** 这一栏里排在它上面的技能说明。 */
  before: string;
  preview: boolean;
  needle: string;
  zh: boolean;
}) {
  return (
    <article className="xs-codex-entry">
      <h3>
        {skill.name || (zh ? `技能 #${skill.id}` : `Skill #${skill.id}`)}
        {skill.kind && <span className="xs-tag xs-tag--plain">{skill.kind === 'active' ? (zh ? '主动' : 'Active') : zh ? '被动' : 'Passive'}</span>}
        {skill.cooldown > 0 && (
          <span className="xs-tag xs-tag--plain">
            {zh ? `冷却 ${skill.cooldown} 回合` : `${skill.cooldown}-turn cooldown`}
            {preview ? (zh ? '（暂定）' : ' (tentative)') : ''}
          </span>
        )}
      </h3>
      {same ? (
        <p className="xs-codex-text xs-muted">{zh ? '与标准模式相同。' : 'Same as in standard.'}</p>
      ) : (
        <GameProse text={skill.description} needle={needle} before={before} empty={zh ? '游戏尚未提供这个技能的效果说明。' : 'No description yet.'} />
      )}
      {preview && (!!skill.params?.length || !!skill.buffs?.length) && (
        <details className="xs-fold">
          <summary>{zh ? '预装参数和相关状态' : 'Preloaded parameters and states'}</summary>
          {!!skill.params?.length && (
            <p className="xs-codex-text">
              {zh ? `参数：${skill.params.join(' / ')}。各数字的含义尚未公布，请勿按顺序推测。` : `Parameters: ${skill.params.join(' / ')}. Their meaning is not published yet.`}
            </p>
          )}
          {skill.buffs?.map((buff) => (
            <div key={buff.id}>
              <strong>{buff.name || (zh ? `状态 #${buff.id}` : `State #${buff.id}`)}</strong>
              <GameProse text={buff.description} empty={zh ? '暂无状态说明。' : 'No description yet.'} />
            </div>
          ))}
        </details>
      )}
    </article>
  );
}

/** 一级一行：到了的前面是实心方块，没到的是空心的。没有账号资料时不画。 */
function Level({ level, reached, zh, children }: { level: number; reached?: boolean; zh: boolean; children: ReactNode }) {
  return (
    <tr data-reached={reached}>
      <th scope="row">
        <span>
          {zh ? `${level} 级` : level}
          {reached && <span className="xs-sr">{zh ? '，已达到' : ', reached'}</span>}
        </span>
      </th>
      {children}
    </tr>
  );
}

function Growth({ detail, hero, zh }: { detail: CodexCharacter; hero?: HeroProgress; zh: boolean }) {
  const level = typeof hero?.pveLevel === 'number' ? hero.pveLevel : undefined;
  const { pvePotential: potential } = detail;
  const unlocked = potential?.id !== undefined ? hero?.potential?.includes(potential.id) : undefined;
  const materials = itemWords(potential?.materials, zh);
  return (
    <div className="xs-codex-pair">
      <Column
        title={zh ? '合作挑战成长' : 'Co-op growth'}
        aside={
          level === undefined
            ? zh ? '与羁绊等级分开计算' : 'Separate from bond'
            : zh ? `你在 ${level} 级${typeof hero?.pveExp === 'number' ? `，经验 ${hero.pveExp}` : ''}` : `You are at ${level}`
        }
      >
        {detail.pveProgression?.length ? (
          <table className="xs-codex-levels">
            <tbody>
              {detail.pveProgression.map((entry) => (
                <Level key={entry.level} level={entry.level} reached={level === undefined ? undefined : level >= entry.level} zh={zh}>
                  <td>
                    <GameProse text={entry.description} />
                  </td>
                </Level>
              ))}
            </tbody>
          </table>
        ) : (
          <p className="xs-codex-text xs-muted">{zh ? '游戏未提供这个角色的成长效果。' : 'No growth effects listed.'}</p>
        )}
      </Column>
      {potential && (potential.description || potential.skills?.length) && (
        <Column title={zh ? '潜能激发' : 'Potential'} aside={unlocked === undefined ? undefined : unlocked ? (zh ? '已激发' : 'Unlocked') : zh ? '未激发' : 'Locked'}>
          <article className="xs-codex-entry">
            <GameProse text={potential.description} />
            {potential.requiredLevel !== undefined && (
              <Fact name={zh ? '激发条件' : 'Needs'}>{zh ? `合作挑战成长达到 ${potential.requiredLevel} 级` : `Co-op growth level ${potential.requiredLevel}`}</Fact>
            )}
            {materials && <Fact name={zh ? '所需材料' : 'Materials'}>{materials}</Fact>}
          </article>
          {potential.skills?.map((skill) => (
            <article className="xs-codex-entry" key={skill.id}>
              <h3>{skill.name}</h3>
              <GameProse text={skill.description} />
            </article>
          ))}
        </Column>
      )}
    </div>
  );
}

function Bond({ detail, hero, zh }: { detail: CodexCharacter; hero?: HeroProgress; zh: boolean }) {
  if (!detail.hasBond) return <p className="xs-codex-text xs-muted">{zh ? '这个角色没有羁绊。' : 'This character has no bond.'}</p>;
  const materials = itemWords(detail.breakthrough.NeedMaterials, zh);
  const rewards = itemWords(detail.breakthrough.Rewards, zh);
  return (
    <div className="xs-codex-pair">
      <Column title={zh ? '等级奖励' : 'Level rewards'} aside={hero && (zh ? `你在 ${hero.level} 级，经验 ${hero.exp}` : `You are at ${hero.level}, ${hero.exp} exp`)}>
        <table className="xs-codex-levels">
          <tbody>
            {gameCatalog.favorLevels.map((level) => {
              const id = level.Id || 0;
              if (id <= 0) return null;
              const items = itemWords(detail.bondRewards.find((reward) => reward.FavorLevel === id)?.Rewards, zh);
              return (
                <Level key={id} level={id} reached={hero && hero.level >= id} zh={zh}>
                  <td>{items || <span className="xs-muted">{zh ? '没有道具奖励' : 'No items'}</span>}</td>
                  <td>{level.NeedExp ? (zh ? `升级需 ${level.NeedExp} 经验` : `${level.NeedExp} exp to level up`) : zh ? '最高等级' : 'Top level'}</td>
                </Level>
              );
            })}
          </tbody>
        </table>
      </Column>
      {(materials || rewards) && (
        <Column title={zh ? '羁绊突破' : 'Breakthrough'} aside={hero && (hero.breakthrough ? (zh ? '已突破' : 'Done') : zh ? '尚未突破' : 'Not yet')}>
          <article className="xs-codex-entry">
            {materials && <Fact name={zh ? '所需材料' : 'Materials'}>{materials}</Fact>}
            {rewards && <Fact name={zh ? '突破奖励' : 'Rewards'}>{rewards}</Fact>}
          </article>
        </Column>
      )}
    </div>
  );
}

function Skins({
  detail,
  hero,
  mods,
  shown,
  words,
  zh,
  onPick,
}: {
  detail: CodexCharacter;
  hero?: HeroProgress;
  mods: ArtMods;
  shown?: LibrarySkin;
  /** 这套皮肤叫什么、有没有。 */
  words: (entry: LibrarySkin) => [string, string];
  zh: boolean;
  onPick: (entry: LibrarySkin) => void;
}) {
  const cells = useCells(
    detail.skins.map((entry) => String(entry.id)),
    String(shown?.id),
    (key) => onPick(detail.skins.find((entry) => String(entry.id) === key)!),
  );
  return (
    <>
      {detail.skins.some((entry) => mods.pick(null, entry.image)) && <ModArtBar mods={mods} zh={zh} />}
      <div {...cells.area}>
        <ul className="xs-codex-grid xs-codex-grid--tall">
          {detail.skins.map((entry) => {
            const [name, owned] = words(entry);
            return (
              <li key={entry.id}>
                <CodexCell
                  shape="tall"
                  name={name}
                  note={hero?.skin === entry.index ? (zh ? '游戏中正在使用' : 'In use') : owned}
                  aria-pressed={shown?.id === entry.id}
                  onClick={() => onPick(entry)}
                  {...cells.cell(String(entry.id))}
                >
                  <ModArt mods={mods} override={mods.pick(null, entry.image)} asset={entry.image} name={name} preview />
                </CodexCell>
              </li>
            );
          })}
        </ul>
      </div>
    </>
  );
}

function Preloaded({ detail, zh }: { detail: CodexCharacter; zh: boolean }) {
  const { preview } = detail;
  if (!preview) return null;
  return (
    <section className="xs-codex-stack">
      <p className="xs-codex-text">
        {zh
          ? `已预装：${detail.skills.length} 个标准技能，${detail.pveSkills.length} 个合作技能，${detail.pveProgression?.length || 0} 级成长，${preview.skinSlots} 个皮肤位，${preview.emoteSlots} 个表情位。`
          : `Preloaded: ${detail.skills.length} standard skills, ${detail.pveSkills.length} co-op skills, ${detail.pveProgression?.length || 0} growth levels.`}
      </p>
      <p className="xs-codex-text">
        {zh ? '仍缺少：' : 'Missing: '}
        {preview.missing.join('、') || (zh ? '无' : 'nothing')}
      </p>
      {preview.placeholderReferences.length > 0 && (
        <details className="xs-fold">
          <summary>{zh ? '配置中借用其他角色占位的条目' : 'Placeholder references in the config'}</summary>
          {preview.placeholderReferences.map((reference, index) => (
            <article className="xs-codex-entry" key={`${reference.field}:${index}`}>
              <h3>
                {reference.field}：{String(reference.value)}
              </h3>
              <p className="xs-codex-text">{reference.reason}</p>
            </article>
          ))}
        </details>
      )}
    </section>
  );
}
