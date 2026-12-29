// Preview only. Switching versions keeps both tools on the same playback clock.
const trials={
  ae:[['aeHandPointSlider','aeResizeHorizontal','Регулировка ↔ Точки'],
      ['aeResizeHorizontal','aeTextEdit','Точки ↔ Текст'],
      ['aeTextEdit','aeVerticalText','Поворот текста']],
  pr:[['prRazor','prRazorNA','Лезвие ↔ Запрет'],
      ['prIn','prOut','Начало ↔ Конец'],
      ['prSlip','prSlide','Сдвиг ↔ Скольжение']]
};
const trialIndex={ae:0,pr:0};
const versions=[...$('trialVersion').children];
versions.forEach((button,index)=>button.onclick=()=>{mark(versions,index);previewDirty=true;wake()});
$('trialScene').onchange=()=>{
  trialIndex[app]=$('trialScene').selectedIndex;
  play(true);
};
function trialOptions(){
  $('trialScene').replaceChildren(...trials[app].map(([a,b,label])=>new Option(tr(label),a)));
  $('trialScene').selectedIndex=trialIndex[app];
}
function trialPose(now){
  if(!study?.tools||!morph.checked||reduce.matches||versions[0].getAttribute('aria-pressed')==='true')return;
  const [a,b]=trials[app][trialIndex[app]],reverse=previousTool===b;
  if((!reverse&&previousTool!==a)||toolKind()!==(reverse?a:b))return;
  const time=clamp(duration.value*.73,230,740);
  if(now-toolStart>=Math.max(time,transitionMs))return;
  return {a,reverse,u:clamp((now-toolStart)/time)};
}

// Coordinates are in dot radii. Use the regular Adobe stroke compositor for one shared rim.
function trialStrokes({a,reverse,u},lines,tip){
  const pi=Math.PI,bounce=Math.sqrt(spring.value/100);
  const ease=(lo,hi)=>smooth(clamp((u-lo)/(hi-lo)));
  const bump=(lo,peak,hi)=>ease(lo,peak)*(1-ease(peak,hi));
  const arrive=(delay,peak,k)=>ease(delay,peak)+bounce*k*bump(.38,peak,1);
  const at=t=>reverse?1-t:t;
  const pressure=bump(0,.29,.69),land=bounce*bump(.43,.75,1);
  const line=(values,ink=1,turn=0,taper=0)=>lines.set(lines.size,{values,ink,turn,taper});
  const core=(values,ink=0,turn=0)=>{
    Object.assign(tip,{values,ink,turn});
    lines.set('core',tip);
  };
  lines.clear();
  if(a==='aeHandPointSlider'){
    // Let each rail narrow at its root and gather into a bead before it springs out.
    const root=at(ease(.09,.65)),mass=at(ease(.16,.68));
    const h=.8*(1-at(ease(0,.66)))+.26*pressure+.09*land;
    for(const side of [-1,1]){
      const end=lerp(2.82,2.38,at(ease(.12,.7)))-.43*pressure+.35*land;
      const start=lerp(.62,end,root),w=lerp(.53,.94,mass)+.07*pressure-.05*land;
      line([side*start,0,side*end,0,w],1,0,(1-root)*.34*pressure);
    }
    core([0,-h,0,h,lerp(.86,.94,mass)+.12*pressure]);
  }else if(a==='aeResizeHorizontal'||a==='aeTextEdit'){
    // The pair travels around the hotspot. Stretch the stem only after its caps clear the centre.
    const rotate=a==='aeTextEdit',angle=pi/2*at(arrive(.035,.76,.072));
    const reach=2.36-.38*pressure+.15*land;
    const open=rotate?1:at(ease(reverse?0:.32,reverse?.42:.83));
    const h=rotate?1.81-.35*pressure+.14*land:1.81*open+.12*land;
    core([0,-h,0,h,lerp(.94,.74,open)+.12*pressure],0,rotate?angle:0);
    for(const side of [-1,1]){
      const y=side*(reach+.02*(1-open));
      const w=1.23*open*(1-.18*pressure+.14*land);
      line([-w,y,w,y,lerp(.94,.64,open)+.06*pressure],1,rotate?angle:angle-pi/2);
    }
  }else if(a==='prRazor'){
    const move=at(arrive(.02,.66,.05)),open=at(ease(reverse?.25:.12,reverse?.87:.65));
    const cut=at(ease(reverse?0:.43,reverse?.42:.87)),lift=Math.sin(pi*clamp(move));
    line([0,-2.58+.18*pressure,0,2.58-.18*pressure,.61+.07*pressure]);
    const x=2.93*move,y=-2.48-.67*lift;
    const w=.39*open+.21*lift;
    line([x,y,1.18*open+.075*land,-pi/2,w,pi*open]);
    const d=.77*(cut+.07*land);
    line([x-d,y+d,x+d,y-d,.38*cut]);
    core([0,0,0,0,1+.07*pressure]);
  }else if(a==='prIn'){
    const side=reverse?-1:1,pass=arrive(.04,.71,.075);
    const height=2.4+.34*pressure-.18*land;
    line([0,-height,0,height,.69-.055*pressure+.04*land]);
    // Pull the trailing end through the stem a little later than the leading end.
    line([-side*2.1*pass,0,side*2.1*(1-ease(.19,.74)),0,.6+.11*pressure-.07*land],0);
    core([0,-.82,0,.82,.69],1);
  }else{
    const turn=pi/2*at(arrive(.02,.73,.079)),z=at(ease(.04,.74));
    for(const side of [-1,1]){
      const x=side*(lerp(2.32,2,z)-.48*pressure+.24*land);
      const h=lerp(1.47,1.6,z)*(1-.29*pressure+.15*land);
      const tilt=side*(reverse?-1:1)*(.33*pressure-.14*land);
      line([x-tilt,-h,x+tilt,h,lerp(.53,.56,z)+.12*pressure],1,turn);
    }
    core([0,0,0,0,1+.14*pressure-.07*land]);
  }
}
