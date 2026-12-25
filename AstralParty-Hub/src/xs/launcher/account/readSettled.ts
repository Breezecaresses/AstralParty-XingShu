/**
 * 读到一半时登录变了（别处刚登录、退出或换了账号），手里这一份说的就不是现在的人，要重读一遍。
 * 只把它丢掉的话，页面会一直停在“正在读取”。一直在变时读满几遍就交出最后一次的结果，不会没完没了地读下去。
 *
 * @param session 现在是第几次登录，登录一变它就变
 */
export async function readSettled<T>(session: () => number, read: () => Promise<T>, tries = 4): Promise<T> {
  for (let left = tries; ; left -= 1) {
    const before = session();
    try {
      const value = await read();
      if (session() === before || left <= 1) return value;
    } catch (error) {
      // 登录变了，正在读的那一次会被取消。
      const cancelled = (error as { name?: string } | null)?.name === 'AbortError';
      if ((session() === before && !cancelled) || left <= 1) throw error;
    }
  }
}
