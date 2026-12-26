// Optional contact sheet of the actual poses in the release, using @napi-rs/canvas.
const {createCanvas} = require('@napi-rs/canvas');
const path = require('node:path'), fs = require('node:fs');
global.window = global;
const web = path.resolve(__dirname, '..', process.argv[2] || 'web');
for (const f of ['cat_lib', 'breeds', 'life']) require(path.join(web, f + '.js'));
const menu = fs.readFileSync(path.join(__dirname,'../src/TrayContext.cs'),'utf8');
const list = key => menu.match(new RegExp(key + ' = [{] (.*) [}]'))[1].replaceAll('"','').split(', ');
const actions = list('Actions'), names = list('ActionNames');
const coats = [...fs.readFileSync(path.join(__dirname,'../src/Settings.cs'),'utf8')
  .matchAll(/new KeyValuePair<string,string>\("([a-z]+)", "([^"]+)"\)/g)];
const times = {wash:.44, knead:.32, hunt:.56, chase:.19, dream:.27, rub:.59};
const b = createCanvas(1600,1190), ctx = b.getContext('2d');
ctx.fillStyle = '#fbf7ef';
ctx.fillRect(0,0,b.width,b.height);
ctx.fillStyle = '#302c28';
ctx.font = 'bold 34px "Microsoft YaHei"';
ctx.fillText('Cat Cursor   /   猫咪日常动作',38,58);
ctx.fillStyle = '#985431';
ctx.font = 'bold 18px "Microsoft YaHei"';
ctx.textAlign = 'center';
names.forEach((name,i) => ctx.fillText(name,224+142*i,110));
for (const [j,[,coat,label]] of coats.entries()) {
  CatRig.coat = coat;
  const top = 128 + j * 130;
  ctx.fillStyle = j%2 ? '#f6e6d3' : '#e4ece6';
  ctx.beginPath();
  ctx.roundRect(24,top,1552,123,20);
  ctx.fill();
  ctx.fillStyle = '#463a34';
  ctx.font = 'bold 17px "Microsoft YaHei"';
  ctx.fillText(label,91,top+69);
  for (const [i,key] of actions.entries()) {
    const p = CatLife.daily(key,times[key] ?? .5);
    CatRig.draw(ctx,p,{x:224+142*i-(key==='belly'?15:5),y:top+100,scale:key==='rub'?.9:1.02});
  }
}
fs.writeFileSync(path.join(__dirname,'../design/life.png'),b.toBuffer('image/png'));
