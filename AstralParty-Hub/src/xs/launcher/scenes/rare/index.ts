import type { Scene } from '../scene.ts';
import { abyss } from './abyss.ts';
import { aurora } from './aurora.ts';
import { dinosaurAwake } from './dinosaur-awake.ts';
import { foxfire } from './foxfire.ts';
import { ghostship } from './ghostship.ts';
import { goldenLion } from './golden-lion.ts';
import { ink } from './ink.ts';
import { neon } from './neon.ts';

/** 隐藏款：前二十拍和平常的场景一模一样，然后变成别的，最后变回来。 */
export const RARE: readonly Scene[] = [foxfire, abyss, ghostship, dinosaurAwake, aurora, neon, ink, goldenLion];
