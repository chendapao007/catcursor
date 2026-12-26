// Exercise the real controller, then the same post-processing as overlay.js.
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib', 'breeds', 'life']) require(path.join(web, f + '.js'));

let frames = 0, clips = 0;
function setup(coat, mood, rate = 60, scale = .95) {
  CatRig.coat = coat;
  const life = CatLife.create(() => .5);
  life.configure(coat, mood);
  const ctrl = CatController.create({ x: 720, y: 440, scale });
  ctrl.setBounds(1600, 900);
  let now = 1000;
  const dt = 1 / rate;
  ctrl.pointerMove(720, 440, now);
  function step(x, tugging = false) {
    now += 1000 * dt;
    if (x !== undefined) ctrl.pointerMove(x, 440, now);
    const v = ctrl.update(dt, now);
    const before = [v.pose.head.y, v.pose.root.roll, v.pose.root.yaw, v.pose.legFL.y, v.pose.tail.curlSide];
    const out = life.update(v, dt, tugging, 1600, 900);
    assert.deepEqual([v.pose.head.y, v.pose.root.roll, v.pose.root.yaw, v.pose.legFL.y, v.pose.tail.curlSide], before);
    assert.equal(out.hotspot, v.hotspot);
    if (tugging || ['roll', 'pawLeft', 'pawRight', 'purr360', 'spinFall', 'meow'].includes(v.state)) {
      assert.equal(v, out, v.state + ' must take priority');
    }
    for (const group of Object.values(out.pose)) for (const n of Object.values(group)) {
      assert(Number.isFinite(n), coat + ' ' + v.state + ' ' + life.last + ': ' + n);
    }
    assert(Number.isFinite(out.x + out.y));
    frames++;
    return out;
  }
  function request(key) {
    ctrl.trigger('idle');
    life.start(key,-1);
  }
  return { ctrl, life, step, request, clock: () => now };
}

const signatures = {black:'hunt', orange:'yawn', british:'loaf', siamese:'talk',
  ragdoll:'rub', silver:'pounce', calico:'chase', tuxedo:'belly'};
for(const coat of Object.keys(signatures)) {
  for(const mood of ['auto','52,45,33,93,26']) {
    const {life}=setup(coat,mood);
    const keys=Object.keys(CatLife.duration);
    for(let i=0;i<2;i++) {
      const seen=new Set();
      for(const _ of keys) {
        const key=life.choose();
        assert.notEqual(key,life.last);
        seen.add(life.newAction(key,1).key);
      }
      assert.deepEqual(seen,new Set(keys));
    }
  }
}
for (const [coat, first] of Object.entries(signatures)) {
  for (const [rate, scale] of [[30,.72],[60,.95],[120,1.25]]) {
    const { life, step } = setup(coat, 'auto', rate, scale);
    let started = 0, end = false, asleep = false;
    for (let i = 0; i < rate * 21; i++) {
      const running = !!life.action;
      const v = step();
      if (life.action && !running) started++;
      if (life.action) assert.equal(life.action.key, first);
      if (running && !life.action) end = true;
      if (v.state === 'sleep') { asleep = true; assert(end); }
    }
    assert.equal(started, 1);
    assert(asleep, coat);
  }
  for (const key of Object.keys(CatLife.duration)) {
    const { life, step, request } = setup(coat, 'auto', 30, 1.25);
    request(key);
    let max = 0;
    for (let i = 0; i < 225; i++) {
      const v = step();
      if (life.action) {
        assert.equal(life.action.key, key);
        max = Math.max(max, life.action.weight);
        const model = CatRig.solve(v.pose);
        for (const pt of [model.head, model.tail.at(-1), model.legFL.foot, model.legBR.foot]) {
          const q = CatRig.project(pt);
          assert(Math.abs(q.x) < 125 && Math.abs(q.y) < 125, coat + ' ' + key + ' viewport');
        }
      }
    }
    assert.equal(max, 1, key);
    assert.equal(life.action, null);
    clips++;
  }
}
for (const [mood, expected] of [['95,65,82,40,5','pounce'],['68,93,42,35,22','tilt'],
  ['52,45,33,93,26','rub'],['26,30,16,65,86','dream'],['50,50,85,90,20','knead']]) {
  const { life, step } = setup('orange', mood);
  for (let i = 0; i < 240; i++) step();
  assert.equal(life.action.key, expected);
}

for (const key of ['belly','wash','chase','rub','dream']) {
  for (const event of ['press','wheel','move','tug','leave']) {
    const { ctrl, life, step, request, clock } = setup('calico','auto');
    request(key);
    for (let i = 0; i < 145; i++) step();
    assert.equal(life.action.key, key);
    if (event === 'press') { life.interrupt(); ctrl.press('left',720,440,clock()); }
    if (event === 'wheel') { life.interrupt(); ctrl.scroll(0,-100,clock()); }
    if (event === 'leave') { life.reset(); ctrl.pointerLeave(); }
    for (let i = 0; i < 16; i++) {
      step(event === 'move' ? 740 + i * 9 : undefined, event === 'tug');
      assert(!life.action);
    }
    assert(!life.release);
  }
}
console.log('PASS',frames,'frames,',clips,'complete clips, 8 personalities, moods, sleep and 25 interruptions');
