import { Fragment, useMemo, type ReactNode } from 'react';
import { hideSequence, parseNotes, splitLead, type Inline } from './notesText';

/** 更新日志的排版。日志是作者用 Markdown 写的一段文字，原样显示全是 #、**、` 这些符号，读着累。怎么拆开见 notesText.ts。 */

function Text({ parts }: { parts: Inline[] }) {
  return (
    <>
      {parts.map((part, index) =>
        part.kind === 'strong' ? <strong key={index}>{part.text}</strong> : part.kind === 'code' ? <code key={index}>{part.text}</code> : <Fragment key={index}>{part.text}</Fragment>,
      )}
    </>
  );
}

export function ReleaseNotes({ notes, fallback, zh }: { notes: string | null | undefined; fallback: string; zh: boolean }) {
  const { lead, rest } = useMemo(() => splitLead(parseNotes(notes?.trim() ?? '')), [notes]);
  if (rest.length === 0 && lead.length === 0) return <p className="xs-notes-plain">{fallback}</p>;

  const out: ReactNode[] = [];
  rest.forEach((block, index) => {
    if (block.kind === 'heading') {
      out.push(
        block.level <= 2 ? (
          <h3 key={index} className="xs-notes-h">
            <Text parts={block.text} />
          </h3>
        ) : (
          <h4 key={index} className="xs-notes-h xs-notes-h--sub">
            <Text parts={block.text} />
          </h4>
        ),
      );
    } else if (block.kind === 'list') {
      out.push(
        <ul key={index} className="xs-notes-list">
          {block.items.map((item, itemIndex) => (
            <li key={itemIndex}>
              {item.title && (
                <strong className="xs-notes-item-title">
                  <Text parts={item.title} />
                </strong>
              )}
              <span className={item.title ? 'xs-notes-item-body' : 'xs-notes-item-body xs-notes-item-body--solo'}>
                <Text parts={item.body} />
              </span>
              {item.children.length > 0 && (
                <ul className="xs-notes-sub">
                  {item.children.map((child, childIndex) => (
                    <li key={childIndex}>
                      <Text parts={child} />
                    </li>
                  ))}
                </ul>
              )}
            </li>
          ))}
        </ul>,
      );
    } else if (block.kind === 'code') {
      out.push(
        <pre key={index} className="xs-notes-code">
          {block.text}
        </pre>,
      );
    } else {
      out.push(
        <p key={index} className="xs-notes-plain">
          <Text parts={block.text} />
        </p>,
      );
    }
  });

  return (
    <>
      {out}
      {lead.length > 0 && (
        <p className="xs-notes-lead" aria-label={zh ? '此版本的发布信息' : 'Release details'}>
          {lead.map((parts, index) => (
            <span key={index}>
              <Text parts={hideSequence(parts)} />
            </span>
          ))}
        </p>
      )}
    </>
  );
}
