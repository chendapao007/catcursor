// Run with @napi-rs/canvas on NODE_PATH. The optional argument selects dist/web.
const { createCanvas } = require('@napi-rs/canvas');
const assert = require('node:assert/strict');
const path = require('node:path');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const file of ['cat_lib','breeds','tug']) require(path.join(web,file+'.js'));
const ctx = createCanvas(320,320).getContext('2d');
const project = CatRig.project;
const distance = (a,b) => Math.hypot(a.x-b.x, a.y-b.y);
let poses = 0, renders = 0, closest = Infinity;
CatTug.setSound(false);
for (const id of Object.keys(CatRig.COATS)) {
  CatRig.coat = id;
  for (const sector of [1,3]) {
    CatTug.reset();
    const base = CatClips.clips.walk.pose(.35);
    base.root.yaw = sector===1 ? 1.3 : -1.3;
    for (let i=0; i<500; i++) {
      if (i===480) CatTug.onMessage({phase:'end'});
      if (i<480) CatTug.onMessage({
        phase:i?'update':'start', sector:i<440?sector:4-sector,
        e:Math.min(1,i/180), speed:i>=300 && i<440 ? 0 : .42
      });
      const frame = CatTug.update(1/60);
      if (!frame) break;
      const pose = CatTug.displayPose(base,frame);
      const m = CatRig.solve(pose);
      assert(Number.isFinite(m.head.y + m.tail.at(-1).x + pose.root.floorDrop));
      if (i<440 || (i>=453 && i<480)) {
        for (const side of ['L','R']) {
          const foot = project(m['legB'+side].foot);
          const paw = project(m['legF'+side].foot);
          const gap = Math.min(...m.tail.map(v=>distance(project(v),foot)));
          // The first frames still contain the original walking pose.
          if (frame.fade===1) {
            assert(gap>14, id+' tail over hind foot at '+i);
            assert(distance(paw,project(m['ear'+side].tip))>16,id+' ear under paw at '+i);
            closest = Math.min(closest,gap);
          }
        }
      }
      poses++;
      if (i%60!==0 && !(i>=440 && i<=452) && i!==486) continue;
      ctx.clearRect(0,0,320,320);
      CatRig.draw(ctx,pose,{x:160,y:180,scale:1.5,shadow:false,fx:false});
      renders++;
      // At the midpoint of a reversal the tail is behind the body. The
      // transparent gap between the feet must not be filled by floor contact.
      if (i===445 || i===446) {
        const l = project(m.legBL.foot), r = project(m.legBR.foot);
        const x = Math.round(160+.75*(l.x+r.x)), y = Math.round(180+.75*(l.y+r.y));
        assert.equal(ctx.getImageData(x,y,1,1).data[3],0,id+' joined hind feet');
      }
    }
  }
}
console.log('PASS',poses,'diagonal poses,',renders,'renders, min tail clearance',closest.toFixed(2));
