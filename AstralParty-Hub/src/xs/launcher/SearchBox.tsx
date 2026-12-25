import type { Ref } from 'react';

/** 清单上方的搜索框：向下键或回车走进清单，Esc 先清空，再按一次离开。 */
export function SearchBox({
  value,
  label,
  hint,
  title,
  inputRef,
  onChange,
  onInto,
}: {
  value: string;
  label: string;
  hint: string;
  title?: string;
  inputRef?: Ref<HTMLInputElement>;
  onChange: (next: string) => void;
  /** 把焦点放到清单的第一行。key 是按的哪个键。 */
  onInto: (key: string) => void;
}) {
  return (
    <label className="xs-search">
      <svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round">
        <circle cx="11" cy="11" r="7" />
        <path d="M20 20l-3.5-3.5" />
      </svg>
      <input
        ref={inputRef}
        type="search"
        value={value}
        onChange={(event) => onChange(event.target.value)}
        onKeyDown={(event) => {
          // 正在用输入法选字时，这些键是给输入法的。
          if (event.nativeEvent.isComposing) return;
          if (event.key === 'Escape') {
            if (!value) event.currentTarget.blur();
            else {
              event.stopPropagation();
              onChange('');
            }
          } else if (event.key === 'ArrowDown' || event.key === 'Enter') {
            event.preventDefault();
            onInto(event.key);
          }
        }}
        aria-label={label}
        title={title}
        placeholder={hint}
      />
    </label>
  );
}
