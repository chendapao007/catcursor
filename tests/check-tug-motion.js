const assert = require('node:assert/strict');
global.window = global;
require('../web/cat_lib.js');
require('../web/breeds.js');
require('../web/tug.js');
require('../design/tug-before.js');

function run(tug, hz) {
  tug.setSound(false);
  tug.reset();
  let prev, error = 0, jump = 0;
  for (let frame = 0; frame < 500; frame++) {
    const sector = frame < 80 ? 0 : frame < 230 ? Math.floor((frame-80)/6)%8 : Math.floor((frame-230)/31)%8;
    tug.onMessage({ phase:frame ? 'update':'start', sector, speed:0.35, e:1 });
    const f = tug.update(1/hz);
    const body = CatRig.solve(f.pose);
    const a = CatRig.project(body.legFL.toe), b = CatRig.project(body.legFR.toe);
    error = Math.max(error,Math.hypot((a.x+b.x)/2+f.ax, (a.y+b.y)/2+f.ay));
    if (prev) jump = Math.max(jump, Math.hypot(f.ax-prev.ax,f.ay-prev.ay));
    prev = f;
  }
  return {error, jump};
}
const old = run(BeforeTug,60), improved = run(CatTug,60);
console.log({old,improved});
assert(improved.error < 0.001 && improved.jump < old.jump / 2);
for (const hz of [30,60,120]) {
  assert(run(CatTug,hz).error<0.001);
  CatTug.onMessage({phase:'update',speed:0,e:1,sector:4});
  let rest;
  for(let i=0;i<2*hz;i++){
    rest=CatTug.update(1/hz);
    if(i>hz)assert.equal(rest.sweat,0);
  }
  CatTug.onMessage({phase:'end'});
  const release = CatTug.update(1/hz);
  assert(release.k < rest.k && release.fade < 1);
  CatTug.onMessage({phase:'start',sector:1,e:.2,speed:.4});
  const grab=CatTug.update(1/hz);
  assert(Math.hypot(grab.ax-release.ax,grab.ay-release.ay) < 12);
  CatTug.onMessage({phase:'end'});
  for(let i=0;i<hz;i++) CatTug.update(1/hz);
  assert.equal(CatTug.active,false);
  assert.equal(CatTug.update(1/hz),null);
}
console.log('PASS 8 directions, interrupted turns, rest, release and re-grab at 30/60/120 Hz');
