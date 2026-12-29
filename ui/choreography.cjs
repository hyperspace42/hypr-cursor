'use strict';
// Author once in dot radii. Both renderers sample the same stroke paths and press offsets.
const pi=Math.PI, sin=Math.sin, cos=Math.cos;
const ease=(t,a=0,b=1)=>{const u=Math.max(0,Math.min(1,(t-a)/(b-a)));return u*u*(3-2*u)};
const mix=(a,b,t)=>a+(b-a)*t;
const keys=20;
const grip={orbit:1.92,sweep:.565,w:.4};
function pose(shape,m,i,t,press){
  const {family:f,split,badge}=shape;
  const u=(a,b)=>ease(t,a,b);
  // Carry a little speed out of the dot, brake at the turning point, then settle once.
  function reach(start,peak,extra=.065){
    if(t>=peak)return 1+extra*(1-u(peak,1));
    const z=Math.max(0,(t-start)/(peak-start));
    return (1+extra)*z*(.4+z*(2.2-1.6*z));
  }
  let {x,y,a,b,w,mid,orbit,sweep}=m;
  const side=i%2?1:-1;
  function rotate(z){
    const c=cos(z),s=sin(z);
    [x,y,a,b]=[x*c-y*s,y*c+x*s,a*c-b*s,b*c+a*s];
  }
  function trace(q,start=0){
    const cx=mix(x,a,start),cy=mix(y,b,start);
    x=mix(cx,x,q);y=mix(cy,y,q);a=mix(cx,a,q);b=mix(cy,b,q);
  }
  function travel(dx,dy){x+=dx;y+=dy;if(!orbit){a+=dx;b+=dy}}
  // The centre leads, the two ends catch up. Bars leave the dot before opening.
  function unfold(delay,peak,stretch=0){
    const drift=reach(delay,peak)-1;
    travel((x+a)*.5*drift,(y+b)*.5*drift);
    trace(reach(delay+.08,peak+.09,.045)+stretch*press,.5);
  }
  function point(px,py){x=a=px;y=b=py}
  function rim(radius){
    return mix(.41,radius,reach(0,.72,.055))-.09*radius*press;
  }
  function bearing(arc){
    const end=f==='camera'?5*pi/4:f==='orbit'?2*pi:arc.mid+arc.sweep;
    return end-arc.sweep;
  }
  if(i>=split&&f==='dot'&&badge==='plus'){
    // Peel off one bead. The second arm catches the first after the bend.
    const flight=.79*(reach(0,.63,.057)-1);
    const arc=.38*sin(pi*u(0,.64))-.055*sin(pi*u(.59,1));
    travel(shape.x*flight-arc,shape.y*flight+arc);
    trace(i===split?reach(.22,.62,.105):reach(.31,.73,.11),.5);
    w*=u(0,.18)*(1+.68*(1-u(.16,.56))-.07*sin(pi*u(.46,.79)));
  }else if(i>=split){
    // Modifiers have their own clock. A slash follows its circle, a plus keeps its horizontal.
    const stack=badge==='stack',delay=(i-split)*(stack?.35:badge==='no'?.29:.09);
    const q=reach(delay,.7+delay*(stack?.4:.7),.089);
    const distance=Math.hypot(shape.x,shape.y);
    const offset=f==='dot'||f==='link'?distance-1.6:badge==='no'||badge==='ring'?.46:.78;
    const pull=offset*(reach(0,.70,.09)-1)/distance;
    const arcLift=.29*sin(pi*u(0,.8));
    travel(shape.x*pull-shape.y/distance*arcLift,shape.y*pull+shape.x/distance*arcLift);
    w*=u(delay,delay+.35)*(1+.1*sin(pi*u(delay,.72)));
    if(orbit){
      orbit*=.47+.53*reach(0,.74,.075);
      if(sweep===pi)mid=-pi/2;
      sweep*=u(0,.82);
    }else if(badge==='no'){
      trace(reach(.29,.83,.065),1);
    }else if(badge==='close'){
      const arc=shape.marks[split],end=arc.mid+arc.sweep*u(0,.82);
      const r=arc.orbit*(.47+.53*reach(0,.74,.075));
      point(shape.x*(1+pull)-shape.y/distance*arcLift+r*cos(end),
            shape.y*(1+pull)+shape.x/distance*arcLift+r*sin(end));
    }else if(x===a&&y===b){
      const pop=sin(pi*u(delay,.92));
      travel(-.24*pop,.45*pop);
    }else trace(q,badge==='plus'||badge==='minus'||badge==='cross'?.5:0);
  }else if(orbit){
    // Both ends unwind together; the moving bead stays attached to the leading end.
    const delay=f==='marquee'?i*.075:0;
    w*=u(delay,delay+.39);
    const q=u(delay,.88+delay*.35);
    if(f==='hand'){
      // Separate two beads from the fixed dot, then wrap them around it on press.
      orbit=mix(.72,mix(orbit,grip.orbit,press),reach(0,.64,.06));
      sweep=mix(sweep,grip.sweep,press)*reach(.16,.78,.06);
      w=mix(m.w,grip.w,press)*u(.06,.43);
      mid+=.09*(1-u(0,.76));
    }else if(f==='orbit'||f==='rotate'||f==='camera'){
      orbit=rim(orbit);mid=bearing(m);sweep*=q;
    }else if(f==='clock'||f==='no'){
      orbit=rim(orbit);mid=-pi/2;sweep*=q;
    }else if(f==='fade'){
      const q=reach(.01,.7,.07);
      orbit=mix(.75,orbit,q)+.18*press;
      mid+=side*.44*(1-q);
      sweep*=reach(.09,.81,.065)+.13*press;
    }else if(f==='lasso'){
      orbit=rim(orbit);mid+=.42*(1-q);sweep*=q;
    }else{
      const s=f==='marquee'||f==='anchor'?1:side;
      mid+=s*(f==='roll'?.56:.31)*(1-reach(delay,.76+delay*.5));
      sweep*=q;
      orbit=mix(.42,orbit,reach(delay,.69+delay*.65))-.23*press;
      if(f==='roll')sweep+=.08*press;
      if(f==='anchor')sweep+=.025*press;
      if(f==='object'||f==='node')sweep+=.12*press;
    }
  }else if(m.core){
    if(f==='hand')return [0,0,0,0,1];
    // Every design starts with a single unbroken disc. Long strokes grow out of it.
    const open=f==='pause'?u(.25,.68):u(0,.58),pulse=sin(pi*u(.03,.78));
    w=mix(1,w,open);
    if(f==='pick'){
      const q=reach(0,.72,.058)-.14*press;
      point(x*q,y*q);
    }else if(f==='text'||f==='textV'||f==='roll'||f==='trim'||f==='audio'||f==='sphere'){
      trace(reach(0,.67)+(f==='trim'?.1:f==='audio'?.14:-.12)*press,.5);
    }else if(f==='pin'){
      trace(reach(0,.69)-.16*press);
    }else if(f==='clock'){
      trace(reach(.03,.61)-.09*press);rotate(-.82*(1-u(.05,.88)));
    }else if(f==='no'){
      trace(reach(.05,.75,.035)-.085*press,.5);rotate(.22*(1-open));
    }else if(f==='pen'){
      w+=.075*press;
    }else if(f==='zoom'){
      const spread=reach(0,.8,.055);
      trace(spread+.15*press,.5);
      w=mix(1,m.w,spread)+(m.zoom>0?.12*press:0);
    }else{
      // The centre absorbs pressure without losing its hit point.
      if(f==='dot'||f==='link'||f==='pause')w+=.06*pulse+.08*press;
      else if(f==='resize'){trace(reach(0,.66),.5);if(y!==b){y-=.185*press;b+=.185*press}}
      else if(f==='direction'||f==='edit'||f==='swap')w+=.08*press;
      else w+=.075*pulse;
    }
  }else{
    w*=u(0,.39);
    switch(f){
      case 'razor':{
        // Slice from the leading end, then let the trailing end recoil.
        y=mix(-.27,m.y,reach(0,.51,.035))+.28*press;
        b=mix(-.27,m.b,reach(.09,.74,.09))-.28*press;
        w+=.045*press;
        break;
      }
      case 'trim':{
        if(i===0){trace(reach(0,.67)+.10*press,.5);break}
        const q=reach(.08,.71,.085)+.13*press;
        x*=q;a*=q;
        if(i>2)w*=u(.26,.64);
        break;
      }
      case 'pick':{
        const q=reach(0,.72,.058)-.14*press;
        trace(q);break;
      }
      case 'pen':{
        // Grow the two shoulders together. The slit opens only inside the ink.
        const q=reach(.01,.69,.048)-.069*press;
        const open=reach(0,.6,.075),wide=open-.069*press;
        x*=wide;a*=wide;y*=q;b*=q;
        if(i===5){trace(u(.21,.7),.5);w*=u(.18,.48)}
        else if(i>=6){w*=u(.3,.57);if(i===7)trace(u(.38,.77))}
        else w*=.9+.1*open;
        break;
      }
      case 'pin':point(0,y*(reach(0,.69)-.16*press));break;
      case 'rotate':case 'orbit':case 'camera':{
        // The renderer anchors the bead to the interpolated arc, including between tools.
        w=m.w*u(.03,.47);
        point(0,0);
        break;
      }
      case 'clock':trace(reach(.06,.68)-.09*press);rotate(.53*(1-u(.06,.68)));break;
      case 'lasso':{
        const arc=shape.marks[0],q=u(0,.88),r=rim(arc.orbit);
        const end=arc.mid+.42*(1-q)+arc.sweep*q;
        const length=reach(.43,.88,.04)-.09*press;
        x=r*cos(end);y=r*sin(end);
        a=x+(m.a-m.x)*length;b=y+(m.b-m.y)*length;
        w=m.w*u(.35,.68);
        break;
      }
      case 'text':case 'textV':{
        if(i>2){
          const spread=reach(.21,.78,.045);
          point(x*(.58+.42*spread-.12*press),y*(reach(0,.67)-.12*press));
          w=m.w*u(.18,.61);
          break;
        }
        const q=reach(.14,.78,.08)+.11*press;
        w=m.w*u(.14,.5);trace(q,.5);
        const s=reach(0,.67)-.12*press;
        if(f==='text'){y*=s;b*=s}else{x*=s;a*=s}
        break;
      }
      case 'resize':case 'layers':case 'dolly':case 'handle':{
        const d=f==='layers'?i*.105:f==='dolly'?(1-i)*.115:0;
        w=m.w*u(d,d+.39);
        if(f==='handle'){
          const q=reach(0,.7),span=q+.095*press;
          if(i===0)trace(span,.5);else point(x*span,y*span);
          rotate(.24*(1-q));
        }else{
          const offset=(f==='resize'?.145:-.135)*press;
          unfold(d,.65+d,.06);
          travel((m.x+m.a)*.5*offset,(m.y+m.b)*.5*offset);
          rotate((f==='layers'?.24:.11)*(1-reach(d,.72+d)));
        }
        break;
      }
      case 'axis':case 'target':case 'move':case 'starch':case 'light':{
        const d=f==='light'?i*.045:f==='axis'?i*.07:(i%2)*.07;
        const q=reach(d,.65+d,.08),r=Math.hypot(x,y),ux=x/r,uy=y/r;
        const push=(f==='target'||f==='starch'?-.29:.31)*press;
        const inner=mix(.13,r,reach(d+.06,.74+d,.035))+.45*push;
        const outer=mix(.42,Math.hypot(a,b),q)+push;
        w=m.w*u(d,d+.37);
        x=ux*inner;y=uy*inner;a=ux*outer;b=uy*outer;
        if(!m.w)point(0,0);
        rotate((1-q)*(f==='move'?-.32:f==='light'?.25:0));
        break;
      }
      case 'direction':case 'line':case 'bend':case 'feather':case 'cone':{
        const q=reach(.02,.7,.08);
        if(f==='feather'||f==='cone'){
          unfold(.02,.65,.065);
          if(f==='cone')travel((m.x+m.a)*.0325*press,(m.y+m.b)*.0325*press);
        }
        else trace(q+.13*press,f==='line'?.5:f==='direction'&&x<0?1:0);
        if(f==='bend'||f==='feather')rotate(side*.4*(1-q));
        break;
      }
      case 'slip':{
        unfold(.025,.66,.08);
        travel(-side*.28*press,0);
        break;
      }
      case 'slide':case 'pause':case 'plane':case 'swap':{
        unfold(.025,.66,f==='pause'?-.13:.055);
        if(f==='pause')travel(side*.21*press,0);
        else{
          const radial=-.13*press;
          travel(side*.38*sin(pi*u(.04,.77))+(m.x+m.a)*.5*radial,(m.y+m.b)*.5*radial);
        }
        break;
      }
      case 'edit':{
        unfold(0,.67,.08);
        travel((m.x+m.a)*.07*press,(m.y+m.b)*.07*press);
        break;
      }
      case 'audio':{
        const d=i*.095;
        w=m.w*u(d,d+.37);
        unfold(d,.62+d,.24);
        travel(0,side*.26*sin(pi*u(d,.8)));
        break;
      }
      default:throw Error('Missing motion for '+f);
    }
  }
  return orbit?[x,y,orbit,mid,w,sweep]:[x,y,a,b,w];
}
// Compatible skeletons share real strokes instead of drawing two symbols on top of each other.
const skeleton={move:'target',marquee:'anchor',cylinder:'node',roll:'node',link:'dot',
  plane:'slide',swap:'slide',pause:'slip',starch:'target',rotate:'orbit',camera:'orbit',razor:'trim',
  audio:'slip',edit:'slip',no:'zoom',sphere:'zoom',clock:'zoom'};
function turned([x,y,a,b],[u,v,c,d]){
  return Math.abs((a-x)*(d-v)-(b-y)*(c-u))>1e-8 ||
    Math.abs((x+a)*(v+d)-(y+b)*(u+c))>1e-8;
}
// Sample both relaxed and pressed poses. One timeline drives the native pointer and the canvas.
function bridge(from,travel,ms,pose){
  const steps=Math.ceil(ms/6),tracks=[];
  for(let n=0;n<=steps;n++){
    const time=n*ms/steps;
    const ease=(a,b)=>{const u=Math.max(0,Math.min(1,(time-a)/(b-a)));return u**3*(10+u*(6*u-15))};
    const bump=(a,b,c)=>ease(a,b)*(1-ease(b,c));
    const base=pose(ease,bump,0),down=pose(ease,bump,1);
    base.forEach((v,i)=>{
      if(!n)tracks.push([]);
      tracks[i].push(...v,...down[i].map((x,j)=>x-v[j]));
    });
  }
  for(const row of tracks){
    if(!row.every(Number.isFinite))throw Error('Invalid transition from '+from);
    row.forEach((v,i)=>row[i]=Math.round(v*10000)/10000);
  }
  return {from,travel,ms,steps,tracks};
}
function absorbGrip(ease,bump,press){
  const radius=mix(2.18-.26*press,.55,ease(0,187));
  const core=1+(.34+.12*press)*ease(39,222)+.045*bump(123,203,345);
  const sweep=(.24+.325*press)*(1-ease(34,182)),w=(.43-.03*press)*(1-ease(66,184));
  return [[0,0,0,0,core],[0,0,radius,0,w,sweep],[0,0,radius,pi,w,sweep]];
}
function roundCorner(ease,bump,press){
  const g=ease(0,306),hit=bump(171,290,438),extra=.078*hit;
  const y=1.47+.101*hit-.018*bump(281,393,540)+press*mix(.1176,-.28,g);
  const x=2.32+press*mix(-.28,.128,g);
  const bend=.53,turn=bend*pi/2,w=.53+.03*g;
  // Slide a single stroke around each elbow. Both ends travel the same path in reverse.
  const a=-2.94*(1+.08*press)*(1-g)+g*(turn+.19)-extra;
  const b=g*(turn+3.39+.256*press)+extra;
  const lo=Math.max(0,Math.min(1,a/turn)),hi=Math.min(1,b/turn);
  const marks=[[0,0,0,0,1]];
  for(const i of [-1,1]){
    marks.push([i*x,i*(y+Math.min(0,a)),i*x,i*y,a<0?w:0],
      [i*(x-bend),i*y,bend,(i>0?0:pi)+(lo+hi)*pi/4,hi>lo?w:0,(hi-lo)*pi/4],
      [i*(x-bend-Math.max(0,a-turn)),i*(y+bend),i*(x-bend-Math.max(0,b-turn)),i*(y+bend),b>turn?w:0]);
  }
  return marks;
}
module.exports=function animate(shape,style,kind){
  if(shape.marks.filter(m=>m.core).length!==1)throw Error('Expected one primary stroke: '+shape.family);
  // Match small symbols by corner and stroke type, independently of the underlying tool.
  const first=shape.marks[shape.split];
  if(first)shape.corner=(shape.x<0?1:2)*(shape.y<0?-1:1);
  for(const [i,m] of shape.marks.entries()){
    const badge=i>=shape.split;
    m.channel=m.zoom?'zoom/core':badge?'badge/'+shape.corner+(first.orbit?'/arc/':'/line/')+(i-shape.split):
      (skeleton[shape.family]||shape.family)+'/'+i;
    const last=pose(shape,m,i,1,0),down=pose(shape,m,i,1,1);
    // Pressure can change radius and length, never the heading or the modifier position.
    if((m.orbit?down[3]!==last[3]:turned(last,down)) || (badge&&down.some((v,k)=>v!==last[k])))
      throw Error('Press rotated a stroke or shifted a modifier: '+m.channel);
    if(!m.orbit&&last[0]===last[2]&&last[1]===last[3]&&down[4]<last[4])
      throw Error('Press shrank a dot: '+m.channel);
    if(shape.family==='slip'&&!badge&&!m.core && (down[1]!==-down[3] || down[0]!==down[2]))
      throw Error('Slip bars must stay centred on press');
    if(shape.badge==='stack'&&badge){
      const width=pose(shape,m,i,.35,0)[4];
      if(i===shape.split?width<m.w:width>0)throw Error('Layer bars must open in sequence');
    }
    const values=[];
    for(let n=0;n<=keys;n++)values.push(...pose(shape,m,i,n/keys,0));
    values.push(...down.map((v,k)=>v-last[k]));
    if(!values.every(Number.isFinite))throw Error('Nonfinite pose in '+shape.family);
    if(m.core?values.slice(0,4).some(Boolean)||values[4]!==1:values[4]!==0)
      throw Error('Broken dot at start of '+m.channel);
    m.track=values.map(v=>Math.round(v*10000)/10000);
    if(kind==='aeTrim'){
      // Draw the edge out of the hotspot. Split the tips a beat later and catch them on the way back.
      m.close=[];
      for(let n=0;n<=keys;n++){
        const t=n/keys,open=ease(t,0,.6),load=4*open*(1-open);
        const travel=ease(t,.07,.74),bounce=ease(t,.43,.74)*(1-ease(t,.74,1));
        if(m.core){
          const h=1.34*open+.12*load-.09*bounce;
          m.track.splice(n*5,5,0,-h,0,h,mix(1,m.w,open)+.08*load);
          const close=ease(t,0,.84),merge=4*close*(1-close);
          m.close.push(0,-1.34*close,0,1.34*close,mix(1,m.w,close)+.13*merge);
        }else{
          const stretch=4*travel*(1-travel),s=Math.sign(m.x);
          const end=m.x*(travel+.075*bounce);
          m.track.splice(n*5,5,end-s*.58*stretch,0,end,0,m.w*ease(t,.06,.47)*(1-.09*stretch+.045*bounce));
          const close=ease(t,.12,1),w=m.w*ease(t,.14,.67),tip=mix(.62,Math.abs(m.x)+m.w,close)-w;
          m.close.push(s*(tip-.46*4*close*(1-close)),0,s*tip,0,w);
        }
      }
    }else if(kind==='aeResizeHorizontal'){
      // On release the outer edge travels inward once. The core absorbs the last bit of stretch.
      m.close=[];
      for(let n=0;n<=keys;n++){
        const t=n/keys,q=ease(t),merge=4*q*(1-q);
        if(m.core)m.close.push(0,0,0,0,mix(1,m.w,q)+.08*merge);
        else{
          const sign=Math.sign(m.x),width=m.w*ease(t,0,.55);
          const tip=mix(.84,Math.abs(m.x)+m.w,q)-width;
          m.close.push(sign*(tip-.25*merge*q),0,sign*tip,0,width);
        }
      }
    }
  }
  // Premiere's fist is already the fully pressed hand.
  if(style!=='fist'&&!shape.marks.some(m=>m.track.slice(m.orbit?-6:-5).some(Boolean)))
    throw Error('Missing press response for '+shape.family);
  shape.family=skeleton[shape.family]||shape.family;
  if(kind==='aeZoomIn'||kind==='prZoomIn')shape.bridge=bridge(kind.slice(0,2)+'Hand',222,345,absorbGrip);
  if(kind==='prSlide')shape.bridge=bridge('prSlip',306,540,roundCorner);
  return shape;
};
module.exports.grip=grip;
