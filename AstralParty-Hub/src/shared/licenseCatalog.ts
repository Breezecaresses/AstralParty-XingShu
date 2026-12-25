/**
 * Unified catalog for open-source, Creative Commons, and community mod licenses.
 * Resolves any common spelling/casing/version variant into structured Chinese/English
 * permissions, conditions, limitations, and verified official deed URLs.
 */

export interface LicenseInfo {
  id: string;
  displayName: string;
  fullNameZh: string;
  fullNameEn: string;
  category: 'cc' | 'oss' | 'community' | 'proprietary' | 'custom';
  officialUrl: string | null;
  officialLabelZh?: string;
  officialLabelEn?: string;
  summaryZh: string;
  summaryEn: string;
  permissionsZh: string[];
  permissionsEn: string[];
  conditionsZh: string[];
  conditionsEn: string[];
  limitationsZh: string[];
  limitationsEn: string[];
}

export const LICENSE_PRESET_OPTIONS: readonly string[] = [
  'CC BY-NC-SA 4.0',
  'CC BY-NC 4.0',
  'CC BY-NC-ND 4.0',
  'CC BY-SA 4.0',
  'CC BY 4.0',
  'CC BY-ND 4.0',
  'CC0 1.0',
  'MIT',
  'Apache-2.0',
  'GPL-3.0',
  'LGPL-3.0',
  'MPL-2.0',
  'BSD-3-Clause',
  'Unlicense',
  '社区非商用分享',
  '社区授权',
  'All Rights Reserved',
];

const LICENSE_DB: Record<string, LicenseInfo> = {
  'CC-BY-NC-SA-4.0': {
    id: 'CC-BY-NC-SA-4.0',
    displayName: 'CC BY-NC-SA 4.0',
    fullNameZh: '知识共享 署名-非商业性使用-相同方式共享 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by-nc-sa/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '允许在非商业前提下自由分享、转载与二次创作（如改图、整合包收录），但必须注明原作者并沿用相同许可证发布。',
    summaryEn: 'You may share and adapt this work for non-commercial purposes as long as you credit the author and distribute adaptations under the same license.',
    permissionsZh: ['自由复制、分发与分享作品', '允许二次改编、重混与基于原素材再创作'],
    permissionsEn: ['Share — copy and redistribute in any medium', 'Adapt — remix, transform, and build upon the material'],
    conditionsZh: ['署名（BY）：必须保留原作者署名并提供协议链接', '相同方式共享（SA）：二次创作须以相同或兼容协议分发'],
    conditionsEn: ['Attribution (BY) — give appropriate credit and indicate changes', 'ShareAlike (SA) — distribute contributions under the same license'],
    limitationsZh: ['非商业性使用（NC）：禁止用于任何付费售卖、倒卖或商业盈利目的', '不提供担保责任'],
    limitationsEn: ['NonCommercial (NC) — may not use the material for commercial purposes', 'No warranties are given'],
  },
  'CC-BY-NC-4.0': {
    id: 'CC-BY-NC-4.0',
    displayName: 'CC BY-NC 4.0',
    fullNameZh: '知识共享 署名-非商业性使用 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution-NonCommercial 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by-nc/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '允许在非商业前提下自由分享与二次创作，只需注明原作者来源，不强制衍生作品沿用相同协议。',
    summaryEn: 'You may share and adapt this work for non-commercial purposes with proper attribution.',
    permissionsZh: ['自由复制、分发与分享作品', '允许二次改编与基于本作品再创作'],
    permissionsEn: ['Share — copy and redistribute freely', 'Adapt — remix, transform, and build upon the material'],
    conditionsZh: ['署名（BY）：必须注明原作者、标明修改之处并附协议说明'],
    conditionsEn: ['Attribution (BY) — credit the creator and indicate changes'],
    limitationsZh: ['非商业性使用（NC）：禁止用于商业盈利、付费合集或倒卖', '不提供担保责任'],
    limitationsEn: ['NonCommercial (NC) — no commercial usage allowed', 'No warranties are given'],
  },
  'CC-BY-NC-ND-4.0': {
    id: 'CC-BY-NC-ND-4.0',
    displayName: 'CC BY-NC-ND 4.0',
    fullNameZh: '知识共享 署名-非商业性使用-禁止演绎 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution-NonCommercial-NoDerivatives 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by-nc-nd/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '允许在非商业且保持作品原貌的前提下免费下载与分享，但禁止商业用途且禁止公开发布修改后的二次版本。',
    summaryEn: 'You may download and share the unmodified work non-commercially with attribution.',
    permissionsZh: ['在保持原样前提下自由下载、自用与非商用分享'],
    permissionsEn: ['Share unmodified material for non-commercial purposes'],
    conditionsZh: ['署名（BY）：必须完整保留原作者署名与出处'],
    conditionsEn: ['Attribution (BY) — credit the original creator'],
    limitationsZh: ['非商业性使用（NC）：禁止任何商业盈利与付费倒卖', '禁止演绎（ND）：禁止分发修改、魔改或裁剪后的再发布版本'],
    limitationsEn: ['NonCommercial (NC) — no commercial use', 'NoDerivatives (ND) — modified versions may not be distributed'],
  },
  'CC-BY-SA-4.0': {
    id: 'CC-BY-SA-4.0',
    displayName: 'CC BY-SA 4.0',
    fullNameZh: '知识共享 署名-相同方式共享 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution-ShareAlike 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by-sa/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '允许自由复制、分享与改编，但必须署名且任何衍生作品必须沿用相同许可协议开放共享。',
    summaryEn: 'Free to share and adapt for any purpose, provided you credit the author and share alike.',
    permissionsZh: ['自由复制、分发与公开分享', '允许二次改编与再创作'],
    permissionsEn: ['Share freely', 'Adapt and remix freely'],
    conditionsZh: ['署名（BY）：注明原作者与修改内容', '相同方式共享（SA）：衍生作品须采用相同协议发布'],
    conditionsEn: ['Attribution (BY)', 'ShareAlike (SA)'],
    limitationsZh: ['不得施加额外的法律条款或技术措施限制他人权利', '不提供担保责任'],
    limitationsEn: ['No additional legal or technological restrictions', 'No warranties'],
  },
  'CC-BY-4.0': {
    id: 'CC-BY-4.0',
    displayName: 'CC BY 4.0',
    fullNameZh: '知识共享 署名 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '最宽松的署名协议之一：只需给予适当署名即可自由分享、修改与二次分发。',
    summaryEn: 'Permissive license allowing sharing and adaptation for any purpose with attribution.',
    permissionsZh: ['自由复制、分发与分享', '允许二次改编与基于原作品构建新作品'],
    permissionsEn: ['Share freely', 'Adapt freely'],
    conditionsZh: ['署名（BY）：必须标明原作者、来源链接与是否作出修改'],
    conditionsEn: ['Attribution (BY) — give appropriate credit'],
    limitationsZh: ['不提供担保责任'],
    limitationsEn: ['No warranties'],
  },
  'CC-BY-ND-4.0': {
    id: 'CC-BY-ND-4.0',
    displayName: 'CC BY-ND 4.0',
    fullNameZh: '知识共享 署名-禁止演绎 4.0 国际许可协议',
    fullNameEn: 'Creative Commons Attribution-NoDerivatives 4.0 International',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/licenses/by-nd/4.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons 官方中文条款页',
    officialLabelEn: 'View Official Creative Commons Deed',
    summaryZh: '允许保留署名原样分发作品，但禁止公开发布修改后的衍生版本。',
    summaryEn: 'Allows redistribution of the unmodified work with credit; modified versions cannot be distributed.',
    permissionsZh: ['保持原样前提下自由分发与转载'],
    permissionsEn: ['Redistribute unmodified copies'],
    conditionsZh: ['署名（BY）：必须保留原作者署名与出处'],
    conditionsEn: ['Attribution (BY)'],
    limitationsZh: ['禁止演绎（ND）：不得分发二次修改后的版本'],
    limitationsEn: ['NoDerivatives (ND) — modified versions may not be distributed'],
  },
  'CC0-1.0': {
    id: 'CC0-1.0',
    displayName: 'CC0 1.0',
    fullNameZh: '知识共享 公共领域贡献宣言 (CC0 1.0)',
    fullNameEn: 'Creative Commons Zero v1.0 Universal',
    category: 'cc',
    officialUrl: 'https://creativecommons.org/publicdomain/zero/1.0/deed.zh-hans',
    officialLabelZh: '前往 Creative Commons CC0 官方说明页',
    officialLabelEn: 'View CC0 1.0 Public Domain Dedication',
    summaryZh: '作者已放弃在法律允许范围内的著作权，任何人均可自由复制、修改、分发与使用而无需额外申请许可。',
    summaryEn: 'Dedicated to the public domain; free to copy, modify, and distribute without asking permission.',
    permissionsZh: ['可自由复制、修改、分发与使用，无署名或相同协议强制要求'],
    permissionsEn: ['Free to copy, modify, distribute, and perform without permission'],
    conditionsZh: ['无强制附加条件（尊重社区惯例建议注明来源）'],
    conditionsEn: ['No mandatory conditions'],
    limitationsZh: ['不涉及商标权或专利权转让', '按“现状”提供，不承担担保责任'],
    limitationsEn: ['No patent or trademark rights granted', 'Provided as-is without warranty'],
  },
  MIT: {
    id: 'MIT',
    displayName: 'MIT',
    fullNameZh: 'MIT 开源许可证',
    fullNameEn: 'MIT License',
    category: 'oss',
    officialUrl: 'https://opensource.org/license/mit',
    officialLabelZh: '查看 OSI 官方 MIT 协议原文',
    officialLabelEn: 'View Official MIT License (OSI)',
    summaryZh: '简洁宽松的开源软件协议：允许自由使用、复制、修改、合并与再分发，只需在副本中保留原始版权与许可声明。',
    summaryEn: 'A short and permissive license allowing reuse, modification, and distribution with copyright and license notice preserved.',
    permissionsZh: ['自由使用、复制、修改与再分发', '支持私人使用与集成整合'],
    permissionsEn: ['Use, copy, modify, merge, publish, and distribute freely'],
    conditionsZh: ['在所有副本或重要部分中保留原始版权声明与 MIT 许可声明'],
    conditionsEn: ['Include the original copyright and permission notice'],
    limitationsZh: ['按“现状”提供，作者不对任何使用后果承担担保或赔偿责任'],
    limitationsEn: ['Provided "AS IS" without warranty or liability'],
  },
  'APACHE-2.0': {
    id: 'Apache-2.0',
    displayName: 'Apache-2.0',
    fullNameZh: 'Apache 2.0 开源许可证',
    fullNameEn: 'Apache License 2.0',
    category: 'oss',
    officialUrl: 'https://www.apache.org/licenses/LICENSE-2.0',
    officialLabelZh: '查看 Apache 官方 2.0 协议原文',
    officialLabelEn: 'View Official Apache 2.0 License',
    summaryZh: '宽松开源协议，附带明确的专利授权条款；修改文件时须标明变更说明并保留版权与 NOTICE 声明。',
    summaryEn: 'Permissive license with explicit patent grant; requires preserving notices and stating significant changes.',
    permissionsZh: ['自由使用、修改、分发与专利使用授权'],
    permissionsEn: ['Commercial/private use, modification, distribution, patent grant'],
    conditionsZh: ['保留许可证与版权声明', '对修改过的文件须附显著变更说明'],
    conditionsEn: ['Preserve license/copyright notices', 'State significant changes'],
    limitationsZh: ['不包含商标使用权', '不提供担保与责任承担'],
    limitationsEn: ['No trademark rights', 'No warranty or liability'],
  },
  'GPL-3.0': {
    id: 'GPL-3.0',
    displayName: 'GPL-3.0',
    fullNameZh: 'GNU 通用公共许可证 v3.0',
    fullNameEn: 'GNU General Public License v3.0',
    category: 'oss',
    officialUrl: 'https://www.gnu.org/licenses/gpl-3.0.html',
    officialLabelZh: '查看 GNU 官方 GPL-3.0 协议原文',
    officialLabelEn: 'View Official GNU GPL-3.0 License',
    summaryZh: '强著佐权（Copyleft）开源协议：允许自由使用与修改，但公开分发修改版本或衍生作品时必须开放源代码并沿用 GPL-3.0。',
    summaryEn: 'Strong copyleft license requiring derivative works distributed publicly to disclose source under GPL-3.0.',
    permissionsZh: ['自由运行、学习、修改与重新分发软件'],
    permissionsEn: ['Run, study, modify, and redistribute freely'],
    conditionsZh: ['公开分发时必须提供完整对应源码', '衍生作品必须沿用 GPL-3.0 协议并注明修改记录'],
    conditionsEn: ['Disclose source code on distribution', 'Same license (GPL-3.0) & state changes'],
    limitationsZh: ['不提供担保与责任承担'],
    limitationsEn: ['No warranty or liability'],
  },
  'GPL-2.0': {
    id: 'GPL-2.0',
    displayName: 'GPL-2.0',
    fullNameZh: 'GNU 通用公共许可证 v2.0',
    fullNameEn: 'GNU General Public License v2.0',
    category: 'oss',
    officialUrl: 'https://www.gnu.org/licenses/old-licenses/gpl-2.0.html',
    officialLabelZh: '查看 GNU 官方 GPL-2.0 协议原文',
    officialLabelEn: 'View Official GNU GPL-2.0 License',
    summaryZh: '经典强著佐权开源协议：分发修改版或衍生程序时须公开源码并保持 GPL-2.0 授权。',
    summaryEn: 'Copyleft license requiring source disclosure and GPL-2.0 licensing for distributed derivatives.',
    permissionsZh: ['自由使用、修改与分发'],
    permissionsEn: ['Use, modify, and distribute'],
    conditionsZh: ['分发时公开源码并保留 GPL-2.0 许可证与变更说明'],
    conditionsEn: ['Disclose source, keep GPL-2.0 license and change log'],
    limitationsZh: ['不提供担保与责任承担'],
    limitationsEn: ['No warranty or liability'],
  },
  'LGPL-3.0': {
    id: 'LGPL-3.0',
    displayName: 'LGPL-3.0',
    fullNameZh: 'GNU 宽通用公共许可证 v3.0',
    fullNameEn: 'GNU Lesser General Public License v3.0',
    category: 'oss',
    officialUrl: 'https://www.gnu.org/licenses/lgpl-3.0.html',
    officialLabelZh: '查看 GNU 官方 LGPL-3.0 协议原文',
    officialLabelEn: 'View Official GNU LGPL-3.0 License',
    summaryZh: '弱著佐权协议：修改库本身须以 LGPL/GPL 开源，允许外部程序动态链接调用。',
    summaryEn: 'Weak copyleft license primarily for libraries; modifications to the library must stay LGPL/GPL.',
    permissionsZh: ['自由使用、修改、分发与动态链接集成'],
    permissionsEn: ['Use, modify, distribute, and dynamically link'],
    conditionsZh: ['修改该库本身并分发时须开源修改部分与完整协议'],
    conditionsEn: ['Disclose modifications to the library under LGPL/GPL'],
    limitationsZh: ['不提供担保与责任承担'],
    limitationsEn: ['No warranty or liability'],
  },
  'MPL-2.0': {
    id: 'MPL-2.0',
    displayName: 'MPL-2.0',
    fullNameZh: 'Mozilla 公共许可证 2.0',
    fullNameEn: 'Mozilla Public License 2.0',
    category: 'oss',
    officialUrl: 'https://www.mozilla.org/en-US/MPL/2.0/',
    officialLabelZh: '查看 Mozilla 官方 MPL-2.0 协议原文',
    officialLabelEn: 'View Official MPL-2.0 License',
    summaryZh: '文件级弱著佐权开源协议：对原协议覆盖文件的修改须以 MPL-2.0 开源，可与其余文件组合使用。',
    summaryEn: 'File-level weak copyleft license requiring modified MPL files to remain open under MPL-2.0.',
    permissionsZh: ['自由使用、修改、分发与专利授权'],
    permissionsEn: ['Use, modify, distribute, patent grant'],
    conditionsZh: ['修改受 MPL 覆盖的文件并分发时须公开对应文件源码'],
    conditionsEn: ['Disclose source of modified MPL-covered files'],
    limitationsZh: ['不包含商标权', '不提供担保责任'],
    limitationsEn: ['No trademark rights', 'No warranty'],
  },
  'BSD-3-CLAUSE': {
    id: 'BSD-3-Clause',
    displayName: 'BSD-3-Clause',
    fullNameZh: 'BSD 3 条款开源许可证',
    fullNameEn: 'BSD 3-Clause "New" or "Revised" License',
    category: 'oss',
    officialUrl: 'https://opensource.org/license/bsd-3-clause',
    officialLabelZh: '查看 OSI 官方 BSD-3-Clause 协议原文',
    officialLabelEn: 'View Official BSD-3-Clause License',
    summaryZh: '宽松开源协议：保留版权声明即可自由使用与修改，但未经许可不得使用原作者名称为衍生产品背书。',
    summaryEn: 'Permissive license requiring copyright retention and forbidding use of author names for endorsement.',
    permissionsZh: ['自由使用、修改与再分发'],
    permissionsEn: ['Use, modify, and redistribute'],
    conditionsZh: ['保留版权声明与免责条款'],
    conditionsEn: ['Preserve copyright notice and disclaimer'],
    limitationsZh: ['未经书面许可不得使用原作者或机构名义作推广背书', '不提供担保责任'],
    limitationsEn: ['No endorsement using contributor names', 'No warranty'],
  },
  'BSD-2-CLAUSE': {
    id: 'BSD-2-Clause',
    displayName: 'BSD-2-Clause',
    fullNameZh: 'BSD 2 条款开源许可证',
    fullNameEn: 'BSD 2-Clause "Simplified" License',
    category: 'oss',
    officialUrl: 'https://opensource.org/license/bsd-2-clause',
    officialLabelZh: '查看 OSI 官方 BSD-2-Clause 协议原文',
    officialLabelEn: 'View Official BSD-2-Clause License',
    summaryZh: '极简宽松开源协议：仅需在源码或二进制分发中保留版权与免责声明。',
    summaryEn: 'Simplified permissive license requiring only copyright and disclaimer retention.',
    permissionsZh: ['自由使用、修改与再分发'],
    permissionsEn: ['Use, modify, and redistribute'],
    conditionsZh: ['保留版权声明与免责条款'],
    conditionsEn: ['Preserve copyright notice and disclaimer'],
    limitationsZh: ['不提供担保责任'],
    limitationsEn: ['No warranty'],
  },
  ISC: {
    id: 'ISC',
    displayName: 'ISC',
    fullNameZh: 'ISC 开源许可证',
    fullNameEn: 'ISC License',
    category: 'oss',
    officialUrl: 'https://opensource.org/license/isc-license-txt',
    officialLabelZh: '查看 OSI 官方 ISC 协议原文',
    officialLabelEn: 'View Official ISC License',
    summaryZh: '功能上等同于简化版 MIT / BSD-2-Clause 的宽松开源协议。',
    summaryEn: 'Permissive license functionally equivalent to MIT / BSD-2-Clause.',
    permissionsZh: ['自由使用、复制、修改与分发'],
    permissionsEn: ['Use, copy, modify, and distribute'],
    conditionsZh: ['在副本中保留原始版权与许可声明'],
    conditionsEn: ['Preserve copyright and permission notice'],
    limitationsZh: ['不提供担保责任'],
    limitationsEn: ['No warranty'],
  },
  UNLICENSE: {
    id: 'Unlicense',
    displayName: 'Unlicense',
    fullNameZh: 'Unlicense 公共领域释放声明',
    fullNameEn: 'The Unlicense',
    category: 'oss',
    officialUrl: 'https://unlicense.org/',
    officialLabelZh: '查看 Unlicense 官方网站',
    officialLabelEn: 'View The Unlicense',
    summaryZh: '将作品无条件释放至公共领域，任何人可自由使用、修改与发布。',
    summaryEn: 'Dedicates the work to the public domain with no conditions.',
    permissionsZh: ['无条件自由复制、修改、编译与分发'],
    permissionsEn: ['Unconditional reuse, modification, and distribution'],
    conditionsZh: ['无强制条件'],
    conditionsEn: ['No conditions'],
    limitationsZh: ['不提供担保与责任承担'],
    limitationsEn: ['No warranty or liability'],
  },
  COMMUNITY_NC: {
    id: 'COMMUNITY_NC',
    displayName: '社区非商用分享',
    fullNameZh: '星枢社区非商用分享授权（参考 CC BY-NC-SA 4.0）',
    fullNameEn: 'Community Non-Commercial Share License',
    category: 'community',
    officialUrl: 'https://creativecommons.org/licenses/by-nc-sa/4.0/deed.zh-hans',
    officialLabelZh: '参考知识共享 CC BY-NC-SA 4.0 官方条款',
    officialLabelEn: 'Reference CC BY-NC-SA 4.0 Deed',
    summaryZh: '由《吉星派对》玩家社区创作者免费公开分享的二创/整合资源，仅供个人学习与游戏内免费自用，严禁任何倒卖与商业盈利。',
    summaryEn: 'Shared freely by Astral Party community creators for personal non-commercial gameplay use only.',
    permissionsZh: ['玩家免费下载并在本机游戏内使用', '保留原作者署名与出处的非商用社区推荐分享'],
    permissionsEn: ['Free personal download and in-game use', 'Non-commercial sharing with attribution'],
    conditionsZh: ['转载、整合或二改前须注明原作者，并遵循详情页说明与原作者要求'],
    conditionsEn: ['Credit the original creator and follow any extra notes in the description'],
    limitationsZh: ['严禁收费搬运、闲鱼/淘宝倒卖、付费群门槛等一切商业行为', '原始游戏与二创版权归各自权利人所有'],
    limitationsEn: ['Strictly no commercial resale or paywalled redistribution', 'All original IP belongs to respective owners'],
  },
  COMMUNITY: {
    id: 'COMMUNITY',
    displayName: '社区授权',
    fullNameZh: '星枢社区创作者授权（非商业自用）',
    fullNameEn: 'XingShu Community Creator License',
    category: 'community',
    officialUrl: 'https://creativecommons.org/licenses/by-nc-nd/4.0/deed.zh-hans',
    officialLabelZh: '参考知识共享 CC BY-NC-ND 4.0 官方条款',
    officialLabelEn: 'Reference CC BY-NC-ND 4.0 Deed',
    summaryZh: '社区创作者授权星枢工坊免费分发供玩家个人使用；如需二次修改、打包整合或跨站转载，请先联系原作者征得同意。',
    summaryEn: 'Authorized by the creator for free personal distribution on XingShu Workshop; contact the author before remixing or reposting.',
    permissionsZh: ['在星枢工坊免费下载供个人游戏体验使用'],
    permissionsEn: ['Free download for personal in-game use via XingShu Workshop'],
    conditionsZh: ['保留原作者与原素材署名信息', '二次发布或打包整合前请联系原作者授权'],
    conditionsEn: ['Keep creator credits intact', 'Ask the creator before repackaging or reposting'],
    limitationsZh: ['禁止一切商业盈利、倒卖或冒充原创行为', '涉及版权异议时可联系星枢管理员下架处理'],
    limitationsEn: ['No commercial use, resale, or misrepresentation', 'Contact admins for takedown inquiries'],
  },
  ARR: {
    id: 'ARR',
    displayName: 'All Rights Reserved',
    fullNameZh: '保留所有权利（All Rights Reserved）',
    fullNameEn: 'All Rights Reserved',
    category: 'proprietary',
    officialUrl: null,
    summaryZh: '原作者保留该作品的全部著作权，仅允许玩家在本站免费下载自用；未经原作者明确书面许可，禁止二次分发、修改或商用。',
    summaryEn: 'The author retains all rights. Personal download is allowed, but redistribution, modification, or commercial use requires permission.',
    permissionsZh: ['仅供玩家个人下载并在本机游戏内体验'],
    permissionsEn: ['Personal download and local gameplay use only'],
    conditionsZh: ['任何转载、合集收录或二改均须事先取得原作者明确授权'],
    conditionsEn: ['Explicit permission required for redistribution or modification'],
    limitationsZh: ['禁止二次分发、拆包复刻与任何商业用途'],
    limitationsEn: ['No redistribution, derivatives, or commercial use'],
  },
  UNSPECIFIED: {
    id: 'UNSPECIFIED',
    displayName: '未写明许可证',
    fullNameZh: '作者未写明许可证',
    fullNameEn: 'No License Specified',
    category: 'proprietary',
    officialUrl: null,
    summaryZh: '作者没有写明许可，转载或修改前请先问作者。',
    summaryEn: 'The author has not specified a license. Please ask the author before redistributing or modifying this mod.',
    permissionsZh: ['可供玩家在站内下载自用'],
    permissionsEn: ['Personal download and local gameplay use'],
    conditionsZh: ['转载、整合收录或二次修改前，请先联系原作者确认授权'],
    conditionsEn: ['Contact the author before redistributing, bundling, or modifying'],
    limitationsZh: ['未标明许可并不等同于开源，切勿擅自商用或二次分发'],
    limitationsEn: ['Unspecified does not mean open-source; do not redistribute or commercialize without permission'],
  },
};

export function resolveLicenseInfo(rawLicense?: string | null): LicenseInfo {
  const raw = String(rawLicense || '').trim();
  if (!raw) return LICENSE_DB.UNSPECIFIED;

  // Compact uppercase token for tolerant matching (e.g. "cc by-nc", "CC BY-NC-SA 4.0", "cc-by-nc-sa")
  const norm = raw
    .toUpperCase()
    .replace(/[_/]+/g, ' ')
    .replace(/\s+/g, ' ')
    .trim();
  const compact = norm.replace(/[\s-]+/g, '');

  // Creative Commons family (all variants, with or without version number 3.0/4.0)
  if (compact.startsWith('CC0') || norm.includes('PUBLIC DOMAIN') || norm.includes('公共领域')) {
    return { ...LICENSE_DB['CC0-1.0'], displayName: raw };
  }
  if (compact.startsWith('CCBY')) {
    const hasNC = compact.includes('NC');
    const hasSA = compact.includes('SA');
    const hasND = compact.includes('ND');
    if (hasNC && hasSA) return { ...LICENSE_DB['CC-BY-NC-SA-4.0'], displayName: raw };
    if (hasNC && hasND) return { ...LICENSE_DB['CC-BY-NC-ND-4.0'], displayName: raw };
    if (hasNC) return { ...LICENSE_DB['CC-BY-NC-4.0'], displayName: raw };
    if (hasSA) return { ...LICENSE_DB['CC-BY-SA-4.0'], displayName: raw };
    if (hasND) return { ...LICENSE_DB['CC-BY-ND-4.0'], displayName: raw };
    return { ...LICENSE_DB['CC-BY-4.0'], displayName: raw };
  }

  // Open-source software licenses
  if (compact === 'MIT' || compact === 'MITLICENSE') return { ...LICENSE_DB.MIT, displayName: raw };
  if (compact.startsWith('APACHE')) return { ...LICENSE_DB['APACHE-2.0'], displayName: raw };
  if (compact.startsWith('LGPL')) return { ...LICENSE_DB['LGPL-3.0'], displayName: raw };
  if (compact.startsWith('GPLV2') || compact.startsWith('GPL2')) return { ...LICENSE_DB['GPL-2.0'], displayName: raw };
  if (compact.startsWith('GPL') || compact.startsWith('AGPL')) return { ...LICENSE_DB['GPL-3.0'], displayName: raw };
  if (compact.startsWith('MPL')) return { ...LICENSE_DB['MPL-2.0'], displayName: raw };
  if (compact.startsWith('BSD2')) return { ...LICENSE_DB['BSD-2-CLAUSE'], displayName: raw };
  if (compact.startsWith('BSD')) return { ...LICENSE_DB['BSD-3-CLAUSE'], displayName: raw };
  if (compact === 'ISC' || compact === 'ISCLICENSE') return { ...LICENSE_DB.ISC, displayName: raw };
  if (compact.includes('UNLICENSE')) return { ...LICENSE_DB.UNLICENSE, displayName: raw };

  // Community & proprietary Chinese/English labels
  if (norm.includes('非商') || norm.includes('NONCOMMERCIAL') || norm.includes('非盈利')) {
    return { ...LICENSE_DB.COMMUNITY_NC, displayName: raw };
  }
  if (norm.includes('社区') || norm.includes('二创') || norm.includes('免费分享')) {
    return { ...LICENSE_DB.COMMUNITY, displayName: raw };
  }
  if (compact === 'ARR' || norm.includes('ALL RIGHTS RESERVED') || norm.includes('保留所有权利')) {
    return { ...LICENSE_DB.ARR, displayName: raw };
  }

  // Fallback for any custom/author-defined license string (still opens cleanly in modal!)
  const spdxGuess = /^[A-Za-z0-9][A-Za-z0-9.-]{1,31}$/.test(raw)
    ? `https://spdx.org/licenses/${encodeURIComponent(raw)}.html`
    : null;

  return {
    id: 'CUSTOM',
    displayName: raw,
    fullNameZh: `自定义许可 / 授权声明：${raw}`,
    fullNameEn: `Custom License: ${raw}`,
    category: 'custom',
    officialUrl: spdxGuess,
    officialLabelZh: spdxGuess ? '在 SPDX 协议库检索此标识' : undefined,
    officialLabelEn: spdxGuess ? 'Look up identifier on SPDX' : undefined,
    summaryZh: `该模组采用作者自定义的授权声明「${raw}」。请结合模组详情页正文说明使用，如需二次分发或商用请提前联系原作者确认。`,
    summaryEn: `This project uses a custom license notice ("${raw}"). Please follow the author's instructions in the description and ask before redistributing.`,
    permissionsZh: ['允许按作者在模组详情页的说明下载与个人自用'],
    permissionsEn: ['Download and use as permitted in the mod description'],
    conditionsZh: ['保留原作者署名与出处信息', '二次修改或转载前请先联系原作者确认授权范围'],
    conditionsEn: ['Keep author credit', 'Contact the author before remixing or reposting'],
    limitationsZh: ['未经原作者许可禁止商业倒卖或违背详情页声明使用'],
    limitationsEn: ['No unauthorized commercial use'],
  };
}

/** Ensures user-entered external URLs always have a safe http(s) scheme so links never 404 as relative paths. */
export function normalizeSafeExternalUrl(raw?: string | null): string {
  const trimmed = String(raw || '').trim();
  if (!trimmed) return '';
  if (/^https?:\/\//i.test(trimmed)) return trimmed;
  if (/^(?:javascript|data|vbscript|file):/i.test(trimmed)) return '';
  if (/^[a-z0-9-]+(?:\.[a-z0-9-]+)+(?:\/.*)?$/i.test(trimmed)) {
    return `https://${trimmed}`;
  }
  return '';
}
