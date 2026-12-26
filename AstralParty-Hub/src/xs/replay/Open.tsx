import { useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import type { ReplayHistoryRecord } from '../../pages/player/replay/replayHistory';
import { MAX_RECENT } from '../../pages/player/replay/replayHistory';
import { formatTime, replayRoundLabel } from '../../pages/player/replay/replayShared';
import { Choice, Swap } from '../launcher/controls';
import { EntryGlyph, Mark } from '../launcher/Glyph';
import { NoteInput, replayTitle, useReveal } from './parts';
import { endingOf, rosterLine, shelvesOf, type Shelf } from './shelves';

/** 打开一局要用到的，由外面的页面给：网页和启动器各有自己的地址和返回方式。 */
export interface Desk {
  /** 地址里带着的对局编号。没打开成时填在框里，可以改了再试。 */
  mid: string;
  /** 正在读一局。 */
  busy: unknown;
  error: string;
  run: (id: string) => void;
  cancel: () => void;
  /** 选好了、还没确认上传的文件。 */
  file: File | null;
  fileError: string;
  choose: (file: File) => void;
  upload: () => void;
  putBack: () => void;
  /** 这台电脑上的查看记录。 */
  records: { items: ReplayHistoryRecord[]; issue: string };
  /** 正在看记录里的哪一格。打开一局再返回时，还停在这一格。 */
  shelf: Shelf;
  onShelf: (shelf: Shelf) => void;
  /** 返回 'file'：这一局来自文件，内容已经不在了，要重新选一次。 */
  open: (item: ReplayHistoryRecord) => 'file' | undefined;
  needsFile: (item: ReplayHistoryRecord) => boolean;
  favorite: (item: ReplayHistoryRecord) => void;
  remove: (item: ReplayHistoryRecord) => void;
  saveNote: (item: ReplayHistoryRecord, note: string, original: string) => boolean;
}

/** 还没打开哪一局：填编号、去对战记录里挑、选文件，下面是看过的。 */
export function Open({ replay, matches, dropping }: { replay: Desk; matches: { to: string; note: string }; /** 能不能把文件拖进来。 */ dropping: boolean }) {
  const { busy, error, file, fileError, records, shelf } = replay;
  const [typed, setTyped] = useState(replay.mid);
  const [over, setOver] = useState(false);
  const [removing, setRemoving] = useState<string | null>(null);
  /** 刚点的是哪一条记录：正在解析的话写在那一行里。 */
  const [opening, setOpening] = useState<string | null>(null);
  const picker = useRef<HTMLInputElement>(null);
  const errorAt = useReveal<HTMLParagraphElement>(error);
  const fileErrorAt = useReveal<HTMLParagraphElement>(fileError);
  const fileAt = useReveal<HTMLDivElement>(file);
  const loading = Boolean(busy);
  const shelves = shelvesOf(records.items);
  const shown = shelves[shelf];

  const row = (item: ReplayHistoryRecord) => {
    const needsFile = replay.needsFile(item);
    const title = [replayTitle(item), endingOf(item)].filter(Boolean).join('，');
    const roster = rosterLine(item.playersSummary);
    const here = loading && opening === item.key;
    const asking = removing === item.key;
    return (
      <li key={item.key} className="xs-replay-jump" data-off={(loading && !here) || undefined}>
        <span className="xs-tile" aria-hidden="true">
          {[...item.mapName.trim()][0] || '局'}
        </span>
        <span className="xs-row-main">
          <button
            type="button"
            className="xs-row-title xs-replay-jump-key"
            aria-disabled={loading || undefined}
            onClick={() => {
              if (loading) return;
              setOpening(item.key);
              if (replay.open(item) === 'file') picker.current?.click();
              else if (item.source === 'id') setTyped(item.replayId);
            }}
          >
            {title}
            <span className="xs-sr">，{needsFile ? '需要重新选择文件' : '打开'}</span>
          </button>
          <span className="xs-muted xs-small">
            {here ? (
              '正在解析这一局…'
            ) : (
              <>
                {replayRoundLabel(item.rounds)}，{formatTime(item.savedAt)} 查看，
                {item.source === 'upload' ? `从文件导入${needsFile ? '，需要重新选择文件' : ''}` : `编号 ${item.replayId}`}
              </>
            )}
          </span>
          {roster && (
            <span className="xs-muted xs-small xs-replay-roster" title={roster}>
              {roster}
            </span>
          )}
          <NoteInput item={item} recent={shelves.recent.includes(item)} save={(_, value, original) => replay.saveNote(item, value, original)} />
        </span>
        <span className="xs-replay-history-keys">
          {!asking && (
            <button
              type="button"
              className="xs-btn xs-btn--quiet xs-btn--sm xs-replay-star"
              aria-pressed={item.favorite}
              aria-label={item.favorite ? `取消收藏${title}` : `收藏${title}`}
              title={item.favorite ? '取消收藏' : '收藏'}
              onClick={() => replay.favorite(item)}
            >
              <Mark name="star" />
            </button>
          )}
          {/* 确认时还是同一个按钮，键盘的焦点不会丢。 */}
          <button
            key="remove"
            type="button"
            className={`xs-btn xs-btn--sm ${asking ? 'xs-btn--outline' : 'xs-btn--quiet'}`}
            aria-label={`${asking ? '确认删除' : '删除'}${title}的记录`}
            onClick={(event) => {
              if (!asking) {
                setRemoving(item.key);
                return;
              }
              // 这一行马上就没了，焦点先交给旁边那一行的“删除”，键盘可以接着删。
              const line = event.currentTarget.closest('li');
              (line?.nextElementSibling ?? line?.previousElementSibling)?.querySelector<HTMLElement>('.xs-replay-history-keys button:last-child')?.focus();
              setRemoving(null);
              replay.remove(item);
            }}
          >
            {asking ? '确认删除' : '删除'}
          </button>
          {asking && (
            <button
              type="button"
              className="xs-btn xs-btn--quiet xs-btn--sm"
              onClick={(event) => {
                (event.currentTarget.previousElementSibling as HTMLElement | null)?.focus();
                setRemoving(null);
              }}
            >
              取消
            </button>
          )}
        </span>
      </li>
    );
  };

  return (
    <div className="xs-replay xs-replay-open">
      <header className="xs-replay-head">
        <h1 className="xs-h-page">{loading ? '正在解析这一局…' : '想把哪一局摊开来看？'}</h1>
        <p className="xs-muted">对战局可查看谁领先、谁翻盘；合作局可查看任务进度和队友配合。</p>
      </header>

      <div className="xs-replay-entry">
        <form
          className="xs-replay-form"
          onSubmit={(event) => {
            event.preventDefault();
            if (loading) return;
            setOpening(null);
            replay.run(typed);
          }}
        >
          <input
            type="text"
            className="xs-input"
            inputMode="numeric"
            placeholder="16 位对局编号，例如 1797253652230683"
            aria-label="对局编号"
            aria-describedby="xs-replay-where"
            value={typed}
            onChange={(event) => setTyped(event.target.value)}
            readOnly={loading}
          />
          <button type="submit" className={`xs-btn ${file ? 'xs-btn--outline' : 'xs-btn--primary'}`} aria-disabled={loading || undefined} aria-busy={loading || undefined}>
            <Swap words={['解析对局', '正在解析…']} now={loading ? '正在解析…' : '解析对局'} />
          </button>
          {loading && (
            <button type="button" className="xs-btn xs-btn--outline" onClick={replay.cancel}>
              取消
            </button>
          )}
        </form>
        <p className="xs-muted xs-small" id="xs-replay-where">
          游戏内的对局记录中，每一局都有一个 16 位的对局编号，复制到这里即可。目前只支持国服的对局。
        </p>
        {error && (
          <p className="xs-note xs-replay-note-box" role="alert" ref={errorAt}>
            {error}
          </p>
        )}

        <ul className="xs-replay-ways">
          <li>
            <Link className="xs-replay-way" to={matches.to}>
              <span className="xs-replay-way-art">
                <EntryGlyph name="matches" />
              </span>
              <span className="xs-replay-way-text">
                <b>
                  前往对战记录选择对局
                  <Mark name="go" />
                </b>
                <small>{matches.note}</small>
              </span>
            </Link>
          </li>
          <li
            data-dragging={over || undefined}
            onDragOver={(event) => {
              event.preventDefault();
              if (dropping) setOver(true);
            }}
            onDragLeave={() => setOver(false)}
            onDrop={(event) => {
              event.preventDefault();
              setOver(false);
              const dropped = event.dataTransfer.files?.[0];
              if (dropped && !loading && dropping) replay.choose(dropped);
            }}
          >
            <input
              ref={picker}
              type="file"
              accept=".rep"
              hidden
              onChange={(event) => {
                const picked = event.target.files?.[0];
                if (picked && !loading) replay.choose(picked);
                event.target.value = '';
              }}
            />
            <button type="button" className="xs-replay-way" aria-disabled={loading || undefined} onClick={() => !loading && picker.current?.click()}>
              <span className="xs-replay-way-art">
                <EntryGlyph name="history" />
              </span>
              <span className="xs-replay-way-text">
                <b>选择 .rep 文件</b>
                <small>
                  {dropping && <span className="xs-replay-droppable">也可以把文件拖到这里。</span>}
                  文件会上传到星枢服务器解析，上传前会再次确认
                </small>
              </span>
            </button>
          </li>
        </ul>
        {fileError && (
          <p className="xs-note xs-replay-note-box" role="alert" ref={fileErrorAt}>
            {fileError}
          </p>
        )}
        {file && (
          <div className="xs-replay-pending" role="status" ref={fileAt}>
            <span>
              <b>{file.name}</b>
              <span className="xs-muted xs-small">{Math.ceil(file.size / 1024)} KB。从文件导入的回放没有分享链接。</span>
            </span>
            <button type="button" className="xs-btn xs-btn--primary" aria-disabled={loading || undefined} onClick={() => {
                if (loading) return;
                setOpening(null);
                replay.upload();
              }}>
              上传并解析
            </button>
            <button type="button" className="xs-btn xs-btn--quiet" aria-disabled={loading || undefined} onClick={() => !loading && replay.putBack()}>
              取消
            </button>
          </div>
        )}
      </div>

      <section className="xs-replay-seen" aria-labelledby="xs-replay-history">
        <div className="xs-replay-section-head">
          <h2 className="xs-h-section" id="xs-replay-history">
            本机查看记录
          </h2>
          {records.items.length > 0 && <span className="xs-muted xs-small">仅保存在本机，保留最近 {MAX_RECENT} 局；已收藏和有备注的对局另行保留。</span>}
        </div>
        {records.issue && (
          <p className="xs-note xs-replay-note-box" role="alert">
            {records.issue}
          </p>
        )}
        {records.items.length === 0 ? (
          <p className="xs-muted">暂无查看记录。查看过的对局会记录在这里，下次可直接打开。</p>
        ) : (
          <>
            <Choice
              label="查看哪些记录"
              value={shelf}
              options={[
                ['recent', '最近', String(shelves.recent.length)],
                ['favorite', '收藏', String(shelves.favorite.length)],
                ['notes', '有备注', String(shelves.notes.length)],
              ]}
              onChange={replay.onShelf}
            />
            {shown.length ? (
              <ul className="xs-replay-history">{shown.map(row)}</ul>
            ) : (
              <p className="xs-muted">{{ favorite: '暂无收藏的对局。', notes: '暂无带备注的对局。', recent: '最近没有查看记录。' }[shelf]}</p>
            )}
          </>
        )}
      </section>
    </div>
  );
}
