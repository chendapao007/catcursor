// Share the original three outlines and dots across all handwritten captions.
'use strict';
const words=['MEOW!','NYA!','MEEP!','PURR~','HEY!','YAY!','PLAY?','HI!','MIAO~','MRRP?'];

// Ten-unit cap height. Each stroke starts with a point, followed by
// endpoints or quadratic control/end pairs. Keep the joins round.
const glyphs={
  A:[9,[[0,10],[4.3,0],[9,10]],[[2,6.4],[7,6.2]]],
  E:[6,[[6,0],[.3,.2],[0,10],[6,9.8]],[[.2,5],[5.3,4.8]]],
  H:[8,[[0,0],[.2,10]],[[8,0],[7.8,10]],[[.2,5.4],[7.9,5]]],
  I:[4,[[0,0],[4,0]],[[2,0],[2,10]],[[0,10],[4,10]]],
  L:[6,[[0,0],[.3,10],[6,9.7]]],
  M:[10,[[0,10],[.7,0],[5,7],[9,0],[10,10]]],
  N:[8,[[0,10],[.2,0],[7.9,10],[8,0]]],
  O:[9,[[4.8,0],[.1,-.2,0,5],[-.1,10,4.4,10],[9,10,9,5],[9,.4,4.8,0]]],
  P:[7,[[.2,10],[0,.3],[7,-1,7,2.8],[7,6.1,.2,5.7]]],
  R:[7,[[.2,10],[0,.3],[7,-1,7,2.7],[7,5.7,.5,5.5],[2.8,5.5],[7,10]]],
  U:[8,[[0,0],[-.3,6,.7,8.1],[1.6,10,4,10],[8.5,10,8,0]]],
  Y:[9,[[0,0],[4.6,5.3],[9,0]],[[4.6,5.3],[4.4,10]]],
  '!':[2,[[1.7,0],[.6,6.2]],[[.1,9.6],[0,10]]],
  '?':[7,[[0,2.4],[1,-.4,4,.1],[7.2,.2,6.8,2.7],[6.6,4,4.4,5],[3,5.6,3,6.8]],[[3,9.8],[3,10]]],
  '~':[8,[[0,5.9],[1.6,3.3,4,5.2],[6.2,7,8,4.6]]]
};

function lettering(ops,word,index,frame) {
  const letters=Array.from(word,c=>glyphs[c]);
  const gap=4, width=letters.reduce((w,g)=>w+g[0]+gap,-gap);
  const sx=Math.min(1.22,51/width),sy=Math.min(1.26,1.04+(51-width)*.008);
  let pen=-width/2;
  letters.forEach(([advance,...strokes],n)=>{
    // Repeatable variations, with the same transform on all strokes in a
    // letter so that crossbars and bowls never detach as the outline boils.
    const a=index*5+n*2.3+frame*2.09;
    const rise=.48*Math.sin(a)+.38*Math.cos(n*3);
    const slant=.075+.08*Math.cos(a);
    for(const stroke of strokes) {
      ops.push(1);
      stroke.forEach((points,i)=>{
        ops.push(i===0?2:points.length===4?4:3);
        for(let j=0;j<points.length;j+=2) {
          const x=points[j],y=points[j+1]-5;
          ops.push((pen+x)*sx-y*slant,y*sy+rise-.045*pen);
        }
      });
      ops.push(7,3+index,1,2.25+.14*Math.sin(a));
    }
    pen+=advance+gap;
  });
}

module.exports=function exportFeedback() {
  const ops=[];
  const pose=CatClips.clips.meow.pose(.5,0), body=CatRig.solve(pose);
  body.head={x:0,y:0,z:0};
  body.headAxes.z.x=0;
  const y0=57.5; // full-volume bubble above the projected head
  for(let frame=0;frame<3;frame++) {
    let part=-1;
    pose.fx.boil=frame;
    const canvas={
      globalAlpha:1,
      save(){},restore(){},
      beginPath(){ops.push(1);},
      moveTo(x,y){ops.push(2,x,y+y0);},
      lineTo(x,y){ops.push(3,x,y+y0);},
      quadraticCurveTo(x,y,u,v){ops.push(4,x,y+y0,u,v+y0);},
      closePath(){ops.push(5);},
      arc(x,y,r,a,b){
        if(a!==0 || Math.abs(b-2*Math.PI)>.001) throw Error('Unexpected partial arc');
        ops.push(6,x,y+y0,r);
      },
      fill(){
        if(this.fillStyle==='#FFFFFF') part++;
        ops.push(7,part,this.fillStyle===CatRig.COLORS.ink?1:0,0);
      },
      // The large bubble uses fills for its outline and strokes for MEOW!.
      stroke(){ops.push(7,part===2?3:part,this.strokeStyle===CatRig.COLORS.ink?1:0,this.lineWidth);}
    };
    CatRig.drawFx(canvas,pose,{layer:'front'},body);
    if(part!==2) throw Error('Unexpected bubble shape');
    for(let i=1;i<words.length;i++) lettering(ops,words[i],i,frame);
    ops.push(0);
  }
  if(!ops.every(Number.isFinite)) throw Error('Invalid bubble path');
  // Short ASCII labels use the same length prefix as BinaryReader.ReadString.
  return Buffer.concat([Buffer.from([words.length]),
    ...words.map(w=>Buffer.from(String.fromCharCode(w.length)+w)),
    Buffer.from(Float32Array.from(ops).buffer)]);
};
