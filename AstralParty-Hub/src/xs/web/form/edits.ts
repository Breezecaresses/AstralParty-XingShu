/** 表单里要算的东西。只有计算，好写测试。 */

/* -- 草稿：只记改动过的几项，盖在服务器的数据上面 ------------------------------------------ */

const alike = (a: unknown, b: unknown): boolean =>
  a === b || (Array.isArray(a) && Array.isArray(b) && a.length === b.length && a.every((one, i) => alike(one, b[i])));

/** 改动过的几项。改回原样的、服务器上已经是这样的，不算改动。 */
export function changesOf<T extends object>(base: T, edits: Partial<T>): Partial<T> {
  const changes: Partial<T> = {};
  for (const key of Object.keys(edits) as Array<keyof T>) {
    if (!alike(edits[key], base[key])) changes[key] = edits[key];
  }
  return changes;
}

/** 保存好了：送出去的那几项不再算改动，等待的时候又改过的留着。 */
export function settle<T extends object>(edits: Partial<T>, sent: Partial<T>): Partial<T> {
  const left: Partial<T> = { ...edits };
  for (const key of Object.keys(sent) as Array<keyof T>) {
    if (alike(left[key], sent[key])) delete left[key];
  }
  return left;
}

/* -- 文字 ---------------------------------------------------------------------------- */

/** 字数。首尾的空白保存时会去掉，不算。 */
export const lengthOf = (text: string): number => [...text.trim()].length;

export function textTrouble(text: string, { least = 0, most = Infinity }: { least?: number; most?: number }, zh: boolean): string {
  const length = lengthOf(text);
  if (least && !length) return zh ? '这一项不能留空。' : 'This cannot be empty.';
  if (length < least) return zh ? `至少需要 ${least} 个字。` : `At least ${least} characters.`;
  return length > most ? (zh ? `最多 ${most} 个字，超出了 ${length - most} 个。` : `At most ${most} characters; ${length - most} too many.`) : '';
}

/* -- 文件：先在本机查，不合适的不用等上传完才知道 -------------------------------------------- */

export const MB = 1024 * 1024;
const PICTURES = ['image/png', 'image/jpeg', 'image/webp'];
/** 选图片时给系统看的，只列能传的几种。 */
export const IMAGES = PICTURES.join();

export interface Chosen {
  name: string;
  size: number;
  type?: string;
}

export function sizeTrouble(size: number, limit: number, zh: boolean): string {
  if (!size) return zh ? '这个文件是空的，请重新选择。' : 'This file is empty. Choose another one.';
  if (size <= limit) return '';
  // 往上取一位小数，免得刚超出一点时写成“有 32 MB，最大只能上传 32 MB”。
  const has = Math.ceil((size / MB) * 10) / 10;
  return zh ? `这个文件有 ${has} MB，最大只能上传 ${limit / MB} MB。` : `This file is ${has} MB. The limit is ${limit / MB} MB.`;
}

/** 图片能不能传。有些系统不告诉浏览器文件是什么类型，这时看扩展名。 */
export function pictureTrouble(file: Chosen, limit: number, zh: boolean): string {
  const known = file.type ? PICTURES.includes(file.type) : /\.(?:png|jpe?g|webp)$/iu.test(file.name);
  if (!known) return zh ? '图片只支持 PNG、JPG 和 WebP。' : 'Pictures must be PNG, JPG or WebP.';
  return sizeTrouble(file.size, limit, zh);
}
