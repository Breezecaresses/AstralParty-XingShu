import { useEffect, useState } from 'react';

/** 选好的图片在这个页面里的地址。换一张、离开时放掉。 */
export function usePicture(file: File | null): string {
  const [url, setUrl] = useState('');
  useEffect(() => {
    if (!file) return undefined;
    const next = URL.createObjectURL(file);
    setUrl(next);
    return () => {
      setUrl('');
      URL.revokeObjectURL(next);
    };
  }, [file]);
  return url;
}
