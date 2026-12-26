/**
 * 关闭或刷新网页之前，由浏览器问一句：文件还在下载，或者填的东西还没有保存。
 *
 * 打开启动器（xingshu://）和写邮件（mailto:）在浏览器看来也是要离开这一页，同样会先问。选了“取消”就打不开，
 * 而且询问框会让网页失去焦点，看着像启动器已经打开了。所以这两种走 goOut，那一下不问。
 */
const reasons = new Set<string>();

const ask = (event: BeforeUnloadEvent) => {
  event.preventDefault();
  event.returnValue = true; // 旧一点的内核只认这一句
};

const listen = () => {
  if (reasons.size) window.addEventListener('beforeunload', ask);
  else window.removeEventListener('beforeunload', ask);
};

/** 为了 reason 这件事，离开之前要不要问。 */
export function guard(reason: string, on: boolean) {
  if (reasons.has(reason) === on) return;
  if (on) reasons.add(reason);
  else reasons.delete(reason);
  listen();
}

let jobs = 0;

/** 做这件事的时候，关闭或刷新网页要先问一句。人已经去了站内的别的页面、事情还在继续的，也一样。 */
export async function guarded<T>(job: () => Promise<T>): Promise<T> {
  jobs += 1;
  const reason = `job ${jobs}`;
  guard(reason, true);
  try {
    return await job();
  } finally {
    guard(reason, false);
  }
}

/** 交给别的程序去打开，网页还留着。 */
export function goOut(go: () => void) {
  window.removeEventListener('beforeunload', ask);
  go();
  window.setTimeout(listen, 400);
}
