'use strict';
function zoomTail(progress,mid,sweep,orbit,width){
  const t=clamp(progress),caught=sweep*smooth(clamp(t/.72));
  mid+=caught+.54*t*(2-t);
  sweep-=caught;
  orbit*=1-smooth(clamp((t-.58)/.42));
  width*=1+.17*smooth(clamp((t-.38)/.34));
  return {mid,sweep,orbit,width};
}
// Preserve an interrupted transition, including its partially drawn modifiers.
function toolBlend(previous,kind,progress){
  const shape=adobeMarks[kind];
  if(progress>=1)return [{kind,weight:1,angle:shape.angle,offset:0}];
  const mix=smooth(progress),rise=smooth(clamp(progress/.69)),settle=smooth(clamp((progress-.69)/.31));
  const lead=rise*(1+.12*Math.sqrt(+spring.value/100)*(1-settle))-mix;
  const list=typeof previous==='string'?[{kind:previous,weight:1,angle:adobeMarks[previous].angle}]:previous;
  let angle=shape.angle;
  if(shape.family==='resize'){
    let sum=0,turn=0;
    for(const p of list)if(adobeMarks[p.kind].family==='resize'){sum+=p.weight;turn+=p.weight*p.angle}
    if(sum&&Math.abs(angle-turn/sum)>Math.PI/2)angle-=Math.PI*Math.round((angle-turn/sum)/Math.PI);
  }
  const values=list.map(p=>({...p,weight:p.weight*(1-mix),offset:(p.offset||0)*(1-mix-lead)-p.weight*lead}));
  const old=values.find(p=>p.kind===kind&&p.angle===angle);
  if(old){old.weight+=mix;old.offset+=lead}
  else if(mix)values.push({kind,weight:mix,angle,offset:lead});
  const parts=values.filter(p=>p.weight>=.00001);
  if(parts.length>16)parts.splice(parts.findIndex(p=>p.weight===Math.min(...parts.map(q=>q.weight))),1);
  const total=parts.reduce((a,p)=>a+p.weight,0);
  return parts.map(p=>({...p,weight:p.weight/total}));
}
function conflicting(a,b){
  return a.corner&&a.corner===b.corner&&!!a.marks[a.split].orbit!==!!b.marks[b.split].orbit;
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
function drawAdobe(c,kind,r,accent,color,edge,t,time,press,previous=kind,mix=1,action=null){
  const bounce=(+spring.value-45)*.013;
  const parts=toolBlend(previous,kind,clamp(mix)).map(({kind,weight,angle,offset})=>({shape:adobeMarks[kind],weight,angle,offset}));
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
      const progress=t*clamp((group-.35)/.65);
      if(m.core){
        add(tip,m,progress,weight,angle,group*offset-weight*drift);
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
      const phase=badge?clamp((t-.18)/.82)*Math.min(strength+.05*Math.sin(2*Math.PI*strength),
        total*Math.max(group,total)**2):progress*clamp(total/group);
      if(!total||!phase)return;
      if(shape.family==='text')lines.set('core',tip);
      const line={values:Array(m.orbit?6:5).fill(0),ink:0,turn:0,squash:0};
      for(const p of matches)add(line,p.mark,phase,p.weight/total,badge?0:angle,p.offset-p.weight/total*shift);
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
  const taken=action?.taken||0;
  if(action?.release!=null){
    const ring=lines.get('zoom/0');
    if(ring){
      const [x,y,a,b,w,s]=ring.values;
      const arc=zoomTail(action.release,b,s,a,w);
      if(action.restore){
        ring.values=[x,y,lerp(.22,a,action.restore),b,w*action.restore,s];
      }else if(arc.sweep===0){
        const px=arc.orbit*Math.cos(arc.mid),py=arc.orbit*Math.sin(arc.mid);
        ring.values=[px,py,px,py,arc.width];
      }else ring.values=[x,y,arc.orbit,arc.mid,arc.width,arc.sweep];
    }
    const dot=smooth(clamp(1.6*action.release))*(1-action.restore);
    tip.values=tip.values.map((v,i)=>lerp(v,i===4?1:0,dot));
  }
  tip.values[4]+=.18*taken;
  if(action?.pen)penBead(c,r,action.pen,edge);
  lines.set('core',tip);
  c.save();c.lineCap='round';
  for(let fill=edge>0?0:1;fill<=1;fill++)for(const {values,ink,turn,squash,alpha=1} of lines.values()){
    const [x,y,a,b,w,sweep]=values;
    if(w*r<.00001)continue;
    const tone=cursorTint(ink,false);
    c.save();
    c.globalAlpha*=alpha;
    c.lineWidth=2*(w*r-(fill?Math.min(edge,.44*w*r):0));
    c.strokeStyle=!fill?tone.border:values===tip.values?washFill(c,tone,c.lineWidth/2,(y+b)*r*.5):tone.fill;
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
