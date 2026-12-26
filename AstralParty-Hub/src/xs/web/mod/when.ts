/** 日期怎么写。今年的不写年份。更新记录里只有年月日，写哪天就是哪天：直接交给 Date 会当成格林尼治时间，在美洲看就早了一天。 */
export function dayOf(date: string | number, zh: boolean): string {
  const day = typeof date === 'string' ? date.match(/^\s*(\d{4})-(\d{1,2})-(\d{1,2})\s*$/u) : null;
  const at = day ? new Date(Number(day[1]), Number(day[2]) - 1, Number(day[3])) : new Date(typeof date === 'number' ? date * 1000 : date);
  if (Number.isNaN(at.getTime())) return '';
  const old = at.getFullYear() !== new Date().getFullYear();
  if (zh) return `${old ? `${at.getFullYear()} 年 ` : ''}${at.getMonth() + 1} 月 ${at.getDate()} 日`;
  return at.toLocaleDateString('en-US', { month: 'short', day: 'numeric', ...(old ? { year: 'numeric' } : {}) });
}

/** 留言的时间：一小时内写几分钟前，一天内写几小时前，再早写日期。 */
export function agoOf(seconds: number, zh: boolean): string {
  if (!seconds) return '';
  const minutes = Math.max(0, Math.floor((Date.now() / 1000 - seconds) / 60));
  if (minutes < 1) return zh ? '刚刚' : 'just now';
  if (minutes < 60) return zh ? `${minutes} 分钟前` : `${minutes} min ago`;
  if (minutes < 60 * 24) return zh ? `${Math.floor(minutes / 60)} 小时前` : `${Math.floor(minutes / 60)} h ago`;
  return dayOf(seconds, zh);
}

/** 文件大小：616 KB、61.7 MB。 */
export function sizeOf(bytes?: number | null): string {
  if (!bytes || bytes <= 0) return '';
  if (bytes < 1024 * 1024) return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  const mb = bytes / 1024 / 1024;
  return `${mb < 100 ? mb.toFixed(1).replace(/\.0$/u, '') : Math.round(mb)} MB`;
}
