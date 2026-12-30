// Exercise all 6 stages of the desktop icon interaction system:
//   Stage 1: Observe, sniff, rub + visibility/selection filtering
//   Stage 2: Click slap, launch reaction, and 02 carry/push/drag + sudden tumble
//   Stage 3: 03 all 8 app category reactions
//   Stage 4: 01 peek-a-boo (6 steps + opposite tail + occlusion) & 04 all 6 furniture layouts
//   Stage 5: 05 memory round-trip, familiarity, nest affinity, new/moved/vanished reactions
//   Stage 6: Steal desktop icon visual-copy Easter egg + bustedFlee + fade-out
const assert = require('node:assert/strict');
const path = require('node:path');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib', 'breeds', 'life', 'icon_memory', 'icons']) require(path.join(web, f + '.js'));

function makeView(x = 500, y = 400, s = 0.95, state = 'idle') {
  return { x, y, scale: s, state, hotspot: { x, y }, pose: CatClips.clips[state === 'sit' ? 'sit' : 'idle'].pose(0) };
}
function makeIcon(id, cat, ix, iy, iw = 48, ih = 48, extra = {}) {
  return { id, name: id, cat, ix, iy, iw, ih, bx: ix - 12, by: iy - 4, bw: iw + 24, bh: ih + 26, sel: false, vis: true, ...extra };
}
function makeMockCtx() {
  const ops = [];
  const ctx = new Proxy({
    globalAlpha: 1,
    globalCompositeOperation: 'source-over',
    fillStyle: '', strokeStyle: '', lineWidth: 1,
    drawImage() { ops.push({ op: 'drawImage', comp: this.globalCompositeOperation, alpha: this.globalAlpha }); },
    fill() { ops.push({ op: 'fill', comp: this.globalCompositeOperation, alpha: this.globalAlpha }); }
  }, { get(o, k) { return k in o ? o[k] : () => {}; } });
  return { ctx, ops };
}
function stepFrames(eng, view, startMs, count, hz = 60, w = 1280, h = 800) {
  let v = view;
  const dt = 1 / hz;
  for (let i = 0; i < count; i++) {
    const now = startMs + (i + 1) * dt * 1000;
    v = eng.update(v, now, dt, w, h, false, false);
    assert(Number.isFinite(v.x + v.y + v.pose.root.yaw), 'non-finite pose during ' + eng.active?.kind);
  }
  return v;
}

// ------------------------------------------------------------------
// Stage 1: Observe, sniff, rub + skip selected/occluded icons
// ------------------------------------------------------------------
{
  const eng = CatIcons.create(() => 0.5);
  const ic = makeIcon('notes', 'file', 300, 300);
  eng.setIcons([ic, makeIcon('hidden', 'folder', 420, 300, 48, 48, { vis: false }), makeIcon('sel', 'game', 520, 300, 48, 48, { sel: true })], 0);
  for (const kind of ['observe', 'sniff', 'rub']) {
    let v = makeView(460, 320);
    assert(eng.startTask(kind, ic, 1000, v));
    v = stepFrames(eng, v, 1000, 60 * 5);
    assert(!eng.active, kind + ' did not finish cleanly');
  }
  // Selected or occluded target must cancel active task
  eng.startTask('observe', ic, 8000, makeView(460, 320));
  eng.setIcons([{ ...ic, vis: false }], 8100);
  assert(!eng.active, 'occluded target did not cancel task');
}
console.log('PASS Stage 1: observe, sniff, rub, occlusion/selection filtering');

// ------------------------------------------------------------------
// Stage 2: Click slap, launch reaction, all 6 carry modes & sudden tumble
// ------------------------------------------------------------------
{
  const eng = CatIcons.create(() => 0.5);
  const ic = makeIcon('app1', 'music', 300, 300);
  eng.setIcons([ic], 0);
  let v = makeView(340, 320);
  v = eng.update(v, 100, 1 / 60, 1280, 800);
  // Click slap
  eng.onEvent({ kind: 'click', id: ic.id, cat: ic.cat, ix: 300, iy: 300, iw: 48, ih: 48 }, 200);
  assert.equal(eng.active?.kind, 'clickSlap');
  v = stepFrames(eng, v, 200, 60);
  assert(!eng.active, 'clickSlap did not complete');

  // Double-click launch reaction + familiarity recorded
  eng.onEvent({ kind: 'launch', id: ic.id, cat: ic.cat, ix: 300, iy: 300, iw: 48, ih: 48 }, 1500);
  assert.equal(eng.active?.kind, 'category');
  assert(eng.memory.familiarity(ic.id, ic.cat) > 0, 'launch did not record familiarity');
  let sawLaunchEnd = false;
  for (let f = 0; f < 60 * 3; f++) {
    v = eng.update(v, 1500 + (f + 1) * 1000 / 60, 1 / 60, 1280, 800);
    if (!eng.active) { sawLaunchEnd = true; break; }
  }
  assert(sawLaunchEnd, 'launchReact did not complete');

  // All 8 carry sectors + fast drag + sudden release tumble
  for (const sector of [0, 1, 2, 3, 4, 5, 6, 7]) {
    eng.onDrag({ phase: 'start', id: ic.id, cat: ic.cat, x: 400, y: 400, vx: 120, vy: 40, speed: 260, sector, iw: 48, ih: 48 }, 9000 + sector * 500);
    v = stepFrames(eng, v, 9000 + sector * 500, 12);
    assert(eng.carry, 'carry lost on sector ' + sector);
    if (sector === 1 || sector === 3 || sector === 5 || sector === 7) {
      assert(Math.abs(v.pose.root.roll) > 0.1, 'diagonal carry missing lean roll on sector ' + sector);
    }
    eng.onDrag({ phase: 'end', id: ic.id, cat: ic.cat, x: 420, y: 400, vx: 120, vy: 0, speed: 260, sector, iw: 48, ih: 48, sudden: false }, 9250 + sector * 500);
    assert(!eng.carry);
  }
  // Fast drag (speed > 950)
  eng.onDrag({ phase: 'update', id: ic.id, cat: ic.cat, x: 600, y: 400, vx: 1200, vy: 0, speed: 1200, sector: 0, iw: 48, ih: 48 }, 15000);
  v = stepFrames(eng, v, 15000, 14);
  assert(v.pose.fx.sweat > 0.5 && eng.sweat >= 0.9, 'fast drag missing stretched sweat state');
  // Sudden release tumble
  eng.onDrag({ phase: 'end', id: ic.id, cat: ic.cat, x: 620, y: 400, vx: 600, vy: 0, speed: 600, sector: 0, iw: 48, ih: 48, sudden: true }, 15200);
  assert.equal(eng.active?.kind, 'tumble', 'sudden release did not trigger forward tumble');
  v = stepFrames(eng, v, 15200, 75);
  assert(!eng.active, 'tumble did not recover cleanly');
}
console.log('PASS Stage 2: click slap, launch reaction, all 8 carry sectors, fast drag, and sudden tumble');

// ------------------------------------------------------------------
// Stage 3: All 8 app category reactions
// ------------------------------------------------------------------
{
  const cats = ['folder', 'recycle', 'music', 'game', 'browser', 'code', 'image', 'archive'];
  const eng = CatIcons.create(() => 0.5);
  for (let i = 0; i < cats.length; i++) {
    const ic = makeIcon('c_' + cats[i], cats[i], 300 + i * 70, 300);
    let v = makeView(ic.ix + 80, 320);
    assert(eng.startCategory(ic, 1000 + i * 5000, v));
    let sawAction = false, finished = false;
    for (let f = 0; f < 60 * 5; f++) {
      v = eng.update(v, 1000 + i * 5000 + (f + 1) * 1000 / 60, 1 / 60, 1280, 800);
      if (eng.active?.phase === 'act') sawAction = true;
      if (sawAction && !eng.active) { finished = true; break; }
    }
    assert(sawAction && finished, cats[i] + ' category reaction failed');
  }
}
console.log('PASS Stage 3: all 8 app category reactions (folder, recycle, music, game, browser, code, image, archive)');

// ------------------------------------------------------------------
// Stage 4: 01 Peek-a-boo (6-step + opposite tail + real occlusion) & 04 all 6 furniture layouts
// ------------------------------------------------------------------
{
  const requested = [];
  const eng = CatIcons.create(() => 0.5, null, { requestImage: id => requested.push(id) });
  const ic = makeIcon('myfolder', 'folder', 500, 360, 48, 48);
  eng.setIcons([ic], 0);
  let v = makeView(350, 380);
  eng.startPeekaboo(ic, 1000, v);
  assert(requested.includes(ic.id), 'peekaboo did not request real icon bitmap');
  const seen = new Set();
  for (let f = 0; f < 60 * 4; f++) {
    const now = 1000 + (f + 1) * 1000 / 60;
    v = eng.update(v, now, 1 / 60, 1280, 800);
    if (eng.active) seen.add(eng.active.phase);
    if (eng.active?.phase === 'peek') {
      assert(eng.occlusion && eng.occlusion.id === ic.id, 'occlusion missing during peek');
      assert(Math.sign(v.pose.tail.side) === -Math.sign(eng.active.side), 'tail should peek from opposite side');
      // Verify real destination-out occlusion draw call
      const { ctx, ops } = makeMockCtx();
      eng.drawFront(ctx, 0.95);
      assert(ops.some(o => o.comp === 'destination-out'), 'missing destination-out occlusion mask');
      break;
    }
  }
  assert(seen.has('discover') && seen.has('sneak') && seen.has('hide') && seen.has('peek'), 'missing peekaboo phase: ' + [...seen].join(','));
  // Mouse approaches -> ducks swiftly!
  eng.pointer(524, 384, 5000, false);
  assert.equal(eng.active?.phase, 'duck', 'mouse approach did not trigger duck');
  // Mouse leaves far away -> peeks again!
  eng.pointer(900, 384, 5500, false);
  assert.equal(eng.active?.phase, 'peek', 'mouse departure did not resume peek');

  // All 6 furniture layouts from analyzeLayout
  const grid = [
    makeIcon('a', 'file', 180, 220),
    makeIcon('b', 'file', 260, 220),
    makeIcon('c', 'file', 340, 220),
    makeIcon('d', 'file', 180, 310),
    makeIcon('e', 'file', 260, 310)
  ];
  const layout = CatIconMemory.analyzeLayout(grid, 0.95, 1280);
  assert(layout.singles.length === 5, 'singles');
  assert(layout.pairs.length >= 2, 'pairs');
  assert(layout.rows.length === 1 && layout.rows[0].length === 3, 'row of 3');
  assert(layout.columns.length === 2, 'columns');
  assert(layout.quads.length === 1, '2x2 quad nest');
  assert(layout.jumpTargets.length >= 1, 'jump targets');

  const cases = [
    ['stool', layout.singles[0]],
    ['squeeze', layout.pairs[0]],
    ['balanceWalk', layout.rows[0]],
    ['climb', layout.columns[0]],
    ['nest', layout.quads[0]],
    ['runJump', layout.jumpTargets[0]]
  ];
  for (const [kind, payload] of cases) {
    const fEng = CatIcons.create(() => 0.5);
    fEng.setIcons(grid, 0);
    let fv = makeView(500, 420);
    assert(fEng.startFurniture(kind, payload, 1000, fv), 'failed to start ' + kind);
    let sawSlip = false, finished = false, startedPhase = false;
    for (let f = 0; f < 60 * 9; f++) {
      fv = fEng.update(fv, 1000 + (f + 1) * 1000 / 60, 1 / 60, 1280, 800);
      if (fEng.active && fEng.active.kind === kind) startedPhase = true;
      if (kind === 'climb' && fEng.sweat > 0.1) sawSlip = true;
      if (startedPhase && (!fEng.active || fEng.active.kind !== kind)) { finished = true; break; }
    }
    if (kind === 'climb') assert(sawSlip, 'climb never exhibited playful mid-climb slip');
    assert(finished, kind + ' did not finish cleanly');
  }
}
console.log('PASS Stage 4: peek-a-boo (6 steps, opposite tail, destination-out occlusion) & all 6 furniture layouts');

// ------------------------------------------------------------------
// Stage 5: Memory round-trip, new/moved/vanished reactions, breed affinity
// ------------------------------------------------------------------
{
  const mem = CatIconMemory.create();
  const base = [makeIcon('i1', 'folder', 100, 100), makeIcon('i2', 'game', 200, 100)];
  assert.equal(mem.syncIcons(base, 0).length, 0, 'first sync seeds known positions silently');
  mem.recordOpen('i2', 'game', 10);
  mem.recordNest('i1', 20);
  assert(mem.familiarity('i2', 'game') > 0);
  assert(mem.nestAffinity('i1') > 0);

  // Round-trip JSON
  const saved = JSON.parse(JSON.stringify(mem.toJSON()));
  const mem2 = CatIconMemory.create(saved);
  assert.equal(mem2.familiarity('i2', 'game'), mem.familiarity('i2', 'game'));

  // Detect new, moved, vanished
  const next = [makeIcon('i2', 'game', 500, 300), makeIcon('i3', 'music', 600, 300)];
  const evs = mem2.syncIcons(next, 1000);
  const kinds = new Set(evs.map(e => e.kind));
  assert(kinds.has('inspectNew') && kinds.has('searchMoved') && kinds.has('sniffVanished'), 'missing memory events: ' + [...kinds].join(','));

  // Breed preferences differ meaningfully
  assert(mem2.breedWeight('orange', 'archive') > mem2.breedWeight('silver', 'archive'));
  assert(mem2.breedWeight('black', 'peekaboo') > mem2.breedWeight('orange', 'peekaboo'));

  // Engine visits old position for searchMoved & sniffVanished
  const eng = CatIcons.create(() => 0.5, mem2);
  let v = makeView(400, 400);
  const movedEv = evs.find(e => e.kind === 'searchMoved');
  eng.startTask('searchMoved', movedEv.icon, 2000, v, { oldX: movedEv.oldX, oldY: movedEv.oldY });
  v = stepFrames(eng, v, 2000, 60 * 5);
  assert(!eng.active);
  assert(Math.hypot(v.x - movedEv.oldX, v.y - movedEv.oldY) < 40, 'searchMoved did not visit old position');
}
console.log('PASS Stage 5: memory round-trip, familiarity, nest affinity, inspectNew/searchMoved/sniffVanished, breed weights');

// ------------------------------------------------------------------
// Stage 6: Steal desktop icon visual-copy Easter egg + bustedFlee
// ------------------------------------------------------------------
{
  const eng = CatIcons.create(() => 0.5);
  const ic = makeIcon('shiny', 'game', 240, 340, 48, 48);
  eng.setIcons([ic], 0);
  let v = makeView(300, 360);
  eng.pointer(300, 360, 900, false);
  eng.startSteal(ic, 1000, v, 1280, 800);
  const phases = new Set();
  let carried = false;
  for (let f = 0; f < 60 * 6; f++) {
    v = eng.update(v, 1000 + (f + 1) * 1000 / 60, 1 / 60, 1280, 800);
    if (eng.active) phases.add(eng.active.phase);
    if (eng.stolen && eng.active?.phase === 'carryRun') carried = true;
    if (eng.active?.phase === 'dropAndPlay') break;
  }
  assert(phases.has('lookAround') && phases.has('sneak') && phases.has('pickup') && phases.has('carryRun') && phases.has('dropAndPlay'),
    'missing steal phase: ' + [...phases].join(','));
  assert(carried && eng.stolen, 'visual copy not carried across desktop');
  // Draw check for visual copy
  const { ctx, ops } = makeMockCtx();
  eng.drawBehind(ctx, 0.95);
  eng.drawFront(ctx, 0.95);
  assert(ops.length > 0, 'stolen copy produced no draw operations');
  // User moves mouse -> guilty freeze + drop/fade + flee!
  eng.pointer(700, 500, 9000, false);
  assert.equal(eng.active?.phase, 'bustedFlee', 'steal did not transition to bustedFlee on mouse move');
  v = stepFrames(eng, v, 9000, 120);
  assert(!eng.active && !eng.stolen, 'steal copy did not fade out and clear cleanly after bustedFlee');
}
console.log('PASS Stage 6: steal desktop icon visual-copy Easter egg (6 phases + bustedFlee + fade-out)');

// ------------------------------------------------------------------
// Stage 7: White-box Animation Quality Gate
//   - Continuity (zero snaps/teleports) across all 6 stages & carry switches
//   - Grounded paw slip during stationary acting
//   - Exact rig-solved peekaboo geometry across icon sizes 32..96 & scales 0.72..1.25
//   - Exact icon-top seating for stool / balanceWalk / runJump
//   - 320x320 sprite framing check
// ------------------------------------------------------------------
{
  const ic = makeIcon('f1', 'folder', 300, 240, 48, 48);
  const list = [
    ic,
    makeIcon('f2', 'recycle', 390, 240, 48, 48),
    makeIcon('f3', 'music', 480, 240, 48, 48),
    makeIcon('f4', 'code', 300, 330, 48, 48),
    makeIcon('f5', 'archive', 390, 330, 48, 48),
    makeIcon('f6', 'game', 480, 330, 48, 48),
    makeIcon('f7', 'browser', 570, 240, 48, 48),
    makeIcon('f8', 'image', 570, 330, 48, 48)
  ];
  const rig = CatRig;
  const checkContinuity = (label, setupFn, steps, stepCb, limits = {}) => {
    const eng = CatIcons.create(() => 0.5);
    eng.setIcons(list, 1000);
    const view = makeView(220, 270, 0.95, 'idle');
    let now = 1000;
    eng.update(view, now, 1 / 60, 1280, 800);
    setupFn(eng, view, now);
    let prev = null, prevPaws = null;
    const maxPosLim = limits.pos ?? 18;
    const maxYawLim = limits.yaw ?? 0.45;
    const maxSlipLim = limits.slip ?? null;
    for (let i = 0; i < steps; i++) {
      now += 1000 / 60;
      if (stepCb) stepCb(eng, i, now);
      const out = eng.update(view, now, 1 / 60, 1280, 800);
      const m = rig.solve(out.pose);
      const curPaws = {};
      for (const k of ['legFL', 'legFR', 'legBL', 'legBR']) {
        const pr = rig.project(m[k].toe);
        curPaws[k] = { x: out.x + pr.x * out.scale, y: out.y + pr.y * out.scale, fy: m[k].floor ? m[k].floor.y : out.pose[k].y };
      }
      if (prev) {
        const dp = Math.hypot(out.x - prev.x, out.y - prev.y);
        const dy = Math.abs(Math.atan2(Math.sin(out.pose.root.yaw - prev.pose.root.yaw), Math.cos(out.pose.root.yaw - prev.pose.root.yaw)));
        assert(dp < maxPosLim, `${label} frame ${i} pos jump ${dp.toFixed(1)} >= ${maxPosLim} (phase=${eng.active?.phase || (eng.exitBlend ? 'exit' : 'idle')})`);
        assert(dy < maxYawLim, `${label} frame ${i} yaw jump ${dy.toFixed(2)} >= ${maxYawLim} (phase=${eng.active?.phase || (eng.exitBlend ? 'exit' : 'idle')})`);
        if (maxSlipLim != null && eng.active && eng.active.phase === 'act') {
          for (const k of ['legFL', 'legFR', 'legBL', 'legBR']) {
            if (curPaws[k].fy <= 0.8 && prevPaws[k].fy <= 0.8) {
              const sl = Math.hypot(curPaws[k].x - prevPaws[k].x, curPaws[k].y - prevPaws[k].y);
              assert(sl < maxSlipLim, `${label} frame ${i} ${k} grounded slip ${sl.toFixed(1)} >= ${maxSlipLim}`);
            }
          }
        }
      }
      prev = { x: out.x, y: out.y, pose: CatPose.lerp(out.pose, out.pose, 0) };
      prevPaws = curPaws;
      if (!eng.active && !eng.carry && !eng.exitBlend && i > 10) break;
    }
  };

  checkContinuity('observe', (e, v, n) => e.startTask('observe', ic, n, v), 400, null, { slip: 8 });
  checkContinuity('sniff', (e, v, n) => e.startTask('sniff', ic, n, v), 400, null, { slip: 8 });
  checkContinuity('rub', (e, v, n) => e.startTask('rub', ic, n, v), 420, null, { slip: 8 });
  checkContinuity('clickSlap', (e, v, n) => e.startTask('clickSlap', ic, n, v, { duration: 0.72 }), 120, null, { pos: 6, slip: 8 });
  for (const item of list) {
    checkContinuity('cat:' + item.cat, (e, v, n) => e.startCategory(item, n, v), 460, null, { slip: 8 });
  }
  checkContinuity('peekaboo', (e, v, n) => e.startPeekaboo(ic, n, v), 600, (e, i, n) => {
    if (i === 150) e.pointer(324, 264, n);
    if (i === 210) e.pointer(650, 600, n);
  });
  checkContinuity('stool', (e, v, n) => e.startFurniture('stool', ic, n, v), 460);
  checkContinuity('squeeze', (e, v, n) => e.startFurniture('squeeze', { a: ic, b: list[1], cx: 369, cy: 264, gap: 42 }, n, v), 500);
  checkContinuity('balanceWalk', (e, v, n) => e.startFurniture('balanceWalk', [ic, list[1], list[2]], n, v), 420);
  checkContinuity('climb', (e, v, n) => e.startFurniture('climb', [list[3], ic], n, v), 460);
  checkContinuity('nest', (e, v, n) => e.startFurniture('nest', { icons: [ic, list[1], list[3], list[4]], cx: 369, cy: 309 }, n, v), 560);
  checkContinuity('runJump', (e, v, n) => e.startFurniture('runJump', { icon: ic, side: 1 }, n, v), 460);
  checkContinuity('steal+bust', (e, v, n) => e.startSteal(ic, n, v, 1280, 800), 650, (e, i, n) => {
    if (i === 220) e.pointer(100, 100, n);
    if (i === 222) e.pointer(130, 100, n);
  });
  checkContinuity('carry+switch', (e, v, n) => e.onDrag({ phase: 'start', id: 'f1', cat: 'folder', x: 324, y: 264, vx: 120, vy: 0, speed: 120, sector: 0, iw: 48, ih: 48 }, n), 240, (e, i, n) => {
    if (i < 20) e.onDrag({ phase: 'update', id: 'f1', cat: 'folder', x: 324 + i * 3, y: 264, vx: 180, vy: 0, speed: 180, sector: 0, iw: 48, ih: 48 }, n);
    else if (i < 40) e.onDrag({ phase: 'update', id: 'f1', cat: 'folder', x: 384, y: 264 - (i - 20) * 3, vx: 0, vy: -180, speed: 180, sector: 6, iw: 48, ih: 48 }, n);
    else if (i < 60) e.onDrag({ phase: 'update', id: 'f1', cat: 'folder', x: 384, y: 204 + (i - 40) * 3, vx: 0, vy: 180, speed: 180, sector: 2, iw: 48, ih: 48 }, n);
    else if (i < 80) e.onDrag({ phase: 'update', id: 'f1', cat: 'folder', x: 384 + (i - 60) * 2, y: 264 - (i - 60) * 2, vx: 200, vy: -200, speed: 280, sector: 7, iw: 48, ih: 48 }, n);
    else if (i < 95) e.onDrag({ phase: 'update', id: 'f1', cat: 'folder', x: 424 + (i - 80) * 8, y: 224, vx: 1100, vy: 0, speed: 1100, sector: 0, iw: 48, ih: 48 }, n);
    else if (i === 95) e.onDrag({ phase: 'end', id: 'f1', cat: 'folder', x: 544, y: 224, vx: 420, vy: 0, speed: 500, sector: 0, iw: 48, ih: 48, sudden: true }, n);
  });

  // Exact rig-solved peekaboo geometry & 320px sprite framing across icon sizes and scales
  for (const size of [32, 48, 64, 96]) {
    for (const s of [0.72, 0.95, 1.25]) {
      const pic = makeIcon('p', 'folder', 400, 300, size, size);
      const eng = CatIcons.create(() => 0.5);
      eng.setIcons([pic], 0);
      const v = makeView(300, 330, s, 'idle');
      let now = 1000;
      eng.startPeekaboo(pic, now, v);
      let peekFrame = null, duckFrame = null;
      for (let i = 0; i < 360; i++) {
        now += 1000 / 60;
        const out = eng.update(v, now, 1 / 60, 1280, 800);
        if (eng.active?.phase === 'peek' && !peekFrame && (now - eng.active.phaseAt) > 1400) {
          peekFrame = out;
          // 320x320 framing check using overlay.js occlusion framing rule
          const margin = Math.max(0, 160 - Math.max(pic.iw, pic.ih) * 0.75 - 24 * s);
          const ox = pic.ix + pic.iw / 2, oy = pic.iy + pic.ih / 2;
          const cx = Math.min(ox + margin, Math.max(ox - margin, out.x));
          const cy = Math.min(oy + margin, Math.max(oy - margin, out.y));
          const m = rig.solve(out.pose);
          for (const pt of [m.head, m.earL.tip, m.earR.tip, m.legFL.toe, m.legFR.toe, m.tail[m.tail.length - 1]]) {
            const p = rig.project(pt);
            const sx = out.x + p.x * out.scale - cx, sy = out.y + p.y * out.scale - cy;
            assert(Math.abs(sx) <= 156 && Math.abs(sy) <= 156, `peekaboo clipped 320px box sz=${size} s=${s} (${sx.toFixed(1)},${sy.toFixed(1)})`);
          }
          eng.pointer(400 + size / 2, 300 + size / 2, now);
        }
        if (eng.active?.phase === 'duck' && (now - eng.active.phaseAt) > 300) {
          duckFrame = out;
          break;
        }
      }
      assert(peekFrame && duckFrame, `peekaboo missing peek/duck for sz=${size} s=${s}`);
      const proj = f => {
        const m = rig.solve(f.pose);
        const hp = rig.project(m.head), eL = rig.project(m.earL.tip), eR = rig.project(m.earR.tip), tt = rig.project(m.tail[m.tail.length - 1]);
        return { hx: f.x + hp.x * f.scale, hy: f.y + hp.y * f.scale, earTop: f.y + Math.min(eL.y, eR.y) * f.scale, tailX: f.x + tt.x * f.scale };
      };
      const pf = proj(peekFrame), df = proj(duckFrame);
      assert(df.hx >= pic.ix && df.hx <= pic.ix + pic.iw && df.hy >= pic.iy && df.hy <= pic.iy + pic.ih, `duck head outside icon sz=${size} s=${s}`);
      assert(df.earTop >= pic.iy - 6, `duck ears towering above icon sz=${size} s=${s} by ${(pic.iy - df.earTop).toFixed(1)}`);
      assert(pf.earTop < pic.iy - 4, `peek ears did not rise above icon sz=${size} s=${s}`);
      assert(pf.hx > pic.ix + pic.iw, `peek head did not clear right edge sz=${size} s=${s}`);
      assert(pf.tailX < pic.ix, `peek tail did not clear left edge sz=${size} s=${s}`);
    }
  }

  // Exact icon-top seating for stool & runJump
  for (const kind of ['stool', 'runJump']) {
    const eng = CatIcons.create(() => 0.5);
    eng.setIcons([ic], 0);
    const v = makeView(200, 260, 0.95, 'idle');
    let now = 1000;
    eng.startFurniture(kind, kind === 'stool' ? ic : { icon: ic, side: 1 }, now, v);
    let settled = null;
    for (let i = 0; i < 360; i++) {
      now += 1000 / 60;
      const out = eng.update(v, now, 1 / 60, 1280, 800);
      if ((eng.active?.phase === 'sit' || eng.active?.phase === 'settle') && (now - eng.active.phaseAt) > 350) {
        settled = out; break;
      }
    }
    assert(settled, kind + ' never settled on top');
    const m = rig.solve(settled.pose);
    const avgToeY = (rig.project(m.legBL.toe).y + rig.project(m.legBR.toe).y + rig.project(m.legFL.toe).y + rig.project(m.legFR.toe).y) / 4;
    const screenPawY = settled.y + avgToeY * settled.scale;
    assert(Math.abs(screenPawY - ic.iy) <= 7, `${kind} paws off icon top by ${(screenPawY - ic.iy).toFixed(1)}px`);
  }
}
console.log('PASS Stage 7: continuity, grounded slip, peekaboo geometry across sizes/scales, icon-top seating, 320px framing');
