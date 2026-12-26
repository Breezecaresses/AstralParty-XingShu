/** 借外壳那一行播报说一句话：地址没有变、整页却换了样子的时候，看不见屏幕的人要知道现在是什么。 */

type Hear = (text: string) => void;

let hear: Hear | null = null;

export function tell(text: string) {
  hear?.(text);
}

/** 外壳用：有话要念时叫 next。返回的函数用来取消。 */
export function onTell(next: Hear): () => void {
  hear = next;
  return () => {
    if (hear === next) hear = null;
  };
}
