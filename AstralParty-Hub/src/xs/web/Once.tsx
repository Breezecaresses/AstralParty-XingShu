import type { ButtonHTMLAttributes } from 'react';
import { useOnce } from './useOnce';

/** 双击、按住回车都只算一下的按钮。再点一下就取消的那种，双击才不会选了又取消；一排里有好几个时，每个各算各的。 */
export function Once({ onPick, ...rest }: Omit<ButtonHTMLAttributes<HTMLButtonElement>, 'onClick' | 'onKeyDown'> & { onPick: () => void }) {
  return <button type="button" {...rest} {...useOnce(onPick)} />;
}
