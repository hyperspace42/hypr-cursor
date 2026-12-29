function reactionThumbnails(){
  for(const button of $('reactionControls').querySelectorAll('[data-reaction]')){
    drawReactionThumbnail(button.querySelector('canvas'),button.dataset.reaction);
  }
}
function stopExperiment(){
  if(!experiment)return;
  experiment=null;
  delete $('monitor').dataset.experiment;
  evaluate();
}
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
  function bead(x,y,size,alpha){
    if(size<=0||alpha<=0)return;
    const rim=Math.min(edge,.44*size);
    disc(c,x,y,size-rim,accent,alpha);
    if(rim){
      c.save();c.globalAlpha=alpha;c.lineWidth=rim;c.strokeStyle=borderColor;
      c.beginPath();c.arc(x,y,size-rim/2,0,2*Math.PI);c.stroke();c.restore();
    }
  }
  if(kind==='browserCloseOn'&&!closing){
    const p=ms/470,k=ramp((p-.04)/.76);
    for(const side of [-1,1])bead(side*3.25*r*(1-k),0,.68*r*ramp(p/.2),1-ramp((p-.58)/.24));
    return;
  }
  function tabStroke(size){
    if(size<=0)return;
    c.save();c.lineJoin='round';
    if(edge){c.strokeStyle=borderColor;c.lineWidth=2*size;c.stroke()}
    c.strokeStyle=accent;c.lineWidth=2*(size-Math.min(edge,.41*size));c.stroke();
    c.restore();
  }
  if(closing&&ms>=350){
    const t=ms-350;
    if(t>=411)return;
    const bump=(a,b,d)=>ease(t,a,b)*(1-ease(t,b,d));
    const close=ease(t,0,159),run=ease(t,92,346),pull=.114*bump(0,62,162);
    const x=2.48*(1-run)+pull,y=-1.98*(1-run)-.69*Math.sin(Math.PI*run)-pull;
    const arm=.86*(1-close),dye=1-ease(run,.60,1);
    const width=.437+.326*close-.35*ease(run,.61,1),contact=bump(169,269,411);
    const shapes=[
      {ax:0,ay:0,bx:0,by:0,width:1+.083*contact,dye:.12*contact,merge:0},
      {ax:x-arm,ay:y,bx:x+arm,by:y,width,dye,merge:.46*Math.sin(Math.PI*run),edge:.41*width}
    ];
    if(arm)shapes.push({ax:x,ay:y-arm,bx:x,by:y+arm,width,dye,merge:0,edge:.41*width});
    drawHandoff(c,r,edge,shapes);
    return true;
  }
  if(kind==='browserOpenOn'||closing){
    if(ms>=580)return;
    const exit=clamp((ms-360)/220),flight=ramp(ms/205),tension=4*flight*(1-flight);
    const rest=ramp((ms-232)/116),lift=ramp(exit);
    const bloom=ramp((ms-158)/108)*(1-ramp(exit/.7));
    const scale=r*ramp(ms/95)*(1-ramp((exit-.31)/.69));
    const x=r*(2.84*flight-.36*rest+.24*lift),y=r*(-2.34*flight-.46*tension+.36*rest-.57*lift);
    const arm=scale*(1.02-.16*rest)*bloom,width=scale*(.825-.215*tension-.388*bloom);
    const tail=scale*1.12*tension*(1-bloom);
    c.beginPath();
    c.moveTo(x-arm,y);c.lineTo(x+arm,y);
    c.moveTo(x,y-arm);c.lineTo(x,y+arm);
    if(tail){c.moveTo(x,y);c.lineTo(x-.86*tail,y+.53*tail)}
    tabStroke(width);
    return;
  }
  const p=ms/540,dir=Math.floor(cycle/2)%2?-1:1;
  const turn=cycle%2&&ms>=225,age=ms-225;
  if(turn?age>=399:p>=1)return;
  function point(clock){
    let t=clock/540;
    if(turn&&clock>225){
      const v=clamp((clock-225)/355),u=1-v;
      t=(u*u*(225*u+1030*v)+225*u*v*v)/540;
    }
    const wind=ramp(t/.17),land=ramp((t-.62)/.24);
    const k=ramp((t-.12)/.56);
    return [dir*(-2.55-.42*wind+6.21*k-.62*land),.18*wind-2.64*Math.sin(Math.PI*k)-.34*land];
  }
  const [hx,hy]=point(ms),count=turn?12:4;
  const life=turn?1-ease(age,260,399):ramp(p/.165)*(1-ramp((p-.735)/.265));
  let x=hx,y=hy;
  c.beginPath();c.moveTo(r*x,r*y);
  for(let i=1;i<=count;i++){
    [x,y]=point(ms-60.48*(turn?life:1)*i/count);
    c.lineTo(r*x,r*y);
  }
  const stretch=Math.hypot(x-hx,y-hy);
  const size=r*(.94-.29*ramp(stretch/1.82))*life;
  tabStroke(size);
}
function previewLeftRing(c,t,diameter){
  const u=1-clamp(t),left=u*(.4+.6*u*u);
  c.scale(1.32-1.08*left,1.32-1.14*left);
  c.globalAlpha=.62*left;
  c.strokeStyle=accent;c.lineWidth=2;
  c.beginPath();c.arc(0,0,diameter*.5-1,0,Math.PI*2);c.stroke();
}
function drawExperiment(c,now){
  const {input,start}=experiment,kind=input.id,enabled=input.checked&&!reduce.matches;
  const elapsed=reduce.matches?0:Math.max(0,now-start),ms=elapsed%2250;
  const ease=(a,b)=>smooth(clamp((ms-a)/(b-a)));
  const d=+radius.value,r=d/2,edge=+$('edge').value;
  const disk=$('diskOn').checked?+$('diskSize').value:0;
  const sliderRoom=kind==='sliderOn'?4.7*d+1.8*+$('gap').value:0;
  const ring=input===ripple||input===followRipple?clamp(d*3.5,20,50):0;
  const factor=clamp(Math.min((zoom.clientHeight-85)/Math.max(5*d,disk+2*d,sliderRoom,1.32*ring),
    (zoom.clientWidth-48)/Math.max(7*d,disk+4*d,sliderRoom,1.32*ring+2.4*d)),.5,21);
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
  if(ring){
    const inward=ms>=1125,age=ms%1125-120;
    const start=(inward?1:-1)*1.2*d;
    const x=reduce.matches?0:start*(1-2*smooth(clamp((age-25)/405)));
    c.save();c.translate(x,0);halo();drawDrop(c,cap,false,cursorTint(1));c.restore();
    const t=age/(inward?rightMs:470);
    if(ripple.checked&&t>=0&&t<1&&(!inward||morph.checked)){
      c.translate(followRipple.checked?x:start,0);
      if(inward)rightRing(c,t,d,accent);
      else previewLeftRing(c,t,ring);
    }
  }else if(kind==='saveOn'){
    halo();
    const age=ms<1330?ms-300:ms-1330;
    if(enabled&&age>=0&&age<560)drawSave(c,body().value,scale,{...cap,x:0,y:0},age);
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
    const move=ease(0,440)-ease(1380,1850);
    c.translate(d*(2*move-1),d*(.16-.32*move));
    const t=clamp((ms-760)/320),rise=Math.sin(Math.PI*Math.min(1,t/.42));
    const size=enabled&&ms<1380?1+.07*rise*rise-smooth(clamp((t-.12)/.88)):1;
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
    c.translate(d*3.25*(push-back-.5),0);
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
$('reactionControls').addEventListener('click',event=>{
  const button=event.target.closest('[data-reaction]');
  if(button?.dataset.reaction==='sleep'){
    if($('timingPanel').hidden)document.querySelector('[aria-controls="timingPanel"]').click();
    gallery('reaction');
    $('sleepTiming').scrollIntoView({block:'nearest',behavior:reduce.matches?'instant':'smooth'});
  }
  if(button)previewReaction(button.dataset.reaction);
});
