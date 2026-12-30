function reactionThumbnails(){
  for(const button of $('reactionRows').querySelectorAll('[data-demo]')){
    drawEffectThumbnail(button.querySelector('canvas'),button.dataset.demo);
  }
  for(const button of $('reactionRows').querySelectorAll('[data-reaction]')){
    drawReactionThumbnail(button.querySelector('canvas'),button.dataset.reaction);
  }
}
function stopExperiment(){
  if(!experiment)return;
  if(experiment.click)mark(clickButtons,-1);
  experiment=null;
  delete $('monitor').dataset.experiment;
  evaluate();
}
const clickButtons=[...document.querySelectorAll('#clickPreviews [data-click]')];
function previewClickEffect(click,label){
  if(app||$('bench').hidden)setTest(false);
  play(false);
  const index=clickButtons.findIndex(button=>button.dataset.click===click);
  mark(clickButtons,index);
  experiment={click,input:null,start:previewClock(),pose:body(),track:pointerState(),
    get label(){return clickButtons[index]?.textContent.trim()||label}};
  $('monitor').dataset.experiment=click;
  evaluate();
}
for(const button of clickButtons)
  button.onclick=()=>previewClickEffect(button.dataset.click,button.textContent.trim());
const clickSettings=[ripple,followRipple,$('releaseOn'),$('longPressOn')];
for(const input of clickSettings)input.addEventListener('change',()=>{
  if(experiment?.click)previewClickEffect(experiment.click,experiment.label);
});
const effectGroups=[...$('effectGroups').children];
effectGroups.forEach((button,i)=>{
  const group=$(button.getAttribute('aria-controls'));
  group.onpointerleave=()=>{if(experiment&&group.contains(experiment.input))stopExperiment()};
  button.onclick=()=>{
    stopExperiment();
    mark(effectGroups,i);
    for(const item of effectGroups)$(item.getAttribute('aria-controls')).hidden=item!==button;
    $('panels').scrollTop=0;
  };
});
for(const input of $('effectsPanel').querySelectorAll('input,#forbidden')){
  const row=input.closest('.toggle');
  function preview(){
    if($('bench').hidden||input.closest('[hidden]'))return;
    if(experiment?.click){
      if(clickSettings.includes(input))return;
      stopExperiment();
    }
    experiment={input,label:row.querySelector('span').firstChild.textContent,start:previewClock()};
    $('monitor').dataset.experiment=input.id;
    evaluate();
  }
  row.onpointerenter=preview;
  row.onpointerleave=row.onpointercancel=input.onblur=e=>{
    if(experiment?.input!==input)return;
    // Keep the last preview while crossing the divider or a rounded row corner.
    if(e.relatedTarget instanceof Node && row.parentElement.contains(e.relatedTarget))return;
    stopExperiment();
  };
  input.onfocus=()=>{if(input.matches(':focus-visible'))preview()};
  input.addEventListener(input===row?'click':'change',preview);
}
function browserTempo(){
  const feel=$('feel').value;
  return clamp(Math.sqrt(+duration.value/400)*(feel==='soft'?1.15:feel==='precise'?.85:1),.75,1.25);
}
function browserVideoScale(ms,wake,d){
  const ramp=t=>smooth(clamp(t));
  function hide(at){
    const t=clamp((at-760)/320),rise=Math.sin(Math.PI*Math.min(1,t/.42));
    return 1+.07*rise*rise-ramp((t-.12)/.88);
  }
  if(ms<wake)return hide(ms);
  const elapsed=ms-wake,age=elapsed/browserTempo();
  const before=hide(wake),from=Math.max(before,.28,2.4/d);
  const speed=from===before?(before-hide(wake-.1))/.1:0;
  const lift=ramp(age/109)*(1+.1*Math.sqrt(+spring.value*.01)*(1-ramp((age-109)/70)));
  return from+(1-from)*lift+speed*elapsed*clamp(1-elapsed/86)**3;
}
function browserAccent(c,kind,elapsed,r,edge){
  const ramp=t=>smooth(clamp(t));
  if(kind==='browserLoadOn'){
    const cycle=elapsed%3300,ms=cycle<1000?cycle:cycle-1000,duration=cycle<1000?240:1540;
    const end=clamp((ms-duration)/360);
    if(end===1)return;
    const speed=2*Math.PI/850,spin=Math.min(ms,duration)*speed;
    const span=Math.PI*(.43-.21*Math.cos(spin)),arc=span*(1-ramp(end/.69));
    const glide=speed*360*(1+.21*Math.PI*Math.sin(spin))*end*(1-.5*end);
    const turn=spin-Math.PI/2+glide+span-arc;
    const orbit=r*2.12*(1-ramp((end-.58)/.42)),width=r*(.38+.14*ramp((end-.38)/.31));
    const rim=Math.min(edge,.15*r);
    if(!arc){
      const x=orbit*Math.cos(turn),y=orbit*Math.sin(turn);
      if(rim)disc(c,x,y,width,borderColor);
      disc(c,x,y,width-rim,accent);
      return;
    }
    c.save();c.globalAlpha=ramp(ms/120);
    c.beginPath();c.arc(0,0,orbit,turn-arc,turn+arc);
    c.lineWidth=2*width;
    if(rim){c.strokeStyle=borderColor;c.stroke();c.lineWidth-=2*rim}
    c.strokeStyle=accent;c.stroke();c.restore();
    return;
  }
  const ms=elapsed%1200,cycle=Math.floor(elapsed/1200);
  const ease=(t,a,b)=>{
    const u=clamp((t-a)/(b-a));
    return u*u*u*(10+u*(6*u-15));
  };
  // Alternate a single shortcut with the transition to its opposite.
  const closing=kind==='browserCloseOn'&&cycle%2&&$('browserOpenOn').checked;
  const restore=kind==='browserOpenOn'&&cycle%2&&$('browserCloseOn').checked;
  const flex=Math.sqrt(+spring.value/45);
  function bead(x,y,size,alpha){
    if(size<=0||alpha<=0)return;
    const rim=Math.min(edge,.44*size);
    disc(c,x,y,size-rim,accent,alpha);
    if(rim){
      c.save();c.globalAlpha=alpha;c.lineWidth=rim;c.strokeStyle=borderColor;
      c.beginPath();c.arc(x,y,size-rim/2,0,2*Math.PI);c.stroke();c.restore();
    }
  }
  if(kind==='browserCloseOn'&&!closing||restore&&ms<190){
    const p=ms/470,k=ramp((p-.04)/.76);
    for(const side of [-1,1])bead(side*3.25*r*(1-k),0,.68*r*ramp(p/.2),1-ramp((p-.58)/.24));
    return;
  }
  function tabStroke(size,rim=.41){
    if(size<=0)return;
    c.save();c.lineJoin='round';
    if(edge){c.strokeStyle=borderColor;c.lineWidth=2*size;c.stroke()}
    c.strokeStyle=accent;c.lineWidth=2*(size-Math.min(edge,rim*size));c.stroke();
    c.restore();
  }
  if(closing&&ms>=350){
    const t=ms-350;
    if(t>=411)return;
    const bump=(a,b,d)=>ease(t,a,b)*(1-ease(t,b,d));
    const close=ease(t,0,159),run=ease(t,92,346),pull=.114*bump(0,62,162)*flex;
    const x=2.48*(1-run)+pull,y=-1.98*(1-run)-.69*Math.sin(Math.PI*run)-pull;
    const arm=.86*(1-close),dye=1-ease(run,.60,1);
    const width=.437+.326*close-.35*ease(run,.61,1),contact=bump(169,269,411)*flex;
    const shapes=[
      {ax:0,ay:0,bx:0,by:0,width:1+.083*contact,dye:.12*contact,merge:0},
      {ax:x-arm,ay:y,bx:x+arm,by:y,width,dye,merge:.46*Math.sin(Math.PI*run),edge:.41*width}
    ];
    if(arm)shapes.push({ax:x,ay:y-arm,bx:x,by:y+arm,width,dye,merge:0,edge:.41*width});
    drawHandoff(c,r,edge,shapes);
    return true;
  }
  if(kind==='browserOpenOn'||closing){
    const age=restore?ms-190:ms,t=restore?age+100:age;
    if(age>=580)return;
    const exit=clamp((age-360)/220),flight=ramp(t/205),tension=4*flight*(1-flight);
    const rest=ramp((t-232)/116),lift=ramp(exit);
    const bloom=ramp((t-158)/108)*(1-ramp(exit/.7));
    const scale=r*ramp(t/95)*(1-ramp((exit-.31)/.69));
    let mix=1,carry=0;
    if(restore){
      const tempo=browserTempo();
      const position=at=>3.25*r*(1-ramp((at/470-.04)/.76));
      mix=ease(age,0,191*tempo);
      carry=(position(190)+(position(190)-position(189))*22*tempo*(1-Math.exp(-age/(22*tempo))))*(1-mix);
      bead(-carry,0,.68*r*(1-mix),1);
    }
    const x=carry+mix*r*(2.84*flight-.36*rest+.24*lift),y=mix*r*(-2.34*flight-.46*tension+.36*rest-.57*lift);
    const arm=mix*scale*(1.02-.16*rest)*bloom,width=lerp(.68*r,scale*(.825-.215*tension-.388*bloom),mix);
    const tail=mix*scale*1.12*tension*(1-bloom);
    c.beginPath();
    c.moveTo(x-arm,y);c.lineTo(x+arm,y);
    c.moveTo(x,y-arm);c.lineTo(x,y+arm);
    if(tail){c.moveTo(x,y);c.lineTo(x-.86*tail,y+.53*tail)}
    tabStroke(width,restore?.41+.03*(1-ramp(age/104)):.41);
    return;
  }
  const dir=Math.floor(cycle/3)%2?-1:1,age=ms-225;
  const turn=cycle%3===1&&age>=0,repeat=cycle%3===2&&age>=0;
  function point(clock){
    let t=clock/540;
    if(turn&&clock>225){
      const v=clamp((clock-225)/355),u=1-v;
      t=(u*u*(225*u+1030*v)+225*u*v*v)/540;
    }
    const wind=ramp(t/.17),land=ramp((t-.62)/.24);
    const k=ramp((t-.12)/.56);
    return [dir*(-2.55+5.17*k+flex*(.42*(k-wind)+.62*(k-land))),
      -.16*k-2.64*Math.sin(Math.PI*k)+flex*(.18*(wind-k)+.34*(k-land))];
  }
  function flight(t,keep){
    const p=t/540;
    if(turn?age>=399:p>=1)return;
    const [hx,hy]=point(t),count=r*c.getTransform().a<=6?4:12;
    const life=turn?1-ease(age,260,399):ramp(p/.165)*(1-ramp((p-.735)/.265));
    const tail=60.48*(turn?life:1)*keep*clamp(+stretch.value/50);
    let x=hx,y=hy;
    c.beginPath();c.moveTo(r*x,r*y);
    for(let i=1;i<=count;i++){
      [x,y]=point(t-tail*i/count);
      c.lineTo(r*x,r*y);
    }
    tabStroke(r*(.94-.29*ramp(Math.hypot(x-hx,y-hy)/1.82))*life*keep);
  }
  if(repeat&&age<112)flight(225+56*(1-Math.exp(-age/56)),1-ramp(age/112));
  flight(repeat?age:ms,1);
}
function selectionSpan(ms,flex){
  const ramp=t=>smooth(clamp(t));
  return (ramp(ms/164)+.19*flex*ramp(ms/138)*(1-ramp((ms-138)/119)))*(1-ramp((ms-554)/239));
}
function shortcutShape(c,p,kind,ms,weight=1){
  const ramp=t=>smooth(clamp(t)),flex=Math.sqrt(+spring.value*.01),r=+radius.value*.5;
  if(kind==='selectAll'){
    const all=selectionSpan(ms,flex);
    const rebound=.095*flex*weight*ramp((ms-733)/51)*(1-ramp((ms-784)/96));
    c.scale(1+rebound,1+rebound);
    return {...p,all,handles:weight};
  }
  const search=ramp(ms/144)*(1-ramp((ms-332)/228))*weight;
  const lens=r*(1.95+.19*flex*ramp(ms/132)*(1-ramp((ms-132)/143)));
  const aperture=.9*r*ramp((ms-61)/118)*(1-ramp((ms-330)/132))*weight;
  const extend=ramp((ms-64)/143)*(1-ramp((ms-279)/119));
  const stick=r*extend*(3.22+.26*flex*(1-ramp((ms-186)/104)))*ramp(weight);
  const bound=Math.max(lens,stick*Math.SQRT1_2+.53*r,p.boundX||0,p.boundY||0);
  return {...p,search,lens,aperture,stick,boundX:bound,boundY:bound};
}
function typingToShortcut(p,from,ms,carry,xx=0,xy=0,yy=0){
  const glide=(a,b)=>{
    const t=clamp((ms-a)/(b-a));
    return .67*smooth(t)+.33*t*t*t*(10+t*(6*t-15));
  };
  const select=from.kind==='selectAll',r=+radius.value*.5,flex=Math.sqrt(+spring.value*.01);
  const clock=from.at+74*(1-Math.exp(-ms/74)),lift=.12*(xx+yy);
  const keys=typingLayout(r,from.amount,from.style,clock*.008,p.gap,0,xx+lift,xy,yy+lift);
  for(const [i,dot] of keys.entries()){
    const delay=i===2?17:0,k=glide(delay,140+delay);
    dot.y*=1-k;
    if(i===1){
      dot.h*=1-k;dot.tint*=1-k;dot.size=lerp(dot.size,(select?.494:1)*r,k);
    }else{
      const reach=select?1.5*r+.4*p.gap:1.28*r;
      const bounce=glide(45+delay,128+delay)*(1-glide(128+delay,218+delay))*flex;
      dot.x=lerp(dot.x,(i-1)*reach*(1+(select?.19:.08)*bounce),k);
      dot.h=lerp(dot.h,select?r*(1.08+.13*bounce):0,k);
      dot.size=lerp(dot.size,r*(select?.65:.56),k);
      dot.tint=lerp(dot.tint,1,k);
    }
  }
  return {...p,keys,keyMix:carry*(1-glide(135,192)),reachX:select?(1.006*r+.4*p.gap)*glide(9,148):0,
    boundX:5*r+p.gap,boundY:3*r};
}
function shortcutTone(p,tone){
  return cursorTint(tone.t*(1-smooth(clamp(p.all||0))*(p.handles??1))*(1-(p.search||0)),false);
}
function drawShortcut(c,kind,p,scale,cap,tone,ms,q=0,weight=1){
  if(kind==='ctrlDragOn'){
    const r=+radius.value*.5,{lagX=0,lagY=0}=cap.track?.springValues||{};
    const inward=.65*Math.min(0,.85*lagX+.53*lagY);
    paint(c,{...p,offsetX:r*q*(1.84+.55*(lagX-.85*inward)),
      lift:-r*q*(1.15-.56*Math.sin(Math.PI*q)+.55*(lagY-.53*inward)),bead:.81*r*smooth(clamp(q/.78)),
      dye:smooth(clamp(q)),neck:r*.93*Math.sin(Math.PI*clamp(q))},scale,cap,0,tone);
    return;
  }
  const ink=shortcutShape(c,p,kind,ms,weight);
  paint(c,ink,scale,cap,0,shortcutTone(ink,tone));
}
function drawClickEffect(c,back,scale,elapsed,ms){
  // Use the real cursor springs and release ring on an isolated preview clock.
  const {click,pose:b,track}=experiment,soft=reduce.matches;
  const dt=clamp((elapsed-(b.previewAt??0))/1000,0,.064);
  b.previewAt=elapsed;
  const wave=click==='left'||click==='right',right=click==='right';
  const age=(wave?ms%1125:ms)-100;
  const release=age-(click==='longPress'?1380:90);
  const pressed=!soft&&!right&&click!=='middle'&&age>=0&&release<0;
  const hold=click==='longPress'&&pressed&&age>=420&&$('longPressOn').checked;
  const middle=click==='middle'&&(soft||age>=0&&age<effectDuration('middle'));
  const kind=!morph.checked?'dot':wave&&!experiment.card?'link':hold?'longPress':middle?'middle':'dot';
  aim(b,kind,elapsed);
  const bounce=(+spring.value*.01)**.55,damping=1-.69*bounce;
  const step=soft?null:springStep(dt,6800/+duration.value,damping);
  const wheel=soft?null:springStep(dt,clamp(8500/+duration.value,11,24),Math.max(.48,damping));
  const {springValues:v,speed}=track;
  if(pressed&&!track.down){speed.press=32;speed.pop=0}
  if(!pressed&&track.down)speed.pop=20*bounce;
  track.down=pressed;
  const tempo=motionTempo();
  integrate(v,speed,{press:+pressed},'press',soft?null:springStep(dt,34/tempo,Math.max(.54,damping)));
  integrate(v,speed,{pop:0},'pop',wheel);
  if(wave){b.value.ink=b.goal.ink;b.value.diameter=b.goal.diameter}
  stepBody(b,step,wheel);
  const start=wave&&!soft?(ms<1125?-1:1)*1.2*+radius.value:0;
  const x=start*(1-2*smooth(clamp((age-95)/345)));
  if(c!==back){back.save();back.translate(x,0)}
  c.save();c.translate(x,0);
  render(c,b,scale,0,true,false,track,back);
  c.restore();
  if(c!==back)back.restore();
  if(!soft&&click!=='middle'&&(experiment.card||ripple.checked)&&(!right||morph.checked)&&age>=0&&age<470){
    c.save();c.translate(followRipple.checked?x:start,0);
    drawRipple(c,{start:0,inward:right,diameter:b.value.diameter,ink:kind==='link'||right?accent:color},[],age);
    c.restore();
  }
}
function drawClipboardSequence(c,ms,r,scale,cap){
  if(!experiment.sequence||ms<experiment.sequence.previewAt)
    experiment.sequence={...body(),previewAt:0};
  const b=experiment.sequence,rate=6800/+duration.value;
  while(b.previewAt<ms){
    const dt=Math.min(.032,(ms-b.previewAt)*.001);
    b.previewAt=Math.min(ms,b.previewAt+dt*1000);
    b.leavingSelection=b.previewAt<176;
    aim(b,b.previewAt<510?'copy':b.previewAt<900?'paste':'dot');
    const step=springStep(dt,rate,1-.69*(+spring.value*.01)**.55);
    stepBody(b,step,step);
  }
  if(!b.effect){
    if(ms===0)drawShortcut(c,'selectAll',b.value,scale,cap,cursorTint(),470);
    else drawDrop(c,cap,false,cursorTint());
    return;
  }
  let p=b.value;
  if(b.leavingSelection){
    const {age,weight}=shortcutPulse(ms,{age:470,weight:1,at:0});
    p=shortcutShape(c,p,'selectAll',age,weight);
  }
  reactionShape(c,b,r,false,scale,cursorTint(),p);
}
function drawDotDemo(c,back,scale,elapsed){
  const ease=(a,b)=>smooth(clamp((elapsed-a)/(b-a)));
  const {pose,track}=experiment,dt=clamp((elapsed-(pose.previewAt??0))/1000,.001,.064);
  pose.previewAt=elapsed;
  track.point.x=100*(ease(50,385)-1.75*ease(420,820)+.75*ease(830,1090));
  track.point.y=-24*(ease(155,475)-ease(505,915));
  const bounce=+spring.value*.01;
  const {target,tempo}=advanceTrail(dt,false,bounce,track,pose,true,true,false,'dot',elapsed);
  const step=elasticStep(dt,tempo,bounce);
  for(const key of ['xx','xy','yy','brakeX','brakeY'])if(key in target)integrate(track.springValues,track.speed,target,key,step);
  const x=track.point.x*.1,y=track.point.y*.1;
  if(c!==back)back.translate(x,y);
  c.translate(x,y);
  render(c,pose,scale,0,true,false,track,back);
}
function drawExperiment(c,now){
  const {input,start,click}=experiment,kind=click||input.id;
  const enabled=!reduce.matches&&(!!experiment.card||(click?kind!=='releaseOn'||$('releaseOn').checked:input.checked));
  const command=kind==='selectAll'||kind==='findOn';
  const elapsed=reduce.matches?0:Math.max(0,now-start),ms=elapsed%(enabled&&command?kind==='selectAll'?4640:3460:2250);
  if(experiment.card&&enabled&&(kind==='mediaOn'||kind==='shortcutsOn')){
    const phase=Math.floor(elapsed/1125);
    const label=kind==='mediaOn'?tr(['Воспроизведение / пауза','Следующий трек','Предыдущий трек'][phase%3])+(phase%6===3?' ×3':''):
      phase%2?'Win + V':'Win + Shift + S · Print Screen';
    if($('state').textContent!==label)$('state').textContent=label;
  }
  if(kind==='selectAll'){
    const label=ms>=2770?'Ctrl+A → Ctrl+C → Ctrl+V':experiment.label;
    if($('state').textContent!==label)$('state').textContent=label;
    if(ms<2770)experiment.sequence=null;
  }
  const ease=(a,b)=>smooth(clamp((ms-a)/(b-a)));
  const d=+radius.value,r=d/2,edge=+$('edge').value;
  const disk=$('diskOn').checked?+$('diskSize').value:0;
  const sliderRoom=kind==='sliderOn'?4.7*d+1.8*+$('gap').value:0;
  const badge=kind==='languageOn'||kind==='capsOn',unitBadge=clamp(Math.sqrt(r*.25),.94,1.34);
  const cueHeight=badge?1.9*d+29*unitBadge:0;
  const ring=click==='left'||click==='right'?clamp(d*3.5*+$('hoverSize').value/100,20,50):
    input===ripple||input===followRipple?clamp(d*3.5,20,50):0;
  const factor=clamp(Math.min((zoom.clientHeight-85)/Math.max(5*d,disk+2*d,sliderRoom,cueHeight,1.32*ring),
    badge&&disk?(zoom.clientHeight-145)/(disk+10*unitBadge+r):21,
    (zoom.clientWidth-48)/Math.max(7*d,disk+4*d,sliderRoom,badge?d+45*unitBadge:0,1.32*ring+2.4*d)),.5,21);
  const unit=zoom.width/zoom.clientWidth,scale=factor*unit;
  const magnification='×'+String(Math.floor(factor*10)/10).replace('.',root.lang==='en'?'.':',');
  if($('factor').textContent!==magnification)$('factor').textContent=magnification;
  c.save();
  c.translate(zoom.width*.5,zoom.height*.5+12*unit);
  c.scale(scale,scale);
  const back=c;
  c=cursorLayer(back);
  c.lineCap='round';
  const muted=getComputedStyle(root).getPropertyValue('--muted');
  function halo(press=0){
    if(!disk)return;
    if(c!==back){back.save();back.setTransform(c.getTransform())}
    disc(back,0,0,disk*.5*(1-.12*press),diskColor,+$('backing').value/100);
    if(c!==back)back.restore();
  }
  const cap={diameter:d,length:0,bend:0};
  if(click&&click!=='releaseOn'){
    drawClickEffect(c,back,scale,elapsed,ms);
  }else if(ring){
    const inward=ms>=1125,age=ms%1125-120;
    const at=time=>(inward?1:-1)*1.2*d*(1-2*smooth(clamp((time-25)/405)));
    const x=reduce.matches?0:at(age);
    c.save();c.translate(x,0);halo();drawDrop(c,cap,false,cursorTint(1));c.restore();
    if(ripple.checked&&age>=0&&age<615&&(!inward||morph.checked)){
      const group=[0,145].map(start=>({start,inward,x:followRipple.checked?x:at(start),y:0,diameter:d,ink:accent}));
      for(const wave of group){
        c.save();c.translate(wave.x,0);drawRipple(c,wave,group,age);c.restore();
      }
    }
  }else if(badge||kind==='navigationOn'){
    if(enabled&&badge)c.translate(-7*unitBadge,5*unitBadge+r*.5);
    if(enabled&&!badge)c.translate(0,-r);
    halo();
    if(enabled)drawCuePreview(c,kind,elapsed,r,edge);
    drawDrop(c,cap,false,cursorTint());
  }else if(kind==='systemZoomOn'){
    halo();
    const id=ms<1125?'prZoomIn':'prZoomOut',age=ms%1125;
    const phase=enabled?clamp(Math.min(age/zoomRise,1+(zoomHold-age)/zoomRise)):0;
    if(phase)drawAdobe(c,id,r,accent,color,edge,phase,.72,0,id,1,{zoom:phase});
    else drawDrop(c,cap,false,cursorTint());
  }else if(kind==='linkDragOn'){
    halo();
    const id='prCursorID-5',phase=enabled?clamp(Math.min(ms/revealTime(id),(1800-ms)/clamp(+duration.value*.52,210,480))):0;
    const link=1-springStep(Math.max(0,ms-475)*.001,31,1-.59*Math.sqrt(+spring.value*.01))[0];
    if(phase)drawAdobe(c,id,r,accent,color,edge,phase,.72,1,id,1,{link});
    else drawDrop(c,cap,false,cursorTint());
  }else if(kind==='mediaOn'||kind==='shortcutsOn'){
    halo();
    if(enabled)drawSystemPreview(c,kind,elapsed,r,edge);
    drawDrop(c,cap,false,cursorTint());
  }else if(kind==='volumeOn'){
    halo();
    if(enabled)drawVolumePreview(c,elapsed,r,edge);
    drawDrop(c,cap,false,cursorTint());
  }else if(command&&ms>=2250){
    const age=ms-2770,shape={...cap,x:0,y:0};
    halo();
    if(age<0)typingDots(c,r,ease(2250,2540),typingChoice,false,+$('gap').value,0,0,0,0,cursorTint(),now);
    else if(kind==='selectAll'&&age>=470)drawClipboardSequence(c,age-470,r,scale,shape);
    else{
      let p=body().value;
      if(age<192)p=typingToShortcut(p,{kind,style:typingChoice,at:now-age,amount:1},age,1);
      drawShortcut(c,kind,p,scale,shape,cursorTint(),age);
    }
  }else if(command||kind==='ctrlDragOn'){
    const age=ms<1330?ms-300:ms-1330,drag=kind==='ctrlDragOn';
    const p=body().value,shape={...cap,x:0,y:0};
    if(kind==='selectAll'||kind==='findOn'){
      const caret=ease(924,1190)*(1-ease(1950,2220)),unit=Math.sqrt(d/6);
      p.bar=6.8*unit*caret;shape.diameter=lerp(d,5*unit,caret);
    }
    let q=0;
    if(drag&&enabled){
      c.translate(d*1.52*(ease(290,1150)-ease(1440,2060)),0);
      q=ms<1380?1-springStep(Math.max(0,ms-356)/1000,32,1-.6*Math.sqrt(+spring.value*.01))[0]:
        Math.max(0,springStep((ms-1380)/1000,25,.86)[0]);
    }
    halo();
    if(enabled&&(drag?q>0:age>=0&&age<shortcutDuration(kind)))drawShortcut(c,kind,p,scale,shape,cursorTint(),age,q);
    else if(p.bar)paint(c,p,scale,shape,0,cursorTint());
    else drawDrop(c,cap,false,cursorTint());
  }else if(kind==='enterKey'){
    const b=experiment.pose??=body(),track=experiment.track??=pointerState();
    const dt=clamp((elapsed-(b.previewAt??0))*.001,0,.064);
    b.previewAt=elapsed;
    const age=(elapsed%1200-530)*.001,tempo=motionTempo();
    track.springValues.enter=enabled&&age>0?55/tempo*enterStep(age,tempo)[1]:0;
    aim(b,enabled?['dot','link','text','typing'][Math.floor(elapsed/1200)%4]:'typing',elapsed);
    const step=enabled?springStep(dt,6800/+duration.value,1-.69*(+spring.value*.01)**.55):null;
    stepBody(b,step,step);
    render(c,b,scale,0,true,false,track,back);
  }else if(kind==='saveOn'){
    halo();
    const age=ms<1330?ms-300:ms-1330;
    if(enabled&&age>=0&&age<560){
      const ink=saveShape(c,body().value,age);
      paint(c,ink,scale,{...cap,x:0,y:0},0,cursorTint(ink.glow,false));
    }
    else drawDrop(c,cap,false,cursorTint());
  }else if(kind==='weightOn'){
    const pickup=Math.max(0,ms-350)/1000,release=Math.max(0,ms-1430)/1000;
    const weighted=enabled&&+$('otherDeform').value>0;
    const [rest,kick]=weighted?gripSpring(release||pickup,!release):
      springStep(release||pickup,6800/+duration.value,1-.69*(+spring.value*.01)**.55);
    const shape=reduce.matches?1:release?rest:1-rest;
    const spread=Math.max(0,shape+(weighted&&release?12*kick:0)),grip=clamp(spread);
    const heft=weighted?(release?6:-15)*weightSpring(release||pickup)[1]:0;
    const group=d<=6?d:6*(d/6)**.4,gap=+$('gap').value;
    const cross=(group+gap*.36)/Math.SQRT2*1.12*spread;
    const travel=reduce.matches?.5:ease(540,1270)-ease(1710,2240);
    c.translate(d*(2*travel-1),-.34*d*Math.sin(Math.PI*travel));
    halo(grip);
    paint(c,{...body().value,grip,heft,cross,tail:0},scale,{...cap,diameter:lerp(d,group,shape),x:0,y:0},0,cursorTint());
  }else if(['browserZoomOn','historyOn','forbidden','sliderOn'].includes(kind)){
    if(enabled||kind==='forbidden')drawExtraReaction(c,kind,elapsed,r,edge,halo,cap);
    else {halo();drawDrop(c,cap,false,cursorTint())}
  }else if(kind==='browserVideoOn'){
    c.save();
    const wake=enabled&&Math.floor(elapsed/2250)%2?945:1380;
    const move=ease(0,440)-ease(wake,wake+470);
    c.translate(d*(2*move-1),d*(.16-.32*move));
    const size=enabled?browserVideoScale(ms,wake,d):1;
    if(size>=.003){
      c.scale(size,size);
      halo();drawDrop(c,cap,false,cursorTint());
    }
    c.restore();
    const y=Math.max(1.7*d,disk*.5+.5*d),x=d*(4*ms/2250-2);
    c.lineWidth=.09*d;
    c.strokeStyle=muted;c.globalAlpha=.35;
    c.beginPath();c.moveTo(-2*d,y);c.lineTo(2*d,y);c.stroke();
    c.strokeStyle=accent;c.globalAlpha=1;
    c.beginPath();c.moveTo(-2*d,y);c.lineTo(x,y);c.stroke();
    disc(c,x,y,.12*d,accent);
  }else if(kind.startsWith('browser')){
    halo();
    if(!enabled||!browserAccent(c,kind,elapsed,r,edge))drawDrop(c,cap,false,cursorTint());
  }else if(kind==='pickOn'||kind==='penOn'){
    const tool=kind==='pickOn'?'aePick':'aePen';
    const press=toolPressure(ms-860,tool);
    const age=kind==='pickOn'?Math.min(ms-860,195+Math.max(0,ms-1390)):ms-860;
    const action=enabled?toolAction(tool,age):null;
    if(kind==='pickOn'){
      const u=ease(220,820)*(1-ease(1390,1910));
      const track=c.createLinearGradient(-2*d,0,d,0);
      track.addColorStop(0,'#3bcab5');track.addColorStop(1,'#ffa53d');
      c.lineWidth=.28*d;c.strokeStyle=track;c.beginPath();c.moveTo(-2*d,d);c.lineTo(d,d);c.stroke();
      c.translate(d*(3*u-2),d);
      if(action){action.pick=[59,202,181].map((v,i)=>lerp(v,[255,165,61][i],u));action.amount=1}
    }else{
      c.translate(-.56*d,.57*d);
      if(action){penBead(c,r,action.pen,edge);action.pen=0}
      const travel=ease(921,1290)*(1-ease(1610,2120));
      if(action){
        const pull=travel*(1-ease(1505,1730))*clamp(+$('otherDeform').value*.01);
        action.tangentX=-.904*pull;action.tangentY=.249*pull;
      }
      c.translate(d*1.56*travel,-d*.43*travel);
    }
    halo(press);
    drawAdobe(c,tool,r,accent,color,edge,1,.72,press,tool,1,action);
  }else{
    const push=ease(245,875),back=ease(1450,2080);
    const press=ease(80,212)*(1-ease(214,265));
    if(!reduce.matches)c.translate(d*3.25*(push-back-.5),0);
    const bounce=+spring.value/100;
    const dt=Math.max(0,ms-908)/1000;
    const pop=enabled?4*bounce**.55*springStep(dt,clamp(8500/+duration.value,11,24),Math.max(.48,1-.69*bounce**.55))[1]:0;
    halo(press-.14*pop/.12);
    const scale=1-.16*press+.18*pop;
    c.scale(scale,scale);
    if(enabled)recoilTransform(c,-(3+4*bounce**.55)*releaseSpring(dt,bounce)[1],0,Math.min(1,+$('dotDeform').value*.01));
    drawDrop(c,cap,false,cursorTint());
  }
  if(c!==back)compositeCursor(back,c,scale);
  back.restore();
}
const reactionGroups=[...$('reactionGroups').children];
function showReactionGroup(index){
  showPose('reaction');
  mark(reactionGroups,index);
  families.reaction.forEach((group,i)=>group.hidden=i!==index);
  $('reactionRows').scrollTop=0;
}
reactionGroups.forEach((button,index)=>button.onclick=()=>showReactionGroup(index));

// Keep the settings panel as the only source of truth for saves, resets and profiles.
for(const button of $('reactionRows').querySelectorAll('[data-demo],[data-reaction="sleep"]')){
  const id=button.dataset.demo||'sleepOn',input=$(id);
  if(input?.type==='checkbox'){
    const label=document.createElement('label'),mirror=document.createElement('input');
    label.className='toggle';
    mirror.type='checkbox';
    mirror.setAttribute('role','switch');
    const name=button.querySelector('span');
    name.id=id+'CardLabel';
    mirror.setAttribute('aria-labelledby',name.id);
    mirror.checked=input.checked;
    mirror.onchange=()=>{if(input.checked!==mirror.checked)input.click()};
    input.addEventListener('change',()=>mirror.checked=input.checked);
    document.addEventListener('hypr-settings',()=>mirror.checked=input.checked);
    label.append(mirror);button.after(label);
  }
  if(!button.dataset.demo)continue;
  button.onclick=()=>{
    if(experiment?.card===button){stopExperiment();return}
    if(id==='left')previewClickEffect(id);
    else{
      play(false);
      experiment={input,start:previewClock(),get label(){return button.querySelector('span').firstChild.textContent}};
      $('monitor').dataset.experiment=id;
    }
    experiment.card=button;
    evaluate();
  };
}
$('reactionRows').addEventListener('click',event=>{
  const button=event.target.closest('[data-reaction]');
  if(button?.dataset.reaction==='sleep'){
    if($('timingPanel').hidden)document.querySelector('[aria-controls="timingPanel"]').click();
    gallery('reaction');
    $('sleepTiming').scrollIntoView({block:'nearest',behavior:reduce.matches?'instant':'smooth'});
  }
  if(button)previewReaction(button.dataset.reaction);
});
function drawEffectThumbnail(canvas,kind){
  const c=canvas.getContext('2d'),d=+radius.value,r=d/2,edge=+$('edge').value;
  const cap={diameter:d,length:0,bend:0,x:0,y:0},tone=cursorTint();
  // Frame settled poses in dot radii without touching the live preview clock.
  const badge=kind==='languageOn'||kind==='capsOn',wide=kind==='languageOn';
  const unit=clamp(Math.sqrt(r*.25),.94,1.34)/r;
  const [height,x=0,y=0]=badge?[2.6+20*unit+(wide?1.56:0),-(wide?13.25:8.15)*unit,8.1*unit+(wide?.65:0)]:({
    navigationOn:[4.1,.88,-.25],mediaOn:[4.8,-1.34,.83],volumeOn:[5,-1.1],
    shortcutsOn:[7.2],selectAll:[4.8],findOn:[5.9,-.45,-.45],saveOn:[4.9,-.56,.84],
    enterKey:[Math.max(4.8,1.3*(3+$('gap').valueAsNumber/r))],
    historyOn:[6,-.84],weightOn:[7.2],ctrlDragOn:[4.5,-.83,-.5],linkDragOn:[6.5,-1.49,-1.49],
    systemZoomOn:[4.3],sliderOn:[4],forbidden:[5.5],left:[6.4]
  })[kind]||[3.8];
  const scale=canvas.height/(height*r);
  c.save();c.resetTransform();c.clearRect(0,0,canvas.width,canvas.height);
  c.translate(canvas.width/2,canvas.height/2);c.scale(scale,scale);c.translate(x*r,y*r);
  c.lineCap=c.lineJoin='round';
  if(kind==='forbidden')drawNoDrop(c,r,edge,1);
  else if(kind==='selectAll'||kind==='findOn'||kind==='ctrlDragOn'){
    drawShortcut(c,kind,body().value,scale,cap,tone,260,1);
  }else if(kind==='enterKey'){
    typingDots(c,r,1,typingChoice,true,+$('gap').value,0,0,0,0,tone,0,.9);
  }else if(kind==='saveOn'){
    paint(c,saveShape(c,body().value,111),scale,cap,0,tone);
  }else if(kind==='systemZoomOn'||kind==='linkDragOn'){
    const link=kind==='linkDragOn',id=link?'prCursorID-5':'prZoomIn';
    drawAdobe(c,id,r,accent,color,edge,1,.72,+link,id,1,link?{link:1}:{zoom:1});
  }else if(kind==='weightOn'){
    paint(c,{...body().value,grip:1,cross:1.85*r,tail:0},scale,cap,0,tone);
  }else if(kind==='sliderOn'){
    for(const side of [-1,1]){
      c.save();c.translate(side*1.72*r,0);drawDrop(c,cap,false,cursorTint(1));c.restore();
    }
  }else{
    if(badge||kind==='navigationOn')drawCuePreview(c,kind,badge?490:237,r,edge);
    if(kind==='mediaOn'||kind==='shortcutsOn')drawSystemPreview(c,kind,530,r,edge);
    if(kind==='volumeOn')drawVolumePreview(c,760,r,edge);
    if(kind==='left')drawRipple(c,{start:0,diameter:d,ink:accent},[],96);
    if(kind==='releaseOn')recoilTransform(c,.55,0,1);
    if(kind==='historyOn'){
      c.beginPath();c.arc(0,0,r*2.32,-1.06,1.3);
      if(edge){c.lineWidth=.72*r;c.strokeStyle=borderColor;c.stroke()}
      c.lineWidth=.72*r-2*Math.min(edge,.155*r);c.strokeStyle=accent;c.stroke();
    }
    drawDrop(c,cap,false,tone);
  }
  c.restore();
}
