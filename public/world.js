import * as THREE from '/vendor/three/three.module.js';
export {THREE};
export const TILE=8;
const palettes={
  'Ana Parkur':{grass:0x78964c,road:0xc5aa7d,leaf:0x547749,sky:0xc0dbe1,fog:0xc4d9cf},
  'Tarla Yolu':{grass:0xa4a85b,road:0xc7a779,leaf:0x688849,sky:0xc5dce4,fog:0xd7dec7},
  'Orman Yolu':{grass:0x48765a,road:0xac9976,leaf:0x315c48,sky:0xa6c9cf,fog:0xb3cebf},
  'Köy Yolu':{grass:0x88a459,road:0xc9b18a,leaf:0x627f4a,sky:0xc0dfe8,fog:0xc8dcce},
  'Dağ Yolu':{grass:0xc5d7d2,road:0xaab5b0,leaf:0x426a61,sky:0xb6d3e1,fog:0xc9dce4}
};
function random(seed){return()=>{seed=(seed*1664525+1013904223)>>>0;return seed/4294967296;};}
export function pathPoint(track,distance,lane=0){
  const x=7*Math.sin(distance/38)+3*Math.sin(distance/17);
  const y=track==='Dağ Yolu'?distance*0.045+1.4*Math.sin(distance/25):0.28*Math.sin(distance/18);
  const derivative=7/38*Math.cos(distance/38)+3/17*Math.cos(distance/17);
  const heading=Math.atan2(-derivative,1);
  return {x:x+lane*Math.cos(heading),y,z:-distance+lane*Math.sin(heading),heading};
}
function labelSprite(text,color='#fff4d2'){
  const c=document.createElement('canvas');c.width=512;c.height=128;
  const ctx=c.getContext('2d');ctx.fillStyle='rgba(26,46,37,.85)';ctx.beginPath();ctx.roundRect(8,8,496,112,28);ctx.fill();ctx.fillStyle=color;ctx.font='600 42px system-ui';ctx.textAlign='center';ctx.fillText(text,256,80);
  const sprite=new THREE.Sprite(new THREE.SpriteMaterial({map:new THREE.CanvasTexture(c),depthWrite:false}));sprite.scale.set(5,1.25,1);return sprite;
}
export class World {
  constructor(canvas,tracks){
    this.tracks=tracks;this.canvas=canvas;
    this.renderer=new THREE.WebGLRenderer({canvas,antialias:true,powerPreference:'high-performance'});
    this.renderer.setPixelRatio(Math.min(devicePixelRatio,1.6));this.renderer.shadowMap.enabled=true;this.renderer.shadowMap.type=THREE.PCFSoftShadowMap;
    this.renderer.outputColorSpace=THREE.SRGBColorSpace;this.renderer.toneMapping=THREE.ACESFilmicToneMapping;this.renderer.toneMappingExposure=1.15;
    this.camera=new THREE.PerspectiveCamera(72,innerWidth/innerHeight,0.1,240);this.camera.rotation.order='YXZ';
    this.avatars=new Map();this.itemMeshes=new Map();this.birds=[];this.butterflies=[];this.track=null;this.resize();
    window.addEventListener('resize',()=>this.resize());
  }
  resize(){this.renderer.setSize(innerWidth,innerHeight);this.camera.aspect=innerWidth/innerHeight;this.camera.updateProjectionMatrix();}
  build(track){
    if(this.scene){const geometries=new Set(),materials=new Set();this.scene.traverse(o=>{if(o.geometry)geometries.add(o.geometry);if(o.material){for(const m of Array.isArray(o.material)?o.material:[o.material])materials.add(m);}});for(const g of geometries)g.dispose();for(const m of materials){m.map?.dispose();m.dispose();}}
    this.track=track;this.scene=new THREE.Scene();this.avatars.clear();this.itemMeshes.clear();this.birds=[];this.butterflies=[];
    const pal=palettes[track],rng=random(Object.keys(palettes).indexOf(track)*720+81),length=(this.tracks[track].size-1)*TILE;
    this.scene.background=new THREE.Color(pal.sky);this.scene.fog=new THREE.Fog(pal.fog,65,180);
    this.scene.add(new THREE.HemisphereLight(0xfaf6df,0x507059,2.25));
    const sun=new THREE.DirectionalLight(0xffe7b5,3.1);sun.position.set(-35,65,25);sun.castShadow=true;sun.shadow.mapSize.set(2048,2048);sun.shadow.camera.left=-50;sun.shadow.camera.right=50;sun.shadow.camera.top=55;sun.shadow.camera.bottom=-55;sun.shadow.normalBias=0.04;this.scene.add(sun);this.sun=sun;this.scene.add(sun.target);
    const geo={box:new THREE.BoxGeometry(1,1,1),sphere:new THREE.IcosahedronGeometry(1,1),cone:new THREE.ConeGeometry(1,1,7),cylinder:new THREE.CylinderGeometry(1,1,1,7),roof:new THREE.ConeGeometry(1,1,4)};
    const materials=new Map(),batches=new Map();
    const mat=color=>{if(!materials.has(color))materials.set(color,new THREE.MeshStandardMaterial({color,roughness:.93,flatShading:true}));return materials.get(color);};
    const place=(kind,color,x,y,z,sx=1,sy=sx,sz=sx,ry=0,rz=0)=>{
      const key=kind+':'+color;if(!batches.has(key))batches.set(key,{kind,color,transforms:[]});
      const dummy=new THREE.Object3D();dummy.position.set(x,y,z);dummy.scale.set(sx,sy,sz);dummy.rotation.set(0,ry,rz);dummy.updateMatrix();batches.get(key).transforms.push(dummy.matrix.clone());
    };
    const groundY=(x,d)=>{const p=pathPoint(track,d);return p.y+Math.sin(x*.18+d*.08)*.8*Math.min(1,Math.max(0,(Math.abs(x-p.x)-5)/12));};
    const terrain=new THREE.PlaneGeometry(240,length+180,80,100);terrain.rotateX(-Math.PI/2);
    const pos=terrain.attributes.position;
    for(let i=0;i<pos.count;i++){const z=pos.getZ(i)-length/2;pos.setXYZ(i,pos.getX(i),groundY(pos.getX(i),-z)-.11,z);}
    terrain.computeVertexNormals();const land=new THREE.Mesh(terrain,mat(pal.grass));land.receiveShadow=true;this.scene.add(land);
    // Each former square is a road section. The player stays on its centerline.
    const roadVertices=[],roadIndices=[];
    for(let d=-5;d<=length+6;d++){
      for(const side of [-2.85,2.85]){const p=pathPoint(track,d,side);roadVertices.push(p.x,p.y+.022,p.z);}
      const i=(d+5)*2;if(d<length+6)roadIndices.push(i,i+1,i+2,i+1,i+3,i+2);
    }
    const roadGeometry=new THREE.BufferGeometry();roadGeometry.setAttribute('position',new THREE.Float32BufferAttribute(roadVertices,3));roadGeometry.setIndex(roadIndices);roadGeometry.computeVertexNormals();const road=new THREE.Mesh(roadGeometry,mat(pal.road));road.receiveShadow=true;this.scene.add(road);
    for(let i=0;i<this.tracks[track].size;i++){
      const p=pathPoint(track,i*TILE),event=this.tracks[track].squares[i+1];
      place('box',track==='Dağ Yolu'?0xcbd5cd:0xd9c49d,p.x,p.y+.05,p.z,5.4,.018,.12,p.heading);
      if(event){const side=pathPoint(track,i*TILE,4.3);place('cylinder',0x745340,side.x,side.y+1.2,side.z,.09,2.4,.09);place('box',0x4b6856,side.x,side.y+2.3,side.z,2.3,.85,.13,p.heading);const icon={redirect:'↗',card:'?',challenge:'?',kapisma:'!',treasure:'★',wait:'…',finish:'FIN'}[event.action[0]]||'◆';const s=labelSprite(`${i+1} · ${icon}`);s.scale.set(2.2,.55,1);s.position.set(side.x,side.y+2.3,side.z+.09);this.scene.add(s);}
      const marker=labelSprite(String(i+1));marker.scale.set(.6,.15,1);marker.position.set(p.x-2.1,p.y+.22,p.z);this.scene.add(marker);
      if(event?.action[0]==='kapisma'){
        const q=pathPoint(track,i*TILE+3,-1.2),dog=event.action[1]==='kopek',stone=event.action[1]==='dag_canavari',color=stone?0x758e8b:dog?0xb49067:0x735a45;
        place('sphere',color,q.x,q.y+(dog?.6:1.1),q.z,dog?.5:.75,dog?.45:1,dog?.9:.55);
        place('sphere',color,q.x,q.y+(dog?.95:2),q.z-.4,dog?.3:.43);
        for(const side of [-1,1]){place('sphere',color,q.x+side*(dog?.24:.32),q.y+(dog?1.2:2.35),q.z-.4,dog?.12:.16);place('sphere',0x273b34,q.x+side*.13,q.y+(dog?1:2.07),q.z-.74,.04);place('cylinder',color,q.x+side*.3,q.y+.35,q.z,dog?.13:.23,.7,dog?.13:.23);}
        place('sphere',0x263832,q.x,q.y+(dog?.85:1.9),q.z-.83,.12,.08,.1);
      }
    }
    const tree=(x,d,size=1,pine=false)=>{
      const y=groundY(x,d),z=-d;place('cylinder',0x795b44,x,y+1.6*size,z,.24*size,3.2*size,.24*size);
      if(pine){for(let n=0;n<3;n++)place('cone',n===2?0x527766:pal.leaf,x,y+(3+n*.9)*size,z,(2.2-n*.4)*size,2.6*size,(2.2-n*.4)*size);if(track==='Dağ Yolu')place('cone',0xeaf2ea,x,y+5*size,z,1.12*size,1.6*size,1.12*size);}
      else{place('sphere',pal.leaf,x,y+4*size,z,2.1*size,2.4*size,2*size);place('sphere',0x759650,x+1.15*size,y+3.8*size,z+.5*size,1.55*size,1.8*size,1.5*size);if(track==='Köy Yolu')for(let j=0;j<5;j++)place('sphere',0xc96843,x+(rng()-.5)*3*size,y+(3+rng())*size,z+1.8*size,.14);}
    };
    const house=(x,d,scale=1)=>{
      const y=groundY(x,d),z=-d,wall=[0xf3d6a9,0xe1c29b,0xe8dec9][Math.floor(rng()*3)];
      place('box',wall,x,y+2*scale,z,6*scale,4*scale,5*scale);
      place('roof',0x9c5143,x,y+4.9*scale,z,5*scale,2.1*scale,4.3*scale,Math.PI/4);
      place('box',0x765541,x-.5*scale,y+1.2*scale,z+2.52*scale,1.15*scale,2.4*scale,.08);
      for(const side of [-1,1]){place('box',0x5d8790,x+side*1.9*scale,y+2.3*scale,z+2.55*scale,1*scale,1.1*scale,.1);place('box',0xf3dfb2,x+side*1.9*scale,y+2.3*scale,z+2.64*scale,.08,1.15*scale,.1);}
      place('box',0x927b67,x+1.4*scale,y+5.1*scale,z-.8*scale,.7*scale,2*scale,.7*scale);
      for(let k=-4;k<=4;k++)place('box',0xc6b78d,x+k*scale,y+.65*scale,z+4.3*scale,.16,1.3*scale,.16);
      place('box',0xc6b78d,x,y+.9*scale,z+4.3*scale,8*scale,.12,.12);
    };
    const field=(x,d)=>{
      for(let row=0;row<10;row++)for(let col=0;col<9;col++){
        const px=x+row*.65,pd=d+col*.75,y=groundY(px,pd),h=.8+rng()*.35;
        place('cylinder',0xb9a05c,px,y+h/2,-pd,.026,h,.026);place('sphere',0xe6c779,px,y+h,-pd,.09,.25,.09,0,.2);
      }
    };
    for(let i=0;i<160;i++){
      const d=rng()*(length+100)-45,p=pathPoint(track,d),side=rng()<.5?-1:1,x=p.x+side*(9+rng()*65);
      if(track==='Orman Yolu' || rng()<.5)tree(x,d,.65+rng()*.7,track==='Dağ Yolu'||track==='Orman Yolu'&&rng()<.4);
      else {const y=groundY(x,d);place('sphere',track==='Dağ Yolu'?0x92a6a1:0x567a43,x,y+.6,-d,1+rng(),.6+rng(),1+rng());}
    }
    for(let d=8;d<length;d+=22){const p=pathPoint(track,d);if(track==='Tarla Yolu'||track==='Ana Parkur'){field(p.x-15,d);field(p.x+9,d+5);}if(track==='Köy Yolu'||track==='Ana Parkur'&&d%44<23)house(p.x+(d%44<23?14:-17),d,track==='Köy Yolu'?1:.85);}
    // Flowers, meadow grasses and scattered stones, all instanced.
    for(let i=0;i<850;i++){
      const d=rng()*(length+25)-8,p=pathPoint(track,d),x=p.x+(rng()<.5?-1:1)*(3.8+rng()*22),y=groundY(x,d);
      if(track==='Dağ Yolu'){place('sphere',0xe6eeea,x,y+.1,-d,.12+rng()*.5,.16,.24);continue;}
      place('cone',0x6b8d49,x,y+.2,-d,.09,.4+rng()*.2,.09);
      if(i%3===0){place('cylinder',0x5c894b,x,y+.25,-d,.018,.5,.018);place('sphere',[0xf0cc6d,0xe8ad9f,0xe9e1be,0xad9ac9][i%4],x,y+.52,-d,.13,.09,.13);}
    }
    if(track!=='Dağ Yolu'){
      const water=new THREE.Mesh(new THREE.PlaneGeometry(4,length+80,1,1),new THREE.MeshStandardMaterial({color:0x67afbb,metalness:.28,roughness:.28,transparent:true,opacity:.83}));water.rotation.x=-Math.PI/2;water.position.set(-26,-.07,-length/2);this.scene.add(water);this.water=water;
      for(let d=-20;d<length+25;d+=7){place('sphere',0x9fa38c,-28,.2,-d,1.3,.6,1.4);place('sphere',0xa7ad96,-23.3,.1,-d+1,.7,.4,1);}
    }else this.water=null;
    // Tractor and scarecrow beside the field.
    if(track==='Tarla Yolu'||track==='Ana Parkur'){
      const p=pathPoint(track,45,11),x=p.x,y=p.y,z=p.z;
      place('box',0xc56249,x,y+1,z,2.3,1.4,3.2);place('box',0xe7c197,x,y+2.25,z-1,.13,1.8,.13);place('box',0xc56249,x,y+3.1,z-1,2.5,.15,1.6);
      for(const side of [-1,1])for(const front of [-1,1])place('cylinder',0x333d37,x+side*1.3,y+.65,z+front*1.1,.75,.45,.75,0,Math.PI/2);
      place('cylinder',0x434d46,x+.7,y+2,z+.8,.09,2,.09);
      const s=pathPoint(track,68,-9);place('cylinder',0x88654b,s.x,s.y+1.3,s.z,.09,2.6,.09);place('box',0xbc8d55,s.x,s.y+1.7,s.z,2.4,.1,.1);place('cone',0xa85c49,s.x,s.y+1.6,s.z,.55,1.3,.45);place('sphere',0xe0bd84,s.x,s.y+2.5,s.z,.35);place('cone',0x947748,s.x,s.y+2.9,s.z,.62,.4,.62);
    }
    // Distant mountains and soft clouds frame every biome.
    for(let i=0;i<18;i++){
      const x=(i%2?-1:1)*(70+rng()*45),d=rng()*(length+100)-50,h=18+rng()*28;
      place('cone',track==='Dağ Yolu'?0x819da2:0x8da99a,x,h/2-1,-d,18+rng()*10,h,22);place('cone',0xe4eeea,x,h*.85,-d,7,h*.35,8);
    }
    for(let i=0;i<22;i++){const x=(rng()-.5)*150,z=-rng()*(length+80),y=28+rng()*17;for(let j=0;j<3;j++)place('sphere',0xf8f4e7,x+j*2.7,y+j*.3,z,3.4,1.35,1.8);}
    const sunDisc=new THREE.Mesh(new THREE.SphereGeometry(5,16,16),new THREE.MeshBasicMaterial({color:0xffedb4,fog:false}));sunDisc.position.set(-85,65,-140);this.scene.add(sunDisc);
    if(track==='Ana Parkur')for(let i=0;i<6;i++){
      const arc=new THREE.Mesh(new THREE.TorusGeometry(27+i*.55,.25,4,70,Math.PI),new THREE.MeshBasicMaterial({color:[0xcb887e,0xe1b879,0xe3d190,0x94b99a,0x88bac6,0xac9dc1][i],transparent:true,opacity:.3,depthWrite:false}));arc.position.set(12,6,-length-40);this.scene.add(arc);
    }
    const gate=pathPoint(track,length);for(const side of [-1,1])place('box',0x735c43,gate.x+side*3.3,gate.y+2,gate.z,.28,4,.28);place('box',0x735c43,gate.x,gate.y+4,gate.z,7,.3,.3);const finish=labelSprite(track==='Ana Parkur'?'YOLCULUK TAMAMLANDI':'ANA YOLA DÖNÜŞ');finish.position.set(gate.x,gate.y+4.7,gate.z);finish.scale.set(7,1.3,1);this.scene.add(finish);
    for(const batch of batches.values()){
      const mesh=new THREE.InstancedMesh(geo[batch.kind],mat(batch.color),batch.transforms.length);batch.transforms.forEach((m,i)=>mesh.setMatrixAt(i,m));mesh.castShadow=batch.kind!=='cone'||batch.transforms.length<100;mesh.receiveShadow=true;mesh.computeBoundingSphere();this.scene.add(mesh);
    }
    // Moving birds and butterflies.
    for(let i=0;i<12;i++){
      const bird=new THREE.Group(),m=new THREE.MeshStandardMaterial({color:0x526a66,side:THREE.DoubleSide});
      for(const side of [-1,1]){const wing=new THREE.Mesh(new THREE.PlaneGeometry(.7,.23),m);wing.position.x=side*.3;wing.rotation.x=-Math.PI/2;bird.add(wing);}
      bird.userData={d:rng()*length,offset:8+rng()*18,phase:rng()*6};this.scene.add(bird);this.birds.push(bird);
    }
    if(track!=='Dağ Yolu')for(let i=0;i<12;i++){
      const b=new THREE.Group();for(const s of [-1,1]){const wing=new THREE.Mesh(new THREE.SphereGeometry(.12,5,4),new THREE.MeshStandardMaterial({color:i%2?0xe1b565:0xb897cb}));wing.scale.set(1,.15,1.4);wing.position.x=s*.1;b.add(wing);}b.userData={d:rng()*length,side:i%2?-1:1,phase:rng()*6};this.scene.add(b);this.butterflies.push(b);
    }
  }
  item(kind){
    const group=new THREE.Group(),material=color=>new THREE.MeshStandardMaterial({color,roughness:.8});
    let mesh;
    if(kind==='dal'){mesh=new THREE.Mesh(new THREE.CylinderGeometry(.05,.08,.9,6),material(0x795740));mesh.rotation.z=1.1;}
    if(kind==='kağıt'){mesh=new THREE.Mesh(new THREE.BoxGeometry(.5,.025,.38),material(0xf1e5c3));mesh.rotation.z=.12;}
    if(kind==='kutu'){mesh=new THREE.Mesh(new THREE.BoxGeometry(.5,.4,.5),material(0xba8e55));}
    if(kind==='şişe'){mesh=new THREE.Mesh(new THREE.CylinderGeometry(.09,.14,.48,8),material(0x538d7b));const cap=new THREE.Mesh(new THREE.CylinderGeometry(.06,.06,.15,8),material(0xd6c4a0));cap.position.y=.3;group.add(cap);}
    if(kind==='meyve'){mesh=new THREE.Mesh(new THREE.IcosahedronGeometry(.19,1),material(0xcd6642));}
    if(mesh)group.add(mesh);
    const ring=new THREE.Mesh(new THREE.TorusGeometry(.45,.018,4,24),new THREE.MeshBasicMaterial({color:0xf5df96,transparent:true,opacity:.65}));ring.rotation.x=Math.PI/2;ring.position.y=-.15;group.add(ring);return group;
  }
  sync(state,self){
    const present=new Set();for(const i of state.items[this.track]||[]){if(i.owner)continue;present.add(i.id);if(!this.itemMeshes.has(i.id)){const m=this.item(i.kind);this.scene.add(m);this.itemMeshes.set(i.id,m);}const m=this.itemMeshes.get(i.id),p=pathPoint(this.track,i.distance,.7);m.position.set(p.x,p.y+.35,p.z);}
    for(const [id,m]of this.itemMeshes)if(!present.has(id)){this.scene.remove(m);m.traverse(o=>{o.geometry?.dispose();if(o.material)o.material.dispose();});this.itemMeshes.delete(id);}
    const others=new Set();for(const p of state.players){if(p.id===self.id||p.track!==this.track)continue;others.add(p.id);if(!this.avatars.has(p.id)){
      const g=new THREE.Group(),color=[0xc97558,0x5d8b9a,0x9a80af,0xc6a857][state.players.indexOf(p)%4];const body=new THREE.Mesh(new THREE.CapsuleGeometry(.28,.62,4,8),new THREE.MeshStandardMaterial({color}));body.position.y=1.05;g.add(body);
      const head=new THREE.Mesh(new THREE.IcosahedronGeometry(.23,2),new THREE.MeshStandardMaterial({color:0xe4c29c}));head.position.y=1.8;g.add(head);
      for(const side of [-1,1]){const leg=new THREE.Mesh(new THREE.CapsuleGeometry(.09,.55,3,6),new THREE.MeshStandardMaterial({color:0x42584e}));leg.position.set(side*.14,.36,0);g.add(leg);}
      const pack=new THREE.Mesh(new THREE.BoxGeometry(.4,.5,.2),new THREE.MeshStandardMaterial({color:0xd8b479}));pack.position.set(0,1.2,.26);g.add(pack);const tag=labelSprite(p.name);tag.scale.set(2.4,.6,1);tag.position.y=2.5;g.add(tag);this.scene.add(g);this.avatars.set(p.id,g);
    }const g=this.avatars.get(p.id),index=state.players.findIndex(x=>x.id===p.id),point=pathPoint(p.track,p.distance,index%2?-.9:.9);g.userData.target=new THREE.Vector3(point.x,point.y,point.z);g.rotation.y=point.heading;}
    for(const [id,g] of this.avatars)if(!others.has(id)){this.scene.remove(g);g.traverse(o=>{o.geometry?.dispose();if(o.material){o.material.map?.dispose();o.material.dispose();}});this.avatars.delete(id);}
  }
  render(distance,yaw,pitch,time,walking=false){
    const p=pathPoint(this.track,distance),bob=walking?Math.sin(time*9)*.035:0;
    this.camera.position.set(p.x,p.y+1.75+bob,p.z);this.camera.rotation.set(pitch,p.heading+yaw,0);
    this.sun.position.set(p.x-35,p.y+65,p.z+25);this.sun.target.position.set(p.x,p.y,p.z-10);
    for(const g of this.avatars.values()){g.position.lerp(g.userData.target,.22);g.children[2].rotation.x=Math.sin(time*6)*.22;g.children[3].rotation.x=-Math.sin(time*6)*.22;}
    for(const b of this.birds){const u=b.userData,d=u.d+Math.sin(time*.08+u.phase)*18,point=pathPoint(this.track,d);b.position.set(point.x+Math.sin(time*.3+u.phase)*u.offset,point.y+12+Math.sin(time+u.phase),point.z);b.rotation.y=time*.12+u.phase;b.children.forEach((w,i)=>w.rotation.z=Math.sin(time*8+u.phase)*.45*(i?1:-1));}
    for(const b of this.butterflies){const u=b.userData,p=pathPoint(this.track,u.d,u.side*(5+Math.sin(time+u.phase)));b.position.set(p.x,p.y+1+Math.sin(time*1.3+u.phase)*.4,p.z+Math.cos(time+u.phase));b.children.forEach((w,i)=>w.rotation.z=Math.sin(time*15+u.phase)*(i?1:-1));}
    for(const m of this.itemMeshes.values())m.rotation.y=Math.sin(time)*.08;
    if(this.water)this.water.material.opacity=.8+Math.sin(time)*.035;
    this.renderer.render(this.scene,this.camera);
  }
}
