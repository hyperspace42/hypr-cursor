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
  if(kind==='cutOn'){
    const ms=elapsed%1150;
    const k=.78*ease(ms/230)*(1-ease((ms-240)/270)),seam=ease(k/.45);
    const squeeze=.055*ease(ms/105)*(1-ease((ms-105)/145))-
      .045*ease((ms-332)/160)*(1-ease((ms-492)/128));
    if(k===0){c.scale(1-squeeze,1+squeeze);dot()}
    else for(const side of [-1,1]){
      c.save();c.translate(side*r*k,0);c.scale(side*(1-squeeze),1+squeeze);
      function half(radius,chord,tint){
        const angle=Math.acos(clamp(chord/radius));
        c.fillStyle=tint;c.beginPath();c.arc(0,0,radius,-angle,angle);c.closePath();c.fill();
      }
      const rim=Math.min(edge,(.46-.195*seam)*r);
      if(rim)half(r,0,borderColor);
      half(r-rim,rim*seam,cursorTint(side===1?ease(k/.78):0,false).fill);
      c.restore();
    }
  }else if(kind==='forbidden'){
    const t=elapsed%1700;
    const k=reduce.matches?1:t<1110?1-springStep(t/1000,24,1-.36*Math.sqrt(+spring.value*.01))[0]:
      Math.max(0,springStep(Math.min(t-1110,150)/1000,32,.82)[0]);
    const outer=r*(1+1.18*k),rim=Math.min(edge,r*.46),band=.56*r*ease(k/.84);
    const orbit=outer-rim-band/2,slash=ease((k-.22)/.78);
    const face=Math.abs(luma(normalRGB)-luma(activeRGB))>=78000?normalRGB:
      Array(3).fill(luma(activeRGB)>=128000?18:248);
    if(rim)disc(c,0,0,outer,borderColor);
    disc(c,0,0,outer-rim,'rgb('+normalRGB.map((v,i)=>Math.round(lerp(v,face[i],ease(k/.8)))).join(',')+')');
    if(band>0){
      c.strokeStyle=accent;c.lineWidth=band;
      c.beginPath();c.arc(0,0,orbit,0,2*pi);c.stroke();
      if(slash>0){
        const x=orbit*slash/Math.SQRT2;
        c.lineWidth=.96*band*ease(slash/.5);
        c.beginPath();c.moveTo(-x,x);c.lineTo(x,-x);c.stroke();
      }
    }
  }else{
    const cycle=Math.floor(elapsed/970),ms=elapsed%970;
    if(kind==='browserZoomOn'){
      const k=1-clamp(ms/160),reset=cycle%3===2;
      const radius=r*(reset?3.35*ease(k):lerp(.22,cycle%3?1.46:3.5,(1-k)*(1+k-1.2*k*k)));
      if(ms<(reset?160:440)){
        const {mid,sweep,orbit,width}=zoomTail(clamp((ms-210)/230),-pi/2,pi,radius,.32*r*ease(ms/65));
        c.beginPath();
        if(sweep)c.arc(0,0,orbit,mid-sweep,mid+sweep);
        else{
          const x=orbit*Math.cos(mid),y=orbit*Math.sin(mid);
          c.moveTo(x,y);c.lineTo(x+.001,y);
        }
        if(width>0)stroke(width);
      }
    }else{
      const t=ms/560,sign=cycle%2?1:-1;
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
