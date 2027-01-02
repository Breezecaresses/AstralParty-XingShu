/** 球能调到多小、多大，和后端、游戏里的一样。 */
export const LEAST = 36;
export const MOST = 200;
const ratio = () => (typeof window === 'undefined' ? 1 : window.devicePixelRatio || 1);
/** 球是 21 格，一格是整数个实际像素。大小按一格一格调，每一档才都看得出变化。 */
export const cellOf = (size: number, pixels = ratio()) => Math.max(1, Math.round((size * pixels) / 21));
export const sizeOfCell = (cell: number, pixels = ratio()) => Math.min(MOST, Math.max(LEAST, (cell * 21) / pixels));
