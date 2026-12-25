import { normalizeModuleSlug } from '../../pages/launcher/launcherModMeta';
import { MARKS, MOD_GLYPHS, PAGE_GLYPHS, type MarkName, type PageGlyph } from './glyphPaths';

/** 图形跟着文字的颜色走，大小由放它的地方定（默认 22px，见 base.css 的 .xs-glyph）。 */
function Shapes({ paths }: { paths: string[] }) {
  return (
    <svg className="xs-glyph" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      {paths.map((d) => (
        <path key={d} fillRule="evenodd" d={d} />
      ))}
    </svg>
  );
}

/** 名字里第一个字。跳过“【”这类符号，不然图块里只有一个括号。 */
function firstChar(name: string): string {
  return name.match(/[\p{L}\p{N}]/u)?.[0] ?? Array.from(name)[0] ?? '';
}

/** 一个模组的图形：官方模组各有一个，其余的写名字的第一个字。 */
export function ModGlyph({ id, name }: { id: string; name: string }) {
  const paths = id.startsWith('xingshu.launcher.') ? MOD_GLYPHS[normalizeModuleSlug(id)] : undefined;
  return paths ? <Shapes paths={paths} /> : <span className="xs-glyph-char">{firstChar(name)}</span>;
}

/** 跟在文字旁边的小记号：返回、前往、加号、对勾。用画的，不用键盘字符，各个字体里的粗细才一样。 */
export function Mark({ name }: { name: MarkName }) {
  return (
    <svg className="xs-sign" viewBox="0 0 16 16" aria-hidden="true" focusable="false">
      <path d={MARKS[name]} />
    </svg>
  );
}

/** 数据页、工具页入口的图形。 */
export function EntryGlyph({ name }: { name: PageGlyph }) {
  return <Shapes paths={PAGE_GLYPHS[name]} />;
}
