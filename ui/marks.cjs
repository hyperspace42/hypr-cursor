'use strict';
const animate=require('./choreography.cjs');
// A single set of round strokes for the Windows renderer and both preview sizes.
// Positions and half-widths are relative to the dot radius. The core grows from the live dot.
module.exports=function strokes([kind,,,names,style,variant]){
  const marks=[],pi=Math.PI;
  function line(x,y,a,b,w,dark=false,core=false){
    marks.push({x,y,a,b,w,dark,core});
  }
  function dot(x,y,w,dark=false,core=false){line(x,y,x,y,w,dark,core)}
  function arc(radius,mid=0,sweep=pi,w=.44,dark=false,x=0,y=0){
    marks.push({x,y,orbit:radius,mid,sweep,w,dark});
  }
  const both=draw=>{draw(-1);draw(1)};
  const center=(w=1,dark=true)=>dot(0,0,w,dark,true);
  const tick=(a,from=1.6,to=2.45,w=.41)=>line(from*Math.cos(a),from*Math.sin(a),to*Math.cos(a),to*Math.sin(a),w);
  let badge=variant,family=style,angle=0;
  switch(style){
    case 'dot': center();break;
    case 'link': center(1,false);break;
    case 'anchor':
      for(let i=0;i<4;i++)arc(2.42,(i+.5)*pi/2,.48,.46);
      center();break;
    case 'rotate':{
      const direction=['east','se','south','sw','west','nw','north','ne'].indexOf(variant);
      if(direction>=0)badge='';
      angle=direction<0?.41*pi:direction*pi/4;
      arc(2.44,pi,2.2,.49);dot(-2.44*Math.cos(2.2),-2.44*Math.sin(2.2),.82);
      center();break;
    }
    case 'orbit':
      angle=-.53;
      marks.push({x:0,y:0,orbit:3.03,mid:0,sweep:pi,w:.55,ellipse:true});
      dot(3.03,0,.78);center();break;
    case 'plane':
      both(i=>line(-2.2+i*.55, .8+i*1.78, 2.2+i*.55,-.8+i*1.78,.44));
      center(.88);break;
    case 'pick':case 'pickWide':
      family='pick';
      line(0,0,2.15,-2.15,style==='pick'?.61:.84,true);
      if(kind==='aePick')marks[0].solid=true;
      dot(2.15,-2.15,1.08,false,true);break;
    case 'pen':
      // The nib sits clear of the round vertex, even at full pressure.
      angle=.59;
      both(s=>line(0,-1.83,s*1.08,-3.62,.45,true));
      line(-.52,-3.7,.52,-3.7,.94,true);
      dot(0,-2.97,.88,true);
      center(.96);
      for(const m of marks)m.solid=true;
      line(-.83,-4.58,.83,-4.58,.48);
      dot(0,-3.5,.57);
      line(0,-3.5,0,-2.45,.31);break;
    case 'hand':case 'fist':{
      family='hand';
      const {orbit,sweep,w}=style==='fist'?animate.grip:{orbit:2.18,sweep:.24,w:.43};
      both(s=>arc(orbit,s<0?pi:0,sweep,w));
      center();break;
    }
    case 'razor':
      line(0,-2.58,0,2.58,.61);center(1);break;
    case 'slip':
      both(i=>line(i*2.32,-1.47,i*2.32,1.47,.53));center();break;
    case 'trimIn':case 'trimOut':case 'trimRoll':case 'trimRipple':case 'trimRate':case 'trimExtend':{
      family='trim';
      const rate=style==='trimRate'||badge==='ring',extend=style==='trimExtend'||badge==='plus';
      const span=rate?2.86:extend?2.07:style==='trimRipple'?1.54:2.1;
      const left=style==='trimIn'?0:-span,right=style==='trimOut'?0:span;
      // The arm always meets the spine at the hotspot, including halfway through a side change.
      const end=rate?1.48:style==='trimRipple'?2.63:2.4;
      line(0,-end,0,end,.69);
      line(0,-.82,0,.82,.69,false,true);
      line(left,0,right,0,rate?.52:.6,true);
      dot(left,0,extend && left!==0 ? .95 : 0);
      dot(right,0,extend && right!==0 ? .95 : 0);
      break;
    }
    case 'lensIn':case 'lensOut':{
      family='lens';
      const vertical=style==='lensIn'?.92:0;
      line(-.92,0,.92,0,.44,true,true);
      line(0,-vertical,0,vertical,.44,true);
      arc(2.46,pi/4,pi,.42);
      line(1.91,1.91,2.98,2.98,.46);
      break;
    }
    case 'zoomIn':case 'zoomOut':{
      family='zoom';
      const zoom=style==='zoomIn'?1:-1;
      if(zoom===1)center(1.34,false);else line(-.82,0,.82,0,.7,false,true);
      marks[0].zoom=zoom;
      break;
    }
    case 'horizontal':case 'vertical':case 'diagonal':case 'reverse':{
      family='resize';
      angle={horizontal:0,vertical:pi/2,diagonal:pi/4,reverse:-pi/4}[style];
      both(s=>dot(s*2.38,0,.94));center(.94);break;
    }
    case 'edge':
      family='resize';
      both(i=>dot(i*2.35,0,.84));
      line(0,-1.34,0,1.34,.71,true,true);break;
    case 'slider':
      family='resize';
      both(i=>line(i*.62,0,i*2.82,0,.53));
      line(0,-.8,0,.8,.86,true,true);break;
    case 'nodeDrag':
      family='resize';
      both(i=>line(i*2.02,0,i*3.1,0,.48));
      center(1.13);break;
    case 'left':case 'right':
      family='direction';
      line(style==='left'?-2.45:0,0,style==='right'?2.45:0,0,.63);
      center();break;
    case 'target':case 'move':
      for(let i=0;i<4;i++)tick(pi*i/2+(style==='move'?pi/4:0),style==='move'?2:1.66,2.52,style==='move'?.62:.49);
      center(.82);break;
    case 'text':case 'textV':
      family='text';angle=style.endsWith('V')?pi/2:0;
      line(0,-1.81,0,1.81,.74,true,true);
      marks[0].solid=true;
      both(i=>line(-1.23,i*2.36,1.23,i*2.36,.64));
      break;
    case 'line': line(-2.3,0,2.3,0,.49);center(.9);break;
    case 'bend': both(s=>line(0,0,2*s,-1.88,.5));center();break;
    case 'handle':
      line(-2.3,1.3,2.3,-1.3,.49,true);
      both(s=>dot(s*2.3,-s*1.3,.79));center();break;
    case 'node': both(i=>arc(2.06,i*pi/2,1.14,.47));center(.8);break;
    case 'marquee':
      for(let i=0;i<4;i++)arc(2.37,pi*i/2,.41);
      center(.7);break;
    case 'object': both(s=>arc(2.22,pi*(1+s)/2,.98,.48));center();break;
    case 'lasso': arc(1.97,-.38,2.57);line(-1.15,1.67,.55,2.68,.4);center(.75);break;
    case 'feather': both(i=>line(.85*i,-2.04,1.82*i,-.46,.48));center();break;
    case 'layers': dot(-1.68,-1.68,.84);dot(1.68,1.68,.84);center();break;
    case 'frame':
      family='layers';
      both(i=>line(i*1.94,i*.44,i*1.94,i*2.35,.56));
      center(.88);break;
    case 'tab':
      family='layers';
      line(-1.07,-1.94,1.07,-1.94,.52);line(-2.64,1.84,2.64,1.84,.5);
      center(.88);break;
    case 'insert':case 'lift':case 'extract':{
      family='edit';
      const gap=style==='lift',insert=style==='insert',y=insert?3.12:2.17;
      both(s=>line(s*(gap?2.45:insert?1.06:1.55),y,s*(gap?.99:0),y,.49));
      center();
      marks[2].solid=true;
      if(insert)line(0,y-1.06,0,y+1.06,.49);
      break;
    }
    case 'swap': both(i=>line(0,i*1.48,i*1.95,i*1.48,.57));center(.82);break;
    case 'pin': line(0,0,0,-2.26,.51,true,true);dot(0,-2.28,1.1);break;
    case 'starch':
      for(let i=0;i<4;i++)tick(pi*(i+.5)/2,1.99,2.65,.58);
      center(1.04);break;
    case 'clock': arc(2.55);line(0,0,0,-1.28,.44,false,true);line(0,0,.94,.56,.44);break;
    case 'no':arc(2.17);line(-1.55,1.55,1.55,-1.55,.47,false,true);break;
    case 'slide':
      family='slip';angle=pi/2;
      both(i=>line(2*i,-1.6,2*i,1.6,.56));center();break;
    case 'pause':both(i=>line(i*1.72,-1.67,i*1.72,1.67,.8));center(.68,false);break;
    case 'audio':both(i=>line(1.91*i,-.7,1.91*i,.7,.53));line(0,-1.84,0,1.84,.7,true,true);break;
    case 'audioFade':center(1.21,false);break;
    case 'fade':
      both(i=>arc(2.45,(i<0?pi:0)-.66,.67,.56));
      center(.95);break;
    case 'axis':
      for(const axis of 'xyz')tick({x:0,y:-pi/2,z:3*pi/4}[axis],variant.length===1?1.9:.84,3.04,variant.includes(axis)?.53:0);
      badge='';center();break;
    case 'sphere':arc(2.41);line(-1.53,0,1.53,0,.55,true,true);break;
    case 'cone':both(i=>line(0,-2.2,i*1.8,1.66,.47));center(.86);break;
    case 'cylinder':both(i=>arc(2.28,i*pi/2,.84,.59));center(.87);break;
    case 'camera':arc(2.29);dot(-1.7,-1.7,.8,true);center(.83);break;
    case 'dolly':{
      // The leading bead rides the end of the camera orbit as the ring winds down.
      angle=-pi/4;
      const radius=1.69*Math.SQRT2;
      arc(radius,2*pi,0,0);dot(radius,0,.53);center(.86);dot(-radius,0,.98);break;
    }
    case 'light':{
      for(let i=0;i<5;i++)tick(-pi/2+i*2*pi/5,1.93,2.62,i<+variant?.49:0);
      center(1.08,false);badge='';break;
    }
    default:throw Error('Undefined shape '+kind);
  }
  if(kind==='aeHandPointSlider'||kind==='aeResizeHorizontal'||kind==='aeLayerMove'||kind==='aeTrim')marks.find(m=>m.core).solid=true;
  const split=marks.length;
  // Keep the modifier in clear space, including at the smallest dot setting.
  let x=2.48,y=kind==='prCursorID-5'?2.48:-2.48;
  if(['pen','pick','orbit','hand','handle','bend','rotate'].includes(family))y=2.48;
  if(['node','lasso','object','marquee','anchor','sphere','camera','no','clock','rotate'].includes(family)){
    x=3.67;y=Math.sign(y)*2.79;
  }
  if(['move','slide','slip','starch','dolly','fade'].includes(family)){x=3.98;y=-2.97}
  if(family==='orbit'||family==='handle'){x=3.07;y=2.51}
  if(family==='orbit')y+=.27;
  if(family==='camera')x+=.32;
  if(family==='hand'){x=3.19;y=2.4}
  if(family==='target'||family==='feather'){x=3.23;y=-2.72}
  if(family==='text'){x=3.61;y=-2.72}
  if(family==='trim'){x=2.66;y=-3.18}
  if(family==='audio'){x=3.59;y=-3.12}
  if(family==='razor')x+=.1;
  if(family==='resize'){x=badge==='left'?-2.82:2.82;y=-2.84}
  if(family==='pin'){x=2.98;y=-2.3}
  if(family==='direction'){
    if(badge==='move'||badge==='tick')y-=.53;
    if(style==='left')x=-x;
  }
  if(family==='zoom'){x=2.52;y=-2.52}
  if(family==='anchor')x+=.38;
  if(badge==='stack'){x=2.62;y=2.55}
  if(badge==='no'&&family!=='zoom')x+=family==='slip'?.88:.35;
  switch(badge){
    case '':break;
    case 'cross':
      line(x-.67,y-.67,x+.67,y+.67,.44);
      line(x+.67,y-.67,x-.67,y+.67,.44);break;
    case 'plus':case 'minus':
      line(x-.98,y,x+.98,y,.43);
      if(badge!=='minus')line(x,y-.98,x,y+.98,.43);
      break;
    case 'ring':case 'target':arc(.98,0,pi,.4,false,x,y);break;
    case 'close':arc(1.04,.3,2.19,.4,false,x,y);dot(x-.82,y+.64,.49);break;
    case 'no':arc(1.18,0,pi,.39,false,x,y);line(x-.77,y+.77,x+.77,y-.77,.38);break;
    case 'copy':case 'double':both(s=>line(x+s*.79,y-.8,x+s*.79,y+.8,.42));break;
    case 'stack':both(s=>line(x-1.08,y+s*.92,x+1.08,y+s*.92,.45));break;
    case 'more':for(let i=-1;i<=1;i++)dot(x+i*1.28,y,.45);break;
    case 'move':case 'xy':case 'bend':both(s=>dot(x+s*.76,y-s*.76,.56));break;
    case 'x':case 'y':
      if(family==='zoom')both(i=>dot(x+(badge==='x'?i*.94:0),y+(badge==='y'?i*.94:0),.58));
      else if(badge==='x')line(x-1,y,x+1,y,.44);
      else line(x,y-1,x,y+1,.44);
      break;
    case 'tick':line(x,y-.9,x,y+.9,.48);break;
    case 'z':line(x-.72,y+.72,x+.72,y-.72,.44);break;
    case 'start':dot(x,y,.93);dot(x,y,.43,true);break;
    case 'right':if(style==='pen')line(x-.66,y+.66,x+.66,y-.66,.42);else dot(x,y,.72);break;
    case 'left':case 'select':dot(x,y,.72);break;
    case 'point':dot(x,y,.85);break;
    default:throw Error('Undefined modifier '+kind+' '+badge);
  }
  return animate({marks,split,family,angle,badge,x,y},style,kind);
};
