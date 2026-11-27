import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import crypto from 'node:crypto';
const manifest=JSON.parse(fs.readFileSync(new URL('../public/audio-manifest.json',import.meta.url)));
const read=p=>fs.readFileSync(new URL('../public'+p,import.meta.url));
test('all Turkish narration and accessibility recordings exist as nonempty local MP3s',()=>{
  const paths=[...Object.values(manifest.tracks).map(t=>t.narration),...Object.keys(manifest.clips).map(k=>`/audio/clip-${k}.mp3`)];
  for(const path of paths){const data=read(path);assert.ok(data.length>1000,path+' is missing or empty');assert.ok(data.toString('ascii',0,3)==='ID3'||data[0]===255,path+' must contain MP3 data');}
});
test('web and Unity ship the same five music files',()=>{
  const hash=data=>crypto.createHash('sha256').update(data).digest('hex');
  for(const track of Object.values(manifest.tracks)){const filename=track.music.split('/').at(-1),original=fs.readFileSync(new URL('../unity/ZolaJourney/Assets/Resources/Audio/'+filename,import.meta.url));assert.equal(hash(read(track.music)),hash(original));}
});
test('each biome has a distinct local stereo PCM ambience loop',()=>{
  const hashes=new Set();for(const t of Object.values(manifest.tracks)){const wav=read(t.ambience);assert.equal(wav.toString('ascii',0,4),'RIFF');assert.equal(wav.readUInt16LE(22),2);assert.equal(wav.readUInt32LE(24),22050);assert.ok(wav.length>2000000);hashes.add(crypto.createHash('sha256').update(wav).digest('hex'));}assert.equal(hashes.size,5);
});
