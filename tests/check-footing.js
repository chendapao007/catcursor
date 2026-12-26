// Model-space checks use the actual rendered leg anchors, including coat and scale.
const assert = require('node:assert/strict');
const path = require('node:path');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib','breeds','life']) require(path.join(web,f+'.js'));

const legs = ['legFL','legFR','legBL','legBR'];
let grounded = 0, maxSlip = 0, wakes = 0, clips = 0;
const floorY = CatRig.project({x:0,y:0,z:1}).y;
for (const coat of Object.keys(CatRig.COATS)) {
  CatRig.coat = coat;
  for (const [hz,scale] of [[30,.72],[60,.95],[120,1.25]]) {
    const dt = 1/hz;
    for (const [key,y] of [['rub',420],['rub',899],['chase',420],['pounce',420]]) {
      const life = CatLife.create(() => .5);
      life.configure(coat, 'auto');
      const ctrl = CatController.create({ x:800, y, scale });
      ctrl.setBounds(1600,900);
      ctrl.pointerMove(800,y,1000);
      ctrl.trigger('idle');
      life.start(key,-1);
      let prev, origin, contact, moved = 0, home = 0, steps = 0;
      for (let frame=1;frame<hz*8;frame++) {
        const view = ctrl.update(dt,1000+frame*dt*1000);
        const out = life.update(view,dt,false,1600,900);
        const a = life.action;
        if (!a || a.weight < .99999) continue;
        const u = a.age/a.length, p = out.pose;
        const {x,z} = p.root;
        const model = CatRig.solve(p);
        const context = coat+' '+key+' '+y+' at '+hz+' Hz t='+u;
        assert.equal(out.x, view.x, context);
        assert.equal(out.y, view.y, context);
        if (!origin) origin = {x,z};
        if (key==='rub' && u>.32 && u<.6) {
          contact ??= {x,z};
          assert(Math.hypot(x-contact.x,z-contact.z)<.001, 'sliding at contact '+context);
          if (Math.abs(u-.46)<.01) {
            const head = CatRig.project(model.head);
            const distance = Math.hypot(head.x+(out.x-800)/scale,head.y+(out.y-y)/scale);
            assert(distance>8 && distance<25, context+' cheek distance '+distance);
          }
        }
        if (prev) {
          const delta = Math.hypot(x-prev.x,z-prev.z);
          if (u<.6) moved+=delta;
          else home+=delta;
          let up = false;
          for (const k of legs) {
            const f = model[k].floor, b = prev.model[k].floor;
            if (f.y>.8 && b.y<=.8) steps++;
            if (f.y>1e-5 || b.y>1e-5) { up=true; continue; }
            const slip = Math.hypot(f.x-b.x,f.z-b.z);
            assert(slip<.02, context+' '+k+' slip '+slip);
            maxSlip = Math.max(maxSlip,slip);
            grounded++;
          }
          if (delta>.05) assert(up,context+' all feet down while traveling');
        }
        prev = {x,z,model};
      }
      assert(prev && moved>9 && home>9 && steps>=4, key+' missing steps or return');
      assert(Math.hypot(prev.x-origin.x,(prev.z-origin.z)*floorY)<.01, key+' did not return');
      clips++;
    }
    for (const jump of [32,60,180,0]) {
      const life = CatLife.create(() => .5);
      life.configure(coat);
      const ctrl = CatController.create({x:500,y:410,scale});
      ctrl.setBounds(1600,900);
      ctrl.pointerMove(500,410,1000);
      ctrl.trigger('sleep');
      let sleeping, rose = false, follow = false;
      for (let i=1;i<=hz*4;i++) {
        const now = 1000+i*dt*1000;
        if (i===hz+1 || (!jump && i>hz && i<hz*2)) {
          ctrl.pointerMove(500+(jump || (i-hz)*510*dt),410,now);
        }
        const v = ctrl.update(dt,now), out = life.update(v,dt);
        if (v.state==='sleep') sleeping=out;
        if (v.state==='wake') {
          assert(sleeping);
          assert(Math.hypot(out.x-sleeping.x,out.y-sleeping.y)<.01,'moved while lying down');
          rose = true;
          wakes++;
        }
        if (rose && v.state!=='wake' && legs.some(k=>out.pose[k].y>2)) follow=true;
        if (i===hz*4) {
          assert(rose && follow);
          assert(Math.hypot(v.x-out.x,v.y-out.y)<.01,'failed to catch up');
        }
      }
    }
  }
}
for (const k of Object.keys(CatLife.duration)) {
  if (['rub','chase','pounce'].includes(k)) continue;
  for (let i=0;i<=60;i++) {
    const p = CatLife.daily(k,i/60);
    assert(Math.hypot(p.root.x,p.root.z)<.001, k+' unexpected travel');
  }
}
console.log('PASS',clips,'routes,',grounded,'planted contacts, max drift',maxSlip.toFixed(5),wakes,'stationary wake frames');
