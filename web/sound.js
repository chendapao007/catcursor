'use strict';

// Tiny WebAudio synth for the optional sounds (meow, paw swat, sleeping purr).
const Sound = (() => {
  let ac = null;
  let enabled = true;
  let purr = null;
  let purrOn = false;

  function ensure() {
    if (!enabled) return null;
    try {
      if (!ac) {
        const AC = window.AudioContext || window.webkitAudioContext;
        if (!AC) return null;
        ac = new AC();
      }
      if (ac.state === 'suspended') ac.resume().catch(() => {});
      return ac;
    } catch (err) {
      return null;
    }
  }

  function noiseBuffer(ctx, seconds, brown) {
    const len = Math.max(1, Math.floor(ctx.sampleRate * seconds));
    const buf = ctx.createBuffer(1, len, ctx.sampleRate);
    const data = buf.getChannelData(0);
    let last = 0;
    for (let i = 0; i < len; i++) {
      const white = Math.random() * 2 - 1;
      if (brown) {
        last = (last + 0.02 * white) / 1.02;
        data[i] = last * 3.5;
      } else {
        data[i] = white;
      }
    }
    return buf;
  }

  function meow(loud) {
    try {
      meowSynth(loud);
    } catch (err) { /* never let an audio hiccup break the cat */ }
  }

  function meowSynth(loud) {
    const ctx = ensure();
    if (!ctx) return;
    const t0 = ctx.currentTime;
    const l = Math.max(0.15, Math.min(1, loud == null ? 1 : loud));
    const pitch = 0.94 + Math.random() * 0.14;

    const osc = ctx.createOscillator();
    osc.type = 'sawtooth';
    osc.frequency.setValueAtTime(430 * pitch, t0);
    osc.frequency.exponentialRampToValueAtTime(760 * pitch, t0 + 0.13);
    osc.frequency.exponentialRampToValueAtTime(660 * pitch, t0 + 0.26);
    osc.frequency.exponentialRampToValueAtTime(430 * pitch, t0 + 0.46);

    const lfo = ctx.createOscillator();
    lfo.frequency.value = 7.5;
    const lfoGain = ctx.createGain();
    lfoGain.gain.value = 14 * pitch;
    lfo.connect(lfoGain);
    lfoGain.connect(osc.frequency);

    const bp = ctx.createBiquadFilter();
    bp.type = 'bandpass';
    bp.Q.value = 1.6;
    bp.frequency.setValueAtTime(900 * pitch, t0);
    bp.frequency.exponentialRampToValueAtTime(1900 * pitch, t0 + 0.14);
    bp.frequency.exponentialRampToValueAtTime(1100 * pitch, t0 + 0.42);

    const g = ctx.createGain();
    g.gain.setValueAtTime(0.0001, t0);
    g.gain.exponentialRampToValueAtTime(0.22 * l, t0 + 0.045);
    g.gain.setValueAtTime(0.2 * l, t0 + 0.24);
    g.gain.exponentialRampToValueAtTime(0.0001, t0 + 0.5);

    osc.connect(bp);
    bp.connect(g);
    g.connect(ctx.destination);

    lfo.start(t0);
    osc.start(t0);
    lfo.stop(t0 + 0.55);
    osc.stop(t0 + 0.55);
  }

  function swat() {
    try {
      swatSynth();
    } catch (err) { /* ignore */ }
  }

  function swatSynth() {
    const ctx = ensure();
    if (!ctx) return;
    const t0 = ctx.currentTime;
    try {
      const src = ctx.createBufferSource();
      src.buffer = noiseBuffer(ctx, 0.12, false);
      const f = ctx.createBiquadFilter();
      f.type = 'lowpass';
      f.frequency.value = 650;
      f.Q.value = 0.8;
      const g = ctx.createGain();
      g.gain.setValueAtTime(0.0001, t0);
      g.gain.exponentialRampToValueAtTime(0.09, t0 + 0.012);
      g.gain.exponentialRampToValueAtTime(0.0001, t0 + 0.11);
      src.connect(f);
      f.connect(g);
      g.connect(ctx.destination);
      src.start(t0);
    } catch (err) { /* ignore */ }
  }

  function startPurr() {
    if (purrOn) return;
    const ctx = ensure();
    if (!ctx) return;
    purrOn = true;
    try {
      const src = ctx.createBufferSource();
      src.buffer = noiseBuffer(ctx, 2, true);
      src.loop = true;
      const lp = ctx.createBiquadFilter();
      lp.type = 'lowpass';
      lp.frequency.value = 240;
      lp.Q.value = 0.6;
      const g = ctx.createGain();
      g.gain.value = 0;
      const lfo = ctx.createOscillator();
      lfo.type = 'sine';
      lfo.frequency.value = 23;
      const lfoGain = ctx.createGain();
      lfoGain.gain.value = 0.055;
      lfo.connect(lfoGain);
      lfoGain.connect(g.gain);
      src.connect(lp);
      lp.connect(g);
      g.connect(ctx.destination);
      const t = ctx.currentTime;
      g.gain.setValueAtTime(0, t);
      g.gain.linearRampToValueAtTime(0.06, t + 0.4);
      src.start(t);
      lfo.start(t);
      purr = { src: src, lfo: lfo, g: g };
    } catch (err) {
      purrOn = false;
    }
  }

  function stopPurr() {
    if (!purrOn) return;
    purrOn = false;
    try {
      const p = purr;
      purr = null;
      if (p) {
        p.src.stop();
        p.lfo.stop();
        p.src.disconnect();
        p.g.disconnect();
      }
    } catch (err) { /* ignore */ }
  }

  function setEnabled(v) {
    enabled = !!v;
    if (!enabled) stopPurr();
  }

  function onState(state) {
    if (state === 'sleep') startPurr();
    else stopPurr();
  }

  function onHidden() {
    stopPurr();
  }

  return {
    meow: meow,
    swat: swat,
    setEnabled: setEnabled,
    onState: onState,
    onHidden: onHidden
  };
})();

window.Sound = Sound;