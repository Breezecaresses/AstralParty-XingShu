import assert from 'node:assert/strict';
import { accountKey, characterStaticEmoteAssets, defaultLibraryKey, gameCatalog, pickStaticEmoteAsset, plainGameText, isPreviewCharacter, libraryCharacterName, matchDetailRefreshComplete } from '../shared/gameLibrary.ts';
import { getCardMetadata } from '../shared/cardRegistry.ts';
import type { LibraryAccount, LibrarySession, MatchDetail } from '../shared/gameLibrary.ts';
import { assetUrl, installedArtworkUrl } from '../shared/runtime.ts';

const saved: MatchDetail = {requestId:'old',playerId:1,index:0,time:1,heroId:101,mapId:81003,status:'ready',error:'',participants:[],observedAt:'2026-10-24',statsSource:'replay_settlement',statsError:''};
assert.equal(matchDetailRefreshComplete(saved,'new'),false,'An older saved result must not end a refresh');
assert.equal(matchDetailRefreshComplete({...saved,requestId:'new',status:'loading'},'new'),false);
assert.equal(matchDetailRefreshComplete({...saved,requestId:'new'},'new'),true);
assert.equal(matchDetailRefreshComplete({...saved,requestId:'new',refreshError:'读取未完成'},'new'),true,'A failed refresh can preserve saved metrics');
assert.equal(matchDetailRefreshComplete({...saved,requestId:'new',status:'error'},'new'),true);
assert.equal(matchDetailRefreshComplete(null,'new'),false);

const spectator: LibraryAccount = {platform:'TAPTAP',role:'USER_SPECTATOR',observedAt:'2026-10-20',snapshot:{playerId:2,name:'观战',level:1,exp:0,heroes:[],skins:[],altArts:[],matches:null}};
const main: LibraryAccount = {...spectator,platform:'STEAM_CN',role:'MAIN',snapshot:{...spectator.snapshot,playerId:1}};
const liveMain: LibrarySession={connectionId:'c',platformId:'STEAM_CN',livePlayerId:3,boundRole:'MAIN',connectionState:'CONNECTED',runtimeVersion:'1'};
assert.equal(defaultLibraryKey([spectator],[],null),'');
assert.equal(defaultLibraryKey([spectator,main],[],null),accountKey(main));
assert.equal(defaultLibraryKey([spectator,main],[liveMain],null),'STEAM_CN:3');
assert.equal(defaultLibraryKey([spectator,main],[liveMain],accountKey(spectator)),accountKey(spectator));
assert.equal(defaultLibraryKey([main],[],'missing'),accountKey(main));
assert.equal(plainGameText('[color=#fff]攻击+1[/color]<b>效果</b>'),'攻击+1效果');
assert.equal(plainGameText('指定{range=3}格内，造成{value=5}点伤害'),'指定3格内，造成5点伤害');
assert.equal(gameCatalog.resourceVersion,'232');
assert.equal(gameCatalog.characters.length,38);
assert.deepEqual(gameCatalog.characters.filter(isPreviewCharacter).map(c=>c.id),[]);
assert.equal(gameCatalog.characters.filter(c=>!isPreviewCharacter(c)).length,38);
const latestCharacter=gameCatalog.characters.find(c=>c.id===130)!;
assert.equal(latestCharacter.name,'苍鲤');
assert.ok(gameCatalog.assets[latestCharacter.image]);
assert.ok(latestCharacter.skills.every(s=>s.name&&s.description));
const char307=gameCatalog.characters.find(c=>c.id===307)!;
const char308=gameCatalog.characters.find(c=>c.id===308)!;
assert.equal(libraryCharacterName(char307),'二阶堂希罗');
assert.equal(libraryCharacterName(char308),'樱羽艾玛');
assert.ok(gameCatalog.assets[char307.image]);
assert.ok(gameCatalog.assets[char308.image]);
assert.deepEqual([char307.hp,char307.attack,char307.defense],[7,1,0]);
assert.deepEqual([char308.hp,char308.attack,char308.defense],[9,1,1]);
assert.deepEqual(char307.skills.map(s=>s.id),[30701,30711,30712]);
assert.deepEqual(char307.pveSkills.map(s=>s.id),[30702,30713,30714,30715]);
assert.deepEqual(char308.skills.map(s=>s.id),[30801,30811]);
assert.deepEqual(char308.pveSkills.map(s=>s.id),[30802,30812,30813]);
assert.ok(char307.skills.concat(char307.pveSkills,char308.skills,char308.pveSkills).every(s=>s.name&&s.description),'Released 232 heroes 307/308 must include official skill text');
assert.ok(gameCatalog.characters.find(c=>c.id===128)?.skins.some(s=>s.id===100128004 && s.name==='天意骑士-玲玲'));
assert.ok(gameCatalog.characters.find(c=>c.id===125)?.skins.some(s=>s.id===100125004 && s.name==='极地之巅-摩西'));
assert.ok(gameCatalog.characters.find(c=>c.id===129)?.skins.some(s=>s.id===100129003 && s.name==='冬日远行-赛克斯'));
assert.equal(new Set(gameCatalog.characters.map(c=>c.id)).size,gameCatalog.characters.length);
assert.equal(gameCatalog.cards.length,79);
assert.equal(gameCatalog.cards.find(c=>c.id===10014)?.name,'闪避反击');
assert.equal(gameCatalog.cards.find(c=>c.id===21030)?.name,'开花仙人球');
assert.equal(gameCatalog.cards.find(c=>c.id===21031)?.name,'电流蒲公英');
assert.equal(gameCatalog.cards.find(c=>c.id===21032)?.name,'鼓舞');
assert.equal(gameCatalog.cards.find(c=>c.id===21033)?.name,'甜甜圈');
assert.equal(gameCatalog.cards.find(c=>c.id===21034)?.name,'突击挑战');
assert.equal(gameCatalog.mutators.length,40);
assert.ok(gameCatalog.maps.some(m=>m.id===82016 && m.name==='异变图书馆'));
assert.ok(gameCatalog.maps.some(m=>m.id===82017 && m.name==='森秋幻境'));
for(const card of gameCatalog.cards){
  assert.ok(card.name && card.description,`Card ${card.id}: official text missing`);
  assert.ok(gameCatalog.assets[card.image],`Card ${card.id}: image missing`);
}
for(const art of gameCatalog.altArts){
  assert.ok(gameCatalog.cards.some(c=>c.id===art.cardId));
  assert.ok(gameCatalog.assets[art.image]);
}
assert.equal(gameCatalog.favorLevels.length,7);
for(const character of gameCatalog.characters){
  const staticEmotes=characterStaticEmoteAssets(character.id);
  const picked=pickStaticEmoteAsset(character.id,`unit:${character.id}`);
  if(isPreviewCharacter(character)){
    assert.deepEqual(staticEmotes,[],`Preview character ${character.id} must have no static emotes`);
    assert.equal(picked,'',`Preview character ${character.id} picked emote must remain empty`);
  }else{
    assert.ok(staticEmotes.length>0,`Released character ${character.id} should have static emotes`);
    assert.ok(staticEmotes.every(asset=>Boolean(gameCatalog.assets[asset])),`All static emotes for ${character.id} must exist in assets`);
    assert.ok(staticEmotes.includes(picked),`Picked avatar for ${character.id} must be a static emote`);
    const animatedSet=new Set((character.emotes||[]).filter(e=>e.animated).map(e=>e.image));
    assert.ok(!animatedSet.has(picked),`Picked avatar for ${character.id} must not be animated`);
  }
}
assert.equal(installedArtworkUrl('UT_HandCard_10001'), '');
assert.equal(assetUrl('/catalog/UT_HandCard_10001.webp'), '/catalog/UT_HandCard_10001.webp');
assert.equal(assetUrl('/catalog/video/VHandCard_13020002.mp4'), '/catalog/video/VHandCard_13020002.mp4');
assert.equal(assetUrl('/catalog/spine/SpineHandCard_13020001/skeleton.skel'), '/catalog/spine/SpineHandCard_13020001/skeleton.skel');
assert.equal(gameCatalog.altArts.find(a => a.id === 13020002)?.spine, 'SpineHandCard_13020002');
assert.equal(getCardMetadata(10014).name, '闪避反击');
assert.equal(getCardMetadata(21032).name, '鼓舞');
assert.equal(getCardMetadata(21033).name, '甜甜圈');
assert.equal(getCardMetadata(21034).name, '突击挑战');
console.log('Game library: account isolation, unknown state, real catalog effects and images passed.');
