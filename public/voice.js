export class Voice {
  constructor(send,status){this.send=send;this.status=status;this.peers=new Map();this.stream=null;this.rtc={iceServers:[]};this.lastPlayers=[];this.self=null;this.ready=false;this.enableToken=0;this.opening=false;}
  async enable(){
    if(this.stream||this.opening)return;
    if(!navigator.mediaDevices?.getUserMedia){this.status('Mikrofon için HTTPS veya localhost gerekiyor.');return;}
    const token=++this.enableToken;this.opening=true;
    try{
      this.rtc=await fetch('/api/rtc').then(r=>r.json());
      const stream=await navigator.mediaDevices.getUserMedia({audio:{echoCancellation:true,noiseSuppression:true,autoGainControl:true},video:false});
      if(token!==this.enableToken){stream.getTracks().forEach(t=>t.stop());return;}
      this.stream=stream;
      this.send({type:'mic',value:true});this.ready=true;this.status('Mikrofon açık · yakınındaki arkadaşlarını bekliyor');
      this.reconcile(this.lastPlayers,this.self);
    }catch(e){if(token===this.enableToken)this.status(e.name==='NotAllowedError'?'Mikrofon izni verilmedi · M ile yeniden dene':'Mikrofon bulunamadı · M ile yeniden dene');}finally{if(token===this.enableToken)this.opening=false;}
  }
  disable(){this.enableToken++;this.opening=false;const wasActive=this.ready||this.stream||this.peers.size;for(const id of this.peers.keys())this.close(id);this.stream?.getTracks().forEach(t=>t.stop());this.stream=null;this.ready=false;this.lastPlayers=[];this.self=null;if(wasActive)this.send({type:'mic',value:false});this.status('Mikrofon kapalı · M ile aç');}
  close(id){const peer=this.peers.get(id);if(!peer)return;peer.pc.close();peer.audio.pause();peer.audio.srcObject=null;peer.audio.remove();this.peers.delete(id);}
  eligible(id){const other=this.lastPlayers.find(p=>p.id===id),self=this.self;return !!(this.ready&&self&&other&&other.mic&&self.track===other.track&&Math.abs(self.distance-other.distance)<=14);}
  create(id){
    if(this.peers.has(id))return this.peers.get(id);
    const pc=new RTCPeerConnection(this.rtc),audio=document.createElement('audio');audio.autoplay=true;audio.setAttribute('playsinline','');document.body.appendChild(audio);
    const peer={pc,audio,queue:[]};this.peers.set(id,peer);
    this.stream.getTracks().forEach(t=>pc.addTrack(t,this.stream));
    pc.onicecandidate=e=>{if(e.candidate&&this.eligible(id))this.send({type:'signal',to:id,payload:{candidate:e.candidate.toJSON()}});};
    pc.ontrack=e=>{audio.srcObject=e.streams[0];audio.play().catch(()=>this.status('Sesi başlatmak için oyun ekranına tıkla.'));};
    pc.onconnectionstatechange=()=>{if(pc.connectionState==='failed'){this.status('Ses bağlantısı kurulamadı · internet için TURN gerekebilir');this.close(id);}else if(pc.connectionState==='connected')this.status('Canlı sohbet açık · yan yana yürüyorsunuz');};
    return peer;
  }
  reconcile(players,self){
    this.lastPlayers=players;this.self=self;if(!this.ready||!self)return;
    for(const id of this.peers.keys())if(!this.eligible(id))this.close(id);
    for(const p of players){
      if(p.id===self.id||!this.eligible(p.id))continue;
      const peer=this.peers.get(p.id);if(peer){peer.audio.volume=Math.max(.15,1-Math.abs(p.distance-self.distance)/16);continue;}
      if(self.id<p.id){const created=this.create(p.id);(async()=>{try{await created.pc.setLocalDescription(await created.pc.createOffer());if(this.eligible(p.id))this.send({type:'signal',to:p.id,payload:{description:created.pc.localDescription}});}catch{this.close(p.id);}})();}
    }
    if(!this.peers.size)this.status('Mikrofon açık · aynı parkurda 14 m yakında sohbet');
  }
  async signal(from,payload){
    if(!this.eligible(from)||!payload)return;
    const peer=this.create(from);
    try{
      if(payload.description){await peer.pc.setRemoteDescription(payload.description);for(const c of peer.queue)await peer.pc.addIceCandidate(c);peer.queue=[];if(payload.description.type==='offer'){await peer.pc.setLocalDescription(await peer.pc.createAnswer());if(this.eligible(from))this.send({type:'signal',to:from,payload:{description:peer.pc.localDescription}});}}
      else if(payload.candidate){if(peer.pc.remoteDescription)await peer.pc.addIceCandidate(payload.candidate);else peer.queue.push(payload.candidate);}
    }catch{this.close(from);}
  }
}
