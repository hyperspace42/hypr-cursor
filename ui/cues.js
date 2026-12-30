function drawSystemPreview(c,kind,ms,r,edge){
  const cycle=1125;
  const age=ms%cycle,part=Math.floor(ms/cycle);
  const fan=kind==='shortcutsOn'&&part%2,flex=Math.sqrt(+spring.value*.01);
  const gatherAt=315,stagger=38,drag=fan?Math.max(.38,1-.82*flex):1-.62*flex;
  function open(delay,end=525){
    if(age<=delay)return 0;
    const enter=springStep((Math.min(age,end)-delay)*.001,29,drag);
    if(age<=end)return 1-enter[0];
    const leave=springStep((age-end)*.001,23,fan?.78-.32*flex:.76);
    return leave[4]>=3.77?0:Math.max(0,leave[0]*(1-enter[0])-leave[1]*enter[2]);
  }
  const player=kind==='mediaOn'&&part%3===0,repeat=player&&part%6===3;
  const end=fan?gatherAt:repeat?925:player?760:525;
  const a=open(0,fan?end+stagger:end),b=open(32,end),tail=fan?open(32,end+2*stagger):0;
  if(a<=0&&b<=0&&tail<=0)return;
  c.save();
  c.scale(r,r);
  function paint(w,rim){
    if(w<=0)return;
    const border=Math.min(edge/r,rim);
    if(border){c.strokeStyle=borderColor;c.lineWidth=2*w;c.stroke()}
    c.strokeStyle=accent;c.lineWidth=2*(w-border);c.stroke();
  }
  function bar(x,y,h,w,rim){
    c.beginPath();c.moveTo(x,y-h);c.lineTo(x,y+h);paint(w,rim);
  }
  if(kind==='shortcutsOn'){
    if(fan){
      for(const i of [-1,0,1]){
        const k=i<0?b:i===0?a:tail;
        const bend=age>=gatherAt?k*Math.max(0,1-k)*flex:0;
        const angle=i*.72*(age>=gatherAt?1:b)-1.42*bend;
        const reach=k*(2.26+7.5*k*k*bend);
        bar(reach*Math.sin(angle),-reach*Math.cos(angle),0,.62*k,.21*k);
      }
    }else for(let i=0;i<4;i++){
      const k=i%2?b:a;
      bar(0,2.27*k,.29*k,.35*k,.15*k);
      c.rotate(Math.PI*.5);
    }
  }else if(player&&age>260){
    const damping=Math.max(.41,1-.84*flex),time=Math.min(age,end);
    let [t,speed]=advanceCue(0,0,1,(repeat?Math.min(time,370):time)-260,27,damping);
    if(repeat&&time>370)[t,speed]=advanceCue(t,speed,0,Math.min(time,545)-370,27,damping);
    if(repeat&&time>545)[t]=advanceCue(t,speed,1,time-545,27,damping);
    const bend=Math.sin(Math.PI*t),y=-1.52*a,h=(.76-.145*bend)*a;
    const left=(1.83+.09*bend)*a,hinge=left+1.16*Math.max(0,1-t)*a;
    const tip=Math.max(hinge,(2.99+.31*t-.21*bend)*a);
    c.beginPath();
    for(const x of [left,hinge]){c.moveTo(x,y-h);c.lineTo(x,y+h)}
    for(let i=-2;i<=2;i++){c.moveTo(hinge,y+i*h*.5);c.lineTo(tip,y)}
    paint(.39*a,.16*a);
  }else{
    const pause=player,sign=part%3===2?-1:1;
    const w=(pause?.39:.65)*b,y=-1.52*a;
    bar(sign*(pause?1.83:2.86)*a,y,.76*a,.39*a,.16*a);
    bar(sign*(pause?2.99:1.55)*b,y*b-(1-b)*b,pause?.76*b:0,w,.4*w);
  }
  c.restore();
}

const navigationReturn=203,navigationExit=126;
function advanceCue(x,speed,target,ms,rate,damping){
  if(ms>0&&Math.abs(x-target)<.0008&&Math.abs(speed)<.012)return [target,0];
  const [a,b,c,d]=springStep(Math.max(0,ms)*.001,rate,damping);
  return [target+(x-target)*a+speed*b,(x-target)*c+speed*d];
}
function navigationPose(value,age,initial){
  const heat=initial?.heat||0,flex=Math.sqrt(+spring.value*.01)*(1-.65*heat);
  const t=Math.max(0,age-50),ease=1-Math.exp(-t/16);
  let [roll,rollRate]=advanceCue(initial?.roll??(-.93*value),initial?.rollRate||0,value,
    initial?age:t-16*ease,29-5*flex,1-.51*flex);
  if(!initial)rollRate*=ease;
  if(initial?.kick){
    const p=clamp(age/130);
    roll-=initial.kick*16*p*p*(1-p)*(1-p);
    rollRate-=initial.kick*32*p*(1-p)*(1-2*p)/.130;
  }
  let [side,sideRate]=advanceCue(initial?.side||0,initial?.sideRate||0,1,age,62,1-.27*flex);
  const u=clamp((age-navigationReturn)/navigationExit),keep=1-u*u*u*(10+u*(-15+6*u));
  sideRate=sideRate*keep-side*30*u*u*(1-u)*(1-u)*1000/navigationExit;
  side*=keep;
  const elapsed=age+(initial?.elapsed||0),fold=Math.min(clamp(side),smooth(clamp(elapsed/96)));
  return {roll,rollRate,side,sideRate,heat,elapsed,fold,origin:initial?.origin??-value};
}
function navigationAngle(ride,k){
  if(Math.abs(ride)>1)ride=Math.sign(ride)*(1+.2*Math.tanh((Math.abs(ride)-1)*5));
  return Math.PI*.5-.34*ride-.91*ride*k;
}
function orbitPartner(nav,r,v){
  const k=clamp(nav.side),phase=navigationAngle(nav.roll-.014*nav.rollRate,k);
  const fold=smooth(clamp((nav.elapsed-152)/100)),weight=smooth(clamp(nav.fromTyping/.8));
  const reach=r*(1-fold)*weight*k;
  return {x:reach*(-2.04*Math.cos(phase)+.36*(v.lagX||0)),y:reach*(-2.04*Math.sin(phase)+.36*(v.lagY||0)),
    size:r*.66*weight*Math.sqrt((1-fold)*k),fold,weight};
}
function rollText(ink,r,amount,nav,v){
  const k=clamp(nav.side),fold=nav.fold;
  const pulse=Math.sin(Math.PI*fold),join=fold+.14*pulse,kick=Math.sqrt(+spring.value*.01)*pulse;
  const theta=navigationAngle(nav.roll,k);
  const x=r*(2.12*Math.cos(theta)+.288*v.lagX),y=r*(2.12*Math.sin(theta)+.288*v.lagY);
  const mate=nav.fromTyping>0&&nav.elapsed<252?orbitPartner(nav,r,v):null;
  const right=smooth(clamp(.5+nav.roll*.8)),text=smooth(clamp(amount/.48)),reach=lerp(k,1,text);
  const keys=smooth(clamp(ink.nx/.58)),first={...ink.glyphs[0]},last={...ink.glyphs[2]};
  ink.nav=join-.24*kick*(1-keys);
  ink.glue=lerp(ink.glue,0,join)+.39*r*Math.sin(Math.PI*join);
  ink.retire=lerp(ink.retire,2*r*keys,join);
  ink.rhythm=lerp(ink.rhythm,1,join);
  const returnPulse=mate?Math.sin(mate.fold*Math.PI)*mate.weight:0;
  ink.glue+=.51*r*returnPulse;
  for(const [i,dot] of ink.glyphs.entries()){
    const bead=i===1+nav.origin;
    if(i!==1){
      const pick=bead?right:1-right;
      dot.x=lerp(first.x,last.x,pick);dot.y=lerp(first.y,last.y,pick*(bead?lerp(1,keys,mate?smooth(clamp(nav.elapsed/84)):1):1));
      dot.h=lerp(first.h,last.h,pick);dot.size=lerp(first.size,last.size,pick);
      dot.tint=lerp(first.tint,last.tint,pick);
    }
    let u=bead?lerp(1,fold,mate?lerp(1,text,mate.fold):text):join,scale=bead?.74*lerp(Math.sqrt(k),1,text):i===1?1:0;
    if(bead)u=lerp(u,fold,keys*smooth(clamp(1-k/.48)));
    const resting=i!==1&&!bead;
    if(resting&&mate){
      u=smooth(clamp((nav.elapsed-11)/84))*(1-mate.fold*(1-smooth(clamp((join-.08)/.91))));
      dot.size*=lerp(1,keys,mate.fold);
      dot.x=lerp(dot.x,ink.ny*mate.x+ink.nx*mate.y,u);
      dot.y=lerp(dot.y,ink.ny*mate.y-ink.nx*mate.x,u);
      dot.tint=lerp(dot.tint,1-smooth(clamp((mate.fold-.35)/.48)),u);
      scale=mate.size/r;
    }else if(resting){
      const gatherIn=1-smooth(clamp((join-.08)/.91));
      dot.x*=gatherIn;dot.y*=gatherIn;
      dot.size*=keys;u=1-gatherIn;
    }else{
      dot.x=lerp(dot.x,bead?(ink.ny*x+ink.nx*y)*reach:0,u);
      dot.y=lerp(dot.y,bead?(ink.ny*y-ink.nx*x)*reach:0,u);
    }
    dot.h*=1-u;
    dot.size=lerp(dot.size,r*scale,u)+r*kick*(bead?-.08:i===1?.11:0);
    if(i===1)dot.size+=.095*r*returnPulse;
    if(!resting)dot.tint=lerp(dot.tint,bead?1:0,bead?smooth(clamp(fold*1.7)):join);
    ink.boundX=Math.max(ink.boundX,Math.abs(dot.x)+dot.h+dot.size);
    ink.boundY=Math.max(ink.boundY,Math.abs(dot.y)+dot.h+dot.size);
  }
}
function cueEase(t){
  t=clamp(t);
  return t*t*t*(10+t*(6*t-15));
}
function cueBump(t,a,b,d){
  return cueEase((t-a)/(b-a))*(1-cueEase((t-b)/(d-b)));
}
function badgePose(value,age,initial){
  const looseness=Math.sqrt(+spring.value*.01),flex=looseness*(1-.62*(initial?.heat||0));
  const wave=(rate,damp,start,end,to,from,speed)=>{
    const at=Math.min(end,age);
    const [x,u]=advanceCue(from||0,speed||0,to,at-start,rate,damp);
    return age<=end?[x,u]:advanceCue(x,u,0,age-end,rate,damp);
  };
  const [open,rate]=wave(23,1-.62*flex,0,670,1,initial?.open,initial?.rate);
  const [width,spread]=wave(28,1-.68*flex,initial?.label?0:34,612,+(value.length===2),initial?.wide,initial?.spread);
  const old=initial?.label&&age<64,exit=old?initial.alpha*(1-smooth(clamp(age/54))):1;
  const label=old?initial.label:value,letterAge=old?initial.letterAge:age;
  const target=+(value!=='a'),tint=initial?.label?lerp(initial.tint,target,smooth(clamp((age-32)/76))):target;
  const squash=(initial?.squash||0)*(1-smooth(clamp(age/67)))+
    looseness*(.19*cueBump(age,0,56,123)-.105*cueBump(age,88,149,234)+.04*cueBump(age,196,255,324));
  return {open:Math.max(0,open),rate,wide:Math.max(0,width),spread,old,label,letterAge,tint,squash,alpha:exit};
}
function detachRoll(c,shape,r,tone){
  const {glyphs,nx,ny}=shape;
  const edge=+$('edge').value;
  c.save();
  c.lineCap='round';
  for(const g of [glyphs[0],glyphs[2]]){
    if(g.size<=.02)continue;
    const x=g.x*ny-g.y*nx,y=g.y*ny+g.x*nx;
    c.beginPath();c.moveTo(x,y-g.h);c.lineTo(x,y+g.h+.001);
    if(edge){c.lineWidth=2*g.size;c.strokeStyle=borderColor;c.stroke()}
    c.lineWidth=2*(g.size-Math.min(edge,.46*g.size));
    c.strokeStyle=washFill(c,cursorTint(lerp(tone.t,1,g.tint),false),c.lineWidth/2,y);c.stroke();
  }
  c.restore();
  const g=glyphs[1],size=r-join(shape.retire,r-g.size,shape.glue)*(1-smooth(clamp(shape.bar*(1-shape.nav)/r)));
  c.translate(g.x*ny-g.y*nx,g.y*ny+g.x*nx);
  c.scale(size/r,(size+g.h)/r);
  return cursorTint(lerp(tone.t,1,g.tint),false);
}
function drawCue(c,kind,value,age,r,edge,v={},p={},initial){
  function stroke(width,rim,fill,alpha){
    c.globalAlpha=alpha;
    if(rim){c.lineWidth=2*width;c.strokeStyle=borderColor;c.stroke()}
    c.lineWidth=2*(width-rim);c.strokeStyle=fill;c.stroke();
  }
  if(kind==='navigationOn'){
    const lagX=.45*r*(v.lagX||0),lagY=.45*r*(v.lagY||0);
    const pose=navigationPose(value,age,initial),{side:k,roll}=pose;
    if(k<=.01)return 0;
    const lift=(r*1.65+1.6)*smooth(clamp(Math.max(p.typing||0,p.reaction||0)));
    const theta=navigationAngle(roll,k),radius=r*.74*Math.sqrt(k);
    const x=Math.cos(theta)*2.12*r*k,y=Math.sin(theta)*2.12*r*k,alpha=smooth(clamp(k/.57));
    c.save();c.translate(lagX*.64*k,(lagY*.64+Math.max(lift,Math.min(r*1.6,(p.bar||0)*.63)))*k);
    if(edge)disc(c,x,y,radius,borderColor,alpha);
    disc(c,x,y,radius-Math.min(edge,.46*radius),accent,alpha);
    c.restore();return k;
  }
  const {open,wide,squash,old,letterAge,label,tint}=badgePose(value,age,initial);
  if(!c||open<=.02)return open;
  const looseness=Math.sqrt(+spring.value*.01);
  value=label;
  const factor=clamp(Math.sqrt(r*.25),.94,1.34),size=factor*open,h=7.6*size,span=5.1*wide*factor;
  const lag=(4.1+1.25*smooth(clamp(wide)))*factor;
  const x=(r+8.7*factor+lag*(v.badgeX||0))*open+span;
  const y=-(r+8.6*factor-lag*(v.badgeY||0))*open-3*factor*Math.sin(Math.PI*clamp(open))-1.3*r*smooth(clamp(wide));
  c.save();c.lineCap='round';c.translate(x,y);c.scale(1-squash,1+squash);
  const tone=cursorTint(tint,false),fill=tone.fill,alpha=smooth(clamp(open/.58)),rim=Math.min(edge,h*.2);
  if(span>.001){
    c.beginPath();c.moveTo(-span,0);c.lineTo(span,0);
    stroke(h,rim,fill,alpha);
  }else{
    if(rim)disc(c,0,0,h,borderColor,alpha);
    disc(c,0,0,h-rim,fill,alpha);
  }
  c.font='bold 80px "Segoe UI", sans-serif';c.textAlign='left';c.textBaseline='alphabetic';
  for(let i=0;i<value.length;i++){
    const t=letterAge-66-i*29,u=clamp(t/92),exit=old?smooth(clamp((age-i*10)/54)):0;
    let reveal=(.67*smooth(u)+.33*cueEase(u))*smooth(clamp((open-.44)/.36))*(old?initial.alpha*(1-exit):1);
    if(value.length===2)reveal*=smooth(clamp((wide-.16)/.65))*(1-smooth(clamp((letterAge-608+i*17)/76)));
    if(reveal<.01)continue;
    const spring=looseness*(.14*cueBump(t,36,90,160)-.036*cueBump(t,129,178,244));
    const box=c.measureText(value[i]),w=box.actualBoundingBoxRight+box.actualBoundingBoxLeft;
    const height=box.actualBoundingBoxAscent+box.actualBoundingBoxDescent;
    const letter=(value==='a'?7:8.1)*size;
    c.save();
    c.translate(value.length===2?(i?1:-1)*.81*span:0,size*((2.5-4.5*exit)*(1-reveal)-2.5*spring*(1-exit)));
    const width=value.length===2?Math.min(7.3*size,1.48*span):8.3*size;
    c.scale(Math.min(width/w,letter/height)*(.77+.23*reveal),letter*(.45+.55*reveal+spring)/height);
    c.globalAlpha=reveal;c.fillStyle=luma(tone.rgb)>140000?'#111':'#fff';
    c.fillText(value[i],box.actualBoundingBoxLeft-w*.5,box.actualBoundingBoxAscent-height*.5);
    c.restore();
  }
  c.restore();
  return open;
}
function drawCuePreview(c,kind,elapsed,r,edge){
  const navigation=kind==='navigationOn',period=navigation?562.5:1125;
  const age=elapsed%period-(navigation?42:110);
  const first=elapsed%(period*2)<period;
  const value=kind==='navigationOn'?(first?-1:1):kind==='capsOn'?(first?'A':'a'):(first?'EN':'RU');
  drawCue(c,kind,value,age,r,edge);
}
function localCue(kind,value){
  if(morph.checked&&!reduce.matches&&showLocalPointer()&&$(kind).checked){
    const at=performance.now(),prev=cursorBody.navigation;
    let initial;
    if(kind==='navigationOn'&&prev){
      const age=at-prev.at,pose=navigationPose(prev.value,age,prev.initial);
      if(age<navigationReturn||pose.side>.01){
        pose.heat=Math.min(1,(pose.heat+.52)*Math.exp(-Math.max(0,age-160)/340));
        if(prev.value===value)pose.kick=.39*value*(1-.45*pose.heat)*clamp(value*pose.roll);
        initial=pose;
      }
    }
    if(kind==='navigationOn'){
      if(shortcutOn)retireShortcut(at);
      const p=cursorBody.value;
      const foldText=initial?prev.foldText:!cursorBody.handoff&&!typingShortcut&&(p.typing>0||p.bar>0)&&p.reaction<=0&&
        p.axis<=0&&p.cross<=0&&!p.scrollX&&!p.scrollY;
      const fromTyping=initial?prev.fromTyping:foldText?clamp(p.typing):0;
      cursorBody.navigation={kind,value,at,initial,foldText,fromTyping,fromBar:initial?prev.fromBar:p.bar,consume:!initial&&fromTyping>0};
    }else{
      const current=cursorBody.cues;
      if(current&&at-current.at<960){
        const age=at-current.at;
        initial=badgePose(current.value,age,current.initial);
        initial.heat=Math.min(1,((current.initial?.heat||0)+.55)*Math.exp(-Math.max(0,age-180)/340));
        if(initial.open<=.12)initial.label=null;
        else initial.rate-=4*(1-.45*initial.heat)*Math.min(1,initial.open);
      }
      cursorBody.cues={kind,value,at,initial};
    }
    wake();
  }
}
document.addEventListener('keyup',e=>{
  if(e.code==='CapsLock')localCue('capsOn',e.getModifierState('CapsLock')?'A':'a');
});
