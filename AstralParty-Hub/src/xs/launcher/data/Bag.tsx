import { useEffect, useMemo, useState } from 'react';
import { gameCatalog, plainGameText } from '../../../shared/gameLibrary';
import { Choice } from '../controls';
import { SearchBox } from '../SearchBox';
import { GameArt } from './codex/art';
import { Pager, useListTop } from './Pager';

/**
 * 道具的说明、图标名和类型，外加游戏自己背包里的那几个分类。
 * 由 tools/export_item_details.py 从官方配置表导出；有一百多 KB，进到这一页才读。
 */
type ItemData = {
  tabs: Array<{ name: string; types: number[] }>;
  types: Record<string, string | undefined>;
  items: Record<string, [string, string, number] | undefined>;
};
type Tab = { id: string; name: string; has: (type: number) => boolean; order: number[] };

/** 能被两列、三列、四列整除，一页排得满。 */
const PAGE_SIZE = 12;
const CURRENCY = 1;

/** 背包：分类和游戏里一样，一页十二种，每种带图标、说明和数量。 */
export function Bag({ items, zh }: { items: Array<{ id: number; count: number }>; zh: boolean }) {
  const [data, setData] = useState<ItemData | null>(null);
  const [tabId, setTabId] = useState('0');
  /** 一类里再细分的类型，比如“时尚”下面的头像、名片、骰子；'all' 是不细分。 */
  const [kind, setKind] = useState('all');
  const [query, setQuery] = useState('');
  const [page, setPage] = useState(0);

  useEffect(() => {
    let alive = true;
    import('../../../shared/gameItems.generated.json')
      .then((module) => {
        if (alive) setData(module.default as unknown as ItemData);
      })
      .catch(() => {
        if (alive) setData({ tabs: [], types: {}, items: {} });
      });
    return () => {
      alive = false;
    };
  }, []);

  const rows = useMemo(
    () =>
      items.map((item) => {
        const [description = '', icon = '', type = 0] = data?.items[String(item.id)] ?? [];
        return {
          ...item,
          name: gameCatalog.itemNames?.[String(item.id)] || (zh ? `道具 #${item.id}` : `Item #${item.id}`),
          description: plainGameText(description).trim(),
          icon,
          type,
          typeName: data?.types[String(type)] || '',
        };
      }),
    [items, data, zh],
  );
  // 前面几个分类照搬游戏的背包；货币和游戏不放进背包的东西排在后面，免得凭空少了。
  const tabs = useMemo(() => {
    if (!data) return [];
    const inBag = new Set(data.tabs[0]?.types ?? []);
    const all: Tab[] = data.tabs.map((tab, index) => ({ id: String(index), name: tab.name, has: (type) => tab.types.includes(type), order: tab.types }));
    all.push({ id: 'currency', name: data.types[String(CURRENCY)] || (zh ? '货币' : 'Currency'), has: (type) => type === CURRENCY, order: [] });
    all.push({ id: 'rest', name: zh ? '其他' : 'Other', has: (type) => type !== CURRENCY && !inBag.has(type), order: [] });
    return all
      .map((tab) => ({ ...tab, count: rows.filter((row) => tab.has(row.type)).length }))
      .filter((tab, index) => index === 0 || tab.count > 0);
  }, [data, rows, zh]);

  const tab = tabs.find((entry) => entry.id === tabId) ?? tabs[0];
  const needle = query.trim().toLowerCase();
  // 一类里的先后照游戏的来：按类型排，同一类型里按编号。
  const rank = (type: number) => {
    const index = tab ? tab.order.indexOf(type) : -1;
    return index < 0 ? 1000 + type : index;
  };
  const inTab = rows.filter((row) => !tab || tab.has(row.type)).sort((a, b) => rank(a.type) - rank(b.type) || a.id - b.id);
  const kinds = [...new Map(inTab.filter((row) => row.typeName).map((row) => [row.type, row.typeName])).entries()];
  const shownKind = tab !== tabs[0] && kinds.length > 1 && kinds.some(([type]) => String(type) === kind) ? kind : 'all';
  const visible = inTab.filter(
    (row) =>
      (shownKind === 'all' || String(row.type) === shownKind) &&
      (!needle || `${row.name} ${row.description} ${row.typeName} ${row.id}`.toLowerCase().includes(needle)),
  );
  const pages = Math.max(1, Math.ceil(visible.length / PAGE_SIZE));
  const safePage = Math.min(page, pages - 1);
  const mixed = new Set(visible.map((row) => row.type)).size > 1;
  const top = useListTop<HTMLDivElement>([tab?.id, shownKind, safePage].join());

  if (!data) return null;

  return (
    <div className="xs-data-list xs-bag" ref={top}>
      <div className="xs-data-filters">
        {tabs.length > 1 && (
          <Choice
            label={zh ? '分类' : 'Category'}
            value={tab?.id ?? '0'}
            options={tabs.map((entry): [string, string, string] => [entry.id, entry.name, String(entry.count)])}
            onChange={(next) => {
              setTabId(next);
              setKind('all');
              setPage(0);
            }}
          />
        )}
        {tab !== tabs[0] && kinds.length > 1 && (
          <select
            className="xs-select"
            aria-label={zh ? '类型' : 'Type'}
            value={shownKind}
            onChange={(event) => {
              setKind(event.target.value);
              setPage(0);
            }}
          >
            <option value="all">{zh ? `${tab?.name ?? ''}中的全部` : 'All types'}</option>
            {kinds.map(([type, name]) => (
              <option key={type} value={type}>
                {name}
              </option>
            ))}
          </select>
        )}
        <SearchBox
          label={zh ? '搜索道具' : 'Search items'}
          hint={zh ? '搜索名称或说明' : 'Search items'}
          value={query}
          onChange={(next) => {
            setQuery(next);
            setPage(0);
          }}
          onInto={() => {}}
        />
      </div>

      {visible.length > 0 ? (
        <ul className="xs-bag-items">
          {visible.slice(safePage * PAGE_SIZE, (safePage + 1) * PAGE_SIZE).map((row) => (
            <li key={row.id}>
              <span className="xs-bag-icon" aria-hidden="true">
                <GameArt asset={row.icon || undefined} name={row.name} />
              </span>
              <span className="xs-bag-text">
                <strong>
                  {row.name}
                  {mixed && row.typeName && <span className="xs-tag xs-tag--plain">{row.typeName}</span>}
                </strong>
                {row.description && <span>{row.description}</span>}
              </span>
              <span className="xs-bag-count" title={zh ? `拥有 ${row.count.toLocaleString()} 个` : `You have ${row.count.toLocaleString()}`}>
                {row.count.toLocaleString()}
              </span>
            </li>
          ))}
        </ul>
      ) : (
        <p className="xs-look-empty xs-muted">
          {needle ? (zh ? '此分类中没有符合条件的道具。' : 'Nothing in this category fits the search.') : zh ? '此分类中暂无道具。' : 'Nothing in this category.'}
        </p>
      )}

      <Pager page={safePage} pages={pages} onTurn={setPage} zh={zh} />
      <p className="xs-muted xs-small">
        {zh
          ? '前几个分类与游戏内的背包一致。货币以及游戏不放入背包的物品（角色、皮肤、表情等）单独列在后面。'
          : 'The first categories match the in-game bag. Currency and things the game keeps out of the bag are listed after them.'}
      </p>
    </div>
  );
}
