import { useEffect, useRef, useState } from 'react';

/** 整个窗口都能放文件。off：正在上传、已经投好了的时候放不进来。返回的是有没有文件正拖在上面。 */
export function useDrop(off: boolean, onDrop: (files: File[]) => void): boolean {
  const [over, setOver] = useState(false);
  const now = useRef({ off, onDrop });
  useEffect(() => {
    now.current = { off, onDrop };
  });
  useEffect(() => {
    // 只管文件：在输入框之间拖动选中的字，照浏览器自己的来。弹窗开着时放不进来，但也不能让浏览器改为打开那个文件。
    const mine = (event: DragEvent) => Boolean(event.dataTransfer?.types.includes('Files'));
    const shut = () => now.current.off || Boolean(document.querySelector('dialog[open]'));
    const drag = (event: DragEvent) => {
      if (!mine(event)) return;
      setOver(!shut());
      if (event.defaultPrevented || !event.dataTransfer) return;
      event.preventDefault();
      event.dataTransfer.dropEffect = shut() ? 'none' : 'copy';
    };
    const leave = (event: DragEvent) => {
      if (!event.relatedTarget) setOver(false);
    };
    const drop = (event: DragEvent) => {
      setOver(false);
      // 放在预览图那一格上的，那一格已经收下了。
      if (event.defaultPrevented || !mine(event)) return;
      event.preventDefault();
      const files = Array.from(event.dataTransfer?.files ?? []);
      if (files.length && !shut()) now.current.onDrop(files);
    };
    window.addEventListener('dragover', drag);
    window.addEventListener('dragleave', leave);
    window.addEventListener('drop', drop);
    return () => {
      window.removeEventListener('dragover', drag);
      window.removeEventListener('dragleave', leave);
      window.removeEventListener('drop', drop);
    };
  }, []);
  return over;
}
