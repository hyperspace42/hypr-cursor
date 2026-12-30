function stepSlider(state,velocity,dt,bounce){
  if(velocity==null)state.track=0;
  else state.track+=(clamp(velocity,-1800,1800)-state.track)*(1-Math.exp(-dt/.031));
  const goal=.155*Math.tanh(Math.max(0,Math.abs(state.track)-14)/315);
  return integrate(state,state.speed,{slider:goal},'slider',springStep(dt,goal>state.slider?39:28,.82-.31*Math.sqrt(bounce)));
}
function releaseSpring(dt,bounce){
  return springStep(dt,27,.73-.35*Math.sqrt(bounce));
}
function recoilTransform(c,x,y,weight){
  const k=weight/Math.sqrt(1+(x*x+y*y)/.0529);
  c.transform(1+k*x,k*y,k*y,1-k*x,0,0);
}
function clickRun(motion,now){
  return motion.run*smooth(clamp((285-(now-motion.lastPress))/180));
}
function letGo(pull,bounce,strength){
  const v=springValues,energy=motion.travel,snap=(4+(5+6*energy)*bounce)*strength;
  speed.pullX=-pull.a*snap;speed.pullY=-pull.b*snap;
  speed.pop=(3+4*energy)*bounce*strength;
  const blend=energy/Math.max(.03,v.xx+v.yy);
  const xx=pull.a*(1-energy)+(v.xx-v.yy)*blend;
  const xy=pull.b*(1-energy)+2*v.xy*blend;
  const ratio=Math.min(1,+$('dotDeform').value*.01)/Math.max(1,Math.hypot(xx,xy));
  motion.recoilX=xx*ratio;motion.recoilY=xy*ratio;
  speed.recoil=(3+4*bounce)*(.84+.52*energy)*strength;
}
function catchWheel(){
  const b=cursorBody;
  b.wheelCatch=!!(b.value.scrollX||b.value.scrollY);
  if(!b.wheelCatch)return;
  b.velocity.scrollX=-4*b.value.scrollX;
  b.velocity.scrollY=-4*b.value.scrollY;
}
function weightSpring(dt){
  return springStep(dt,19,1-.6*Math.sqrt(+spring.value*.01));
}
function pointerState(){
  const springValues={press:0,pop:0,enter:0,xx:0,xy:0,yy:0,pullX:0,pullY:0,brakeX:0,brakeY:0,recoil:0,lagX:0,lagY:0,badgeX:0,badgeY:0,haloX:0,haloY:0};
  return {point:{x:0,y:0},springValues,speed:{...springValues},
    trail:[.41,.33,.26].map(f=>({x:0,y:0,vx:0,vy:0,f})),
    motion:{x:0,y:0,lastX:0,lastY:0,gain:0,travel:0,recoilX:0,recoilY:0,lastPress:-Infinity,run:0,slider:{track:0,slider:0,speed:{slider:0}}}};
}
function hasFollower(effect){return effect==='busy'||effect==='paste'||effect==='dragCopy'||adobeMarks[effect]?.corner}
function motionTempo(){
  const style=$('feel').value;
  return style==='soft'?1.32:style==='precise'?.67:1;
}
function enterStep(dt,tempo){
  return springStep(dt,31/tempo,1-.76*Math.sqrt(+spring.value*.01));
}
function advanceTrail(dt,soft,bounce,{motion,point,trail,springValues,speed,tools},cursorBody,custom,over,down,mode,now){
  const tempo=motionTempo();
  const inertia=!custom||!over||soft?0:+stretch.value/100;
  const deform=+$('dotDeform').value*.01;
  const vx=(point.x-motion.lastX)/dt,vy=(point.y-motion.lastY)/dt;
  const track=motion.slider;
  track.active=custom&&over&&!soft&&mode==='slider'&&$('sliderOn').checked;
  if(soft||!custom||!over||!$('sliderOn').checked)track.slider=track.track=track.speed.slider=0;
  const sliding=track.active?stepSlider(track,down&&motion.held?vx:null,dt,bounce):
    (track.slider||track.speed.slider)&&integrate(track,track.speed,{slider:0},'slider',springStep(dt,28,.82));
  if(!track.active)track.track=0;
  motion.lastX=point.x;motion.lastY=point.y;
  const dx=point.x-motion.x,dy=point.y-motion.y,dist=Math.hypot(dx,dy);
  const amount=soft||!over||dist<.06?1:1-Math.exp(-dt/(.023*tempo));
  motion.x+=amount*dx;motion.y+=amount*dy;
  const velocity=dist*amount/dt;
  motion.travel=lerp(motion.travel,clamp((velocity-145)/925),1-Math.exp(-dt/.031));
  if(soft||!custom||!over||motion.travel<.0001)motion.travel=0;
  const goal=inertia?clamp(deform*smooth(clamp((velocity-(tempo<1?210:125))/520))):0;
  const prior=motion.gain;
  motion.gain=lerp(prior,goal,1-Math.exp(-dt/(tempo*(goal>prior?.055:.042))));
  if(!inertia||!deform||!goal&&motion.gain<.002)motion.gain=0;
  // Successively longer velocity windows bend the tail through turns without moving the hotspot.
  const maxLength=+$('trailSize').value,length=maxLength*motion.gain,lag=(.008+.033*inertia)*tempo;
  let leader=point;
  let oldX=point.x-vx*dt,oldY=point.y-vy*dt;
  const retain=length?Math.exp(-dt/(.009+.26*lag)):0;
  for(let i=0;i<trail.length;i++){
    const dot=trail[i];
    if(!length)dot.vx=dot.vy=0;
    else{
      const response=1-Math.exp(-dt/(lag*(i===0?.38:i===1?.95:1.88)));
      dot.vx+=(vx-dot.vx)*response;dot.vy+=(vy-dot.vy)*response;
    }
    const reach=dot.f*length/Math.max(220,Math.hypot(dot.vx,dot.vy));
    const dx=(dot.x-oldX)*retain-dot.vx*reach*(1-retain),dy=(dot.y-oldY)*retain-dot.vy*reach*(1-retain);
    oldX=dot.x;oldY=dot.y;
    const limit=Math.min(1,dot.f*length/Math.max(.0001,Math.hypot(dx,dy)));
    dot.x=leader.x+dx*limit;dot.y=leader.y+dy*limit;
    leader=dot;
  }
  const force=soft||!custom||!over?0:.17*smooth(clamp((velocity-65)/600))*(1-.46*smooth(motion.travel));
  const k=force/Math.max(.001,dist*dist);
  const target={press:down?1-.22*clickRun(motion,now):0,pop:0,xx:dx*dx*k,xy:dx*dy*k,yy:dy*dy*k};
  const flex=+$('otherDeform').value*.01,delay=+$('followDelay').value;
  let following=false;
  const badge=!soft&&over&&custom&&flex&&delay&&cursorBody.cues?.active;
  if(!soft&&over&&custom&&flex&&delay&&(tools||cursorBody.cues?.active||cursorBody.navigation||springValues.duplicate>0||
    shortcutOn==='saveOn'||outgoing.has('saveOn')||hasFollower(cursorBody.nextEffect)||hasFollower(cursorBody.effect)&&cursorBody.value.reaction)){
    const weight=-clamp(flex,0,1.35)*amount/Math.hypot(dist*amount,dt*460*65/delay);
    const rate=1550/(tempo*delay),damping=1-.34*Math.sqrt(bounce);
    const follow=springStep(dt,rate,damping),lag={lagX:dx*weight,lagY:dy*weight};
    following=integrate(springValues,speed,lag,'lagX',follow);
    following=integrate(springValues,speed,lag,'lagY',follow)||following;
    if(badge){
      const step=springStep(dt,rate/1.2,damping);
      lag.badgeX=lag.lagX;lag.badgeY=lag.lagY;
      following=integrate(springValues,speed,lag,'badgeX',step)||following;
      following=integrate(springValues,speed,lag,'badgeY',step)||following;
    }
  }else springValues.lagX=springValues.lagY=speed.lagX=speed.lagY=0;
  if(!badge)springValues.badgeX=springValues.badgeY=speed.badgeX=speed.badgeY=0;
  if(!soft&&over&&custom&&deform&&delay&&$('liveHalo').checked&&$('diskOn').checked&&+$('backing').value&&
      (mode==='dot'||springValues.haloX||springValues.haloY)){
    const pull=mode==='dot'?-deform*amount/Math.hypot(dist*amount,dt*460*65/delay):0;
    const drift=springStep(dt,1550/(tempo*delay),1-.46*Math.sqrt(bounce)),lag={haloX:dx*pull,haloY:dy*pull};
    following=integrate(springValues,speed,lag,'haloX',drift)||following;
    following=integrate(springValues,speed,lag,'haloY',drift)||following;
  }else springValues.haloX=springValues.haloY=speed.haloX=speed.haloY=0;
  if(down&&!motion.held){motion.pressX=point.x;motion.pressY=point.y}
  motion.held=down;
  motion.dragging=down&&(motion.dragging||Math.hypot(point.x-motion.pressX,point.y-motion.pressY)>4);
  if(motion.dragging&&cursorBody.goal.tail){
    target.press=0;
    if(cursorBody.value.tail>.95)springValues.press=speed.press=springValues.pop=speed.pop=0;
  }
  if(soft||down||!cursorBody.goal.tail||!$('releaseOn').checked)springValues.recoil=speed.recoil=0;
  else if(springValues.recoil||speed.recoil)target.recoil=0;
  if(soft||down||!deform||!inertia||!maxLength)
    springValues.brakeX=springValues.brakeY=speed.brakeX=speed.brakeY=0;
  else{
    const brake=(.1+.23*bounce)*Math.max(0,(prior+motion.gain)*.5-goal)*(tempo<1?.28:tempo>1?.75:1);
    const axis=brake/Math.max(.04,dist*dist);
    target.brakeX=(dy*dy-dx*dx)*axis;target.brakeY=-2*dx*dy*axis;
  }
  return {moving:amount<1||motion.gain>0||sliding||following,target,tempo};
}

function elasticStep(dt,tempo,bounce){
  return springStep(dt,39/tempo,1-(tempo===1?.42:.23)*Math.sqrt(bounce));
}
function advanceStudy(state,dt,bounce){
  // The camera follows most of the travel. Feed the full distance to the live trail solver.
  state.time+=dt;
  const delay=state.control==='followDelay',once=delay||state.control==='otherDeform',remaining=state.stopAt-state.time;
  const moving=once?remaining>(delay?.68:.4):['feel','dotDeform','stretch'].includes(state.control);
  state.travel=lerp(state.travel,+moving,1-Math.exp(-dt/(moving?.1:.065)));
  if(once&&remaining<=0){
    state.travel=state.point.x=state.point.y=0;
    state.still=true;
    for(const key of ['xx','xy','yy','brakeX','brakeY','lagX','lagY','haloX','haloY'])state.springValues[key]=state.speed[key]=0;
    return;
  }
  const t=state.time*4.45;
  state.point.x=130*Math.sin(t)*state.travel;
  state.point.y=41*Math.sin(2*t)*state.travel;
  const {tempo,target}=advanceTrail(dt,false,bounce,state,sample,true,true,false,previewMode);
  const elastic=elasticStep(dt,tempo,bounce);
  for(const key of ['xx','xy','yy','brakeX','brakeY'])if(key in target)
    integrate(state.springValues,state.speed,target,key,elastic);
}
