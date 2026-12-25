/**
 * 把更新日志拆成标题、列表、段落和代码块，怎么画在 ReleaseNotes.tsx 里。
 * 日志是作者用 Markdown 写的一段文字，这里只认日志里用得到的几样：标题、列表、加粗、行内代码、代码块。
 * 不认 HTML，所有内容都当普通文字交出去，日志里写什么都不会变成能执行的东西。
 */

export type Inline = { kind: 'text' | 'strong' | 'code'; text: string };

export interface Item {
  title: Inline[] | null;
  body: Inline[];
  children: Inline[][];
}

export type Block =
  | { kind: 'heading'; level: number; text: Inline[] }
  | { kind: 'list'; items: Item[] }
  | { kind: 'para'; text: Inline[] }
  | { kind: 'code'; text: string };

/** 把一行里的 **加粗**、`代码`、[文字](链接) 拆开；链接只留文字。 */
function inline(source: string): Inline[] {
  const text = source.replace(/\[([^\]]+)\]\((?:[^)]+)\)/g, '$1');
  const out: Inline[] = [];
  const pattern = /\*\*([^*]+)\*\*|`([^`]+)`/g;
  let last = 0;
  for (let match = pattern.exec(text); match; match = pattern.exec(text)) {
    if (match.index > last) out.push({ kind: 'text', text: text.slice(last, match.index) });
    if (match[1] != null) out.push({ kind: 'strong', text: match[1] });
    else out.push({ kind: 'code', text: match[2] });
    last = match.index + match[0].length;
  }
  if (last < text.length) out.push({ kind: 'text', text: text.slice(last) });
  return out;
}

/** “**小标题**：正文”这种条目，把小标题单独拿出来放一行。 */
function splitTitle(parts: Inline[]): { title: Inline[] | null; body: Inline[] } {
  if (parts[0]?.kind !== 'strong' || parts.length < 2) return { title: null, body: parts };
  const next = parts[1];
  if (next.kind !== 'text') return { title: null, body: parts };
  const rest = next.text.replace(/^\s*[：:。.\-—]?\s*/, '');
  const body = rest ? [{ ...next, text: rest }, ...parts.slice(2)] : parts.slice(2);
  if (body.length === 0) return { title: null, body: parts };
  return { title: [{ kind: 'text', text: parts[0].text.replace(/[：:]\s*$/, '') }], body };
}

const LIST_LINE = /^(\s*)(?:[-*+]|\d+[.)、])\s+(.*)$/;

export function parseNotes(source: string): Block[] {
  const blocks: Block[] = [];
  const lines = source.replace(/\r\n?/g, '\n').split('\n');
  let para: string[] = [];
  let list: Item[] | null = null;
  let fence: string[] | null = null;

  const endPara = () => {
    if (para.length) blocks.push({ kind: 'para', text: inline(para.join('\n')) });
    para = [];
  };
  const endList = () => {
    if (list?.length) blocks.push({ kind: 'list', items: list });
    list = null;
  };

  for (const raw of lines) {
    if (fence) {
      if (raw.trim().startsWith('```')) {
        blocks.push({ kind: 'code', text: fence.join('\n') });
        fence = null;
      } else fence.push(raw);
      continue;
    }
    const line = raw.trimEnd();
    if (line.trim().startsWith('```')) {
      endPara();
      endList();
      fence = [];
      continue;
    }
    if (!line.trim()) {
      endPara();
      continue;
    }
    if (/^\s*([-*_])\1{2,}\s*$/.test(line)) {
      endPara();
      endList();
      continue;
    }
    const heading = /^\s{0,3}(#{1,6})\s+(.*?)\s*#*$/.exec(line);
    if (heading) {
      endPara();
      endList();
      blocks.push({ kind: 'heading', level: heading[1].length, text: inline(heading[2]) });
      continue;
    }
    const item = LIST_LINE.exec(line);
    if (item) {
      endPara();
      const parts = inline(item[2]);
      if (item[1].length >= 2 && list?.length) list[list.length - 1].children.push(parts);
      else {
        list ??= [];
        list.push({ ...splitTitle(parts), children: [] });
      }
      continue;
    }
    // 缩进的续行接在上一条后面
    if (list?.length && /^\s{2,}\S/.test(raw) && para.length === 0) {
      const lastItem = list[list.length - 1];
      lastItem.body = [...lastItem.body, { kind: 'text', text: ' ' }, ...inline(line.trim())];
      continue;
    }
    endList();
    para.push(line.trim());
  }
  if (fence) blocks.push({ kind: 'code', text: fence.join('\n') });
  endPara();
  endList();
  return blocks;
}

/**
 * 日志开头那几行（大标题、发布日期、适配的游戏版本）不是“改了什么”，
 * 大标题弹窗上已经有了，其余的收成一行小字放在最后。
 */
export function splitLead(blocks: Block[]): { lead: Inline[][]; rest: Block[] } {
  const lead: Inline[][] = [];
  let index = 0;
  if (blocks[0]?.kind === 'heading' && blocks[0].level === 1) index = 1;
  while (index < blocks.length && blocks[index].kind === 'para' && blocks.slice(index + 1).some((block) => block.kind === 'heading')) {
    lead.push((blocks[index] as { text: Inline[] }).text);
    index += 1;
  }
  return { lead, rest: blocks.slice(index) };
}

/** 内部用的发布序号对玩家没有意义，不显示。 */
export const hideSequence = (parts: Inline[]): Inline[] => {
  const merged: Inline[] = [];
  for (const part of parts) {
    if (part.kind === 'code' && /^sequence\s*=/.test(part.text)) continue;
    const last = merged[merged.length - 1];
    if (part.kind === 'text' && last?.kind === 'text') last.text += part.text;
    else merged.push({ ...part });
  }
  // 序号拿掉以后会剩一对空括号，一起拿掉
  return merged.map((part) => (part.kind === 'text' ? { ...part, text: part.text.replace(/[（(]\s*[）)]/g, '') } : part));
};
