// Run the normal springs behind a handoff, ready for a different action to interrupt it.
function handoffTarget(b,kind,now){
  const v=b.value;
  b.requested=kind;
  if(reduce.matches||b===cursorBody&&(!custom||!morph.checked)){
    b.handoff=null;b.pasting=false;
    return kind;
  }
  if(kind!=='paste')b.pasting=false;
  if(!b.handoff){
    let path;
    const roll=b.navigation,rolling=roll&&now-roll.at<navigationReturn+navigationExit&&kind!=='paste';
    if(rolling&&roll.consume){
      if(kind!=='typing'&&!v.bar)v.typing=b.velocity.typing=0;
      roll.consume=false;
    }
    if(rolling&&!roll.foldText&&kind==='typing'&&!v.ban&&!geometryKind(v)&&navigationPose(roll.value,now-roll.at,roll.initial).fold>=.998)roll.foldText=true;
    if(rolling&&roll.foldText&&!v.reaction&&(b.goal.bar>0||b.goal.typing>0)&&(kind==='scrollX'||kind==='scrollY')&&
       navigationPose(roll.value,now-roll.at,roll.initial).fold>.998){
      v.bar=b.velocity.bar=v.typing=b.velocity.typing=b.velocity.diameter=0;
      v.diameter=+radius.value;
    }
    if(b.goal.typing&&v.typing>=.8&&v.bar>0&&!v.reaction&&clipboardActions.includes(kind))return 'typing';
    const shortcut=b===cursorBody&&(typingShortcut||outgoing.size||shortcutOn&&shortcutOn!=='saveOn');
    if(!rolling&&!shortcut&&b.goal.typing&&v.typing>=.8&&v.bar<=.1&&v.reaction<.05&&(kind==='dot'||kind==='link'||kind==='text'||kind==='paste')){
      if(Math.abs(v.scrollX)+Math.abs(v.scrollY)>.022)return 'typing';
      path=kind==='link'?'dot':kind;
      b.pasting=kind==='paste';
      if(b.pasting)b.replay=false;
    }else if((kind==='scrollX'||kind==='scrollY')&&b.nextEffect==='pan'&&b.effect==='pan'&&v.reaction>=.75)path='pan';
    if(path)b.handoff={path,ms:0,settle:0,phase:now,rate:clamp(duration.value/560,.55,1.6),
      amount:clamp(path==='pan'?v.reaction:v.typing),end:{dot:432,text:495,paste:791,pan:553}[path]};
  }
  const h=b.handoff;
  if(h?.path==='pan'&&(h.settle||!['pan','scrollX','scrollY'].includes(kind))&&!['dot','link','text'].includes(kind))return 'dot';
  if(h&&h.path!=='pan'){
    h.bridge=!['dot','link','text','typing'].includes(kind)&&!(kind==='paste'&&b.pasting)||
      kind==='typing'&&(h.path==='paste'||h.settle>0);
    if(h.bridge)return h.path==='dot'||h.toDot?'dot':'text';
  }
  return b.pasting?'text':kind;
}
function typingClock(h){
  const lag=h.path==='text'?113:95;
  return h.phase+lag*(1-Math.exp(-h.ms/lag));
}
function advanceHandoff(b,step){
  const h=b.handoff,kind=b.requested,pan=h.path==='pan';
  const reverse=pan?kind==='pan':!h.settle&&kind==='typing'&&h.path!=='paste'&&h.ms<355;
  if(h.bridge&&b.replay&&!b.value.reaction){b.effect='';b.replay=false}
  const keep=pan?kind==='scrollX'||kind==='scrollY':h.path===kind||h.path==='dot'&&kind==='link'||
    h.path==='paste'&&(kind==='text'||kind==='dot');
  if(!step||b.replay||!pan&&b.typing!==typingChoice){b.handoff=null;return}
  const dt=step[4]*duration.value/6800;
  const field=kind==='dot'||kind==='text'||kind==='link';
  const redirect=b===cursorBody&&shortcutOn&&shortcutOn!=='saveOn'||!keep||h.path==='paste'&&h.ms>451&&h.toDot!==(kind==='dot');
  if(pan&&(h.settle||!keep&&!reverse)){
    if(!h.settle){
      const v=b.value,u=b.velocity;
      b.fold=v.blend=u.blend=v.reaction=u.reaction=0;
      v.scrollX=v.scrollY=u.scrollX=u.scrollY=0;
    }
    h.settle=clamp(h.settle+dt/.088);
    h.ms=Math.min(h.end,h.ms+dt*1000/h.rate*(1-h.settle));
    if(h.settle===1){b.handoff=null;aim(b,kind)}
    return;
  }
  if(!pan&&(h.bridge||field&&(h.settle||redirect))){
    h.settle=clamp(h.settle+dt/(h.bridge?.076:.096));
    h.ms=Math.min(h.end,h.ms+dt*1000/h.rate*(1-h.settle));
    b.value.typing=Math.min(b.value.typing,1-h.settle);
    b.velocity.typing=b.value.tail=b.velocity.tail=0;
    if(h.settle>=1){
      b.handoff=null;
      if(h.bridge)aim(b,kind);
    }
    return;
  }
  if(!keep&&!reverse){
    if(kind==='typing'&&!pan&&h.ms>=355){
      b.value.typing=b.velocity.typing=0;
      if(h.path==='text'){
        const unit=Math.sqrt(+radius.value/6),impulse=+radius.value*caretImpulse(h.ms);
        b.value.bar=6.8*unit+.064*impulse;b.value.diameter=5*unit-.025*impulse;
        b.velocity.bar=b.velocity.diameter=0;
      }
    }
    b.handoff=null;return;
  }
  if(!h.started){
    h.started=true;
    if(pan){
      h.bearing=Math.atan2(-b.goal.scrollX,b.goal.scrollY);
      h.origin=Math.round(h.bearing/(Math.PI/2))*Math.PI/2;
      h.power=Math.hypot(b.goal.scrollX,b.goal.scrollY);h.bias=1;
    }
    return;
  }
  if(pan&&!reverse){
    const k=1-Math.exp(-dt/.038);
    const delta=Math.atan2(-b.goal.scrollX,b.goal.scrollY)-h.bearing;
    const sign=Math.cos(delta)<-1e-6?-1:1,angle=h.bearing,reach=h.power,color=h.bias;
    h.bearing+=k*Math.atan2(sign*Math.sin(delta),sign*Math.cos(delta));
    h.power=lerp(h.power,Math.hypot(b.goal.scrollX,b.goal.scrollY),k);
    h.bias=lerp(h.bias,sign,1-Math.exp(-dt/.058));
    if(h.ms+dt*1000/h.rate>=h.end&&dt>0){
      const p=b.value,u=b.velocity;
      p.scrollX=-sign*Math.sin(angle)*reach;p.scrollY=sign*Math.cos(angle)*reach;
      p.reverse=.5*(1-sign*color);
      u.scrollX=(-sign*Math.sin(h.bearing)*h.power-p.scrollX)/dt;
      u.scrollY=(sign*Math.cos(h.bearing)*h.power-p.scrollY)/dt;
      u.reverse=.5*sign*(color-h.bias)/dt;
    }
  }
  h.toDot=kind==='dot';
  if(!reverse)h.resumeAt=0;
  else if(!pan&&!h.resumeAt){h.resumeAt=h.ms;h.resumePhase=typingClock(h)}
  h.ms+=dt*(reverse?-1600:1000)/h.rate;
  if(reverse&&h.resumeAt>0)h.phase+=lerp(bodyClock(b),h.resumePhase,smooth(clamp(h.ms/h.resumeAt)))-typingClock(h);
  if(h.ms>0&&h.ms<h.end)return;
  if(pan&&reverse){
    b.value.scrollX=b.value.scrollY=b.velocity.scrollX=b.velocity.scrollY=0;
    b.effect='pan';
    b.fold=b.velocity.reaction=b.value.blend=b.velocity.blend=0;
    b.value.reaction=1;
  }else if(!pan){
    b.value.typing=+reverse;
    if(h.path!=='dot'||reverse){b.value.diameter=b.goal.diameter;b.velocity.diameter=0}
    b.value.bar=b.goal.bar;
    b.velocity.typing=b.velocity.bar=0;
  }
  b.handoff=null;
}

// Coordinates and distances are measured in resting dot radii. All parts share one outline.
function drawHandoff(c,r,edge,shapes,field={}){
  const matrix=c.getTransform(),unit=Math.max(4,Math.hypot(matrix.a,matrix.b)*1.12);
  const perRadius=unit*r,trim=edge/r;
  let ex=0,ey=0;
  const parts=shapes.map(({ax,ay,bx,by,width,dye,merge=0,arc=0,mid=0,angle=0,edge=trim})=>{
    const dx=arc?Math.cos(mid):bx-ax,dy=arc?Math.sin(mid):by-ay;
    const line=Math.min(trim,edge,arc?Infinity:.44*width);
    ex=Math.max(ex,(arc||Math.max(Math.abs(ax),Math.abs(bx)))+width);
    ey=Math.max(ey,(arc||Math.max(Math.abs(ay),Math.abs(by)))+width);
    return {ax,ay,dx,dy,width,dye,merge,arc,trim:line,inv:1/(dx*dx+dy*dy||1),sin:Math.sin(angle),cos:Math.cos(angle)};
  });
  if(field.oval){ex=Math.max(ex,field.rx);ey=Math.max(ey,field.ry)}
  if(field.flow)ey=Math.max(ey,.548*field.flow+1.26);
  const {returnMix,returnStem,returnRadius,rgb=normalRGB}=field;
  const ca=Math.cos(field.returnAngle||0),sa=Math.sin(field.returnAngle||0);
  const strength=returnMix?clamp(returnStem/returnRadius):0;
  if(returnMix){ex=Math.max(ex,returnRadius);ey=Math.max(ey,returnRadius+returnStem)}
  const startX=Math.ceil((ex+.32)*perRadius),startY=Math.ceil((ey+.32)*perRadius);
  const w=startX*2,h=startY*2,ctx=c.canvas===zoom||c===previewLayer?fine:brush;
  if(ctx===fine)previewKey='';
  const image=inkTile(ctx,w,h),ink=image.data;
  const {oval,rx,ry,transfer,tx,ty,shade,gradient,hot,span,heat,caret,stem,flow,depth,flowMix,gradientMix,fade}=field;
  for(let j=0;j<h;j++){
    const y=(j+.5-startY)/perRadius;
    let base=0,pigment=0,offset=0,extra=0;
    if(gradient){
      base=smooth(clamp(.34-y/(stem+caret)));
      if(field.history)base=field.history(base,y/((stem+caret)*.78));
      if(heat)base=lerp(base,smooth(clamp(1.43-Math.abs(y-hot)/span)),heat);
    }
    if(flow){
      const bias=field.bias,lo=flow*(.048*bias-.5),tip=clamp(y,lo,lo+flow);
      const at=(tip-lo)/flow,z=.5+bias*(at-.5);
      offset=y-tip;
      extra=depth*(.23*smooth(clamp((z-.18)/.78))+.042*smooth(clamp(1-z/.4)));
      pigment=depth*smooth(clamp((1-Math.abs(at-(1+bias)*.5)*(1+.36*(1-bias**4)))*1.32-.12));
    }
    for(let i=0;i<w;i++){
      const x=(i+.5-startX)/perRadius;
      let d=Infinity,tint=0,line=0;
      for(let n=0;n<parts.length;n++){
        const s=parts[n];
        let a=x-s.ax,b=y-s.ay;
        if(s.arc){
          const u=a*s.dx+b*s.dy,v=Math.abs(b*s.dx-a*s.dy);
          if(u*s.sin>=v*s.cos){a=Math.sqrt(a*a+b*b)-s.arc;b=0}
          else{a=u-s.arc*s.cos;b=v-s.arc*s.sin}
        }else{
          const z=clamp((a*s.dx+b*s.dy)*s.inv);
          a-=s.dx*z;b-=s.dy*z;
        }
        const other=Math.sqrt(a*a+b*b)-s.width,k=s.merge||0;
        if(other>d+k+.22)continue;
        const m=k?smooth(clamp(.5+(d-other)/(k+.4))):+(other<d);
        tint=lerp(tint,s.dye,m);line=lerp(line,s.trim,m);
        d=join(d,other,k);
      }
      if(oval){
        const nx=x/rx,ny=y/ry,q=Math.sqrt(nx*nx+ny*ny);
        const dist=q?q*(q-1)/Math.sqrt((nx/rx)**2+(ny/ry)**2):-Math.min(rx,ry);
        d=lerp(d,dist,oval);
      }
      if(flow){
        d=lerp(d,Math.sqrt(x*x+offset*offset)-1-extra,flowMix);
        tint=lerp(tint,pigment,gradientMix);
        line=lerp(line,Math.min(trim,.46),flowMix);
      }
      const targetY=x*sa+y*ca;
      if(returnMix){
        const dx=x*ca-y*sa,dy=Math.max(0,Math.abs(targetY)-returnStem);
        d=lerp(d,Math.sqrt(dx*dx+dy*dy)-returnRadius,returnMix);
      }
      const index=(j*image.width+i)*4,coverage=.5-d*perRadius;
      if(coverage<=0){ink[index+3]=0;continue}
      if(transfer)tint=lerp(tint,smooth(clamp(shade+x*tx-y*ty)),transfer);
      if(gradient){
        tint=lerp(tint,base*(1-(fade||0)),gradient);
        line=lerp(line,Math.min(trim,lerp(.3*caret,.46,fade||0)),gradient);
      }
      if(returnMix){
        const at=targetY/(returnStem+returnRadius),shaft=smooth(clamp(.34-at));
        tint=lerp(tint,strength*(field.history?field.history(shaft,at/.78):shaft),returnMix);
        line=lerp(line,Math.min(trim,returnRadius*lerp(.46,.3,strength)),returnMix);
      }
      const border=clamp(1-coverage+line*perRadius)*clamp(line*perRadius);
      for(let k=0;k<3;k++)ink[index+k]=lerp(lerp(rgb[k],activeRGB[k],tint),borderRGB[k],border);
      ink[index+3]=255*clamp(coverage);
    }
  }
  stampTile(c,ctx,image,w,h,startX,startY,unit);
}

function handoffEase(t,a=0,b=1){
  const u=clamp((t-a)/(b-a));
  return u*u*u*(10+u*(6*u-15));
}
function caretImpulse(t){return handoffEase(t,162,315)*(1-handoffEase(t,315,495))}
function paintHandoff(c,b,xx,xy,yy,pinch=0){
  const h=b.handoff,t=h.ms,r=+radius.value*.5,edge=+$('edge').value;
  const shapes=[],field={rgb:cursorTint(b.value.ink).rgb,history:b.value.history};
  const ease=handoffEase;
  function glide(a,b){
    const u=clamp((t-a)/(b-a));
    return .67*smooth(u)+.33*ease(u);
  }
  const bump=(a,b,c)=>ease(t,a,b)*(1-ease(t,b,c));
  function cubic(t,a,b,c,d){
    const u=1-t;
    return u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
  }
  const bar=(ax,ay,bx,by,width,dye,merge=0)=>shapes.push({ax,ay,bx,by,width,dye,merge});
  if(h.path==='pan'){
    const arc=(arc,mid,angle,width,dye,merge,line)=>shapes.push({ax:0,ay:0,arc,mid,angle,width,dye,merge,edge:line});
    const power=clamp(h.power,.1,1.22);
    const travel=scrollSpan(2*r)*.86*power/r,depth=clamp(power);
    const front=glide(87,388),side=glide(0,274),melt=glide(76,237);
    const angle=field.returnAngle=h.bearing,cardinal=h.origin;
    const align=(cardinal-angle)*(1-glide(0,253));
    c.rotate(angle);
    const reach=1.16+1.28*h.amount,w=.44*h.amount,a=.21*h.amount;
    const tuck=1-smooth(clamp(h.settle/.79)),trail=1-smooth(clamp((h.settle-.10)/.82));
    const height=.65*glide(93,393);
    bar(0,-height,0,height,1,0);
    for(const i of [-1,1]){
      arc(tuck*lerp(reach,.32,side),(i===1?0:Math.PI)+align,a*(1-side),w-.102*side*h.amount,1-melt,.6*bump(27,135,275),.1672);
      const end=travel*(.5+.048*i*h.bias);
      arc(trail*lerp(reach,end,front),i*Math.PI/2+align,a*(1-front),lerp(w,1.0445+.0805*i*h.bias,front),
        1-(.5-.5*i*h.bias)*glide(161,357),.67*bump(102,238,394),lerp(.1672,edge/r,front));
    }
    Object.assign(field,{depth,bias:h.bias,flow:travel*(1+.044*bump(232,373,553)),gradientMix:glide(158,406),flowMix:glide(224,425)});
  }else{
    const scale=Math.sqrt(r/3)/r,caret=2.5*scale*(1+.14*pinch),stem=6.8*scale*(1-.26*pinch);
    const text=h.path==='text',phase=.008*typingClock(h);
    const residual=1-glide(0,190),lift=.12*(xx+yy);
    const dots=typingLayout(1,lerp(h.amount,1,glide(0,120)),b.typing,phase,b.value.gap/r,0,xx+lift,xy,yy+lift);
    for(const dot of dots){
      dot.h*=residual;
      dot.size=lerp(1,dot.size,residual);
    }
    const center=dots[1],cy=center.y*(1-(text?glide(0,182):ease(t,0,h.path==='dot'?185:155)));
    const spacing=2+b.value.gap/r;
    if(h.path==='dot'){
      const hit=bump(165,251,352)+.65*bump(255,324,432);
      const reach=.16*hit+center.h,dye=center.tint*(1-ease(t,30,394))+.12*hit;
      const growth=(b.value.diameter/(2*r)-1)*glide(120,405);
      bar(0,cy-reach,0,cy+reach,center.size+growth-.025*hit,dye);
      for(const i of [-1,1]){
        const dot=dots[1+i],delay=i===1?0:85;
        const k=ease(t,delay+30,delay+304),press=Math.sin(Math.PI*k);
        const x=dot.x*(1-k),y=dot.y*(1-ease(t,0,229+delay))-i*.52*press;
        bar(x,y-dot.h,x-i*.14*press,y+dot.h,
          dot.size-.46*ease(k,.19,1),lerp(dot.tint,dye,ease(k,.21,.76)),.56*press);
      }
    }else if(text){
      const growth=glide(92,375),impulse=caretImpulse(t);
      const reach=stem*growth+.128*impulse+center.h;
      const dye=center.tint*(1-glide(77,327));
      bar(0,cy-reach,0,cy+reach,lerp(center.size,caret,growth)+.035*bump(62,174,268)-.025*impulse,dye);
      const pull=bump(29,149,262),turn=glide(94,292);
      for(const i of [-1,1]){
        const dot=dots[1+i],x=dot.x*(1-glide(0,302))+i*.014*bump(0,41,98);
        const y=dot.y*(1-glide(0,188)),size=dot.size-.54*glide(64,289);
        bar(x,y-dot.h,x*(1-.23*pull),y*(1-.22*pull)+dot.h,size,lerp(dot.tint,dye,glide(117,239)),1.02*pull);
      }
      Object.assign(field,{caret,stem,gradient:glide(269,363),oval:glide(110,184)*(1-glide(221,311)),
        rx:lerp(spacing+1,caret,glide(-13,291)),ry:lerp(1.04,caret+stem,glide(104,371))+.11*impulse,
        transfer:glide(45,147),tx:.66*(1-turn)/Math.max(1.09,spacing*(1-glide(14,290))),
        ty:lerp(.081,1/(stem+caret),turn)+.161*bump(90,201,304),shade:.50-.16*turn});
    }else{
      const left=dots[0],right=dots[2],q=ease(t,25,287),warp=ease(t,0,264);
      const cushion=.28*bump(359,465,611),recover=ease(t,451,791),fade=h.toDot?recover:0;
      const top=(-stem*warp+.61*bump(0,228,470))*(1-fade),bottom=(stem*q+cushion)*(1-fade);
      bar(0,cy+top-center.h,0,cy+bottom+center.h,lerp(center.size,caret,warp)-.04*bump(194,365,539)+(1-caret)*fade,center.tint*(1-q));
      const fold=ease(t,10,295),lx=cubic(fold,left.x,left.x*.982,-.63,0);
      const ly=cubic(fold,left.y,.784*stem,1.182*stem,stem)*(1-fade);
      bar(lx,ly-left.h,lx,ly+left.h,left.size-.49*fold,left.tint*(1-fold),.56*Math.sin(Math.PI*fold));
      const climb=ease(t,0,274),down=ease(t,202,480);
      const x=cubic(climb,right.x,right.x*.873,.75,0);
      const y=(cubic(climb,right.y,-stem-.68,-stem-1.32,-stem-.83)+down*(2*stem+.83)+cushion)*(1-fade);
      const w=right.size-.102*ease(t,0,201)-.49*ease(t,413,728);
      bar(x,y-right.h,x,y+right.h,w,lerp(right.tint,1,ease(t,0,114)),.64*bump(184,418,662));
      Object.assign(field,{caret,stem,fade,gradient:ease(t,134,241),heat:1-recover,span:1.41+1.26*recover,hot:lerp(y,-stem-.37,recover)});
    }
  }
  if(h.settle){
    const k=field.returnMix=smooth(h.path==='pan'?clamp((h.settle-.27)/.73):h.settle);
    field.returnStem=b.value.bar*(1-.26*pinch)/r;
    field.returnRadius=Math.max(1,b.value.diameter*.5)*(1+.14*pinch)/r;
    c.transform(1+(xx-.34*yy)*k,1.34*xy*k,1.34*xy*k,1+(yy-.34*xx)*k,0,0);
  }
  drawHandoff(c,r,edge,shapes,field);
}
