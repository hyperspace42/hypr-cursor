function drawVolumePreview(c,ms,r,edge){
  const cycle=ms%4050,up=cycle<1520,down=cycle<2890;
  const age=cycle-(up?0:down?1520:2890),last=up?450:down?330:0;
  if(age>=last+980)return;
  const mute=!down,drag=1-.56*Math.sqrt(+spring.value*.01);
  const settle=(t,damping,rate=31)=>t<=0?0:1-springStep(t/1000,rate,damping)[0];
  const level=up?.25+.23*settle(age-140,.8,32)+.3*settle(age-450,.8,32):
    down?.43-.24*settle(age-330,.8,32):.19;
  const landing=1000*Math.acos(-drag)/(31*Math.sqrt(1-drag*drag));
  const wave=(delay,end)=>age>=end+landing?0:settle(age-delay,drag)-settle(age-end,drag);
  const inner=wave(0,last+780),outer=wave(44,last+736);
  const from=r*1.87*inner,to=from+r*1.04*Math.sqrt(Math.max(0,outer));
  c.save();
  c.lineCap='round';
  function stroke(width,alpha){
    const rim=Math.min(edge,.37*width);
    c.globalAlpha=alpha;
    if(rim){c.lineWidth=2*width;c.strokeStyle=borderColor;c.stroke()}
    c.lineWidth=2*(width-rim);c.strokeStyle=accent;c.stroke();
  }
  if(mute&&inner>0){
    c.beginPath();c.moveTo(from,0);c.lineTo(to,0);
    stroke(r*.37*Math.sqrt(inner),smooth(clamp(inner/.62)));
  }
  if(!mute)for(const i of [1,0]){
    const amount=i?outer:inner;
    if(amount<.01)continue;
    const orbit=i?to:from,width=r*(i?.35*amount:.39*Math.sqrt(amount));
    const span=(.34+.53*clamp(level))*(i?.88:1)*clamp(amount);
    c.beginPath();
    c.arc(0,0,orbit,-span,span);
    stroke(width,smooth(clamp(amount/.62)));
  }
  c.restore();
}
