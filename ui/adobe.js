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
  const give=smooth(clamp(-stride))*lead*weight;
  const gap=.30*stride*weight-.09*give,pull=smooth(clamp(stride))*lead*weight;
  v[4]*=1+.26*lead*weight+.08*give;
  v[0]+=side*(gap+.10*pull);
  v[2]+=side*(gap+1.25*pull);
}
function shiftBead(v,travel,slip){
  const side=Math.sign(v[2]),lead=clamp(side*travel);
  v[0]+=side*lead;v[2]+=side*lead;
  if(slip)v[4]*=1+.34*lead;
}
function followModifier(v,corner,stretch,right=-1,amount=1){
  if(!stretch)return;
  const {lagX=0,lagY=0}=stretch,x=right>=0?2*right-1:Math.abs(corner)===1?-1:1,y=Math.sign(corner);
  const inward=.38*Math.min(0,x*lagX+y*lagY);
  const dx=.468*(lagX-x*inward)*amount,dy=.468*(lagY-y*inward)*amount;
  v[0]+=dx;v[1]+=dy;
  if(v.length!==6){v[2]+=dx;v[3]+=dy}
}
function toolPhase(share){return .5+Math.sin(Math.asin(2*clamp(share)-1)/3)}
function bridgeCoverage(amount,share){
  return amount>=1?1:smooth(clamp(share/(.25*Math.sqrt(1-amount))));
}
function bridgeStrokes(parts,t,press,wheel,tip,lines,scrub,action,travel,kind){
  for(const {shape,weight:share} of parts){
    let path=shape.bridge,source=0,target=share,rival=0,roll=0,textTurn=0,support=-1,flipStem=false;
    const handle=shape.family==='handle',nib=shape.motion==='aePick'||handle,lockLens=shape.motion==='aeNoZoom';
    let plusArm=0;
    if(shape.trim){
      path=adobeMarks.prOut.bridge;
      target=0;
      for(const p of parts){
        if(p.shape.trim==='trimIn')source+=p.weight;
        if(p.shape.trim==='trimOut')target+=p.weight;
        if(p.shape.trim==='trimRoll')roll+=p.weight;
      }
      if(!source&&!target)continue;
      support=source+target+roll-Math.max(source,target,roll);
      source+=roll*.5;target+=roll*.5;
    }else if(lockLens){
      if(action?.scroll)continue;
      let drift=0,lead=0;
      for(const p of parts){
        if(p.shape.family==='lens'){source+=p.weight;drift+=p.offset}
        if(p.shape.motion==='aeLensIn'){plusArm+=p.weight;lead+=p.offset}
      }
      if(source)plusArm=plusArm/source*(1-drift)+lead;
    }else if(nib){
      if(handle)path=adobeMarks.aeDirectionHandleSelection.bridge;
      target=0;
      for(const p of parts){
        if(p.shape.family==='pen')source+=p.weight;
        if(p.shape.family===shape.family)target+=p.weight;
        else if(p.shape.family==='handle'||p.shape.motion==='aePick')rival+=p.weight;
      }
    }else if(shape.motion==='prSlide'||shape.motion==='prSlideNA'){
      path=adobeMarks.prSlide.bridge;target=0;
      for(const p of parts){
        const key=p.shape.motion;
        if(key==='aeSlip'||key==='prSlipNA')source+=p.weight;
        if(key==='prSlide'||key==='prSlideNA')target+=p.weight;
      }
    }else if(shape.family==='text'||shape.motion==='aeHandPointSlider'||shape.motion==='aeResizeHorizontal'){
      let rails=0,dots=0,text=0,drift=0,turn=0,axis=0;
      for(const p of parts){
        if(p.shape.motion==='aeHandPointSlider')rails+=p.weight;
        if(p.shape.motion==='aeResizeHorizontal')dots+=p.weight;
        if(p.shape.family==='text'){
          if(!text)axis=p.angle;
          text+=p.weight;textTurn+=p.angle*p.weight;
          drift+=p.offset;turn+=p.angle*p.offset;
        }
      }
      if(!rails&&!text)continue;
      support=rails+dots+text-Math.max(rails,dots,text);
      const delta=rails-text;
      path=(delta>0?adobeMarks.aeResizeHorizontal:adobeMarks.aeTextEdit).bridge;
      source=delta>0?delta:dots+2*rails;
      target=delta>0?dots+2*text:-delta;
      if(text)textTurn=delta>0?0:textTurn/text*(1-drift)+turn-2*axis;
      flipStem=delta<0&&axis!==0;
    }else{
      if(!path)continue;
      source=parts.find(p=>p.shape===adobeMarks[path.from])?.weight;
    }
    if(!source||target<=0&&path.from!=='aeResizeHorizontal')continue;
    const weight=source+target;
    let amount=nib?smooth(clamp((weight-.35)/.65))*smooth(clamp(t)):smooth(clamp((weight-.6)/.4))*smooth(clamp((t-.55)/.45));
    const handles=path.from==='aeHandPointSlider'?smooth(clamp(parts.reduce((v,p)=>v+(p.shape.motion==='aeTrim'?p.weight:0),0)/.1))
      :path.from==='prResizeVertical'?smooth(clamp((1-t)/.1)):0;
    let coverage=bridgeCoverage(amount,(support<0?Math.min(source,target):support)*(1-.4*handles));
    if(rival)coverage*=smooth(clamp((target-rival)/(.78*target)));
    const spanScale=amount,inkScale=amount*lerp(smooth(clamp(2*coverage)),coverage*(2-coverage),handles);
    const leave=lerp(smooth(clamp(2*coverage-1)),coverage,handles);
    amount*=coverage;
    if(!amount)continue;
    const transfer=nib&&!handle?smooth(clamp((source-.35)/.42))*smooth(clamp((t-.3)/.61)):0;
    const pivot=lerp(amount,spanScale*smooth(clamp((coverage-.42)/.18)),transfer);
    // Invert the smoothstep used for the weights, including after an interrupted switch.
    const mix=clamp(target/weight),frame=path.steps*toolPhase(mix);
    const n=Math.min(Math.floor(frame),path.steps-1);
    const lanes=path.elastic?3:2,bounce=Math.sqrt(+spring.value*.01);
    if(roll){
      const u=toolPhase(roll/weight);
      roll=1-(1-u)**3*(1+3*u-(4+8*bounce)*u*u);
    }
    const railsMatch=path.from==='prSlip',retain=railsMatch?1-smooth(clamp(2*amount-1)):1-spanScale*leave;
    for(const [key,line] of lines){
      if(nib){
        if(key.startsWith('pen/')||key.startsWith(shape.family+'/'))line.values[4]*=1-leave;
        continue;
      }
      if((shape.trim||railsMatch)&&key.startsWith('badge/'))continue;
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
      if(textTurn){
        const [x,y,a,b]=values,c=Math.cos(textTurn*mix),s=Math.sin(textTurn*mix);
        values[0]=x*c-y*s;values[1]=x*s+y*c;
        values[2]=a*c-b*s;values[3]=a*s+b*c;
      }
      if(!k){
        if(flipStem)for(let j=0;j<4;j++)values[j]=-values[j];
        if(nib&&!handle)tip.ink=lerp(tip.ink,1,pivot);
        if(!path.elastic||lockLens)values[4]+=.12*wheel*mix;
        for(let i=path.elastic?0:4;i<5;i++)tip.values[i]=lerp(tip.values[i],values[i],i===4?amount:pivot);
        tip.values[4]*=1-transfer*smooth(clamp((coverage-.25)/.17))*(1-smooth(clamp((coverage-.6)/.17)));
      }
      else if(values[4]>0){
        if(nib)for(let j=0;j<4;j++)values[j]*=spanScale;
        if(railsMatch||path.from==='aeSlip'){
          if(action?.stretch){
            const x=1+(1-mix)*action.stretch.x,y=1+(1-mix)*action.stretch.y;
            values[0]*=x;values[2]*=x;values[1]*=y;values[3]*=y;
          }
          if(kind==='prSlide'){
            values[0]+=1.38*Math.max(0,travel);values[2]+=1.38*Math.min(0,travel);
          }else shiftBead(values,travel,kind!=='aeTrim');
          if(!railsMatch)adjustBead(values,mix,press,scrub,0);
        }else if(path.from==='prCursorID-5'&&action?.stretch){
          const {x,y,lagX=0,lagY=0}=action.stretch;
          const dx=(values[0]+values[2])*.5*x+.60*lagX,dy=(values[1]+values[3])*.5*y+.60*lagY;
          for(let j=0;j<4;j++)values[j]+=j%2?lerp(dy,values[j]*y,mix):lerp(dx,values[j]*x,mix);
        }else if(path.from==='prRazor'&&k>1){
          followModifier(values,shape.corner,action?.stretch);
        }
        if(path.from==='aeHandPointSlider'||path.from==='aeResizeHorizontal')shiftBead(values,travel,false);
        const dots=path.from==='aeHandPointSlider'?mix:path.from==='aeResizeHorizontal'?1-mix:0;
        if(dots>.72)adjustBead(values,dots,press,scrub,action?.stride||0);
        values[4]*=railsMatch||nib&&k===1?smooth(clamp(2*(1+transfer)*amount)):inkScale;
        const taper=values.length===7?values.splice(5)[1]:0;
        let ink=path.from==='prIn'?(opposing?0:.38*press):1;
        if(lockLens){
          if(k===1){values[1]*=plusArm;values[3]=-values[1];ink=tip.ink}
          else followModifier(values,shape.corner,action?.stretch,-1,mix);
        }
        if(nib&&k<=5)ink=handle&&k===1&&!opposing?.38*press*mix:0;
        lines.set(k,{values,ink,turn:0,taper});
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
  const deform=+$('otherDeform').value*.01,free=1-smooth(clamp(ban)),lag=deform?smooth(clamp(t))*free:0;
  const k=.68*deform*smooth(clamp(2*press))*clamp(t)*free;
  const rail=.46/Math.hypot(1,Math.min(0,v.lagX+v.lagY));
  return {x:k*(v.xx-.34*v.yy),y:k*(v.yy-.34*v.xx),lagX:lag*v.lagX,lagY:lag*v.lagY,rail};
}
function openLens(v,index,open,spring){
  if(index===1){
    const arm=smooth(clamp((open-.19)/.7));
    v[1]*=arm;v[3]*=arm;v[4]*=arm;
    return;
  }
  const pop=spring*smooth(clamp((open-.18)/.56))*(1-smooth(clamp((open-.74)/.26)));
  const reach=.03+.97*open+.30*pop;
  if(index===2){
    v[2]*=reach;
    v[4]*=smooth(clamp(open/.22))*(1+.52*Math.sin(Math.PI*open));
    return;
  }
  const handle=smooth(clamp((open-.47)/.45))+.11*pop,length=(v[2]-v[0])*handle;
  v[0]=v[1]=v[0]*reach;
  v[2]=v[3]=v[0]+length;
  v[4]*=smooth(clamp((open-.43)/.28));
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
  const grip=action?.grip,reach=grip?grip.cross/r:0;
  const span=grip?grip.cross*Math.SQRT2/((2*r+.36*grip.gap)*(1+.12*clamp(grip.grip))):0;
  const grab=grip?span/(span+t):0,up=grip?reach*followPair(span):0;
  const slider=parts.find(p=>p.shape.motion==='aeHandPointSlider')?.weight||0;
  const drag=parts.find(p=>p.shape.motion==='aeResizeHorizontal')?.weight||0;
  const trim=parts.find(p=>p.shape===adobeMarks.aeTrim)?.weight||0;
  let lens=0,zoom=0,fade=0,fadeLead=0,rail=0,dolly=0,slip=0,active=0,dot=0,hand=0,picker=0;
  for(const p of parts){
    if(p.shape===adobeMarks[kind])active+=p.weight;
    if(p.shape.family==='audioFade'){fade+=p.weight;fadeLead+=p.offset}
    if(p.shape.trim)rail+=p.weight;
    if(p.shape.motion==='aeDolly')dolly+=p.weight;
    if(p.shape.motion==='aeHand')hand+=p.weight;
    if(p.shape.motion==='aePick')picker+=p.weight;
    if(p.shape.family==='dot')dot+=p.weight;
    if(['aeSlip','prSlipNA','prSlide','prSlideNA'].includes(p.shape.motion))slip+=p.weight;
    if(p.shape.family==='lens')lens+=p.weight;
    if(p.shape.family==='zoom')zoom+=p.weight;
  }
  const numeric=slider+drag,pressure=clamp(press),elasticity=Math.sqrt(+spring.value/100);
  const pinch=4*slider*drag*smooth(clamp(t)),tension=pinch*pressure;
  const exchange=smooth(clamp(fade/.32)),foldRail=exchange*smooth(clamp(rail/.25));
  let splitRail=slip&&rail?smooth(clamp((slip+rail-.6)/.4))*smooth(clamp((t-.55)/.45)):0;
  if(splitRail)splitRail*=bridgeCoverage(splitRail,Math.min(slip,rail));
  const pull=tension*pressure,neck=.28*pinch*(1-pressure),leadScale=1-numeric*(1-pressure);
  const recoil=.48*pull*elasticity*smooth(clamp((drag-.57)/.33));
  const visible=smooth(clamp((active-.35)/.65))*smooth(clamp(t)),travel=(action?.travel||0)*visible;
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
    let presence=shape.family==='zoom'||shape.family==='lens'?zoom+lens:shape.family==='fade'?group+fade:group;
    const fan=splitRail&&(shape.trim||shape.family==='slip');
    if(fan)presence=lerp(presence,rail+slip,splitRail);
    const phaseTime=toolPhase(presence);
    let unfold=shape.family==='audioFade'?group:lerp(phaseTime*(.4+.6*phaseTime),presence,exchange);
    if(dot&&shape.family==='clock'){
      const enter=smooth(clamp((dot+group-.6)/.4));
      unfold=lerp(unfold,phaseTime,enter*bridgeCoverage(enter,dot));
    }
    shape.marks.forEach((m,k)=>{
      const progress=t*unfold*
        (shape.family==='zoom'?(action?.zoom??1):1);
      if(m.core){
        add(tip,m,progress,weight,angle,(group*offset-weight*drift)*(shape.family==='resize'?leadScale:1));
        tip.values[4]+=.16*t*weight*(1-presence)*(1-exchange);
        return;
      }
      if(lines.has(m.channel))return;
      const badge=k>=shape.split,matches=[];
      const crossing=badge&&shape.family==='direction';
      let total=0,conflict=0,shift=0,rightShare=0;
      for(const p of parts){
        const d=p.shape;
        if(badge&&conflicting(shape,d))conflict+=p.weight;
        const mark=d.marks[badge?d.split+k-shape.split:k];
        if(mark?.channel!==m.channel)continue;
        matches.push({mark,weight:p.weight,offset:p.offset});total+=p.weight;shift+=p.offset;
        if(crossing&&d.corner===-2)rightShare+=p.weight;
      }
      const strength=clamp(total-conflict);
      const reveal=shape===adobeMarks['prCursorID-5']?t:clamp((t-.18)/.82);
      const open=grip?Math.max(.00001,lerp(reveal,t,grab)):reveal;
      let phase=badge?open*Math.min(strength+.05*Math.sin(2*Math.PI*strength),
        total*Math.max(group,total)**2):progress*(shape.motion==='aeDolly'&&k===3?1:clamp(total/group));
      if(shape.family==='pen'&&(tx||ty)){
        const overlap=badge?.707*(tx+ty):tx*Math.sin(angle)-ty*Math.cos(angle);
        phase*=1-smooth(clamp((overlap-.59)/.32));
      }
      if(!total||!phase)return;
      if(shape.family==='text')lines.set('core',tip);
      const line={values:Array(m.orbit?6:5).fill(0),ink:0,turn:0,squash:0};
      const wind=shape.family==='orbit'&&k===0?clamp(dolly/group):0;
      const lead=crossing?.44:wind?1-smooth(clamp(wind/.25)):shape.family==='resize'&&!badge?leadScale:1;
      for(const p of matches)add(line,p.mark,phase,p.weight/total,badge?0:angle,
        (p.offset-p.weight/total*shift)*lead);
      if(wind)line.values[4]*=smooth(clamp((1-wind)/.52))/Math.max(.001,1-wind);
      if(crossing){
        rightShare/=total;
        const lift=2.16*rightShare*(1-rightShare)*smooth(clamp(phase));
        line.values[1]-=lift;line.values[3]-=lift;
      }
      if(shape.family==='lens'&&action?.scroll&&k===2)
        line.values[3]+=(action.scroll==='scrollX'?-1:1)*Math.PI/4*(1-smooth(clamp((t-.085)/.325)));
      if(shape.motion==='aeHand'&&!badge&&action?.caret)
        line.turn+=Math.PI*.5*smooth(clamp(action.caret/(6.8*Math.sqrt(+radius.value/6))));
      if(shape.family==='lens'&&zoom>0)openLens(line.values,k,clamp(lens/presence),elasticity);
      if(exchange&&!badge){
        const v=line.values;
        if(shape.trim&&k===2){
          const retract=1-.86*smooth(clamp(fade/.62));
          v[0]*=retract;v[2]*=retract;
        }
        if(shape.motion==='aeResizeVertical'){
          const pullIn=exchange*smooth(clamp(group/.44));
          v[0]*=1-.46*pullIn;v[4]*=1-.2*pullIn;
        }
        if(shape.family==='fade'){
          const open=clamp(group/presence),load=4*open*(1-open);
          const lift=open+load*((k===0?.11:.025)+.42*elasticity*open);
          v[2]=lerp(.85,v[2],lift);
          v[5]*=smooth(clamp((open-.06)/.87));
          v[4]*=smooth(clamp((open-.025)/.42))*(1+.18*load);
        }
      }
      if(fan&&!badge){
        const open=slip/(rail+slip),seat=smooth(clamp(2*splitRail)),v=line.values;
        if(shape.trim){
          if(!k)v[4]*=1-lerp(smooth(clamp(2*splitRail-1)),seat,open);
          if(k===2){
            const retract=1-seat*smooth(clamp(open/.64));
            v[0]*=retract;v[2]*=retract;
          }
        }else{
          const spread=open+4*open*(1-open)*((k===0?.045:-.025)+.37*elasticity*open);
          const closed=splitRail*(1-open)**3,h=2.4+.24*pressure;
          line.turn*=1-seat*(1-smooth(clamp((open-.09)/.81)));
          v[0]*=lerp(1,spread,seat);v[2]=v[0];
          v[1]=lerp(v[1],-h,closed);v[3]=-v[1];
          v[4]=lerp(v[4],.69,closed)-.22*splitRail*open*(1-open);
        }
      }
      if(shape.family==='hand'&&!badge&&action?.spread){
        line.values[0]*=1+action.spread;line.values[2]*=1+action.spread;
      }
      if(action?.stretch){
        const {x,y,lagX=0,lagY=0,rail=0}=action.stretch,v=line.values;
        if(shape===adobeMarks['prCursorID-5']){
          const dx=(v[0]+v[2])*.5*x+.60*lagX,dy=(v[1]+v[3])*.5*y+.60*lagY;
          v[0]+=dx;v[2]+=dx;v[1]+=dy;v[3]+=dy;
        }else if(shape===adobeMarks.aeLayerMove||shape.motion==='aeSlip'||shape.family==='edit'){
          v[0]*=1+x;v[2]*=1+x;v[1]*=1+y;v[3]*=1+y;
          if(shape===adobeMarks.aeLayerMove){
            v[0]+=rail*lagX;v[2]+=rail*lagX;v[1]+=rail*lagY;v[3]+=rail*lagY;
          }
        }else if(badge)followModifier(v,shape.corner,action.stretch,crossing?rightShare:-1);
      }
      if(grip&&badge){
        const first=k===shape.split,peel=first?reach:up,bow=(first?-.38:.18)*peel*t;
        const x=first?peel:bow,y=first?bow:peel,v=line.values;
        v[0]=x+v[0]*(1-grab);v[2]=x+v[2]*(1-grab);
        v[1]=y+v[1]*(1-grab);v[3]=y+v[3]*(1-grab);
        v[4]=lerp(v[4],1,Math.sqrt(grab));
        line.ink=lerp(line.ink,first?0:clamp(grip.grip),grab);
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
      if(shape.motion==='aeDolly'&&k===3&&lines.has('orbit/1')){
        const [x,y]=lines.get('orbit/1').values,split=smooth(clamp((total/group-.055)/.72));
        line.values[0]=line.values[2]=lerp(-x,line.values[0],split);
        line.values[1]=line.values[3]=lerp(-y,line.values[1],split);
        line.values[4]*=split;
      }
      lines.set(m.channel,line);
    });
  }
  if(splitRail){
    const tint=lerp(1,opposing?0:.38*pressure,smooth(clamp((slip/(slip+rail)-.17)/.44)));
    tip.ink=lerp(tip.ink,tint,splitRail);
  }
  if(zoom&&lines.has('lens/1'))lines.get('lens/1').ink=tip.ink;
  if(parts.length>1)bridgeStrokes(parts,t,pressure,action?.wheel||0,tip,lines,action?.scrub||0,action,travel,kind);
  if((tx||ty)&&visible){
    const weight=visible*clamp(1.45*Math.hypot(tx,ty)),x=3.45*visible*tx,y=3.45*visible*ty;
    lines.set('tangent',{values:[0,0,x,y,.34*weight],ink:1});
    lines.set('handle',{values:[x,y,x,y,.71*weight],ink:1});
  }
  if(zoom>0&&zoom+lens>.6){
    const spread=parts.reduce((sum,p)=>sum+(p.shape.marks[0].zoom<0?p.offset:0),0);
    const join=smooth(clamp((zoom+lens-.6)/.4));
    const flex=spread*smooth(clamp(t))*elasticity*zoom;
    const w=Math.max(.54-.1*lens,tip.values[4]-.84*flex);
    let reach=Math.max(0,tip.values[2]+.45*flex);
    const gather=smooth(clamp(lens/.22))*(1-smooth(clamp((lens-.22)/.34)));
    tip.values[4]=lerp(tip.values[4],w+.46*reach*gather,join);
    reach*=1-.62*gather;
    tip.values[2]=lerp(tip.values[2],reach,join);
    tip.values[0]=lerp(tip.values[0],-reach,join);
    if(!lens&&zoom>.99999&&action?.scroll){
      const pose={...body().value,tail:0,focus:clamp(tip.ink),reach:tip.values[2]*r,[action.scroll]:1};
      paint(c,pose,action.scale,{length:0,x:0,y:0,diameter:2*r*tip.values[4]},0,cursorTint());
      return;
    }
  }
  let carried=0;
  if(lens&&action?.scroll){
    carried=1-smooth(clamp((t-.035)/.405));
    const v=tip.values,half=v[2],span=scrollSpan(2*r*v[4])*.86/r;
    const turn=action.scroll==='scrollX'?0:Math.PI*.5*(1-(1-carried)*smooth(clamp(half/(.42*v[4]))));
    const ux=Math.cos(turn),uy=Math.sin(turn);
    const back=half+.452*span,front=half+.548*span;
    v[0]=lerp(v[0],-ux*back,carried);v[1]=lerp(v[1],-uy*back,carried);
    v[2]=lerp(v[2],ux*front,carried);v[3]=lerp(v[3],uy*front,carried);
  }
  const taken=(action?.taken||0)*(picker&&action?.caret?1-smooth(clamp(action.caret/r)):1);
  tip.values[4]+=.18*taken+.135*tension;
  let square=0;
  if(fade>0){
    const f=clamp(t*fade);
    square=.64*smooth(clamp(f/.76))*(1-pressure);
    tip.ink=lerp(tip.ink,1,Math.max(smooth(clamp(f/.60)),foldRail*smooth(clamp(t))));
    tip.values[1]*=1-foldRail;tip.values[3]*=1-foldRail;
    tip.values[4]=lerp(tip.values[4],.69+.52*smooth(clamp((f-.18)/.57)),foldRail);
    tip.values[4]+=elasticity*(.42*t*fadeLead+.115*Math.sin(Math.PI*f)*Math.sin(Math.PI*(2*f-.85)));
  }
  let gripDye=0;
  if(action?.caret&&hand+picker){
    const pinch=action.pinch||0,span=r*(1+.14*pinch),stem=action.caret*(1-.26*pinch)/span;
    const share=hand+picker,feed=picker*smooth(clamp(.74*stem)),v=tip.values;
    r=lerp(r,span,share);
    v[0]*=1-.22*feed;v[1]=v[1]*(1-.22*feed)-stem*share;
    v[2]*=1-feed;v[3]=v[3]*(1-feed)+stem*share;
    v[4]-=.5*feed*t*(1-t)*(1-.68*pressure);
    const shaft=lines.get('pick/0')?.values;
    if(shaft){shaft[2]=lerp(shaft[2],v[0],feed);shaft[3]=lerp(shaft[3],v[1],feed)}
    gripDye=share*clamp(stem)*(1-smooth(t));
  }
  if(grip){
    const w=smooth(clamp(grab/.43));
    lines.set('gripLeft',{values:[-reach,0,-reach,0,w],ink:0,turn:0});
    lines.set('gripTop',{values:[0,-up,0,-up,w],ink:clamp(grip.grip)*grab,turn:0});
    tip.values[4]*=1-smooth(clamp((span+t-.38)/.55))*smooth(clamp((grab-.35)/.48));
  }
  const sample=action?.pick&&action.amount? action.amount*Math.max(smooth(t),action.caret?taken:0)*smooth(clamp(mix)):0;
  let sampleRim;
  if(sample&&outline==='auto'){
    const gap=Math.abs(luma(action.pick)-luma(borderRGB));
    const contrast=opposing?(luma(normalRGB)<128000?255:0):118;
    const shade=Math.round(lerp(borderRGB[0],contrast,sample*(1-smooth(clamp((gap-26000)/46000)))));
    sampleRim='rgb('+shade+','+shade+','+shade+')';
  }
  if(action?.link){
    const arm=lines.get('badge/2/line/0')?.values,post=lines.get('badge/2/line/1')?.values;
    if(arm&&post){
      const x=(arm[0]+arm[2])*.5,y=(post[1]+post[3])*.5;
      const dx=(arm[2]-arm[0])*.5*action.link,dy=(post[3]-post[1])*.5*action.link;
      arm[0]+=.27*dx;arm[2]-=.20*dx;arm[1]=arm[3]=y-.80*dy;
      post[1]+=.20*dy;post[3]-=.27*dy;post[0]=post[2]=x+.80*dx;
      lines.set('shaft',{values:[x-.93*dx,y+.93*dy,post[0],arm[1],arm[4]],ink:1,turn:0});
    }
  }
  if(action?.pen)penBead(c,r,action.pen,edge);
  lines.set('core',tip);
  c.save();c.lineCap='round';
  for(let fill=edge>0?0:1;fill<=1;fill++)for(const {values,ink,turn,squash,taper,alpha=1} of lines.values()){
    const [x,y,a,b,w,sweep]=values;
    if(w*r<.00001)continue;
    const tone=cursorTint(ink,false);
    c.save();
    c.globalAlpha*=alpha;
    const caret=values===tip.values?gripDye:0;
    c.lineWidth=2*(w*r-(fill?Math.min(edge,(.44-.14*caret)*w*r):0));
    c.strokeStyle=!fill?(sampleRim||tone.border):values===tip.values?washFill(c,tone,c.lineWidth/2,(y+b)*r*.5):tone.fill;
    if(fill&&action?.history){
      if(adobeMarks[kind].family==='text'){
        const end=2.36*r,gradient=c.createLinearGradient(0,-end,0,end);
        for(let i=0;i<=24;i++)gradient.addColorStop(i/24,cursorTint(action.history(tone.t,i/12-1),false).fill);
        c.strokeStyle=gradient;
      }else c.strokeStyle=cursorTint(action.history(tone.t,values===tip.values?0:Math.sign(x+a)),false).fill;
    }
    let rgb=tone.rgb;
    if(fill&&sample){
      const share=sample;
      if(values===tip.values){
        rgb=rgb.map((v,i)=>Math.round(lerp(v,action.pick[i],share)));
        c.strokeStyle='rgb('+rgb.join(',')+')';
      }else if(mix>=1){
        const dx=(a-x)*r,dy=(b-y)*r,k=.03+1.19*taken;
        const dye=c.createLinearGradient(x*r-dx*k,y*r-dy*k,a*r-dx*k,b*r-dy*k);
        for(let i=0;i<=8;i++){
          const q=smooth(i/8)*share;
          dye.addColorStop(i/8,'rgb('+tone.rgb.map((v,j)=>Math.round(lerp(v,action.pick[j],q))).join(',')+')');
        }
        c.strokeStyle=dye;
      }
    }
    if(fill&&caret){
      const end=action.caret+w*r,gradient=c.createLinearGradient(0,-end,0,end);
      for(let i=0;i<=24;i++){
        const q=caret*smooth(clamp(1.34-i/12));
        gradient.addColorStop(i/24,'rgb('+rgb.map((v,j)=>Math.round(lerp(v,activeRGB[j],q))).join(',')+')');
      }
      c.strokeStyle=gradient;
    }
    if(turn)c.rotate(turn);
    if(square>0&&values===tip.values){
      const half=c.lineWidth/2,corner=Math.max(0,half-square*w*r);
      c.save();c.translate((x+a)*r*.5,(y+b)*r*.5);c.rotate(Math.PI/4);c.beginPath();
      c.roundRect(-half,-half,2*half,2*half,corner);
      c.fillStyle=c.strokeStyle;c.fill();c.restore();
      if(!x&&!y&&!a&&!b){c.restore();continue}
    }
    c.beginPath();
    if(carried&&values===tip.values){
      const length=Math.hypot(a-x,b-y)*r,base=c.lineWidth/2;
      const radiusAt=q=>base+w*r*carried*(.23*smooth(clamp((q-.18)/.78))+.042*smooth(clamp(1-q/.4)));
      c.translate(x*r,y*r);c.rotate(Math.atan2(b-y,a-x));
      if(fill){
        const dye=c.createLinearGradient(0,0,length,0);
        for(let i=0;i<=16;i++)dye.addColorStop(i/16,cursorTint(carried*smooth(clamp(i/16*1.32-.12)),false).fill);
        c.fillStyle=dye;
      }else c.fillStyle=tone.border;
      c.arc(0,0,radiusAt(0),Math.PI/2,Math.PI*1.5);
      for(let i=1;i<=16;i++)c.lineTo(length*i/16,-radiusAt(i/16));
      c.arc(length,0,radiusAt(1),-Math.PI/2,Math.PI/2);
      for(let i=15;i>=0;i--)c.lineTo(length*i/16,radiusAt(i/16));
      c.fill();c.restore();continue;
    }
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
      if(sweep>0)c.arc(x*r,y*r,a*r,b-sweep,b+sweep);
      else{
        const u=(x+a*Math.cos(b))*r,v=(y+a*Math.sin(b))*r;
        c.moveTo(u,v);c.lineTo(u+.001,v);
      }
    }else{
      c.moveTo(x*r,y*r);c.lineTo(a*r+.001,b*r);
    }
    c.stroke();c.restore();
  }
  c.restore();
}
