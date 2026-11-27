const slugs={'Ana Parkur':'main','Dağ Yolu':'mountain','Orman Yolu':'forest','Tarla Yolu':'field','Köy Yolu':'village'};
export class Soundscape {
  constructor(manifest,settings={},onNarration=()=>{}){
    this.manifest=manifest;this.onNarration=onNarration;this.context=null;this.track=null;this.queue=[];this.current=null;this.seen=new Set();this.nodes=[];this.sources=[];
    this.music=new Audio();this.music.loop=true;this.music.preload='auto';this.music.dataset.channel='music';
    this.ambience=new Audio();this.ambience.loop=true;this.ambience.preload='auto';this.ambience.dataset.channel='ambience';
    this.musicVolume=settings.musicVolume??.14;this.narrationVolume=settings.narrationVolume??.9;this.ambientVolume=settings.volume??.65;this.accessible=settings.narration??true;this.paused=false;this.duck=1;this.nextStep=0;this.lastTargetCycle=-1;
    this.music.volume=0;this.ambience.volume=this.ambientVolume;
  }
  unlock(){
    if(!this.context){this.context=new (window.AudioContext||window.webkitAudioContext)();this.effects=this.context.createGain();this.effects.connect(this.context.destination);}
    this.context.resume().catch(()=>{});if(this.track&&!this.paused){this.music.play().catch(()=>{});this.ambience.play().catch(()=>{});}if(this.current?.blocked&&this.current.audio){this.current.audio.play().then(()=>{if(this.current)this.current.blocked=false;}).catch(()=>{});}this.pump();
  }
  volumes(){this.ambience.volume=this.ambientVolume*(this.paused?.2:1);this.effects&&(this.effects.gain.value=this.ambientVolume);if(this.current?.audio)this.current.audio.volume=this.narrationVolume;}
  enter(track){
    if(this.track===track)return;this.track=track;this.unlock();this.music.volume=0;this.music.src=this.manifest.tracks[track].music;this.ambience.src=this.manifest.tracks[track].ambience;
    this.music.play().catch(()=>{});this.ambience.play().catch(()=>{});this.buildSources();this.queue=this.queue.filter(j=>j.kind==='story');
    if(!this.seen.has(track)){this.seen.add(track);this.story();}
  }
  story(){const t=this.manifest.tracks[this.track];if(!t)return;this.say(t.story,{path:t.narration,kind:'story',force:true,interrupt:true});}
  clip(key,options={}){const text=this.manifest.clips[key];if(text)this.say(text,{path:`/audio/clip-${key}.mp3`,...options});}
  say(text,{path=null,kind='cue',force=false,interrupt=false}={}){
    if(!text||(!this.accessible&&!force&&kind!=='story'))return;
    if(interrupt){this.stopCurrent();this.queue=[];}
    if(this.queue.some(j=>j.text===text)||this.current?.text===text)return;
    if(this.queue.length>=5)this.queue=this.queue.filter(j=>j.kind==='story');
    this.queue.push({text,path,kind});this.pump();
  }
  pump(){
    if(this.current||!this.context||!this.queue.length)return;
    const job=this.queue.shift();this.current=job;this.onNarration(job,true);
    const done=()=>{if(this.current!==job)return;this.current=null;this.onNarration(job,false);this.pump();};job.done=done;
    if(job.path){const a=new Audio(job.path);job.audio=a;a.volume=this.narrationVolume;a.onended=done;a.onerror=()=>{if(this.current===job)this.synthesize(job,done);};a.play().catch(()=>{if(this.current!==job)return;job.blocked=true;this.onNarration({...job,text:job.text+' Ses için oyun alanına tıkla.'},true);});}
    else this.synthesize(job,done);
  }
  synthesize(job,done){
    if(!('speechSynthesis'in window)){done();return;}
    const u=new SpeechSynthesisUtterance(job.text);u.lang='tr-TR';u.rate=1;u.volume=this.narrationVolume;
    const voice=speechSynthesis.getVoices().find(v=>v.lang.toLowerCase().startsWith('tr'));if(voice)u.voice=voice;
    u.onend=done;u.onerror=done;job.utterance=u;speechSynthesis.speak(u);
  }
  stopCurrent(){const job=this.current;if(!job)return;this.current=null;job.audio?.pause();if(job.utterance)window.speechSynthesis?.cancel();this.onNarration(job,false);}
  skip(){this.stopCurrent();this.pump();}
  stop(){this.stopCurrent();this.queue=[];this.seen.clear();this.track=null;this.paused=false;this.finished=false;this.lastTargetCycle=-1;this.music.pause();this.ambience.pause();for(const s of this.sources){try{s.stop();}catch{}}this.sources=[];for(const n of this.nodes)n.disconnect();this.nodes=[];}
  setPaused(value){this.paused=value;this.volumes();if(value)this.music.pause();else if(this.track)this.music.play().catch(()=>{});}
  tone(freq,duration=.15,volume=.08,pan=0,end=freq,type='sine'){
    if(!this.context)return;const c=this.context,o=c.createOscillator(),g=c.createGain(),p=c.createStereoPanner();o.type=type;o.frequency.setValueAtTime(freq,c.currentTime);o.frequency.exponentialRampToValueAtTime(Math.max(20,end),c.currentTime+duration);g.gain.setValueAtTime(volume,c.currentTime);g.gain.exponentialRampToValueAtTime(.0001,c.currentTime+duration);p.pan.value=pan;o.connect(g);g.connect(p);p.connect(this.effects);o.start();o.stop(c.currentTime+duration);o.onended=()=>{o.disconnect();g.disconnect();p.disconnect();};
  }
  noiseBuffer(seconds=4){const b=this.context.createBuffer(1,this.context.sampleRate*seconds,this.context.sampleRate),data=b.getChannelData(0);for(let i=0;i<data.length;i++)data[i]=Math.random()*2-1;return b;}
  buildSources(){
    for(const s of this.sources){try{s.stop();}catch{}}for(const n of this.nodes)n.disconnect();this.sources=[];this.nodes=[];
    const c=this.context;this.spatial=[];
    const add=(kind,x,d)=>{const p=c.createStereoPanner(),gain=c.createGain(),filter=c.createBiquadFilter();gain.gain.value=0;filter.type='lowpass';filter.frequency.value=kind==='water'?1800:250;
      let source;if(kind==='water'){source=c.createBufferSource();source.buffer=this.noiseBuffer();source.loop=true;}else{source=c.createOscillator();source.type='sawtooth';source.frequency.value=52;}
      source.connect(filter);filter.connect(gain);gain.connect(p);p.connect(this.effects);source.start();this.sources.push(source);this.nodes.push(source,filter,gain,p);this.spatial.push({kind,x,d,p,gain});};
    if(this.track!=='Dağ Yolu')add('water',-26,null);
    if(this.track==='Tarla Yolu'||this.track==='Ana Parkur')add('tractor',7*Math.sin(45/38)+3*Math.sin(45/17)+11,45);
  }
  update({time,walking,run,distance,x,z,heading=0,yaw=0,combat=false,serverTime=0,branch=false}){
    const target=this.musicVolume*(this.current?.kind==='story'?.18:this.current?.kind==='cue'?.28:1);this.music.volume=Math.max(0,Math.min(1,this.music.volume+(target-this.music.volume)*.06));this.volumes();
    for(const s of this.spatial||[]){const dx=s.x-x,dz=s.d===null?0:-s.d-z,dist=Math.hypot(dx,dz),angle=Math.atan2(dx,-dz)+heading+yaw;s.p.pan.setTargetAtTime(Math.sin(angle),this.context.currentTime,.08);s.gain.gain.setTargetAtTime((s.kind==='water'?.12:.035)/(1+dist*.12)*(this.paused?.15:1),this.context.currentTime,.1);}
    if(walking&&time>this.nextStep){
      const c=this.context,source=c.createBufferSource(),filter=c.createBiquadFilter(),g=c.createGain();source.buffer=this.noiseBuffer(.12);filter.type='lowpass';filter.frequency.value=this.track==='Dağ Yolu'?2200:this.track==='Orman Yolu'?900:1300;g.gain.setValueAtTime(.22,c.currentTime);g.gain.exponentialRampToValueAtTime(.001,c.currentTime+.12);source.connect(filter);filter.connect(g);g.connect(this.effects);source.start();source.onended=()=>{source.disconnect();filter.disconnect();g.disconnect();};this.nextStep=time+(run?.27:.43);
    }
    if(combat&&!this.paused&&this.accessible){const phase=serverTime%1600/1600,cycle=Math.floor(serverTime/1600);if(phase>(branch?.25:.32)&&phase<.5&&this.lastTargetCycle!==cycle){this.lastTargetCycle=cycle;this.tone(920,.14,.22);}}
  }
  environment(force=true){this.clip(`environment-${slugs[this.track]}`,{force,interrupt:force});}
  status(p){this.clip(`status-track-${slugs[p.track]}`,{force:true,interrupt:true});this.clip(`square-${p.square}`,{force:true});this.clip(`status-score-${p.score}`,{force:true});if(p.stars<=40)this.clip(`status-stars-${p.stars}`,{force:true});else this.say(`${p.stars} yıldızın var.`,{force:true});if(p.inventory[p.selected])this.clip('selected-'+p.inventory[p.selected].kind,{force:true});}
}
