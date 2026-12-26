'use strict';

// 「拔河猫」—— 拖动窗口边/角调整大小时的动作（8 方向 · 专属姿态版）。
// 方向约定（屏幕坐标，y 向下）：0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗（每 45° 一个方向）。
// 规则：猫站在拖动方向那一侧，面朝指针/边框、咬住边框使劲，身体朝拖动方向拉长。
//   ← / → ：侧视拔河姿态（沿用原设计；sector 0 是 sector 4 的左右镜像）
//   ↑ ：正脸「伸懒腰」式 —— 两只前爪趴住指针，屁股翘高、尾巴竖直，越拖越往上撑开
//   ↓ ：正脸挂着 —— 两只前爪扒住指针、脸在边框下方、身体吊在下面拉长、后腿乱蹬、尾巴甩动
//   ↗ ↖ / ↘ ↙ ：上面两种姿态再按对角线方向倾身（root.roll ±30°），下半身顺着拖动方向甩出去
// 不再旋转画布：影子、汗滴、重力方向永远和屏幕一致；方向切换时两套姿态用 CatPose.lerp 交叉过渡。
// 宿主（TrayContext.SendTug）通过 catAPI.onTug 推 cc:tug 消息：
//   { phase: 'start' | 'update' | 'end', sector: 0..7, e: 0..1 拉伸进度, speed: 0..1 拖动速度 }
const BeforeTug = (() => {
  const FADE_IN = 0.16;        // 咬住边框进入（秒）
  const FADE_OUT = 0.20;       // 松手弹回（秒）
  const PERIOD_SLOW = 0.62;    // 慢拖一拍
  const PERIOD_FAST = 0.44;    // 快拖一拍
  const IMPACT_DUR = 0.12;     // 猛拉那一下的用力线持续
  const SWEAT_DUR = 0.12;      // 汗滴持续
  const PULL_DIST = 190;       // 拖 190px 拉满（与宿主 tugE 口径一致）
  const BLEND_DUR = 0.16;      // 方向切换时姿态交叉过渡时长（秒）
  const HALF_PI = Math.PI / 2;
  const DEG = Math.PI / 180;
  const S22 = Math.sin(22 * DEG);      // 与 rig 俯视仰角一致的投影常数（只用于算锚点偏移）
  const C22 = Math.cos(22 * DEG);
  const DIAG_ROLL = 30 * DEG;          // 斜向倾身角

  const S = {
    active: false, fading: false,
    sector: 0,                 // 目标扇区 0..7
    sectorFrom: 0, blend: 1,   // 方向切换过渡：从哪个扇区姿态过渡、进度 0..1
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
    if (S.active) {
      // 拖动中切方向：从当前显示的姿态（过渡中途取值更近的一端）交叉过渡到新方向
      const cur = S.blend < 0.5 ? S.sectorFrom : S.sector;
      S.sectorFrom = cur;
      S.sector = sec;
      S.blend = 0;
    } else {
      S.sector = sec;
      S.sectorFrom = sec;
      S.blend = 1;
    }
  }

  function onMessage(d) {
    if (!d || !d.phase) return;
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
        S.beat = 0; S.t = 0; S.impact = 0; S.sweat = 0;
        S.sectorFrom = S.sector; S.blend = 1;
        if (S.fade === 0) {
          S.e = S.eTarget; S.speed = S.speedTarget; S.k = 0;
        }
        soundStart();
        try { console.log('[tug] start sector=' + S.sector + ' e=' + S.eTarget.toFixed(2)); } catch (err) { }
      }
      S.active = true;
      S.fading = false;
    } else if (d.phase === 'end') {
      if (S.active) {
        S.active = false;
        S.fading = true;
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
    S.sector = 0; S.sectorFrom = 0; S.blend = 1;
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

  // 正脸姿态的锚点：让两前爪中点（pawY+4.6, pawZ）在倾身 roll 后正好落在指针上
  function faceAnchor(pawY, pawZ, roll) {
    const c = Math.cos(roll), s = Math.sin(roll);
    const py = pawY * c;                 // 前爪 x 对称 → 中点 x=0
    const sx = -(-pawY * s);             // px = -y*sin(roll)
    return { ax: -sx, ay: -(pawZ * S22 - py * C22) };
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
    const kick = Math.sin(t * 10) * 3.2 * k;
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
    const a = faceAnchor(pawY + 4.6, pawZ, roll);
    return { pose: p, ax: a.ax, ay: a.ay };
  }

  // ↓ / ↘ / ↙：正脸挂着 —— 前爪扒住指针、脸在边框下方、身体吊在下面拉长、后腿乱蹬
  function buildDownPose(k, t, impact, roll, sx) {
    const CP = window.CatPose;
    const trem = Math.sin(t * 46) * 0.35 * k;
    const kick = Math.sin(t * 10) * 5 * k;
    const pawX = 25, pawZ = 6;
    const pawY = 66 + 3 * k;
    const lean = sx * 5 * k;
    const chestY = 43 + 3 * k;
    const torso = 17 + 20 * k;
    const pelvisY = chestY - torso;
    const hindY = pelvisY - 30;
    const p = CP.make({
      root: { yaw: 0, pitch: 0, roll: roll, x: trem },
      pelvis: { x: lean * 2.2, y: pelvisY, z: 0 },
      chest: { x: lean, y: chestY, z: 4 },
      head: { x: lean * 0.5, y: 56 + 3 * k, z: 14, yaw: sx * 4 * DEG, pitch: (-12 - 4 * k) * DEG, roll: 0 },
      legFL: { x: pawX, y: pawY, z: pawZ, curl: 0.35 },
      legFR: { x: -pawX, y: pawY, z: pawZ, curl: 0.35 },
      legBL: { x: 13.5, y: hindY + kick, z: 0, curl: 0.5 + 0.2 * k },
      legBR: { x: -13.5, y: hindY - kick, z: 0, curl: 0.5 + 0.2 * k },
      tail: { lift: (-82 - 8 * k) * DEG, curlUp: (18 + 12 * k) * DEG, side: 0, curlSide: (20 + 18 * Math.sin(t * 3)) * DEG, wave: 0.25 * k, phase: t * 6, ground: 0 },
      shadow: { alpha: 0.75 - 0.15 * k, scale: 0.9 - 0.1 * k }
    });
    faceOf(p, k);
    if (impact > 0) { p.fx.impactL = impact * 0.7; p.fx.impactR = impact; }
    const a = faceAnchor(pawY + 4.6, pawZ, roll);
    return { pose: p, ax: a.ax, ay: a.ay };
  }

  // 单个扇区的姿态 + 锚点（锚点 = 相对指针的屏幕偏移，单位与姿态一致，乘 scale 后用）
  function buildSector(sector, k, t, impact) {
    if (sector === 1) return buildDownPose(k, t, impact, +DIAG_ROLL, +1);   // ↘
    if (sector === 2) return buildDownPose(k, t, impact, 0, 0);              // ↓
    if (sector === 3) return buildDownPose(k, t, impact, -DIAG_ROLL, -1);    // ↙
    if (sector === 5) return buildUpPose(k, t, impact, +DIAG_ROLL, -1);      // ↖
    if (sector === 6) return buildUpPose(k, t, impact, 0, 0);                // ↑
    if (sector === 7) return buildUpPose(k, t, impact, -DIAG_ROLL, +1);      // ↗
    if (sector === 0) {                                                      // →
      return { pose: buildPose(k, t, impact, 1, -1), ax: (50 + 21 * k), ay: 19 };
    }
    return { pose: buildPose(k, t, impact, 1, +1), ax: -(50 + 21 * k), ay: 19 };  // ←
  }

  // 方向切换过渡：from → to 按 w（已 smoothstep）交叉
  function buildBlended(k, t, impact, from, to, w) {
    if (from === to || w >= 0.999) return buildSector(to, k, t, impact);
    const a = buildSector(from, k, t, impact);
    const b = buildSector(to, k, t, impact);
    return {
      pose: window.CatPose.lerp(a.pose, b.pose, w),
      ax: a.ax + (b.ax - a.ax) * w,
      ay: a.ay + (b.ay - a.ay) * w
    };
  }

  // ------------------------------------------------------------------
  // 每帧推进。返回 null（完全不在动作中）或
  //   { fade, sweat, k, impact, sector, pose, ax, ay }：
  //   fade 0..1：姿态/位置过渡权重（已被 smoothstep）
  //   pose：当前拔河姿态（方向切换时已交叉混合）；ax/ay：锚点相对指针的偏移（单位 × scale）
  // ------------------------------------------------------------------
  function update(dt) {
    if (!S.active && !S.fading) return null;
    if (!(dt > 0)) dt = 0.016;

    // 方向切换过渡进度
    if (S.blend < 1) S.blend = Math.min(1, S.blend + dt / BLEND_DUR);

    // 拉伸进度 / 速度的平滑跟踪
    S.e += (S.eTarget - S.e) * (1 - Math.exp(-dt / 0.08));
    S.speed += (S.speedTarget - S.speed) * (1 - Math.exp(-dt / 0.12));

    if (S.active) {
      const period = PERIOD_SLOW + (PERIOD_FAST - PERIOD_SLOW) * S.speed;
      S.t += dt;
      const before = S.beat;
      S.beat = (S.beat + dt / period) % 1;
      // 猛拉那一拍：beat 越过 0.5（b 从蓄力到峰值的中段）→ 用力线 + 两颗汗滴
      if (before < 0.5 && S.beat >= 0.5) { S.impact = 1; S.sweat = 1; }
      const b = 0.5 - 0.5 * Math.cos(S.beat * Math.PI * 2);
      // 拉伸量 = 进度主导（0.30 → 1.0）× 节拍脉动（0.66 → 1.0）
      const kT = (0.30 + 0.70 * S.e) * (0.66 + 0.34 * b);
      S.k += (kT - S.k) * (1 - Math.exp(-dt / 0.055));
      S.fade = Math.min(1, S.fade + dt / FADE_IN);
      if (S.impact > 0) S.impact = Math.max(0, S.impact - dt / IMPACT_DUR);
      if (S.sweat > 0) S.sweat = Math.max(0, S.sweat - dt / SWEAT_DUR);
    } else {
      S.fade -= dt / FADE_OUT;
      if (S.fade <= 0) {
        S.fade = 0; S.fading = false; S.impact = 0; S.sweat = 0; S.k = 0;
        return null;
      }
    }

    const bl = buildBlended(S.k, S.t, S.impact, S.sectorFrom, S.sector, smooth(S.blend));
    return {
      fade: smooth(S.fade), sweat: S.sweat, k: S.k, impact: S.impact,
      sector: S.sector, pose: bl.pose, ax: bl.ax, ay: bl.ay
    };
  }

  // 两颗汗滴：在「指针为原点」的屏幕坐标系里画（不随方向旋转），往左上、右上飞溅
  function drawSweat(ctx, scale, alpha) {
    if (!(alpha > 0.01)) return;
    const s = (scale || 1) / 1.35;      // 设计稿按 1.35 倍缩放绘制
    ctx.save();
    ctx.strokeStyle = 'rgba(190,235,255,' + (0.95 * alpha).toFixed(3) + ')';
    ctx.lineWidth = Math.max(2, 4 * s);
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-24 * s, 2 * s);
    ctx.lineTo(-36 * s, -24 * s);
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(22 * s, 0);
    ctx.lineTo(32 * s, -26 * s);
    ctx.stroke();
    ctx.restore();
  }

  return {
    onMessage: onMessage,
    update: update,
    buildPose: buildPose,
    buildSector: buildSector,
    drawSweat: drawSweat,
    reset: reset,
    setSound: function (v) { soundOn = !!v; },
    get active() { return S.active || S.fading; },
    get dragging() { return S.active; },
    get state() { return S; },
    PULL_DIST: PULL_DIST,
    HALF_PI: HALF_PI
  };
})();

window.BeforeTug = BeforeTug;