import { useState } from 'react';
import { Link } from 'react-router-dom';
import { counted } from '../counted';
import { Mark } from '../Glyph';
import { album } from './album';
import { tallyOf, useMedalCase } from './medals/case';
import { SCENES } from './scenes';
import ScenePicture from './ScenePicture';

/** 数据页图鉴下面的一格：看过几个小场景，点进去再看一遍。画面是最近一次新看到的那个。 */
export default function SceneCell({ zh }: { zh: boolean }) {
  const [seen] = useState(album);
  const { had } = tallyOf(useMedalCase());
  const known = SCENES.filter((scene) => seen[scene.id]);
  const latest = known.reduce((best, scene) => (seen[scene.id] > seen[best.id] ? scene : best), known[0]);
  return (
    <Link to="/player/scenes" className="xs-chk-cell xs-chk-cell--wide xs-chk-cell--scenes">
      <span>
        <strong>
          {zh ? '彩蛋收藏' : 'Launch bar scenes'}
          {known.length > 0 && <i>{known.length}</i>}
        </strong>
        <span>
          {had
            ? zh ? `过节时看过的小场景，和获得的 ${had} 枚奖章` : `The holiday scenes you have seen, and ${counted(had, 'medal')} earned`
            : zh ? '过节时在启动栏上看过的小场景，可以再看一遍' : 'The little holiday scenes you have seen, to watch again'}
        </span>
      </span>
      <ScenePicture scene={latest ?? SCENES[0]} hidden={!latest} />
      <Mark name="go" />
    </Link>
  );
}
