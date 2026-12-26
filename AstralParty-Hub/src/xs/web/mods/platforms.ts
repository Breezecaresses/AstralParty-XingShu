/** 游戏的哪个版本，写给玩家看的短名字。认不出来的照原样写。 */
export function channelName(code: string, zh: boolean): string {
  if (code === 'PC') return zh ? '电脑版' : 'PC';
  if (code === 'ANDROID_CN') return zh ? '安卓' : 'Android';
  if (code === 'STEAM_CN') return 'Steam';
  if (code === 'STEAM_GLOBAL') return zh ? 'Steam 国际服' : 'Steam Global';
  if (code === 'TAPTAP') return 'TapTap';
  if (code === 'BILIBILI') return zh ? 'B 站' : 'Bilibili';
  return code === 'WEGAME' ? 'WeGame' : code;
}

/** 选渠道、写游戏账号是哪个渠道的时候用的全名：国服和国际服要分得清。 */
export function platformName({ id, labelZh, labelEn }: { id: string; labelZh: string; labelEn: string }, zh: boolean): string {
  if (id === 'BILIBILI') return zh ? 'B 站' : 'Bilibili';
  if (id === 'ANDROID_CN') return zh ? '安卓手机' : 'Android';
  return zh ? labelZh : labelEn;
}
