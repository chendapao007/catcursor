// Exercise the real controller, rig, tug and WebView message contract with a stub canvas.
const fs = require('fs'), path = require('path'), vm = require('vm'), assert = require('assert');
let now = 0, result, draws = 0;
const listeners = {};
const bridge = {
  addEventListener(type, f) { (listeners[type] ||= []).push(f); },
  postMessage(value) { if (typeof value === 'string') result = value; }
};
function emit(type, event) { listeners[type].forEach(f => f(event)); }
function send(ch, data) { emit('message', { data: { ch: 'cc:' + ch, data } }); }
const gradient = {addColorStop() {}};
const ctx = new Proxy({
  getTransform() {return {a:1,b:0,c:0,d:1,e:0,f:0};}, getImageData() { return {data: [200, 100, 50, 128]}; },
  fill() { draws++; },
  createRadialGradient() { return gradient; },
  createLinearGradient() { return gradient; }
}, {get(obj, key) { return key in obj ? obj[key] : () => {}; }});
const world = {
  Math,
  performance: { now: () => now }, chrome: { webview: bridge },
  document: {createElement() {return {getContext() {return {
    createImageData(w,h){return {data:new Uint8ClampedArray(w*h*4)};},putImageData(){}
  };}};},hidden: true, readyState: 'loading', addEventListener() {},
    getElementById() {return {getContext() {return ctx;}};}},
  console: {log(){}}, addEventListener() {}, setTimeout, clearTimeout
};
world.window = world;
vm.createContext(world);
const web=path.resolve(__dirname,'..',process.argv[2] || 'web');
for (const file of ['shim','cat_lib','breeds','sound','tug','life','pursuit','icon_memory','icons','overlay']) {
  vm.runInContext(fs.readFileSync(path.join(web,file+'.js'),'utf8'),world,{filename:file});
}
const buffer = new ArrayBuffer(4);
emit('sharedbufferreceived',{getBuffer:()=>buffer,additionalData:{side:320,dpi:1,width:1280,height:720}});
assert.equal(result,'sprite-ready');
send('config',{sound:false,scale:0.95,coat:'black'});
// Check the rotation sent to the renderer, including reversal during a roll.
const draw = world.CatRig.draw;
let pitch;
world.CatRig.draw = (ctx,pose,options) => {
  pitch = pose.root.pitch;
  return draw(ctx,pose,options);
};
send('pointer',{x:640,y:360});
function checkWheel(dx,dy,direction) {
  let rotation=0;
  for(let i=0;i<24;i++){
    now += 16;
    if(i%3===0) send('scroll',{dx,dy});
    const previous=pitch;
    send('frame',i);
    if(i>=12) {
      const delta=pitch-previous;
      rotation+=Math.atan2(Math.sin(delta),Math.cos(delta));
    }
  }
  assert(rotation*direction>0.5, 'wrong roll direction for '+[dx,dy]+' rotation '+rotation);
}
checkWheel(0,100,-1);
checkWheel(0,-100,1);
checkWheel(-100,0,-1);
checkWheel(100,0,1);
world.CatRig.draw=draw;
for(let i=0;i<50;i++){ now+=16; send('frame',i); }
console.log('PASS vertical wheel direction, reversal and horizontal wheel');
for(let i=0;i<200;i++){
  now += 16;
  if(i%25===0) {
    const coat=['black','orange','british','siamese','ragdoll','silver','calico','tuxedo'][i/25];
    send('config',{coat});
    assert.equal(world.CatRig.coat,coat);
  }
  send('pointer',{x:(i*11)%1280,y:360});
  if(i===10) send('press',{button:'left',x:110,y:360});
  if(i===20) send('scroll',{dx:0,dy:120});
  if(i>=40 && i<160) send('tug',{phase:i===40?'start':'update',sector:Math.floor((i-40)/15),e:1,speed:1});
  if(i===160) send('tug',{phase:'end'});
  const before=draws;
  result = null;
  send('frame',i);
  assert.match(result,new RegExp('^frame:'+i+':-?[0-9]+:-?[0-9]+$'));
  assert(draws>before);
  assert.equal(new Uint32Array(buffer)[0],0x80643219);
}
console.log('PASS 200 sprite packets, drawing operations, eight tug directions and BGRA');

// The real overlay should choose the coat's signature without a tray click.
assert.equal(world.catAPI.onAction,undefined);
let roll = 0;
world.CatRig.draw = (ctx, pose, options) => {
  roll = pose.root.roll;
  return draw(ctx, pose, options);
};
send('config', {coat:'tuxedo',mood:'auto'});
send('pointer', {x:640,y:360});
function renderFrames(n) {
  for (let i=0;i<n;i++) {
    now+=16;
    send('frame',i);
    assert.match(result,/^frame:\d+:-?\d+:-?\d+(?::\d+:\d+)?$/);
  }
}
for(let i=0;i<510 && roll<2.3;i++) renderFrames(1);
assert(roll>=2.3,'automatic belly action before mouse play');
send('pointer',{x:790,y:360});
renderFrames(14);
assert(Math.abs(roll)<.6,'release before running');
// Real bridge timing, including a stationary mouse button held past the
// deadline and interruption while the ball is still airborne.
let ball;
const drawShadow=world.CatPursuit.drawShadow;
world.CatPursuit.drawShadow=(ctx,b,s)=>{ball=b;drawShadow(ctx,b,s);};
send('pointer',{x:790,y:360,held:true});
now+=11000;
renderFrames(10);
assert(!ball,'play during drag');
send('pointer',{x:790,y:360,held:false});
now+=9900;
renderFrames(5);
assert(!ball,'started before ten seconds');
renderFrames(80);
assert(ball && ball.y<ball.ground,'missing airborne ball');
assert.deepEqual(result.split(':').slice(4).map(Number),[Math.round(ball.x),Math.round(ball.y)]);
send('scroll',{dx:0,dy:120});
renderFrames(1);
assert(!ball,'wheel did not cancel toy');
assert.equal(result.split(':').length,4,'stale cursor command');
send('leave');
// Re-entering on a different edge must spawn the cat near the new entry point.
send('pointer',{x:1250,y:700});
renderFrames(5);
{
  const [, , sx, sy] = result.split(':').map(Number);
  assert(sx + 160 > 950 && sy + 160 > 450, 're-entry spawned far from pointer: ' + sx + ',' + sy);
}
// Desktop icon messages must flow through shim + overlay cleanly without breaking frame packets.
send('icons',[{id:'d1',name:'Games',cat:'folder',ix:1100,iy:500,iw:48,ih:48,bx:1088,by:496,bw:72,bh:74,sel:false,vis:true}]);
send('icon-event',{kind:'click',id:'d1',cat:'folder',ix:1100,iy:500,iw:48,ih:48});
renderFrames(4);
send('icon-drag',{phase:'start',id:'d1',cat:'folder',x:1120,y:520,vx:150,vy:0,speed:220,sector:0,iw:48,ih:48,sudden:false});
renderFrames(4);
send('icon-drag',{phase:'end',id:'d1',cat:'folder',x:1160,y:520,vx:500,vy:0,speed:500,sector:0,iw:48,ih:48,sudden:true});
renderFrames(6);
console.log('PASS desktop icon bridge packets (icons, click event, carry drag, sudden tumble)');
console.log('PASS automatic idle action, mood config and pointer interruption');

// Exercise real bridge ordering, especially the meow sent after a double-click.
send('leave');
const create=world.CatController.create;
let impact,rendered;
world.CatController.create=options=>{
  const ctrl=create(options);
  ctrl.on('hit',e=>{impact=e;});
  return ctrl;
};
world.CatRig.draw=(ctx,pose,options)=>{rendered={pose,...options};};
send('pointer',{x:640,y:360});
renderFrames(90);
const strikes=[],pressTimes=[];
for(let i=0;i<140;i++) {
  if(i<108 && i%6===0) {
    const button=i%12===0?'left':'right';
    pressTimes.push(now);
    send('pointer',{x:640,y:360,held:true});
    send('press',{x:640,y:360,button});
    if(i%24===12) send('meow',{loud:1});
  }
  if(i%6===2) send('pointer',{x:640,y:360,held:false});
  impact=null;
  renderFrames(1);
  if(impact) {
    assert.equal(impact.side,strikes.length%2===0?'left':'right');
    assert(Math.abs(now-pressTimes[strikes.length]-100)<=16,'overlay fell behind click cadence');
    const m=world.CatRig.solve(rendered.pose);
    const toe=world.CatRig.project((impact.side==='left'?m.legFL:m.legFR).toe);
    const d=Math.hypot(rendered.x+toe.x*rendered.scale-640,rendered.y+toe.y*rendered.scale-360);
    assert(d<1.5,'bridge click missed by '+d);
    strikes.push(impact.side);
  }
}
assert.equal(strikes.length,pressTimes.length,'overlay lost clicks');
console.log('PASS alternating clicks and double-click meows through overlay');

// A new mouse path must also discard the pending second paw in a burst.
send('pointer',{x:640,y:360,held:true});
send('press',{button:'left',x:640,y:360});
renderFrames(2);
send('pointer',{x:640,y:360,held:false});
send('pointer',{x:640,y:360,held:true});
send('press',{button:'right',x:640,y:360});
send('pointer',{x:640,y:360,held:false});
impact=null;
for (let i=1;i<=20;i++) {
  send('pointer',{x:640+10*i,y:360});
  renderFrames(1);
}
assert(rendered.x>720,'cat stayed behind after clicks');
renderFrames(30);
assert(!impact,'queued strike played after starting to chase');
console.log('PASS move immediately after alternating clicks');
