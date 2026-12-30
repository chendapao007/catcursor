'use strict';

// Coordinates here are display DIPs. Only the host moves the cursor, once
// the corresponding sprite has been presented and hardware input is idle.
window.CatPursuit = (() => {
  const clamp = (x, lo=0, hi=1) => Math.max(lo, Math.min(hi, x));
  const mix = (a,b,t) => a + (b-a)*t;
  const smooth = (x,a=0,b=1) => {
    const u=clamp((x-a)/(b-a));
    return u*u*(3-2*u);
  };
  const clip = (name,t) => CatClips.clips[name].pose(t);
  const blend = CatPose.lerp;
  const wrap = a => Math.atan2(Math.sin(a),Math.cos(a));
  const floor = CatRig.project({x:0,y:0,z:1}).y;
  const distance = (a,b) => Math.hypot(a.x-b.x,a.y-b.y);
  const clickTimeoutMs=650, impactDelayMs=100;
  const frontLegs={left:['legFL'],right:['legFR'],both:['legFL','legFR']};

  // Correct the striking foot in the ground plane. Moving the whole sprite
  // by the raised toe's error would make the supporting feet jump as well.
  function plantToe(view,target,weight) {
    const {pose,scale}=view;
    const legs=frontLegs[target.button];
    const x=(target.x-view.x)/scale, y=(target.y-view.y)/scale;
    const c=Math.cos(pose.root.yaw), s=Math.sin(pose.root.yaw);
    const p={...pose};
    // A fast follow-up can still carry lift from the previous pose blend.
    // Settle the foot before solving its ground position.
    for (const key of legs) p[key]={...pose[key],y:0,curl:0};
    // Re-project for breed proportions. The toe turns outward on either
    // side of x=0, so centre it if correction keeps crossing that boundary.
    for (let i=0;i<3;i++) {
      const m=CatRig.solve(p);
      let dx=x, dy=y;
      for (const key of legs) {
        const toe=CatRig.project(m[key].toe);
        dx-=toe.x/legs.length;
        dy-=toe.y/legs.length;
      }
      if (Math.hypot(dx,dy)<.08) break;
      const dz=dy/floor, ex=c*dx-s*dz, ez=s*dx+c*dz;
      for (const key of legs) {
        const leg=p[key];
        leg.x=i===2 && leg.x*(leg.x+ex)<0 ? 0 : leg.x+ex;
        leg.z+=ez;
      }
    }
    for (const key of legs) {
      const leg=pose[key], dx=p[key].x-leg.x, dz=p[key].z-leg.z;
      // Bound the final reach, not the distance from a lifted paw.
      const k=weight*Math.min(1,56/Math.max(1,Math.hypot(p[key].x,p[key].z)));
      if (k<1) p[key].x=leg.x+k*dx;
      p[key].z=leg.z+k*dz;
      p[key].y=leg.y*(1-weight);
      p[key].curl=leg.curl*(1-weight);
    }
    return {...view,pose:p};
  }

  // Sample the actual projected skeleton, including daily actions and coat
  // proportions. A bounding box would trigger jumps in the air beside an ear.
  function silhouette(pose) {
    const m=CatRig.solve(pose), nodes=[];
    function add(point,r) {
      const {x,y}=CatRig.project(point);
      nodes.push({x,y,r});
    }
    add(m.head,CatRig.DIM.skull[0]*.86);
    add(m.chest,17);
    add(m.pelvis,17);
    for (const ear of [m.earL,m.earR]) {
      add(ear.base,8);
      add(ear.tip,4);
    }
    for (const leg of [m.legFL,m.legFR,m.legBL,m.legBR]) {
      add(leg.knee,6);
      add(leg.paw,6);
      add(leg.toe,5);
    }
    for (const p of m.tail) add(p,CatRig.DIM.tailR0);
    return nodes;
  }

  function gap(frame,point) {
    const x=(point.x-frame.x)/frame.scale, y=(point.y-frame.y)/frame.scale;
    let d=Infinity;
    for (const n of frame.nodes) d=Math.min(d,Math.hypot(x-n.x,y-n.y)-n.r);
    return d;
  }

  // Use the run cycle for long distances. For a sidestep the walk solver
  // plants individual paws in the ground plane, including during the turn.
  function travel(a,b,t,run=false,arc=0,fixedCycles=null) {
    const s=a.scale, dx=(b.x-a.x)/s, dz=(b.y-a.y)/(s*floor);
    const length=Math.hypot(dx,dz);
    const yaw=a.pose.root.yaw, end=b.pose.root.yaw;
    const facing=length>1 ? Math.atan2(dx,dz) : end;
    let p, u=smooth(t);
    if (run) {
      p=clip('run',(u*length/82)%1);
      p.root.yaw=facing;
    } else {
      const cycles=fixedCycles ?? Math.max(1,Math.hypot(length,2*arc/floor)/38);
      p=CatLife.walkPath(t,cycles,v=>({
        x:dx*v, z:dz*v-arc*Math.sin(Math.PI*v)/floor, yaw:yaw+wrap(end-yaw)*smooth(v)
      }));
      u=dx ? p.root.x/dx : dz ? p.root.z/dz : u;
      p.root.x=p.root.z=0;
    }
    const pose=blend(blend(a.pose,p,smooth(t,0,.23)),b.pose,smooth(t,.72,1));
    return {x:mix(a.x,b.x,u),y:mix(a.y,b.y,u)-s*arc*Math.sin(Math.PI*u),scale:s,pose};
  }

  function leap(a,b,t) {
    const u=clamp((t-.14)/.62), air=4*u*(1-u);
    const load=Math.sin(Math.PI*clamp(t/.2));
    const land=Math.sin(Math.PI*clamp((t-.76)/.24));
    const stride=clip('run',.14+.52*u);
    stride.root.yaw=Math.atan2(b.x-a.x,(b.y-a.y)/floor);
    const p=blend(blend(a.pose,stride,smooth(t,.02,.33)),b.pose,smooth(t,.53,.87));
    p.root.y+=33*air;
    p.shadow.scale*=1-.35*air;
    p.head.y-=9*(load+land);
    p.chest.y-=7*(load+land);
    p.pelvis.y-=4*(load+land);
    p.earL.splay+=.38*air;
    p.earR.splay+=.38*air;
    p.eyes.open=1-.65*land;
    for (const k of ['legFL','legFR','legBL','legBR']) p[k].y+=7*air;
    return {x:mix(a.x,b.x,u),y:mix(a.y,b.y,u),scale:a.scale,pose:p};
  }

  // Plant the far paw, wind up the near paw and let the ball leave at contact.
  function batPose(dir,t,high) {
    const p=clip('idle',0);
    const lift=smooth(t,0,.48)*(1-smooth(t,.5,1));
    const reach=smooth(t,.48,1);
    const rise=high*smooth(t,0,.78);
    p.root.yaw=dir*1.25;
    p.root.pitch=-.52*rise;
    p.head.y-=10+5*lift+11*rise;
    p.head.z-=15*rise;
    p.head.yaw=-dir*.45;
    p.head.pitch+=.35-.65*rise;
    p.chest.y+=12*rise-6;
    p.eyes.lookY=.85-1.65*high;
    p.eyes.lookX=dir*.5;
    const leg=dir>0?p.legFR:p.legFL;
    leg.z+=24*reach-6*lift+8*rise;
    leg.y+=18*lift+62*rise;
    leg.curl=.75*lift;
    p.tail.curlUp+=.35*lift;
    return p;
  }

  // Solve the strike before the approach. The supporting feet stay fixed
  // through the wind-up; every coat places the active toe on the actual dot.
  function strikeAt(target,dir,s) {
    const high=1-smooth(target.y/s,12,92);
    const pose=batPose(dir,1,high);
    const m=CatRig.solve(pose);
    const toe=CatRig.project((dir>0 ? m.legFR : m.legFL).toe);
    const hit={x:target.x-toe.x*s,y:target.y-toe.y*s,scale:s,pose};
    return {hit,ready:{...hit,pose:batPose(dir,0,high)},high,dir};
  }

  function flight(a,b,time,s) {
    const t=clamp(time/.96), u=1-(1-t)**2;
    // Successively shorter hops, then a rolling stop.
    const bounce=(start,end,h)=>{
      const v=clamp((t-start)/(end-start));
      return h*4*v*(1-v);
    };
    const h=Math.min(1,Math.max(0,Math.min(a.y,b.y)/s-9)/34)*
      (bounce(0,.48,34)+bounce(.48,.74,12)+bounce(.74,.89,4));
    const x=mix(a.x,b.x,u), ground=mix(a.y,b.y,u);
    return {x,y:ground-h*s,ground};
  }

  // Leave the cursor plane unobstructed. Only its moving shadow belongs in
  // the sprite. A second painted target can lag the native dot by a frame.
  function drawShadow(g,ball,s) {
    if (!ball || ball.ground<=ball.y) return;
    g.save();
    g.fillStyle='rgba(56,30,18,.16)';
    g.beginPath();
    g.ellipse(ball.x,ball.ground,5*s,1.7*s,0,0,Math.PI*2);
    g.fill();
    g.restore();
  }

  class Pursuit {
    constructor(random,life) {
      this.random=random;
      this.life=life;
      this.w=Infinity; this.h=Infinity; this.scale=.95;
      this.reset();
    }
    reset() {
      this.point=this.last=this.task=this.contact=this.lock=this.swat=null;
      this.held=false;
      this.frameTime=null;
      this.ready=0;
      this.since=Infinity;
      this.motion=0;
      this.armed=true;
      this.vx=0;
      this.vy=0;
      this.ox=0;
      this.oy=-32;
      this.resting=true;
      this.retarget=null;
      this.clickAt=this.recover=null;
      this.clickQueue=[];
      this.pawing=false;
    }

    configure(w,h,scale) {
      if (w>0) this.w=w;
      if (h>0) this.h=h;
      if (scale>0) this.scale=scale;
    }

    input(now,keepClicks=false) {
      this.since=now;
      this.task=this.contact=null;
      this.motion=0;
      this.armed=false;
      this.vx=this.vy=0;
      this.retarget=null;
      this.clickAt=null;
      if (!keepClicks) this.clickQueue.length=0;
    }

    bindController(ctrl) {
      this.ctrl=ctrl;
      ctrl.on('hit',e=>{
        if (this.clickAt?.button===e.side) this.clickAt.hit=true;
      });
    }

    get pendingClick() {
      return this.clickQueue[this.clickQueue.length-1];
    }

    press(x,y,now,button='left') {
      if (!Object.hasOwn(frontLegs,button)) button='left';
      const previous=this.pendingClick || this.clickAt;
      const click={x,y,button,pressed:now,interval:previous ? now-previous.pressed : Infinity};
      // The controller queues only button names. Keep each target and its
      // timing here until the preceding toe has actually touched down.
      if (this.clickAt && !this.clickAt.hit && now-this.clickAt.at<clickTimeoutMs) {
        this.clickQueue.push(click);
        return;
      }
      this.clickQueue.length=0;
      this.startClick(click,now);
    }

    advance(dt,now) {
      const click=this.clickAt;
      if (!click || click.hit) return this.ctrl.update(dt,now);
      // Shorten only the wind-up. Gait, gestures and the final recoil keep
      // their own clocks. Clip definitions are shared by all controllers.
      const {pawLeft,pawRight,pawBoth}=CatClips.clips;
      const left=pawLeft.duration,right=pawRight.duration,both=pawBoth.duration;
      // Aim for the same press-to-impact delay at any tempo. The first
      // chained frame switches paws at phase .1, contact is at phase .4.
      const switching=click.chained && click.phase==null;
      const remaining=Math.max(1,Math.round((click.pressed+impactDelayMs-now)/(1000*dt))+1);
      const phase=click.phase ?? 0;
      const step=Math.max(.01,(.41-phase)/remaining);
      // Advance past the controller's .08 recovery gate on the switch.
      const duration=switching ? dt*12 : dt/step;
      try {
        pawLeft.duration=pawRight.duration=pawBoth.duration=duration;
        const view=this.ctrl.update(dt,now);
        if (view.state.startsWith('paw')) click.phase=switching ? .1 : phase+step;
        return view;
      } finally {
        pawLeft.duration=left;
        pawRight.duration=right;
        pawBoth.duration=both;
      }
    }

    startClick(click,now) {
      if (this.clickAt && distance(this.clickAt,click)>60*this.scale) this.swat=null;
      if (this.swat) this.swat.chained=true;
      this.input(now,true);
      this.recover=null;
      this.clickAt={...click,at:now,chained:this.pawing};
      // Clear the controller's shake history: these are discrete targets,
      // not samples of a continuous pointer gesture.
      this.ctrl.pointerLeave();
      this.ctrl.press(click.button,click.x,click.y,now);
    }

    leavingClick() {
      const target=this.pendingClick || this.clickAt;
      if (!target || !this.point || distance(this.point,target)<=4*this.scale) return false;
      // The host sends a pointer sample before each press. Check once per
      // frame, after the matching button and its new target have arrived.
      // A single released sample can finish the tap, never the full recoil.
      return this.held || target.moving || this.clickAt.hit;
    }

    resumePursuit(now) {
      // Drop both the current swing and any queued strike at the old point.
      this.ctrl.trigger('idle');
      this.ctrl.pointerLeave();
      this.clickAt=this.swat=null;
      this.clickQueue.length=0;
      this.pawing=false;
      this.retarget=this.steerTarget(this.point.x,this.point.y);
      this.recover={at:now};
    }

    strike(view,now) {
      const click=this.clickAt;
      if (click?.hit) click.landed ??= now;
      const age=click?.hit ? now-click.landed : -1;
      // Ease in only once per series. A new button must not restart the
      // transition from the pursuit offset or pin the raised paw to the dot.
      this.swat ??= {at:now,from:this.last || view};
      const t=click?.hit ? 1 : smooth(now-this.swat.at,0,impactDelayMs);
      const from=this.swat.from;
      // The toe centre sits above the floor even with the foot planted.
      const out={...view,x:mix(from.x,view.x,t),y:mix(from.y,view.y+5*view.scale,t)};
      if (this.swat.chained && this.last) {
        // Let the torso follow the rhythm more slowly than the striking feet.
        const a=1-Math.exp(-(now-this.swat.time)/60);
        const {head,chest,pelvis}=blend(this.last.pose,view.pose,a);
        const yaw=this.last.pose.root.yaw;
        const root={...view.pose.root,yaw:yaw+wrap(view.pose.root.yaw-yaw)*a};
        out.pose={...view.pose,head,chest,pelvis,root};
        if (age<0 && click && click.interval<200) {
          // Short taps have a smaller arc. Preserve a visible lift even
          // when there's just one rendered frame between two impacts.
          const earliest=now+Math.max(1,now-this.swat.time);
          const span=Math.max(earliest,click.pressed+impactDelayMs)-click.at;
          const u=clamp((now-click.at)/span);
          const lift=4*u*(1-u);
          const size=clamp(click.interval/230,.32,.85);
          const planted=plantToe(out,click,1-size);
          for (const key of frontLegs[click.button]) {
            const leg=planted.pose[key];
            leg.y=mix(leg.y,44*size*lift,.8);
            out.pose[key]=leg;
          }
        }
      }
      this.swat.time=now;
      if (age===0) {
        // Don't replay stale clicks after a suspended window or dropped frames.
        while (this.clickQueue.length && now-this.clickQueue[0].pressed>250) this.clickQueue.shift();
        if (this.clickQueue.length) this.startClick(this.clickQueue.shift(),now);
      }
      return age>=0 && age<90 ? plantToe(out,click,1-smooth(age,25,90)) : out;
    }

    steerTarget(x,y) {
      const s=this.scale;
      return {
        x: clamp(x+this.ox*s,42*s,this.w-68*s),
        y: clamp(y+this.oy*s,102*s,this.h-22*s)
      };
    }

    updateOffset(dx,dy,ms,s) {
      const keep=Math.exp(-ms/130);
      this.vx=this.vx*keep+dx;
      this.vy=this.vy*keep+dy;
      const len=Math.hypot(this.vx,this.vy);
      if (len>4*s) {
        const ux=this.vx/len, uy=this.vy/len;
        const up=Math.max(0,-uy);
        const lead=14+76*up;
        const tx=-ux*lead, ty=-uy*lead-14*(1-up);
        const a=1-Math.exp(-ms/85);
        this.ox+=(tx-this.ox)*a;
        this.oy+=(ty-this.oy)*a;
      }
    }

    pointer(x,y,now,held=false,interrupt=false) {
      const old=this.point;
      if (!interrupt && old && x===old.x && y===old.y && held===this.held) return null;
      this.point={x,y,now};
      this.held=held;
      this.since=now;
      const ms=old ? clamp(now-old.now,4,50) : 16;
      const dx=old ? x-old.x : 0, dy=old ? y-old.y : 0;
      const s=this.last ? this.last.scale : this.scale;
      const step=Math.hypot(dx,dy);
      if (this.pawing || (this.clickAt && now-this.clickAt.at<clickTimeoutMs)) {
        if (step>0) {
          this.updateOffset(dx,dy,ms,s);
          const target=this.pendingClick || this.clickAt;
          if (target && distance(old,target)>4*s) target.moving=true;
        }
        if (!this.clickAt && step>0) return this.steerTarget(x,y);
        return null;
      }
      if (this.lock) {
        if (old) this.updateOffset(dx,dy,ms,s);
        return this.steerTarget(x,y);
      }
      if (held || interrupt || this.task?.kind==='play') {
        const returnFromPlay=!held && this.task?.kind==='play';
        this.input(now);
        if (old && held) this.updateOffset(dx,dy,ms,s);
        if (returnFromPlay) this.home(now);
        return this.steerTarget(x,y);
      }
      if (!old || !this.last) return this.steerTarget(x,y);
      const speed=1000*step/(Math.max(8,ms)*s);
      this.point.speed=speed;
      this.motion=this.motion*Math.exp(-ms/72)+step/s;
      if (this.task) {
        this.updateOffset(dx,dy,ms,s);
        return this.steerTarget(x,y);
      }
      if (this.resting && !this.recover) {
        const toCatX=this.last.x-x, toCatY=(this.last.y-30*s)-y;
        const catDist=Math.hypot(toCatX,toCatY);
        const cos=step>0 && catDist>0 ? (dx*toCatX+dy*toCatY)/(step*catDist) : 0;
        const approaching=catDist/s<115 && cos>0.8;
        const inside=gap(this.last,this.point)<2;
        if (this.motion<10 || approaching || inside) return null;
      }
      this.updateOffset(dx,dy,ms,s);
      return this.steerTarget(x,y);
    }

    home(now) {
      this.task={kind:'home',from:this.last,at:now};
    }

    // Only the silhouette in the displayed frame can start a reaction.
    // Pause to notice contact. Crossing a transparent gap or brushing past
    // before that interval expires should not produce a dodge.
    notice(now,opaque) {
      const q=this.point, last=this.last;
      if (!q || !last || this.held || this.task || this.lock || !this.resting) return false;
      const d=gap(last,q);
      if (d>5) this.armed=true;
      const inside=d < -1 && (!opaque || opaque(q.x,q.y));
      if (!inside || !this.armed || now<this.ready) {
        this.contact=null;
        return false;
      }
      if (!this.contact) {
        if (now-q.now>65 || !q.speed) return false;
        this.contact={at:now,jump:q.speed>650};
      }
      if (now-this.contact.at < (this.contact.jump ? 65 : 145)) return true;
      this.task={kind:'dodge',from:last,at:now,point:q,jump:this.contact.jump};
      this.contact=null;
      this.armed=false;
      this.ready=now+950;
      return false;
    }

    dodge(task,t,w,h) {
      const a=task.from, s=a.scale, q=this.point;
      if (!task.to) {
        let dir=Math.sign(a.x-q.x) || (q.x<w/2?1:-1);
        const step=(task.jump || q.y<115*s ? 100 : 78)*s;
        if (q.x+dir*step<40*s || q.x+dir*step>w-40*s) dir=-dir;
        const pose=clip('idle',0);
        pose.root.yaw=-dir*1.1;
        task.step=dir*step;
        task.to={x:clamp(q.x+task.step,38*s,w-38*s),y:clamp(Math.max(a.y,q.y-25*s),90*s,h-17*s),scale:s,pose};
        const dx=(task.to.x-a.x)/s, dz=(task.to.y-a.y)/(s*floor);
        task.cycles=Math.max(1,Math.hypot(dx,dz)/38);
        this.ox=clamp((task.to.x-q.x)/s,-95,95);
        this.oy=clamp((task.to.y-q.y)/s,-60,60);
        this.retarget={
          x:clamp(task.to.x-dir*28*s,42*s,w-68*s),
          y:clamp(task.to.y+10*s,102*s,h-22*s)
        };
      }
      return task.jump ? leap(a,task.to,t) : travel(a,task.to,1-(1-t)**2,false,0,task.cycles);
    }

    startPlay(now,w,h) {
      const s=this.last.scale, q=this.point;
      const dir=q.x<w*.25?1 : q.x>w*.75?-1 : (this.random()<.5?1:-1);
      const pad=Math.min(113*s,w*.23);
      const a={x:q.x,y:q.y};
      this.task={kind:'play',at:now,from:this.last,q,a,dir,s,w,h,pad,
        tick:now,age:0,number:0};
      this.aim(this.task);
      // Go around the stationary cursor, never move it into reach.
      if (this.last.y>q.y-12*s || q.y<122*s) {
        const pose=clip('idle',0);
        let side=Math.sign(this.last.x-q.x) || dir;
        if (q.x+side*84*s<42*s || q.x+side*84*s>w-42*s) side=dir;
        pose.root.yaw=-side;
        const beside={x:q.x+side*84*s,y:this.last.y,scale:s,pose};
        const ready={...beside,y:this.task.strike.ready.y};
        this.task.route={beside,ready};
        this.task.wait=2.04;
      }
    }

    // Choose the next shot in a random 2D direction, staying inside screen bounds.
    aim(task) {
      const {number:i,a,w,h,s,pad}=task;
      const rng=this.random;
      const topY=140*s, botY=h-23*s;
      let best=null;
      for (let tries=0;tries<16;tries++) {
        const angle=rng()*Math.PI*2;
        const len=(105+rng()*85)*s;
        const bx=clamp(a.x+Math.cos(angle)*len,pad,w-pad);
        const by=clamp(a.y+Math.sin(angle)*len,topY,botY);
        const d=Math.hypot(bx-a.x,by-a.y);
        if (!best || d>best.d) best={x:bx,y:by,d};
        if (d>=95*s) break;
      }
      task.b={x:best.x,y:best.y};
      const dx=task.b.x-a.x;
      const old=task.dir;
      const dir=Math.abs(dx)>6*s ? Math.sign(dx) : (old || (rng()<.5?1:-1));
      task.dir=dir;
      const facing=(a.x-dir*90*s<0 || a.x-dir*90*s>w) ? -dir : dir;
      task.strike=strikeAt(a,facing,s);
      task.catch=strikeAt(task.b,dir,s).ready;
      task.turn=i>0 && (old!==dir || distance(task.from,task.strike.ready)>25*s);
      task.wait=i===0 ? .72 : (task.turn ? .83 : .18)+(rng()<.28 ? .45+.55*rng() : .08*rng());
      task.chase=.92+.22*clamp((best.d/s-95)/95);
      task.contacted=false;
    }

    // Pause at the last landing spot. Take a short step back to make
    // space for a complete daily action and return before the next strike.
    rest(task,dt) {
      const {pause,a,from,w,h}=task;
      const {action,seat}=pause;
      pause.time+=dt;
      const t=pause.time, step=.55;
      let cat;
      if (t<step) cat=travel(from,seat,t/step);
      else if (t<step+action.length) {
        this.life.animate(action,dt,seat,w,h);
        cat={...seat,pose:blend(seat.pose,action.pose,action.weight)};
      } else {
        const u=clamp((t-step-action.length)/step);
        cat=travel(seat,from,u);
        if (u===1) task.pause=null;
      }
      return {...cat,ball:{...a,ground:a.y}};
    }

    play(task,now) {
      const dt=clamp((now-task.tick)/1000,0,.06);
      task.tick=now;
      if (task.pause) return this.rest(task,dt);
      task.age+=dt;
      const {a,b,dir,from,s,wait,age,number}=task;
      const strike=wait+.38;
      const aim=task.strike;
      if (age<strike) {
        const first=aim.ready;
        const route=!number && task.route;
        let cat;
        if (age>=wait) cat={...first,pose:batPose(aim.dir,(age-wait)/.38,aim.high)};
        else if (route) {
          if (age<.62) cat=travel(from,route.beside,age/.62);
          else if (age<1.32) cat=travel(route.beside,route.ready,(age-.62)/.7,true);
          else cat=travel(route.ready,first,(age-1.32)/.72,false,10);
        }
        else if (!number) cat=travel(from,first,age/wait,distance(from,first)>70*s);
        else if (task.turn) {
          const v=clamp(age/.83);
          cat=travel(from,first,v,false,18);
        } else cat={...first,pose:batPose(aim.dir,0,aim.high)};
        if (number && age<wait) {
          cat.pose.head.y+=2*Math.sin(age*8);
          cat.pose.tail.curlSide+=.32*Math.sin(age*8);
        }
        return {...cat,ball:{...a,ground:a.y}};
      }
      // Sample the exact impact even if a slow frame skipped past its phase.
      if (!task.contacted) {
        task.contacted=true;
        task.age=strike;
        return {...aim.hit,ball:{...a,ground:a.y},impact:true};
      }
      const time=Math.max(0,age-strike-.04);
      const ball=flight(a,b,time,s);
      const u=clamp((time-.14)/task.chase);
      const cat=travel(aim.hit,task.catch,u,true);
      if (u===1) {
        task.from=task.catch;
        task.a=b;
        task.age=0;
        task.number++;
        if (this.life && task.number%5===0) {
          const pose=clip('idle',0);
          pose.root.yaw=dir*.55;
          const seat={x:task.catch.x-dir*18*s,y:task.catch.y-24*s,scale:s,hotspot:b,pose};
          task.pause={seat,time:0,action:this.life.newAction(this.life.choose(),dir)};
        }
        this.aim(task);
      }
      return {...cat,ball};
    }

    update(view,now,w,h,blocked=false,opaque=null) {
      this.configure(w,h,view.scale);
      this.frameTime=now;
      if (blocked) {
        this.input(now);
        this.last=this.lock=this.swat=null;
        return view;
      }
      const {state,pose,scale}=view;
      const dizzy=state==='spinFall' || pose.eyes.dizzy>.01 || pose.fx.stars>.01;
      const protectedClip=dizzy || state==='purr360';
      const paw=state==='pawLeft' || state==='pawRight' || state==='pawBoth';
      this.pawing=paw;
      this.resting=['idle','sit','sleep','lieDown'].includes(state);
      let out;
      if (protectedClip) {
        // Pin the whole fall, stars and get-up at one screen position. No
        // controller motion, pending retreat or toy may overwrite this clip.
        this.lock ??= {x:this.last?.x ?? view.x,y:this.last?.y ?? view.y,kind:dizzy?'spinFall':state};
        this.swat=null;
        this.input(now);
        out={...view,x:this.lock.x,y:this.lock.y};
      } else {
        if (this.lock) {
          const lock=this.lock;
          this.lock=null;
          this.ready=now+400;
          this.input(now);
          if (this.point) this.retarget=this.steerTarget(this.point.x,this.point.y);
          if (this.last && distance(lock,view)>4*scale) this.home(now);
        }
        const following=this.leavingClick();
        if (following) this.clickQueue.length=0;
        if (paw) {
          this.since=now;
          this.task=this.contact=null;
          this.motion=0;
          this.armed=false;
          this.retarget=null;
          out=this.strike(view,now);
        } else {
          if (this.clickAt && (this.clickAt.hit || now-this.clickAt.at>=clickTimeoutMs)) {
            if (this.point && distance(this.point,this.clickAt)>1)
              this.retarget=this.steerTarget(this.point.x,this.point.y);
            this.clickAt=null;
            this.clickQueue.length=0;
            this.recover={at:now};
          }
          this.swat=null;
          const free=['run','walk','idle','sit','sleep','lieDown'].includes(state);
          if (!free) this.contact=null;
          if (free) this.notice(now,opaque);
          if (free && !this.task && !this.held && this.last && now-this.since>10000)
            this.startPlay(now,w,h);
          const task=this.task;
          if (task?.kind==='dodge') {
            const t=(now-task.at)/1000, length=task.jump ? .46 : .55;
            out=this.dodge(task,clamp(t/length),w,h);
            if (t>length+.09) this.home(now);
          } else if (task?.kind==='play') {
            out=this.play(task,now);
            // Keep ctrl synced near the cat during play so interrupting never boomerangs.
            if (distance(view,out)>36*scale) {
              this.retarget={
                x:clamp(out.x,42*scale,w-68*scale),
                y:clamp(out.y,102*scale,h-22*scale)
              };
            }
          } else if (task?.kind==='home') {
            if (!task.duration) {
              const d=distance(task.from,view)/scale;
              const dyaw=Math.abs(wrap(view.pose.root.yaw-task.from.pose.root.yaw));
              task.run=d>65;
              task.cycles=Math.max(1,d/38);
              task.duration=clamp(Math.max(d/240,dyaw/4.0),.32,.72);
            }
            const u=clamp((now-task.at)/1000/task.duration);
            out=travel(task.from,view,u,task.run,0,task.cycles);
            if (u===1) { out=view; this.task=null; }
          } else {
            out={...view,x:clamp(view.x,38*scale,w-38*scale),y:clamp(view.y,90*scale,h-16*scale)};
            if (this.recover) {
              // Ease out only the mismatch between the rendered wind-up
              // and the rig. Preserve actual travel from the first step.
              const r=this.recover;
              r.dx ??= (this.last?.x ?? out.x)-out.x;
              r.dy ??= (this.last?.y ?? out.y)-out.y;
              const t=smooth(now-r.at,0,120);
              out.x+=r.dx*(1-t);
              out.y+=r.dy*(1-t);
              if (t===1) this.recover=null;
            }
          }
        }
        if (following) this.resumePursuit(now);
      }
      const real=this.point ? {x:this.point.x,y:this.point.y} : view.hotspot;
      this.last={x:out.x,y:out.y,scale,pose:out.pose,nodes:silhouette(out.pose)};
      return {...view,...out,hotspot:out.ball || real};
    }
  }
  return {create:(random=Math.random,life)=>new Pursuit(random,life),drawShadow,batPose};
})();
