'use strict';

// One instance per display. All timings are seconds, offsets are in model units.
// The controller owns movement and hit testing. Only the rendered pose is layered.
window.CatLife = (() => {
  const TAU = 2 * Math.PI;
  const clamp = (x, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, x));
  const smooth = (x, lo, hi) => {
    const u = clamp((x - lo) / (hi - lo));
    return u * u * (3 - 2 * u);
  };
  const gate = (t, a, b, c, d) => smooth(t, a, b) * (1 - smooth(t, c, d));
  const pulse = (t, center, width) => Math.exp(-(((t - center) / width) ** 2));
  const sin = (t, n = 1) => Math.sin(t * TAU * n);
  const wrap = x => Math.atan2(Math.sin(x), Math.cos(x));
  const clip = (name, t) => CatClips.clips[name].pose(t);
  const blend = CatPose.lerp;
  const duration = {
    loaf: 5, knead: 4.7, wash: 5, stretch: 4, hunt: 3.3, yawn: 3.6,
    chase: 4, dream: 5.5, rub: 6.1, belly: 5, talk: 2.6, tilt: 3, pounce: 3.2
  };
  // Baseline energy, curiosity, excitement, affection, drowsiness, then favorites.
  const traits = {
    black:   [62, 85, 34, 24, 24, 'hunt', 'wash', 'stretch'],
    orange:  [38, 45, 24, 64, 65, 'yawn', 'loaf', 'dream'],
    british: [43, 49, 22, 51, 44, 'loaf', 'wash', 'yawn'],
    siamese: [79, 78, 62, 74, 16, 'talk', 'rub', 'hunt'],
    ragdoll: [44, 58, 31, 94, 39, 'rub', 'knead', 'loaf'],
    silver:  [94, 80, 70, 46, 12, 'pounce', 'stretch', 'chase'],
    calico:  [75, 94, 57, 57, 22, 'chase', 'wash', 'hunt'],
    tuxedo:  [80, 73, 77, 66, 26, 'belly', 'chase', 'knead']
  };

  function dream(p, t) {
    const twitch = pulse(t, .27, .025) + pulse(t, .34, .02) + pulse(t, .77, .042);
    p.earR.splay += .55 * twitch;
    p.legFR.y += 6 * twitch;
    p.legFR.x -= 4 * twitch;
    p.tail.curlUp += .24 * twitch;
  }

  function loaf(t) {
    const p = clip('sleep', t);
    Object.assign(p.root, { yaw: -.28, squash: 1 });
    Object.assign(p.head, { y: 32, z: 18, x: 0, yaw: .36, pitch: 0, roll: .05 });
    Object.assign(p.chest, { y: 16, z: 9 });
    p.legFL.x = 7;
    p.legFR.x = -7;
    p.legFL.z = p.legFR.z = 12;
    p.eyes.open = .18;
    p.eyes.happy = .55;
    p.fx.zzz = 0;
    return p;
  }

  // Walk a path in the rig's horizontal X/Z plane. Each paw keeps the same
  // world-space contact from touchdown to liftoff, even around a tight turn.
  const paws = [['legFL', .12], ['legFR', .62], ['legBL', .86], ['legBR', .36]];
  const floorY = CatRig.project({x:0, y:0, z:1}).y;
  function walkPath(t, cycles, path) {
    const phase = clamp(t) * (cycles + 1.4) - .7;
    const at = step => path(clamp(step / cycles));
    const body = at(phase);
    const c = Math.cos(body.yaw), s = Math.sin(body.yaw);
    const motion = gate(phase, -.7, .2, cycles - .2, cycles + .7);
    const p = blend(clip('idle', 0), clip('walk', (phase + 1 - .12) % 1), motion);
    Object.assign(p.root, body);
    for (const [key, offset] of paws) {
      const center = Math.round(phase - offset) + offset;
      const fx = key[4] === 'L' ? 10 : -10, fz = key[3] === 'F' ? 17 : -17;
      function plant(step) {
        const b = at(step), cos = Math.cos(b.yaw), sin = Math.sin(b.yaw);
        return { x: b.x + fx * cos + fz * sin, z: b.z + fz * cos - fx * sin };
      }
      const a = plant(center - .5), b = plant(center + .5);
      const u = smooth(phase - center, -.19, .19);
      const lift = Math.sin(Math.PI * u) * clamp(Math.hypot(b.x - a.x, b.z - a.z) / 23);
      const x = a.x + (b.x - a.x) * u - body.x;
      const z = a.z + (b.z - a.z) * u - body.z;
      Object.assign(p[key], { x: x * c - z * s, z: z * c + x * s, y: 10 * lift, curl: .62 * lift });
    }
    return p;
  }

  function rubPose(t, side, low = 0) {
    const p = clip('idle', 0), lean = gate(t, 0, .22, .78, 1);
    const sway = sin(t, 2);
    p.head.x += side * (6 + 3 * sway) * lean;
    p.head.yaw = -side * .38 * lean;
    p.head.roll = side * .32 * sin(t, 3) * lean;
    p.head.y -= (15 + 16 * low - (5 - 3 * low) * sway) * lean;
    p.head.z += (4 + 6 * low) * lean;
    p.chest.y -= (9 + 7 * low) * lean;
    p.chest.x += side * 4 * lean;
    p.pelvis.y -= 4 * lean;
    p.eyes.open = 1 - lean;
    p.eyes.happy = lean;
    p.tail.curlSide += .44 * sin(t);
    p.fx.hearts = .8 * lean;
    return p;
  }

  // Pick the contact point once. The head must be free to move relative
  // to the planted feet while rubbing. Only the approach and return travel.
  function rubRoute(view, width, height, side) {
    const { x, y, scale, hotspot, pose } = view;
    const head = CatRig.project(CatRig.solve(rubPose(.5, side)).head);
    const ahead = (hotspot.y - y) / scale;
    const reach = ahead - head.y;
    // With a trailing offset the real point is farther forward than the
    // controller target. Keep the paws back and lower the cheek toward it.
    const limit = ahead > 20 ? Math.min(48,ahead-22) : 48;
    const dy = clamp(reach,
      Math.max(-40, Math.min(0, 82 - y / scale)), Math.min(limit, Math.max(0, (height - y) / scale - 12)));
    const low = smooth(reach - dy, 0, 22);
    const dx = clamp((hotspot.x - x) / scale - head.x - (18 - 9 * low) * side,
      Math.max(-38, Math.min(0, 35 - x / scale)), Math.min(38, Math.max(0, (width - x) / scale - 35)));
    return { x: dx, z: dy / floorY, yaw: wrap(pose.root.yaw), low };
  }

  function rub(t, side, route) {
    const { x, z, yaw } = route;
    const distance = Math.hypot(x, z);
    const heading = clamp(Math.atan2(x, z), -.9, .9);
    if (distance < 6) return rubPose(t, side, route.low);
    const cycles = Math.max(1, distance / 38);
    if (t < .32) {
      return walkPath((t - .1) / .22, cycles + .65, u => ({
        x: x * u, z: z * u,
        yaw: yaw + wrap(heading - yaw) * smooth(u, 0, .5) - heading * smooth(u, .65, 1)
      }));
    }
    if (t < .6) {
      const p = rubPose((t - .32) / .28, side, route.low);
      Object.assign(p.root, { x, z });
      return p;
    }
    // For one short step just back up. Otherwise pivot, walk home and
    // turn to the controller's resting direction before the final sit.
    const back = distance < 30 ? 0 : wrap(heading + Math.PI);
    const turn = Math.abs(back) * .88, settle = Math.abs(wrap(yaw - back)) * .88;
    const length = turn + cycles + settle;
    return walkPath((t - .6) / .3, length, u => {
      const d = u * length, left = 1 - clamp((d - turn) / cycles);
      return { x: x * left, z: z * left, yaw: back * clamp(d / (turn || 1)) +
        wrap(yaw - back) * clamp((d - turn - cycles) / (settle || 1)) };
    });
  }

  // A complete unblended pose. The scheduler handles entry, exit and interruption.
  function daily(key, t, side = -1, route) {
    const s = sin(t), wave = sin(t, 2), open = gate(t, .04, .24, .76, .97);
    let p = clip('sit', t);
    p.head.yaw = p.head.roll = 0;
    p.eyes.open = 1;
    switch (key) {
      case 'tilt':
        p.head.yaw = .44 * side * open;
        p.head.roll = -.45 * side * open * (.76 + .24 * wave);
        p.eyes.lookX = .75 * side * open;
        p.earL.pitch += .27 * wave;
        p.earR.pitch -= .19 * wave;
        break;
      case 'loaf':
        p = loaf(t);
        p.head.y += .85 * wave;
        p.chest.y += .7 * wave;
        break;
      case 'knead': {
        p = clip('idle', t);
        p.root.yaw = -.58;
        p.head.yaw = .34;
        p.eyes.open = .04;
        p.eyes.happy = .94;
        const step = sin(t, 4);
        p.legFL.z = 27 + 3 * step;
        p.legFR.z = 27 - 3 * step;
        p.legFL.y = 12 * Math.max(0, step);
        p.legFR.y = 12 * Math.max(0, -step);
        p.chest.roll = .17 * step;
        p.head.roll = .12 * step;
        p.pelvis.y -= 3;
        p.head.y -= 7 + 3 * Math.abs(step);
        p.chest.y -= 5 + 2 * Math.abs(step);
        p.tail.lift = .44;
        p.tail.curlUp = .73;
        p.fx.hearts = .85 * open;
        break;
      }
      case 'wash': {
        const lift = gate(t, .09, .23, .8, .93);
        const wipe = gate(t, .3, .43, .48, .6) + gate(t, .61, .69, .74, .84);
        p.root.yaw = -.28;
        p.head.y -= lift * (11 - 5 * wipe);
        p.head.roll = -.36 * lift;
        p.head.pitch = lift * (.3 - .25 * wipe);
        p.head.yaw = .42;
        p.eyes.open = 1 - lift;
        p.eyes.happy = .53;
        Object.assign(p.legFL, { x: 10 + 6 * wipe, y: lift * (31 + 21 * wipe), z: 19 + lift * 14, curl: .42 * lift });
        p.mouth.open = .32 * lift * (1 - wipe) * Math.max(0, sin(t, 8));
        p.earL.pitch += wipe * .72;
        p.chest.y += 3 * wipe;
        break;
      }
      case 'stretch':
        p = clip('stretch', t);
        p.root.yaw = -1.08;
        p.eyes.open = 1 - open;
        p.eyes.happy = .75;
        p.pelvis.y += 7 * open;
        p.head.y -= 3 * open;
        p.tail.curlSide -= .45 * s;
        break;
      case 'pounce': {
        const yaw = side * .89;
        const landing = u => ({ x: 15 * Math.sin(yaw) * u, z: 15 * Math.cos(yaw) * u, yaw });
        const load = gate(t, .09, .26, .28, .4);
        const flight = gate(t, .3, .46, .47, .62);
        const squash = pulse(t, .65, .047);
        if (t >= .68) {
          p = walkPath((t - .68) / .2, .8, u => landing(1 - u));
        } else {
          p = blend(clip('idle', 0), clip('run', .22 + .42 * t), flight);
          Object.assign(p.root, landing(smooth(t, .31, .61)));
        }
        p.root.y += 22 * flight;
        p.pelvis.z -= 4 * load;
        p.chest.z -= 3 * load;
        // Compress above the ankles. Scaling the whole rig drags planted paws.
        p.root.squash += .07 * flight;
        const rebound = pulse(t, .73, .05);
        p.shadow.scale -= .26 * flight;
        p.head.y -= 12 * load + 9 * squash - 2.8 * rebound;
        p.chest.y -= 8 * load + 7 * squash - 2 * rebound;
        p.pelvis.y -= 5 * load + 4 * squash - rebound;
        p.tail.curlUp += .37 * pulse(t, .72, .1);
        break;
      }
      case 'hunt': {
        p = clip('idle', t);
        const power = .38 + .62 * open, shift = sin(t, 5) * power;
        p.root.yaw = side * .65;
        p.pelvis.y -= 7 * power;
        p.chest.y -= 11 * power;
        p.head.y -= 15 * power;
        p.head.z += 4 * power;
        p.head.pitch = .26 * power;
        p.head.yaw = side * .25;
        p.eyes.lookX = side * .63;
        p.eyes.lookY = .55;
        p.earL.pitch -= .42 * power;
        p.earR.pitch -= .42 * power;
        p.legFL.z += 5 * power;
        p.legFR.z += 5 * power;
        p.pelvis.x += 6 * shift;
        p.legBL.y += 4 * Math.max(0, shift);
        p.legBR.y += 4 * Math.max(0, -shift);
        p.tail.curlSide = sin(t - .07, 5) * .8;
        p.tail.lift = .4;
        break;
      }
      case 'yawn': {
        const m = gate(t, .12, .44, .61, .81);
        p.head.pitch -= .73 * m;
        p.head.y += 6 * m - 3 * pulse(t, .84, .085);
        p.head.roll = .17 * s;
        p.mouth.open = 1.6 * m;
        p.earL.splay += .62 * m;
        p.earR.splay += .62 * m;
        p.eyes.open = 1 - m;
        p.eyes.happy = .83;
        p.chest.y += 3 * m;
        break;
      }
      case 'chase': {
        // The tangent of this circle is the cat's forward axis (sin yaw, cos yaw).
        const start = -.55;
        p = walkPath((t - .14) / .72, 6, u => {
          const yaw = start + TAU * u;
          return { yaw, x: 20 * (Math.cos(start) - Math.cos(yaw)), z: 20 * (Math.sin(yaw) - Math.sin(start)) };
        });
        p.head.yaw = .83;
        p.tail.side = .82;
        p.tail.lift = .18;
        p.tail.curlSide = 1.18;
        p.tail.curlUp = -.49 + .08 * wave;
        p.tail.ground = 1;
        p.chest.roll += .14 * open;
        p.pelvis.roll += .08 * open;
        break;
      }
      case 'dream':
        p = clip('sleep', t);
        p.root.yaw = -.35;
        dream(p, t);
        break;
      case 'rub':
        p = route ? rub(t, side, route) : rubPose(t, side);
        break;
      case 'belly': {
        const flip = gate(t, .12, .36, .68, .89);
        p = blend(loaf(t), clip('idle', t), flip);
        Object.assign(p.root, { yaw: -.96, pivotY: 19, roll: 2.54 * flip, floorDrop: 30 * flip });
        Object.assign(p.head, { roll: -flip, yaw: .36 - 1.3 * flip, pitch: .54 * flip, y: 31 - 11 * flip, z: 25 });
        p.pelvis.y = 16 + 2 * flip;
        p.chest.y = 18;
        p.chest.z = 8;
        p.eyes.happy = .9 * (1 - flip);
        p.eyes.open = .13 + .73 * flip;
        Object.assign(p.tail, { side: -.42, curlSide: .56, lift: .15, curlUp: -.27, ground: 1 - flip });
        for (const k of ['legFL', 'legFR', 'legBL', 'legBR']) {
          const d = k.endsWith('L') ? 1 : -1;
          p[k].y = (-16 + 6 * d * sin(t, 5)) * flip;
          p[k].curl = .8;
          p[k].z = (k[3] === 'F' ? 19 : -17) + 5 * d * sin(t, 4);
        }
        break;
      }
      case 'talk':
        p.fx.meow = gate(t, .1, .25, .65, .84);
        p.fx.loud = .65;
        p.mouth.open = .8 * Math.max(0, sin(t, 3)) * open;
        p.head.pitch = -.32 * open;
        p.head.roll = .18 * s;
        break;
    }
    p.fx.phase = t;
    return p;
  }

  class Life {
    constructor(random = Math.random) {
      this.random = random;
      this.time = 0;
      this.nextBlink = 1.5;
      this.blink = -1;
      this.twitch = -1;
      this.nextTwitch = 1;
      this.reset();
    }

    reset() {
      this.action = this.release = this.previous = this.waking = null;
      this.state = '';
      this.stateAge = this.quiet = this.travel = this.speed = this.lean = 0;
      this.flank = this.flankTarget = 1;
      this.tipCurl = 0;
      this.eye = this.ear = this.head = this.vertical = 0;
      this.brake = this.launch = 10;
      this.lift = 0;
      this.block = 0;
    }

    configure(coat, mood = 'auto') {
      if (this.coat === coat && this.mode === mood) return;
      this.reset();
      this.coat = coat;
      this.mode = mood;
      this.profile = traits[coat] || traits.black;
      this.levels = (mood === 'auto' ? this.profile.slice(0, 5) : mood.split(',')).map(x => Number(x) / 100);
      this.last = '';
      this.remaining = [];
      this.signature = true;
      this.plan();
    }

    plan() {
      const [energy, curiosity, excitement, , sleepy] = this.levels;
      // The same WebView owns exactly one controller. Leave room for the full
      // sitting transition and an uninterrupted idle clip before lieDown.
      this.delay = .8 + this.random() * 1.1 + (1 - curiosity) * .6;
      CatController.TUNE.sleepAfter = Math.max(10.8, 9.8 + 6 * energy + 2 * excitement - 2.6 * sleepy);
      this.tempo = .87 + .22 * energy + .1 * excitement;
    }

    choose() {
      const [energy, curiosity, excitement, love, sleepy] = this.levels;
      let special;
      if (this.mode === 'auto') {
        if (this.signature) special = this.profile[5];
        else if (this.travel > 700 && energy > .55) special = 'hunt';
        else if (sleepy > .72) special = 'yawn';
        else if (love > .8 && this.random() < .5) special = 'rub';
      } else if (sleepy > .75 || energy < .17) special = 'dream';
      else if (love > .72) special = excitement > .6 ? 'knead' : 'rub';
      else if (energy > .58 && excitement > .65) special = 'pounce';
      else if (curiosity > .68) special = 'tilt';
      else if (sleepy > .52 || energy < .38) special = 'yawn';
      else special = excitement > .5 ? 'hunt' : 'loaf';
      this.signature = false;
      // All breeds get the full repertoire. Personality and mood affect
      // the order, while a fixed mood cannot repeat the same clip forever.
      if (!this.remaining.length) this.remaining = Object.keys(duration);
      const options = this.remaining.filter(key => key !== this.last);
      const choices = options.concat(this.profile.slice(5).filter(key => options.includes(key)));
      const key = options.includes(special) ? special : choices[Math.floor(this.random() * choices.length)];
      this.remaining.splice(this.remaining.indexOf(key),1);
      return key;
    }

    interrupt() {
      this.waking = null;
      if (this.action && this.action.pose) this.release = { ...this.action, elapsed: 0 };
      this.action = null;
      this.block = .45;
      this.quiet = 0;
    }

    newAction(key, side) {
      this.last = key;
      this.travel = 0;
      return { key, side, age: 0, weight: 0, length: duration[key] / this.tempo };
    }

    start(key, side) {
      this.release = null;
      this.action = this.newAction(key, side);
      this.delay = Infinity;
    }

    animate(a,dt,view,width,height) {
      a.age += dt;
      const u = clamp(a.age / a.length);
      const fade = Math.min(.5, a.length * .14);
      a.weight = gate(a.age, 0, fade, a.length - fade, a.length);
      if (a.key === 'rub' && !a.route) a.route = rubRoute(view, width, height, a.side);
      a.pose = daily(a.key, u, a.side, a.route);
      return u === 1;
    }

    // Three filters give eyes, ears and neck independent response times.
    attention(p, view, dt, dx, dy) {
      const [energy, curious, excited] = this.levels;
      const follow = (value, target, seconds) => value + (target - value) * (1 - Math.exp(-dt / seconds));
      const yaw = p.root.yaw;
      const a = clamp(wrap(Math.atan2(dx, dy * 2.4) - yaw - p.head.yaw), -1, 1);
      this.eye = follow(this.eye, a, .032);
      this.ear = follow(this.ear, this.eye, .057);
      this.head = follow(this.head, this.ear, .22 - .1 * curious);
      this.vertical = follow(this.vertical, clamp(dy / 30, -.8, .8), .14);
      const sitting = view.state === 'sit';
      const still = sitting || view.state === 'idle';
      const attention = (still ? 1 : .38) * (1 - smooth(this.quiet, 1.8, 4.2));
      const scan = gate(this.quiet, .25, .52, 1.1, 1.85) * Math.min(1, this.travel / 100);
      const tilt = curious * gate(this.quiet, .04, .3, .8, 1.45);
      p.eyes.lookX = clamp(p.eyes.lookX + this.eye * attention + .4 * scan * sin(this.quiet), -1, 1);
      p.eyes.lookY = clamp(p.eyes.lookY + this.vertical * attention * .68, -1, 1);
      p.head.yaw += this.head * attention * .32 + .18 * scan * sin(this.quiet - .09);
      p.head.pitch += .22 * this.vertical * attention + .24 * scan;
      p.head.y -= 3.5 * scan;
      p.head.roll -= .23 * tilt * (this.head || .5);
      p.earL.splay += .32 * Math.max(0, this.ear) * attention;
      p.earR.splay += .32 * Math.max(0, -this.ear) * attention;

      if (this.time >= this.nextBlink) {
        this.blink = this.time;
        this.double = this.random() < .25;
        this.nextBlink = this.time + 2.7 + 3.3 * this.random();
      }
      const b = this.time - this.blink;
      p.eyes.open *= 1 - Math.max(pulse(b, .085, .052), this.double ? pulse(b, .304, .055) : 0);
      if (!still) return;
      if (this.time >= this.nextTwitch) {
        this.twitch = this.time;
        this.left = this.random() < .5;
        this.nextTwitch = this.time + 1.8 + 3 * this.random();
      }
      const age = this.time - this.twitch;
      const ear = this.left ? p.earL : p.earR;
      ear.pitch += .38 * pulse(age, .14, .08) - .19 * pulse(age, .27, .075);
      ear.splay += .26 * pulse(age, .17, .1);
      const breath = this.time * (.31 + .12 * energy);
      p.chest.y += .88 * sin(breath);
      p.head.y += .52 * sin(breath - .06);
      p.pelvis.y += .21 * sin(breath + .03);
      p.tail.curlUp += (.1 + .12 * excited) * sin(breath - .16);
      p.tail.curlSide += .17 * sin(breath - .23) + .18 * pulse(age, .31, .19);
      const shift = sin(.22 * this.time) * smooth(this.stateAge, .3, .65);
      p.chest.x += 1.8 * shift;
      p.head.x += 1.2 * shift;
      p.pelvis.x += shift;
      if (sitting && this.stateAge > .85) {
        const paw = shift > 0 ? p.legFR : p.legFL;
        paw.y += 3.5 * pulse(Math.abs(shift), 1, .11) * smooth(this.stateAge, .85, 1.12);
      }
    }

    weight(p, view, dt, prev) {
      const turning = clamp(wrap(p.root.yaw - prev.yaw) / dt / 10, -1, 1);
      this.lean += (turning - this.lean) * (1 - Math.exp(-dt / .09));
      if (view.state === 'sit') {
        const t = this.stateAge;
        p.pelvis.y -= 2.3 * pulse(t, .14, .065);
        p.chest.y -= 2.8 * pulse(t, .18, .075);
        p.head.y -= 3.2 * pulse(t, .22, .08);
        p.tail.curlUp += .18 * pulse(t, .31, .11);
        return;
      }
      const rush = clamp(this.speed / 490);
      p.root.roll += .13 * this.lean * rush;
      p.tail.curlSide -= .43 * this.lean * rush;
      const charge = pulse(this.launch, .055, .044);
      const stop = pulse(this.brake, .092, .075);
      p.chest.y -= 4 * charge + 3.4 * stop;
      p.pelvis.y -= 2 * charge + 3 * pulse(this.brake, .14, .065);
      p.head.y -= 4.6 * charge + 3.6 * pulse(this.brake, .12, .075);
      p.chest.z += 2.6 * stop;
      p.tail.curlUp += .29 * pulse(this.brake, .22, .12);
      // Short pursuit hop, with a delayed compression on contact. Large jumps
      // already have height from the controller, so don't stack another leap.
      const air = gate(this.launch, .09, .21, .22, .36) * this.lift;
      const land = pulse(this.launch, .39, .045) * this.lift;
      if (air > 0) {
        p.root.y = Math.max(p.root.y, 11 * air);
        p.shadow.scale *= 1 - .18 * air;
      }
      p.root.squash += .04 * air - .085 * land + .033 * pulse(this.launch, .47, .06) * this.lift;
    }

    // The controller starts pursuing the pointer while the wake clip still
    // has its chest down. Hold the last sleeping position until the first step.
    rise(view, dt) {
      const { state, pose } = view;
      if (state === 'wake' && !this.waking && this.previous) {
        const { bodyX, bodyY, yaw } = this.previous;
        this.waking = { x: bodyX, y: bodyY, yaw, elapsed: 0 };
      }
      const hold = this.waking;
      if (!hold) return view;
      if (state !== 'wake' && !['walk','run','idle'].includes(state)) {
        this.waking = null;
        return view;
      }
      if (state !== 'wake') {
        if (!hold.elapsed) {
          hold.distance = Math.hypot(view.x - hold.x, (view.y - hold.y) / floorY) / view.scale;
          hold.duration = state === 'idle' ? clamp(hold.distance / 180, .32, .56) : .24;
        }
        hold.elapsed += dt;
      }
      const t = hold.elapsed / (hold.duration || 1);
      const u = smooth(t, 0, 1);
      if (u === 1) {
        this.waking = null;
        return view;
      }
      const dx = view.x - hold.x, dy = view.y - hold.y;
      const yaw = hold.yaw + wrap(pose.root.yaw - hold.yaw) * u;
      let stepping = pose;
      // Short pointer flicks can go straight from wake to idle, skipping
      // the controller's walk entirely. Supply the missing steps here.
      if (state === 'idle' && hold.distance > 1) {
        const fast = hold.distance > 70;
        const steps = Math.max(1, hold.distance / (fast ? 80 : 38));
        const stride = clip(fast ? 'run' : 'walk', (u * steps) % 1);
        stride.root.yaw = yaw;
        stepping = blend(pose, stride, gate(t, 0, .17, .83, 1));
      }
      return { ...view, x: hold.x + dx * u, y: hold.y + dy * u,
        pose: { ...stepping, root: { ...stepping.root, yaw } } };
    }

    update(view, dt, tugging = false, width = Infinity, height = Infinity, pointer = view.hotspot) {
      if (!tugging && (view.state === 'wake' || this.waking)) view = this.rise(view, dt);
      const { state, hotspot, scale } = view;
      const prev = this.previous || { x: hotspot.x, y: hotspot.y, yaw: view.pose.root.yaw };
      const distance = Math.hypot(hotspot.x - prev.x, hotspot.y - prev.y) / scale;
      const dx = (hotspot.x - view.x) / scale, dy = (hotspot.y - view.y) / scale;
      const speed = distance / dt;
      this.time += dt;
      this.block = Math.max(0, this.block - dt);
      this.stateAge = this.state === state ? this.stateAge + dt : 0;
      const movable = ['idle', 'sit', 'walk', 'run'].includes(state);
      if (state !== this.state && state === 'sit' && !this.action) this.plan();
      if (this.state === 'run' && state !== 'run') this.brake = 0;
      if (state === 'run' && this.state !== 'run' && this.launch > .65) {
        this.launch = 0;
        this.lift = clamp((this.speed - 260) / 420) * this.levels[0];
      }
      this.launch += dt;
      this.brake += dt;
      // Remember the trailing side across almost vertical strides. The dead
      // zone ignores small pointer jitter and the sweep is independent of FPS.
      const lateral = Math.sin(view.pose.root.yaw);
      if (state === 'run' && Math.abs(lateral) > .045) this.flankTarget = -Math.sign(lateral);
      else if (!movable || state === 'sit' || (state !== 'run' && lateral < -.045)) this.flankTarget = 1;
      this.flank += clamp(this.flankTarget - this.flank, -dt * 10, dt * 10);
      // The rump drives the tail root immediately, the tip follows later.
      this.tipCurl += (view.pose.tail.curlUp - this.tipCurl) * (1 - Math.exp(-dt / .026));
      this.state = state;
      this.speed += (speed - this.speed) * (1 - Math.exp(-dt / .08));
      this.travel = Math.min(1800, this.travel + distance);
      this.quiet = distance > .7 ? 0 : this.quiet + dt;
      this.previous = { x: hotspot.x, y: hotspot.y, yaw: view.pose.root.yaw, bodyX: view.x, bodyY: view.y };
      if (tugging) {
        this.interrupt();
        this.release = null;
        return view;
      }

      if (this.mode === 'auto') {
        const moving = clamp(this.speed / 660);
        const rest = state === 'sleep' ? 1 : smooth(this.quiet, 1, 10);
        const targets = [
          -.25 * this.levels[2] + .18 * rest, .18 * moving,
          .45 * moving - .25 * rest, .14 * smooth(this.travel, 80, 530),
          .31 * rest - .29 * moving
        ];
        for (let i = 0; i < 5; i++) {
          const target = clamp(this.profile[i] / 100 + targets[i]);
          this.levels[i] += (target - this.levels[i]) * (1 - Math.exp(-dt / (i === 2 ? .6 : 4)));
        }
      }
      if (this.action && (distance > 2.5 || this.speed > 80 || !movable || state === 'run' || state === 'walk')) {
        this.interrupt();
      }
      // Keep input poses (swat, wheel, shake, drag and meow) authoritative.
      if (!movable && state !== 'sleep') {
        this.release = null;
        return view;
      }
      if (!this.action && !this.block && this.quiet > .45 && state === 'sit' && this.stateAge > this.delay) {
        this.start(this.choose(), pointer.x > view.x ? 1 : -1);
      }

      // Do not modify the controller's own pose or its next transition's source.
      let p = blend(view.pose, view.pose, 0);
      if (state === 'sleep') {
        dream(p, (this.stateAge % 13) / 13);
        return { ...view, pose: p };
      }
      this.attention(p, view, dt, dx, dy);
      this.weight(p, view, dt, prev);
      const a = this.action || this.release;
      if (a) {
        if (this.action) {
          const target = a.key === 'rub' ? {...view,hotspot:pointer} : view;
          if (this.animate(a,dt,target,width,height)) this.action = null;
        } else {
          a.elapsed += dt;
          if (a.elapsed >= .2) this.release = null;
        }
        const releasing = this.action !== a && a.elapsed > 0;
        const weight = releasing ? a.weight * (1 - smooth(a.elapsed, 0, .2)) : a.weight;
        p = blend(p, a.pose, weight);
        // When the pointer suddenly leaves, push off into the controller's
        // stride instead of dragging a grounded contact pose back to origin.
        if (releasing) {
          const offset = Math.hypot(a.pose.root.x, a.pose.root.z * floorY);
          const spring = smooth(offset, 2, 24) * a.weight * Math.sin(Math.PI * clamp(a.elapsed / .2));
          p.root.y += 13 * spring;
          p.shadow.scale *= 1 - .2 * spring;
          p.legFL.y += 6 * spring;
          p.legFR.y += 4 * spring;
        }
      }
      if (!a && state !== 'sit') {
        p.tail.flank = this.flank;
        p.tail.tipCurl = this.tipCurl;
        // Let the tip settle a little later than the hind paws on a stop.
        if (this.brake < .28) p.tail.coast = 1 - smooth(this.brake, 0, .28);
      }
      return { ...view, pose: p };
    }
  }

  return { create: random => new Life(random), daily, duration, walkPath };
})();
