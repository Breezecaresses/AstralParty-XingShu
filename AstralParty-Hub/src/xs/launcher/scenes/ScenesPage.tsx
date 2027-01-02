import { useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { counted } from '../counted';
import { useCells } from '../data/codex/art';
import { useLaunch } from '../launchController';
import { type Album, album } from './album';
import { useDockFigures } from './dockFigures';
import { replayed, useMedalCase } from './medals/case';
import MedalsPage from './medals/MedalsPage';
import { RARE } from './rare';
import { beatOf, type Scene } from './scene';
import ScenePicture from './ScenePicture';
import { SCENES } from './scenes';
import type { Season } from './season';
import { Halved, whenText } from './words';

const GROUPS: Array<[season: Season, zh: string, en: string]> = [
  ['winter', '冬天', 'Winter'],
  ['spring', '春节', 'Spring Festival'],
];

/** 还没看过的，说什么时候会出现，不说画的是什么。 */
function hint(scene: Scene, zh: boolean): string {
  if (scene.day) {
    const [month, day] = scene.day.split('-').map(Number);
    return zh ? `${month} 月 ${day} 日当天出现` : `Appears on ${new Date(2027, month - 1, day).toLocaleDateString('en-US', { month: 'long', day: 'numeric' })}`;
  }
  if (scene.season === 'spring') return zh ? '小年到元宵节出现' : 'Appears around the Spring Festival';
  return zh ? '元旦到元宵节出现' : 'Appears from New Year to the Lantern Festival';
}

const Rare = () => (
  <span className="xs-scene-rare" aria-hidden="true">
    <svg viewBox="0 0 24 24">
      <path d="M12 1.5 14.8 9.2 22.5 12 14.8 14.8 12 22.5 9.2 14.8 1.5 12 9.2 9.2Z" />
    </svg>
  </span>
);

/** 从头演一遍，演完停在最好看的那一拍。round 是第几次点，零是还没点过，只看画面。 */
function Player({ scene, round }: { scene: Scene; round: number }) {
  const [beat, setBeat] = useState(round ? 0 : scene.still);
  useEffect(() => {
    if (!round) return undefined;
    let at = 0;
    const timer = window.setInterval(() => {
      if (document.hidden) return;
      at += 1;
      if (at < scene.beats) return setBeat(at);
      window.clearInterval(timer);
      setBeat(scene.still);
    }, beatOf(scene));
    return () => window.clearInterval(timer);
  }, [scene, round]);
  return <ScenePicture scene={scene} beat={beat} />;
}

/** 右边：放大了再演一遍。有看过的隐藏款，下面多一行。 */
function Side({ scene, seen, rare, round, play, zh }: { scene: Scene; seen: Album; rare: boolean; round: number; play: (id: string, rare: boolean) => void; zh: boolean }) {
  const twin = RARE.find((one) => one.from === scene.id && seen[one.id]);
  const now = rare && twin ? twin : scene;
  const other = now === scene ? twin : scene;
  const name = (one: Scene) => (zh ? one.name.zh : one.name.en);
  return (
    <aside className="xs-page-side xs-scene-side" aria-label={zh ? '选中的场景' : 'Selected scene'}>
      <div className="xs-scene-big">
        <Player key={`${now.id} ${round}`} scene={now} round={round} />
        {now !== scene && <Rare />}
      </div>
      <div>
        <h2 className="xs-scene-name">{name(now)}</h2>
        <p className="xs-scene-day">
          {now !== scene && (zh ? '隐藏款，' : 'Rare. ')}
          {zh ? `第一次看到：${whenText(seen[now.id], zh)}` : `First seen on ${whenText(seen[now.id], zh)}`}
        </p>
      </div>
      <button type="button" className="xs-btn xs-btn--primary" onClick={() => play(scene.id, now !== scene)}>
        {zh ? '再看一遍' : 'Watch again'}
      </button>
      {other && (
        <div className="xs-scene-other">
          {other !== scene && <Rare />}
          <span>
            <strong>{other === scene ? (zh ? '平常款' : 'Ordinary') : zh ? '隐藏款' : 'Rare'}</strong>
            {name(other)}
          </span>
          <button type="button" className="xs-btn xs-btn--outline xs-btn--sm" aria-label={zh ? `播放：${name(other)}` : `Play: ${name(other)}`} onClick={() => play(scene.id, other !== scene)}>
            {zh ? '播放' : 'Play'}
          </button>
        </div>
      )}
    </aside>
  );
}

/**
 * 彩蛋收藏：启动栏上的小场景，看过的点一下再演一遍，没看过的只有轮廓和一句提示。
 * 隐藏款没看过就一个字也不提，看过了才在它变来的那一格上多一个角标。
 */
function Collection() {
  const { zh } = useLaunch();
  const [seen] = useState(album);
  const [figures] = useDockFigures();
  const known = useMemo(() => SCENES.filter((scene) => seen[scene.id]), [seen]);
  const [on, setOn] = useState({ id: known[0]?.id ?? '', rare: false, round: 0 });
  const picked = known.find((scene) => scene.id === on.id);
  const play = (id: string, rare = false) => {
    setOn((was) => ({ id, rare, round: was.round + 1 }));
    replayed();
  };
  // 没看过的也能走到：只在看过的之间跳，隔得远的就按不到了。
  const cells = useCells(SCENES.map((scene) => scene.id), on.id);
  const more = known.length === SCENES.length && RARE.some((one) => !seen[one.id]);

  return (
    <div className="xs-page xs-page--pick">
      <div className="xs-page-main">
        <header>
          <h1 className="xs-h-page">
            {known.length
              ? zh ? <Halved head="启动栏上的小场景，" tail={`你看过 ${known.length} 个。`} /> : `You have seen ${counted(known.length, 'launch bar scene')}.`
              : zh ? <Halved head="启动栏上的小场景，" tail="你还没有看过。" /> : 'You have not seen any launch bar scenes yet.'}
          </h1>
          <p className="xs-scene-lead">
            {!figures
              ? zh ? '小场景现在是关闭的。过节时可以在设置的“反馈与关于”里打开。' : 'The scenes are turned off. During the holidays you can turn them on in Settings, under “Feedback and about”.'
              : known.length
                ? zh ? '点一个再看一遍。没看过的，过节时留意底部的启动栏。' : 'Pick one to watch it again. For the others, keep an eye on the launch bar during the holidays.'
                : zh ? '过节时打开启动器，底部的启动栏上会有一个，每次不一样。看过的会留在这里。' : 'During the holidays the launch bar shows one each time you open the launcher. Those you have seen stay here.'}
            {figures && known.length < SCENES.length && <span className="xs-scene-narrow">{zh ? '窗口太窄时不显示，拉宽一些就会出现。' : ' It needs a wider window than this one.'}</span>}
          </p>
        </header>
        <div {...cells.area}>
          {GROUPS.map(([season, titleZh, titleEn]) => {
            const all = SCENES.filter((scene) => scene.season === season);
            return (
              <section key={season} aria-labelledby={`xs-scenes-${season}`}>
                <h2 className="xs-h-section xs-scene-group" id={`xs-scenes-${season}`}>
                  {zh ? titleZh : titleEn}
                  <i>{`${all.filter((scene) => seen[scene.id]).length} / ${all.length}`}</i>
                </h2>
                <ul className="xs-scenes">
                  {all.map((scene) => {
                    const rare = RARE.some((one) => one.from === scene.id && seen[one.id]);
                    return (
                      <li key={scene.id}>
                        {seen[scene.id] ? (
                          <button type="button" className="xs-scene" aria-pressed={scene === picked} aria-label={`${zh ? scene.name.zh : scene.name.en}${rare ? (zh ? '（有隐藏款）' : ' (with a rare one)') : ''}`} onClick={() => play(scene.id)} {...cells.cell(scene.id)}>
                            <span className="xs-scene-art">
                              <ScenePicture scene={scene} />
                              {rare && <Rare />}
                            </span>
                            <span>{zh ? scene.name.zh : scene.name.en}</span>
                          </button>
                        ) : (
                          <div className="xs-scene xs-scene--locked" role="button" aria-disabled="true" {...cells.cell(scene.id)}>
                            <span className="xs-scene-art">
                              <ScenePicture scene={scene} hidden />
                            </span>
                            <span>{hint(scene, zh)}</span>
                          </div>
                        )}
                      </li>
                    );
                  })}
                </ul>
              </section>
            );
          })}
        </div>
        {more && <p className="xs-scene-lead">{zh ? '都看过了。不过，好像还有别的……' : 'That is all of them. Or is it…'}</p>}
      </div>
      {picked && <Side scene={picked} seen={seen} rare={on.rare} round={on.round} play={play} zh={zh} />}
    </div>
  );
}

/** 看过的小场景，和看它们拿到的奖章。两页平级，换来换去不算往里走。 */
export function ScenesPage() {
  const { zh } = useLaunch();
  const [search] = useSearchParams();
  const medals = search.get('view') === 'medals';
  const { fresh } = useMedalCase();
  const pages: Array<[to: string, label: string, current: boolean]> = [
    ['/player/scenes', zh ? '彩蛋' : 'Scenes', !medals],
    ['/player/scenes?view=medals', zh ? '成就' : 'Medals', medals],
  ];
  return (
    <>
      <nav className="xs-scene-tabs" aria-label={zh ? '彩蛋和成就' : 'Scenes and medals'}>
        {pages.map(([to, label, current]) => (
          <Link key={to} replace to={to} className={`xs-nav-item${current ? ' is-current' : ''}`} aria-current={current ? 'page' : undefined} onClick={(event) => current && event.preventDefault()}>
            {current && <span className="xs-dot" aria-hidden="true" />}
            <span className="xs-hold" data-label={label}>{label}</span>
            {to.includes('medals') && !current && fresh.length > 0 && (
              <span className="xs-scene-news">
                <span className="xs-sr">{zh ? '，有新获得的奖章' : ', new medals'}</span>
              </span>
            )}
          </Link>
        ))}
      </nav>
      {medals ? <MedalsPage /> : <Collection />}
    </>
  );
}
