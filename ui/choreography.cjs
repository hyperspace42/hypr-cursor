'use strict';
// Author once in dot radii. Both renderers sample the same stroke paths and press offsets.
const pi=Math.PI, sin=Math.sin, cos=Math.cos;
const ease=(t,a=0,b=1)=>{const u=Math.max(0,Math.min(1,(t-a)/(b-a)));return u*u*(3-2*u)};
const mix=(a,b,t)=>a+(b-a)*t;
const keys=20;
const grip={orbit:1.92,sweep:.565,w:.4};
// Separate pieces leave in sequence. Connected strokes and pressure stay on one clock.
function stagger(f,i,t){
  if(!i)return t;
  let delay;
  switch(f){
    case 'hand':case 'resize':delay=.18;break;
    case 'anchor':case 'marquee':case 'target':case 'move':case 'starch':delay=.114*i;break;
    case 'light':delay=.091*i;break;
    case 'axis':delay=.154*i;break;
    case 'layers':case 'dolly':case 'slip':case 'slide':case 'pause':case 'audio':
    case 'fade':case 'swap':case 'plane':case 'feather':case 'object':case 'node':case 'cylinder':
      delay=.255;break;
    default:return t;
  }
  return Math.max(0,(t-delay)/(1-delay));
}
function pose(shape,m,i,t,press){
  const {family:f,split,badge}=shape;
  if(!m.core&&i<split)t=stagger(f,f==='dolly'&&i===1?0:i,t);
  const u=(a,b)=>ease(t,a,b);
  // Stretch and settle on a single curve, with no change of acceleration at the peak.
  function reach(start,peak,extra=.065){
    const t0=Math.max(0,(t-start)/(1-start)),p=(peak-start)/(1-start);
    const k=4+80*extra;
    const shift=Math.max(-.88,Math.min(.88,(.4+2.4/k-p)/(p*(1-p))));
    const z=t0*(1+shift*(1-t0));
    return 1-(1-z)**3*(1+3*z-k*z*z);
  }
  let {x,y,a,b,w,mid,orbit,sweep}=m;
  if(f==='audioFade'){
    // Measure the inradius. Rounding off the four corners shortens the diagonal on press.
    return [0,0,0,0,mix(1,w,reach(0,.61,.12))+.095*press];
  }
  if(f==='lens'){
    const expand=reach(0,.66,.05),radius=.65+(2.46-.65)*expand+.16*press;
    if(orbit)return [0,0,radius,mid,w*u(0,.34),sweep*u(.05,.795)];
    if(i===3){
      // Seat the round cap inside the rim, clear of the inner edge under pressure.
      const root=(radius-2.46)*Math.SQRT1_2+x,tip=root+(a-x)*reach(.27,.79,.055);
      return [root,root,tip,tip,w*u(.27,.53)];
    }
    const arm=reach(m.core?0:.14,.7,.035)+.08*press;
    return [x*arm,y*arm,a*arm,b*arm,m.core?mix(1,w,u(0,.53)):w*u(.14,.43)];
  }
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
  }else if(i>=split&&badge==='stack'){
    // The top layer peels away from the dot. Its twin slides out from underneath it.
    const lower=i>split,delay=lower?.35:0;
    const open=reach(delay,lower?.84:.62,.083),lift=reach(0,.66,.058);
    const load=sin(pi*u(delay,lower?.93:.74));
    const cx=shape.x*lift+(lower?-.38:.18)*load;
    const cy=(shape.y-.92)*lift+(lower?1.84*open:-.32*load);
    const span=(a-x)*.5*open*(1-.18*load);
    x=cx-span;a=cx+span;y=b=cy;
    w*=u(delay,delay+.27)*(1+.22*load);
  }else if(i>=split){
    // Modifiers have their own clock. A slash follows its circle, a plus keeps its horizontal.
    const delay=(i-split)*(badge==='no'?.29:['double','move','more'].includes(badge)?.23:.09);
    const q=reach(delay,.7+delay*.7,.089);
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
    if(f==='dolly')return [0,0,orbit*(reach(0,.65)-.135*press),mid+.11*(1-reach(0,.72)),0,0];
    w*=u(0,.39);
    const q=u(0,.88);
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
      mid+=s*.31*(1-reach(0,.76));
      sweep*=q;
      orbit=mix(.42,orbit,reach(0,.69))-.23*press;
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
    }else if(f==='text'||f==='textV'||f==='trim'||f==='audio'||f==='sphere'){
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
        if(f==='handle'){
          const q=reach(0,.7),span=q+.095*press;
          if(i===0)trace(span,.5);else point(x*span,y*span);
          rotate(.24*(1-q));
        }else{
          const offset=(f==='resize'?.145:-.135)*press;
          unfold(0,.65,.06);
          travel((m.x+m.a)*.5*offset,(m.y+m.b)*.5*offset);
          rotate((f==='layers'?.24:.11)*(1-reach(0,.72)));
        }
        break;
      }
      case 'axis':case 'target':case 'move':case 'starch':case 'light':{
        const q=reach(0,.65,.08),r=Math.hypot(x,y),ux=x/r,uy=y/r;
        const push=(f==='target'||f==='starch'?-.29:.31)*press;
        const inner=mix(.13,r,reach(.06,.74,.035))+.45*push;
        const outer=mix(.42,Math.hypot(a,b),q)+push;
        w=m.w*u(0,.37);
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
        // The two sides of the gap peel off in sequence, then meet to form the sign.
        if(i===3){
          trace(reach(.46,.86,.06)+.09*press,.5);
          w=m.w*u(.41,.72);
          break;
        }
        const delay=i*.22,drop=reach(delay,.59+.12*i,.052);
        const pull=reach(.08+delay,.72+.09*i,.073),curl=sin(pi*u(delay,.82+.12*i));
        x=m.x*pull+side*.73*curl;
        a=m.a*pull+side*1.24*curl;
        y=b=m.y*drop;
        w=m.w*u(delay,delay+.31)*(1+.19*curl+.09*press);
        break;
      }
      case 'audio':{
        w=m.w*u(0,.37);
        unfold(0,.62,.24);
        travel(0,side*.26*sin(pi*u(0,.8)));
        break;
      }
      default:throw Error('Missing motion for '+f);
    }
  }
  return orbit?[x,y,orbit,mid,w,sweep]:[x,y,a,b,w];
}
// Compatible skeletons share real strokes instead of drawing two symbols on top of each other.
const skeleton={move:'target',marquee:'anchor',cylinder:'node',link:'dot',
  plane:'slide',swap:'slide',pause:'slip',starch:'target',rotate:'orbit',camera:'orbit',razor:'trim',
  audio:'slip',no:'clock',dolly:'orbit',bend:'feather'};
function turned([x,y,a,b],[u,v,c,d]){
  return Math.abs((a-x)*(d-v)-(b-y)*(c-u))>1e-8 ||
    Math.abs((x+a)*(v+d)-(y+b)*(u+c))>1e-8;
}
// Sample both relaxed and pressed poses. One timeline drives the native pointer and the canvas.
function bridge(from,travel,ms,pose,elastic=false){
  const steps=Math.ceil(ms/6),tracks=[];
  for(let n=0;n<=steps;n++){
    const time=n*ms/steps;
    const ramp=(a,b)=>{const u=Math.max(0,Math.min(1,(time-a)/(b-a)));return u**3*(10+u*(6*u-15))};
    const step=elastic?(a,b)=>ease(n/steps,a,b):ramp;
    const bump=(a,b,c)=>{
      if(!elastic)return step(a,b)*(1-step(b,c));
      const t=n/steps;
      if(t<=a||t>=c)return 0;
      const scale=2/Math.min(b-a,c-b);
      return ((t-a)/(b-a))**((b-a)*scale)*((c-t)/(c-b))**((c-b)*scale);
    };
    const base=pose(step,bump,0,0),down=pose(step,bump,1,0),spring=elastic&&pose(step,bump,0,1);
    base.forEach((v,i)=>{
      if(!n)tracks.push([]);
      tracks[i].push(...v,...down[i].map((x,j)=>x-v[j]));
      if(elastic)tracks[i].push(...spring[i].map((x,j)=>x-v[j]));
    });
  }
  for(const row of tracks){
    if(!row.every(Number.isFinite))throw Error('Invalid transition from '+from);
    row.forEach((v,i)=>row[i]=Math.round(v*10000)/10000);
  }
  return {from,travel,ms,steps,tracks,elastic};
}
function absorbGrip(ease,bump,press){
  const radius=mix(2.18-.26*press,.55,ease(0,187));
  const core=1+(.34+.12*press)*ease(39,222)+.045*bump(123,203,345);
  const sweep=(.24+.325*press)*(1-ease(34,182)),w=(.43-.03*press)*(1-ease(66,184));
  return [[0,0,0,0,core],[0,0,radius,0,w,sweep],[0,0,radius,pi,w,sweep]];
}
// Coordinates are in dot radii. A single curve is traversed in either direction.
function toolPath(from,ms,pose){
  return bridge(from,ms,ms,pose,true);
}
function gatherBeads(e,bump,press,spring){
  const load=bump(0,.24,.68),land=spring*bump(.18,.625,1);
  const root=e(.025,.73),mass=e(.135,.79);
  const h=(.8+.185*press)*(1-e(0,.71))+.15*load+.055*land;
  const end=mix(2.82-.28033*press,2.38+.3451*press,e(.035,.76))+.055*load+.29*land+
    .49*press*bump(.015,.39,.87);
  const start=mix(.62+.03075*press,end,root),w=mix(.53,.94,mass)+.06*load-.04*land;
  return [[0,-h,0,h,mix(.86,.94,mass)+.095*load],
    ...[-1,1].map(side=>[side*start,0,side*end,0,w,0,(1-root)*.34*load])];
}
function rotateStroke(x,y,a,b,w,turn){
  const c=cos(turn),s=sin(turn);
  return [x*c-y*s,x*s+y*c,a*c-b*s,a*s+b*c,w];
}
function spreadCaret(e,bump,press,spring){
  const load=bump(0,.29,.69),land=spring*bump(.43,.75,1);
  const turn=pi/2*(e(.035,.87)+spring*.10*bump(.3,.67,1)-1);
  const open=e(.32,.83),h=(1.81-.2172*press)*open+.12*land;
  const reach=mix(2.38+.3451*press,2.36-.2832*press,open)-.38*load+.15*land;
  const w=(1.23+.1353*press)*open*(1-.18*load+.14*land);
  return [[0,-h,0,h,mix(.94,.74,open)+.12*load],
    ...[-1,1].map(side=>rotateStroke(-w,side*reach,w,side*reach,mix(.94,.64,open)+.06*load,turn))];
}
function lockLens(e,bump,press,spring){
  // Carry the actual rim to the corner. Its handle rolls over the rim and becomes the slash.
  const load=bump(0,.29,.69),land=spring*bump(.35,.71,1),flight=e(.05,.87)+.05*land;
  const x=2.52*flight+.21*load,y=-2.52*flight+.21*load;
  const radius=mix(2.46+.16*press,1.18,e(.01,.83))-.1*load+.06*land;
  const arm=.92*(1+.08*press)*(1-e(.01,.51));
  const turn=pi/4*(1-2*e(.01,.68)),c=cos(turn),s=sin(turn);
  const root=mix(radius+.24115,-.77*Math.SQRT2,e(.37,.88));
  const tip=mix(radius+1.75435,.77*Math.SQRT2,e(.02,.69));
  const roll=bump(.19,.46,.74);
  return [[-arm,0,arm,0,mix(.44,1.34+.12*press,e(.03,.75))+.06*load+.085*roll-.07*land],
    [0,-arm,0,arm,.44*(1-e(.15,.55))],
    [x,y,radius,pi/4,mix(.42,.39,flight)+.045*load+.065*roll,pi],
    [x+c*root,y+s*root,x+c*tip,y+s*tip,mix(.46,.38,flight)]];
}
function unfoldBan(e,bump,press,spring){
  const load=bump(0,.29,.69),land=spring*bump(.43,.75,1);
  const move=e(.02,.79)+spring*.077*bump(.27,.62,1),open=e(.12,.65),cut=e(.43,.87);
  const h=2.58-.28*press-.18*load,lift=sin(pi*Math.min(1,move));
  const x=2.93*move,y=-2.48-.67*lift,d=.77*(cut+.07*land);
  return [[0,0,0,0,1+.07*load],[0,-h,0,h,.61+.045*press+.07*load],
    [x,y,1.18*open+.075*land,-pi/2,.39*open+.21*lift,pi*open],[x-d,y+d,x+d,y-d,.38*cut]];
}
function passTrim(e,bump,press,spring){
  const load=bump(0,.29,.69),land=spring*bump(.43,.75,1);
  const pass=e(.04,.84)+spring*.098*bump(.3,.66,1),reach=2.1+.273*press;
  // One uninterrupted stem covers the moving arm, including at the crossing.
  const h=2.4+.24*press+.34*load-.18*land;
  return [[0,-h,0,h,.69],[-reach*pass,0,reach*(1-e(.19,.74)),0,.6+.11*load-.07*land]];
}
function turnRails(e,bump,press,spring){
  const load=bump(0,.29,.69),land=spring*bump(.43,.75,1);
  const turn=pi/2*(e(.02,.86)+spring*.105*bump(.3,.68,1)),z=e(.04,.74);
  const h=mix(1.47,1.6,z)*(1+.08*press)*(1-.29*load+.15*land);
  return [[0,0,0,0,1+.14*load-.07*land],...[-1,1].map(side=>{
    const x=side*(mix(2.32,2,z)-.28*press-.48*load+.24*land);
    const tilt=side*(.33*load-.14*land);
    return rotateStroke(x-tilt,-h,x+tilt,h,mix(.53,.56,z)+.12*load,turn);
  })];
}
function gatherRails(e,bump,press,spring){
  // The rails pool at their centres before the marker grows between them.
  const load=bump(0,.29,.69),land=spring*bump(.38,.72,1);
  const rise=e(.12,.87),h=(1.34+.185*press)*rise+.16*land;
  return [[0,-h,0,h,mix(1,.71,rise)+.09*load],...[-1,1].map(side=>{
    const q=e(side<0?.02:.105,side<0?.71:.8);
    const x=side*(mix(2.32-.28*press,2.35+.34075*press,q)-.20*load+.17*land);
    const y=1.47*(1+.08*press)*(1-q);
    return [x,-y,x,y,mix(.53,.84,q)+.095*load-.045*land];
  })];
}
function curlVolume(e,bump,press,spring){
  // The two volume beads take the short turn into opposite transition handles.
  const load=bump(0,.26,.68),land=spring*bump(.35,.68,1),open=e(.07,.82);
  const r=mix(2.38+.3451*press,2.45+.18*press,open)-.24*load+.15*land;
  return [[0,0,0,0,mix(.94,.95,open)+.11*load],...[0,1].map(i=>{
    const turn=(pi/2-.66)*(e(.035+.055*i,.8+.04*i)+.105*land);
    const sweep=.67*(1+.13*press)*e(.11+.06*i,.79+.07*i)+.055*land;
    return [0,0,r,(i?-1:1)*pi/2+turn,mix(.94,.56,open)-.04*land,sweep];
  })];
}
function turnClock(e,bump,press,spring){
  // Both hands pivot at the hotspot and meet the rim from inside.
  const load=bump(0,.27,.68),land=spring*bump(.35,.68,1),open=e(.06,.84);
  const radius=mix(2.55,2.17,open)*(1-.09*press)+.11*load-.07*land;
  const reach=1.55*Math.SQRT2*(1-.085*press)-.08*land,w=mix(.44,.47,open);
  const minute=mix(1.28*(1-.09*press),reach,e(.06,.83));
  const hour=mix(Math.hypot(.94,.56)*(1-.09*press),reach,e(.17,.9));
  const turn=mix(Math.atan2(.56,.94),3*pi/4,e(.1,.82)+.065*land);
  return [rotateStroke(0,0,0,-minute,w,pi/4*(e(.02,.75)+.085*land)),
    [0,0,radius,-pi/2,.44,pi],rotateStroke(0,0,hour,0,w,turn)];
}
function carryInsert(e,bump,press,spring){
  // Keep the plus intact as it swings from the drop target to the gap below the cut.
  const load=bump(0,.23,.69),land=spring*bump(.34,.7,1);
  const q=e(.01,.84),turn=pi/4*(1+q+.084*land);
  const radius=mix(2.48*Math.SQRT2,3.12,q)+.15*load-.1*land;
  const x=cos(turn)*radius,y=sin(turn)*radius;
  const span=mix(.98,1.06,q),w=mix(.43,.49,q)+.035*load;
  const arm=span*(1+.09*press*q-.2*load+.1*land);
  return [[0,0,0,0,1+.08*press],[x-span,y,x+span,y,w+.0441*press*q],[x,y-arm,x,y+arm,w]];
}
function foldNib(e,bump,press,spring,handle=false){
  // The cap becomes the bulb or the leading handle. The opposite end grows through the anchor.
  const load=bump(0,.22,.71),land=spring*bump(.35,.68,1);
  const turn=mix(.59,handle?Math.atan2(2.3,1.3):pi/4,e(.04,.77))+.028*land;
  const grip=1-.069*press,tip=(handle?Math.hypot(2.3,1.3)*(1+.095*press):2.15*Math.SQRT2*(1-.14*press))+.13*land;
  const close=e(.09,.77),pinch=1-close,cap=e(.06,.84);
  const bar=(x,y,a,b,w)=>rotateStroke(x,-y,a,-b,w,turn);
  const head=mix(4.58*grip,tip,cap),wide=.83*grip*(1-e(.035,.72));
  const neck=1.83*grip*(1-e(0,.62)),end=mix(3.62*grip,tip,close);
  const shoulder=1.08*grip*pinch,back=mix(3.7*grip,tip,close),span=.52*grip*pinch;
  const bead=mix(3.5*grip,tip,cap),body=mix(2.97*grip,tip,close);
  const leading=bar(-wide,head,wide,head,mix(.48,handle?.79:1.08,e(.1,.79))+.075*load-.045*land);
  const tail=tip*e(.1,.77)+.19*land;
  return [
    handle?bar(0,0,0,0,mix(.96+.075*press,1,close)+.04*load):leading,
    handle?bar(0,-tail,0,tip*e(.02,.71),.49*e(.01,.28)+.045*load):
      bar(0,0,0,tip*e(.02,.71),mix(.96+.075*press,.61,e(.01,.65))),
    ...[-1,1].map(s=>bar(0,neck,s*shoulder,end,.45*pinch)),
    bar(-span,back,span,back,.94*pinch),bar(0,mix(body,neck,e(.03,.31)),0,body,.88*(1-e(.24,.74))),
    bar(0,bead,0,bead,.57*pinch),bar(0,bead,0,mix(2.45*grip,tip,close),.31*(1-e(.02,.56))),
    ...handle?[leading,bar(0,-tail,0,-tail,.79*e(.13,.6)+.04*land)]:[]
  ];
}
module.exports=function animate(shape,style,kind){
  if(shape.marks.filter(m=>m.core).length!==1)throw Error('Expected one primary stroke: '+shape.family);
  // Match small symbols by corner and stroke type, independently of the underlying tool.
  const first=shape.marks[shape.split];
  if(shape.family==='lens'){
    for(let n=0;n<=keys;n++)for(const p of [0,1]){
      const rim=pose(shape,shape.marks[2],2,n/keys,p);
      const cap=pose(shape,shape.marks[3],3,n/keys,p);
      const inset=Math.hypot(cap[0],cap[1])-rim[2];
      if(cap[4] && (inset-cap[4]<-rim[4]+.08 || inset>=rim[4]))
        throw Error('Zoom handle must meet the rim without crossing the inner edge');
    }
  }
  if(first)shape.corner=(shape.x<0?1:2)*(shape.y<0?-1:1);
  for(const [i,m] of shape.marks.entries()){
    const badge=i>=shape.split;
    const corner=shape.family==='direction'?'direction':shape.corner;
    m.channel=m.zoom?'zoom/core':badge?'badge/'+corner+(first.orbit?'/arc/':'/line/')+(i-shape.split):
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
        const t=m.core?n/keys:stagger('resize',i,n/keys),open=ease(t,0,.6),load=4*open*(1-open);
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
          const close=ease(n/keys,.12,1),w=m.w*ease(n/keys,.14,.67),tip=mix(.62,Math.abs(m.x)+m.w,close)-w;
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
  if(['trimIn','trimOut','trimRoll'].includes(style)&&shape.badge!=='ring'&&shape.badge!=='plus')shape.trim=style;
  if(kind==='aeZoomIn'||kind==='prZoomIn')shape.bridge=bridge(kind.slice(0,2)+'Hand',222,345,absorbGrip);
  if(kind==='aeResizeHorizontal')shape.bridge=toolPath('aeHandPointSlider',268,gatherBeads);
  if(kind==='aeTextEdit')shape.bridge=toolPath('aeResizeHorizontal',190,spreadCaret);
  if(kind==='aeNoZoom')shape.bridge=toolPath('aeLensIn',266,lockLens);
  if(kind==='prRazorNA')shape.bridge=toolPath('prRazor',241,unfoldBan);
  if(kind==='prOut')shape.bridge=toolPath('prIn',260,passTrim);
  if(kind==='prSlide')shape.bridge=toolPath('prSlip',345,turnRails);
  if(kind==='aeTrim')shape.bridge=toolPath('aeSlip',252,gatherRails);
  if(kind==='prUIFInsert')shape.bridge=toolPath('prCursorID-5',291,carryInsert);
  if(kind==='aePick')shape.bridge=toolPath('aePen',250,foldNib);
  if(kind==='aeDirectionHandleSelection')shape.bridge=toolPath('aePen',260,(...args)=>foldNib(...args,true));
  if(kind==='prSingleTransitionCenter')shape.bridge=toolPath('prResizeVertical',261,curlVolume);
  if(kind==='prNo')shape.bridge=toolPath('prCursorID-2',250,turnClock);
  return shape;
};
module.exports.grip=grip;
