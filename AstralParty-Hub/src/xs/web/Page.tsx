import type { ReactNode } from 'react';
import { useScheme } from '../scheme';
import { DarkContext, usePageTitle } from './shell';

/** 新页面的正文。title 是浏览器标签上的名字。 */
export function Page({ title, className = '', children }: { title?: string; className?: string; children: ReactNode }) {
  const { scheme } = useScheme();
  usePageTitle(title);
  return (
    <DarkContext value={scheme === 'dark'}>
      <main id="xsw-main" tabIndex={-1} className={`xs-root xsw-main ${className}`} data-xs-scheme={scheme}>
        {children}
      </main>
    </DarkContext>
  );
}
