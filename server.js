import express from 'express';
import {WebSocketServer, WebSocket} from 'ws';
import http from 'node:http';
import https from 'node:https';
import fs from 'node:fs';
import crypto from 'node:crypto';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {tracks,player,makeRoom,snapshot,tick,action,near} from './core.js';
const root=path.dirname(fileURLToPath(import.meta.url));
const app=express();
app.get('/health',(_,res)=>res.json({ok:true,app:'zola-journey-3d',version:'0.1.0',rooms:rooms.size}));
app.get('/api/tracks',(_,res)=>res.json(tracks));
app.get('/api/rtc',(_,res)=>{try{res.json({iceServers:JSON.parse(process.env.ICE_SERVERS || '[{"urls":"stun:stun.l.google.com:19302"}]')});}catch{res.json({iceServers:[]});}});
app.use('/vendor/three',express.static(path.join(root,'node_modules/three/build')));
app.use(express.static(path.join(root,'public')));
const secure=process.env.TLS_CERT && process.env.TLS_KEY;
const server=secure?https.createServer({cert:fs.readFileSync(process.env.TLS_CERT),key:fs.readFileSync(process.env.TLS_KEY)},app):http.createServer(app);
const wss=new WebSocketServer({server,maxPayload:65536});
const rooms=new Map(), sockets=new Map();
function send(ws,data){if(ws?.readyState===WebSocket.OPEN)ws.send(JSON.stringify(data));}
function broadcast(room){const data=snapshot(room);for(const p of Object.values(room.players))send(sockets.get(p.id),data);}
function error(ws,message){send(ws,{type:'error',message});}
function leave(ws){
  const room=rooms.get(ws.room);if(!room)return;
  delete room.requests[ws.id];
  if(room.players[ws.id]){
    const p=room.players[ws.id];
    for(const item of p.inventory){const original=Object.values(room.items).flat().find(i=>i.id===item.id);if(original)original.owner=null;}
    delete room.players[ws.id];
    if(room.host===ws.id)room.host=Object.keys(room.players)[0];
  }
  ws.room=null;
  if(!Object.keys(room.players).length){for(const r of Object.values(room.requests)){const s=sockets.get(r.id);send(s,{type:'rejected',message:'Kurucu odadan ayrıldı.'});if(s)s.room=null;}rooms.delete(room.id);}else broadcast(room);
}
wss.on('connection',ws=>{
  ws.id=crypto.randomUUID();sockets.set(ws.id,ws);ws.alive=true;
  ws.on('pong',()=>ws.alive=true);
  send(ws,{type:'hello',id:ws.id});
  let windowStart=Date.now(),count=0;
  ws.on('message',raw=>{
    try{
      const now=Date.now();if(now-windowStart>1000){windowStart=now;count=0;}if(++count>70)return;
      const data=JSON.parse(raw.toString());
      if(!data || typeof data!=='object')return;
      let room=rooms.get(ws.room);
      if(data.type==='create'){
        leave(ws);if(rooms.size>=100){error(ws,'Sunucu oda sınırına ulaştı.');return;}
        let id;do{id=crypto.randomBytes(3).toString('hex').toUpperCase();}while(rooms.has(id));
        const p=player(ws.id,data.name,data.grade);room=makeRoom(id,p);rooms.set(id,room);ws.room=id;send(ws,{type:'joined',id:ws.id,room:id});broadcast(room);return;
      }
      if(data.type==='join'){
        const target=rooms.get(String(data.code).trim().toUpperCase());
        if(!target){error(ws,'Bu kodla bir oda bulunamadı.');return;}
        if(target.started){error(ws,'Başlamış oyuna katılınamaz. Yeni oda açın.');return;}
        if(Object.keys(target.players).length+Object.keys(target.requests).length>=6){error(ws,'Oda dolu (en fazla 6 kişi).');return;}
        leave(ws);ws.room=target.id;target.requests[ws.id]=player(ws.id,data.name,data.grade);send(ws,{type:'waiting',room:target.id});broadcast(target);return;
      }
      if(data.type==='leave'){leave(ws);send(ws,{type:'left'});return;}
      if(!room)return;
      const p=room.players[ws.id];if(!p)return;
      if(data.type==='approve' && room.host===ws.id && !room.started){
        const request=room.requests[data.id];if(!request)return;
        delete room.requests[data.id];
        if(data.accept===true){room.players[request.id]=request;send(sockets.get(request.id),{type:'joined',id:request.id,room:room.id});}
        else{const other=sockets.get(request.id);if(other)other.room=null;send(other,{type:'rejected',message:'Katılım isteğin kabul edilmedi.'});}
        broadcast(room);return;
      }
      if(data.type==='start' && room.host===ws.id && !room.started){
        room.started=true;
        for(const r of Object.values(room.requests)){const s=sockets.get(r.id);if(s)s.room=null;send(s,{type:'rejected',message:'Oyun başladı. Yeni bir odaya katılabilirsin.'});}room.requests={};broadcast(room);return;
      }
      if(data.type==='restart' && room.host===ws.id && room.ended){
        const fresh=makeRoom(room.id,player(ws.id,p.name,p.grade));fresh.players=Object.fromEntries(Object.values(room.players).map(x=>[x.id,player(x.id,x.name,x.grade)]));rooms.set(room.id,fresh);broadcast(fresh);return;
      }
      if(data.type==='signal'){
        const other=room.players[data.to];
        if(room.started && !room.ended && other && p.mic && other.mic && near(p,other))send(sockets.get(other.id),{type:'signal',from:p.id,payload:data.payload});
        return;
      }
      action(room,p,data);if(data.type!=='input')broadcast(room);
    }catch{error(ws,'Geçersiz mesaj.');}
  });
  ws.on('close',()=>{leave(ws);sockets.delete(ws.id);});
  ws.on('error',()=>{});
});
const frame=setInterval(()=>{for(const room of rooms.values()){const ended=room.ended;tick(room,0.05);if(room.started && !ended)broadcast(room);}},50);
const heartbeat=setInterval(()=>{for(const ws of wss.clients){if(!ws.alive){ws.terminate();continue;}ws.alive=false;ws.ping();}},15000);
const port=Number(process.env.PORT)||5300;
server.listen(port,process.env.HOST||'0.0.0.0',()=>console.log(`Maceraya Yolculuk 3D Beta: ${secure?'https':'http'}://localhost:${port}`));
function shutdown(){clearInterval(frame);clearInterval(heartbeat);for(const ws of wss.clients)ws.close();server.close(()=>process.exit(0));}
process.on('SIGTERM',shutdown);process.on('SIGINT',shutdown);
