'use strict';

// 「拔河猫」—— 拖动窗口边/角调整大小时的动作（8 方向版）。
// 设计稿：design\拖动窗口大小-动作设计稿.md（分镜 / 关键帧 / 参数表），姿态公式沿用 design\tug-pose.js。
// 宿主（TrayContext.SendTug）通过 catAPI.onTug 推 cc:tug 消息驱动本模块：
//   { phase: 'start' | 'update' | 'end', sector: 0..7, e: 0..1 拉伸进度, speed: 0..1 拖动速度 }
//   sector（屏幕坐标，y 向下）：0→ 1↘ 2↓ 3↙ 4← 5↖ 6↑ 7↗（每 45° 一个方向）
// 方向处理：猫始终用「侧视面朝 +x」的同一套拔河姿态，由 overlay.js 在以指针为原点的坐标系里
// 按拖动方向整体旋转绘制（+x 轴对准拖动方向）。方向切换时角度做最短弧平滑（τ≈70ms），
// 进入/退出时旋转角随 fade 淡入淡出，所以不会像左右翻转那样突然“翻面”。
const CatTug = (() => {
  const FADE_IN = 0.16;        // 咬住边框进入（秒）
  const FADE_OUT = 0.20;       // 松手弹回（秒）
  const PERIOD_SLOW = 0.62;    // 慢拖一拍
  const PERIOD_FAST = 0.44;    // 快拖一拍
  const IMPACT_DUR = 0.12;     // 猛拉那一下的用力线持续
  const SWEAT_DUR = 0.12;      // 汗滴持续
  const PULL_DIST = 190;       // 拖 190px 拉满（与宿主 tugE 口径一致）
  const ANG_TAU = 0.07;        // 方向角平滑时间常数（秒）
  const HALF_PI = Math.PI / 2;

  const S = {
    active: false, fading: false,
    sector: 0,                 // 目标扇区 0..7
    ang: 0, angTarget: 0,      // 当前/目标方向角（弧度）
    eTarget: 0, speedTarget: 0,
    e: 0, speed: 0,
    t: 0, beat: 0, k: 0, fade: 0,
    impact: 0, sweat: 0
  };

  let soundOn = true;

  const clamp01 = (v) => (v < 0 ? 0 : v > 1 ? 1 : v);
  const smooth = (v) => v * v * (3 - 2 * v);
  const wrapAngle = (a) => {
    while (a > Math.PI) a -= Math.PI * 2;
    while (a < -Math.PI) a += Math.PI * 2;
    return a;
  };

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
  function onMessage(d) {
    if (!d || !d.phase) return;
    if (typeof d.sector === 'number') {
      S.sector = ((Math.round(d.sector) % 8) + 8) % 8;
      S.angTarget = S.sector * (Math.PI / 4);
    } else if (d.dir === 1 || d.dir === -1) {
      // 兼容旧版左右方向消息
      S.sector = d.dir > 0 ? 0 : 4;
      S.angTarget = d.dir > 0 ? 0 : Math.PI;
    }
    if (typeof d.e === 'number') S.eTarget = clamp01(d.e);
    if (typeof d.speed === 'number') S.speedTarget = clamp01(d.speed);
    if (d.phase === 'start') {
      if (!S.active) {
        S.beat = 0; S.t = 0; S.impact = 0; S.sweat = 0;
        if (S.fade === 0) {
          // 全新开始：直接对到当前方向（视觉上旋转角受 fade 控制，仍然是从原姿态转过去）
          S.e = S.eTarget; S.speed = S.speedTarget; S.k = 0; S.ang = S.angTarget;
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
    S.sector = 0; S.ang = 0; S.angTarget = 0;
  }

  // ------------------------------------------------------------------
  // 姿态（始终是「侧视面朝 +x」的拔河姿态）：k 0..1 拉伸强度，tSec 相位（颤抖/尾巴）
  // shadowK 0..1：水平方向 1、垂直方向 0 —— 垂直/斜向时减弱（旋转后会显得不自然的）地面投影
  // ------------------------------------------------------------------
  function buildPose(k, tSec, impact, shadowK) {
    const CP = window.CatPose;
    const t = tSec || 0;
    const trem = Math.sin(t * 46) * 0.35 * k;
    const p = CP.make({
      root: { yaw: 1.57, pitch: -0.02 - 0.06 * k, x: trem },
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

  // ------------------------------------------------------------------
  // 每帧推进。返回 null（完全不在动作中）或 { fade, sweat, k, ang, impact }：
  //   fade 0..1：姿态/位置/旋转过渡权重（已被 smoothstep）
  //   sweat 0..1：汗滴透明度
  //   ang：当前平滑后的拖动方向角（弧度）
  // ------------------------------------------------------------------
  function update(dt) {
    if (!S.active && !S.fading) return null;
    if (!(dt > 0)) dt = 0.016;

    // 方向角：最短弧平滑（扇区切换时整体旋转过去，而不是瞬切）
    const da = wrapAngle(S.angTarget - S.ang);
    S.ang += da * (1 - Math.exp(-dt / ANG_TAU));
    if (Math.abs(S.angTarget - S.ang) < 0.002) S.ang = S.angTarget;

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
      // 拉伸量 = 进度主导（0.30 → 1.0）× 节拍脉动（0.66 → 1.0），比原来更「越拖越长」、脉动更柔和不跳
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

    return { fade: smooth(S.fade), sweat: S.sweat, k: S.k, ang: S.ang, impact: S.impact };
  }

  // 两颗汗滴（与设计稿 ③ 同一位置关系）。在「指针为原点、+x 为拖动方向」的局部坐标系里绘制。
  function drawSweat(ctx, scale, alpha) {
    if (!(alpha > 0.01)) return;
    const s = (scale || 1) / 1.35;      // 设计稿按 1.35 倍缩放绘制
    ctx.save();
    ctx.strokeStyle = 'rgba(190,235,255,' + (0.95 * alpha).toFixed(3) + ')';
    ctx.lineWidth = Math.max(2, 4 * s);
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-26 * s, 6 * s);
    ctx.lineTo((-26 - 11.7) * s, (6 - 26) * s);
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(-13 * s, 8 * s);
    ctx.lineTo(-26 * s, (8 - 20.8) * s);
    ctx.stroke();
    ctx.restore();
  }

  return {
    onMessage: onMessage,
    update: update,
    buildPose: buildPose,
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

window.CatTug = CatTug;