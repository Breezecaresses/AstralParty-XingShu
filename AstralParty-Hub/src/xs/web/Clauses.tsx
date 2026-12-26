import { Fragment } from 'react';

/** “星枢”两个字不拆成两行。 */
const whole = (text: string) => text.split(/(星枢)/u).map((part, i) => (i % 2 ? <span key={i} className="xsw-whole">{part}</span> : part));

/** 带着几个数字的一句话：放不下时从标点或“至”后面换行，不把“1,040”和“局”拆到两行。英文照平常那样断。 */
export function Clauses({ text }: { text: string }) {
  return (
    <span className="xsw-clauses">
      {(text.match(/[^，。？至]+[，。？至]*/gu) ?? []).map((part, i) => <Fragment key={i}>{part.startsWith(' ') && ' '}<span>{whole(part.trim())}</span></Fragment>)}
    </span>
  );
}
