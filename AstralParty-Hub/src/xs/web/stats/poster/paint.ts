import { initialOf } from '../../Avatar';
import { cellAt, inksOf, pathsOf } from '../../figures/draw';
import { heroPicture } from '../../figures/heroes';
import { spot, squaresOf } from '../facts';
import type { Look } from './look';
import type { Poster } from './plan';

/** 画布上一个单位画成两个点，放大看也清楚。 */
const SCALE = 2;
/** 一张图最多多少个点：再大，苹果的浏览器画不出来。角色多到超过的，整张画小一些。 */
const MOST = 16_700_000;
const PAD = 56;
const ROW = 50;
const TILE = 38;
/** 小人一格多大。乘上 SCALE 要是整数，每一格才一样宽。 */
const DOT = 2.5;
const ART = 216;
const GAP = 26;
const SITE = 'astralparty-xingshu.lanxichaxu.cn/xingshu-hub/stats';
const STAR = 'M12 2l2.6 7.4L22 12l-7.4 2.6L12 22l-2.6-7.4L2 12l7.4-2.6z';

interface Type {
  size: number;
  colour: string;
  weight?: number;
  serif?: boolean;
  right?: boolean;
}

/** 把排行画成一张图。 */
export async function paintPoster(poster: Poster, look: Look, dark: boolean): Promise<Blob> {
  const read = (name: keyof Look) => look[name];
  const [ink, ink2, ink3, line, tile, pink] = (['--xs-text', '--xs-text-2', '--xs-text-3', '--xs-line', '--xs-tile', '--xs-pink'] as const).map(read);
  const families = { serif: read('--xs-font-serif'), sans: read('--xs-font-sans') };
  // 宋体切成了许多份，先把用得到的几份取来。取不到就用系统里的。
  await document.fonts.load(`900 60px ${families.serif}`, `${poster.lines.join('')}${poster.notesTitle}星枢`).catch(() => undefined);

  const canvas = document.createElement('canvas');
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error('这个浏览器不能画图');

  const setType = ({ size, weight = 400, serif = false }: Omit<Type, 'colour'>) => {
    ctx.font = `${serif ? 900 : weight} ${size}px ${serif ? families.serif : families.sans}`;
  };
  const wide = (words: string, type: Omit<Type, 'colour'>) => {
    setType(type);
    return ctx.measureText(words).width;
  };
  /** 一行放不下的折行：英文从空格断，中文从字中间断，标点不放在行首。 */
  const wrap = (words: string, size: number, most: number): string[] => {
    setType({ size });
    const rows = [''];
    for (const bit of words.match(/[\w.,'’%:/()+-]+ ?|[\s\S][，。、；：”）]*/gu) ?? []) {
      const row = rows[rows.length - 1];
      if (row && ctx.measureText(row + bit.trimEnd()).width > most) rows.push(bit);
      else rows[rows.length - 1] = row + bit;
    }
    return rows.map((row) => row.trim());
  };

  /* -- 先量字：每一列多宽，剩下的都给中间那一排小方格 -- */
  const { columns, average, rows, scale } = poster;
  const widths = columns.map(({ name, on }, i) => Math.ceil(Math.max(
    wide(name, { size: 14, weight: on ? 700 : 400 }),
    wide(average.cells[i], { size: 15 }),
    ...rows.map(({ cells }) => wide(cells[i], { size: 16, weight: on ? 700 : 400 })),
  )));
  const names = Math.ceil(Math.max(
    wide(average.name, { size: 15 }),
    ...rows.map(({ name, called }) => wide(name, { size: 17, weight: 600 }) + (called ? 8 + wide(called, { size: 13 }) : 0)),
  ));
  const left = PAD + 36 + TILE + 14;
  const numbers = widths.reduce((sum, one) => sum + one + GAP, 0);
  const width = Math.ceil(Math.max(1520, left + names + 28 + 230 + 10 + numbers + PAD));
  const chart = { from: left + names + 28, to: width - PAD - numbers - 10 };
  const rights = widths.map((_, i) => width - PAD - widths.slice(i + 1).reduce((sum, one) => sum + one + GAP, 0));

  const beside = width - 2 * PAD - ART - 56;
  const size = Math.min(60, (60 * beside) / Math.max(...poster.lines.map((words) => wide(words, { size: 60, serif: true }))));
  const where = wrap(poster.where, 18, beside);
  const head = Math.round(Math.max(PAD + ART * 1.05 + 36, PAD + size * 2.44 + 20 + where.length * 30 + 24));
  const first = head + 44 + 36 + 10;
  const yOf = (i: number) => first + i * ROW + (poster.cut >= 0 && i >= poster.cut ? 46 : 0);
  const absent = poster.absent ? wrap(poster.absent, 14, width - 2 * PAD) : [];
  const notes = poster.notes.flatMap((note) => wrap(note, 14, width - 2 * PAD));
  const under = yOf(rows.length) + (absent.length ? absent.length * 24 + 18 : 0) + 18;
  const brand = under + 34 + 36 + notes.length * 24 + 26;
  const height = Math.ceil(brand + 36 + 44);

  const times = Math.min(SCALE, Math.sqrt(MOST / (width * height)));
  canvas.width = Math.floor(width * times);
  canvas.height = Math.floor(height * times);
  ctx.scale(times, times);
  ctx.textBaseline = 'middle';

  const outline = (x: number, y: number, w: number, h: number, r: number) => {
    ctx.beginPath();
    ctx.moveTo(x + r, y);
    ctx.arcTo(x + w, y, x + w, y + h, r);
    ctx.arcTo(x + w, y + h, x, y + h, r);
    ctx.arcTo(x, y + h, x, y, r);
    ctx.arcTo(x, y, x + w, y, r);
    ctx.closePath();
  };
  const fill = (colour: string, x: number, y: number, w: number, h: number, r = 0) => {
    ctx.fillStyle = colour;
    if (!r) {
      ctx.fillRect(x, y, w, h);
      return;
    }
    outline(x, y, w, h, r);
    ctx.fill();
  };
  const write = (words: string, x: number, y: number, type: Type) => {
    setType(type);
    ctx.fillStyle = type.colour;
    ctx.textAlign = type.right ? 'right' : 'left';
    ctx.fillText(words, x, y);
  };

  fill(read('--xs-bg'), 0, 0, width, height);

  /* -- 标题，和排在最前面的那个角色 -- */
  poster.lines.forEach((words, i) => write(words, PAD - 2, PAD + size * (0.62 + i * 1.22), { size, serif: true, colour: ink }));
  where.forEach((words, i) => write(words, PAD, PAD + size * 2.44 + 34 + i * 30, { size: 18, colour: ink2 }));
  const art = { x: width - PAD - ART, y: PAD };
  fill(read('--side'), art.x, art.y + ART * 0.05, ART, ART, ART * 0.12);
  fill(read('--xs-raised'), art.x, art.y, ART, ART, ART * 0.12);
  ctx.save();
  outline(art.x, art.y, ART, ART, ART * 0.12);
  ctx.clip();
  ctx.translate(art.x, art.y);
  ctx.scale(ART / 18, ART / 18);
  ctx.fillStyle = 'rgba(255, 255, 255, 0.055)';
  for (let i = 0; i < 18 * 18; i += 1) ctx.fill(new Path2D(cellAt(i % 18, Math.floor(i / 18))));
  const top = rows.length ? heroPicture(rows[0].id) : undefined;
  if (!top && rows.length) {
    const letter = initialOf(rows[0].name);
    write(letter, (18 - wide(letter, { size: 9, serif: true })) / 2, 9, { size: 9, serif: true, colour: '#fff' });
  }
  if (top) {
    for (const [colour, path] of pathsOf([{ picture: top, x: 1, y: 1 }])) {
      ctx.fillStyle = `#${colour}`;
      ctx.fill(new Path2D(path));
    }
  }
  ctx.restore();

  /* -- 列名和平均 -- */
  const said = head + 22;
  columns.forEach(({ name, on }, i) => {
    write(name, rights[i], said, { size: 14, weight: on ? 700 : 400, right: true, colour: on ? ink : ink3 });
    if (!on) return;
    const [x, y, tip] = [rights[i] + 5, said, poster.up ? -1 : 1];
    ctx.strokeStyle = ink;
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(x, y - 2.5 * tip);
    ctx.lineTo(x + 4.5, y + 2.5 * tip);
    ctx.lineTo(x + 9, y - 2.5 * tip);
    ctx.stroke();
  });
  const long = chart.to - chart.from;
  const middle = scale.average === null ? 50 : spot(scale.average, scale.line);
  if (poster.counts) {
    fill(ink, chart.from, said - 5.5, 11, 11, 3);
    write(poster.key, chart.from + 19, said, { size: 14, colour: ink3 });
  } else {
    // 平均离哪一头太近，那一头就不写，免得叠在一起。
    const type = { size: 14, colour: ink3 };
    if (middle > 30) write(poster.ends[0], chart.from, said, type);
    if (middle < 70) write(poster.ends[1], chart.to, said, { ...type, right: true });
    const half = wide(poster.middle, type) / 2;
    write(poster.middle, Math.min(Math.max(chart.from + (long * middle) / 100, chart.from + half), chart.to - half) - half, said, type);
  }
  fill(tile, PAD - 14, head + 44, width - 2 * PAD + 28, 36, 12);
  write(average.name, left, head + 62, { size: 15, colour: ink2 });
  average.cells.forEach((words, i) => write(words, rights[i], head + 62, { size: 15, right: true, colour: ink2 }));

  /* -- 一行一个角色 -- */
  const cell = Math.min(11, (long - (scale.of - 1) * 3) / scale.of);
  rows.forEach((row, i) => {
    const y = yOf(i);
    const mid = y + ROW / 2;
    const lead = i === 0;
    const mark = lead ? pink : ink;
    if (i === poster.cut) {
      fill(line, PAD, y - 42, width - 2 * PAD, 1);
      write(poster.cutSaid, left, y - 20, { size: 14, colour: ink3 });
    }
    if (lead) fill(read('--xs-surface'), PAD - 14, y, width - 2 * PAD + 28, ROW, 14);
    else if (i > 1 && i !== poster.cut) fill(line, left, y, width - PAD - left, 1);
    write(String(i + 1), PAD + 22, mid, { size: 14, right: true, colour: lead ? ink : ink3, weight: lead ? 700 : 400 });

    const face = { x: PAD + 36, y: y + 7 };
    if (lead) fill(read('--xsw-piece-side'), face.x, face.y + 3, TILE, TILE, 10);
    fill(lead ? pink : tile, face.x, face.y - (lead ? 1 : 0), TILE, TILE, 10);
    const picture = heroPicture(row.id);
    if (picture) {
      const [x, foot] = [face.x + (TILE - picture.side * DOT) / 2, face.y + 32.5 - picture.side * DOT];
      inksOf(picture, dark).forEach((colour, n) => {
        if (colour) fill(colour, x + (n % picture.side) * DOT, foot + Math.floor(n / picture.side) * DOT, DOT, DOT);
      });
    } else {
      const letter = initialOf(row.name);
      write(letter, face.x + (TILE - wide(letter, { size: 18, serif: true })) / 2, mid, { size: 18, serif: true, colour: lead ? '#fff' : ink2 });
    }

    write(row.name, left, mid, { size: 17, weight: 600, colour: ink });
    if (row.called) write(row.called, left + wide(row.name, { size: 17, weight: 600 }) + 8, mid + 1, { size: 13, colour: ink3 });

    if (poster.counts) {
      const { full, part } = squaresOf(row.value ?? 0, scale.unit);
      for (let n = 0; n < full + (part ? 1 : 0); n += 1) {
        const [x, up] = [chart.from + n * (cell + 3), mid - cell / 2];
        fill(n < full ? mark : line, x, up, cell, cell, Math.min(3, cell / 3));
        if (n < full) continue;
        ctx.save();
        ctx.beginPath();
        ctx.rect(x, up, (cell * part) / 100, cell);
        ctx.clip();
        fill(mark, x, up, cell, cell, Math.min(3, cell / 3));
        ctx.restore();
      }
    } else {
      fill(line, chart.from, mid - 1, long, 2);
      if (scale.average !== null) fill(line, chart.from + (long * middle) / 100 - 1, y, 2, ROW);
      if (row.value !== null) {
        const x = chart.from + (long * spot(row.value, scale.line)) / 100 - 7;
        fill(row.few ? read('--xs-outline') : mark, x, mid - 7, 14, 14, 4);
        if (row.few) fill(read(lead ? '--xs-surface' : '--xs-bg'), x + 2, mid - 5, 10, 10, 2.5);
      }
    }
    row.cells.forEach((words, n) => write(words, rights[n], mid, {
      // 出场太少的胜率写成灰色，正照着它排也一样。
      size: 16, right: true, ...(columns[n].rough && row.rough ? { colour: ink3 } : columns[n].on ? { weight: 700, colour: ink } : { colour: ink2 }),
    }));
  });

  /* -- 下面的说明，和从哪里来的 -- */
  absent.forEach((words, i) => write(words, PAD, yOf(rows.length) + 24 + i * 24, { size: 14, colour: ink3 }));
  fill(line, PAD, under, width - 2 * PAD, 1);
  write(poster.notesTitle, PAD, under + 40, { size: 20, serif: true, colour: ink });
  notes.forEach((words, i) => write(words, PAD, under + 76 + i * 24, { size: 14, colour: ink3 }));
  fill(read('--xs-raised'), PAD, brand, 36, 36, 10);
  ctx.save();
  ctx.translate(PAD + 7, brand + 7);
  ctx.scale(22 / 24, 22 / 24);
  ctx.fillStyle = read('--xs-yellow');
  ctx.fill(new Path2D(STAR));
  ctx.restore();
  write('星枢', PAD + 48, brand + 18, { size: 22, serif: true, colour: ink });
  write(SITE, PAD + 48 + wide('星枢', { size: 22, serif: true }) + 16, brand + 19, { size: 15, colour: ink3 });
  write(poster.made, width - PAD, brand + 19, { size: 15, right: true, colour: ink3 });

  const made = await new Promise<Blob | null>((resolve) => { canvas.toBlob(resolve, 'image/png'); });
  // 苹果的浏览器给所有画布的内存有个上限，用完就还回去。
  canvas.width = 0;
  canvas.height = 0;
  if (!made) throw new Error('没有生成图片');
  return made;
}
