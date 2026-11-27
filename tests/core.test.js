import test from 'node:test';
import assert from 'node:assert/strict';
import {tracks,player,makeRoom,tick,action,near,publicPlayer,TILE,normalize} from '../core.js';
const setup=()=>{const p=player('one','Ada',4),r=makeRoom('TEST',p);r.started=true;return [r,p];};
test('five original tracks retain sizes and entry/return points',()=>{
  assert.deepEqual(Object.values(tracks).map(t=>t.size),[25,15,18,16,17]);
  for(const [name,t]of Object.entries(tracks)){if(name==='Ana Parkur')continue;assert.equal(t.squares[t.size].action[1],'Ana Parkur');assert.ok(t.entry_point_from_main);}
});
test('continuous forward movement, bounded rewind, pause and stamina',()=>{
  const [r,p]=setup();p.distance=40;p.highest[p.track]=40;action(r,p,{type:'input',forward:-1});tick(r,10);assert.equal(p.distance,24);
  p.distance=0;p.highest={};action(r,p,{type:'pause',value:true});action(r,p,{type:'input',forward:1,run:true});tick(r,1);assert.equal(p.distance,0);
  action(r,p,{type:'pause',value:false});action(r,p,{type:'input',forward:1,run:true});tick(r,1);assert.equal(p.distance,5.8);assert.equal(p.stamina,78);
});
test('question answers stay private, respect timeout and Turkish normalization',()=>{
  const [r,p]=setup();p.distance=2*TILE-.1;action(r,p,{type:'input',forward:1});tick(r,.1,1000);assert.equal(p.pending.type,'card');action(r,p,{type:'card',category:'Temel Bilgiler'},1000);
  assert.equal(p.pending.type,'question');assert.ok(!('answer'in publicPlayer(p).pending));
  const answer=p.pending.answer;action(r,p,{type:'answer',answer},2000);assert.equal(p.score,0);assert.equal(p.stars,1);assert.equal(p.pending,null);
  p.pending={type:'question',answer:'42',expires:100};action(r,p,{type:'answer',answer:'42'},200);assert.equal(p.score,0);assert.equal(p.waitUntil,5200);
  assert.equal(normalize('İSTANBUL'),normalize('istanbul'));
});
test('branch returns to main after the entry square and grants rewards',()=>{
  const [r,p]=setup();p.distance=4*TILE-.1;action(r,p,{type:'input',forward:1});tick(r,.1,1000);assert.equal(p.track,'Dağ Yolu');assert.equal(p.returnTo,5);
  p.distance=14*TILE-.1;p.pending=null;p.waitUntil=0;action(r,p,{type:'input',forward:1});tick(r,.1,2000);assert.equal(p.track,'Ana Parkur');assert.equal(p.distance,5*TILE);assert.equal(p.score,0);assert.equal(p.stars,2);
});
test('shared pickup, drop on another track, capacity and object effects',()=>{
  const [r,p]=setup(),q=player('two','Efe');r.players[q.id]=q;p.distance=11;q.distance=11;
  action(r,p,{type:'take'});action(r,q,{type:'take'});assert.equal(p.inventory.length,1);assert.equal(q.inventory.length,0);
  p.track='Tarla Yolu';p.distance=20;action(r,p,{type:'drop'});assert.equal(p.inventory.length,0);assert.ok(r.items[p.track].some(i=>i.kind==='dal'&&i.distance===20&&!i.owner));
  p.inventory=[{id:'fruit-test',kind:'meyve'}];p.stamina=15;action(r,p,{type:'use'});assert.equal(p.stamina,100);assert.equal(p.score,3);
});
test('voice gate uses both track identity and distance',()=>{
  const [,a]=setup(),b=player('two','Efe');b.distance=14;assert.ok(near(a,b));b.distance=14.1;assert.ok(!near(a,b));b.distance=0;b.track='Orman Yolu';assert.ok(!near(a,b));
});
test('pause freezes personal question and wait clocks while others can progress',()=>{
  const [r,p]=setup();p.pending={type:'question',answer:'12',expires:2000};p.waitUntil=2500;p.paused=true;
  const other=player('two','Efe');r.players[other.id]=other;other.input.forward=1;
  tick(r,.5,2100);assert.equal(p.pending.expires,2500);assert.equal(p.waitUntil,3000);assert.equal(other.distance,1.5);assert.equal(p.distance,0);
});
test('bonus once per track and no actions during wait',()=>{
  const [r,p]=setup();action(r,p,{type:'bonus'});action(r,p,{type:'bonus'});assert.equal(p.score,3);p.track='Orman Yolu';action(r,p,{type:'bonus'});assert.equal(p.score,1);assert.equal(p.stars,1);p.waitUntil=10000;action(r,p,{type:'take'},2000);assert.equal(p.inventory.length,0);
});
test('skill combat consumes eggs, supports branch, retreat and wise-man cost',()=>{
  const [r,p]=setup();p.pending={type:'combat',hits:0,nextThrow:0,expires:10000};action(r,p,{type:'throw'},800);assert.equal(p.pending.hits,1);assert.equal(p.eggs,4);action(r,p,{type:'throw'},810);assert.equal(p.eggs,4);action(r,p,{type:'throw'},2400);action(r,p,{type:'throw'},4000);assert.equal(p.pending,null);assert.equal(p.score,0);assert.equal(p.stars,1);
  p.stars=0;p.pending={type:'combat',expires:10000};action(r,p,{type:'wise'},5000);assert.ok(p.pending);p.stars=1;action(r,p,{type:'wise'},5000);assert.equal(p.pending,null);assert.equal(p.stars,1);
});
test('complete all original branches and finish; no repeated rewards on rewind',()=>{
  const [r,p]=setup();let now=1000,seen=new Set();
  for(let i=0;i<20000&&!r.ended;i++){
    seen.add(p.track);now+=50;
    if(p.pending?.type==='card')action(r,p,{type:'card',category:p.pending.categories[0]},now);
    else if(p.pending?.type==='question')action(r,p,{type:'answer',answer:p.pending.answer},now);
    else if(p.pending?.type==='combat')action(r,p,{type:'retreat'},now);
    action(r,p,{type:'input',forward:1,run:true});tick(r,.05,now);
  }
  assert.ok(r.ended,'journey must reach finish');assert.equal(r.winner,p.id);assert.equal(seen.size,5);assert.equal(p.square,undefined);assert.equal(publicPlayer(p).square,25);assert.ok(p.stars>=4);
});
