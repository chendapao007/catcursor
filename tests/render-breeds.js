// Optional visual check. Run with @napi-rs/canvas on NODE_PATH. The desktop app does not depend on it.
const { createCanvas } = require('@napi-rs/canvas');
const path = require('path'), fs = require('fs'), assert = require('assert');
global.window=global;
const web=path.resolve(__dirname,'..',process.argv[2] || 'web');
for (const src of ['cat_lib','breeds','tug']) require(path.join(web,src+'.js'));
const coats=Object.keys(CatRig.COATS);
const menu=fs.readFileSync(path.join(__dirname,'../src/Settings.cs'),'utf8');
const keys=[...menu.matchAll(/new KeyValuePair<string,string>\("([a-z]+)", "([^"]+)"\)/g)];
assert.deepStrictEqual(keys.map(m=>m[1]),coats);
const test=createCanvas(320,320).getContext('2d');
let frames=0;
function check(pose) {
  test.clearRect(0,0,320,320);
  CatRig.draw(test,pose,{x:160,y:160,scale:1.25,shadow:false});
  const data=test.getImageData(0,0,320,320).data;
  let count=0;
  for(let i=3;i<data.length;i+=4) if(data[i]>128) count++;
  assert(count>800,CatRig.coat+' empty drawing');
  frames++;
}
for (const id of coats) {
  CatRig.coat=id;
  for(const clip of Object.values(CatClips.clips)) for(const t of [.05,.41,.85]) check(clip.pose(t));
  for(let i=0;i<8;i++)for(const k of [.2,1]) check(CatTug.buildSector(i,k,.25,0).pose);
}
console.log('PASS',coats.length,'coats,',frames,'rendered frames');
const output=createCanvas(1200,810), g=output.getContext('2d');
const text=(s,x,y,size,color,bold=true)=>{
  g.fillStyle=color;
  g.font=(bold?'bold ':'')+size+'px "Microsoft YaHei"';
  g.fillText(s,x,y);
};
g.fillStyle='#F9F6EF';g.fillRect(0,0,1200,810);
text('CAT CURSOR     /     03',46,51,16,'#847969');
text('新来的六只猫',42,105,40,'#242329');
text('坐姿与行走  /  实际渲染',905,100,18,'#70665D',false);
const palettes=['#DBE3F3','#F4DECC','#E6DBED','#DAE9E4','#F7E7C5','#DCE5EC'];
for(const [i,id] of coats.slice(2).entries()){
  const x=42+i%3*378, y=140+Math.floor(i/3)*322;
  g.save();g.translate(x,y);
  g.beginPath();g.roundRect(0,0,360,302,24);g.fillStyle=palettes[i];g.fill();
  CatRig.coat=id;
  const pose=CatClips.clips.sit.pose(.18);
  pose.head.yaw=.12;pose.head.roll=-.07;
  CatRig.draw(g,pose,{x:92,y:231,scale:1.82});
  const walk=CatClips.clips.walk.pose(.13);
  walk.root.yaw=-1.32;
  CatRig.draw(g,walk,{x:257,y:229,scale:1.21});
  text(CatRig.COATS[id].label,26,46,24,'#2D2C33');
  text('0'+(i+1),305,45,18,'#595761');
  const def=CatRig.COATS[id];
  const accents=[def.fur,def.rim,def.eye];
  accents.forEach((v,k)=>{g.beginPath();g.arc(32+k*24,270,8,0,Math.PI*2);g.fillStyle=v;g.fill()});
  g.restore();
}
fs.writeFileSync(path.join(__dirname,'../design/breeds.png'),output.toBuffer('image/png'));
