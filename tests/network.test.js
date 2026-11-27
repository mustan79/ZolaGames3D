import test from 'node:test';
import assert from 'node:assert/strict';
import {spawn} from 'node:child_process';
import {WebSocket} from 'ws';
const port=15300;
function client(){return new Promise((resolve,reject)=>{const ws=new WebSocket(`ws://127.0.0.1:${port}`),messages=[];ws.on('error',reject);ws.on('message',raw=>messages.push(JSON.parse(raw)));ws.on('open',()=>resolve({ws,messages,send:data=>ws.send(JSON.stringify(data)),wait:async predicate=>{const start=Date.now();while(Date.now()-start<5000){const hit=messages.find(predicate);if(hit)return hit;await new Promise(r=>setTimeout(r,25));}throw new Error('Expected server message did not arrive');}}));});}
test('actual server enforces host approval, room isolation, voice routing, disconnect cleanup and health',async()=>{
  const server=spawn(process.execPath,['server.js'],{env:{...process.env,PORT:String(port),HOST:'127.0.0.1'},stdio:'pipe'});let clients=[];
  try{
    await new Promise((resolve,reject)=>{server.stdout.once('data',resolve);server.once('error',reject);server.once('exit',code=>reject(new Error('Server exited: '+code)));});
    const a=await client(),b=await client(),outsider=await client();clients=[a,b,outsider];
    const aid=(await a.wait(m=>m.type==='hello')).id,bid=(await b.wait(m=>m.type==='hello')).id,oid=(await outsider.wait(m=>m.type==='hello')).id;
    a.send({type:'create',name:'Ada'});const joined=await a.wait(m=>m.type==='joined');b.send({type:'join',name:'Efe',code:joined.room});await b.wait(m=>m.type==='waiting');
    b.send({type:'start'});await new Promise(r=>setTimeout(r,100));assert.ok(!a.messages.some(m=>m.type==='state'&&m.started),'unapproved requester cannot start');
    a.send({type:'approve',id:bid,accept:true});await b.wait(m=>m.type==='joined');
    outsider.send({type:'create',name:'Outside'});await outsider.wait(m=>m.type==='joined');
    a.send({type:'start'});await b.wait(m=>m.type==='state'&&m.started);a.send({type:'mic',value:true});b.send({type:'mic',value:true});await b.wait(m=>m.type==='state'&&m.players.every(p=>p.mic));
    const signal={description:{type:'offer',sdp:'test-signal'}};a.send({type:'signal',to:bid,payload:signal});assert.deepEqual((await b.wait(m=>m.type==='signal')).payload,signal);
    const count=outsider.messages.filter(m=>m.type==='signal').length;a.send({type:'signal',to:oid,payload:signal});await new Promise(r=>setTimeout(r,100));assert.equal(outsider.messages.filter(m=>m.type==='signal').length,count);
    b.ws.close();await a.wait(m=>m.type==='state'&&m.started&&m.players.length===1);
    const health=await fetch(`http://127.0.0.1:${port}/health`).then(r=>r.json());assert.ok(health.ok);assert.equal(health.rooms,2);
    const trackData=await fetch(`http://127.0.0.1:${port}/api/tracks`).then(r=>r.json());assert.equal(Object.keys(trackData).length,5);
  }finally{for(const c of clients)c.ws.close();server.kill();}
});
