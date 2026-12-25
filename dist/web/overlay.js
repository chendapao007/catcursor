'use strict';

(() => {
  const canvas = document.getElementById('c');
  const ctx = canvas.getContext('2d');

  const cfg = { paused: false, coat: 'black', scale: 0.95, sound: true };

  let ctrl = null;
  let curScale = cfg.scale;
  let px = 0;
  let py = 0;
  let hasPointer = false;
  let lastFrame = performance.now();

  function resize() {
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const w = Math.max(1, window.innerWidth);
    const h = Math.max(1, window.innerHeight);
    const cw = Math.round(w * dpr);
    const ch = Math.round(h * dpr);
    if (canvas.width !== cw || canvas.height !== ch) {
      canvas.width = cw;
      canvas.height = ch;
    }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  function tugting() {
    return !!(window.CatTug && window.CatTug.active);
  }

  function ensureController() {
    if (ctrl) return;
    try {
      ctrl = window.CatController.create({ x: px, y: py, scale: cfg.scale, reducedMotion: false });
    } catch (err) {
      ctrl = null;
      return;
    }
    curScale = cfg.scale;
    resize();
    ctrl.setBounds(window.innerWidth, window.innerHeight);
    if (window.CatRig.COATS[cfg.coat]) window.CatRig.coat = cfg.coat;

    ctrl.on('state', (e) => {
      // 拔河动作期间状态机还在后台跑，但它状态变化的音效不要掺进来
      if (!tugting()) {
        try { window.Sound.onState(e.state, e.prev); } catch (err) { /* ignore */ }
      }
      console.log('[state] ' + e.state + ' <- ' + e.prev);
    });
    ctrl.on('meow', (e) => {
      if (cfg.sound) window.Sound.meow(e && e.loud);
    });
    ctrl.on('hit', () => {
      if (!tugting() && cfg.sound) window.Sound.swat();
    });
  }

  function applyConfig(next) {
    if (!next) return;
    Object.assign(cfg, next);
    if (window.CatRig && window.CatRig.COATS[cfg.coat]) window.CatRig.coat = cfg.coat;
    window.Sound.setEnabled(cfg.sound);
    if (window.CatTug && window.CatTug.setSound) window.CatTug.setSound(cfg.sound);
    if (ctrl && cfg.scale !== curScale) {
      ctrl.setScale(cfg.scale);
      curScale = cfg.scale;
    }
    if (cfg.paused) {
      if (window.CatTug && window.CatTug.reset) window.CatTug.reset();
      ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);
    }
  }

  function drawDot(x, y) {
    // Same as the site's #dot: 16px black dot with a 3px white ring.
    ctx.beginPath();
    ctx.arc(x, y, 8, 0, Math.PI * 2);
    ctx.fillStyle = '#ffffff';
    ctx.fill();
    ctx.beginPath();
    ctx.arc(x, y, 5, 0, Math.PI * 2);
    ctx.fillStyle = '#050505';
    ctx.fill();
  }

  // 「拔河猫」绘制（8 方向）：
  //   局部坐标系：原点 = 指针，+x 轴指向「猫 → 指针」。
  //   猫整体站在拖动方向那一侧（向左拖 → 猫在指针左边，向右拖 → 右边，以此类推），
  //   面朝指针/边框、嘴咬住指针位置使劲，身体朝拖动方向拉长。
  //   拖动方向角 st.ang（屏幕坐标，0=→，顺时针每 45° 一档）只决定局部坐标系怎么转：
  //   rot = wrap(ang + π)，因为局部 +x 与拖动方向相反。
  //   过渡：fade 0→1 时旋转角 rot*fade 慢慢拧到位，姿态 CatPose.lerp(controller, 拔河, fade)，
  //   位置从 controller 当前位置线性过渡到局部锚点，到位后完全按拔河姿态画。
  function drawTug(view, tugInfo) {
    const tug = window.CatTug;
    const st = tug.state;
    const fade = tugInfo.fade;
    const sc = view.scale || curScale;
    // 地面投影：水平拖动（ang 0/π）最完整，垂直方向随 |cos| 减弱
    const shadowK = Math.abs(Math.cos(st.ang));
    const pullPose = tug.buildPose(st.k, st.t, st.impact, shadowK);

    const rot = window.CatPose.wrap(st.ang + Math.PI);
    const rotFade = rot * fade;
    const c = Math.cos(rotFade), s = Math.sin(rotFade);

    // 拔河锚点（最终局部坐标）：猫身在 -x 侧，嘴/鼻尖贴指针
    const ax = -(50 + 21 * st.k) * sc;
    const ay = 19 * sc;
    // 目标锚点的世界向量（相对指针），乘以最终旋转
    const cr = Math.cos(rot), sr = Math.sin(rot);
    const tx = ax * cr - ay * sr;
    const ty = ax * sr + ay * cr;
    // controller 当前锚点的世界向量
    const wx = view.x - px, wy = view.y - py;
    // 按 fade 混合，再转回「当前旋转帧」的局部坐标
    const bx = wx + (tx - wx) * fade;
    const by = wy + (ty - wy) * fade;
    const lx = bx * c + by * s;
    const ly = -bx * s + by * c;

    ctx.save();
    ctx.translate(px, py);
    ctx.rotate(rotFade);
    const pose = fade >= 0.999 ? pullPose : window.CatPose.lerp(view.pose, pullPose, fade);
    window.CatRig.draw(ctx, pose, { x: lx, y: ly, scale: sc });
    if (tugInfo.sweat > 0) tug.drawSweat(ctx, sc, tugInfo.sweat);
    ctx.restore();
  }

  function frame(now) {
    requestAnimationFrame(frame);
    const dt = Math.min(0.05, Math.max(0.001, (now - lastFrame) / 1000 || 0.016));
    lastFrame = now;

    if (cfg.paused || document.hidden || !ctrl || !hasPointer) return;

    let view;
    try {
      view = ctrl.update(dt, now);
    } catch (err) {
      return;
    }

    // 「拔河猫」：拖动窗口边/角改大小时，覆写姿态并把猫锚到指针（嘴咬住边框）
    const tug = window.CatTug;
    let tugInfo = null;
    if (tug) {
      tugInfo = tug.update(dt);
    }

    ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);
    drawDot(px, py);
    if (tugInfo && tug) {
      drawTug(view, tugInfo);
    } else {
      window.CatRig.draw(ctx, view.pose, { x: view.x, y: view.y, scale: view.scale });
    }
  }

  const api = window.catAPI;
  if (api) {
    api.onPointer((p) => {
      px = p.x;
      py = p.y;
      hasPointer = true;
      ensureController();
      if (ctrl) ctrl.pointerMove(px, py, performance.now());
    });

    api.onLeave(() => {
      if (ctrl) ctrl.pointerLeave();
    });

    api.onPress((e) => {
      if (window.CatTug && window.CatTug.dragging) return;
      px = e.x;
      py = e.y;
      hasPointer = true;
      ensureController();
      if (ctrl) ctrl.press(e.button, px, py, performance.now());
    });

    api.onScroll((e) => {
      if (window.CatTug && window.CatTug.dragging) return;
      if (ctrl) ctrl.scroll(e.dx, e.dy, performance.now());
    });

    api.onMeow((e) => {
      if (window.CatTug && window.CatTug.dragging) return;
      ensureController();
      if (ctrl) ctrl.meow(e && e.loud != null ? e.loud : 1);
    });

    if (api.onTug) {
      api.onTug((d) => {
        if (window.CatTug) window.CatTug.onMessage(d);
      });
    }

    api.onConfig((c) => applyConfig(c));
  }

  window.addEventListener('resize', resize);
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) window.Sound.onHidden();
    lastFrame = performance.now();
  });

  resize();
  requestAnimationFrame(frame);
})();