'use strict';

// 「拔河猫」—— 拖动窗口边/角调整大小时的动作（8 方向 · 专属姿态版）。
// 方向约定（屏幕坐标，y 向下）：0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗（每 45° 一个方向）。
// 规则：猫站在拖动方向那一侧，面朝指针/边框、咬住边框使劲，身体朝拖动方向拉长。
//   ← / → ：侧视拔河姿态（沿用原设计；sector 0 是 sector 4 的左右镜像）
//   ↑ ：正脸「伸懒腰」式 —— 两只前爪趴住指针，屁股翘高、尾巴竖直，越拖越往上撑开
//   ↓ ：正脸挂着 —— 两只前爪扒住指针、脸在边框下方、身体吊在下面拉长、后腿乱蹬、尾巴甩动
//   ↗ ↖ / ↘ ↙ ：上面两种姿态再按对角线方向倾身（斜上 30°，斜下 30° 到 36°），下半身顺着拖动方向甩出去
// 不再旋转画布：影子、汗滴、重力方向永远和屏幕一致；方向切换时两套姿态用 CatPose.lerp 交叉过渡。
// 宿主（TrayContext.SendTug）通过 catAPI.onTug 推 cc:tug 消息：
//   { phase: 'start' | 'update' | 'end', sector: 0..7, e: 0..1 拉伸进度, speed: 0..1 拖动速度 }
const CatTug = (() => {
  const FADE_IN = 0.19;        // 咬住边框进入（秒）
  const FADE_OUT = 0.32;       // 松手弹回（秒）
  const PERIOD_SLOW = 0.78;    // 慢拖一拍
  const PERIOD_FAST = 0.41;    // 快拖一拍
  const IMPACT_DUR = 0.12;     // 猛拉那一下的用力线持续
  const SWEAT_DUR = 0.23;      // 汗滴持续
  const PULL_DIST = 190;       // 拖 190px 拉满（与宿主 tugE 口径一致）
  const BLEND_DUR = 0.21;      // 方向切换时姿态交叉过渡时长（秒）
  const HALF_PI = Math.PI / 2;
  const DEG = Math.PI / 180;
  const HANG_CLEARANCE = 56; // below both suspended feet, including the kick
  const TAIL_SWEEP = 1.72;   // radians to either side of the pelvis
  const DIAG_ROLL = 30 * DEG;          // 斜向倾身角

  const S = {
    active: false, fading: false,
    sector: 0,                 // 目标扇区 0..7
    from: null, last: null, blend: 1,
    drive: 0, release: 0, releaseK: 0, follow: 0,
    eTarget: 0, speedTarget: 0,
    e: 0, speed: 0,
    t: 0, beat: 0, k: 0, fade: 0,
    impact: 0, sweat: 0
  };

  let soundOn = true;

  const clamp01 = (v) => (v < 0 ? 0 : v > 1 ? 1 : v);
  const smooth = (v) => v * v * (3 - 2 * v);

  // ------------------------------------------------------------------
  // 小音效：开始「嗯—」（低吼），松手「嘣」（弹簧弹回）。跟「音效」开关走。
  // 不依赖 sound.js 的内部实现，自己按需建一个 AudioContext（宿主已关闭自动播放手势限制）。
  // ------------------------------------------------------------------
  let ac = null;
  function ensureAudio() {
    if (!soundOn) return null;
    try {
      if (!ac) {
        const AC = window.AudioContext || window.webkitAudioContext;
        if (!AC) return null;
        ac = new AC();
      }
      if (ac.state === 'suspended') ac.resume().catch(() => { });
      return ac;
    } catch (err) { return null; }
  }

  function soundStart() {
    try {
      const ctx = ensureAudio(); if (!ctx) return;
      const t0 = ctx.currentTime;
      const osc = ctx.createOscillator(); osc.type = 'sawtooth';
      osc.frequency.setValueAtTime(165, t0);
      osc.frequency.linearRampToValueAtTime(140, t0 + 0.10);
      osc.frequency.linearRampToValueAtTime(120, t0 + 0.24);
      const lfo = ctx.createOscillator(); lfo.frequency.value = 17;
      const lg = ctx.createGain(); lg.gain.value = 10;
      lfo.connect(lg); lg.connect(osc.frequency);
      const lp = ctx.createBiquadFilter(); lp.type = 'lowpass'; lp.frequency.value = 520; lp.Q.value = 1.2;
      const g = ctx.createGain();
      g.gain.setValueAtTime(0.0001, t0);
      g.gain.exponentialRampToValueAtTime(0.075, t0 + 0.03);
      g.gain.setValueAtTime(0.06, t0 + 0.14);
      g.gain.exponentialRampToValueAtTime(0.0001, t0 + 0.27);
      osc.connect(lp); lp.connect(g); g.connect(ctx.destination);
      lfo.start(t0); osc.start(t0);
      lfo.stop(t0 + 0.3); osc.stop(t0 + 0.3);
    } catch (err) { }
  }

  function soundEnd() {
    try {
      const ctx = ensureAudio(); if (!ctx) return;
      const t0 = ctx.currentTime;
      const osc = ctx.createOscillator(); osc.type = 'sine';
      osc.frequency.setValueAtTime(420, t0);
      osc.frequency.exponentialRampToValueAtTime(110, t0 + 0.11);
      const g = ctx.createGain();
      g.gain.setValueAtTime(0.0001, t0);
      g.gain.exponentialRampToValueAtTime(0.12, t0 + 0.015);
      g.gain.exponentialRampToValueAtTime(0.0001, t0 + 0.16);
      osc.connect(g); g.connect(ctx.destination);
      osc.start(t0); osc.stop(t0 + 0.18);
    } catch (err) { }
  }

  // ------------------------------------------------------------------
  // 消息入口
  // ------------------------------------------------------------------
  function setSector(sec) {
    if (sec === S.sector) return;
    // Snapshot the actual blended pose, including turns interrupted halfway.
    S.from = S.fade > 0 ? S.last : null;
    S.blend = S.from ? 0 : 1;
    S.sector = sec;
  }

  function onMessage(d) {
    if (!d || !d.phase || (d.phase === 'update' && !S.active)) return;
    if (typeof d.sector === 'number') {
      setSector(((Math.round(d.sector) % 8) + 8) % 8);
    } else if (d.dir === 1 || d.dir === -1) {
      // 兼容旧版左右方向消息
      setSector(d.dir > 0 ? 0 : 4);
    }
    if (typeof d.e === 'number') S.eTarget = clamp01(d.e);
    if (typeof d.speed === 'number') S.speedTarget = clamp01(d.speed);
    if (d.phase === 'start') {
      if (!S.active) {
        if (!S.fading) {
          S.beat = S.t = S.k = S.follow = S.impact = S.sweat = 0;
          S.from = S.last = null;
          S.blend = 1;
          S.e = S.eTarget;
          S.speed = S.speedTarget;
          S.drive = 0.65;
        } else {
          S.from = S.last;
          S.blend = 0;
        }
        S.release = 0;
        soundStart();
        try { console.log('[tug] start sector=' + S.sector + ' e=' + S.eTarget.toFixed(2)); } catch (err) { }
      }
      S.active = true;
      S.fading = false;
    } else if (d.phase === 'end') {
      if (S.active) {
        S.active = false;
        S.fading = true;
        S.releaseK = S.k;
        S.release = 0;
        S.speedTarget = 0;
        soundEnd();
        try { console.log('[tug] end'); } catch (err) { }
      }
    }
  }

  function reset() {
    S.active = false; S.fading = false;
    S.e = 0; S.speed = 0; S.eTarget = 0; S.speedTarget = 0;
    S.t = 0; S.beat = 0; S.k = 0; S.fade = 0;
    S.impact = 0; S.sweat = 0;
    S.sector = 0; S.from = S.last = null; S.blend = 1;
    S.drive = S.release = S.releaseK = S.follow = 0;
  }

  // ------------------------------------------------------------------
  // 姿态
  // ------------------------------------------------------------------
  function faceOf(p, k) {
    p.earL = { pitch: (12 - 20 * k) * DEG, splay: (8 + 12 * k) * DEG };
    p.earR = { pitch: (12 - 20 * k) * DEG, splay: (8 + 12 * k) * DEG };
    p.eyes = { open: 0, happy: 0.45 + 0.5 * k, lookX: 0, lookY: 0, dizzy: 0, phase: 0 };
    p.mouth = { open: 0.2 + 0.32 * k };
    return p;
  }

  // The rig applies root rotations, floor lift and limb reach limits. Anchor
  // after those operations, including during a turn, not in local pose space.
  function anchored(pose) {
    const rig = window.CatRig;
    const body = rig.solve(pose);
    const a = rig.project(body.legFL.toe);
    const b = rig.project(body.legFR.toe);
    return { pose, ax: -(a.x + b.x) / 2, ay: -(a.y + b.y) / 2 };
  }

  // ← / →：侧视拔河姿态（sx=+1 面朝右=向左拖；sx=-1 面朝左=向右拖）
  function buildPose(k, tSec, impact, shadowK, sx) {
    const CP = window.CatPose;
    const s = sx === -1 ? -1 : 1;
    const t = tSec || 0;
    const trem = Math.sin(t * 46) * 0.35 * k;
    const p = CP.make({
      root: { yaw: s * 1.57, pitch: -0.02 - 0.06 * k, x: trem },
      pelvis: { y: 20 - 4.5 * k, z: -21 - 8 * k },
      chest: { y: 24.5 - 2.5 * k, z: 7 - 4 * k },
      head: { y: 44 - 4 * k, z: 20 - 3 * k, pitch: 0.06 + 0.06 * k },
      legFL: { x: 6.5, y: 10 + 3 * k, z: 36 + 8 * k, curl: 0.14 },
      legFR: { x: -6.5, y: 10 + 3 * k, z: 36 + 8 * k, curl: 0.14 },
      legBL: { x: 9.5, y: 0, z: -21 - 5 * k, curl: 0.2 + 0.08 * k },
      legBR: { x: -9.5, y: 0, z: -21 - 5 * k, curl: 0.2 + 0.08 * k },
      tail: { lift: 0.42 - 0.34 * k, curlUp: 0.14 - 0.11 * k, curlSide: 0, wave: 0.25 * k, phase: t * 6, ground: 1, side: 0 },
      earL: { pitch: -0.25 - 0.1 * k, splay: 0.3 + 0.08 * k },
      earR: { pitch: -0.25 - 0.1 * k, splay: 0.3 + 0.08 * k },
      eyes: { open: 0, happy: 0.45 + 0.5 * k, lookX: 0, lookY: 0, dizzy: 0, phase: 0 },
      mouth: { open: 0.2 + 0.32 * k }
    });
    if (impact > 0) p.fx.impactR = impact;
    const sk = shadowK == null ? 1 : clamp01(shadowK);
    p.shadow.alpha = 0.25 + 0.75 * sk;
    return p;
  }

  // ↑ / ↗ / ↖：正脸「伸懒腰」式 —— 前爪趴住指针，屁股翘高、尾巴竖直
  function buildUpPose(k, t, impact, roll, sx) {
    const CP = window.CatPose;
    const trem = Math.sin(t * 46) * 0.35 * k;
    const kick = Math.sin(t * 5) * 1.2 * k;
    const pawX = 8.5, pawY = 1.2 * k, pawZ = 41;
    const lean = sx * 5 * k;
    const p = CP.make({
      root: { yaw: 0, pitch: 0, roll: roll, x: trem },
      pelvis: { x: lean * 2.2, y: 32 + 6 * k, z: -20 - 4 * k },
      chest: { x: lean, y: 15.5 - 1.0 * k, z: 11 },
      head: { x: lean * 0.5, y: 32 - 1.5 * k, z: 21, yaw: sx * 4 * DEG, pitch: (6 + 10 * k) * DEG, roll: 0 },
      legFL: { x: pawX, y: pawY, z: pawZ, curl: 0 },
      legFR: { x: -pawX, y: pawY, z: pawZ, curl: 0 },
      legBL: { x: 15, y: 1.5 * k + kick * 0.25, z: -21, curl: 0.2 },
      legBR: { x: -15, y: 1.5 * k - kick * 0.25, z: -21, curl: 0.2 },
      tail: { lift: (74 + 10 * k) * DEG, curlUp: (34 + 4 * k) * DEG, side: 12 * DEG, curlSide: 24 * DEG * Math.sin(t * 3), wave: 0.25 * k, phase: t * 6, ground: 1 },
      shadow: { alpha: 0.9, scale: 1 - 0.1 * k }
    });
    faceOf(p, k);
    if (impact > 0) { p.fx.impactL = impact * 0.7; p.fx.impactR = impact; }
    return p;
  }

  // ↓ / ↘ / ↙：正脸挂着 —— 前爪扒住指针、脸在边框下方、身体吊在下面拉长、后腿乱蹬
  function buildDownPose(k, t, roll, sx) {
    const CP = window.CatPose;
    const trem = Math.sin(t * 46) * 0.35 * k;
    // Rotate the whole hanging pose about the grip. Offsetting the pelvis
    // alone twists the spine and projects the tail straight through one leg.
    const mirror = sx || 1;
    const kick = mirror * Math.sin(t * 5) * 1.5 * k;
    const pawX = 39 + 2 * k, pawZ = 12;
    const pawY = 67 + 3 * k;
    const chestY = 43 + 3 * k;
    const pelvisY = chestY - (20 + 17 * k);
    const hindY = pelvisY - 30;
    const p = CP.make({
      root: { roll: roll + sx * 6 * DEG * k, x: mirror * trem },
      pelvis: { y: pelvisY, z: 0 },
      chest: { y: chestY, z: 4 },
      head: { y: 37 + 3 * k, z: 24, yaw: sx * 3 * DEG, pitch: (-9 - 3 * k) * DEG },
      legFL: { x: pawX, y: pawY, z: pawZ, curl: 0.35 },
      legFR: { x: -pawX, y: pawY, z: pawZ, curl: 0.35 },
      legBL: { x: 15, y: hindY + kick, z: 8, curl: 0.32 + 0.18 * k },
      legBR: { x: -15, y: hindY - kick, z: 8, curl: 0.32 + 0.18 * k },
      tail: { lift: sx ? 0.54 : -HALF_PI, side: sx * TAIL_SWEEP,
        curlUp: sx ? -1.34 + 0.43 * Math.sin(t * 3) : -0.2,
        curlSide: sx ? mirror * 0.15 : 0.3 * Math.sin(t * 3), wave: mirror * 0.15 * k,
        phase: t * 6, ground: 0 },
      shadow: { alpha: 0 }
    });
    // The rig normally flattens low paws and blends their contact patch
    // into the belly. Move that plane below both suspended feet.
    p.root.floorDrop = HANG_CLEARANCE;
    faceOf(p, k);
    p.earL.splay = p.earR.splay = (1 - 3 * k) * DEG;
    return p;
  }

  // 单个扇区的姿态 + 锚点（锚点 = 相对指针的屏幕偏移，单位与姿态一致，乘 scale 后用）
  function sectorPose(sector, k, t, impact) {
    if (sector === 1) return buildDownPose(k, t, +DIAG_ROLL, +1);   // ↘
    if (sector === 2) return buildDownPose(k, t, 0, 0);              // ↓
    if (sector === 3) return buildDownPose(k, t, -DIAG_ROLL, -1);    // ↙
    if (sector === 5) return buildUpPose(k, t, impact, +DIAG_ROLL, -1);      // ↖
    if (sector === 6) return buildUpPose(k, t, impact, 0, 0);                // ↑
    if (sector === 7) return buildUpPose(k, t, impact, -DIAG_ROLL, +1);      // ↗
    return buildPose(k, t, impact, 1, sector === 0 ? -1 : 1);
  }

  function buildSector(sector, k, t, impact) {
    return anchored(sectorPose(sector, k, t, impact));
  }

  // A slow crouch, a short push, then a longer recovery. The hind feet
  // alternate on successive pulls. They settle when the pointer stops.
  function animate(p, phase, pull, recoil) {
    const moving = S.drive;
    const strain = S.k;
    const breathe = Math.sin(S.t * 4.8);
    const brace = moving * (1 - pull);
    const kick = Math.sin(S.beat * Math.PI) * Math.sin(phase * Math.PI);
    const mirror = S.sector === 3 ? -1 : 1;
    const step = mirror * kick * moving;
    const follow = S.follow - strain;
    const side = S.sector === 0 || S.sector === 4;
    const hanging = S.sector >= 1 && S.sector <= 3;

    p.pelvis.y += 1.1 * breathe - 3.3 * brace + 2.6 * recoil;
    p.chest.y += 0.7 * breathe - 1.6 * brace + 1.8 * recoil;
    p.head.y += 0.6 * Math.sin(S.t * 4.8 - 0.5) - 2.2 * brace + 5 * follow;
    p.head.pitch += 0.23 * follow - 0.08 * brace;
    p.head.roll += 0.055 * step;
    const nearEar = mirror > 0 ? p.earL : p.earR;
    const farEar = mirror > 0 ? p.earR : p.earL;
    nearEar.pitch += 0.54 * follow + 0.045 * Math.sin(S.t * 7.1);
    farEar.pitch += 0.47 * follow + 0.04 * Math.sin(S.t * 7.1 - 0.9);
    if (hanging) {
      // Swing from the grip and keep the tail clear of the kicking feet.
      p.root.roll += mirror * 0.045 * Math.sin(S.t * 4) + 0.025 * step;
      p.tail.lift += 0.16 * follow;
      p.tail.curlSide += 0.14 * step;
      p.tail.wave += mirror * (0.06 + 0.08 * moving);
    } else {
      p.tail.lift += 0.42 * follow + 0.09 * Math.sin(S.t * 4.8 - 1);
      p.tail.curlSide += 0.26 * Math.sin(S.t * 4.1 - 0.7) + 0.21 * step;
      p.tail.wave += 0.14 + 0.2 * moving;
    }
    p.tail.phase = S.t * 5.4;
    if (side) {
      p.pelvis.z -= 5 * strain;
      p.chest.z -= 3.5 * strain;
      p.legBL.z -= 4 * step;
      p.legBR.z += 4 * step;
      p.legBL.y += 5 * Math.max(0, step);
      p.legBR.y += 5 * Math.max(0, -step);
    } else {
      if (!hanging) p.pelvis.x += 3 * step + 1.1 * Math.sin(S.t * 4);
      p.legBL.y += (hanging ? 6 : 3) * step;
      p.legBR.y -= (hanging ? 6 : 3) * step;
      p.legBL.z += 3 * step;
      p.legBR.z -= 3 * step;
    }
    const effort = clamp01(pull * moving + 0.28 * strain);
    p.eyes.open = clamp01(0.74 - 0.95 * effort + 0.3 * recoil);
    p.eyes.happy = 0.18 + 0.76 * effort;
    p.mouth.open = 0.09 + 0.17 * strain + 0.32 * effort;
  }

  // Swing the paws around the cheeks on the way up and back down. A
  // straight lerp brings the paws and ears through the same screen position.
  function blendPose(from, to, t) {
    const pose = window.CatPose.lerp(from, to, t);
    const hangChange = (to.root.floorDrop - from.root.floorDrop) / HANG_CLEARANCE;
    const arc = 4 * t * (1 - t) * Math.abs(hangChange);
    if (arc > 0) {
      // Turn toward the viewer before lifting the forelegs past the eyes.
      const target = hangChange > 0 ? to : from;
      const yaw = target.root.yaw - pose.root.yaw;
      pose.root.yaw += 0.58 * arc * Math.atan2(Math.sin(yaw), Math.cos(yaw));
      pose.legFL.x += 14 * arc;
      pose.legFR.x -= 14 * arc;
      pose.legFL.y -= 8 * arc;
      pose.legFR.y -= 8 * arc;
    }
    // On a reversal, uncurl behind the pelvis before sweeping out on
    // the other side. Keep the endpoint poses exact for interrupted turns.
    if (from.root.floorDrop && to.root.floorDrop) {
      const sweep = clamp01(Math.abs(from.tail.side - to.tail.side) / (2 * TAIL_SWEEP));
      pose.tail.curlUp *= 1 - 4 * t * (1 - t) * sweep;
    }
    return pose;
  }

  function displayPose(base, frame) {
    return frame.fade >= 1 ? frame.pose :
      blendPose(base, frame.pose, frame.fade);
  }

  function update(dt, tempo = 1) {
    if (!S.active && !S.fading) return null;
    dt = Math.min(0.05, dt > 0 ? dt : 0.016);
    const track = (v, goal, tau) => v + (goal - v) * (1 - Math.exp(-dt / tau));
    S.t += dt;
    S.e = track(S.e, S.eTarget, 0.075);
    S.speed = track(S.speed, S.speedTarget, 0.065);
    S.drive = track(S.drive, S.active ? clamp01(5 * S.speed + Math.abs(S.eTarget - S.e) * 4) : 0, 0.13);
    S.impact = Math.max(0, S.impact - dt / IMPACT_DUR);
    S.sweat = Math.max(0, S.sweat - dt / SWEAT_DUR);
    const prev = S.beat;
    const period = PERIOD_SLOW + (PERIOD_FAST - PERIOD_SLOW) * clamp01(S.speed * 2);
    // Change the effort rhythm only. Grip, direction changes and release stay
    // synchronized with window resizing, even when the cat is tired.
    S.beat += dt * tempo / period;
    const phase = S.beat % 1;
    const pull = smooth(clamp01((phase - 0.19) / 0.23)) *
                 (1 - smooth(clamp01((phase - 0.46) / 0.54)));
    let recoil = 0;
    if (S.active) {
      if (prev % 1 < 0.42 && phase >= 0.42 && S.drive > 0.28) {
        S.impact = S.sweat = 1;
      }
      const base = 0.22 + 0.56 * S.e;
      S.k = track(S.k, clamp01(base + S.drive * (0.42 * pull - 0.14)), 0.045);
      S.fade = Math.min(1, S.fade + dt / FADE_IN);
    } else {
      S.release += dt;
      S.fade = Math.max(0, S.fade - dt / FADE_OUT);
      if (!S.fade) { reset(); return null; }
      // Carry the motion through release instead of holding a frozen pose.
      recoil = Math.sin(28 * S.release) * Math.exp(-7 * S.release);
      S.k = S.releaseK * Math.exp(-13 * S.release);
    }
    S.follow = track(S.follow, S.k, 0.095);
    let pose = sectorPose(S.sector, S.k, S.t, S.impact);
    animate(pose, phase, pull, recoil);
    if (S.from) {
      S.blend = Math.min(1, S.blend + dt / BLEND_DUR);
      const t = smooth(S.blend);
      pose = blendPose(S.from, pose, t);
      if (S.blend === 1) S.from = null;
    }
    S.last = pose;
    const frame = anchored(pose);
    frame.ay -= recoil * (5 + 7 * S.releaseK);
    frame.fade = smooth(S.fade);
    frame.sweat = S.sweat * frame.fade;
    frame.k = S.k;
    frame.impact = S.impact;
    frame.sector = S.sector;
    return frame;
  }

  function drawSweat(ctx, scale, alpha) {
    if (!(alpha > 0.01)) return;
    const t = 1 - S.sweat;
    ctx.save();
    ctx.scale(scale || 1, scale || 1);
    const hang = S.last ? S.last.root.floorDrop / HANG_CLEARANCE : 0;
    if (hang) ctx.rotate(-S.last.root.roll * hang);
    ctx.strokeStyle = 'rgba(190,235,255,' + (0.95 * alpha).toFixed(3) + ')';
    ctx.lineWidth = 3;
    ctx.lineCap = 'round';
    for (const d of [-1, 1]) {
      const x = d * (15 + 19 * t + 13 * hang);
      const y = -22 * hang - 36 * t + 17 * t * t + (d === 1 ? 2 : 0);
      ctx.beginPath();
      ctx.moveTo(x, y);
      ctx.lineTo(x + d * 6 * alpha, y - 12 * alpha);
      ctx.stroke();
    }
    ctx.restore();
  }

  return {
    onMessage: onMessage,
    update: update,
    buildPose: buildPose,
    buildSector: buildSector,
    drawSweat: drawSweat,
    displayPose: displayPose,
    reset: reset,
    setSound: function (v) { soundOn = !!v; },
    get active() { return S.active || S.fading; },
    get dragging() { return S.active; },
    get state() { return S; },
    PULL_DIST: PULL_DIST,
    HALF_PI: HALF_PI
  };
})();

window.CatTug = CatTug;
