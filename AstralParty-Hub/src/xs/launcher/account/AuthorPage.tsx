import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { fetchPublicAuthorProfile, usePlatformAccount, type PublicAuthorProfile } from '../../../shared/platformAccountClient';
import { formatModBytes, type WorkshopModItem } from '../../../shared/workshopClient';
import { Choice } from '../controls';
import { counted } from '../counted';
import { ModGlyph } from '../Glyph';
import { useLaunch } from '../launchController';
import { categoriesOf, categoryName, inCategory } from '../modCopy';
import { SearchBox } from '../SearchBox';
import { Avatar, BlankRows, ItemRow } from './parts';
import './account.css';

/** 哪天加入的。接口给的是秒。 */
function joinedText(at: number, zh: boolean): string {
  const date = new Date(at * 1000);
  return zh
    ? `${date.getFullYear()} 年 ${date.getMonth() + 1} 月 ${date.getDate()} 日加入`
    : `joined ${date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' })}`;
}

function Author({ authorKey }: { authorKey: string }) {
  const { zh } = useLaunch();
  const { user } = usePlatformAccount();
  const [author, setAuthor] = useState<PublicAuthorProfile | null>(null);
  const [mods, setMods] = useState<WorkshopModItem[]>([]);
  const [loading, setLoading] = useState(true);
  /** 没读到的原因。空着的是服务器说没有这个人。 */
  const [error, setError] = useState('');
  const [category, setCategory] = useState('all');
  const [query, setQuery] = useState('');
  const list = useRef<HTMLDivElement>(null);

  let key = authorKey;
  try {
    key = decodeURIComponent(authorKey).trim();
  } catch {
    /* 地址里不是合法的编码，就按原样查 */
  }

  const load = useCallback(async () => {
    setAuthor(null);
    setMods([]);
    setError('');
    if (!key) {
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const result = await fetchPublicAuthorProfile(key);
      setAuthor(result.author ?? null);
      setMods(result.items || []);
    } catch (reason) {
      if ((reason as { status?: number }).status !== 404) setError(reason instanceof Error ? reason.message : String(reason));
    } finally {
      setLoading(false);
    }
  }, [key]);

  useEffect(() => {
    void load();
  }, [load]);

  const categories = useMemo(
    () =>
      categoriesOf(mods, zh)
        .map(({ id, label }): [string, string, number] => [id, label, mods.filter((mod) => inCategory(mod, id)).length])
        .filter(([, , count]) => count > 0)
        .map(([id, label, count]): [string, string, string] => [id, label, String(count)]),
    [mods, zh],
  );

  const shown = useMemo(() => {
    const text = query.trim().toLowerCase();
    return mods.filter((mod) => inCategory(mod, category) && (!text || `${mod.name} ${mod.description} ${(mod.tags || []).join(' ')}`.toLowerCase().includes(text)));
  }, [category, mods, query]);

  const mine = Boolean(user && author && ((author.id && author.id === user.id) || (author.isOfficial && ['official', 'admin'].includes((user.role || '').toLowerCase()))));

  const headline = loading
    ? zh
      ? '正在查找这位作者…'
      : 'Looking up this author…'
    : error
      ? zh
        ? '未能读取这位作者的资料。'
        : 'This author could not be loaded.'
      : !author
        ? zh
          ? '没找到这位作者。'
          : 'This author could not be found.'
        : author.modCount > 0
          ? zh
            ? `${author.displayName} 发布了 ${author.modCount} 个模组。`
            : `${author.displayName} has published ${counted(author.modCount, 'mod')}.`
          : zh
            ? `${author.displayName} 还没发布过模组。`
            : `${author.displayName} has not published a mod yet.`;

  if (!author) {
    return (
      <div className="xs-page xs-acct-page">
        <div className="xs-page-main xs-look-main">
          <div className="xs-acct-id">
            {loading && <span className="xs-acct-face-blank" aria-hidden="true" />}
            <header className="xs-look-head">
              <h1 className="xs-h-page">{headline}</h1>
              {!loading && <p className="xs-muted">{error || (zh ? '此账号可能已改名或注销，其他模组可以在模组页查看。' : 'The account may have been renamed or closed. Other mods are on the Mods page.')}</p>}
              {!loading && (
                <div className="xs-look-actions">
                  {error && (
                    <button type="button" className="xs-btn xs-btn--primary" onClick={() => void load()}>
                      {zh ? '重试' : 'Try again'}
                    </button>
                  )}
                  <Link className={`xs-btn ${error ? 'xs-btn--quiet' : 'xs-btn--primary'}`} to="/extensions/launcher">
                    {zh ? '前往模组页' : 'Open the Mods page'}
                  </Link>
                </div>
              )}
            </header>
          </div>
          {loading && <BlankRows small rows={4} label={headline} />}
        </div>
      </div>
    );
  }

  const facts = [
    author.username ? `@${author.username}` : '',
    author.createdAt ? joinedText(author.createdAt, zh) : '',
    author.modCount > 0 ? (zh ? `模组累计下载 ${author.totalDownloads.toLocaleString()} 次` : `${counted(author.totalDownloads, 'download')} in total`) : '',
  ].filter(Boolean);

  return (
    <div className="xs-page xs-acct-page">
      <div className="xs-page-main xs-look-main">
        <div className="xs-acct-id">
          <Avatar of={author} size={72} />
          <header className="xs-look-head">
            <h1 className="xs-h-page">{headline}</h1>
            <p className="xs-muted">
              {facts.join(zh ? '，' : ', ')}
              {author.isOfficial && (
                <>
                  {' '}
                  <span className="xs-tag xs-tag--plain">{zh ? '星枢官方' : 'Official'}</span>
                </>
              )}
            </p>
            {author.bio?.trim() && <p className="xs-acct-bio">{author.bio.trim()}</p>}
            {mine ? (
              <div className="xs-look-actions">
                <Link className="xs-btn xs-btn--outline xs-btn--sm" to="/platform-account?tab=edit-profile">
                  {zh ? '这是你本人，编辑资料' : 'This is you. Edit your profile'}
                </Link>
              </div>
            ) : (
              mods.length === 0 && (
                <div className="xs-look-actions">
                  <Link className="xs-btn xs-btn--primary" to="/extensions/launcher">
                    {zh ? '前往模组页' : 'Open the Mods page'}
                  </Link>
                </div>
              )
            )}
          </header>
        </div>

        {mods.length > 0 && (
          <section aria-labelledby="xs-author-mods">
            <div className="xs-look-section-head">
              <h2 className="xs-h-section" id="xs-author-mods">
                {zh ? '发布的模组' : 'Published mods'}
              </h2>
              {mods.length > 6 && (
                <SearchBox
                  value={query}
                  label={zh ? '在这位作者的模组中搜索' : 'Search this author’s mods'}
                  hint={zh ? '在这些模组中搜索' : 'Search these mods'}
                  onChange={setQuery}
                  onInto={() => list.current?.querySelector<HTMLElement>('.xs-acct-go')?.focus()}
                />
              )}
            </div>
            {categories.length > 2 && <Choice label={zh ? '按类别筛选' : 'Filter by category'} value={category} options={categories} onChange={setCategory} />}
            {shown.length === 0 ? (
              <p className="xs-look-empty">{zh ? '没有匹配的模组。' : 'No mods match.'}</p>
            ) : (
              <div className="xs-author-list" ref={list}>
                {shown.map((mod) => (
                  <ItemRow
                    key={mod.id}
                    small
                    to={`/mod/${encodeURIComponent(mod.slug || mod.id)}`}
                    art={<ModGlyph id={mod.id} name={mod.name} />}
                    name={mod.name}
                    marks={mod.containsCode && <span className="xs-tag">{zh ? '含代码' : 'Has code'}</span>}
                    line={mod.description}
                  >
                    <span className="xs-acct-facts">
                      <span>{categoryName(mod.category, zh, mod.categoryLabel)}</span>
                      <span>{[`v${mod.version || mod.gameVersion || '1.0.0'}`, mod.sizeBytes > 0 ? formatModBytes(mod.sizeBytes) : ''].filter(Boolean).join(zh ? '，' : ', ')}</span>
                    </span>
                  </ItemRow>
                ))}
              </div>
            )}
          </section>
        )}
      </div>
    </div>
  );
}

/** 某个人发的模组：这个人是谁，发了哪些。从模组详情里点作者名进来。 */
export function AuthorPage() {
  const { authorKey = '' } = useParams<{ authorKey: string }>();
  // 换一位作者就整页重来，上一位没读完的资料、选着的类别都不会留到这一位。
  return <Author key={authorKey} authorKey={authorKey} />;
}
