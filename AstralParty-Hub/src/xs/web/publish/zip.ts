/**
 * 看一眼压缩包里有什么。只在这台设备上读，不上传；只取目录和点名的那个小文件，几百 MB 的包也不会整个读进来。
 * 不认识的、坏掉的返回 null，由人自己填写。
 */

const END = 0x06054b50;
const ENTRY = 0x02014b50;
const LOCAL = 0x04034b50;
/** 目录结尾那一段最长：22 字节，加上最多 65535 字节的注释。 */
const TAIL = 22 + 0xffff;
/** 目录再大就不看了。 */
const MOST_LIST = 8 * 1024 * 1024;
/** 点名的文件解开以后最多读这么多。 */
const MOST_TEXT = 256 * 1024;

export interface Packed {
  /** 里面的文件，斜杠隔开，不含文件夹。 */
  names: string[];
  /** 读其中一个文本文件。读不了的（加了密、浏览器太旧、太大）返回 null。 */
  read: (name: string) => Promise<string | null>;
}

interface Entry {
  how: number;
  locked: boolean;
  size: number;
  at: number;
}

const view = async (file: Blob, from: number, to: number) => new DataView(await file.slice(from, to).arrayBuffer());

/** 解开一段，最多读 most 字节。 */
async function inflate(raw: Blob, most: number): Promise<string | null> {
  if (typeof DecompressionStream === 'undefined') return null;
  let reader: ReadableStreamDefaultReader<Uint8Array>;
  try {
    reader = raw.stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
  } catch {
    return null; // 认识 DecompressionStream、不认识 deflate-raw 的
  }
  const text = new TextDecoder();
  let out = '';
  let got = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) return out + text.decode();
    got += value.length;
    if (got > most) {
      void reader.cancel().catch(() => {});
      return null;
    }
    out += text.decode(value, { stream: true });
  }
}

/** 文件名一般按 UTF-8 存；中文 Windows 上有的压缩工具按 GBK 存。 */
function nameFrom(raw: Uint8Array): string {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(raw);
  } catch {
    return new TextDecoder('gbk').decode(raw);
  }
}

export async function openZip(file: Blob): Promise<Packed | null> {
  try {
    const tail = await view(file, Math.max(0, file.size - TAIL), file.size);
    let end = tail.byteLength - 22;
    while (end >= 0 && tail.getUint32(end, true) !== END) end -= 1;
    if (end < 0) return null;
    const count = tail.getUint16(end + 10, true);
    const size = tail.getUint32(end + 12, true);
    const start = tail.getUint32(end + 16, true);
    if (size > MOST_LIST || start + size > file.size) return null;

    const list = await view(file, start, start + size);
    const names: string[] = [];
    const entries = new Map<string, Entry>();
    for (let i = 0, at = 0; i < count; i += 1) {
      if (at + 46 > list.byteLength || list.getUint32(at, true) !== ENTRY) return null;
      const long = list.getUint16(at + 28, true);
      // 有的打包工具用反斜杠分文件夹。
      const name = nameFrom(new Uint8Array(list.buffer, at + 46, long)).replace(/\\/gu, '/');
      if (!name.endsWith('/')) {
        names.push(name);
        entries.set(name, { how: list.getUint16(at + 10, true), locked: Boolean(list.getUint16(at + 8, true) & 1), size: list.getUint32(at + 20, true), at: list.getUint32(at + 42, true) });
      }
      at += 46 + long + list.getUint16(at + 30, true) + list.getUint16(at + 32, true);
    }

    return {
      names,
      read: async (name) => {
        const entry = entries.get(name);
        if (!entry || entry.locked || entry.size > MOST_TEXT) return null;
        try {
          const head = await view(file, entry.at, entry.at + 30);
          if (head.getUint32(0, true) !== LOCAL) return null;
          const from = entry.at + 30 + head.getUint16(26, true) + head.getUint16(28, true);
          const raw = file.slice(from, from + entry.size);
          if (entry.how === 0) return await raw.text();
          return entry.how === 8 ? await inflate(raw, MOST_TEXT) : null;
        } catch {
          return null;
        }
      },
    };
  } catch {
    return null;
  }
}
