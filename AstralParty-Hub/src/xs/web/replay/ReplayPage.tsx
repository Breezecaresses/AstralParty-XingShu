import { Link, useLocation, useNavigate } from 'react-router-dom';
import { Mark } from '../../launcher/Glyph';
import { Match } from '../../replay/Match';
import { Open } from '../../replay/Open';
import { shelvesOf } from '../../replay/shelves';
import { Page } from '../Page';
import { useZh } from '../shell';
import { StatsWay } from '../stats/StatsWay';
import { useReplay } from './useReplay';
import './replay.css';

/** 回放分析：给一个对局编号或一个 .rep 文件，把这一局摊开来看。 */
export function ReplayPage() {
  const zh = useZh();
  const navigate = useNavigate();
  const { state } = useLocation();
  const replay = useReplay(zh);
  const { shown, busy } = replay;
  const title = zh ? '回放' : 'Replays';

  if (shown) {
    const { meta } = shown.report;
    // 从战绩主页点进来的，退一步就是那一页，看到哪里还停在哪里。
    const back = (state as { fromProfile?: unknown } | null)?.fromProfile ? (
      <button type="button" className="xs-link xsrp-back" onClick={() => navigate(-1)}>
        <Mark name="back" />
        返回战绩
      </button>
    ) : (
      <Link className="xs-link xsrp-back" to="/player/replay">
        <Mark name="back" />
        查看其他对局
      </Link>
    );
    return (
      <Page title={`${meta.mapName}，${title}`} className="xsrp">
        <Match
          key={shown.time}
          report={shown.report}
          moments={replay.moments}
          start={replay.start}
          startKey={replay.startKey}
          shareUrl={replay.shareUrl}
          entry={replay.entry}
          recent={Boolean(replay.entry && shelvesOf(replay.records.items).recent.includes(replay.entry))}
          issue={replay.records.issue}
          error={replay.error}
          back={back}
          onFavorite={replay.favorite}
          onNote={replay.saveNote}
        />
      </Page>
    );
  }

  return (
    <Page title={title} className="xsrp">
      <div className="xsw-wrap">
        <StatsWay on="replay" />
      </div>
      {busy?.arriving ? (
        <div className="xs-replay">
          <header className="xs-replay-head">
            <h1 className="xs-h-page">正在解析这一局…</h1>
            <p className="xs-muted">对局编号 {busy.id}。解析完成后会自动显示。</p>
            <button type="button" className="xs-btn xs-btn--outline" onClick={replay.cancel}>
              取消
            </button>
          </header>
        </div>
      ) : (
        <Open key={replay.mid} replay={replay} matches={{ to: '/stats/me', note: '无需填写编号，点开一局即可前往回放' }} dropping />
      )}
    </Page>
  );
}
