// Exercise straight and diagonal pursuit, then brake without moving the pointer.
const path = require('node:path');
const assert = require('node:assert/strict');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib','breeds','life']) require(path.join(web,f+'.js'));

let runs=0, brakes=0, nearest=Infinity, maxSpeed=0, minArc=Infinity, maxOffset=0;
function checkCentered(m,label) {
  const pelvis=CatRig.project(m.pelvis), tip=CatRig.project(m.tail.at(-1));
  const offset=Math.abs(tip.x-pelvis.x);
  assert(offset<6,label+' off-center tip: '+offset);
  assert(pelvis.y-tip.y>40,label+' lowered tail');
  for(const node of m.tail) {
    assert(Math.abs(CatRig.project(node).x-pelvis.x)<8,label+' tail swung sideways');
  }
  maxOffset=Math.max(maxOffset,offset);
}
for (const coat of Object.keys(CatRig.COATS)) {
  CatRig.coat=coat;
  for (const [hz,scale,speed] of [[30,.72,330],[60,.95,700],[120,1.25,1280]]) {
    for (const degrees of [-70,-45,-35,-25,-12,-3,0,3,12,25,35,45,70]) {
      const label = [coat, hz, degrees].join(' ');
      const ctrl=CatController.create({x:3200,y:500,scale});
      ctrl.setBounds(6400,4000);
      const life=CatLife.create(()=>.5);
      life.configure(coat);
      const yaw=degrees*Math.PI/180, direction = -Math.sign(degrees);
      let prior, count=0, stop=false;
      for(let i=0;i<2*hz;i++) {
        const time=i/hz, now=1000+time*1000;
        if(time<=1.4) ctrl.pointerMove(3200+speed*time*Math.sin(yaw),500+speed*time*Math.cos(yaw),now);
        const view=life.update(ctrl.update(1/hz,now),1/hz);
        if(time<.6) continue;
        const m=CatRig.solve(view.pose), tip=CatRig.project(m.tail.at(-1));
        const head=CatRig.project(m.head), pelvis=CatRig.project(m.pelvis);
        if(time<=1.4 && view.state==='run') {
          const gap=Math.hypot(tip.x-head.x,tip.y-head.y);
          assert(gap>24,label+' tip overlaps head: '+gap);
          nearest=Math.min(nearest,gap);
          // An upright tail has less horizontal reach. Check the whole curve
          // against the nearer ear instead of requiring a long sideways pose.
          if(Math.abs(degrees)<=3) checkCentered(m,label);
          if(Math.abs(degrees)===12) {
            const dx=(tip.x-pelvis.x)*direction;
            assert(dx>0 && dx<16 && pelvis.y-tip.y>40,label+' incorrect partial turn');
          }
          if(Math.abs(degrees)>=25) {
            assert((tip.x-pelvis.x)*direction>16,label+' tail on leading side');
            const ear=CatRig.project((direction<0 ? m.earR : m.earL).tip);
            for(const node of m.tail) {
              const q=CatRig.project(node);
              assert(Math.hypot(q.x-ear.x,q.y-ear.y)>10,label+' tail touches ear tip');
            }
            assert(pelvis.y-tip.y>32,label+' tail not raised');
          }
          if(Math.abs(degrees)===45) {
            assert(pelvis.y-tip.y>Math.abs(tip.x-pelvis.x),label+' tail extends sideways');
            assert(CatRig.project(m.tail[0]).y-CatRig.project(m.tail[4]).y>6,label+' low tail root');
            // Signed distance from the distal midpoint to the chord. A straight
            // horizontal tail clears the head but loses the visible upward arc.
            const base=CatRig.project(m.tail[3]), mid=CatRig.project(m.tail[7]);
            const x=tip.x-base.x, y=tip.y-base.y;
            const arc=direction*((mid.y-base.y)*x-(mid.x-base.x)*y)/Math.hypot(x,y);
            assert(arc>2 && arc<10,label+' tail arc outside range: '+arc);
            minArc=Math.min(minArc,arc);
          }
          count++;
          runs++;
        }
        if(time>1.4 && life.brake<.28 && prior) {
          const velocity=hz*Math.hypot(tip.x-prior.x,tip.y-prior.y);
          assert(velocity<1000,label+' sudden movement when braking: '+velocity);
          maxSpeed=Math.max(maxSpeed,velocity);
          brakes++;
          stop=true;
        }
        prior=tip;
      }
      assert(count>.7*hz && stop,label+' did not exercise full run and stop');
    }

    // Reverse across the vertical axis while still moving down. Cursor noise
    // around that axis should not make the tail snap back and forth.
    const ctrl=CatController.create({x:1200,y:300,scale});
    ctrl.setBounds(4500,4500);
    const life=CatLife.create(()=>.5);
    life.configure(coat);
    let prior, changes=0, sign;
    for(let i=0;i<hz*4;i++) {
      const t=i/hz, now=1000+t*1000;
      const jitter=.001*Math.sin(t*37);
      const dx=t<1?t: t<2?1+jitter: t<3?3-t:jitter;
      ctrl.pointerMove(1200+dx*500,300+600*t,now);
      const v=life.update(ctrl.update(1/hz,now),1/hz);
      if(t<.65) continue;
      const flank=v.pose.tail.flank;
      assert(v.state==='run' && Number.isFinite(flank));
      if((t>1.6 && t<2) || t>3.6) checkCentered(CatRig.solve(v.pose),coat+' after turn');
      if(prior!==undefined) assert(Math.abs(flank-prior)*hz<10.01,'instant flank flip');
      if(Math.abs(flank)>.8) {
        if(sign && sign!==Math.sign(flank)) changes++;
        sign=Math.sign(flank);
      }
      prior=flank;
    }
    assert.equal(changes,1,coat+' unstable tail while reversing');
  }
}
console.log('PASS',runs,'downward running poses,',brakes,'braking frames, max centered offset',maxOffset.toFixed(2),'minimum head gap',
  nearest.toFixed(2),'minimum tail arc',minArc.toFixed(2),'maximum braking speed',maxSpeed.toFixed(1));
