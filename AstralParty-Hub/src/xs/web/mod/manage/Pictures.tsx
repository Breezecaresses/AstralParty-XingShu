import { useEffect, useMemo, useRef, useState } from 'react';
import {
  deleteWorkshopGalleryImage,
  deleteWorkshopProjectIcon,
  updateWorkshopGalleryImage,
  uploadWorkshopGalleryImage,
  uploadWorkshopProjectIcon,
} from '../../../../shared/platformAccountClient';
import { workshopAssetUrl, type WorkshopGalleryImage } from '../../../../shared/workshopClient';
import { Mark } from '../../../launcher/Glyph';
import { useZh } from '../../shell';
import { TwoStep } from '../../TwoStep';
import { IMAGES, pictureTrouble, textTrouble } from '../../form/edits';
import { handFocus } from '../../focus';
import { Field, PickArea, PickButton, Result } from '../../form/parts';
import type { Said } from '../../form/useSaving';
import { Told, whyNot } from '../../whyNot';
import { Part } from './Part';
import { COVER_LIMIT, MOST_SHOTS, SHOT_LIMIT } from './rules';
import { useForm, useManage, useTask } from './useManage';

/** 没有读到的图写一句话，不留一个破图标。 */
function Shown({ src, alt }: { src: string; alt: string }) {
  const zh = useZh();
  const [broken, setBroken] = useState('');
  if (broken === src) return <small>{zh ? '这张图暂时无法显示' : 'This picture did not load'}</small>;
  return <img src={src} alt={alt} loading="lazy" decoding="async" onError={() => setBroken(src)} />;
}

function Cover() {
  const zh = useZh();
  const { item, mod } = useManage();
  const { busy, said, setSaid, run } = useTask('pictures');
  const acts = useRef<HTMLDivElement>(null);
  const src = workshopAssetUrl(item.previewUrl);
  const pick = ([file]: File[]) => {
    const trouble = pictureTrouble(file, COVER_LIMIT, zh);
    if (trouble) setSaid({ good: false, text: trouble });
    else void run(() => uploadWorkshopProjectIcon(item.id, file), zh ? '封面图已更换。' : 'The cover is updated.');
  };
  return (
    <div className="xsm-cover">
      <span className="xsm-frame">{src ? <Shown src={src} alt={zh ? '现在的封面图' : 'The current cover'} /> : <small>{zh ? '没有封面图' : 'No cover'}</small>}</span>
      <div>
        <h3>{zh ? '封面图' : 'Cover'}</h3>
        <p className="xsf-fine">
          {mod.official ? (zh ? '官方模组在网页上使用固定的图形，不显示封面图。' : 'On the web, official mods use a fixed symbol instead of the cover.') : zh ? '显示在模组页上，在首页选中这个模组时也会出现。显示成正方形，多出来的部分会裁掉。' : 'Shown on the mod page, and on the home page when this mod is picked. It is cropped to a square.'}
          {zh ? 'PNG、JPG 或 WebP，最大 2 MB，选择以后立即上传。' : ' PNG, JPG or WebP, up to 2 MB. It is uploaded as soon as you choose it.'}
        </p>
        <div ref={acts} className="xsf-save">
          <PickButton accept={IMAGES} disabled={busy} onPick={pick}>{busy ? (zh ? '正在保存…' : 'Saving…') : src ? (zh ? '更换封面图' : 'Replace') : zh ? '上传封面图' : 'Upload a cover'}</PickButton>
          {src && !busy && (
            <TwoStep
              className="xs-btn xs-btn--quiet"
              label={zh ? '恢复默认' : 'Use the default'}
              sure={zh ? '确定删除这张封面图？' : 'Delete this cover?'}
              onSure={() => void run(() => deleteWorkshopProjectIcon(item.id), zh ? '已恢复默认。' : 'Back to the default.').then(() => handFocus(acts.current?.querySelector('input')))}
            />
          )}
          <Result said={said} />
        </div>
      </div>
    </div>
  );
}

function Shot({ image, at, onGone }: { image: WorkshopGalleryImage; at: number; onGone: (said: Said, box: Element | null) => void }) {
  const zh = useZh();
  const { item } = useManage();
  const base = useMemo(() => ({ caption: image.caption ?? '' }), [image.caption]);
  const { form, now, dirty, troubles, busy, said, set, save } = useForm('pictures', base, ({ caption }) => ({ caption: textTrouble(caption, { most: 80 }, zh) }));
  const act = useTask('pictures');
  const box = useRef<HTMLLIElement>(null);
  const name = zh ? `第 ${at} 张` : `Screenshot ${at}`;
  return (
    <li ref={box} tabIndex={-1}>
      <span className="xsm-frame">
        <Shown src={workshopAssetUrl(image.url)} alt={image.caption?.trim() || (zh ? `${name}截图` : name)} />
        {image.featured && <em className="xs-tag">{zh ? '主图' : 'Main picture'}</em>}
      </span>
      <form
        ref={form}
        noValidate
        onSubmit={(event) => {
          const { submitter } = event.nativeEvent as SubmitEvent;
          act.setSaid(null); // 下面只写最近一次的结果
          void save(event, (sent) => updateWorkshopGalleryImage(item.id, image.id, { caption: sent.caption?.trim() }), zh ? '已保存。' : 'Saved.').then((next) => next && handFocus(box.current, submitter));
        }}
      >
        <Field label={zh ? `${name}的说明（选填）` : `${name}: caption (optional)`} text={now.caption} most={80} trouble={troubles.caption}>
          {(control) => <input {...control} className="xs-input" autoComplete="off" value={now.caption} onChange={(event) => set({ caption: event.target.value })} />}
        </Field>
        <div className="xsf-save">
          {(dirty || busy) && <button type="submit" className="xs-btn xs-btn--primary" aria-disabled={busy || undefined} aria-busy={busy || undefined}>{busy ? (zh ? '正在保存…' : 'Saving…') : zh ? '保存说明' : 'Save the caption'}</button>}
          {!image.featured && (
            <button
              type="button"
              className="xs-btn xs-btn--outline"
              aria-disabled={act.busy || undefined}
              aria-label={zh ? `设为主图，${name}` : `Set as main: ${name}`}
              onClick={({ currentTarget }) => void act.run(() => updateWorkshopGalleryImage(item.id, image.id, { featured: true }), zh ? '已设为主图。' : 'This is now the main picture.').then((next) => next && handFocus(box.current, currentTarget))}
            >
              {zh ? '设为主图' : 'Set as main'}
            </button>
          )}
          <TwoStep
            className="xs-btn xs-btn--quiet"
            label={zh ? '删除' : 'Delete'}
            sure={zh ? '确定删除？' : 'Delete it?'}
            busy={act.busy}
            onSure={() => {
              const text = zh ? '已删除 1 张截图。' : 'Deleted.';
              void act.run(() => deleteWorkshopGalleryImage(item.id, image.id), text).then((next) => (next ? onGone({ good: true, text }, box.current) : handFocus(box.current)));
            }}
          />
          <Result said={act.said ?? said} />
        </div>
      </form>
    </li>
  );
}

function Gallery() {
  const zh = useZh();
  const { item, took } = useManage();
  const { busy, said, setSaid, run } = useTask('pictures');
  const [step, setStep] = useState('');
  /** 选了却没有上传的，各写一句为什么。 */
  const [skipped, setSkipped] = useState<readonly string[]>([]);
  const title = useRef<HTMLHeadingElement>(null);
  const shots = item.gallery ?? [];
  const room = Math.max(0, MOST_SHOTS - shots.length);

  // 传满以后，选图的那一块就没有了。
  const before = useRef(room);
  useEffect(() => {
    if (before.current && !room) handFocus(title.current);
    before.current = room;
  }, [room]);

  // 一次可以选好几张，一张一张传，传好一张就显示一张。哪张没有成功就停在哪张。
  const add = (files: File[]) => {
    const checked = files.map((file) => ({ file, trouble: pictureTrouble(file, SHOT_LIMIT, zh) }));
    const good = checked.filter(({ trouble }) => !trouble).map(({ file }) => file);
    const chosen = good.slice(0, room);
    setSaid(null);
    setSkipped([
      ...checked.filter(({ trouble }) => trouble).map(({ file, trouble }) => (zh ? `“${file.name}”没有上传。${trouble}` : `“${file.name}” was not uploaded. ${trouble}`)),
      ...(good.length > room ? [zh ? `最多 ${MOST_SHOTS} 张截图，后面 ${good.length - room} 张没有上传。` : `At most ${MOST_SHOTS} screenshots: the last ${good.length - room} were not uploaded.`] : []),
    ]);
    if (!chosen.length) return;
    void run(async () => {
      let latest = item;
      for (const [i, file] of chosen.entries()) {
        setStep(chosen.length > 1 ? (zh ? `正在上传第 ${i + 1} 张，共 ${chosen.length} 张…` : `Uploading ${i + 1} of ${chosen.length}…`) : zh ? '正在上传…' : 'Uploading…');
        try {
          latest = await uploadWorkshopGalleryImage(item.id, { file });
        } catch (reason) {
          const rest = chosen.length - i - 1;
          const why = whyNot(reason, zh, zh ? '' : 'Please try again later.', { keep: true });
          throw new Told(zh ? `“${file.name}”没有上传成功。${why}${rest ? `后面 ${rest} 张也没有上传。` : ''}` : `“${file.name}” was not uploaded. ${why}${rest ? ` Nor were the ${rest} after it.` : ''}`);
        }
        if (i < chosen.length - 1) took(latest);
      }
      return latest;
    }, zh ? `已添加 ${chosen.length} 张截图。` : `Added ${chosen.length}.`);
  };

  return (
    <>
      <h3 ref={title} tabIndex={-1}>{zh ? '截图' : 'Screenshots'}<span className="xsf-count">{shots.length}/{MOST_SHOTS}</span></h3>
      <p className="xsf-fine">{zh ? '显示在模组页上，顺序和下面一样。主图同时用作启动器里模组页的封面。' : 'Shown on the mod page in the same order as below. The main picture is also the cover on the launcher’s mod page.'}</p>
      {room > 0 ? (
        <PickArea accept={IMAGES} multiple disabled={busy} onPick={add}>
          <Mark name="plus" />
          <strong>{busy ? step : <>{zh ? '添加截图' : 'Add screenshots'}<span className="xsf-drag">{zh ? '，或者把图片拖到这里' : ' or drop them here'}</span></>}</strong>
          <small>{zh ? '可以一次选择几张。PNG、JPG 或 WebP，每张最大 4 MB，选择以后立即上传。' : 'You can choose several. PNG, JPG or WebP, up to 4 MB each. They are uploaded as soon as you choose them.'}</small>
        </PickArea>
      ) : (
        <p className="xsf-fine">{zh ? `已经有 ${MOST_SHOTS} 张，删除一张以后可以继续添加。` : `There are already ${MOST_SHOTS}. Delete one to add another.`}</p>
      )}
      {skipped.length > 0 && <ul className="xsw-error" role="alert">{skipped.map((text) => <li key={text}>{text}</li>)}</ul>}
      <Result said={said} />
      {shots.length > 0 && (
        <ul className="xsm-shots">
          {shots.map((image, i) => (
            <Shot
              key={image.id}
              image={image}
              at={i + 1}
              onGone={(result, box) => {
                setSaid(result);
                handFocus(title.current, box);
              }}
            />
          ))}
        </ul>
      )}
    </>
  );
}

/** 图片：封面图和截图。每张都是选好就上传，没有草稿；只有说明文字要点保存。 */
export function Pictures() {
  const zh = useZh();
  return (
    <Part id="pictures" title={zh ? '图片' : 'Pictures'}>
      <Cover />
      <Gallery />
    </Part>
  );
}
