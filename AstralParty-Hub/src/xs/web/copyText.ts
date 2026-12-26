/**
 * 复制一段要等一会儿才有的文字。苹果的浏览器只认点下去的那一刻，等到了再写会被拒绝，所以先把剪贴板占住，字到了再填。
 * 不认这个办法的浏览器当场就会报错，换成等到了再写。这一句前面不能有别的等待。ready 没有等到时照样抛出去。
 */
export async function copyLater(ready: Promise<string>): Promise<boolean> {
  try {
    const later = ready.then((text) => new Blob([text], { type: 'text/plain' }));
    later.catch(() => undefined);
    await navigator.clipboard.write([new ClipboardItem({ 'text/plain': later })]);
    return true;
  } catch {
    return copyText(await ready);
  }
}

/**
 * 复制一段文字。浏览器不给用剪贴板时换老办法。
 * 真的复制上了才返回 true，页面据此决定说“已复制”，还是请用户自己选中复制。
 */
export async function copyText(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    // 换下面的办法。
  }
  // 弹窗开着时，弹窗外面的东西选不中，所以放进当前弹窗里。
  const host = document.activeElement?.closest('dialog') ?? document.body;
  const before = document.activeElement;
  const area = document.createElement('textarea');
  area.value = text;
  area.readOnly = true;
  area.style.cssText = 'position:fixed;top:0;left:0;opacity:0';
  host.append(area);
  try {
    area.select();
    return document.execCommand('copy');
  } catch {
    return false;
  } finally {
    area.remove();
    if (before instanceof HTMLElement) before.focus({ preventScroll: true });
  }
}
