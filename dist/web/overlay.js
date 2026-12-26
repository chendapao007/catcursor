'use strict';

(() => {
  const canvas = document.getElementById('c');
  const ctx = canvas.getContext('2d', { willReadFrequently: true });

  const cfg = { paused: false, coat: 'black', scale: 0.95, sound: true };

  let ctrl = null;
  const life = window.CatLife.create();
  const pursuit = window.CatPursuit.create(Math.random,life);
  life.configure(cfg.coat);
  let curScale = cfg.scale;
  let px = 0;
  let py = 0;
  let hasPointer = false;
  let lastFrame = performance.now();

  const bridge = window.chrome.webview;
  let pixels, dpi, width, height, side;
  let drawnX,drawnY;
  function onCat(x,y) {
    // This buffer still contains the previous completed sprite. Sample it
    // before the native host cuts out the tiny click-through hole.
    const col=Math.round(x*dpi)-drawnX, row=Math.round(y*dpi)-drawnY;
    return col>=0 && row>=0 && col<side && row<side &&
      (pixels[row*side+col]>>>24)>205;
  }
  bridge.addEventListener('sharedbufferreceived', e => {
    const meta = e.additionalData;
    dpi = meta.dpi;
    width = meta.width / dpi;
    height = meta.height / dpi;
    pursuit.configure(width, height, cfg.scale);
    side = meta.side;
    canvas.width = canvas.height = side;
    pixels = new Uint32Array(e.getBuffer());
    bridge.postMessage('sprite-ready');
  });

  // Convert canvas RGBA to the premultiplied BGRA expected by UpdateLayeredWindow.
  function copyFrame() {
    const src = ctx.getImageData(0, 0, side, side).data;
    for (let i = 0, j = 0; i < pixels.length; i++, j += 4) {
      const a = src[j + 3];
      pixels[i] = a === 0 ? 0 : (a << 24) |
        ((src[j] * a / 255) << 16) | ((src[j + 1] * a / 255) << 8) | (src[j + 2] * a / 255);
    }
  }

  function tugting() {
    return !!(window.CatTug && window.CatTug.active);
  }

  function ensureController() {
    if (ctrl) return;
    pursuit.configure(width, height, cfg.scale);
    const start = pursuit.steerTarget(px, py);
    try {
      ctrl = window.CatController.create({ x: start.x, y: start.y, scale: cfg.scale, reducedMotion: false });
    } catch (err) {
      ctrl = null;
      return;
    }
    curScale = cfg.scale;
    ctrl.setBounds(width, height);
    pursuit.bindController(ctrl);
    if (window.CatRig.COATS[cfg.coat]) window.CatRig.coat = cfg.coat;

    ctrl.on('state', (e) => {
      // 拔河动作期间状态机还在后台跑，但它状态变化的音效不要掺进来
      if (!tugting() && pursuit.task?.kind!=='play') {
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
    pursuit.input(performance.now());
    Object.assign(cfg, next);
    pursuit.configure(width, height, cfg.scale);
    life.configure(cfg.coat, cfg.mood);
    if (window.CatRig && window.CatRig.COATS[cfg.coat]) window.CatRig.coat = cfg.coat;
    window.Sound.setEnabled(cfg.sound);
    if (window.CatTug && window.CatTug.setSound) window.CatTug.setSound(cfg.sound);
    if (ctrl && cfg.scale !== curScale) {
      ctrl.setScale(cfg.scale);
      curScale = cfg.scale;
    }
    if (cfg.paused) {
      pursuit.reset();
      life.reset();
      if (window.CatTug && window.CatTug.reset) window.CatTug.reset();
      ctx.clearRect(0, 0, width, height);
    }
  }

  // 「拔河猫」绘制（8 方向 · 专属姿态版）：
  //   不再旋转画布 —— 每个方向由 CatTug.update 给出专属姿态 pose 和锚点偏移 (ax, ay)（单位为姿态单位，×scale 后
  //   就是相对指针的屏幕偏移），猫永远正着画，影子/汗滴/重力方向和屏幕一致。
  //   猫站在拖动方向那一侧（← 猫在左、→ 猫在右、↑ 在指针上方撑起、↓ 在指针下方吊着，斜向按对角线倾身）。
  //   过渡：fade 0→1 时位置从 controller 当前位置（相对指针 wx,wy）线性过渡到锚点 (ax,ay)，
  //   姿态由 displayPose 控制前爪绕开脸颊；方向中途切换的姿态交叉在 CatTug 内部完成。
  function drawTug(view, tugInfo) {
    const tug = window.CatTug;
    const fade = tugInfo.fade;
    const sc = view.scale || curScale;
    // 目标锚点、controller 当前位置，都换算成「相对指针」的屏幕偏移
    const tx = tugInfo.ax * sc, ty = tugInfo.ay * sc;
    const wx = view.x - px, wy = view.y - py;
    const bx = wx + (tx - wx) * fade;
    const by = wy + (ty - wy) * fade;

    ctx.save();
    ctx.translate(px, py);
    const pose = tug.displayPose(view.pose, tugInfo);
    // During a turn the raised paws can cross the path of a droplet.
    if (tugInfo.sweat > 0) tug.drawSweat(ctx, sc, tugInfo.sweat);
    window.CatRig.draw(ctx, pose, { x: bx, y: by, scale: sc });
    ctx.restore();
  }

  function frame(now) {

    const dt = Math.min(0.05, Math.max(0.001, (now - lastFrame) / 1000 || 0.016));
    lastFrame = now;

    if (cfg.paused || !pixels || !ctrl || !hasPointer) return;

    let view;
    try {
      view = pursuit.advance(dt, now);
    } catch (err) {
      return;
    }

    // 「拔河猫」：拖动窗口边/角改大小时，覆写姿态并把猫锚到指针（两只前爪之间）
    const tug = window.CatTug;
    let tugInfo = null;
    if (tug) {
      tugInfo = tug.update(dt, life.tempo);
    }
    const playing=pursuit.task?.kind==='play';
    if (playing || pursuit.task?.kind==='dodge') life.interrupt();
    view = life.update(view, dt, !!tugInfo, width, height, pursuit.point || view.hotspot);
    view = pursuit.update(view, now, width, height, !!tugInfo, onCat);
    if (pursuit.retarget) {
      ctrl.pointerMove(pursuit.retarget.x, pursuit.retarget.y, now);
      pursuit.retarget = null;
    }
    if (!playing && pursuit.task?.kind==='play') ctrl.trigger('idle');

    let cx = view.x, cy = view.y;
    if (view.ball) {
      // Keep both players inside the small native sprite during a long shot.
      const margin=side/(2*dpi)-12*view.scale;
      cx=Math.min(view.ball.x+margin,Math.max(view.ball.x-margin,cx));
      cy=Math.min(view.ball.y+margin,Math.max(view.ball.ground-margin,cy-30*view.scale));
    }
    if (tugInfo) {
      cx += (px + tugInfo.ax * view.scale - cx) * tugInfo.fade;
      cy += (py + tugInfo.ay * view.scale - cy) * tugInfo.fade;
    }
    const x = Math.round(cx * dpi - side / 2);
    const y = Math.round(cy * dpi - side / 2);
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.clearRect(0, 0, side, side);
    ctx.setTransform(dpi, 0, 0, dpi, -x, -y);
    if (tugInfo && tug) {
      drawTug(view, tugInfo);
    } else {
      window.CatRig.draw(ctx, view.pose, { x: view.x, y: view.y, scale: view.scale });
      window.CatPursuit.drawShadow(ctx,view.ball,view.scale);
    }
    copyFrame();
    drawnX=x;
    drawnY=y;
    let packet=':' + x + ':' + y;
    if (view.ball) {
      const bx=Math.max(0,Math.min(Math.round(width*dpi)-1,Math.round(view.ball.x*dpi)));
      const by=Math.max(0,Math.min(Math.round(height*dpi)-1,Math.round(view.ball.y*dpi)));
      packet+=':'+bx+':'+by;
    }
    return packet;
  }

  // One outstanding frame. The host reads the buffer before requesting the next.
  bridge.addEventListener('message', e => {
    if (!e.data || e.data.ch !== 'cc:frame') return;
    let result = '';
    try { result = frame(performance.now()) || ''; }
    finally { bridge.postMessage('frame:' + e.data.data + result); }
  });

  const api = window.catAPI;
  if (api) {
    api.onPointer((p) => {
      px = p.x;
      py = p.y;
      hasPointer = true;
      ensureController();
      const now=performance.now();
      const t = pursuit.pointer(px,py,now,!!p.held,!!p.interrupt);
      if (ctrl && t) ctrl.pointerMove(t.x, t.y, now);
    });

    api.onLeave(() => {
      pursuit.reset();
      hasPointer=false;
      life.reset();
      if (ctrl) ctrl.pointerLeave();
      ctrl = null;
      window.Sound.onHidden();
    });

    api.onPress((e) => {
      const now = performance.now();
      if (window.CatTug && window.CatTug.dragging) return;
      life.interrupt();
      px = e.x;
      py = e.y;
      hasPointer = true;
      ensureController();
      if (ctrl) pursuit.press(px, py, now, e.button);
    });

    api.onScroll((e) => {
      pursuit.input(performance.now());
      if (window.CatTug && window.CatTug.dragging) return;
      life.interrupt();
      // Windows reports wheel-up as positive. The controller uses positive Y down.
      if (ctrl) ctrl.scroll(e.dx, -e.dy, performance.now());
    });

    api.onMeow((e) => {
      // Double-click meows arrive immediately after the second press.
      if (!pursuit.clickAt) pursuit.input(performance.now());
      if (window.CatTug && window.CatTug.dragging) return;
      life.interrupt();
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

})();
