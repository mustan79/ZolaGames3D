import fs from 'node:fs';
import crypto from 'node:crypto';
export const tracks = JSON.parse(fs.readFileSync(new URL('./tracks.json', import.meta.url)));
const questions = JSON.parse(fs.readFileSync(new URL('./questions.json', import.meta.url)));
export const TILE = 8;
export const VOICE_DISTANCE = 14;
export const normalize = s => String(s).toLocaleLowerCase('tr-TR').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/ı/g, 'i').replace(/[^a-z0-9]/g, '');
export function player(id, name, grade = 4) {
  return { id, name: String(name || 'Gezgin').slice(0, 24), grade: Math.max(1, Math.min(8, Number(grade) || 4)), track: 'Ana Parkur', distance: 0, score: 0, stars: 0, eggs: 5, inventory: [], selected: 0, visited: {}, highest: {}, bonus: [], input: {forward: 0, run: false}, stamina: 100, paused: false, pending: null, waitUntil: 0, returnTo: null, yaw: 0, pitch: 0, mic: false, message: 'Yolculuğa hoş geldin. W ile ilerle, fareyle çevrene bak.', messageSeq: 1 };
}
export function makeRoom(id, host) {
  return {id, host: host.id, players: {[host.id]:host}, requests: {}, started: false, ended: false, winner: null, items: makeItems(), created: Date.now()};
}
function makeItems() {
  const kinds = ['dal', 'kağıt', 'kutu', 'şişe', 'meyve'];
  return Object.fromEntries(Object.entries(tracks).map(([name, t]) => [name, Array.from({length: Math.floor((t.size - 2) / 2)}, (_, i) => ({id: `${name}:${i}`, kind: kinds[i % kinds.length], distance: (i * 2 + 1) * TILE + 3, owner: null}))]));
}
export function say(p, text) { p.message = text; p.messageSeq++; }
export function near(a,b) { return a.track === b.track && Math.abs(a.distance-b.distance) <= VOICE_DISTANCE; }
export function publicPlayer(p) {
  const {visited, highest, input, returnTo, ...visible} = p;
  if (visible.pending) { const {answer, ...safe} = visible.pending; visible.pending = safe; }
  visible.square = Math.min(tracks[p.track].size, 1 + Math.floor(p.distance / TILE));
  visible.backLimit = Math.max(0, (p.highest[p.track] || 0) - TILE * 2);
  visible.totalProgress = Object.values(p.highest).reduce((sum,d)=>sum+d,0);
  return visible;
}
export function snapshot(room) {
  return {type: 'state', id:room.id, host:room.host, started:room.started, ended:room.ended, winner:room.winner, players:Object.values(room.players).map(publicPlayer), requests:Object.values(room.requests).map(p=>({id:p.id,name:p.name})), items:room.items, time:Date.now()};
}
function addPoints(p, n) {
  p.score += n;
  while(p.score>=5){p.score-=5;p.stars++;}
}
function question(p, category, now) {
  const aliases = {'doğa bilgisi':'Fen','hayvanlar bilgisi':'Fen','matematik':'Matematik'};
  const bank = questions[aliases[category.toLocaleLowerCase('tr-TR')] || category] || questions.Genel;
  const candidates = bank.filter(q=>q[0]<=p.grade && q[1]>=p.grade);
  const q = (candidates.length?candidates:bank)[crypto.randomInt((candidates.length?candidates:bank).length)];
  p.pending = {type:'question', category, prompt:q[2], answer:q[3], expires:now+30000};
}
function switchTrack(p, target) {
  if (target === 'Ana Parkur') {
    p.track = target;
    p.distance = (p.returnTo || 2) * TILE;
    p.returnTo = null;
    addPoints(p,5); p.stars++;
    say(p,'Yan parkur tamamlandı! +5 puan, +1 yıldız. Ana yola döndün.');
  } else {
    if (p.track === 'Ana Parkur') p.returnTo = 1+Math.floor(p.distance/TILE);
    p.track = target; p.distance = 0; p.highest[target] = 0;
    say(p,`${target} üzerindesin. Yakınındaki arkadaşlarınla konuşabilirsin.`);
  }
  p.input.forward=0;
}
function squareEvent(room,p,square,now) {
  const key = `${p.track}:${square}`;
  if (p.visited[key]) return;
  p.visited[key] = true;
  const event = tracks[p.track].squares[square];
  if (!event) return;
  say(p,event.desc);
  const [kind,...args] = event.action;
  if (kind==='redirect') {
    switchTrack(p,args[0]);
    if(args[0]==='Ana Parkur')squareEvent(room,p,1+Math.floor(p.distance/TILE),now);
  }
  else if(kind==='card') p.pending={type:'card', categories:args[0] || ['Temel Bilgiler','Doğa Bilgisi','Köy Bilgisi','Hayvanlar Bilgisi'], expires:now+20000};
  else if(kind==='challenge') question(p,args[1] || 'Genel',now);
  else if(kind==='kapisma') p.pending={type:'combat', enemy:args[0], hits:0, expires:now+30000, nextThrow:0};
  else if(kind==='wait') p.waitUntil=now+5000;
  else if(kind==='score') addPoints(p,args[0]);
  else if(kind==='treasure') {p.stars++;say(p,'Hazineyi buldun! +1 yıldız.');}
  else if(kind==='move') {
    const next = Math.max(0, Math.min((tracks[p.track].size-1)*TILE,p.distance+args[0]*TILE));
    p.distance=next;
    // A shortcut can land directly on another event or the finish.
    if(args[0]>0) squareEvent(room,p,1+Math.floor(next/TILE),now);
  }
  else if(kind==='finish') {room.ended=true;room.winner=p.id;say(p,'Tebrikler! Yolculuğu tamamladın.');}
}
export function tick(room,dt,now=Date.now()) {
  if(!room.started || room.ended) return;
  for(const p of Object.values(room.players)) {
    if(p.paused){if(p.pending)p.pending.expires+=dt*1000;if(p.waitUntil>now)p.waitUntil+=dt*1000;p.input.forward=0;continue;}
    if(p.pending && now>p.pending.expires) {p.pending=null;p.waitUntil=now+5000;say(p,'Süre doldu. 5 saniye dinlen, sonra devam et.');}
    if(p.pending || p.waitUntil>now) {p.input.forward=0;continue;}
    const run=p.input.run && p.stamina>0 && p.input.forward>0;
    p.stamina=Math.max(0,Math.min(100,p.stamina+(run?-22:15)*dt));
    const speed=run?5.8:3.0;
    const prev=p.distance, oldTrack=p.track;
    const limit=Math.max(0,(p.highest[p.track]||0)-TILE*2);
    p.distance=Math.max(limit,Math.min((tracks[p.track].size-1)*TILE,prev+p.input.forward*speed*dt));
    if(p.distance>prev) {
      for(let s=2+Math.floor(prev/TILE);s<=1+Math.floor(p.distance/TILE);s++) {
        squareEvent(room,p,s,now);
        if(p.track!==oldTrack || p.pending || p.waitUntil>now || room.ended) break;
      }
    }
    p.highest[p.track]=Math.max(p.highest[p.track]||0,p.distance);
    if(p.distance===limit && p.input.forward<0 && p.message!=='Geri dönüş sınırı: en fazla iki kare.') say(p,'Geri dönüş sınırı: en fazla iki kare.');
  }
}
export function action(room,p,data,now=Date.now()) {
  if(data.type==='input') {
    p.input={forward: data.forward===1?1:data.forward===-1?-1:0,run:data.run===true};
    p.yaw=Number.isFinite(data.yaw)?Math.max(-100,Math.min(100,data.yaw)):0;
    p.pitch=Number.isFinite(data.pitch)?Math.max(-1.3,Math.min(1.3,data.pitch)):0;
    return;
  }
  if(data.type==='pause') {p.paused=data.value===true;p.input.forward=0;return;}
  if(data.type==='mic') {p.mic=data.value===true;return;}
  if(!room.started || room.ended || p.paused) return;
  if(p.pending && now>p.pending.expires) {p.pending=null;p.waitUntil=now+5000;return;}
  if(data.type==='card' && p.pending?.type==='card' && p.pending.categories.includes(data.category)) {question(p,data.category,now);return;}
  if(data.type==='answer' && p.pending?.type==='question') {
    const correct=normalize(data.answer)===normalize(p.pending.answer);
    say(p,correct?'Doğru cevap! +5 puan.':`Yanlış cevap. Doğrusu: ${p.pending.answer}. 5 saniye bekle.`);
    if(correct) addPoints(p,5);else p.waitUntil=now+5000;
    p.pending=null;return;
  }
  if(data.type==='wise' && p.pending?.type==='combat') {
    if(p.stars>0)p.stars--;else if(p.score>=50)p.score-=50;else {say(p,'Bilge Adam için 1 yıldız veya 50 puan gerekiyor.');return;}
    p.pending=null;addPoints(p,5);say(p,'Bilge Adam engeli aştı. +5 puan.');return;
  }
  if(data.type==='throw' && p.pending?.type==='combat') {
    if(p.eggs<=0 || now<p.pending.nextThrow)return;
    p.eggs--;p.pending.nextThrow=now+700;
    // Skill timing replaces the old dice roll: center of the moving target.
    const phase=((now % 1600)/1600);
    const hasBranch=p.inventory.some(i=>i.kind==='dal');
    if(Math.abs(phase-0.5)<(hasBranch?0.3:0.23))p.pending.hits++;
    say(p,`İsabet: ${p.pending.hits}/3 · Kalan yumurta: ${p.eggs}`);
    if(p.pending.hits>=3){p.pending=null;addPoints(p,5);say(p,'Engeli aştın! +5 puan.');}
    else if(p.eggs===0){p.pending=null;p.waitUntil=now+5000;say(p,'Yumurtalar bitti. 5 saniye sonra devam edebilirsin.');}
    return;
  }
  if(data.type==='retreat' && p.pending?.type==='combat') {p.pending=null;p.waitUntil=now+5000;say(p,'Geri çekildin. 5 saniye dinlen.');return;}
  if(p.pending || p.waitUntil>now)return;
  if(data.type==='bonus') {
    if(p.bonus.includes(p.track)){say(p,'Bu parkurdaki bonusunu kullandın.');return;}
    p.bonus.push(p.track);addPoints(p,3);say(p,'Parkur bonusu! +3 puan.');return;
  }
  if(data.type==='select') {p.selected=Math.max(0,Math.min(p.inventory.length-1,Number(data.index)||0));return;}
  if(data.type==='take') {
    if(p.inventory.length>=5){say(p,'Çantan dolu. Q ile bir eşya bırak.');return;}
    const item=room.items[p.track].filter(i=>!i.owner && Math.abs(i.distance-p.distance)<3.2).sort((a,b)=>Math.abs(a.distance-p.distance)-Math.abs(b.distance-p.distance))[0];
    if(!item){say(p,'Yakınında alınabilecek eşya yok.');return;}
    item.owner=p.id;p.inventory.push({id:item.id,kind:item.kind});say(p,`${item.kind} çantana eklendi. F ile kullanabilirsin.`);return;
  }
  if(data.type==='drop' || data.type==='use') {
    const item=p.inventory[p.selected];if(!item)return;
    if(data.type==='drop') {
      const original=Object.values(room.items).flat().find(i=>i.id===item.id);
      if(original){ for(const list of Object.values(room.items)){const idx=list.indexOf(original);if(idx!==-1)list.splice(idx,1);} original.owner=null;original.distance=p.distance;room.items[p.track].push(original); }
      say(p,`${item.kind} yola bırakıldı.`);
    } else {
      if(item.kind==='dal'){say(p,'Dal çantandayken kapışmada isabet alanını genişletir.');return;}
      if(item.kind==='meyve'){p.stamina=100;addPoints(p,3);say(p,'Meyve enerjini yeniledi! +3 puan.');}
      if(item.kind==='kağıt') {question(p,'Genel',now);say(p,'Kağıtta bir bilmece var.');}
      if(item.kind==='kutu') {p.stars++;say(p,'Kutudan bir yıldız çıktı!');}
      if(item.kind==='şişe') {if(p.track==='Ana Parkur'){switchTrack(p,'Orman Yolu');say(p,'Şişedeki harita seni Orman Yoluna götürdü.');}else{addPoints(p,3);say(p,'Şişeyi geri dönüşüme ayırdın. +3 puan.');}}
    }
    p.inventory.splice(p.selected,1);p.selected=Math.max(0,Math.min(p.selected,p.inventory.length-1));
  }
}
