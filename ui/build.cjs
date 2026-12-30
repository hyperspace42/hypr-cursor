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
// Keep app-specific cursor names and bindings, but author shared artwork and timing once.
const aliases={prRazor:'aeScissors',prReverseSegment:'aeMoveSwap',prPrecise:'aeTarget',
  'prCursorID-2':'aeStopwatch',pr3DRotate:'aeOrbit','prCursorID-20':'aeDragDropCopy','prCursorID-6':'aeDragDropAlias'};
const drawings={};
for(const row of [...tools.ae,...tools.pr]){
  const id=row[0],key=aliases[id]||'ae'+id.slice(2);
  const original=drawings[key];
  if(!original)drawings[id]={...strokes(row),motion:id};
  else{
    const shape=drawings[id]={...original};
    if(shape.bridge)shape.bridge={...shape.bridge,from:'pr'+shape.bridge.from.slice(2)};
  }
}
const marks=JSON.stringify(drawings);
fs.writeFileSync(path.join(__dirname,'marks.json'),marks);
const parts=['language.js','adobe.js','extras.js','physics.js','handoffs.js','cues.js','cursor.js','action-preview.js','volume.js','reactions.js','studio.js','diagnostics.js'];
const script="'use strict';\nconst english="+JSON.stringify(JSON.parse(read('en.json')))+",adobeTools="+JSON.stringify(tools)+",adobeMarks="+marks+";\n"+parts.map(file=>read(file)).join('\n;\n');
let html=read('cursor.html').replace('/*__FONTS__*/',()=>fonts).replace('/*__SCRIPT__*/',()=>script)
  .replace('</style>',()=>['base','studio','extras','catalog','playground','layout'].map(name=>read(name+'.css')).join('\n')+'\n</style>');
for(let i=0;i<3;i++)html=html.replace('__SHAPE'+i+'__','data:image/png;base64,'+read('shape'+i+'.png','base64'));
if(/__[A-Z]+[0-9]?__/.test(html))throw Error('Missing resource');
fs.writeFileSync(path.join(__dirname,'index.html'),html);
