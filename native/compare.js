// Optional visual parity test. Requires @napi-rs/canvas and ffmpeg.
// Produce the input images first with CatNative.exe --sequence tests/out/native/frames
const {createCanvas,loadImage,GlobalFonts}=require('@napi-rs/canvas');
const fs=require('node:fs'), cp=require('node:child_process'), path=require('node:path');
process.chdir(path.resolve(__dirname,'..'));
GlobalFonts.registerFromPath('C:/Windows/Fonts/msyhbd.ttc','YaHei');
global.window=global;
for (const src of ['cat_lib','breeds','life']) require('./motion-data/'+src+'.js');
CatRig.coat='black';
const file='design/native-comparison.mp4';
const output='tests/out/native';
const c=createCanvas(1280,720),g=c.getContext('2d');
const old=createCanvas(320,320),a=old.getContext('2d');
const measured=createCanvas(320,320),b=measured.getContext('2d');
function overlap(){
  let common=0,union=0;
  const u=a.getImageData(0,0,320,320).data,v=b.getImageData(0,0,320,320).data;
  for(let i=3;i<u.length;i+=4){
    if(u[i]>128||v[i]>128)union++;
    if(u[i]>128&&v[i]>128)common++;
  }
  return common/union;
}
function label(text,x,y,size,color,align='left'){
  g.font='bold '+size+'px "YaHei"'; g.fillStyle=color;g.textAlign=align;g.fillText(text,x,y);
}
function scene(k,n){
  g.fillStyle='#f9f6ef';g.fillRect(0,0,1280,720);
  label('黑猫    /    '+['站立','行走','奔跑'][k],48,62,31,'#352f2a');
  label('相同关节动作      ·      0.5 倍速',1230,60,20,'#796e65','right');
  const distance=[0,40/.72,100/.44][k]*2;
  const x=712+distance*(n/60-1);
  for(let row=0;row<2;row++) {
    const y=96+row*298;
    g.fillStyle=row?'#dfede9':'#eee6dc';
    g.beginPath();g.roundRect(36,y,1208,282,24);g.fill();g.save();g.clip();
    label(row?'C# 原生':'原版 JS',64,y+50,22,row?'#226655':'#84563a');
    g.strokeStyle=row?'#b6d4ca':'#d9c9b9';g.lineWidth=1;
    g.beginPath();g.moveTo(64,y+221);g.lineTo(1216,y+221);g.stroke();
    for(let pos=112;pos<1216;pos+=48)g.fillRect(pos,y+221,1,4);
    g.drawImage(row?measured:old,x-160,y+221-235);
    g.restore();
  }
}
async function main(){
  const enc=cp.spawn('ffmpeg',['-v','error','-y','-f','image2pipe','-framerate','30','-i','pipe:0','-pix_fmt','yuv420p','-c:v','libx264','-crf','16','-movflags','+faststart',file],{stdio:['pipe','ignore','inherit']});
  const done=new Promise((resolve,reject)=>enc.on('close',x=>x?reject(Error(x)):resolve()));
  const report=[];
  try{
    for(let k=0;k<3;k++){
      const mode=['idle','walk','run'][k],clip=CatClips.clips[mode],scores=[];
      for(let n=0;n<120;n++){
        const pose=clip.pose((n/60/clip.duration)%1);
        pose.root.yaw=k===0?0:Math.PI/2;
        a.clearRect(0,0,320,320);
        CatRig.draw(a,pose,{x:160,y:235,scale:2});
        const frame=await loadImage(output+'/frames/'+k+'-'+n+'.png');
        b.clearRect(0,0,320,320);b.drawImage(frame,0,0);
        scores.push(overlap());
        scene(k,n);
        const png=c.toBuffer('image/png');
        if(n===60)fs.writeFileSync(output+'/preview-'+mode+'.png',png);
        if(!enc.stdin.write(png)) await new Promise(resolve=>enc.stdin.once('drain',resolve));
      }
      report.push({mode,frames:scores.length,meanIoU:scores.reduce((a,b)=>a+b)/scores.length,minIoU:Math.min(...scores)});
    }
  } finally {enc.stdin.end();}
  await done;
  console.table(report);
  fs.writeFileSync(output+'/comparison.json',JSON.stringify(report,null,2));
  if(report.some(row=>!(row.minIoU>=.80)))process.exitCode=1;
}
main().catch(e=>{console.error(e);process.exitCode=1});
