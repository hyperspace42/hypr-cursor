const fs=require('node:fs'),path=require('node:path');
const read=(file,encoding='utf8')=>fs.readFileSync(path.join(__dirname,file),encoding);
const face=(file,name,range='')=>'@font-face{font-family:'+name+';font-weight:100 900;font-display:swap;'+range+'src:url(data:font/woff2;base64,'+read('fonts/'+file+'.woff2','base64')+') format("woff2")}';
const fonts=['/*'+read('fonts/Allo-OFL.txt')+read('fonts/Geist-OFL.txt')+'*/',
  face('allo-ru-latin','Allo'),face('geist-latin','Geist'),face('geist-cyrillic','Geist','unicode-range:U+0400-052F;')].join('\n');
const tools={ae:[],pr:[]};
for(const line of read('tools.txt').trim().split(/\r?\n/)){
  const row=line.split('|');tools[row[0].slice(0,2)].push(row);
}
const strokes=require('./marks.cjs');
const marks=JSON.stringify(Object.fromEntries([...tools.ae,...tools.pr].map(row=>[row[0],strokes(row)])));
fs.writeFileSync(path.join(__dirname,'marks.json'),marks);
const parts=['adobe.js','extras.js','physics.js','cursor.js','action-preview.js','reactions.js','studio.js'];
const script="'use strict';\nconst adobeTools="+JSON.stringify(tools)+",adobeMarks="+marks+";\n"+parts.map(file=>read(file)).join('\n;\n');
let html=read('cursor.html').replace('/*__FONTS__*/',()=>fonts).replace('/*__SCRIPT__*/',()=>script)
  .replace('</style>',()=>read('extras.css')+'\n'+read('studio.css')+'\n</style>');
for(let i=0;i<3;i++)html=html.replace('__SHAPE'+i+'__','data:image/png;base64,'+read('shape'+i+'.png','base64'));
if(/__[A-Z]+[0-9]?__/.test(html))throw Error('Missing resource');
fs.writeFileSync(path.join(__dirname,'index.html'),html);
