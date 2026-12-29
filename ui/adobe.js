'use strict';
// Preserve an interrupted transition, including its partially drawn modifiers.
function toolBlend(previous,kind,progress,captureMs=0){
  const shape=adobeMarks[kind];
  if(progress>=1)return [{kind,weight:1,angle:shape.angle,offset:0}];
  const list=typeof previous==='string'?[{kind:previous,weight:1,angle:adobeMarks[previous].angle}]:previous;
  const reverse=list.length===1&&(!list.from||list.from===list[0].kind)&&adobeMarks[list[0].kind].bridge;
  let phaseScale=1;
  if(reverse&&!reverse.elastic&&reverse.from===kind){
    const tail=reverse.ms-reverse.travel,elapsed=progress*(reverse.travel+.2*tail);
    progress=(elapsed+Math.min(.8*tail,4*elapsed))/reverse.ms;
    phaseScale=reverse.ms/(reverse.travel+.2*tail)*(elapsed<.2*tail?.2:1);
    captureMs*=phaseScale;
  }
  let angle=shape.angle;
  if(shape.family==='resize'){
    let sum=0,turn=0;
    for(const p of list)if(adobeMarks[p.kind].family==='resize'){sum+=p.weight;turn+=p.weight*p.angle}
    if(sum&&Math.abs(angle-turn/sum)>Math.PI/2)angle-=Math.PI*Math.round((angle-turn/sum)/Math.PI);
  }
  function sample(t){
    const mix=smooth(t),u=t*(1-.19*(1-t));
    const lead=1-(1-u)**3*(1+3*u-(3+11*Math.sqrt(+spring.value/100))*u*u)-mix;
    const ms=t*phaseScale*(list.phaseMs||0),drift=ms<list.coast?ms*(1-ms/list.coast)**2:0;
    const values=list.map(p=>{
      const weight=p.weight+(p.weightRate||0)*drift,offset=(p.offset||0)+(p.offsetRate||0)*drift;
      return {kind:p.kind,angle:p.angle,weight:weight*(1-mix),offset:offset*(1-mix-lead)-weight*lead};
    });
    const old=values.find(p=>p.kind===kind&&p.angle===angle);
    if(old){old.weight+=mix;old.offset+=lead}
    else values.push({kind,weight:mix,angle,offset:lead});
    return values;
  }
  const values=sample(progress);
  if(!captureMs)return values.filter(p=>p.weight>0);
  // Match Body.Retarget even when the previous switch is still coasting.
  const h=Math.min(.1,progress*captureMs);
  if(h>0){
    const past=sample(Math.max(0,progress-h/captureMs));
    values.forEach((p,i)=>{
      p.weightRate=(p.weight-past[i].weight)/h;
      p.offsetRate=(p.offset-past[i].offset)/h;
    });
  }
  const parts=values.filter(p=>p.weight>=.00001||p.weight>0&&p.kind===kind&&p.angle===angle);
  if(parts.length>24)parts.splice(parts.findIndex(p=>p.weight===Math.min(...parts.map(q=>q.weight))),1);
  const total=parts.reduce((a,p)=>a+p.weight,0);
  const sumRate=h?parts.reduce((a,p)=>a+p.weightRate,0):0;
  parts.coast=54+55*Math.sqrt(+spring.value/100)*Math.sin(Math.PI*smooth(progress));
  parts.scale=.7+.3*smooth(progress);
  parts.from=kind;
  for(const p of parts){
    p.weight/=total;
    if(h){
      p.weightRate=(p.weightRate-p.weight*sumRate)/total;
      if(p.weightRate<0)parts.coast=Math.min(parts.coast,-6*p.weight/p.weightRate);
    }
  }
  return parts;
}
function conflicting(a,b){
  return a.corner&&a.corner===b.corner&&!!a.marks[a.split].orbit!==!!b.marks[b.split].orbit;
}
function adjustBead(v,dots,pressure,scrub,stride){
  const side=Math.sign(v[2]),lead=clamp(side*scrub),weight=smooth(clamp((dots-.72)/.28))*pressure;
  const gap=.30*stride*weight,pull=smooth(clamp(stride))*lead*weight;
  v[4]*=1+.26*lead*weight;
  v[0]+=side*(gap+.10*pull);
  v[2]+=side*(gap+1.25*pull);
}
function shiftBead(v,travel,slip){
  const side=Math.sign(v[2]),lead=clamp(side*travel);
  v[0]+=side*lead;v[2]+=side*lead;
  if(slip)v[4]*=1+.34*lead;
}
function bridgeStrokes(parts,t,press,wheel,tip,lines,scrub,action,travel,kind){
  for(const {shape,weight:share} of parts){
    let path=shape.bridge,source=0,target=share,roll=0;
    if(shape.trim){
      path=adobeMarks.prOut.bridge;
      target=0;
      for(const p of parts){
        if(p.shape.trim==='trimIn')source+=p.weight;
        if(p.shape.trim==='trimOut')target+=p.weight;
        if(p.shape.trim==='trimRoll')roll+=p.weight;
      }
      if(!source&&!target)continue;
      source+=roll*.5;target+=roll*.5;
    }else if(['aeHandPointSlider','aeResizeHorizontal','aeTextEdit'].includes(shape.motion)){
      let rails=0,dots=0,text=0;
      for(const p of parts){
        if(p.shape.motion==='aeHandPointSlider')rails+=p.weight;
        if(p.shape.motion==='aeResizeHorizontal')dots+=p.weight;
        if(p.shape.motion==='aeTextEdit')text+=p.weight;
      }
      if(!rails&&!text)continue;
      const delta=rails-text;
      path=(delta>0?adobeMarks.aeResizeHorizontal:adobeMarks.aeTextEdit).bridge;
      source=delta>0?delta:dots+2*rails;
      target=delta>0?dots+2*text:-delta;
    }else{
      if(!path)continue;
      source=parts.find(p=>p.shape===adobeMarks[path.from])?.weight;
    }
    if(!source||target<=0&&path.from!=='aeResizeHorizontal')continue;
    const weight=source+target;
    let amount=smooth(clamp((weight-.6)/.4))*smooth(clamp((t-.55)/.45));
    if(amount<1)amount*=smooth(clamp(Math.min(source,target)/(.02*(1-amount)+.0001)));
    if(!amount)continue;
    // Invert the smoothstep used for the weights, including after an interrupted switch.
    const mix=clamp(target/weight),frame=path.steps*(.5+Math.sin(Math.asin(2*mix-1)/3));
    const n=Math.min(Math.floor(frame),path.steps-1);
    const lanes=path.elastic?3:2,bounce=Math.sqrt(+spring.value*.01);
    if(roll){
      const u=.5+Math.sin(Math.asin(2*clamp(roll/weight)-1)/3);
      roll=1-(1-u)**3*(1+3*u-(4+8*bounce)*u*u);
    }
    const railsMatch=path.from==='prSlip',retain=railsMatch?1-smooth(clamp(2*amount-1)):1-amount;
    for(const [key,line] of lines){
      if(shape.trim&&key.startsWith('badge/'))continue;
      if(amount>=1)lines.delete(key);
      else if(line!==tip)line.values[4]*=retain;
    }
    if(path.from==='aeResizeHorizontal')lines.set('core',tip);
    path.tracks.forEach((row,k)=>{
      const size=row.length/(lanes*(path.steps+1)),values=[];
      for(let d=0;d<size;d++){
        const a=n*size*lanes+d,b=a+size*lanes;
        values.push(lerp(row[a]+press*row[a+size],row[b]+press*row[b+size],frame-n));
        if(path.elastic)values[d]+=bounce*lerp(row[a+2*size],row[b+2*size],frame-n);
      }
      if(roll){
        const span=(k?2.1:2.4)*(1+(k?.13:.1)*press);
        if(!k){values[1]=lerp(values[1],-span,roll);values[3]=-values[1]}
        else{values[0]=lerp(values[0],-span,roll);values[2]=lerp(values[2],span,roll);values[4]=lerp(values[4],.6,roll)}
      }
      if(!k){
        if(!path.elastic)values[4]+=.12*wheel*mix;
        for(let i=path.elastic?0:4;i<5;i++)tip.values[i]=lerp(tip.values[i],values[i],amount);
      }
      else if(values[4]>0){
        if(railsMatch){
          if(action?.stretch){
            const x=1+(1-mix)*action.stretch.x,y=1+(1-mix)*action.stretch.y;
            values[0]*=x;values[2]*=x;values[1]*=y;values[3]*=y;
          }
          if(kind==='prSlide'){
            values[0]+=1.38*Math.max(0,travel);values[2]+=1.38*Math.min(0,travel);
          }else shiftBead(values,travel,true);
        }
        if(path.from==='aeHandPointSlider'||path.from==='aeResizeHorizontal')shiftBead(values,travel,false);
        const dots=path.from==='aeHandPointSlider'?mix:path.from==='aeResizeHorizontal'?1-mix:0;
        if(dots>.72)adjustBead(values,dots,press,scrub,action?.stride||0);
        values[4]*=railsMatch?smooth(clamp(2*amount)):amount;
        const taper=values.length===7?values.splice(5)[1]:0;
        lines.set(k,{values,ink:path.from==='prIn'?(opposing?0:.38*press):1,turn:0,taper});
      }
    });
    return;
  }
}
function penBead(c,r,t,edge){
  if(!(t>0&&t<1))return;
  const ease=(start,length)=>smooth(clamp((t-start)/length));
  const settle=1-Math.exp(-7*t)*(Math.cos(14*t)+.5*Math.sin(14*t));
  const size=r*(.35+.72*settle)*(1-ease(.58,.42));
  const rim=Math.min(edge,.38*size);
  c.save();c.globalAlpha*=ease(0,.075)*(1-ease(.81,.19));
  c.beginPath();c.arc(0,0,size-rim,0,2*Math.PI);c.fillStyle=accent;c.fill();
  if(rim){
    c.beginPath();c.arc(0,0,size-rim/2,0,2*Math.PI);
    c.lineWidth=rim;c.strokeStyle=borderColor;c.stroke();
  }
  c.restore();
}
function dragStretch(v,press,t,ban=0){
  const k=.68*+$('otherDeform').value*.01*smooth(clamp(2*press))*clamp(t)*(1-smooth(clamp(ban)));
  return {x:k*(v.xx-.34*v.yy),y:k*(v.yy-.34*v.xx)};
}
function drawAdobe(c,kind,r,accent,color,edge,t,time,press,previous=kind,mix=1,action=null){
  if(action?.numeric>0){
    previous=kind;kind=kind.slice(0,2)+'ResizeHorizontal';mix=action.numeric;
  }else if(previous.adjust&&mix<1){
    const release=1-smooth(clamp(mix*2));
    action={...action,scrub:previous.adjust.scrub*release,stride:previous.adjust.stride*release};
  }
  if(action?.ban>0&&kind==='aeLayerMove'&&mix===1&&t===1)return drawNoDrop(c,r,edge,action.ban,0,true,action.stretch);
  const bounce=(+spring.value-45)*.013;
  const parts=toolBlend(previous,kind,clamp(mix)).map(({kind,weight,angle,offset})=>({shape:adobeMarks[kind],weight,angle,offset}));
  const slider=parts.find(p=>p.shape.motion==='aeHandPointSlider')?.weight||0;
  const drag=parts.find(p=>p.shape.motion==='aeResizeHorizontal')?.weight||0;
  const trim=parts.find(p=>p.shape===adobeMarks.aeTrim)?.weight||0;
  const numeric=slider+drag,pressure=clamp(press),elasticity=Math.sqrt(+spring.value/100);
  const pinch=4*slider*drag*smooth(clamp(t)),tension=pinch*pressure;
  const pull=tension*pressure,neck=.28*pinch*(1-pressure),leadScale=1-numeric*(1-pressure);
  const recoil=.48*pull*elasticity*smooth(clamp((drag-.57)/.33));
  const visible=smooth(clamp((mix-.35)/.65))*smooth(clamp(t)),travel=(action?.travel||0)*visible;
  const tx=action?.tangentX||0,ty=action?.tangentY||0;
  const tip={values:[0,0,0,0,0],ink:0,turn:0},lines=new Map();
  function add(line,m,phase,share,angle,lead){
    const size=line.values.length,track=m.track,down=track.length-size;
    const frame=clamp(phase)*(down/size-1),n=Math.min(Math.floor(frame),down/size-2);
    const pressure=(press+(m.zoom?action?.wheel||0:0))*smooth(clamp(phase));
    const rebound=bounce*smooth(clamp((phase-.48)/.26));
    const turn=m.core&&parts.length>1?angle:0;
    for(let i=0;i<size;i++){
      const k=n*size+i;
      let v=lerp(track[k],track[k+size],frame-n);
      if(i<(m.orbit?3:4))v+=rebound*(v-track[down-size+i]);
      if(action?.closing&&m.close)v=lerp(m.close[k],m.close[k+size],frame-n);
      const value=(share+(i===4?0:lead))*(v+pressure*track[down+i]);
      if(turn&&i<4){
        line.values[i]+=value*Math.cos(turn);
        line.values[i^1]+=value*Math.sin(turn)*(i%2?-1:1);
      }else line.values[i]+=value;
    }
    if(!m.dark)line.ink+=share*(m.core?smooth(phase):1);
    else if(!opposing&&!m.solid&&m.channel!=='dot/0')line.ink+=share*.38*pressure;
    line.turn+=share*(angle-turn);
    if(m.ellipse)line.squash+=.34*share;
  }
  for(const {shape,weight,offset} of parts){
    let group=0,turn=0,drift=0,tilt=0;
    for(const p of parts)if(p.shape.family===shape.family){
      group+=p.weight;
      turn+=p.weight*p.angle;
      drift+=p.offset;tilt+=p.offset*p.angle;
    }
    if(!group)continue;
    const angle=turn/group*(1-drift)+tilt;
    shape.marks.forEach((m,k)=>{
      const progress=t*clamp((group-.35)/.65)*(shape.family==='zoom'?(action?.zoom??1):1);
      if(m.core){
        add(tip,m,progress,weight,angle,(group*offset-weight*drift)*(shape.family==='resize'?leadScale:1));
        tip.values[4]+=.16*t*weight*(1-group);
        return;
      }
      if(lines.has(m.channel))return;
      const badge=k>=shape.split,matches=[];
      let total=0,conflict=0,shift=0;
      for(const p of parts){
        const d=p.shape;
        if(badge&&conflicting(shape,d))conflict+=p.weight;
        const mark=d.marks[badge?d.split+k-shape.split:k];
        if(mark?.channel!==m.channel)continue;
        matches.push({mark,weight:p.weight,offset:p.offset});total+=p.weight;shift+=p.offset;
      }
      const strength=clamp(total-conflict);
      const open=shape===adobeMarks['prCursorID-5']?t:clamp((t-.18)/.82);
      let phase=badge?open*Math.min(strength+.05*Math.sin(2*Math.PI*strength),
        total*Math.max(group,total)**2):progress*clamp(total/group);
      if(shape.family==='pen'&&(tx||ty)){
        const overlap=badge?.707*(tx+ty):tx*Math.sin(angle)-ty*Math.cos(angle);
        phase*=1-smooth(clamp((overlap-.59)/.32));
      }
      if(!total||!phase)return;
      if(shape.family==='text')lines.set('core',tip);
      const line={values:Array(m.orbit?6:5).fill(0),ink:0,turn:0,squash:0};
      for(const p of matches)add(line,p.mark,phase,p.weight/total,badge?0:angle,
        (p.offset-p.weight/total*shift)*(shape.family==='resize'&&!badge?leadScale:1));
      if(action?.stretch){
        const {x,y}=action.stretch,v=line.values;
        if(shape===adobeMarks['prCursorID-5']){
          const dx=(v[0]+v[2])*.5*x,dy=(v[1]+v[3])*.5*y;
          v[0]+=dx;v[2]+=dx;v[1]+=dy;v[3]+=dy;
        }else if(shape===adobeMarks.aeLayerMove||shape.motion==='aeSlip'||shape.family==='edit'){
          v[0]*=1+x;v[2]*=1+x;v[1]*=1+y;v[3]*=1+y;
        }
      }
      if(numeric&&shape.family==='resize'&&!badge){
        const gather=1-.19*slider*pressure,side=Math.sign(line.values[2]);
        line.values[0]*=gather;line.values[2]*=gather;
        line.values[1]*=1-numeric;line.values[3]*=1-numeric;
        line.values[2]+=side*(pull*(.21+.62*elasticity)*(.31+slider)-recoil);
        line.values[0]-=side*(tension*slider*.94+neck+recoil);
        line.values[4]*=1+.29*pull;
        line.taper=Math.min(.14*(line.values[2]-line.values[0])**2,line.values[4]*(neck+.54*tension));
      }
      if(drag+trim>.72&&shape.family==='resize'&&!badge)
        adjustBead(line.values,drag+trim,pressure,action?.scrub||0,drag*(action?.stride||0));
      if(travel&&!badge){
        const v=line.values;
        if(shape.motion==='prSlide'){
          v[1]-=1.38*Math.max(0,travel);
          v[3]-=1.38*Math.min(0,travel);
        }else if(['aeSlip','aeTrim','aeResizeHorizontal'].includes(shape.motion)){
          shiftBead(v,travel,shape.motion==='aeSlip');
        }
      }
      if(!badge&&shape.family==='orbit'&&k===0&&action?.reach){
        const gather=.16*line.values[5]*visible*action.reach;
        line.values[3]+=action.turn+gather;
        line.values[5]-=2*gather;
      }
      if(!badge&&shape.family==='orbit'&&k===1){
        const arc=lines.get('orbit/0');
        if(!arc)return;
        const [,,radius,mid,,sweep]=arc.values;
        line.values[0]=line.values[2]=radius*Math.cos(mid+sweep);
        line.values[1]=line.values[3]=radius*Math.sin(mid+sweep)*(1-arc.squash);
      }
      lines.set(m.channel,line);
    });
  }
  if(parts.length>1)bridgeStrokes(parts,t,pressure,action?.wheel||0,tip,lines,action?.scrub||0,action,travel,kind);
  if((tx||ty)&&visible){
    const weight=visible*Math.hypot(tx,ty),x=3.45*visible*tx,y=3.45*visible*ty;
    lines.set('tangent',{values:[0,0,x,y,.34*weight],ink:1});
    lines.set('handle',{values:[x,y,x,y,.71*weight],ink:1});
  }
  if(parts.every(p=>p.shape.family==='zoom')){
    const spread=parts.reduce((sum,p)=>sum+(p.shape.marks[0].zoom<0?p.offset:0),0);
    const flex=spread*smooth(clamp(t))*elasticity;
    tip.values[4]=Math.max(.54,tip.values[4]-.84*flex);
    tip.values[2]=Math.max(0,tip.values[2]+.45*flex);
    tip.values[0]=-tip.values[2];
    if(action?.scroll){
      const pose={...body().value,tail:0,focus:clamp(tip.ink),reach:tip.values[2]*r,[action.scroll]:1};
      paint(c,pose,action.scale,{length:0,x:0,y:0,diameter:2*r*tip.values[4]},0,cursorTint());
      return;
    }
  }
  const taken=action?.taken||0;
  tip.values[4]+=.18*taken+.135*tension;
  if(action?.pen)penBead(c,r,action.pen,edge);
  lines.set('core',tip);
  c.save();c.lineCap='round';
  for(let fill=edge>0?0:1;fill<=1;fill++)for(const {values,ink,turn,squash,taper,alpha=1} of lines.values()){
    const [x,y,a,b,w,sweep]=values;
    if(w*r<.00001)continue;
    const tone=cursorTint(ink,false);
    c.save();
    c.globalAlpha*=alpha;
    c.lineWidth=2*(w*r-(fill?Math.min(edge,.44*w*r):0));
    c.strokeStyle=!fill?tone.border:values===tip.values?washFill(c,tone,c.lineWidth/2,(y+b)*r*.5):tone.fill;
    if(fill&&action?.history){
      if(adobeMarks[kind].family==='text'){
        const end=2.36*r,gradient=c.createLinearGradient(0,-end,0,end);
        for(let i=0;i<=24;i++)gradient.addColorStop(i/24,cursorTint(action.history(tone.t,i/12-1),false).fill);
        c.strokeStyle=gradient;
      }else c.strokeStyle=cursorTint(action.history(tone.t,values===tip.values?0:Math.sign(x+a)),false).fill;
    }
    if(fill&&action?.pick&&action.amount){
      const share=action.amount*smooth(t)*smooth(clamp(mix));
      const pick='rgb('+tone.rgb.map((v,i)=>Math.round(lerp(v,action.pick[i],share))).join(',')+')';
      if(values===tip.values)c.strokeStyle=pick;
      else if(mix>=1){
        const dx=(a-x)*r,dy=(b-y)*r,k=.03+1.19*taken;
        const dye=c.createLinearGradient(x*r-dx*k,y*r-dy*k,a*r-dx*k,b*r-dy*k);
        for(let i=0;i<=8;i++){
          const q=smooth(i/8)*share;
          dye.addColorStop(i/8,'rgb('+tone.rgb.map((v,j)=>Math.round(lerp(v,action.pick[j],q))).join(',')+')');
        }
        c.strokeStyle=dye;
      }
    }
    if(turn)c.rotate(turn);
    c.beginPath();
    if(taper>0){
      // The cubic sides follow the same smoothstep radius as the native brush.
      const length=Math.hypot(a-x,b-y)*r,outer=c.lineWidth/2,neck=Math.max(0,outer-taper*r);
      c.translate(x*r,y*r);c.rotate(Math.atan2(b-y,a-x));
      c.arc(0,0,neck,Math.PI/2,Math.PI*1.5);
      c.bezierCurveTo(length/3,-neck,2*length/3,-outer,length,-outer);
      c.arc(length,0,outer,-Math.PI/2,Math.PI/2);
      c.bezierCurveTo(2*length/3,outer,length/3,neck,0,neck);
      c.fillStyle=c.strokeStyle;c.fill();c.restore();continue;
    }
    if(sweep!==undefined){
      if(squash)c.scale(1,1-squash);
      c.arc(x*r,y*r,a*r,b-sweep,b+sweep);
    }else{
      c.moveTo(x*r,y*r);c.lineTo(a*r+.001,b*r);
    }
    c.stroke();c.restore();
  }
  c.restore();
}
