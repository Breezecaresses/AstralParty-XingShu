import { linkOf } from './site.ts';

/**
 * 作者写的介绍。认标题、段落、列表（可以套一层又一层）、引用、代码、加粗、行内代码和链接，
 * 其余的字原样显示。只产出结构，由 ProseView.tsx 画，作者写的 HTML 永远只是字。
 */
export type Span = string | { type: 'bold'; spans: Span[] } | { type: 'code'; text: string } | { type: 'link'; spans: Span[]; href: string };

export interface ListItem {
  /** 一行一组。 */
  lines: Span[][];
  lists: List[];
}

export interface List {
  type: 'list';
  ordered: boolean;
  /** 编号从几开始：作者写几就是几，中间隔了别的内容也接得上。 */
  start: number;
  items: ListItem[];
}

export type Block = List | { type: 'heading'; spans: Span[] } | { type: 'text' | 'quote'; lines: Span[][] } | { type: 'code'; text: string };

// 不用后行断言（?<=）：iOS 16.3 及更早不认识，整个页面都会打不开。
// 直接写在句子里的网址到汉字、中文标点和加粗的星号为止：“见 https://a.b/c的说明”后面几个字不算进去。
const INLINE = /\*\*(\S(?:.*?\S)??)\*\*|`([^`]+)`|\[([^\]\n]+)\]\(([^()\s]+)\)|(https?:\/\/(?:(?!\*\*)[^\s<>"'`（）()【】《》「」，。；：、！？\p{Script=Han}])+)/gu;
/** 网址后面紧跟着的英文标点，是句子的，不是网址的。 */
const TAIL = /[.,;:!?*_~\]}]+$/u;

export function spansOf(text: string): Span[] {
  const spans: Span[] = [];
  let last = 0;
  for (const match of text.matchAll(INLINE)) {
    const [, bold, code, label, url] = match;
    const bare = match[5]?.replace(TAIL, '');
    const whole = bare || match[0];
    if (match.index > last) spans.push(text.slice(last, match.index));
    last = match.index + whole.length;
    const href = linkOf(url || bare);
    if (bold) spans.push({ type: 'bold', spans: spansOf(bold) });
    else if (code) spans.push({ type: 'code', text: code });
    else if (href) spans.push({ type: 'link', spans: [label || bare], href });
    else spans.push(whole);
  }
  if (last < text.length) spans.push(text.slice(last));
  return spans;
}

const ITEM = /^(\s*)(?:([-*+•])|(\d{1,3})[.)、．])\s+(.*)$/u;
/** “1) …；2) …；3) …”全写在一行里的，不是清单，照原样当一段话。 */
const runsOn = (number: string, rest: string) => new RegExp(`(?:^|[；;。，,\\s])${Number(number) + 1}[.)、．](?!\\d)`, 'u').test(rest);
const widthOf = (indent: string) => [...indent].reduce((width, char) => width + (char === '\t' ? 4 : 1), 0);

export function parseProse(source: string): Block[] {
  const blocks: Block[] = [];
  /** 正开着的列表，外面的在前。 */
  let open: Array<{ indent: number; list: List }> = [];
  let fence: string[] | null = null;
  let gap = true;

  const last = () => blocks[blocks.length - 1];
  const top = () => open[open.length - 1];
  for (const raw of source.replace(/\r\n?/gu, '\n').split('\n')) {
    // 开头那一行后面可以写是什么语言，结尾那一行只有三个反引号。一行里就写完的，自己是一段代码。
    if (fence ? /^\s*```+\s*$/u.test(raw) : /^\s*```/u.test(raw)) {
      const whole: string | undefined = fence ? fence.join('\n') : raw.match(/^\s*```+\s*([^`].*?)\s*```+\s*$/u)?.[1];
      if (whole !== undefined) blocks.push({ type: 'code', text: whole });
      fence = fence || whole !== undefined ? null : [];
      open = [];
      gap = true;
      continue;
    }
    if (fence) {
      fence.push(raw);
      continue;
    }
    const line = raw.trim();
    if (!line) {
      gap = true;
      continue;
    }
    const heading = line.match(/^#{1,6}\s+(.+?)\s*#*$/u);
    if (heading) {
      blocks.push({ type: 'heading', spans: spansOf(heading[1]) });
      open = [];
      gap = true;
      continue;
    }
    if (/^([-*_])(?:\s*\1){2,}$/u.test(line)) {
      open = [];
      gap = true;
      continue;
    }

    const item = raw.match(ITEM);
    if (item && !(item[3] && runsOn(item[3], item[4]))) {
      const indent = widthOf(item[1]);
      const ordered = item[3] !== undefined;
      // 比这一项缩得深的收掉；同一层从圆点换成编号的，也另起一个。
      while (open.length && (top().indent > indent + 1 || (top().indent >= indent - 1 && top().list.ordered !== ordered))) open.pop();
      if (!open.length || top().indent < indent - 1) {
        const list: List = { type: 'list', ordered, start: ordered ? Number(item[3]) : 1, items: [] };
        const parent = open.length ? top().list.items[top().list.items.length - 1] : undefined;
        if (parent) parent.lists.push(list);
        else blocks.push(list);
        open.push({ indent, list });
      }
      top().list.items.push({ lines: [spansOf(item[4])], lists: [] });
      gap = false;
      continue;
    }

    const quote = line.match(/^>\s?(.*)$/u);
    // 列表项下面缩进着的一行，是这一项没写完的话。
    const owner = open.length && /^\s/u.test(raw) ? top().list.items : null;
    if (owner && !quote) {
      owner[owner.length - 1].lines.push(spansOf(line));
      gap = false;
      continue;
    }
    open = [];
    const type = quote ? 'quote' : 'text';
    const spans = spansOf(quote ? quote[1] : line);
    const before = last();
    if (!gap && before && before.type === type) before.lines.push(spans);
    else blocks.push({ type, lines: [spans] });
    gap = false;
  }
  if (fence?.length) blocks.push({ type: 'code', text: fence.join('\n') });
  return blocks;
}
