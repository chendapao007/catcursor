// Build-time bridge only. Store joint locations in local 3D space, never rendered frames.
'use strict';
const fs = require('node:fs');
global.window = global;
for (const source of ['cat_lib','breeds','life','tug','pursuit']) require('./motion-data/'+source+'.js');
CatRig.coat='black';
const data=[],tails=[];
// Ear angles are local to the skull. A world-space tip would already
// include head movement and would drift when another pose is layered on.
function ear(e) { return {x:e.pitch,y:e.splay,z:0}; }
for (const name of ['idle','walk','run']) {
  const clip=CatClips.clips[name];
  for (let i=0;i<48;i++) {
    const p=clip.pose(i/48);
    p.root.yaw=0;
    const b=CatRig.solve(p);
    const joints=[b.pelvis,b._.mid,b.chest,b._.neckCtl,b.head,
      b.headAxes.x,b.headAxes.y,b.headAxes.z];
    for (const leg of [b.legFL,b.legFR,b.legBL,b.legBR])
      joints.push(leg.hip,leg.knee,leg.paw,leg.foot,leg.dir);
    joints.push(b.tail[0],ear(p.earL),ear(p.earR));
    if(joints.length!==31) throw Error('Unexpected skeleton');
    for (const v of joints) data.push(v.x,v.y,v.z);
    // The original solver curls the tail differently with the viewing angle.
    // Store local tangents so the runtime can blend directions without stretching.
    for(let angle=0;angle<24;angle++) {
      const a=angle*Math.PI/12;
      p.root.yaw=a;
      const {tail}=CatRig.solve(p), c=Math.cos(a), s=Math.sin(a);
      for(let k=1;k<tail.length;k++) {
        const x=tail[k].x-tail[k-1].x,y=tail[k].y-tail[k-1].y,z=tail[k].z-tail[k-1].z;
        tails.push(x*c-z*s,y,x*s+z*c);
      }
    }
  }
}
if (!data.every(Number.isFinite) || !tails.every(n=>Math.abs(n)<8)) throw Error('Invalid motion');
const chunks=[
  Buffer.from(Float32Array.from(data).buffer),
  Buffer.from(Int16Array.from(tails,n=>Math.round(n*4095)).buffer)
];
// Same joint order as Motion.J, plus both contact points and facial channels.
function action(count, sample, daily=false, lead=0) {
  const buf=new Float32Array(count*47*3);
  let offset=0;
  for(let i=0;i<count;i++) {
    const p=sample(i/(count-1));
    // Keep travelling clips centered in the native sprite. Move its
    // origin with the root, including on the turn around the tail.
    const root={x:p.root.x,y:p.root.z,z:p.root.yaw};
    if(daily) p.root.x=p.root.z=0;
    const b=CatRig.solve(p);
    if(p.restTail) settleTail(b.tail,p.restTail);
    const joints=[b.pelvis,b._.mid,b.chest,b._.neckCtl,b.head,
      b.headAxes.x,b.headAxes.y,b.headAxes.z];
    for(const leg of [b.legFL,b.legFR,b.legBL,b.legBR])
      joints.push(leg.hip,leg.knee,leg.paw,leg.foot,leg.dir);
    joints.push(...b.tail,ear(p.earL),ear(p.earR));
    if(daily) joints.push(root,{x:p.fx.hearts,y:p.fx.zzz,z:p.fx.meow});
    else joints.push(b.legFL.toe,b.legFR.toe);
    for(const v of joints) { buf[offset++]=v.x; buf[offset++]=v.y; buf[offset++]=v.z; }
    buf[offset++]=p.eyes.open; buf[offset++]=p.eyes.dizzy; buf[offset++]=p.fx.stars;
    buf[offset++]=p.eyes.happy; buf[offset++]=p.mouth.open; buf[offset++]=p.eyes.phase;
  }
  if(offset!==buf.length || !buf.every(Number.isFinite)) throw Error('Invalid action');
  // Blend the last part of a loop with the matching phase immediately
  // before frame zero. This closes the slower tail and breathing cycles too.
  if(lead) {
    const width=47*3;
    for(let i=1;i<=lead;i++) {
      const t=i/lead, w=t*t*(3-2*t), end=(count-1-lead+i)*width;
      for(let j=0;j<width;j++) buf[end+j]+=(buf[i*width+j]-buf[end+j])*w;
    }
  }
  chunks.push(Buffer.from(Uint32Array.of(count-lead).buffer),Buffer.from(buf.buffer,lead*47*12));
}
for(const name of ['pawLeft','pawRight','pawBoth','roll','spinFall'])
  action(name==='spinFall'?181:name==='roll'?65:51,u=>CatClips.clips[name].pose(u,0));
// Two full strokes preserve the alternating hind feet. Both effort levels
// use the same contact phase, so changing speed never restarts a stroke.
for(const active of [true,false]) for(let sector=0;sector<8;sector++) {
  CatTug.reset();
  CatTug.onMessage({phase:'start',sector,e:active?1:0,speed:active ? .8 : 0});
  const step=(active ? .41 : .78)/40;
  for(let i=0;i<139;i++) CatTug.update(step);
  action(101,()=>CatTug.update(step).pose,false,20);
}
// Vocalization is layered over the current action. Export deltas from the
// same neutral rig, so the live paws, tail and body yaw stay independent.
function vocalPose(strength) {
  const p=CatClips.clips.idle.pose(0,0);
  CatClips.scream(p,strength,1,0);
  const b=CatRig.solve(p);
  return [b.chest,b._.neckCtl,b.head,b.headAxes.x,b.headAxes.y,b.headAxes.z,
          {x:p.eyes.happy,y:p.mouth.open,z:0}];
}
const base=vocalPose(0),voice=[];
for(let frame=0;frame<=20;frame++) {
  vocalPose(frame/20).forEach((v,k)=>{
    voice.push(v.x-base[k].x,v.y-base[k].y,v.z-base[k].z);
  });
}
if(!voice.every(Number.isFinite)) throw Error('Invalid expression');
chunks.push(Buffer.from(Float32Array.from(voice).buffer));
// Named clips follow the fixed channels, with durations from the source rig.
const life=[];
for(const key of ['sit','lieDown','sleep','wake','purr360','loading','meow'])
  life.push([key,CatClips.clips[key].duration,u=>CatClips.clips[key].pose(u,0)]);
// Stay in the sleep state throughout, with the original curl at both
// endpoints so the lie-down and wake clips still meet at the same pose.
const sleep=CatClips.clips.sleep;
// A roll rotates the pelvis, but gravity keeps the loose tail resting
// alongside the feet. Ease from the curled pose in the ground plane.
function settleTail(tail,{base,turn,side,rock}) {
  for(let i=1;i<tail.length;i++) {
    const a=base[i-1],b=base[i],prev=tail[i-1],u=(i-1)/11;
    const from=Math.atan2(b.x-a.x,b.z-a.z);
    const to=side*(1.38-2.24*u)+.18*rock*u;
    const angle=from+(to-from)*turn;
    const dy=(b.y-a.y)*(1-turn)+Math.max(-3.1,(3-prev.y)*.42)*turn;
    const d=Math.sqrt((52/12)**2-dy*dy);
    tail[i]={x:prev.x+d*Math.sin(angle),y:prev.y+dy,z:prev.z+d*Math.cos(angle)};
  }
}
function sleeping(t,back) {
  const p=sleep.pose(t*2%1,0);
  const ease=x=>{x=Math.max(0,Math.min(1,x));return x*x*(3-2*x)};
  const turn=ease((t-.26)/.16)*(1-ease((t-.74)/.2));
  const rock=turn*Math.sin(4*Math.PI*t);
  const pulse=(at,width)=>Math.exp(-(((t-at)/width)**2));
  const twitch=pulse(.17,.013)+.68*pulse(.204,.01)+pulse(.63,.015)+.45*pulse(.666,.012);
  const side=back?1:-1;
  if(turn>0) p.restTail={base:CatRig.solve(p).tail,turn,side,rock};
  p.root.yaw=(back?-.86:1.08)*turn;
  p.root.pivotY=15;
  p.root.roll=side*((back?2.35:1.16)*turn+.065*rock);
  p.root.floorDrop=(back?24:5)*turn;
  p.chest.y+=1.25*rock;
  p.head.y+=3.5*Math.sin(turn*Math.PI)+rock;
  p.head.yaw+=(back?-.78:-1.37)*turn;
  p.head.roll-=side*.68*turn;
  p.head.pitch+=.22*turn;
  p.legFL.z+=turn*(back?9:23);
  p.legFR.z+=turn*(back?11:19);
  p.legBL.z-=turn*14;
  p.legBR.z-=turn*12;
  p.legFL.y+=turn*(back?-6:3)+twitch*3;
  p.legFR.y+=turn*(back?-5:2);
  const ear=(t<.45)!==back?p.earL:p.earR;
  ear.pitch+=.42*twitch;
  ear.splay+=.33*twitch;
  p.eyes.open=0;
  return p;
}
for(const back of [false,true])
  life.push([back?'sleepBack':'sleepSide',sleep.duration*2,t=>sleeping(t,back)]);
for(const [key,seconds] of Object.entries(CatLife.duration))
  life.push([key,seconds,u=>CatLife.daily(key,u)]);
life.push(['rubRight',1.8,u=>CatLife.daily('rub',u,1)]);
for(const dir of [-1,1]) {
  life.push([dir<0?'rubLow':'rubRightLow',1.8,u=>CatLife.daily('rub',u,dir,{x:0,z:0,yaw:0,low:1})]);
  for(const high of [0,1])
    life.push(['bat'+dir+'_'+high,.38,u=>CatPursuit.batPose(dir,u,high),true]);
}
// 8-direction desktop icon carrying/pushing/lifting loops (0 = relaxed paw rest, 1 = active push)
// plus 2 fast clinging-rush loops. Exported with daily=false so channels 43/44 hold front paw toes.
function iconCarryPose(sector,effort,u) {
  const p=CatClips.clips.idle.pose(0,0);
  const kick=Math.sin(u*Math.PI*2);
  const strain=effort?1:0;
  p.tail.lift=0.45+0.25*strain;
  p.tail.curlSide=(effort?0.34:0.08)*kick;
  if(sector===0 || sector===4) {
    const dir=sector===0?1:-1;
    p.root.yaw=dir*1.52;
    p.root.pitch=0.09*strain;
    p.chest.y-=5.5*strain;
    p.pelvis.y-=2.8*strain;
    p.pelvis.z-=6.5*strain;
    p.head.y-=3.5*strain;
    p.head.pitch=0.14*strain;
    p.legFL.x=6.5; p.legFR.x=-6.5;
    p.legFL.z=31+6*strain; p.legFR.z=31+6*strain;
    p.legFL.y=14+4*strain; p.legFR.y=14+4*strain;
    p.legBL.z=-22-4*strain-kick*4*strain; p.legBR.z=-22-4*strain+kick*4*strain;
    p.legBL.y=Math.max(0,kick)*5.5*strain; p.legBR.y=Math.max(0,-kick)*5.5*strain;
  } else if(sector===6) {
    // Reach both paws high above the ears to lift the icon cleanly overhead without obscuring it.
    p.root.yaw=0;
    p.root.pitch=-0.16*strain;
    p.chest.y+=3*strain;
    p.head.y-=3;
    p.head.pitch=-0.28;
    p.legFL.x=15; p.legFR.x=-15;
    p.legFL.y=68+6*strain; p.legFR.y=68+6*strain;
    p.legFL.z=16; p.legFR.z=16;
    p.legBL.y=Math.max(0,kick)*5.2*strain; p.legBR.y=Math.max(0,-kick)*5.2*strain;
    p.tail.lift=0.82;
  } else if(sector===2) {
    p.root.yaw=0;
    p.root.pitch=0.18*strain;
    p.pelvis.y+=3*strain;
    p.chest.y+=8*strain;
    p.head.y+=10*strain;
    p.head.pitch=0.14*strain;
    p.legFL.x=11; p.legFR.x=-11;
    p.legFL.y=33+4*strain; p.legFR.y=33+4*strain;
    p.legFL.z=17; p.legFR.z=17;
    p.legBL.y=Math.max(0,kick)*5.5*strain; p.legBR.y=Math.max(0,-kick)*5.5*strain;
    p.tail.lift=0.62;
  } else {
    const rightSide=sector===1 || sector===7;
    const upSide=sector===5 || sector===7;
    const dir=rightSide?1:-1;
    p.root.yaw=dir*1.16;
    p.root.roll=dir*(upSide?-20:20)*Math.PI/180*strain;
    p.pelvis.y+=(upSide?-3.5:5)*strain;
    p.chest.y+=(upSide?9:-2.5)*strain;
    p.legFL.x=7; p.legFR.x=-7;
    p.legFL.z=30; p.legFR.z=30;
    p.legFL.y=upSide?33:18; p.legFR.y=upSide?33:18;
    p.legBL.y=Math.max(0,kick)*7.5*strain; p.legBR.y=Math.max(0,-kick)*7.5*strain;
    p.legBL.z=-20-kick*6*strain; p.legBR.z=-20+kick*6*strain;
    p.tail.lift=0.58;
  }
  p.earL.pitch=-0.16*(1-strain)+0.06*strain; p.earR.pitch=p.earL.pitch;
  p.eyes.open=effort?0.24:1;
  p.eyes.happy=effort?0.64:0;
  p.mouth.open=effort?0.26:0;
  return p;
}
function iconFastPose(dir,u) {
  const p=CatClips.clips.run.pose(u,0);
  p.root.yaw=dir*1.45;
  p.root.roll=dir*-0.16;
  p.head.pitch=-0.10;
  p.earL.splay=0.48; p.earR.splay=0.48;
  p.earL.pitch=0.22; p.earR.pitch=0.22;
  p.eyes.open=1.14;
  p.eyes.happy=0;
  p.mouth.open=0.24;
  return p;
}
for(let s=0;s<8;s++) for(const eff of [0,1])
  life.push(['carry_'+s+'_'+eff,.72,u=>iconCarryPose(s,eff,u),true]);
for(const dir of [-1,1])
  life.push(['carryFast_'+dir,.38,u=>iconFastPose(dir,u),true]);
chunks.push(Buffer.from([life.length]));
for(const [name,seconds,sample,bat] of life) {
  chunks.push(Buffer.from([name.length]),Buffer.from(name),Buffer.from(Float32Array.of(seconds).buffer));
  action(Math.ceil(seconds*24)+1,sample,!bat);
}
fs.writeFileSync(process.argv[2],Buffer.concat(chunks));
if(process.argv[3]) fs.writeFileSync(process.argv[3],require('./export-feedback')());
