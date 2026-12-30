'use strict';

// Coat extensions run inside the rig's silhouette clip, before eyes and outlines.
// All markings follow the solved head, spine, legs and tail (including rolls).
(() => {
  const rig = window.CatRig;
  const cream = '#FFF7E9', seal = '#533B39', ink = '#242231';
  function breed(id, label, fur, rim, eye, lid, options = {}) {
    const { stripe = null, shape, paint } = options;
    const coat = { label, fur, rim, eye, lid, stripe, pupil: '#181521',
      mouth: '#AD4050', spin: [[255,255,255], [81,70,86]] };
    rig.addAnimal(id, { ...shape, coats: { [id]:coat }, paint });
  }

  // Surface ownership is resolved before applying any markings. Use one reusable
  // local tile per renderer, independent of screen size. Part IDs 1..4 are legs.
  let layer, pixels, image, depth, part, score, stride = 0;
  const swatch = hex => 0xff000000 | parseInt(hex.slice(1,3),16) |
    (parseInt(hex.slice(3,5),16)<<8) | (parseInt(hex.slice(5),16)<<16);
  const white = swatch(cream), dark = swatch(ink), orange = swatch('#E98A38');
  const brown = swatch(seal), grey = swatch('#847772');
  function allocate(ctx, n) {
    if (stride >= n) return;
    stride = Math.ceil(n / 32) * 32;
    const canvas = typeof document === 'undefined'
      ? new ctx.canvas.constructor(stride,stride) : document.createElement('canvas');
    canvas.width = canvas.height = stride;
    layer = canvas.getContext('2d');
    image = layer.createImageData(stride,stride);
    pixels = new Int32Array(image.data.buffer);
    depth = new Float32Array(stride*stride);
    score = new Float32Array(stride*stride);
    part = new Uint8Array(stride*stride);
  }

  // Inverse basis for a point on the deformed skull. The rig's squash can
  // make the three axes non-orthogonal, so a dot product alone is not enough.
  function inverse(axes, r) {
    const a = r.cross(axes.y,axes.z), b = r.cross(axes.z,axes.x), c = r.cross(axes.x,axes.y);
    const det = r.dot(axes.x,a);
    return [a,b,c].map(v => ({x:v.x/det,y:v.y/det,z:v.z/det}));
  }

  function marking(kind) {
    const siam = kind === 'siamese', rag = kind === 'ragdoll';
    const calico = kind === 'calico', tux = kind === 'tuxedo';
    const accent = siam ? brown : rag ? grey : dark;
    const sq = a=>a*a;
    return (ctx,m,pose,r,{coat})=>{
      const base = swatch(coat.fur);
      const axis = inverse(m.headAxes,r);
      const back = r.back(m), side = r.dir(m,r.V(1,0,0));
      const along = r.sub(m.chest,m.pelvis);
      const length2 = Math.max(1,r.dot(along,along));
      const legs = [null,m.legFL,m.legFR,m.legBL,m.legBR];
      const zoom = Math.hypot(ctx.getTransform().a,ctx.getTransform().b);
      const scale = zoom > 1.6 ? 2.5 : 1.75;
      let left=Infinity, top=Infinity, right=-Infinity, bottom=-Infinity;
      r.surfaces((id,x,y,z,xx,yy)=>{
        const w=Math.sqrt(xx)+3, h=Math.sqrt(yy)+3;
        left=Math.min(left,x-w); top=Math.min(top,y-h);
        right=Math.max(right,x+w); bottom=Math.max(bottom,y+h);
      });
      left=Math.floor(left);top=Math.floor(top);
      const width=Math.ceil((right-left)*scale), height=Math.ceil((bottom-top)*scale);
      allocate(ctx,Math.max(width,height));
      const end=height*stride;
      part.fill(255,0,end); score.fill(-Infinity,0,end);
      pixels.fill(base,0,end);

      // Scan the bounding box of each joint, keeping only the nearest surface.
      // A narrow skirt colors pixels smoothed by the outline filter. Skirts
      // always lose against real surfaces, even if they are closer to camera.
      function stamp(id,cx,cy,z,xx,yy,a,b,c,u,v,h) {
        const rx=Math.sqrt(xx)+2, ry=Math.sqrt(yy)+2;
        const x0=Math.floor((cx-rx-left)*scale), x1=Math.ceil((cx+rx-left)*scale);
        const y0=Math.floor((cy-ry-top)*scale), y1=Math.ceil((cy+ry-top)*scale);
        const slack=4/Math.max(1,Math.min(rx,ry)-2);
        for(let j=y0;j<y1;j++){
          const dy=top+(j+.5)/scale-cy, cross=2*dy*b, offset=1-c*dy*dy;
          let k=j*stride+x0;
          for(let i=x0;i<x1;i++,k++){
            const dx=left+(i+.5)/scale-cx;
            const disc=offset-dx*(a*dx+cross);
            if(disc < -slack) continue;
            const d=z+u*dx+v*dy+Math.sqrt(Math.max(0,disc)*h);
            const rank=disc>=0 ? d : -1000+disc*1000/slack+d*0.08;
            if(rank>score[k]) {score[k]=rank;depth[k]=d;part[k]=id;}
          }
        }
      }
      // Ear and tail joints are much farther apart than their thickness.
      // Fill the swept volume instead of leaving cracks between cross sections.
      let prev;
      r.surfaces((...q)=>{
        const id = q[0];
        if (prev && prev[0]===id && id!==r.SKULL) {
          const count = id===r.EARL || id===r.EARR ? 7 : id===r.TAIL ? 4 : 2;
          const mid = q.slice();
          for(let n=1;n<count;n++){
            for(let k=1;k<q.length;k++) mid[k]=prev[k]+(q[k]-prev[k])*n/count;
            stamp(...mid);
          }
        }
        stamp(...q);
        prev=q;
      });

      const [ax,ay,az]=axis;
      for(let j=0;j<height;j++){
        const py=top+(j+.5)/scale;
        for(let i=0,k=j*stride;i<width;i++,k++){
          const id=part[k];
          if(id===255) continue;
          const x=left+(i+.5)/scale;
          const d=depth[k];
          const y=d*r.SE-py*r.CE, z=d*r.CE+py*r.SE;
          if (id===r.SKULL) {
            const dx=x-m.head.x,dy=y-m.head.y,dz=z-m.head.z;
            const hx=dx*ax.x+dy*ax.y+dz*ax.z;
            const hy=dx*ay.x+dy*ay.y+dz*ay.z;
            const hz=dx*az.x+dy*az.y+dz*az.z;
            const abs=Math.abs(hx);
            if(siam) {
              if(hz>0 && sq(hx/22)+sq((hy+1)/17)<1) pixels[k]=brown;
            } else if(rag||tux) {
              const blaze=(rag ? 14 : 7) - abs*1.95;
              const bib=hy<blaze || sq(hx/12)+sq((hy+13)/10)<1;
              pixels[k]=(hz>5 && bib) ? white : accent;
            } else if(calico) {
              const line = 17 - 1.05*abs - 4*Math.sin(abs*.16) + 0.09*hz;
              if (hy>line && abs>1) pixels[k]=hx<0 ? dark : orange;
            }
          } else if(id===r.EARL || id===r.EARR) {
            pixels[k]=calico && id===r.EARL?orange:accent;
          } else if(id===r.TAIL) {
            pixels[k]=accent;
          } else if(id===r.BODY) {
            const dx=x-m.pelvis.x,dy=y-m.pelvis.y,dz=z-m.pelvis.z;
            const u=(dx*along.x+dy*along.y+dz*along.z)/length2;
            const b=dx*back.x+dy*back.y+dz*back.z;
            const a=dx*side.x+dy*side.y+dz*side.z;
            if(calico){
              if(b>-11 && sq((u-.07)/.46)+sq((Math.abs(a)-12)/11)<1) pixels[k]=a>0?dark:orange;
              if(b>-9 && sq((u-.98)/.44)+sq((Math.abs(a)-16)/11)<1) pixels[k]=a>0?orange:dark;
            } else if((tux || rag) && u>.48 && b<0 && Math.abs(a)<5+6*Math.min(u,1.4)) pixels[k]=white;
          } else {
            const leg=legs[id], p=leg.foot;
            const dist=sq(x-p.x)+sq(y-p.y)+sq(z-p.z);
            if((siam||tux||rag) && dist<(siam?98:65))pixels[k]=siam?brown:white;
            if (calico && dist>210 && !leg._front) pixels[k]=leg._side>0?dark:orange;
          }
        }
      }
      layer.putImageData(image,0,0,0,0,width,height);
      ctx.drawImage(layer.canvas,0,0,width,height,left,top,width/scale,height/scale);
    };
  }

  // The controller lengthens strides with cursor speed. Ease only the inward
  // part of the swing so the paws can gather without all four crossing.
  function gait(p,r) {
    const run = r.clamp(p.root.gallop || 0,0,1);
    const sit = r.clamp(p.root.seated || 0,0,1);
    if (!run && (!sit || sit===1 || p.pelvis.y<14)) return p;
    const out = {...p};
    for (const key of ['legFL','legFR','legBL','legBR']) {
      const front = key[3]==='F', sign=front ? 1 : -1;
      const leg = out[key] = {...p[key]};
      if (run) {
        const reach = sign * leg.z;
        const gap = (front ? 24 : 19) - reach;
        // Retain some forward motion even at maximum stride extension.
        leg.z += sign * run * (gap + Math.hypot(gap,4)) * 0.34;
        leg.y *= 1 - run * 0.27 * (1-r.smooth(reach,9,24));
        leg.x += Math.sign(leg.x) * run * 1.6;
      }
      if (!front && sit && p.pelvis.y>=14) {
        // Fold the hind paws in slightly out of phase, landing together.
        const lead = key==='legBL' ? 1 : -1;
        const phase = sit + lead * 0.42 * sit * (1-sit);
        leg.y += 3.5 * Math.sin(phase * Math.PI);
      }
    }
    return out;
  }

  // Resting cats drape the tail to one side. Running cats carry it upright.
  // Work on a copy because the controller blends its previous pose next frame.
  rig.ANIMALS.cat.pose = (p,r) => {
    p=gait(p,r);
    const t=p.tail;
    // Roll curls the tail underneath the pelvis. Its default base sticks
    // through the back of the ball when seen from above.
    const tuck = r.smooth(p.root.pivotY,12,22)*r.smooth(-t.lift,1.55,1.95);
    if (tuck>0) return {...p,tail:{...t,tuck:0.65*tuck,
      curlUp:t.curlUp-0.45*tuck,side:t.side+0.31*tuck}};
    const forward = Math.cos(p.root.yaw), lateral = Math.sin(p.root.yaw);
    const run = r.clamp(Math.max(p.root.gallop || 0, t.coast || 0),0,1);
    const free = r.smooth(t.ground ?? 1,0.1,0.9) * r.smooth(Math.cos(p.root.pitch),0.74,0.98) *
      (1-r.smooth(Math.abs(t.side),0.65,1.65));
    const upright = Math.max(r.smooth(t.lift,0.18,0.68), run);
    const w = free * r.smooth(forward,0.32,0.97) * upright;
    const gallop = free * run;
    // The secondary tail animation outlasts the sit transition. Guide it
    // toward rest as the pelvis lowers, then hand back to the seated clip.
    const settle = r.clamp(p.root.seated||0,0,1) * (1-r.smooth(t.side,2.05,2.35)) *
      r.smooth(p.pelvis.y,12,14);
    if (w<=0 && settle<=0 && gallop<=0) return p;
    // A moving cat trails its tail on the opposite side of its heading.
    // Keep that flank through the braking steps. Standalone clips lack history.
    const flank = t.flank ?? (run && lateral > .045 ? -1 : 1);
    const turn = Math.max(0,lateral*flank);
    const tail = {...t,
      side:r.mix(t.side,flank*(1.86-1.28*turn)+0.27*t.side,w),
      lift:r.mix(t.lift,-1.05+0.12*(t.lift-1)-0.72*turn,Math.sqrt(w)),
      curlSide:r.mix(t.curlSide,0.34*flank+0.25*t.curlSide,w),
      curlUp:r.mix(t.curlUp,1.16+0.22*t.curlUp-0.55*turn,w)
    };
    if (gallop>0 && forward>0) {
      // Fade out the remembered flank in the controller's steering dead zone.
      // Straight pursuit keeps the tail over the spine, even after a turn.
      const facing = r.smooth(forward,.08,.82);
      const angle = Math.abs(lateral);
      const diagonal = r.smooth(angle,.045,.17);
      const spread = flank * diagonal;
      // Open the arc a little as the tail passes behind the nearer ear.
      const clearance = diagonal * (1-r.smooth(angle,.16,.24));
      // Opposing bends keep a small hook visible in the head-on projection.
      const hook = .32 * (1-diagonal);
      const runningTail = (key, value) => r.mix(tail[key],r.mix(t[key],value,facing),gallop);
      const lift = Math.min(.58,t.lift) - .32;
      const curl = Math.min(.8,t.tipCurl ?? t.curlUp) - .22;
      tail.side = runningTail('side',1.23*spread+hook+.29*t.side);
      tail.lift = runningTail('lift',.45-.16*clearance+.24*lift);
      tail.curlSide = runningTail('curlSide',-.05*spread-hook+.24*t.curlSide);
      tail.curlUp = runningTail('curlUp',1.24+.36*curl);
    }
    if (settle>0) {
      tail.lift *= 1-settle;
      tail.side = r.mix(tail.side,2.35,settle);
      tail.curlUp *= 1-settle;
      tail.curlSide = r.mix(tail.curlSide,-2.1,settle);
    }
    return {...p,tail};
  };
  breed('british','英短蓝猫','#78899F','#45536D','#FFC251','#29364E',{
    shape:{head:0.88,dim:{skull:[27,21,22],tailR0:5.7,tailR1:3.2,tailLen:46},
      body:{pelvis:[17,21],mid:[16,21],chest:[16.5,18],paw:5.6}}
  });
  breed('siamese','暹罗猫','#EFD5B0','#815E50','#79DEFF','#FFDDAD',{
    shape:{head:0.78,dim:{skull:[24,20,21],tailLen:59,tailR0:3.9},body:{mid:[12,16]}},
    paint:marking('siamese')
  });
  breed('ragdoll','布偶猫','#F7EFE5','#9E8B7D','#93E7FF','#382F32',{
    shape:{head:0.85,dim:{tailR0:7.7,tailR1:4.8,tailLen:56},body:{neck:[15,16],chest:[17,19]}},
    paint:marking('ragdoll')
  });
  breed('silver','美短银虎斑','#C6CDD3','#536070','#99CC66','#2C3A35',{
    stripe:'#515865',shape:{dim:{tailR0:5,tailR1:2.3}}
  });
  breed('calico','三花猫',cream,'#957262','#93C974','#663D2C',{paint:marking('calico')});
  breed('tuxedo','奶牛猫',ink,'#625E72','#FFD667','#FFDC86',{paint:marking('tuxedo')});
})();
