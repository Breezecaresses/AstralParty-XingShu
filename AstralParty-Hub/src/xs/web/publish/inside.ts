import { openZip } from './zip.ts';

/** 从模组文件里看出来的东西。没有写的都是空的。 */
export interface Inside {
  /** 一共几个文件，其中几个代码文件（.dll）、几个游戏资源包。 */
  files: number;
  code: number;
  packs: number;
  /** 带着 plugin.json 的插件。 */
  plugin: boolean;
  id: string;
  name: string;
  version: string;
  text: string;
}

const worded = (value: unknown) => (typeof value === 'string' ? value.trim() : '');

function parse(text: string | null): Record<string, unknown> {
  try {
    const value: unknown = JSON.parse(text ?? '');
    return value && typeof value === 'object' ? (value as Record<string, unknown>) : {};
  } catch {
    return {};
  }
}

/**
 * 看一眼选好的文件。不是压缩包、已经坏掉的返回 null：里面有没有代码也就不知道。
 * 插件把名字、版本写在 plugin.json 里；.xspkg 写在最外层的 manifest.json 里。
 */
export async function lookInside(file: Blob): Promise<Inside | null> {
  const zip = await openZip(file);
  if (!zip) return null;
  // 苹果电脑打包时会给每个文件多放一个同名的“._”文件，不算在里面。
  const names = zip.names.filter((name) => !/(?:^|\/)(?:__MACOSX\/|\._|\.DS_Store$)/u.test(name));
  const plugin = names.filter((name) => /(?:^|\/)plugin\.json$/iu.test(name)).sort((a, b) => a.split('/').length - b.split('/').length)[0];
  const said = plugin ? parse(await zip.read(plugin)) : (parse(zip.names.includes('manifest.json') ? await zip.read('manifest.json') : null).package as Record<string, unknown> | undefined) ?? {};
  return {
    files: names.length,
    code: names.filter((name) => /\.dll$/iu.test(name)).length,
    packs: names.filter((name) => /\.(?:bundle|ab|unity3d)$/iu.test(name)).length,
    plugin: Boolean(plugin),
    id: worded(said.id),
    name: worded(said.name),
    version: worded(said.version),
    text: worded(said.description),
  };
}
