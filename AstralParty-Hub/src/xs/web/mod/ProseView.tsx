import { Fragment, useMemo, type ReactNode } from 'react';
import { parseProse, type Block, type List, type Span } from './prose';

const spans = (list: readonly Span[]): ReactNode =>
  list.map((span, i) =>
    typeof span === 'string' ? <Fragment key={i}>{span}</Fragment>
      : span.type === 'bold' ? <strong key={i}>{spans(span.spans)}</strong>
        : span.type === 'code' ? <code key={i}>{span.text}</code>
          : <a key={i} href={span.href} target="_blank" rel="noreferrer nofollow ugc">{spans(span.spans)}</a>);

const lines = (list: readonly Span[][]) => list.map((line, i) => <Fragment key={i}>{i > 0 && <br />}{spans(line)}</Fragment>);

function Items({ list }: { list: List }) {
  const items = list.items.map((item, i) => (
    <li key={i}>
      {lines(item.lines)}
      {item.lists.map((inner, k) => <Items key={k} list={inner} />)}
    </li>
  ));
  return list.ordered ? <ol start={list.start}>{items}</ol> : <ul>{items}</ul>;
}

function One({ block }: { block: Block }) {
  if (block.type === 'heading') return <h3>{spans(block.spans)}</h3>;
  if (block.type === 'list') return <Items list={block} />;
  if (block.type === 'code') return <pre>{block.text}</pre>;
  if (block.type === 'quote') return <blockquote>{lines(block.lines)}</blockquote>;
  return <p>{lines(block.lines)}</p>;
}

/** 作者写的话。 */
export function Prose({ text, className = '' }: { text: string; className?: string }) {
  const blocks = useMemo(() => parseProse(text), [text]);
  return <div className={`xsd-prose ${className}`}>{blocks.map((block, i) => <One key={i} block={block} />)}</div>;
}
