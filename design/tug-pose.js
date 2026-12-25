(function () {
  'use strict';
  // 「拔河猫」姿态原型 —— 设计稿用参考实现（实装时整理为 web/tug.js 的 CatTug）
  // k: 0..1 用力/拉长强度；dir: +1 面朝右（向右拖），-1 面朝左（向左拖）；tSec 用于尾巴与轻微抖动相位
  window.CatTugPose = {
    pose: function (k, dir, tSec, opts) {
      opts = opts || {};
      var CP = window.CatPose;
      var t = tSec || 0;
      var trem = opts.tremor === false ? 0 : Math.sin(t * 46) * 0.35 * k;
      var p = CP.make({
        root: { yaw: (dir < 0 ? -1 : 1) * 1.57, pitch: -0.02 - 0.06 * k, x: trem },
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
      if (opts.impact) p.fx.impactR = opts.impact;
      return p;
    }
  };
})();
