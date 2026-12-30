function pairAngle(p,axis,stem){
  return stem&&axis&&!p.cross&&!p.reaction?
    lerp((Math.floor(p.angle/Math.PI)+.5)*Math.PI,p.angle,smooth(clamp(axis/(.65*stem)))):p.angle;
}
function drawNoDrop(c,r,edge,k,copy=0,layer=false,stretch=null,caret=null,pair=null,gather=0){
  const ease=t=>smooth(clamp(t));
  const sx=1+(stretch?.x||0),sy=1+(stretch?.y||0);
  const lag=layer?(stretch?.rail||0):.60,dx=lag*(stretch?.lagX||0),dy=lag*(stretch?.lagY||0);
  let outer=r*(1+1.18*k),rim=Math.min(edge,r*.46);
  let shaft=0;
  if(caret&&k<1){
    shaft=caret.bar*(1-ease((k-.32)/.68));
    outer=lerp(caret.radius,2.18*r,k);
    rim=Math.min(edge,outer*lerp(.46,.3,clamp(shaft/outer)));
  }
  let dxPair=0,dyPair=0;
  if(pair&&k<.72){
    const part=1-ease(k/.72),arm=pair.axis*(1+.18*pair.press+pair.tension);
    dxPair=(arm+pair.cross)*part;
    dyPair=pair.cross*part*followPair((arm+pair.cross)*Math.SQRT2/(pair.diameter+.36*pair.gap));
    const tap=1-clamp(2*(pair.axis+pair.cross)/pair.diameter);
    const base=r*(1+1.18*k)+(.5*pair.diameter*(1+tap*(-.16*pair.press+.18*pair.pop))-r)*part;
    outer=lerp(base,outer,ease(shaft/r));
    rim=Math.min(edge,outer*lerp(.46,.3,clamp(shaft/outer)));
  }
  if(gather){
    const visible=1-gather*gather;
    if(visible<=0)return;
    outer=lerp(r,outer,visible);
  }
  const band=Math.min(outer-rim,.56*r*ease(k/.84)),slash=ease((k-.22)/.78);
  let span=(outer-rim-band*.5)*slash,angle=-Math.PI*.25;
  let w=.48*band*ease(slash/.5),x=0,y=0,stem=0,border=0;
  if(layer){
    const [core,upper,lower]=adobeMarks.aeLayerMove.marks;
    const turn=clamp(k),lift=.29*r*Math.sin(Math.PI*ease(turn/.73));
    const size=core.w+core.track.at(-1);
    outer+=r*(size-1)*(1-turn);
    rim=lerp(rim,Math.min(edge,.44*r*size),1-turn);
    angle*=ease((turn-.05)/.71);
    function rail(bar,i,outline){
      const move=ease((turn-.095*i)/.84);
      x=r*(1-move)*((bar.x+bar.a)*.5*sx+dx)+lift;y=r*(1-move)*(bar.y*sy+dy)-lift;
      span=lerp(r*(bar.a-bar.x)*.5*sx,outer-rim-band*.5,move)*(1-.19*Math.sin(Math.PI*move));
      const edgeWidth=Math.min(edge,.44*r*bar.w)*(1-ease((turn-.6)/.31));
      const width=lerp(r*bar.w,band*.48+edgeWidth,move);
      stroke(outline?width:width-edgeWidth,outline?borderColor:accent);
    }
    layer=outline=>{rail(upper,0,outline);rail(lower,1,outline)};
  }else if(copy){
    const [core,line,upright]=adobeMarks['prCursorID-5'].marks;
    function sample(mark,phase,i){
      const a=mark.track,n=a.length-5,f=phase*(n/5-1),index=Math.min(Math.floor(f),n/5-2),start=5*index+i;
      const v=lerp(a[start],a[start+5],f-index);
      return v+(i===4?0:(+spring.value-45)*.013*ease((phase-.48)/.26)*(v-a[n-5+i]))+a[n+i]*ease(phase);
    }
    const phase=clamp(copy),read=i=>sample(line,phase,i),coreWidth=sample(core,copy,4);
    const turn=clamp(k),travel=1-turn,join=ease(copy/.16),lift=ease(turn/(.055+.16*(1-ease(copy/.87))))*ease(copy/.32);
    outer+=r*(coreWidth-1)*travel;
    rim=lerp(rim,Math.min(edge,.44*r*coreWidth),travel);
    x=r*travel*join*(lerp((read(0)+read(2))*.5*sx,2.48,lift)+dx);
    y=r*travel*join*(lerp(read(1)*sy,2.48,lift)+dy);
    angle*=lerp(1,ease((turn-.14)/.7),join);
    const half=r*lerp((read(2)-read(0))*.5,.98,lift);
    span=lerp(span,lerp(half,outer-rim-.5*band,turn),join);
    stem=r*lerp((sample(upright,phase,3)-sample(upright,phase,1))*.5,.98,lift)*ease((travel-.42)/.51);
    w=lerp(w,r*lerp(lerp(read(4),.43,lift),.48*.56,turn),join);
    const detached=ease(travel/.27)*join;
    w+=Math.min(edge,.44*w)*ease((turn-.2)/.4)*detached;
    border=Math.min(edge,.44*w)*detached;
  }
  const face=Math.abs(luma(normalRGB)-luma(activeRGB))>=78000?normalRGB:
    Array(3).fill(luma(activeRGB)>=128000?18:248);
  c.save();
  if(gather)c.globalAlpha*=ease(1-gather*gather);
  function stroke(width,paint){
    c.save();c.translate(x,y);c.rotate(angle);
    c.beginPath();c.moveTo(-span,0);c.lineTo(span,0);
    if(stem>0){c.moveTo(0,-stem);c.lineTo(0,stem)}
    c.lineCap='round';c.strokeStyle=paint;c.lineWidth=2*width;c.stroke();c.restore();
  }
  if(layer)layer(true);
  else if(border)stroke(w,borderColor);
  function capsule(radius,paint){
    if(dxPair){
      c.save();c.rotate(pairAngle(pair,pair.axis,pair.bar));
      for(const sign of [-1,1]){
        if(shaft){
          c.beginPath();c.moveTo(sign*dxPair,0);c.lineTo(sign*(dxPair+shaft),0);
          c.lineCap='round';c.lineWidth=2*radius;c.strokeStyle=paint;c.stroke();
        }else disc(c,sign*dxPair,0,radius,paint);
        if(dyPair)disc(c,sign*(dxPair-pair.cross*(1-ease(k/.72))),sign*dyPair,radius,paint);
      }
      c.restore();return;
    }
    if(!shaft)return disc(c,0,0,radius,paint);
    c.beginPath();c.moveTo(0,-shaft);c.lineTo(0,shaft);
    c.lineCap='round';c.lineWidth=2*radius;c.strokeStyle=paint;c.stroke();
  }
  if(rim)capsule(outer,borderColor);
  if(band>0)capsule(outer-rim,accent);
  const base=normalRGB.map((v,i)=>lerp(v,face[i],ease(k/.8)));
  let fill='rgb('+base.map(Math.round).join(',')+')';
  if(shaft){
    const extent=shaft+outer,amount=clamp(shaft/outer)*(1-ease(k/.8));
    fill=c.createLinearGradient(0,-.66*extent,0,.34*extent);
    for(let i=0;i<=8;i++){
      const tint=amount*ease(1-i/8);
      fill.addColorStop(i/8,'rgb('+base.map((v,j)=>Math.round(lerp(v,activeRGB[j],tint))).join(',')+')');
    }
  }
  if(outer>rim+band)capsule(outer-rim-band,fill);
  if(layer)layer(false);
  else if(w>0)stroke(w-border,accent);
  c.restore();
}

function historySweep(ms,sign){
  const ease=t=>smooth(clamp(t)),pos=sign*(2*ease((ms-48)/338)-1);
  const light=.96*ease(ms/102)*(1-ease((ms-358)/202));
  const stop=x=>light*(1-ease(Math.abs(x-pos)/1.18));
  const low=stop(-1),mid=stop(0),high=stop(1);
  return (original,x)=>original*(1-light)+lerp(mid,x<0?low:high,ease(Math.abs(x)));
}
function drawExtraReaction(c,kind,elapsed,r,edge,halo,cap){
  const pi=Math.PI,ease=t=>smooth(clamp(t));
  const dot=(radius=r,tone=0)=>drawDrop(c,{...cap,diameter:2*radius},false,cursorTint(tone));
  function stroke(width,opacity=1){
    if(opacity<=0)return;
    c.save();c.globalAlpha=opacity;c.lineWidth=2*width;
    if(edge){c.strokeStyle=borderColor;c.stroke();c.lineWidth-=2*Math.min(edge,.44*width)}
    c.strokeStyle=accent;c.stroke();c.restore();
  }
  c.save();
  if(kind==='sliderOn'){
    const t=elapsed%2050,cycle=Math.floor(elapsed/2050),bounce=+spring.value/100;
    const travel=ms=>ease((ms-285)/413)-ease((ms-812)/524);
    let state=experiment.slider;
    if(!state||state.cycle!==cycle||state.ms>t)
      state=experiment.slider={cycle,ms:0,track:0,slider:0,speed:{slider:0}};
    // Replay the same signed spring as the live slider, including at ¼ speed.
    while(state.ms<t){
      const next=Math.min(t,state.ms+8),dt=(next-state.ms)/1000;
      stepSlider(state,next<1420?176*(travel(next)-travel(state.ms))/dt:null,dt,bounce);
      state.ms=next;
    }
    const feel=$('feel').value,tempo=feel==='soft'?1.32:feel==='precise'?.67:1;
    const tap=ms=>springStep(Math.max(0,ms)/1000,34/tempo,Math.max(.54,1-.69*bounce**.55));
    const [rise,kick]=tap(t-135),[fall]=tap(t-1420);
    const press=fall-rise+32*kick;
    const group=r<=3?r:3*(r/3)**.4;
    const shift=(group+Number($('gap').value)/2)*(1+.18*press)*(1+1.6*state.slider*+$('otherDeform').value*.01);
    c.rotate(pi/2*(cycle%2+(cycle%2?-1:1)*ease((t-1700)/350)));
    c.translate(1.7*r*travel(t),0);halo(press);
    for(const side of [-1,1]){
      c.save();c.translate(side*shift,0);dot(group,clamp(press));c.restore();
    }
    c.restore();return;
  }
  halo();
  const rise=ms=>ms<=0?0:1-Math.exp(-.018*ms)*(Math.cos(.020*ms)+.9*Math.sin(.020*ms));
  if(kind==='forbidden'){
    const t=elapsed%1700;
    const k=reduce.matches?1:t<1110?1-springStep(t/1000,24,1-.36*Math.sqrt(+spring.value*.01))[0]:
      Math.max(0,springStep(Math.min(t-1110,150)/1000,32,.82)[0]);
    drawNoDrop(c,r,edge,k);
  }else{
    const cycle=Math.floor(elapsed/970),ms=elapsed%970;
    if(kind==='browserZoomOn'){
      const sample=cycle%6,reset=sample===2,out=sample===1||sample===4;
      const hold=sample===5?190:zoomHold;
      const turn=sample===3?86:sample===4?375:Infinity;
      function zoomOrbit(t,target,from=0,momentum=0){
        const closing=!reset&&t>=hold;
        const p=clamp((t-(closing?hold:0))/zoomRise),k=closing||reset?p:1-p;
        if(closing)from=momentum=0;
        return Math.max(0,from+(target-from)*(1-k)*(1+k-1.2*k*k)+momentum*p*(1-p)**3);
      }
      const start=reset?3.35:out?1.46:3.5;
      let orbit=r*zoomOrbit(ms,start);
      if(ms>=turn){
        const from=zoomOrbit(turn,start),speed=(from-zoomOrbit(turn-.1,start))/.1;
        const target=out?3.5:1.46;
        orbit=r*zoomOrbit(ms-turn,target,from,zoomRise*speed-.8*(target-from));
      }
      if(orbit>0){
        const ink=sample===5?Math.min(ms/65,1-(ms-hold)/zoomRise):ms/65;
        const width=.32*r*ease(ink)*ease(orbit/r);
        c.beginPath();c.arc(0,0,orbit,0,2*pi);
        if(width>0)stroke(width);
      }
    }else{
      const t=ms/560,sign=cycle%2?1:-1;
      const shape=['dot','text','aeResizeHorizontal','aeHandPointSlider','aeTextEdit'][Math.floor(cycle/2)%5];
      const caption=experiment.label+' · Ctrl+'+(sign<0?'Z':'Y');
      if($('state').textContent!==caption)$('state').textContent=caption;
      if(shape!=='dot'){
        const history=historySweep(ms-115,sign),age=elapsed%1940;
        const open=ease(age/180)*(1-ease((age-1690)/250));
        if(shape==='text'){
          const unit=Math.sqrt(r/3),diameter=lerp(2*r,5*unit,open);
          paint(c,{...body().value,bar:6.8*unit*open,history,tail:0},c.getTransform().a,
            {...cap,x:0,y:0,diameter},0,cursorTint());
        }else drawAdobe(c,shape,r,accent,color,edge,open,.72,0,shape,1,{history});
        c.restore();return;
      }
      const turn=-pi/2+sign*pi*1.83*(1-(1+6.6*t)*Math.exp(-6.6*t));
      const span=pi*.435*rise(ms*.94)*(1-ease((ms-170)/322));
      const alpha=ease(ms/60)*(1-ease((ms-418)/142));
      const orbit=r*(1.12+1.2*rise(ms*1.27))*(1-.66*ease((ms-283)/277));
      c.beginPath();c.arc(0,0,orbit,turn-span,turn+span);
      stroke(.36*r*(.48+.52*alpha),alpha);
    }
    dot();
  }
  c.restore();
}
