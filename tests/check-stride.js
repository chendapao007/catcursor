// Exercise the real controller. Calling clips.run.pose alone skips speed
// scaling, foot planting, the stopping turn and the blend into sit.
const path = require('node:path');
const assert = require('node:assert/strict');
global.window = global;
const web = path.resolve(__dirname,'..',process.argv[2] || 'web');
for (const file of ['cat_lib','breeds','life']) require(path.join(web,file+'.js'));
const withLife = process.argv.includes('--life');

let runs=0, sits=0, closest=Infinity;
const point = CatRig.project;
for (const id of Object.keys(CatRig.COATS)) {
  CatRig.coat=id;
  for (const rate of [30,60,120]) for (const speed of [-900,300,900,1320]) {
    const context = id+' '+rate+' Hz '+speed+' px/s';
    const ctrl=CatController.create({x:3000,y:400,scale:1});
    const life=CatLife.create(() => .5);
    if (withLife) life.configure(id);
    ctrl.setBounds(6100,920);
    let start, count=0, settled=0, widest=0;
    for (let i=0;i<rate*4;i++) {
      const time=i/rate, now=1000+time*1000;
      if (time<=1.5) ctrl.pointerMove(3000+speed*time,400,now);
      const view=ctrl.update(1/rate,now);
      const {pose,state}=withLife ? life.update(view,1/rate) : view;
      if (state==='run' && time>.55 && time<1.5) {
        const body=CatRig.solve(pose);
        const along=key=>point(body[key].foot).x*Math.sign(speed);
        const front=[along('legFL'),along('legFR')], rear=[along('legBL'),along('legBR')];
        const gap=Math.min(...front)-Math.max(...rear);
        assert(gap>18, context+' paws crossed at '+time+' gap '+gap);
        closest=Math.min(closest,gap);
        widest=Math.max(widest,Math.max(...front)-Math.min(...rear));
        count++;
        runs++;
      }
      if (state==='sit') {
        start ??= time;
        if (time-start<.37 || (withLife && time-start>.85)) continue;
        const body=CatRig.solve(pose);
        for (const key of ['legFL','legFR','legBL','legBR']) {
          assert(Math.abs(body[key].floor.y-pose.root.y)<.25,context+' extra step '+key);
        }
        settled++;
        sits++;
      }
    }
    assert(count>rate*.7 && widest>65,context+' missing full stride');
    assert(settled>0,context+' missing settled pose');
  }
  for (let i=0;i<48;i++) {
    const pose=CatClips.clips.run.pose(i/48);
    const m=CatRig.solve(pose), tip=point(m.tail.at(-1)), pelvis=point(m.pelvis);
    assert(pelvis.y-tip.y>40 && Math.abs(tip.x-pelvis.x)<6,id+' tail off center in run clip');
  }
}
console.log('PASS',runs,'running frames,',sits,'settled frames, minimum paw gap',closest.toFixed(2));
