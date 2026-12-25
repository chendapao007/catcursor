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
      try { window.Sound.onState(e.state, e.prev); } catch (err) { /* ignore */ }
      console.log('[state] ' + e.state + ' <- ' + e.prev);
    });
    ctrl.on('meow', (e) => {
      if (cfg.sound) window.Sound.meow(e && e.loud);
    });
    ctrl.on('hit', () => {
      if (cfg.sound) window.Sound.swat();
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
      if (tugInfo) {
        const st = tug.state;
        const pullPose = tug.buildPose(st.k, st.dir, st.t, st.impact);
        view.pose = window.CatPose.lerp(view.pose, pullPose, tugInfo.fade);
        const sc = view.scale || curScale;
        const pinX = px - st.dir * (50 + 21 * st.k) * sc;
        const pinY = py + 19 * sc;
        view.x = view.x + (pinX - view.x) * tugInfo.fade;
        view.y = view.y + (pinY - view.y) * tugInfo.fade;
      }
    }

    ctx.clearRect(0, 0, window.innerWidth, window.innerHeight);
    drawDot(px, py);
    window.CatRig.draw(ctx, view.pose, { x: view.x, y: view.y, scale: view.scale });
    if (tugInfo && tugInfo.sweat > 0 && tug) {
      tug.drawSweat(ctx, px, py, view.scale, tug.state.dir, tugInfo.sweat);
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