// Exercise the projected rig, controller and real pointer timing without
// changing the desktop cursor. Pass dist/web to check the packaged scripts.
const assert=require('node:assert/strict');
const path=require('node:path');
global.window=global;
const web=path.resolve(__dirname,'..',process.argv[2] || 'web');
for (const file of ['cat_lib','breeds','life','pursuit']) require(path.join(web,file+'.js'));
const project=CatRig.project;
let frames=0,contacts=0,escapes=0;

function setup(coat,s,hz,x,y,seed=73) {
  CatRig.coat=coat;
  const life=CatLife.create(()=>.5);
  const game=CatPursuit.create(()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296),life);
  game.configure(1280,800,s);
  const start=game.steerTarget(x,y);
  const ctrl=CatController.create({x:start.x,y:start.y,scale:s});
  ctrl.setBounds(1280,800);
  game.bindController(ctrl);
  life.configure(coat);
  let i=0;
  function frame(px=x,py=y,opaque=null,held=false,interrupt=false) {
    const now=1000*i++/hz;
    if (i===1 || x!==px || y!==py || held || interrupt) {
      x=px; y=py;
      const t=game.pointer(x,y,now,held,interrupt);
      if (t) ctrl.pointerMove(t.x,t.y,now);
    }
    const playing=game.task?.kind==='play';
    if (playing || game.task?.kind==='dodge') life.interrupt();
    const view=game.update(life.update(game.advance(1/hz,now),1/hz,false,1280,800,game.point),now,1280,800,false,opaque);
    if (game.retarget) {
      ctrl.pointerMove(game.retarget.x,game.retarget.y,now);
      game.retarget=null;
    }
    if (!playing && game.task?.kind==='play') ctrl.trigger('idle');
    assert.equal(view.hotspot.x,view.ball?.x ?? x);
    assert.equal(view.hotspot.y,view.ball?.y ?? y);
    assert(Number.isFinite(view.x+view.y+view.pose.root.yaw));
    frames++;
    return view;
  }
  return {game,frame,ctrl};
}

for (const coat of Object.keys(CatRig.COATS)) {
  for (const [s,hz] of [[.72,30],[.95,60],[1.25,120]]) {
    for (const fast of [false,true]) {
      const {game,frame}=setup(coat,s,hz,600,420);
      for (let i=0;i<2*hz;i++) frame();
      const rest=game.last,head=rest.nodes[0];
      const dx=rest.x+head.x*s-600,dy=rest.y+head.y*s-420;
      const steps=fast?1:Math.round(hz*.55);
      let seen=false,high=0,away=0;
      for (let i=1;i<=hz*2;i++) {
        const t=Math.min(1,i/steps);
        const v=frame(600+t*dx,420+t*dy);
        if (game.task?.kind==='dodge') {
          assert.equal(game.task.jump,fast,coat+' incorrect approach speed');
          seen=true;
          high=Math.max(high,v.pose.root.y);
          away=Math.max(away,Math.abs(v.x-v.hotspot.x)/s);
        }
      }
      assert(seen && away>50 && (fast?high>29:high<12),coat+' missing retreat');
      assert(!game.task,coat+' stuck after avoidance');
      escapes++;
    }
    const x=hz===60?810:470, y=430;
    const {game,frame}=setup(coat,s,hz,x,y);
    let travel=0,air=0,hits=0,rested=false;
    const stops=new Set();
    for (let i=0;i<36*hz;i++) {
      const v=frame();
      if (i<=10*hz) {
        assert(!v.ball && !game.task);
        for (const n of game.last.nodes)
          assert(Math.hypot((v.x-x)/s+n.x,(v.y-y)/s+n.y)>n.r+5,coat+' point under cat');
        continue;
      }
      assert(v.ball,coat+' stopped playing without physical input');
      const b=v.ball;
      if (game.task.pause) {
        assert.equal(b.x,game.task.a.x);
        assert.equal(b.y,game.task.a.y);
        if (game.task.pause.action.weight>.99) rested=true;
      }
      air=Math.max(air,(b.ground-b.y)/s);
      travel=Math.max(travel,Math.hypot(b.x-x,b.y-y)/s);
      const t=game.task.age-game.task.wait-.38;
      if (v.impact) {
        const m=CatRig.solve(v.pose);
        const d=[m.legFL,m.legFR].map(leg=>{
          const q=project(leg.toe);
          return Math.hypot((b.x-v.x)/s-q.x,(b.y-v.y)/s-q.y);
        });
        assert(Math.min(...d)<.001,coat+' missed swat');
        stops.add(Math.round(b.x)+','+Math.round(b.y));
        hits++; contacts++;
      }
      if (t>.15) assert((b.x-v.x)*game.task.dir>25*s,'cat ahead of moving ball');
    }
    assert(rested && hits>=8 && air>30 && travel>125 && stops.size>4 && game.task.kind==='play',
      coat+' missing idle break or resumed chase: '+[rested,hits,air,travel,stops.size]);
    game.pointer(x,y,36000,false,true);
    assert(!frame().ball,'raw motion at the same pixel must interrupt');
  }
}

// One uninterrupted idle session, with no tray commands and a fixed clock.
// Collect only clips that actually reach full weight in the live scheduler.
{
  const {game,frame}=setup('tuxedo',.95,30,640,400);
  const seen=new Set();
  const all=Object.keys(CatLife.duration);
  let previous;
  for (let i=0;i<250*30 && seen.size<all.length;i++) {
    frame();
    const a=game.task?.pause?.action || game.life.action;
    if (a && a!==previous && a.weight>.99) {
      assert(!seen.has(a.key),'idle repeated '+a.key+' before full rotation');
      seen.add(a.key);
      previous=a;
    }
  }
  assert.deepEqual(seen,new Set(all));
  assert(!frame(645,403,null,false,true).ball,'did not interrupt a rest between chases');
  console.log('PASS',seen.size,'automatic daily actions without tray input');
}

// Include reversals, all upward diagonals and the top edge. Project the whole
// silhouette along the path to catch the cursor chasing the cat.
for (const coat of Object.keys(CatRig.COATS)) {
  for (const dx of [-1,0,1]) {
    const {game,frame}=setup(coat,.95,60,640,710);
    for (let i=0;i<90;i++) frame();
    for (let i=0;i<156;i++) {
      const x=640+dx*i*3,y=710-i*4.5;
      const v=frame(x,y);
      if (i<55) continue;
      assert(!game.task,coat+' repeated evasion during pursuit');
      assert(v.y>y,coat+' running ahead of cursor');
      for (const n of game.last.nodes) {
        const along=((x-v.x-.95*n.x)*dx*3-(y-v.y-.95*n.y)*4.5)/Math.hypot(dx*3,4.5);
        assert(along>n.r,coat+' passes cursor while running up');
      }
    }
    for(let i=0;i<110;i++) {
      const v=frame(640+dx*465,13+i*5);
      if(i>48) assert(v.y<v.hotspot.y,coat+' ahead after reversal');
    }
  }
}

for (const [x,y] of [[0,0],[1279,799],[640,0],[0,400],[1279,0]]) {
  const {game,frame}=setup('ragdoll',1.25,30,x,y);
  let touched=false;
  for(let i=0;i<=13*30;i++) {
    const v=frame();
    if (v.ball) {
      assert(v.x>0 && v.x<1280 && v.y>0 && v.y<800,'cat off screen');
      if (!touched) {
        assert(v.ball.x===x && v.ball.y===y,'cursor moved before swat');
        if (v.impact) {
          const m=CatRig.solve(v.pose);
          const gap=[m.legFL,m.legFR].map(leg=>project(leg.toe))
            .map(p=>Math.hypot(v.x+p.x*v.scale-x,v.y+p.y*v.scale-y));
          assert(Math.min(...gap)<.001,'missed cursor at the edge');
          touched=true;
        }
      }
      assert(v.ball.x>=0 && v.ball.x<1280 && v.ball.y>=0 && v.ball.y<800);
    }
  }
  assert.equal(game.task.kind,'play');
  assert(touched);
  assert(!frame(x?x-1:1,y).ball,'move must interrupt play');
}
// Transparent gap and brief brush-past must not trigger a dodge.
{
  const {game,frame}=setup('black',.95,60,600,420);
  for (let i=0;i<120;i++) frame();
  const rest=game.last, head=rest.nodes[0];
  const hx=rest.x+head.x*.95, hy=rest.y+head.y*.95;
  for (let i=0;i<30;i++) {
    frame(hx,hy,()=>false);
    assert.notEqual(game.task?.kind,'dodge','dodged through transparent gap');
  }
}
{
  const {game,frame}=setup('black',.95,60,600,420);
  for (let i=0;i<120;i++) frame();
  const rest=game.last, head=rest.nodes[0];
  const hx=rest.x+head.x*.95, hy=rest.y+head.y*.95;
  frame(hx,hy,()=>true);
  for (let i=0;i<30;i++) {
    frame(600,420,()=>true);
    assert.notEqual(game.task?.kind,'dodge','dodged on 1-frame brush-past');
  }
}

// Protected clips must pin the cat at one screen position, then recover cleanly.
for (const trig of ['spinFall','purr360']) {
  const {game,frame,ctrl}=setup('black',.95,60,640,400);
  for (let i=0;i<60;i++) frame();
  const lock={x:game.last.x,y:game.last.y};
  ctrl.trigger(trig);
  let locked=0;
  for (let i=0;i<240;i++) {
    const px=i<120 ? 640+i*2 : 880;
    const v=frame(px,400);
    const prot=v.state===trig || v.pose.eyes.dizzy>.01 || v.pose.fx.stars>.01;
    if (prot) {
      locked++;
      assert(Math.hypot(v.x-lock.x,v.y-lock.y)<.001,trig+' drifted while protected');
    }
  }
  assert(locked>0 && !game.task,trig+' did not recover cleanly');
}

// Rolling must follow the moving mouse instead of staying pinned.
{
  const {frame,ctrl}=setup('black',.95,60,400,400);
  for (let i=0;i<40;i++) frame();
  const startX=frame().x;
  let rollFrames=0, maxMove=0;
  for (let i=0;i<60;i++) {
    if (i%6===0) ctrl.scroll(0,-120,(41+i)*1000/60);
    const v=frame(400+i*5,400);
    if (v.state==='roll') {
      rollFrames++;
      maxMove=Math.max(maxMove,v.x-startX);
    }
  }
  assert(rollFrames>0 && maxMove>120,'roll did not follow mouse: frames='+rollFrames+' move='+maxMove.toFixed(1));
}

// Real click sequence (LButtonDown held=true, then LButtonUp held=false 67ms later)
// must still land the striking toe directly on the clicked pixel across directions and edges.
function checkRealClick(label, btn, px0, py0, prep) {
  const {game,frame,ctrl}=setup('black',.95,60,px0,py0);
  const s=.95;
  let px=px0, py=py0, hitEvent=null;
  ctrl.on('hit', e=>{ hitEvent=e; });
  const step=(x=px,y=py,held=false)=>{ px=x; py=y; return frame(x,y,null,held); };
  prep(step);
  // OnButton: SendPointer(held=true) + press()
  step(px,py,true);
  const now=game.point.now;
  game.press(px,py,now,btn);
  let hitDist=Infinity;
  for (let i=0;i<45;i++) {
    hitEvent=null;
    const v=step(px,py,i<4);
    if (hitEvent) {
      const m=CatRig.solve(v.pose);
      const tL=project(m.legFL.toe), tR=project(m.legFR.toe);
      const toe=btn==='left'?tL : btn==='right'?tR : {x:(tL.x+tR.x)/2,y:(tL.y+tR.y)/2};
      hitDist=Math.hypot(v.x+toe.x*s-px,v.y+toe.y*s-py);
    }
  }
  assert(hitDist<1.5,label+' click missed hotspot: '+hitDist.toFixed(2));
}
checkRealClick('resting-left','left',640,400,step=>{ for (let i=0;i<90;i++) step(); });
checkRealClick('resting-right','right',640,400,step=>{ for (let i=0;i<90;i++) step(); });
checkRealClick('resting-both','both',640,400,step=>{ for (let i=0;i<90;i++) step(); });
checkRealClick('after-move-UP','left',640,650,step=>{ for (let i=0;i<30;i++) step(); for (let i=0;i<50;i++) step(640,650-i*6); for (let i=0;i<10;i++) step(); });
checkRealClick('after-move-DOWN','left',640,200,step=>{ for (let i=0;i<30;i++) step(); for (let i=0;i<50;i++) step(640,200+i*6); for (let i=0;i<10;i++) step(); });
checkRealClick('after-move-RIGHT','left',300,400,step=>{ for (let i=0;i<30;i++) step(); for (let i=0;i<50;i++) step(300+i*7,400); for (let i=0;i<10;i++) step(); });
checkRealClick('top-edge','left',640,20,step=>{ for (let i=0;i<90;i++) step(); });
checkRealClick('right-edge','left',1270,400,step=>{ for (let i=0;i<90;i++) step(); });

// Reproduce SendPointer -> press -> optional double-click meow -> release.
// A queued click must not steal a paw that's still in the air.
function checkBurst(coat,s,hz,period,span,buttons=['left','right']) {
  const {game,frame,ctrl}=setup(coat,s,hz,640,400);
  let hit,prev,prevHead,maxStep=0,maxHead=0,maxError=0;
  let lastLeft=-Infinity,next=0,x=640,peakL=0,peakR=0;
  const hits=[],presses=[];
  ctrl.on('hit',e=>{hit=e;});
  for (let i=-2*hz;i<3*hz;i++) {
    const now=(2*hz+i)*1000/hz;
    const down=i===next && i<2*hz;
    if (down) {
      const button=buttons[presses.length%buttons.length];
      next+=Array.isArray(period) ? period[presses.length%period.length] : period;
      presses.push({button,now});
      x=640+(button==='right'?span:0);
      const t=game.pointer(x,400,now,true);
      if(t) ctrl.pointerMove(t.x,t.y,now);
      game.press(x,400,now,button);
      if (button==='left') {
        if (now-lastLeft<320) {ctrl.meow(1);lastLeft=-Infinity;}
        else lastLeft=now;
      }
    } else if (game.held) {
      const t=game.pointer(x,400,now,false);
      if(t) ctrl.pointerMove(t.x,t.y,now);
    }
    hit=null;
    const v=frame(x,400,null,down);
    const m=CatRig.solve(v.pose),head=project(m.head);
    head.x+=v.x/s; head.y+=v.y/s;
    if (i>=hz*.2 && i<2*hz) {
      maxStep=Math.max(maxStep,Math.hypot(v.x-prev.x,v.y-prev.y)/s);
      maxHead=Math.max(maxHead,Math.hypot(head.x-prevHead.x,head.y-prevHead.y));
    }
    prev=v;prevHead=head;
    peakL=Math.max(peakL,v.pose.legFL.y);
    peakR=Math.max(peakR,v.pose.legFR.y);
    if (hit) {
      const press=presses[hits.length];
      assert.equal(hit.side,press?.button,'unexpected or out-of-order paw');
      assert(Math.abs(now-press.now-100)<=1000/hz+.01,'impact out of sync '+(now-press.now));
      assert((hit.side==='left'?peakL:peakR)>5,'missing lift between contacts');
      peakL=peakR=0;
      const tx=640+(hit.side==='right'?span:0);
      const toe=project((hit.side==='left'?m.legFL:m.legFR).toe);
      const error=Math.hypot(v.x+s*toe.x-tx,v.y+s*toe.y-400);
      maxError=Math.max(maxError,error);
      assert.equal(hit.x,tx,'hit target overwritten during wind-up');
      hits.push(hit.side);
    }
  }
  const label=[coat,hz,period,span].join('/');
  assert(!game.clickAt && !game.pendingClick && !game.pawing,'stale click '+label);
  assert.equal(hits.length,presses.length,label+' dropped a press');
  assert(maxError<1.5,label+' toe missed by '+maxError);
  if (!span) {
    assert(maxStep<.5,label+' body drift '+maxStep);
    assert(maxHead*hz<360,label+' head jerk '+maxHead);
  } else assert(maxStep*hz<300,label+' position jump '+maxStep);
  return maxError;
}
const bursts=[];
for (const coat of Object.keys(CatRig.COATS)) {
  for(const [s,hz] of [[.72,30],[.95,60],[1.25,120]]) {
    bursts.push(checkBurst(coat,s,hz,Math.round(hz*.1),0));
    bursts.push(checkBurst(coat,s,hz,Math.round(hz*.15),24));
  }
}
for (const hz of [30,60,120]) {
  for (const buttons of [['left'],['right'],['left','right']]) {
    bursts.push(checkBurst('orange',.95,hz,Math.max(2,hz/20),0,buttons));
    bursts.push(checkBurst('orange',.95,hz,[.1,.16,.08,.12,.09].map(t=>Math.round(t*hz)),0,buttons));
  }
}
console.log('PASS',bursts.length,'click bursts, worst toe error',Math.max(...bursts).toFixed(2),'DIP');

// Moving the pointer between button-down and contact cannot move this strike.
// On release, resume pursuit even if no further mouse packets arrive.
{
  const {game,frame,ctrl}=setup('black',.95,60,640,400);
  for (let i=0;i<120;i++) frame();
  let hit,landed=false,v;
  ctrl.on('hit',e=>{hit=e;});
  game.press(640,400,2000,'left');
  for (let i=0;i<90;i++) {
    v=frame(i<3?640:790,400);
    if (hit) {
      const toe=project(CatRig.solve(v.pose).legFL.toe);
      assert(Math.hypot(v.x+toe.x*.95-640,v.y+toe.y*.95-400)<1.5);
      landed=true;
      hit=null;
    }
  }
  assert(landed && v.x>710,'did not resume pursuit');
}

// Start moving during wind-up, while the toe is down, or just after recoil.
// Check the visible displacement as well as the controller's state.
let followCases=0;
for (const hz of [30,60,120]) {
  for (const delay of [.05,.21,.38]) {
    for (const [dx,dy] of [[1,0],[-1,0],[0,1],[0,-1]]) {
      for (const drag of [false,true]) {
        const {game,frame,ctrl}=setup('black',.95,hz,640,400);
        for (let i=0;i<2*hz;i++) frame();
        const down=game.pointer(640,400,2000,true);
        if (down) ctrl.pointerMove(down.x,down.y,2000);
        game.press(640,400,2000,dx ? 'left':'right');
        const start=Math.round(hz*delay);
        let origin,walkAt=Infinity,v;
        for (let i=0;i<=Math.round(.32*hz)+start;i++) {
          const n=i-start;
          const d=Math.max(0,n+1)*600/hz;
          v=frame(640+dx*d,400+dy*d,null,drag || i<start-1);
          if (n===0) origin=v;
          if (n>=0 && (v.state==='run' || v.state==='walk')) walkAt=Math.min(n,walkAt);
        }
        const label=[hz,delay,dx,dy,drag].join('/');
        assert(walkAt<=2,'still waiting for paw recovery '+label);
        assert((v.x-origin.x)*dx+(v.y-origin.y)*dy>35,'failed to follow '+label);
        assert(!game.pawing && !game.clickAt && !game.pendingClick,'stale strike '+label);
        followCases++;
      }
    }
  }
}
console.log('PASS',followCases,'click-to-move and drag transitions');

// Idle play must choose randomized 2D directions across all four quadrants.
{
  const quads=new Set(), seqs=[];
  let verticalShots=0;
  for (let run=0;run<12;run++) {
    const {game,frame}=setup('black',.95,60,640,400,73+run);
    const seq=[];
    let lastA=null;
    for (let i=0;i<24*60;i++) {
      const v=frame();
      if (v.impact && game.task) {
        if (lastA) {
          const dx=game.task.a.x-lastA.x, dy=game.task.a.y-lastA.y;
          quads.add((dx>=0?'R':'L')+(dy>=0?'D':'U'));
          if (Math.abs(dy)>Math.abs(dx)) verticalShots++;
        }
        lastA={...game.task.a};
        seq.push(Math.round(game.task.b.x)+','+Math.round(game.task.b.y));
      }
    }
    seqs.push(seq.join('|'));
  }
  assert.equal(quads.size,4,'play directions missing quadrants: '+[...quads].join(','));
  assert(verticalShots>0,'play directions never moved predominantly vertically');
  assert(new Set(seqs).size>1,'play directions were deterministic');
}

// Anti-skating and anti-flicker checks across realistic mouse trajectories.
const motionCases=[
  ['move-right-stop', i=>i<60 ? {x:400+i*6,y:400} : {x:760,y:400}],
  ['zigzag-horiz',    i=>({x:640+180*Math.sin(i*.09),y:400})],
  ['small-circle',    i=>({x:640+60*Math.cos(i*.08),y:400+60*Math.sin(i*.08)})],
  ['slow-wander',     i=>({x:640+80*Math.sin(i*.04),y:400+50*Math.cos(i*.03)})],
  ['jitter-in-place', i=>({x:640+15*Math.sin(i*.5),y:400+15*Math.cos(i*.7)})],
  ['move-up-stop',    i=>i<60 ? {x:640,y:600-i*5} : {x:640,y:300}],
  ['slow-approach',   i=>i<90 ? {x:600,y:420} : {x:600+Math.min(1,(i-90)/33)*21,y:420-Math.min(1,(i-90)/33)*81}],
];
const legKeys=['legFL','legFR','legBL','legBR'];
for (const [name,fn] of motionCases) {
  const s=.95, p0=fn(0);
  const {frame}=setup('black',s,60,p0.x,p0.y);
  let prev=null, totalSlip=0, maxHeadJump=0, yawSnaps=0;
  for (let i=0;i<360;i++) {
    const pt=fn(i);
    const v=frame(pt.x,pt.y);
    const m=CatRig.solve(v.pose);
    const paws={};
    for (const k of legKeys) {
      const p=project(m[k].paw);
      paws[k]={x:v.x+p.x*s,y:v.y+p.y*s,up:m[k].floor.y>.8};
    }
    const hd=project(m.head);
    const head={x:v.x+hd.x*s,y:v.y+hd.y*s};
    if (prev) {
      maxHeadJump=Math.max(maxHeadJump,Math.hypot(head.x-prev.head.x,head.y-prev.head.y));
      const dyaw=Math.abs(Math.atan2(Math.sin(v.pose.root.yaw-prev.yaw),Math.cos(v.pose.root.yaw-prev.yaw)));
      if (dyaw>.35) yawSnaps++;
      for (const k of legKeys) {
        if (!paws[k].up && !prev.paws[k].up)
          totalSlip+=Math.hypot(paws[k].x-prev.paws[k].x,paws[k].y-prev.paws[k].y);
      }
    }
    prev={paws,head,yaw:v.pose.root.yaw};
  }
  assert.equal(yawSnaps,0,name+' yaw snaps: '+yawSnaps);
  assert(totalSlip<360,name+' grounded paw slip too high: '+totalSlip.toFixed(1));
  assert(maxHeadJump<30,name+' head jump too high: '+maxHeadJump.toFixed(1));
}

// White-box real-world interaction regressions:
// T1: fast jump across screen after a pause must reach the new target.
{
  const {frame}=setup('black',.95,60,300,400);
  for (let i=0;i<90;i++) frame();
  let v;
  for (let i=0;i<120;i++) v=frame(900,400);
  assert(Math.hypot(v.x-900,v.y-400)<100,'T1 cat stranded after fast jump');
}
// T3: move up then slowly down must not leave the cat walking ahead below cursor.
{
  const {frame}=setup('black',.95,60,640,650);
  for (let i=0;i<60;i++) frame();
  for (let i=0;i<60;i++) frame(640,650-i*6);
  let py=296, aheadFrames=0;
  for (let i=0;i<120;i++) {
    if (i%3===0) py+=4;
    const v=frame(640,py);
    if (i>40 && v.y>py) aheadFrames++;
  }
  assert.equal(aheadFrames,0,'T3 cat stayed ahead during slow downward reading');
}
// T15: drag down after moving up must update trailing offset.
{
  const {frame}=setup('black',.95,60,640,600);
  for (let i=0;i<40;i++) frame();
  for (let i=0;i<40;i++) frame(640,600-i*6);
  let aheadDuringDrag=0;
  for (let i=0;i<60;i++) {
    const py=366+i*5.5;
    const v=frame(640,py,null,true);
    if (i>20 && v.y>py) aheadDuringDrag++;
  }
  assert.equal(aheadDuringDrag,0,'T15 cat stayed ahead while dragging down');
}
// T16a: resting near the right edge (scrollbar) must not hit clamp wall.
{
  const {frame}=setup('black',.95,60,1060,400);
  for (let i=0;i<40;i++) frame();
  for (let i=0;i<30;i++) frame(1060+i*7,400);
  let clampHits=0;
  for (let i=0;i<90;i++) {
    const v=frame(1263,400);
    if (Math.abs(v.x-(1280-38*.95))<.5) clampHits++;
  }
  assert.equal(clampHits,0,'T16a cat collided with right clamp wall');
}
// T11: interrupting idle play far from start must not boomerang or snap yaw.
{
  const {frame}=setup('black',.95,60,400,400);
  for (let i=0;i<30;i++) frame();
  let farBall=null;
  for (let i=0;i<25*60;i++) {
    const v=frame();
    if (v.ball && Math.hypot(v.ball.x-400,v.ball.y-400)>180) { farBall=v.ball; break; }
  }
  assert(farBall,'T11 ball did not move far from start');
  let prev=frame(farBall.x+5,farBall.y,null,false,true), maxD=0, yawSnaps=0;
  for (let i=0;i<90;i++) {
    const v=frame(farBall.x+5,farBall.y);
    maxD=Math.max(maxD,Math.hypot(v.x-farBall.x,v.y-farBall.y));
    const dyaw=Math.abs(Math.atan2(Math.sin(v.pose.root.yaw-prev.pose.root.yaw),Math.cos(v.pose.root.yaw-prev.pose.root.yaw)));
    if (dyaw>.35) yawSnaps++;
    prev=v;
  }
  assert.equal(yawSnaps,0,'T11 yaw snap on play interrupt');
  assert(maxD<180,'T11 boomerang on play interrupt: '+maxD.toFixed(1));
}
// T9: moving far away during spinFall must carry the cat to the cursor afterward.
{
  const {frame,ctrl}=setup('black',.95,60,300,400);
  for (let i=0;i<60;i++) frame();
  ctrl.trigger('spinFall');
  for (let i=0;i<30;i++) frame(300+i*10,400);
  let v;
  for (let i=0;i<300;i++) v=frame(800,400);
  assert(Math.hypot(v.x-800,v.y-400)<100,'T9 cat left behind after spinFall');
}

console.log('PASS',frames,'frames,',escapes,'retreats and jumps,',contacts,'paw contacts, edge play and interruption');
