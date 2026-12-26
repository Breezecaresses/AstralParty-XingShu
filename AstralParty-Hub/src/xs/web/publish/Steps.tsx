import { useZh } from '../shell';
import { isBad, stepsOf, type Stage } from './rules';

/** 三小格：做过的、现在怎么样、然后。只画真实的状态。读屏软件只念现在这一格，后面还没到的念出来会像已经做完了。 */
export function Steps({ stage }: { stage: Stage }) {
  const zh = useZh();
  const { words, at } = stepsOf(stage, zh);
  return (
    <>
      <span className="xsp-steps" aria-hidden="true">
        {words.map((word, i) => <span key={word} data-done={i < at || undefined} data-now={i === at ? (isBad(stage) ? 'bad' : 'wait') : undefined}>{word}</span>)}
      </span>
      <span className="xs-sr">{words[at]}</span>
    </>
  );
}
