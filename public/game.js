import {showGuide,closeGuide} from './howto.js';
import {World,pathPoint,TILE} from './world.js';
import {Voice} from './voice.js';
import {Soundscape} from './audio.js';
const $=id=>document.getElementById(id),show=(id,value=true)=>$(id).classList.toggle('hidden',!value);
const icons={dal:'⸙','kağıt':'▤',kutu:'▣','şişe':'♧',meyve:'●'};
const region={'Ana Parkur':'ÇAYIRLAR ARASINDA','Dağ Yolu':'BULUTLARA DOĞRU','Tarla Yolu':'ALTIN BAŞAKLAR','Orman Yolu':'YEŞİLİN İÇİNDE','Köy Yolu':'EVLERİN ARASINDA'};
let socket,id,state,self,world,tracks,sound,storyPlaying=false,viewDistance=0,yaw=0,pitch=0,paused=false,eventKey='',lastMessage=0,lastTrack='',lastFrame=performance.now(),lastStateTime=performance.now(),lastInput=0,keys=new Set(),sensitivity=1,narration=true,audioVolume=.65,waiting=false,lastNearby=null,lastSquare=0,lastDirection='',lastDirectionTime=0;
let settings={};try{settings=JSON.parse(localStorage.getItem('journey3d-settings')||'{}');$('name').value=localStorage.getItem('journey3d-name')||'Gezgin';}catch{}
sensitivity=settings.sensitivity||1;audioVolume=settings.volume??.65;narration=settings.audioVersion===2?(settings.narration??true):true;
$('sensitivity').value=sensitivity;$('volume').value=audioVolume;$('narration').checked=narration;$('quality').value=settings.quality||'high';
function saveSettings(){try{localStorage.setItem('journey3d-settings',JSON.stringify({audioVersion:2,sensitivity,volume:audioVolume,narration,musicVolume:Number($('musicVolume').value),narrationVolume:Number($('narrationVolume').value),quality:$('quality').value}));}catch{}}
function send(data){if(socket?.readyState===WebSocket.OPEN)socket.send(JSON.stringify(data));}
function toast(text){$('toast').textContent=text;show('toast');clearTimeout(toast.timer);toast.timer=setTimeout(()=>show('toast',false),6500);}
function speak(text,force=false){sound?.say(text,{force,interrupt:force});}
const voice=new Voice(send,text=>$('micStatus').textContent=text);
function initAudio(){try{sound?.unlock();}catch{}}
function tone(freq,duration,vol=.03,type='sine',end=freq){sound?.tone(freq,duration,vol,0,end,type);}
function connect(){
  socket=new WebSocket(`${location.protocol==='https:'?'wss':'ws'}://${location.host}`);
  socket.onopen=()=>{$('connection').textContent='● Sunucu hazır · yolculuğa başlayabilirsin';$('create').disabled=false;$('join').disabled=false;};
  socket.onmessage=async e=>{
    const data=JSON.parse(e.data);
    if(data.type==='hello')id=data.id;
    if(data.type==='error')toast(data.message);
    if(data.type==='joined'){waiting=false;show('welcome',false);show('waiting',false);show('lobby');}
    if(data.type==='waiting'){waiting=true;show('welcome',false);show('waiting');}
    if(data.type==='rejected'||data.type==='left'){resetUI();if(data.message)toast(data.message);}
    if(data.type==='signal')await voice.signal(data.from,data.payload);
    if(data.type==='state')applyState(data);
  };
  socket.onclose=()=>{voice.disable();keys.clear();resetUI();$('connection').textContent='Bağlantı koptu. Yeniden bağlanılıyor…';$('create').disabled=true;$('join').disabled=true;setTimeout(connect,2000);};
  socket.onerror=()=>toast('Sunucu bağlantısı kurulamadı. Başlatma penceresini kontrol et.');
}
function resetUI(){closeGuide();state=null;self=null;waiting=false;paused=false;keys.clear();document.exitPointerLock?.();voice.disable();sound?.stop();lastNearby=null;lastSquare=0;for(const x of ['lobby','waiting','hud','event','pause','finish','story'])show(x,false);show('welcome');if(world&&world.track!=='Ana Parkur')world.build('Ana Parkur');viewDistance=0;yaw=-.17;pitch=-.04;eventKey='';lastMessage=0;lastTrack='';}
function textElement(tag,text,className){const el=document.createElement(tag);el.textContent=text;if(className)el.className=className;return el;}
function makeButton(text,handler,className='secondary'){const b=textElement('button',text,className);b.onclick=handler;return b;}
function applyState(data){
  lastStateTime=performance.now();
  const wasStarted=state?.started;
  state=data;self=data.players.find(p=>p.id===id);if(!self)return;
  if(!data.started){
    if(wasStarted){sound?.stop();voice.disable();lastTrack='';lastSquare=0;lastMessage=0;inventoryKey='';selectionKey='';eventKey='';paused=false;nearFriends.clear();}
    show('lobby');show('welcome',false);show('finish',false);show('hud',false);show('pause',false);
    $('roomCode').textContent=data.id;$('members').replaceChildren(...data.players.map(p=>{const div=textElement('div',p.name,'member');div.append(textElement('span',p.id===data.host?'Kurucu':'Yolcu'));return div;}));
    $('requests').replaceChildren();
    if(data.host===id)for(const r of data.requests){const d=textElement('div',`${r.name} katılmak istiyor`,'request');const actions=document.createElement('div');actions.append(makeButton('✓',()=>send({type:'approve',id:r.id,accept:true}),''),makeButton('×',()=>send({type:'approve',id:r.id,accept:false}),''));d.append(actions);$('requests').append(d);}
    show('start',data.host===id);$('lobbyHint').textContent=data.host===id?'Tek başına başlayabilir veya arkadaşlarını bekleyebilirsin.':'Oda kurucusu yolculuğu başlattığında oyuna gireceksin.';return;
  }
  const first=$('hud').classList.contains('hidden')&&!data.ended;
  show('lobby',false);show('welcome',false);show('hud');
  if(lastTrack!==self.track){world.build(self.track);viewDistance=self.distance;yaw=0;pitch=0;lastTrack=self.track;lastNearby=null;lastSquare=0;keys.clear();sound?.enter(self.track);tone(550,.3,.1);}
  if(Math.abs(viewDistance-self.distance)>3)viewDistance=self.distance;
  world.sync(data,self);
  $('track').textContent=self.track;$('biome').textContent=region[self.track];$('square').textContent=`${String(self.square).padStart(2,'0')} / ${tracks[self.track].size}`;$('distance').textContent=`${Math.floor(self.distance)} m`;
  $('progress').style.width=`${100*self.distance/((tracks[self.track].size-1)*TILE)}%`;$('stars').textContent=self.stars;$('score').textContent=self.score;$('energy').style.width=self.stamina+'%';$('energyLabel').textContent=Math.round(self.stamina)+'%';
  if(lastMessage!==self.messageSeq){lastMessage=self.messageSeq;$('message').textContent=self.message;if(!storyPlaying)speak(self.message);if(self.message.includes('+'))tone(750,.2,.06);}
  if(self.waitUntil>data.time)$('message').textContent=`${self.message} · ${Math.ceil((self.waitUntil-data.time)/1000)} sn`;
  updateInventory();updateCompanions();drawMap();renderEvent();
  if(data.ended){
    voice.disable();keys.clear();show('event',false);show('pause',false);show('finish');document.exitPointerLock?.();if(!sound.finished){sound.finished=true;sound.clip('finish',{force:true,interrupt:true});}
    const winner=data.players.find(p=>p.id===data.winner);$('winner').textContent=`${winner?.name||'Bir yolcu'} bitişe ulaştı! İlk bitiren oyunu sonlandırdı.`;
    const rank=[...data.players].sort((a,b)=>b.score-a.score||b.stars-a.stars||b.totalProgress-a.totalProgress);
    $('ranking').replaceChildren(...rank.map((p,i)=>{const d=textElement('div',`${i+1}. ${p.name}`,'rank');d.append(textElement('span',`${p.score} puan · ${p.stars} ✦`));return d;}));show('restart',data.host===id);return;
  }
  voice.reconcile(data.players,self);
  if(first){initAudio();voice.enable();capture();}
  const nearest=(data.items[self.track]||[]).find(i=>!i.owner&&Math.abs(i.distance-self.distance)<3.2);
  if(nearest&&nearest.id!==lastNearby&&!self.pending&&!paused&&!storyPlaying){lastNearby=nearest.id;sound?.clip('take-'+nearest.kind);sound?.tone(680,.12,.12,.35);}
  if(!nearest)lastNearby=null;
  if(lastSquare!==self.square){lastSquare=self.square;if(!storyPlaying&&!self.pending)sound?.say(`${self.track}, ${self.square}. kare.`,{path:sound.manifest.clips['square-'+self.square]?`/audio/clip-square-${self.square}.mp3`:null});}
  show('interact',!!nearest&&!self.pending&&!paused);if(nearest)$('interact').querySelector('span').textContent=`${nearest.kind} al`;
  show('capture',!document.pointerLockElement&&!paused&&!self.pending&&!data.ended);
}
let inventoryKey='',selectionKey='',nearFriends=new Set(),timerSpoken='';
function updateInventory(){
  const key=JSON.stringify([self.inventory,self.selected]);if(key===inventoryKey)return;inventoryKey=key;
  const selected=self.inventory[self.selected]?.kind||'empty',selection=`${self.selected}:${selected}`;if(selection!==selectionKey){selectionKey=selection;if(!storyPlaying)sound?.clip('selected-'+selected);}
  $('slots').replaceChildren(...Array.from({length:5},(_,i)=>{const item=self.inventory[i],b=document.createElement('button');b.className='slot'+(i===self.selected?' active':'');b.title=item?`${item.kind} · F ile kullan`:'Boş yuva';b.setAttribute('aria-label',`${i+1}: ${item?.kind||'boş'}`);b.append(textElement('small',String(i+1)),textElement('span',item?icons[item.kind]:'·'),document.createTextNode(item?.kind||''));b.onclick=()=>send({type:'select',index:i});return b;}));
}
function updateCompanions(){
  const current=new Set(state.players.filter(p=>p.id!==id&&self.track===p.track&&Math.abs(p.distance-self.distance)<=14).map(p=>p.id));if(!storyPlaying){if([...current].some(x=>!nearFriends.has(x)))sound?.clip('friend-near');if([...nearFriends].some(x=>!current.has(x)))sound?.clip('friend-far');}nearFriends=current;
  const rows=state.players.filter(p=>p.id!==id).map(p=>{const isNear=self.track===p.track&&Math.abs(p.distance-self.distance)<=14;const row=textElement('div',p.name,'companion'+(isNear?' near':''));row.append(textElement('span',isNear?(p.mic?'◉ Yakında':'Yakında'):p.track===self.track?`${Math.round(Math.abs(p.distance-self.distance))} m`:'Başka yol'));return row;});
  $('companions').replaceChildren(textElement('div','YOL ARKADAŞLARI','eyebrow'),...rows);if(!rows.length)$('companions').append(textElement('div','Şimdilik tek başınasın.','companion'));
}
function drawMap(){
  const c=$('minimap'),ctx=c.getContext('2d'),size=tracks[self.track].size,length=(size-1)*TILE;
  ctx.clearRect(0,0,c.width,c.height);ctx.fillStyle='#d8d8b8';ctx.font='9px Segoe UI';ctx.fillText('YOLUN İZİ',16,20);
  const point=d=>{const p=pathPoint(self.track,d);return{x:110+p.x*3.4,y:147-d/length*112};};
  ctx.beginPath();for(let d=0;d<=length;d++){const p=point(d);if(!d)ctx.moveTo(p.x,p.y);else ctx.lineTo(p.x,p.y);}ctx.strokeStyle='#d9c193';ctx.lineWidth=3;ctx.stroke();
  for(const [sq,e]of Object.entries(tracks[self.track].squares)){const p=point((Number(sq)-1)*TILE);ctx.fillStyle=e.action[0]==='redirect'?'#e6b16c':'#96b397';ctx.beginPath();ctx.arc(p.x,p.y,3,0,Math.PI*2);ctx.fill();}
  for(const other of state.players.filter(p=>p.track===self.track)){const p=point(other.distance);ctx.fillStyle=other.id===id?'#fff0be':'#9acbd0';ctx.beginPath();ctx.arc(p.x+(other.id===id?0:5),p.y,4,0,Math.PI*2);ctx.fill();}
  ctx.fillStyle='#abbda3';ctx.fillText('Başlangıç',15,148);ctx.fillText(self.track==='Ana Parkur'?'Bitiş':'Dönüş',15,38);
}
function renderEvent(){
  const pending=self.pending;
  if(!pending){if(eventKey){eventKey='';show('event',false);keys.clear();}return;}
  const key=pending.type+':'+(pending.prompt||pending.enemy||pending.categories.join(','));
  $('timer').textContent=`${Math.max(0,Math.ceil((pending.expires-state.time)/1000))} saniye kaldı`;
  const remain=Math.ceil((pending.expires-state.time)/1000),timerKey=key+':'+pending.expires+':'+remain;if((remain===10||remain===5)&&timerSpoken!==timerKey&&!paused){timerSpoken=timerKey;sound?.clip('timer-'+remain);}
  if(key===eventKey){if(pending.type==='combat')$('combatStats').textContent=`${pending.hits}/3 isabet · ${self.eggs} yumurta` ;return;}
  eventKey=key;keys.clear();send({type:'input',forward:0});document.exitPointerLock?.();show('event');$('eventBody').replaceChildren();
  if(pending.type==='card'){
    sound?.clip('card');
    $('eventCategory').textContent='YOLDA BİR KART';$('eventTitle').textContent='Hangi hikâyeyi seçersin?';
    for(const category of pending.categories)$('eventBody').append(makeButton(category+' ↗',()=>send({type:'card',category}),'card-choice'));
  }
  if(pending.type==='question'){
    sound?.say(pending.prompt+' Cevabını yaz ve Enter tuşuna bas.',{path:sound.manifest.questionAudio[pending.prompt]});
    $('eventCategory').textContent=pending.category.toLocaleUpperCase('tr-TR');$('eventTitle').textContent=pending.prompt;
    const form=document.createElement('form'),input=document.createElement('input');input.id='answer';input.placeholder='Cevabını yaz…';input.maxLength=200;input.autocomplete='off';input.setAttribute('aria-label','Sorunun cevabı');const button=makeButton('Cevabı gönder ↗',()=>{},'primary');button.type='submit';form.append(input,button);form.onsubmit=e=>{e.preventDefault();send({type:'answer',answer:input.value});};$('eventBody').append(form);setTimeout(()=>input.focus(),50);
  }
  if(pending.type==='combat'){
    sound?.clip('combat');
    $('eventCategory').textContent='YOLDA BİR ENGEL';$('eventTitle').textContent={ayi:'Ayı patikada!',kopek:'Köpek yolu tutuyor!',dag_canavari:'Dağ canavarı karşında!'}[pending.enemy];
    $('eventBody').append(textElement('p','İşaret yeşil alandayken yumurta at. Üç isabetle yolu aç. Çantandaki dal hedef alanını genişletir.'));
    const stats=textElement('p',`${pending.hits}/3 isabet · ${self.eggs} yumurta`);stats.id='combatStats';$('eventBody').append(stats);
    const meter=document.createElement('div');meter.className='combat-meter';const target=textElement('i','', 'target');if(self.inventory.some(i=>i.kind==='dal')){target.style.left='20%';target.style.width='60%';}const needle=textElement('i','','needle');needle.id='needle';meter.append(target,needle);$('eventBody').append(meter,makeButton('Yumurta at · Boşluk',()=>send({type:'throw'}),'primary'),makeButton('Bilge Adam · 1 yıldız / 50 puan',()=>send({type:'wise'})),makeButton('Geri çekil · 5 sn bekle',()=>send({type:'retreat'})));
  }
  $('eventBody').querySelector('button')?.focus();
}
function capture(){if(!state?.started||state.ended||paused||self?.pending)return;initAudio();try{const result=$('scene').requestPointerLock();result?.catch(()=>{});}catch{}}
function pause(value){if(!state?.started||state.ended)return;paused=value;sound?.setPaused(value);keys.clear();send({type:'input',forward:0});send({type:'pause',value:value||storyPlaying});show('pause',value);sound?.clip(value?'pause':'resume');if(value){document.exitPointerLock?.();show('event',false);$('resume').focus();}else{if(self?.pending){eventKey='';renderEvent();}else capture();}}
document.addEventListener('pointerlockchange',()=>{if(!document.pointerLockElement&&state?.started&&!state.ended&&!self?.pending&&!paused)pause(true);});
document.addEventListener('visibilitychange',()=>{if(document.hidden&&state?.started&&!state.ended)pause(true);});
document.addEventListener('mousemove',e=>{if(document.pointerLockElement&&!paused&&!self?.pending){yaw-=e.movementX*.002*sensitivity;pitch=Math.max(-1.2,Math.min(1.2,pitch-e.movementY*.002*sensitivity));}});
document.addEventListener('keydown',e=>{
  if($('howto-dialog').open)return;
  if(e.code==='KeyT'&&storyPlaying&&!e.repeat){e.preventDefault();sound.skip();return;}
  if(e.code==='F1'&&state?.started){e.preventDefault();if(!e.repeat)sound.clip('tutorial',{force:true,interrupt:true});return;}
  if(e.code==='F2'&&self){e.preventDefault();if(!e.repeat){if(self.pending?.type==='question')sound.say(self.pending.prompt+' Cevabını yaz ve Enter tuşuna bas.',{path:sound.manifest.questionAudio[self.pending.prompt],force:true,interrupt:true});else sound.status(self);}return;}
  if(e.code==='Escape'&&state?.started&&!state.ended){if(!e.repeat)pause(!paused);return;}
  if(['INPUT','SELECT','TEXTAREA'].includes(document.activeElement?.tagName))return;
  if(!state?.started||state.ended)return;
  if(['KeyW','KeyS','ArrowUp','ArrowDown','ArrowLeft','ArrowRight','Space'].includes(e.code))e.preventDefault();
  if(e.code==='Escape'||e.code==='KeyP'){if(!e.repeat)pause(!paused);return;}
  if(e.code==='KeyM'&&!e.repeat){voice.ready?voice.disable():voice.enable();return;}
  if(e.code==='KeyH'&&!e.repeat){sound.status(self);return;}
  if(e.code==='KeyJ'&&!e.repeat){sound.environment();return;}
  if(e.code==='KeyR'&&!e.repeat){sound.story();return;}
  if(paused)return;
  if(self.pending){if(self.pending.type==='combat'&&!e.repeat){if(e.code==='Space')send({type:'throw'});if(e.code==='KeyI')send({type:'wise'});if(e.code==='KeyG')send({type:'retreat'});}return;}
  keys.add(e.code);if(e.repeat)return;
  const actions={KeyE:'take',KeyQ:'drop',KeyF:'use',KeyB:'bonus'};if(actions[e.code])send({type:actions[e.code]});
  if(/^Digit[1-5]$/.test(e.code))send({type:'select',index:Number(e.code.at(-1))-1});
  if(e.code==='KeyC'){yaw=0;pitch=0;}
});
document.addEventListener('keyup',e=>keys.delete(e.code));window.addEventListener('blur',()=>keys.clear());
$('create').onclick=()=>{if(!$('name').value.trim()){toast('Yolcu adını yaz.');$('name').focus();return;}const request={type:'create',name:$('name').value,grade:$('grade').value};showGuide(()=>{initAudio();try{localStorage.setItem('journey3d-name',request.name);}catch{}send(request);});};
$('join').onclick=()=>{if(!$('code').value.trim()){toast('Arkadaşının oda kodunu yaz.');$('code').focus();return;}const request={type:'join',name:$('name').value,grade:$('grade').value,code:$('code').value};showGuide(()=>send(request));};
$('howto-welcome').onclick=()=>showGuide();$('howto-lobby').onclick=()=>showGuide();
$('start').onclick=()=>{initAudio();send({type:'start'});};
for(const name of ['leaveLobby','cancelJoin','quit','finishLeave'])$(name).onclick=()=>{send({type:'leave'});resetUI();};
$('roomCode').onclick=async()=>{try{await navigator.clipboard.writeText(state.id);toast('Oda kodu kopyalandı.');}catch{toast(`Oda kodu: ${state.id}`);}};
$('pauseBtn').onclick=()=>pause(true);$('resume').onclick=()=>pause(false);$('capture').onclick=capture;$('scene').onclick=()=>{for(const p of voice.peers.values())p.audio.play().catch(()=>{});capture();};
$('restart').onclick=()=>{sound?.stop();sound.finished=false;send({type:'restart'});show('finish',false);lastTrack='';eventKey='';lastMessage=0;inventoryKey='';lastSquare=0;};
$('micToggle').onclick=()=>voice.ready?voice.disable():voice.enable();$('sensitivity').oninput=()=>{sensitivity=Number($('sensitivity').value);saveSettings();};$('volume').oninput=()=>{audioVolume=Number($('volume').value);sound.ambientVolume=audioVolume;sound.volumes();saveSettings();};$('narration').onchange=()=>{narration=$('narration').checked;sound.accessible=narration;saveSettings();};$('quality').onchange=()=>{world.renderer.shadowMap.enabled=$('quality').value==='high';world.renderer.setPixelRatio($('quality').value==='high'?Math.min(devicePixelRatio,1.6):1);saveSettings();};
$('musicVolume').value=settings.musicVolume??.14;$('narrationVolume').value=settings.narrationVolume??.9;
$('musicVolume').oninput=()=>{sound.musicVolume=Number($('musicVolume').value);saveSettings();};$('narrationVolume').oninput=()=>{sound.narrationVolume=Number($('narrationVolume').value);sound.volumes();saveSettings();};
$('skipStory').onclick=()=>sound.skip();$('repeatStory').onclick=()=>sound.story();$('readEnvironment').onclick=()=>sound.environment();
document.addEventListener('focusin',e=>{if(state?.started&&sound?.accessible&&e.target.matches('button,select,input')&&!storyPlaying){const el=e.target,label=el.getAttribute('aria-label')||el.labels?.[0]?.textContent||el.textContent;sound.say(label,{kind:'focus'});}});
document.addEventListener('keydown',e=>{if(e.key!=='Tab')return;const panel=['pause','event','finish'].map($).find(p=>!p.classList.contains('hidden'));if(!panel)return;const controls=[...panel.querySelectorAll('button,input,select')].filter(el=>!el.disabled&&!el.classList.contains('hidden'));const first=controls[0],last=controls.at(-1);if(e.shiftKey&&document.activeElement===first){e.preventDefault();last?.focus();}else if(!e.shiftKey&&document.activeElement===last){e.preventDefault();first?.focus();}});
async function boot(){
  try{tracks=await fetch('/api/tracks').then(r=>r.json());const manifest=await fetch('/audio-manifest.json').then(r=>r.json());sound=new Soundscape(manifest,{...settings,narration,volume:audioVolume},(job,playing)=>{if(job.kind==='story'){storyPlaying=playing;show('story',playing);$('storyText').textContent=job.text;keys.clear();send({type:'input',forward:0});if(state?.started&&!state.ended)send({type:'pause',value:playing||paused});}else if(playing){$('spokenText').textContent=job.text;}});world=new World($('scene'),tracks);world.renderer.shadowMap.enabled=$('quality').value==='high';world.build('Ana Parkur');yaw=-.17;pitch=-.04;connect();requestAnimationFrame(frame);}catch(e){$('connection').textContent='3D başlatılamadı. WebGL destekleyen güncel Edge / Chrome kullan.';toast(e.message);}
}
function frame(time){
  const dt=Math.min(.08,(time-lastFrame)/1000);lastFrame=time;const active=state?.started&&!state.ended&&!paused&&!storyPlaying&&!self?.pending&&self?.waitUntil<=state.time;
  let forward=0,run=false;
  if(active){forward=(keys.has('KeyW')?1:0)-(keys.has('KeyS')?1:0);run=keys.has('ShiftLeft')||keys.has('ShiftRight');yaw+=((keys.has('ArrowLeft')?1:0)-(keys.has('ArrowRight')?1:0))*dt*1.6;pitch=Math.max(-1.2,Math.min(1.2,pitch+((keys.has('ArrowUp')?1:0)-(keys.has('ArrowDown')?1:0))*dt*1.2));}
  if(self){viewDistance+=(self.distance-viewDistance)*Math.min(1,dt*14);if(time-lastInput>90){send({type:'input',forward,run,yaw,pitch});lastInput=time;}}
  world.render(viewDistance,yaw,pitch,time/1000,!!forward&&active);
  if(self?.pending?.type==='combat'&&$('needle')){const serverNow=state.time+(time-lastStateTime);$('needle').style.left=`${serverNow%1600/1600*100}%`;}
  if(sound?.context&&state?.started&&!state.ended){const p=pathPoint(self.track,viewDistance);sound.update({time:time/1000,walking:!!forward&&active,run,distance:viewDistance,x:p.x,z:p.z,heading:p.heading,yaw,combat:self.pending?.type==='combat',serverTime:state.time+(time-lastStateTime),branch:self.inventory.some(i=>i.kind==='dal')});const angle=Math.atan2(Math.sin(yaw),Math.cos(yaw)),dir=Math.abs(angle)>2.4?'behind':Math.abs(angle)<.45?'ahead':angle>0?'left':'right';if(dir!==lastDirection&&time-lastDirectionTime>3500&&!storyPlaying&&!self.pending&&!paused){lastDirection=dir;lastDirectionTime=time;sound.clip(dir);}}
  requestAnimationFrame(frame);
}
boot();
export {sound};
