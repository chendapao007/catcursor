// Run with @napi-rs/canvas on NODE_PATH, optionally passing dist/web.
const { createCanvas } = require('@napi-rs/canvas');
const assert = require('node:assert/strict');
const path = require('node:path');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib', 'breeds', 'tug']) require(path.join(web, f + '.js'));

const ctx = createCanvas(320, 320).getContext('2d');
const coats = Object.keys(CatRig.COATS);
const accents = {
  siamese: 0x533b39, ragdoll: 0x847772, calico: 0x242231, tuxedo: 0x242231
};
let samples = 0, grips = 0;
for (const id of coats) {
  CatRig.coat = id;
  for (let i = 0; i < 24; i++) {
    const pose = CatClips.clips.idle.pose(i / 24);
    const input = JSON.stringify(pose);
    const m = CatRig.solve(pose);
    assert.equal(JSON.stringify(pose), input, id + ' mutated controller pose');
    const tip = CatRig.project(m.tail.at(-1)), head = CatRig.project(m.head);
    assert(tip.y > head.y && Math.abs(tip.x-head.x) > 18, id + ' tail above face');
    const roll = CatRig.solve(CatClips.clips.roll.pose(i / 24));
    const base = roll.tail[0], pelvis = roll.pelvis;
    assert(Math.hypot(base.x-pelvis.x,base.y-pelvis.y,base.z-pelvis.z)<9, id+' exposed tail base');
  }
  for (let i = 0; i < 8; i++) for (const k of [.1, .5, 1]) {
    const f = CatTug.buildSector(i, k, .25, 0);
    const m = CatRig.solve(f.pose);
    const a = CatRig.project(m.legFL.toe), b = CatRig.project(m.legFR.toe);
    assert(Math.hypot((a.x+b.x)/2 + f.ax, (a.y+b.y)/2 + f.ay) < .001, id+' lost grip');
    if (i>=1 && i<=3) for (const side of ['L','R']) {
      const ear = CatRig.project(m['ear'+side].tip);
      const foot = CatRig.project(m['legF'+side].foot);
      assert(Math.hypot(ear.x-foot.x, ear.y-foot.y)>15, id+' paw merged with ear');
    }
    grips++;
  }
  if (!(id in accents)) continue;
  const animal = CatRig.ANIMALS[CatRig.animal], paint = animal.paint;
  const counts = {};
  let paws = 0;
  // Sample the real painted canvas before the separate eyes, outlines and
  // effects pass. The engine's depthAt is independent of the coat rasterizer.
  animal.paint = (g, m, p, r, opts) => {
    paint(g, m, p, r, opts);
    const {a:scale, e:cx, f:cy} = g.getTransform();
    const data = g.getImageData(0,0,320,320).data;
    if (id !== 'calico') {
      const legs = [m.legFL,m.legFR,m.legBL,m.legBR];
      for (const [index, leg] of legs.entries()) {
        const foot = r.project(leg.foot);
        const i = Math.floor(cx+foot.x*scale), j = Math.floor(cy+foot.y*scale);
        const mask = 1 << (index+1);
        const front = r.depthAt(foot.x,foot.y,~mask);
        // A far paw can project into a gap between two sampled joints on
        // the near leg. Require an exposed pixel neighborhood, not one ray.
        const covered = [[0,0],[1,0],[-1,0],[0,1],[0,-1]].some(([dx,dy])=>
          front < r.depthAt(foot.x+dx,foot.y+dy,mask)+4);
        if (covered || front-foot.depth>7) continue;
        const offset = (j*320+i)*4;
        const rgb = (data[offset]<<16) | (data[offset+1]<<8) | data[offset+2];
        assert.equal(rgb, id==='siamese'?accents[id]:0xfff7e9, id+' missing paw color');
        paws++;
        samples++;
      }
    }
    const parts = [[r.TAIL, accents[id]], [r.EARL, id==='calico'?0xe98a38:accents[id]],
      [r.EARR, accents[id]]];
    if (id === 'siamese') parts.push([r.BODY, 0xefd5b0]);
    for (const [part, color] of parts) {
      const mask = 1 << part;
      const visible = (x,y) => r.depthAt(x,y,~mask) > r.depthAt(x,y,mask) + 4;
      for (let j=0; j<320; j+=3) for (let i=0; i<320; i+=3) {
        const offset = (j*320+i)*4;
        if (data[offset+3] !== 255) continue;
        const x=(i+.5-cx)/scale, y=(j+.5-cy)/scale;
        // Avoid antialiased silhouette edges and boundaries between joints.
        if (!visible(x,y) || !visible(x-2,y) || !visible(x+2,y) ||
            !visible(x,y-2) || !visible(x,y+2)) continue;
        const rgb = (data[offset]<<16) | (data[offset+1]<<8) | data[offset+2];
        assert.equal(rgb, color, id+' wrong color on part '+part+' at '+i+','+j);
        counts[part] = (counts[part] || 0) + 1;
        samples++;
      }
    }
  };
  function draw(pose, scale) {
    ctx.clearRect(0,0,320,320);
    CatRig.draw(ctx,pose,{x:160,y:170,scale,shadow:false,fx:false,outline:false});
  }
  for (let i=0; i<16; i++) {
    const walk = CatClips.clips.walk.pose(i/16);
    walk.root.yaw = i*Math.PI/8;
    draw(walk,1.25);
    const run = CatClips.clips.run.pose(i/16);
    run.root.yaw = i%2 ? 1.57 : -1.57;
    draw(run,1.25);
    const sit = CatClips.clips.sit.pose(i/16);
    sit.root.yaw = i*Math.PI/8;
    draw(sit,.95);
    draw(CatClips.clips.roll.pose(i/16),1.75);
    draw(CatClips.clips.sleep.pose(i/16),.95);
    draw(CatTug.buildSector(i%8,.9,i/16,0).pose,1.25);
  }
  animal.paint = paint;
  if (id !== 'calico') assert(paws>10, id+' missing paw samples');
  assert.equal(Object.keys(counts).length, id==='siamese'?4:3, id+' missing coverage');
}
console.log('PASS',coats.length,'coats,',grips,'grips,',samples,'visible surface samples');
