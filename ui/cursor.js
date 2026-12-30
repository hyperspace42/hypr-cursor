'use strict';
const $ = id => document.getElementById(id);
const root = document.documentElement, scene=$('scene'), art=$('art'), title=$('title');
const pointer=$('pointer'), zoom=$('zoom'), radius=$('size'), spring=$('spring'), morph=$('context');
const reduce = matchMedia('(prefers-reduced-motion: reduce)');
const clamp=(x,a=0,b=1)=>Math.max(a,Math.min(x,b));
const lerp=(a,b,t)=>a+(b-a)*t;
const smooth=t=>t*t*(3-2*t);
let custom=true, color='#161616', accent='#ff7166', diskColor='#959595', shape=0, drag=null, layout=null;
let down=false, over=false, lastTarget=null, touch=false;
let nativePointer=false;
const showLocalPointer=()=>over&&custom&&!touch&&!nativePointer;
const desktop=pointerState(),{point,motion,trail,springValues,speed}=desktop;
let study=null;
let pull=null,experiment=null;
const labels={dot:'Точка',flow:'В движении',link:'Ссылка',text:'Текст',typing:'Набор текста',move:'Движение',grab:'Рука',hold:'Захват',resizeEdge:'Край окна',resize:'Размер',slider:'Ползунок',scrollY:'Скролл по Y',scrollX:'Скролл по X',forbidden:'Недоступное действие',dragCopy:'Копирование при перетаскивании'};
const duration=$('duration'),stretch=$('stretch');
const typingThreshold=$('typingThreshold'),typingStartDelay=$('typingStartDelay'),typingDelay=$('typingDelay');
const sleepOn=$('sleepOn'),sleepDelay=$('sleepDelay');
const poses=['flow','link','text','typing','text','copy','paste','typing','paste','right','middle','pan','scrollY','scrollX','flow','slider','resizeEdge','resize','grab','move','hold','forbidden','dragCopy','busy','working','sleep','dot','typing','dot'];
let wheelMode='',wheelSign=1,wheelTimer=0,wheelX=0,wheelY=0;
let held=null,holdTimer=0,settleTimer=0,burst=0,lastWheel=-1e9;
let mode='dot',angle=0,frame=0,previous=0,demoTimer=0,previewMode='dot',demoIndex=0;
// Preview time is independent of the live cursor, including while changing speed.
let previewRate=1,clockAnchor=0,clockOffset=0;
const previewClock=(now=performance.now())=>clockOffset+(now-clockAnchor)*previewRate;
const bodyClock=b=>b===sample?previewClock():b.previewAt??performance.now();
const alarms=new Set();
function armPreview(alarm){
  clearTimeout(alarm.id);
  alarm.id=setTimeout(()=>{alarms.delete(alarm);alarm.run()},Math.ceil((alarm.at-previewClock())/previewRate));
}
function previewAfter(run,delay){
  const alarm={run,at:previewClock()+delay};
  alarms.add(alarm);armPreview(alarm);
  return alarm;
}
function cancelPreview(alarm){
  if(alarm){clearTimeout(alarm.id);alarms.delete(alarm)}
}
function previewSpeed(rate){
  const now=performance.now();
  clockOffset=previewClock(now);clockAnchor=now;previewRate=rate;
  for(const alarm of alarms)armPreview(alarm);
  previewDirty=true;wake();
}
let shown='link',demoStart=0,previewDirty=true;
let typingChoice=0,typed=0,typeTimer=0,typeStart=Infinity,typeEnd=0,resumeUntil=0,typingPreview='';
let shortcutOn='',shortcutAt=-1e9,resuming=null,typingShortcut=null,copyPress=null,pairHandles=false;
const outgoing=new Map();
const shortcutEnabled=kind=>kind==='selectAll'||$(kind).checked;
const shortcutDuration=kind=>kind==='selectAll'?880:560;
function shortcutPulse(now,exit){
  const ramp=t=>smooth(clamp(t));
  if(exit){
    const t=Math.max(0,now-exit.at);
    return {age:exit.age+42*(1-Math.exp(-t/42)),weight:exit.weight*(1-ramp(t/176))};
  }
  const age=now-shortcutAt;
  return resuming?{age:age+resuming.age*(shortcutOn==='saveOn'?1:1-ramp(age/235)),weight:lerp(resuming.weight,1,ramp(age/132))}:{age,weight:1};
}
function retireShortcut(now,paste=false){
  if(shortcutOn&&now-shortcutAt<shortcutDuration(shortcutOn)&&shortcutEnabled(shortcutOn)){
    const pulse=shortcutPulse(now);
    if(shortcutOn==='selectAll'&&pulse.age>=164)pairHandles=false;
    outgoing.set(shortcutOn,{at:now,paste:paste&&pulse.age<554+239,...pulse});
  }
  shortcutOn='';resuming=null;
}
springValues.duplicate=speed.duplicate=0;
const typing=[...$('typing').children];
const reactions=[...$('reactionRows').querySelectorAll('[data-effect]')],effects=reactions.map(el=>el.dataset.effect);
const reactionChecks=[...document.querySelectorAll('#reactionRows input[id],#timingPanel input[type=checkbox],#effectsPanel input:not(#ripple,#followRipple)')];
const ripple=$('ripple'),followRipple=$('followRipple'),waves=document.getElementsByClassName('wave');
const clipboardActions=['copy','paste','cut'];
const demos={copy:1600,paste:1600,cut:2850,longPress:2200,pan:2550,sleep:6960};
const loops=kind=>kind==='busy'||kind==='working';
effects.push('longPress','busy','working','sleep');
const families={state:[...$('poses').children],reaction:[...$('reactionRows').children],typing};
Object.assign(labels,{copy:'Копирование',paste:'Вставка',cut:'Вырезание',right:'Правая кнопка',middle:'Нажатие колеса',pan:'Автопрокрутка',sleep:'Сон'});
Object.assign(labels,{longPress:'Долгое нажатие',busy:'Загрузка',working:'Фоновая загрузка'});
let effect='',effectTimer=0,restTimer=0,reactionTimer=0,pan=null;
let family='state';
const poseButtons=families.state;
const tools={
  ae:[
    ['aeAnchor','Якорь','Перемещение опорной точки слоя'],
    ['aePen','Перо','Создание и правка контуров'],
    ['aeRotate','Поворот','Поворот слоя вокруг опорной точки'],
    ['aeOrbit','Орбита','Вращение камеры вокруг объекта'],
    ['aePick','Пипетка','Выбор цвета в композиции'],
    ['aeHand','Рука','Перемещение вида композиции'],
    ['aeZoomIn','Зум','Alt + колесо на таймлайне. В композиции наведи лупу, затем крути колесо']
  ],
  pr:[
    ['prRazor','Лезвие','Разрез клипа на таймлайне'],
    ['prIn','Начало','Подрезка начала клипа'],
    ['prOut','Конец','Подрезка конца клипа'],
    ['prSlip','Сдвиг','Сдвиг содержимого внутри границ клипа'],
    ['prPen','Перо','Добавление и правка ключевых кадров'],
    ['prHand','Рука','Перемещение по таймлайну'],
    ['prZoomIn','Зум','Alt + колесо']
  ]
};
const toolIndex={ae:0,pr:0},toolCards=$('toolCards').children;
const zoomOut={ae:false,pr:false},directionButtons=[...$('zoomDirection').children];
let app='',toolStart=0,clickAt=0,toolEnd=0,binding='';
let holdingPick=false,pickRise=0;
let previousTool='',displayedTool='',transitionMs=0,entryStart=0;
let pressAtSwitch=0,releaseStart=0;
let pulseAt=-1e9,pulse=0,pulseSpeed=0,zoomResume=1;
const isZoomTool=kind=>kind==='prZoomIn'||kind==='prZoomOut'||kind==='aeZoomIn'||kind==='aeZoomOut';
const isLens=kind=>adobeMarks[kind]?.family==='lens';
const zoomLensPair=(a,b)=>isZoomTool(a)&&isLens(b)||isLens(a)&&isZoomTool(b);
const lockedLensPair=(a,b)=>a==='aeNoZoom'&&isLens(b)||b==='aeNoZoom'&&isLens(a);
const zoomHold=320,zoomRise=160,zoomCycle=zoomHold+2*zoomRise+200;
const motionKey=kind=>adobeMarks[kind]?.family==='text'?'aeTextEdit':adobeMarks[kind]?.motion??kind;
function revealTime(kind){
  kind=motionKey(kind);
  if(isZoomTool(kind)||kind==='aeLensIn'||kind==='aeLensOut')return zoomRise;
  const speed=!kind||kind==='aeHand'?1:kind==='aeHandPointSlider'?1.55:kind.startsWith('ae')?1.44:1.22;
  return clamp(+duration.value*.79,280,740)/speed;
}
function toolTime(a,b,previous=a){
  const far=motionKey(b)==='aeTextEdit'?'aeHandPointSlider':motionKey(b)==='aeHandPointSlider'?'aeTextEdit':null;
  const opposite=typeof previous==='string'?+(motionKey(previous)===far):previous.find(p=>motionKey(p.kind)===far)?.weight||0;
  return toolDuration(a,b)*lerp(previous.scale||1,1.62,opposite);
}
function toolDuration(a,b){
  if(lockedLensPair(a,b)){a='aeLensIn';b='aeNoZoom'}
  if(adobeMarks[a]?.family==='audioFade'||adobeMarks[b]?.family==='audioFade')return clamp(+duration.value*.5,220,380);
  if(zoomLensPair(a,b))return clamp(+duration.value*220/560,170,290);
  const forward=adobeMarks[b]?.bridge,reverse=adobeMarks[a]?.bridge;
  if(forward?.from===a&&forward.elastic||reverse?.from===b&&reverse.elastic){
    const path=forward?.from===a?forward:reverse;
    return clamp(+duration.value*path.ms/560,.76*path.ms,1.52*path.ms);
  }
  if(forward&&forward.from===a)return forward.ms;
  if(reverse&&reverse.from===b)return reverse.travel+.2*(reverse.ms-reverse.travel);
  if(isZoomTool(b))return isZoomTool(a)?176:175;
  if(isZoomTool(a))return 175;
  const ae=motionKey(b).startsWith('ae');
  if(relatedTool(a,b)&&!conflicting(adobeMarks[a],adobeMarks[b]))
    return ae?clamp(+duration.value*.37,165,350):clamp(+duration.value*.43,190,405);
  return ae?clamp(+duration.value*.41,190,385):clamp(+duration.value*.64,315,585);
}
const relatedTool=(a,b)=>a&&a!==b&&adobeMarks[a].family===adobeMarks[b].family;
let boundTools=new Set();
function mark(items,index){items.forEach((b,j)=>b.setAttribute('aria-pressed',j===index))}
function currentTool(){
  const index=toolIndex[app];
  return tools[app][index]||adobeTools[app][index-tools[app].length];
}
function toolKind(){
  const kind=currentTool()[0];
  return toolIndex[app]===6&&zoomOut[app]?app+'ZoomOut':kind;
}
function showBinding(status,message){
  const hint=$('toolHint'),button=$('bindAdobe');
  const messages={
    armed:tr('Наведи нужный курсор в программе и нажми F8 в течение 30 с.'),
    saved:tr('Курсор привязан к инструменту.'),
    removed:tr('Привязка снята. Работает автоматическое распознавание.'),
    expired:tr('Время вышло. Нажми «Привязать», чтобы повторить.'),
    error:tr('Не удалось привязать курсор. Попробуй ещё раз.'),
    cancelled:tr('Привязка отменена.')
  };
  if(status!=='armed')binding='';
  button.setAttribute('aria-pressed',!!binding);
  button.querySelector('span').textContent=binding?tr('Отменить'):boundTools.has(toolKind())?tr('Отвязать'):tr('Привязать');
  if(status)hint.dataset.status=status;else delete hint.dataset.status;
  hint.textContent=message||messages[status]||(toolKind()===app+'Select'?tr('Выбор и перемещение без смены формы'):tr(currentTool()[2]));
}
function cancelBinding(){
  if(!binding)return;
  host.postMessage({type:'bindAdobe',kind:''});
  showBinding('cancelled');
}
function selectTool(index,out=zoomOut[app],auto=false){
  holdingPick=false;
  if(!auto&&demoTimer)play(false);
  const now=previewClock();
  const lens=adobeTools[app][index-tools[app].length]?.[0];
  const magnifier=isLens(lens);
  if(magnifier&&toolIndex[app]===6&&!reduce.matches){
    // Keep the wheel's visible size when the catalog interrupts its return to the dot.
    const phase=now-pulseAt<zoomCycle?zoomStage(now-pulseAt,zoomResume):zoomStage(now-clickAt);
    entryStart=Math.max(entryStart,now-phase*zoomRise);
  }
  if(!auto||index!==6||toolIndex[app]!==6)pulseAt=-1e9;
  if(magnifier)out=lens===app+'LensOut';
  if(index!==toolIndex[app]||zoomOut[app]!==out)cancelBinding();
  toolIndex[app]=index;
  zoomOut[app]=out;
  $('zoomDirection').hidden=index!==6&&!magnifier;
  mark(directionButtons,+out);
  mark([...toolCards],index);
  $('allCursors').classList.toggle('selected',index>=tools[app].length);
  if(!binding)showBinding();
  const next=toolKind();
  if(next===displayedTool){if(!auto)previewPress();evaluate();return}
  pickRise=0;
  retargetPreview(next,now);
  clickAt=Math.max(now+transitionMs,entryStart+revealTime(next))+80;toolEnd=clickAt+actionTime(next);
  if(auto){toolEnd=clickAt;clickAt=-1e9}
  evaluate();
}
function retargetPreview(next,now){
  pressAtSwitch=displayedTool?previewPressure(now):0;
  releaseStart=now;
  const replay=!displayedTool;
  previousTool=replay?'':previousTool&&now<toolStart+transitionMs
    ?toolBlend(previousTool,displayedTool,clamp((now-toolStart)/transitionMs),transitionMs):displayedTool;
  if(motionKey(displayedTool)==='aeHandPointSlider'){
    const action=toolAction(displayedTool,now-clickAt);
    if(action?.numeric>0){
      previousTool=toolBlend(displayedTool,displayedTool.slice(0,2)+'ResizeHorizontal',action.numeric);
      previousTool.adjust=action;
    }
  }
  if(replay)entryStart=now;
  transitionMs=replay?revealTime(next):toolTime(displayedTool,next,previousTool);
  if(previousTool.scale)previousTool.phaseMs=transitionMs;
  displayedTool=next;
  toolStart=now;
}
function returnLens(now){
  if(isZoomTool(displayedTool)&&isLens(toolKind())&&(reduce.matches||now-pulseAt>=zoomHold))
    retargetPreview(toolKind(),pulseAt+zoomHold);
}
directionButtons.forEach((button,i)=>button.onclick=()=>{
  const kind=app+(i?'LensOut':'LensIn');
  const index=toolKind().startsWith(app+'Lens')?tools[app].length+adobeTools[app].findIndex(row=>row[0]===kind):6;
  selectTool(index,!!i);
});
function chooseTool(index){
  if(index===6&&toolIndex[app]===index)selectTool(index,!zoomOut[app]);
  else selectTool(index);
}
function previewPress(){
  const now=previewClock();
  const elapsed=now-clickAt;
  if(motionKey(displayedTool)==='aeHandPointSlider'?elapsed<actionTime(displayedTool):elapsed>=0&&elapsed<130)return;
  const age=elapsed+pickRise;
  pickRise=motionKey(displayedTool)==='aePick'?175*clamp(Math.min(age/175,(440-age)/245)):0;
  pressAtSwitch=previewPressure(now);releaseStart=now;
  clickAt=now;toolEnd=Math.max(toolEnd,clickAt+actionTime(toolKind()));wake();
}
function previewClick(e){
  if(!app)return;
  if(e?.detail && motionKey(toolKind())==='aePick'&&$('pickOn').checked)return;
  if(toolIndex[app]===6){chooseTool(6);return}
  previewPress();
}
$('toolPlay').onclick=previewClick;
zoom.addEventListener('click',previewClick);
for(const target of [zoom,$('toolPlay')])target.addEventListener('pointerdown',e=>{
  if(!app||!e.isPrimary||e.button!==0||motionKey(toolKind())!=='aePick'||!$('pickOn').checked)return;
  holdingPick=true;
  previewPress();
});
function releasePick(){
  if(!holdingPick)return;
  holdingPick=false;
  const now=previewClock();
  clickAt=Math.max(clickAt,now-195);
  pickRise=Math.min(pickRise,195-(now-clickAt));
  toolEnd=clickAt+actionTime('aePick');wake();
}
function zoomPulse(now,kick=0){
  const [a,b,c,d]=springStep(Math.max(0,now-pulseAt)/1000,30,.8);
  const value=a*pulse+b*pulseSpeed;
  if(kick){
    zoomResume=now-pulseAt<zoomCycle?zoomStage(now-pulseAt,zoomResume):zoomStage(now-clickAt);
    pulseSpeed=clamp(c*pulse+d*pulseSpeed+kick,0,32);
    pulse=value;pulseAt=now;
  }
  return .7*clamp(value);
}
zoom.addEventListener('wheel',e=>{
  if(!app||!e.deltaY||e.ctrlKey)return;
  const lens=isLens(toolKind());
  if(!lens&&toolIndex[app]!==6)return;
  e.preventDefault();e.stopPropagation();
  if(reduce.matches){if(!lens)selectTool(6,e.deltaY>0);return}
  if(demoTimer)play(false);
  const now=previewClock();
  if(lens){
    // Only the rendered tool changes. The selected lens and its Adobe binding stay put.
    returnLens(now);
    const wheel=app+(e.deltaY>0?'ZoomOut':'ZoomIn');
    if(displayedTool!==wheel)retargetPreview(wheel,now);
  }else if(zoomOut[app]!==(e.deltaY>0))selectTool(6,e.deltaY>0,true);
  zoomPulse(now,Math.min(25.6,Math.abs(e.deltaY)*(e.deltaMode?8.7:.272)));
  if(!lens)pressAtSwitch=0;
  clickAt=-1e9;toolEnd=now+zoomCycle;wake();
},{passive:false});
function hasBeads(kind){return motionKey(kind)==='aeResizeHorizontal'||kind==='aeTrim'}
function dragPreview(kind){
  kind=motionKey(kind);
  return hasBeads(kind)||kind==='aeSlip'||kind==='prSlide'||kind==='aeRotate'||kind==='aeRotateCopy'||
    (kind==='aePen'||kind==='aePenAdd')&&$('penOn').checked;
}
function toolPressure(ms,kind){
  if(kind==='aeLayerMove')return smooth(clamp(ms/110))*(1-smooth(clamp((ms-1010)/205)));
  if(motionKey(kind)==='aeHandPointSlider')return smooth(clamp(ms/110))*(1-smooth(clamp((ms-1060)/235)));
  return smooth(clamp(ms/110))*(1-smooth(clamp((ms-(dragPreview(kind)?645:143))/275)));
}
function previewPressure(now){
  return Math.max(toolPressure(now-clickAt,displayedTool),pressAtSwitch*(1-smooth(clamp((now-releaseStart)/145))));
}
function actionTime(kind){
  if(motionKey(kind)==='aeHandPointSlider')return 1375;
  return isZoomTool(kind)?zoomCycle:kind==='aeLayerMove'?1215:dragPreview(kind)?920:450;
}
function zoomStage(ms,from=1){
  if(ms<zoomHold)return clamp(from+Math.max(0,ms)/zoomRise);
  return clamp(1-(ms-zoomHold)/zoomRise)+clamp(1+(ms-zoomCycle)/zoomRise);
}
function toolAction(kind,ms){
  if(reduce.matches)return null;
  kind=motionKey(kind);
  if(isZoomTool(kind))return {zoom:zoomStage(ms)};
  if(kind==='aeHandPointSlider'&&ms>80&&ms<actionTime(kind)){
    const length=toolDuration('aeHandPointSlider','aeResizeHorizontal');
    const numeric=clamp(Math.min(ms-80,actionTime(kind)-ms)/length);
    const ramp=(start,time)=>smooth(clamp((ms-start)/time));
    const fine=ramp(185,235)*(1-ramp(485,195)),fast=ramp(600,215)*(1-ramp(935,195));
    const strength=+$('otherDeform').value*.01;
    return {numeric,stride:(fast-fine)*clamp(strength),scrub:(.74*fine-fast)*clamp(strength,0,1.2)};
  }
  if(kind==='aeLayerMove'&&ms>155&&ms<1010){
    const t=Math.min(ms-155,1010-ms)*.001;
    const ban=springStep(t,clamp(9800/+duration.value,12,26),1-.05*Math.sqrt(+spring.value*.01));
    return {ban:1-ban[0]};
  }
  if(dragPreview(kind)){
    const strength=+$('otherDeform').value*.01;
    const reach=clamp(strength)*smooth(clamp((ms-60)/215))*(1-smooth(clamp((ms-645)/225)));
    if(kind==='aeRotate'||kind==='aeRotateCopy'){
      // A straight 4:3 drag crosses the press point, then releases.
      const distance=-32*smooth(clamp((ms-60)/190))+116*smooth(clamp((ms-250)/350));
      const release=clamp(strength)*springStep(Math.max(0,ms-645)*.001,31,.96)[0];
      return {turn:release*Math.atan(distance/128),reach:release*smooth(clamp(Math.abs(distance)/60))};
    }
    if(kind==='aePen'||kind==='aePenAdd'){
      const angle=.29-.95*smooth(clamp((ms-240)/360));
      const pull=2.2*smooth(clamp((ms-60)/215))+5.3*smooth(clamp((ms-210)/385));
      const length=clamp(strength)*1.22*Math.tanh(pull/4.85)*springStep(Math.max(0,ms-645)*.001,31,1-.12*Math.sqrt(+spring.value*.01))[0];
      return {pen:ms/420,tangentX:-length*Math.cos(angle),tangentY:-length*Math.sin(angle)};
    }
    const right=smooth(clamp((ms-70)/150)),left=smooth(clamp((ms-315)/190)),stop=smooth(clamp((ms-600)/150));
    const travel=kind==='aeResizeHorizontal'?0:(.62*right-1.6*left+.98*stop)*clamp(strength);
    return {scrub:(right-2*left+stop)*clamp(strength,0,1.2),travel};
  }
  if(kind==='aePick'&&$('pickOn').checked){
    const u=smooth(clamp((ms+260)/240)),amount=smooth(clamp((ms+285)/155))*(1-smooth(clamp((ms-225)/205)));
    const pick=[59,202,181].map((v,i)=>lerp(v,[255,165,61][i],u));
    return {pick,amount,taken:smooth(clamp(ms/175))*(1-smooth(clamp((ms-195)/245)))};
  }
  return null;
}
function drawToolCard(canvas,kind,ms=2000,previous=''){
  const c=canvas.getContext('2d'),scale=canvas.height/(adobeMarks[kind].badge==='no'?34:32);
  c.resetTransform();c.clearRect(0,0,canvas.width,canvas.height);
  c.translate(canvas.width/2,canvas.height/2);c.scale(scale,scale);
  const show=previous?toolTime(previous,kind):revealTime(kind);
  const amount=clamp(ms<0?-ms/165:ms/show),press=toolPressure(ms-show-80,kind);
  const action=ms<0&&hasBeads(kind)?{closing:true}:toolAction(kind,ms-show-80);
  drawAdobe(c,kind,3,accent,color,+$('edge').value,previous?1:amount,.72,press,
    previous||kind,previous?amount:1,action);
}
let activeCard=null;
function stopCard(){
  if(!activeCard)return;
  drawToolCard(activeCard.canvas,activeCard.kind);
  activeCard=null;
}
function animateCard(card,kind){
  card.onpointerenter=card.onfocus=e=>{
    if(reduce.matches||e.pointerType==='touch'||e.type==='focus'&&!card.matches(':focus-visible'))return;
    stopCard();
    const bridge=adobeMarks[displayedTool]?.bridge?.from===kind||adobeMarks[kind]?.bridge?.from===displayedTool;
    activeCard={card,kind,canvas:card.querySelector('canvas'),start:previewClock()+165,
      previous:bridge||relatedTool(displayedTool,kind)||zoomLensPair(displayedTool,kind)||lockedLensPair(displayedTool,kind)?displayedTool:''};
    wake();
  };
  card.onpointerleave=card.onpointercancel=card.onblur=()=>{
    if(activeCard?.card===card)stopCard();
  };
}
function stepCard(now){
  const {card,canvas,kind,start}=activeCard;
  const end=activeCard.previous?toolTime(activeCard.previous,kind):revealTime(kind);
  if(reduce.matches||card.hidden||!card.isConnected||now-start>=end+80+actionTime(kind)){stopCard();return false}
  drawToolCard(canvas,kind,now-start,activeCard.previous);
  return true;
}
function toolThumbnails(){
  if(!app)return;
  for(const button of toolCards)drawToolCard(button.querySelector('canvas'),button.dataset.tool);
}
const toolName=(kind,name)=>root.lang==='en'&&kind==='prUIFInsert'?'Insert':tr(name);
function openTools(relabel=false){
  const program=$(app+'Mode').getAttribute('aria-label');
  $('toolTitle').textContent=root.lang==='en'?program+' tools':'Инструменты '+program;
  $('allCursors').querySelector('span').textContent=adobeTools[app].length;
  $('toolCards').replaceChildren(...tools[app].map(([kind,name,description],i)=>{
    const button=document.createElement('button');
    button.dataset.tool=kind;button.title=tr(description);
    button.setAttribute('aria-keyshortcuts',i+1);
    button.innerHTML='<small>'+(i+1)+'</small><canvas width="192" height="144" aria-hidden="true"></canvas>'+toolName(kind,name);
    animateCard(button,kind);
    button.onclick=()=>chooseTool(i);
    return button;
  }));
  toolThumbnails();
  if(relabel){
    mark([...toolCards],toolIndex[app]);
    showBinding(binding?'armed':'');
  }else selectTool(toolIndex[app]);
}
const catalog=$('catalog'),catalogQuery=$('catalogQuery'),catalogItems=$('catalogItems'),catalogGroups=$('catalogGroups');
const browse={ae:{group:'',query:'',scroll:0},pr:{group:'',query:'',scroll:0}};
let visibleTools=[];
const searchable=text=>text.toLowerCase().replace(/ё/g,'е').replace(/[\s_.-]+/g,'');
function filterCatalog(){
  stopCard();
  const state=browse[app],query=searchable(catalogQuery.value);
  state.query=catalogQuery.value;
  visibleTools=[];
  for(const button of catalogGroups.children)button.setAttribute('aria-pressed',button.dataset.group===state.group);
  for(const card of catalogItems.querySelectorAll('button')){
    card.hidden=!!(state.group&&state.group!==card.dataset.group)||!card.dataset.search.includes(query);
    card.tabIndex=-1;
    if(!card.hidden)visibleTools.push(card);
  }
  const first=visibleTools[0];
  if(first)first.tabIndex=0;
  $('catalogCount').textContent=visibleTools.length+' '+tr('из')+' '+adobeTools[app].length;
  catalogItems.lastElementChild.hidden=visibleTools.length>0;
  catalogItems.scrollTop=0;
}
function openCatalog(){
  const rows=adobeTools[app],state=browse[app],counts=new Map([['',rows.length]]);
  const program=$(app+'Mode').getAttribute('aria-label');
  $('catalogTitle').textContent=root.lang==='en'?program+' cursors':'Курсоры '+program;
  catalogQuery.value=state.query;
  const empty=document.createElement('p');
  empty.textContent=tr('Ничего не найдено. Измени запрос или выбери другую группу.');
  catalogItems.replaceChildren(...rows.map(([kind,name,group,original],i)=>{
    counts.set(group,(counts.get(group)||0)+1);
    const quick=tools[app].findIndex(row=>row[0]===kind);
    const card=document.createElement('button'),canvas=document.createElement('canvas'),label=document.createElement('span');
    canvas.width=144;canvas.height=108;canvas.setAttribute('aria-hidden','true');
    drawToolCard(canvas,kind);
    card.dataset.group=group;card.dataset.cursor=kind;
    const caption=toolName(kind,name);
    card.dataset.search=searchable([caption,name,original,kind,tr(tools[app][quick]?.[1]),kind===app+'Select'?'direct select move прямой выбор перемещение':''].join(' '));
    card.title=[caption,original.split(',').slice(0,3).join(', '),boundTools.has(kind)?tr('Привязан'):''].filter(Boolean).join(' · ');
    card.setAttribute('aria-pressed',kind===toolKind());
    card.classList.toggle('bound',boundTools.has(kind));
    label.textContent=caption;card.append(canvas,label);
    animateCard(card,kind);
    card.onclick=()=>{
      catalog.close();
      if(kind===app+'ZoomOut')selectTool(6,true);
      else if(quick>=0)selectTool(quick,quick===6?false:zoomOut[app]);
      else selectTool(tools[app].length+i);
    };
    return card;
  }),empty);
  catalogGroups.replaceChildren(...Array.from(counts,([group,n])=>{
    const button=document.createElement('button'),count=document.createElement('small');
    count.textContent=n;button.dataset.group=group;button.append(tr(group||'Все'),count);
    button.onclick=()=>{state.group=group;filterCatalog()};
    return button;
  }));
  filterCatalog();
  // The modal occupies the browser's top layer, above the ordinary pointer canvas.
  catalog.append(pointer);catalog.showModal();
  catalogItems.scrollTop=state.scroll;
  catalogGroups.querySelector('[aria-pressed=true]').scrollIntoView({block:'nearest',inline:'nearest'});
}
$('allCursors').onclick=openCatalog;
$('closeCatalog').onclick=()=>catalog.close();
catalogQuery.oninput=filterCatalog;
catalogItems.onscroll=()=>{if(catalog.open)browse[app].scroll=catalogItems.scrollTop};
catalog.onclose=()=>{
  if(catalog.open)return;
  stopCard();
  document.body.append(pointer);catalogItems.replaceChildren();visibleTools=[];
};
catalog.onpointerdown=e=>{
  const box=catalog.getBoundingClientRect();
  if(e.target===catalog&&(e.clientX<box.left||e.clientX>box.right||e.clientY<box.top||e.clientY>box.bottom))catalog.close();
};
catalog.onkeydown=e=>{
  e.stopPropagation();
  if(e.isComposing)return;
  if(e.key==='Escape'){e.preventDefault();catalog.close();return}
  if(!visibleTools.length)return;
  if(e.target===catalogQuery){
    if(e.key==='Enter'){e.preventDefault();visibleTools[0].click()}
    if(e.key==='ArrowDown'){e.preventDefault();visibleTools[0].focus()}
    return;
  }
  const index=visibleTools.indexOf(e.target);
  if(index<0||!['ArrowLeft','ArrowRight','ArrowUp','ArrowDown','Home','End'].includes(e.key))return;
  e.preventDefault();
  const cols=getComputedStyle(catalogItems).gridTemplateColumns.split(' ').length;
  const target={ArrowLeft:index-1,ArrowRight:index+1,ArrowUp:index-cols,ArrowDown:index+cols,Home:0,End:visibleTools.length-1};
  visibleTools[clamp(target[e.key],0,visibleTools.length-1)].focus();
};
function showPose(kind){
  shown=kind==='reaction'?'dot':kind==='state'?'link':kind;
  if(kind in families)gallery(kind);
  play(false);
}
function gallery(kind){
  family=kind;
  for(const [key,items] of Object.entries(families))items[0].parentNode.hidden=key!==kind;
  mark([...$('families').children],Object.keys(families).indexOf(kind));
  $('choiceHint').hidden=kind!=='typing';
  $('stateHint').hidden=kind!=='state';
  $('reactionGroups').hidden=kind!=='reaction';
}
function chooseShape(kind,i){
  typingChoice=i;
  mark(families[kind],i);
  morph.checked=true;
  showPose(kind);
}
for(const [kind,items] of Object.entries(families)){
  if(kind==='typing')items.forEach((b,i)=>b.onclick=()=>chooseShape(kind,i));
  $(kind+'Styles').onclick=()=>showPose(kind);
}
const rightMs=430;
function effectDuration(kind){
  if(kind==='right')return rightMs;
  if(kind==='middle')return Math.max(410,+duration.value*.85+70);
  return Math.max(1120,+duration.value+480);
}
for(const row of reactions)row.onclick=()=>previewReaction(row.dataset.effect);
function previewReaction(kind){
  if(app||!$('playground').hidden)setTest(false);
  const stop=loops(kind)&&shown===kind;
  play(false);
  if(stop)return;
  shown=kind;
  demoStart=previewClock();
  sample.ringAt=-1e9;
  sample.replay=!loops(kind)&&sample.effect===shown;
  if(!loops(kind))reactionTimer=previewAfter(()=>{shown='dot';reactionTimer=0;evaluate()},demos[kind]||effectDuration(shown));
  evaluate();
}
function demoPose(kind,now){
  const ms=now-demoStart,soft=reduce.matches;
  sample.idleMs=0;sample.wakeAt=-1e9;
  if(kind!=='hold'||demoTimer||soft)sample.holdAt=null;
  else{
    if(down&&lastTarget===zoom){sample.holdAt=null;return 'hold'}
    if(sample.holdAt==null)return 'move';
    const age=now-sample.holdAt,wait=clamp(duration.value*.5,150,470);
    if(age>=wait+360)sample.holdAt=null;
    return age>=wait&&sample.holdAt!=null?'hold':'move';
  }
  if(demoTimer||soft||(kind!=='scrollX'&&kind!=='scrollY')||now-sample.scrollAt>=1720)sample.scrollAt=null;
  sample.goal.rush=0;
  if(sample.scrollAt!=null){
    const age=now-sample.scrollAt;
    sample.goal.rush=smooth(clamp((age-420)/340))*smooth(clamp((1630-age)/380));
  }
  if(demoTimer?.pair)return kind;
  if(reactionTimer&&!soft&&kind==='cut'&&ms>=1320){
    const action=ms<1830?'cut':ms<2220?'paste':'text';
    const label='Ctrl+X → Ctrl+V';
    if($('state').textContent!==label)$('state').textContent=label;
    return action;
  }
  if(reactionTimer&&!soft&&clipboardActions.includes(kind)&&(ms<580||ms>=970))return 'text';
  if(kind==='pan'&&reactionTimer&&!soft&&ms>=650&&ms<1900)return 'scrollY';
  if(kind==='longPress'&&!soft&&(ms<420||ms>=1650))return 'dot';
  if(kind==='sleep'&&reactionTimer&&!soft){
    // Compress only the waiting time. The wake impulse plays at real speed.
    const delay=sleepDelay.valueAsNumber*1000;
    const stage=ms<1550?tr('Покой'):ms<4800?tr('Сон'):ms<6000?tr('Глубокий сон'):tr('Пробуждение');
    if($('state').textContent!==stage)$('state').textContent=stage;
    if(ms<6000){
      sample.idleMs=ms<1550?delay*ms/1550:delay+(ms-1550)*4;
      return ms<1550?'dot':'sleep';
    }
    sample.wakeAt=demoStart+6000;sample.wakeX=.8;sample.wakeY=-.6;
    return 'dot';
  }
  return kind;
}
poseButtons.forEach(b=>b.onclick=()=>{
  if(b.dataset.pose==='scrollX'||b.dataset.pose==='scrollY')sample.scrollAt=previewClock();
  if(b.dataset.pose==='resize')sample.resizeAt=previewClock();
  if(b.dataset.pose==='hold')sample.holdAt=previewClock();
  showPose(b.dataset.pose);gallery('state');
});
document.addEventListener('keydown',e=>{
  if(e.ctrlKey||e.altKey||e.metaKey||e.repeat||e.isComposing)return;
  if(document.body.classList.contains('compact'))return;
  if(e.target.closest('textarea,select,dialog,input:not([type=range]):not([type=checkbox]),[contenteditable]'))return;
  if(app){
    if(/^[1-7]$/.test(e.key))chooseTool(+e.key-1);
  }else if(family==='typing'&&/^[1-3]$/.test(e.key))chooseShape(family,+e.key-1);
});
function setTest(on,program=''){
  if(!on&&document.body.classList.contains('focus'))expand(false);
  stopExperiment();
  stopCard();
  if(program!==app)displayedTool=previousTool='';
  if(program!==app)cancelBinding();
  if(on||program||app)play(false);
  app=program;
  $('bench').hidden=on;$('playground').hidden=!on;
  if($('adaptiveOn').checked)setOutline(outline);
  $('previewMode').setAttribute('aria-pressed',!on&&!app);$('testMode').setAttribute('aria-pressed',on);
  for(const key of ['ae','pr']){
    $(key+'Mode').setAttribute('aria-pressed',app===key);
    $(key+'On').parentElement.hidden=app!==key;
  }
  $('demo').hidden=$('windowsShelf').hidden=!!app;
  $('toolPlay').hidden=$('toolHint').hidden=$('appOptions').hidden=$('appShelf').hidden=!app;
  if(app)openTools();else $('zoomDirection').hidden=true;
  if(!on&&!$('motionPanel').hidden&&!reduce.matches&&!demoTimer)play(true);
  measure();evaluate();
  if(host)syncScrollRail();
}
$('previewMode').onclick=()=>setTest(false);
$('aeMode').onclick=()=>setTest(false,'ae');
$('prMode').onclick=()=>setTest(false,'pr');
$('testMode').onclick=()=>setTest(true);
function wake(){
  if(!frame){previous=performance.now()-8;frame=requestAnimationFrame(tick)}
}
function identify(el){
  if(!el||!morph.checked||!custom)return 'dot';
  if(pan?.speed)return Math.abs(pan.ux)>Math.abs(pan.uy)?'scrollX':'scrollY';
  if(pan&&(pan.x||pan.y||pan.moved))return 'pan';
  if(wheelMode)return wheelMode;
  if(down&&held?.state)return held.state;
  if(effect&&!down)return effect;
  if(typed&&document.activeElement===title&&!down){
    const now=performance.now();
    if(now>=typeStart&&now<typeEnd)return 'typing';
  }
  if(el.closest('.handle')){
    const side=el.dataset.corner;
    angle=side.length===1?('ns'.includes(side)?Math.PI/2:0):['ne','sw'].includes(side)?-Math.PI/4:Math.PI/4;
    return 'resize';
  }
  if(el.closest('#art'))return drag?'hold':'move';
  if(el===zoom&&!app&&!demoTimer&&shown==='grab')return 'grab';
  if(el===zoom&&!app&&!demoTimer&&shown==='text')return 'text';
  if(el.matches('[type=range]'))return 'slider';
  if(el.closest('a,button,summary,.toggle,.custom'))return 'link';
  if(el.closest('textarea,.copy p,#catalogQuery'))return 'text';
  return 'dot';
}
function evaluate(el=lastTarget){
  lastTarget=el;
  previewDirty=true;
  mode=identify(drag?drag.el:el);
  if(copyPress&&mode!=='dot'&&mode!=='link'&&mode!=='longPress')copyPress=null;
  if(!demoTimer)previewMode=app?'dot':wheelMode||typingPreview||shown;
  mark(poseButtons,poseButtons.findIndex(b=>b.dataset.pose===previewMode));
  aim(cursorBody,mode);
  const wheelState=demoTimer?.scroll && demoTimer.toScroll;
  const showTool=app&&(!study||study.tools);
  $('state').textContent=experiment?.label||(wheelState?tr(labels[demoTimer.scroll]):showTool?toolName(toolKind(),currentTool()[1]):tr(labels[previewMode]));
  if(study)$('motionHint').textContent=study.tools&&study.control==='all'?'':tr(motionHints[study.control]);
  aim(sample,previewMode);
  root.classList.toggle('live-pointer',showLocalPointer());
  wake();
}
function canvasSize(canvas,w,h){
  const scale=Math.min(3,Math.max(canvas===pointer?2:1,devicePixelRatio||1));
  const width=Math.round(w*scale),height=Math.round(h*scale);
  if(width===canvas.width&&height===canvas.height)return false;
  canvas.width=width;canvas.height=height;
  return true;
}
function body(){
  const initial={diameter:+radius.value,bar:0,background:0,orbitShift:0,ban:0,ink:0,angle:0,axis:0,cross:0,grip:0,heft:0,scrollX:0,scrollY:0,wheelSquash:0,reverse:0,rush:0,flow:0,typing:0,tail:1,gap:+$('gap').value,blend:0,reaction:0,heading:0,pickup:0};
  initial.relay=initial.gather=initial.landing=0;
  const velocity=Object.fromEntries(Object.keys(initial).map(k=>[k,0]));
  return {value:{...initial},velocity,goal:initial,typing:typingChoice,fold:0,started:0,
    ringAt:-1e9,ringEnd:0,ringSize:0,wakeAt:-1e9,restAt:Infinity,relaxed:0,faded:0,deep:0,idleMs:0};
}
const cursorBody=body(),sample=body();
function aim(b,kind,now=bodyClock(b)){
  if(b===sample)kind=demoPose(kind,now);
  kind=handoffTarget(b,kind,now);
  if(b.effect==='longPress'&&kind!=='longPress'){
    const remaining=(b.ringPower||0)*(1-smooth(clamp((now-b.ringAt)/440)))*smooth(clamp((b.ringEnd-now)/116));
    if((b!==cursorBody||over&&custom&&morph.checked&&$('longPressOn').checked)&&!reduce.matches&&b.value.reaction>0&&b.value.reaction>=remaining){
      b.ringAt=now;b.ringEnd=Infinity;b.ringSize=b.value.diameter*.5;
      b.ringPower=clamp(b.value.reaction);
      b.ringSweep=b.ringPower*smooth(clamp((now-b.started)/680));
    }
    b.effect='';b.value.reaction=b.velocity.reaction=b.fold=0;
  }
  const d=+radius.value,gap=+$('gap').value,scale=Math.sqrt(d/6);
  const group=d<=6?d:6*(d/6)**.4;
  const g=b.goal;
  g.ban=+(kind==='forbidden');
  b.copyDrag=kind==='dragCopy'||!!g.ban&&b.copyDrag;
  g.reaction=+(kind==='grab'||kind==='dragCopy'||effects.includes(kind));
  b.nextEffect=kind==='working'?'busy':g.reaction?kind:'';
  if(b.nextEffect==='busy')g.background=g.orbitShift=+(kind==='working');
  const caret=kind==='text';
  g.tail=+(kind==='dot'||kind==='link'||b.nextEffect==='busy');
  g.gap=gap;
  g.flow=+(kind==='flow');
  g.ink=+(kind==='link'||kind==='longPress'&&b===cursorBody&&held?.kind==='link');
  g.typing=+(kind==='typing');
  const resizing=kind==='resize'||kind==='resizeEdge',pair=resizing||kind==='slider',cluster=kind==='move'||kind==='hold';
  g.diameter=g.ink?d*+$('hoverSize').value/100:caret?5*scale:pair||cluster?group:d;
  g.bar=caret?6.8*scale:0;
  let axis=kind==='resize'?(b===sample?Math.PI/4:angle):0;
  if(b===sample&&b.resizeAt!=null){
    const stage=(now-b.resizeAt)/clamp(+duration.value*.86,390,780);
    if(kind!=='resize'||demoTimer||reduce.matches||stage>=3)b.resizeAt=null;
    else axis=stage<1?0:stage<2?Math.PI/4:Math.PI/2;
  }
  const keepAxis=b.resizing&&b.value.axis>0&&(g.tail||g.ban||resizing&&Math.abs(Math.sin(axis-g.angle))<1e-8);
  b.resizing=resizing||keepAxis;
  if(!keepAxis)g.angle=pair&&(b.value.axis>0||b.value.cross>0)?axis+Math.round((b.value.angle-axis)/Math.PI)*Math.PI:axis;
  if(b.value.cross>0&&g.tail||b.value.axis>0&&!b.resizing&&(g.tail||g.ban))g.angle=b.value.angle;
  if(cluster&&(b.value.axis>0||b.value.cross>0))g.angle=Math.round(b.value.angle*2/Math.PI)*Math.PI/2;
  if(caret&&b.value.axis>0)g.angle=Math.PI/2+Math.round(b.value.angle/Math.PI-.5)*Math.PI;
  g.axis=pair?(group+gap)/2:0;
  g.cross=cluster?(group+gap*.36)/Math.SQRT2*(kind==='hold'?1.12:1):0;
  g.grip=+(kind==='hold');
  const direction=b===sample&&!wheelMode?1:wheelSign;
  g.scrollX=kind==='scrollX'?direction:0;
  g.scrollY=kind==='scrollY'?direction:0;
  if(b===cursorBody&&pan?.speed){
    const length=.72+.5*clamp(pan.speed/930);
    g.scrollX=pan.ux*length;g.scrollY=pan.uy*length;
  }else if(b===sample&&previewMode==='pan'&&kind==='scrollY'){
    const turn=Math.PI/2*smooth(clamp((now-demoStart-970)/590));
    g.scrollX=Math.sin(turn);g.scrollY=Math.cos(turn);
  }
  const heading=pair?g.angle:kind==='scrollY'||caret||kind==='paste'?Math.PI/2:
    kind==='flow'?-Math.PI/4:0;
  g.heading=heading+Math.round((b.value.heading-heading)/Math.PI)*Math.PI;
  if((g.scrollX||g.scrollY)&&b.value.axis)g.angle=b.value.angle;
}
// Exact damped spring, preserving velocity on re-target even at low frame rates.
function springStep(dt,frequency,damping){
  const decay=frequency*damping,k=frequency*Math.sqrt(1-damping*damping);
  const a=Math.exp(-decay*dt),s=k<.0001?dt:Math.sin(k*dt)/k,c=Math.cos(k*dt);
  return [a*(c+decay*s),a*s,-a*s*frequency*frequency,a*(c-decay*s),dt*frequency];
}
function gripSpring(dt,pickup){
  return springStep(dt,pickup?40:15,1-.45*Math.sqrt(+spring.value*.01));
}
function integrate(v,velocity,goal,key,step){
  const delta=v[key]-goal[key],u=velocity[key];
  if(!step||Math.abs(delta)<.0008&&Math.abs(u)<.012){
    v[key]=goal[key];velocity[key]=0;return false;
  }
  v[key]=goal[key]+delta*step[0]+u*step[1];
  velocity[key]=delta*step[2]+u*step[3];return true;
}
function geometryKind(p){
  if(p.reaction>0)return 'reaction';
  if(p.bar>0)return 'text';
  if(p.typing>0)return 'typing';
  if(p.scrollX||p.scrollY)return 'wheel';
  if(p.cross>0)return 'cluster';
  if(p.axis>0)return 'pair';
  if(p.flow>0)return 'flow';
  return '';
}
function orientWheel(b){
  const p=b.value;
  const clip=b.clipboard&&p.reaction>0;
  const zoom=p.reaction&&(isZoomTool(b.effect)||isLens(b.effect));
  if((!p.bar&&!p.axis&&b.effect!=='copy'&&!clip&&!zoom&&!p.typing)||(!p.scrollX&&!p.scrollY)){
    p.wheelSide=p.wheelTurn=0;
    return;
  }
  const delta=Math.atan2(p.scrollY,p.scrollX)-(zoom||p.typing&&!p.bar?0:clip?Math.PI/2+p.angle:p.bar?Math.PI/2:p.angle);
  p.wheelTurn=!p.wheelSide&&Math.abs(delta)<=Math.PI/2?delta
    :delta+Math.round(((p.wheelTurn||0)-delta)/Math.PI)*Math.PI;
  p.wheelSide=Math.cos(delta-p.wheelTurn)<0?-1:1;
}
function foldRadius(t,slope){
  return (1-t)*(1+t*(1-t)*(1+slope));
}
function stepBody(b,step,wheel){
  const v=b.value,g=b.goal,u=b.velocity;
  if(b.handoff)advanceHandoff(b,step);
  const approach=b===cursorBody?motion.travel:b===sample&&study?study.motion.travel:0;
  const rate=6800/+duration.value,pace=smooth(approach);
  if(step&&g.typing&&!b.handoff&&clipboardActions.includes(b.requested)){
    const stem=6.8*Math.sqrt(+radius.value/6),finish=Math.min(v.bar/stem,step[4]/rate/.21);
    v.bar-=stem*finish;v.typing=Math.min(1,v.typing+finish);
    if(v.bar<=.1){v.bar=u.bar=0;aim(b,b.requested)}
  }
  const rigid=b.resizing?1:0;
  b.rigidity=!step||!v.axis&&!v.cross?rigid:rigid+((b.rigidity||0)-rigid)*Math.exp(-step[4]/rate/.037);
  integrate(v,u,g,'ink',step&&springStep(step[4]/rate,28*(1+pace),1));
  if(v.ink>1||v.ink<0){v.ink=clamp(v.ink);u.ink=0}
  if(step&&v.ban>=.95&&!v.reaction&&b.nextEffect==='grab'){
    b.effect=b.nextEffect;v.reaction=1;u.reaction=0;
  }
  if(step&&(b.clipboard||b.effect==='paste')&&v.typing>0&&v.reaction>0&&!g.reaction&&!g.typing&&!v.bar&&!v.axis&&!v.scrollX&&!v.scrollY){
    const sum=v.reaction+v.typing,keys=v.reaction<.44&&v.typing>.45*sum;
    const amount=keys?Math.min(v.reaction,step[4]/rate*7):-Math.min(v.typing,step[4]/rate*7);
    v.reaction-=amount;v.typing+=amount;
    if(v.typing>0&&v.reaction>0)return true;
    if(keys){v.typing=clamp(sum);u.typing+=u.reaction;u.reaction=0}
    else{v.reaction=clamp(sum);u.reaction+=u.typing;u.typing=0}
  }
  const from=geometryKind(v),to=geometryKind(g);
  const shape=to==='reaction'?b.nextEffect:!to&&g.ink?'link':to;
  if(b.lastShape!==shape||b.resizing&&b.lastAngle!==g.angle){
    const now=bodyClock(b);
    b.cadence=!step||b.lastShape==null?0:smooth(clamp(1-(now-b.switchAt)/235));
    b.switchAt=now;b.lastShape=shape;b.lastAngle=g.angle;b.arrival=approach;
    if(step&&shape==='link'&&v.tail>0&&!(b===cursorBody&&down)&&+$('dotDeform').value&&g.diameter>v.diameter)
      u.diameter+=+radius.value*3.6*Math.sqrt(+spring.value*.01)*b.arrival*(1-b.cadence);
  }
  if(step&&b===cursorBody&&from!=='wheel'&&!v.reaction&&!v.typing&&v.tail>0&&(g.reaction&&!g.tail||g.typing)){
    const length=Math.hypot(trail[2].x-point.x,trail[2].y-point.y);
    const key=motionKey(b.nextEffect),aeTool=key!=='aeHand'&&key?.startsWith('ae');
    const retract=isZoomTool(b.nextEffect) ? .022 : aeTool ? .032 : Math.min(.12,.055+.002*length);
    u.tail=0;v.tail=clamp(v.tail-step[4]/rate/retract);
    if(length*smooth(v.tail)>.15)return true;
    v.tail=0;
  }
  const switched=
    (from==='typing'&&b.typing!==typingChoice)||(from==='reaction'&&(b.effect!==b.nextEffect||b.replay));
  if(step&&(b.nextEffect==='middle'||b.nextEffect==='pan'||
    to==='wheel'&&from==='reaction'&&(b.effect==='pan'||b.effect==='middle'))){
    const closing=from&&(from!==to||switched);
    step=springStep(step[4]*+duration.value/6800,closing?(b.effect==='pan'||b.effect==='middle'?26:17):46,.71);
  }
  const clip=clipboardActions.includes(b.nextEffect);
  if(!step||!v.reaction)b.clipboard=false;
  if(!b.clipboard){
    b.pasteFromCut=false;
    v.caretPaste=v.pickup=u.pickup=v.relay=u.relay=0;
    v.gather=u.gather=v.landing=u.landing=0;
  }
  const parting=v.axis>0&&v.bar>0;
  if(to==='typing'&&b.clipboard&&(v.caretPaste===1&&b.effect==='paste'||
      !v.typing&&v.reaction<=.3&&v.bar>3.4*Math.sqrt(+radius.value/6))){
    v.reaction=Math.max(0,clamp(v.reaction)-step[4]/rate/.108);
    u.reaction=0;
    return true;
  }
  const fromKeys=(from==='typing'||from==='text'&&b===cursorBody&&typingShortcut)&&b.nextEffect!=='paste';
  const selection=b===cursorBody&&outgoing.get('selectAll');
  const selected=step&&b.nextEffect==='paste'&&selection?.paste;
  if(selected)b.clipboard=true;
  else if(step&&clip&&(fromKeys||from==='text'&&!v.typing)&&!parting&&!v.scrollX&&!v.scrollY){
    b.clipboard=true;
    if(b.nextEffect==='paste')v.caretPaste=1;
  }
  const unroll=to==='typing'&&from==='reaction'&&(b.clipboard||b.effect==='paste');
  let lettering=unroll||b.clipboard&&(clip||to==='text'||to==='wheel');
  if(b.clipboard&&!clip&&to!=='pair')g.angle=unroll?Math.PI/2:v.angle;
  if(lettering&&clip){
    if(v.reaction>.8&&(b.replay||b.effect!==b.nextEffect))u.reaction=b.replay?-4:-1.6;
    if(b.effect!==b.nextEffect||b.replay){
      b.pasteFromCut=b.effect==='cut'&&b.nextEffect==='paste';
      b.started=bodyClock(b);
    }
    b.effect=b.nextEffect;b.replay=false;
    g.angle=b.effect==='copy'?Math.PI/2:b.effect==='cut'?Math.PI/4:0;
    if(selected)g.angle=Math.PI*.5*(1-smooth(clamp((bodyClock(b)-b.started-32)/109)));
    if(v.reaction<=0){v.angle=g.angle;u.angle=0}
  }
  const sourcePair=from==='pair'||from==='reaction'&&(b.effect==='copy'||b.clipboard);
  const targetPair=to==='pair'||to==='reaction'&&b.nextEffect==='copy';
  const wheelKeys=!b.navigation?.foldText&&!v.bar&&!v.reaction&&!v.axis&&(v.typing||g.typing)&&(v.scrollX||v.scrollY||to==='wheel')&&(to==='wheel'||to==='typing');
  const sweep=wheelKeys||(sourcePair||from==='text'&&!parting&&!v.typing)&&to==='wheel'||from==='wheel'&&(targetPair||to==='text'&&!v.axis);
  const gripEdit=step&&!parting&&!v.typing&&!v.scrollX&&!v.scrollY&&(to==='text'&&from==='reaction'&&b.effect==='grab'||
    b.nextEffect==='grab'&&v.bar>0&&(from==='text'||b.effect===b.nextEffect));
  if(gripEdit&&from==='text')b.effect=b.nextEffect;
  const gripSign=step&&!v.axis&&(from==='cluster'&&b.nextEffect==='dragCopy'||from==='reaction'&&
    b.effect==='dragCopy'&&(to==='cluster'||v.cross&&b.nextEffect===b.effect));
  if(gripSign&&from==='cluster'){b.effect=b.nextEffect;b.started=bodyClock(b)}
  const writing=gripSign||gripEdit||!parting&&(from==='text'||from==='typing')&&(to==='text'||to==='typing')&&
    (from!==to||v.typing&&v.bar)&&!v.scrollX&&!v.scrollY&&!switched;
  if(writing||unroll||wheelKeys)b.typing=typingChoice;
  if(sweep&&targetPair){
    if(to==='reaction'&&b.effect!=='copy'){b.effect='copy';b.started=bodyClock(b)}
    if(!v.axis)v.angle=g.angle;
  }
  const wheelFlow=from==='wheel'&&to==='flow'||from==='flow'&&to==='wheel';
  const split=(from==='text'&&to==='pair'||from==='pair'&&to==='text')&&!v.typing&&!v.scrollX&&!v.scrollY&&!v.cross;
  if(split&&!v.axis){v.angle=Math.PI/2+Math.round(g.angle/Math.PI-.5)*Math.PI;u.angle=0}
  const fan=from==='pair'&&to==='cluster'||from==='cluster'&&to==='pair';
  if(step&&from&&to&&!sweep&&!wheelFlow&&!writing&&!lettering&&!split&&!fan&&(from!==to||switched)){
    // A half-open shape only has half the distance left to close on a retarget.
    const d=+radius.value,unit=Math.sqrt(d/6);
    if(!b.fold){
      const length=b===cursorBody&&v.tail?Math.hypot(trail[2].x-point.x,trail[2].y-point.y):0;
      const amount=Math.max(v.bar/(6.8*unit),v.typing,v.reaction,Math.hypot(v.scrollX,v.scrollY),v.flow,v.tail*clamp(length/d),
        v.axis/((v.diameter+v.gap)*.5),v.cross/((v.diameter+v.gap*.36)*Math.SQRT1_2));
      b.foldPeak=Math.max(v.blend,clamp(amount));
      b.foldLength=1.72*Math.sqrt(clamp(amount,.015,1));
      const norm=v.axis**2+v.cross**2+v.bar**2+d*d*(v.typing**2+v.reaction**2+v.scrollX**2+v.scrollY**2);
      const radial=v.axis*u.axis+v.cross*u.cross+v.bar*u.bar+
        d*d*(v.typing*u.typing+v.reaction*u.reaction+v.scrollX*u.scrollX+v.scrollY*u.scrollY);
      b.foldSlope=clamp(radial/Math.max(.01,norm)*b.foldLength/rate,-1.7,.74);
    }
    const next=clamp(b.fold+step[4]/b.foldLength);
    const k=foldRadius(next,b.foldSlope)/foldRadius(b.fold,b.foldSlope);
    const pace=next>=1||!step[4]?0:Math.max(-.6*step[4],(k-1)/k)/(step[4]/rate);
    for(const key of ['bar','axis','cross','grip','scrollX','scrollY','flow','typing','reaction','tail']){
      v[key]*=k;u[key]=v[key]*pace;
    }
    if(next<1){
      integrate(v,u,{diameter:Math.max(d,7.15*unit)},'diameter',step);
      integrate(v,u,g,'heading',step);
      v.blend=b.foldPeak-(b.foldPeak-v.blend)*k;u.blend=0;
      b.fold=next;
      return true;
    }
    v.angle=u.angle=b.fold=0;
    if(!['grab','dragCopy'].includes(b.nextEffect)){
      const carry=Math.min(16,rate)*.64*Math.sqrt(+spring.value*.01*b.foldPeak);
      for(const key of ['bar','axis','cross','scrollX','scrollY','typing','reaction'])u[key]=carry*g[key];
    }
  }
  b.fold=0;
  if(!geometryKind(v)||!step){
    b.clipboard=!!selected||b.nextEffect==='cut'||b.nextEffect==='copy';
    if(b.clipboard&&!selected){g.angle=b.nextEffect==='copy'?Math.PI/2:Math.PI/4;lettering=!!step}
    b.typing=typingChoice;
    if(b.effect!==b.nextEffect||b.replay)b.started=bodyClock(b);
    b.replay=false;
    if(b.nextEffect==='busy'&&b.effect!=='busy'){v.background=v.orbitShift=g.background;u.background=u.orbitShift=0}
    b.effect=b.nextEffect;
    v.angle=g.angle;u.angle=0;
  }
  let active=v.ink!==g.ink;
  const writingMotion=g.typing||v.typing&&(writing||!to);
  let pen=step&&b.effect==='busy'?springStep(step[4]/rate,clamp(10500/+duration.value,14,26),1):
    gripEdit?springStep(step[4]/rate,clamp(9300/+duration.value,14,23),.82):
    lettering?springStep(step[4]/rate,clamp(7900/+duration.value,12.5,17),.82):
    step&&writingMotion?springStep(step[4]/rate,5100/+duration.value,.86):step;
  if(step&&!v.reaction&&!g.reaction&&!writingMotion&&from!=='wheel'&&to!=='wheel'&&!sweep&&!lettering){
    const fast=Math.max(pace,smooth(b.arrival)),swing=4*b.arrival*(1-b.arrival);
    const response=(.78+.51*swing-.54*fast)*(1-.56*b.cadence);
    pen=springStep(step[4]/rate,rate*(1+1.12*fast+.24*swing+.14*b.cadence),
      1-Math.min(.74,.69*(+spring.value*.01)**.55*response));
  }
  const pickup=!!g.grip,weighted=step&&$('weightOn').checked&&+$('otherDeform').value;
  const dropping=g.tail&&!g.ink&&!g.reaction;
  if(step&&(v.ban||g.ban)&&(v.bar||g.bar))
    pen=springStep(step[4]/rate,clamp(9400/+duration.value,17,28),1-.39*Math.sqrt(+spring.value*.01));
  if(weighted&&(pickup&&g.cross||v.cross&&v.grip&&dropping))
    pen=gripSpring(step[4]/rate,pickup);
  if(gripSign)pen=springStep(step[4]/rate,clamp(9200/+duration.value,16,28),1-.26*Math.sqrt(+spring.value*.01));
  if(weighted&&b.carrying&&dropping){
    const release=10+4*approach;
    u.cross=release*v.cross;
    u.grip=release*v.grip;
  }
  if(step&&b===cursorBody&&shortcutOn&&shortcutOn!=='saveOn'&&(bodyClock(b)<shortcutAt||v.typing>0&&!b.clipboard))
    pen=springStep(step[4]/rate,40,.75);
  if(selected||step&&(selection||b.leavingSelection)&&(b.nextEffect==='copy'||b.nextEffect==='cut'))
    pen=springStep(step[4]/rate,37,.84);
  if(from!=='wheel'||!g.tail)b.wheelCatch=false;
  const returning=from==='wheel'&&(g.tail||g.flow)&&!g.reaction;
  const releaseRate=clamp(rate*1.35,13,21)+8*(b===cursorBody?motion.gain:clamp(v.flow));
  const flex=Math.sqrt(+spring.value*.01);
  const settle=step&&returning?springStep(step[4]/rate,b.wheelCatch?29:releaseRate,b.wheelCatch?.85:1-.3*flex):wheel;
  if(returning||v.wheelSquash||u.wheelSquash){
    const land=step&&+$('otherDeform').value?springStep(step[4]/rate,1.26*releaseRate,.68-.32*flex):null;
    const squeeze=land&&returning&&!b.wheelCatch&&!(b===cursorBody&&down)?
      (Math.max(0,-v.scrollY*u.scrollY)-Math.max(0,-v.scrollX*u.scrollX))*1.55*flex/releaseRate:0;
    active=integrate(v,u,{wheelSquash:clamp(squeeze,-.36,.36)},'wheelSquash',land)||active;
  }
  const scroll=step&&to==='wheel'?springStep(step[4]/rate,clamp(rate*1.48,13,23),1-.31*Math.sqrt(+spring.value/100)):settle;
  if(step&&(from==='wheel'||sweep)&&to==='wheel'&&(!g.scrollX||!g.scrollY)&&v.scrollX*g.scrollX+v.scrollY*g.scrollY<-.02){
    v.scrollX=-v.scrollX;v.scrollY=-v.scrollY;u.scrollX=-u.scrollX;u.scrollY=-u.scrollY;
    v.reverse=1-v.reverse;u.reverse=-u.reverse;
  }
  const age=bodyClock(b)-b.started;
  const direct=v.caretPaste===1&&b.effect==='paste'&&(clip||to==='text');
  if(direct){
    const scale=Math.sqrt(+radius.value/6);
    g.bar=6.8*scale;g.diameter=5*scale;
  }else if(v.caretPaste)v.caretPaste=Math.max(0,v.caretPaste-step[4]/rate/.14);
  const relay=!!step&&b.clipboard&&b.effect==='paste'&&!direct&&!unroll;
  const copying=b.clipboard&&b.effect==='copy'&&!unroll;
  const shear=step&&b.effect==='cut'&&clip&&v.typing>0?flex*smooth(clamp(v.reaction/.62))*smooth(clamp(v.typing/.38)):0;
  if(shear)g.angle-=.44*shear;
  if(copying||relay||shear||v.gather||v.landing){
    const reach=smooth(clamp((age-32)/93))*(1-smooth(clamp((age-125)/124)));
    g.gather=copying?smooth(clamp((age-204)/416))-.21*flex*reach:
      relay?.24*smooth(clamp((age-204)/172))-(b.pasteFromCut?.28:.14)*flex*reach:-.44*shear;
    const contact=age-(copying?453:365);
    g.landing=copying||relay?flex*smooth(clamp(contact/92))*(1-smooth(clamp((contact-92)/76))):0;
  }else g.gather=g.landing=0;
  g.pickup=direct?+(age>=155):+(relay&&clip);
  g.relay=+(relay&&age>=30);
  for(const key in g){
    if(key==='ink'||key==='wheelSquash')continue;
    if(key==='orbitShift'){
      if(b.effect==='busy'&&(v[key]!==g[key]||u[key]))
        active=integrate(v,u,g,key,step&&springStep(step[4]/rate,clamp(8800/+duration.value,14,24),1-.63*flex))||active;
      continue;
    }
    if(key==='ban'){
      if(v.ban||g.ban){
        const bounce=Math.sqrt(+spring.value*.01);
        const pace=b.copyDrag?clamp(9800/+duration.value,12,26):g.ban?24:32;
        const damping=b.copyDrag?1-.05*bounce:g.ban?1-.36*bounce:.82;
        active=integrate(v,u,g,key,step&&springStep(step[4]/rate,pace,damping))||active;
        if(!g.ban&&v.ban<=0)v.ban=u.ban=0;
      }
      continue;
    }
    if(key==='angle'&&step&&b.resizing&&from==='pair'){
      const turn=springStep(step[4]/rate,clamp(rate*1.95,16,35),1-.41*Math.sqrt(+spring.value/100)*(1-.6*b.cadence));
      active=integrate(v,u,g,key,turn)||active;
      continue;
    }
    if(key==='gather'||key==='landing'){
      if(v[key]||g[key]||u[key]){
        const dt=step?step[4]/rate:0;
        const response=key==='gather'?springStep(dt,27,1-.56*flex):springStep(dt,32,1-.87*flex);
        active=integrate(v,u,g,key,step&&response)||active;
      }
      continue;
    }
    if(step&&(key==='angle'&&(relay||b.effect==='cut')&&clip||key==='pickup'&&(direct||relay||v.pickup)||key==='relay'&&(relay||v.relay))){
      const dt=step[4]/rate;
      const move=key==='angle'?(relay?springStep(dt,17.5,b.pasteFromCut?Math.max(.5,1-.75*flex):1-.58*flex):springStep(dt,22,1-.62*flex)):
        key==='relay'?springStep(dt,21,.8):direct?springStep(dt,17,1-.48*flex):relay&&to==='text'?pen:springStep(dt,22,.77);
      active=integrate(v,u,g,key,move)||active;
      continue;
    }
    if(key==='rush'){
      if(v.rush||g.rush)active=integrate(v,u,g,key,step&&springStep(step[4]/rate,24,1))||active;
      continue;
    }
    if(key==='heft'){
      if(!weighted||(!g.cross&&!dropping&&!v.cross))v.heft=u.heft=0;
      else if(pickup!==!!b.carrying||v.heft||u.heft){
        if(pickup!==!!b.carrying)u.heft=pickup?-15:5+2*approach;
        active=integrate(v,u,g,key,weightSpring(step[4]/rate))||active;
      }
      b.carrying=pickup&&!!weighted;
      continue;
    }
    if(step&&key==='reaction'&&b.effect==='busy'&&!g.reaction){
      active=integrate(v,u,g,key,springStep(step[4]/rate,clamp(5700/+duration.value,11.5,17),.84))||active;
      if(v.reaction<=0)v.reaction=u.reaction=0;
      continue;
    }
    if(direct&&!clip&&key==='reaction'){
      v.reaction=Math.max(0,clamp(v.reaction)-step[4]/rate/clamp(duration.value*.0007,.34,.44));
      u.reaction=0;active=active||v.reaction>0;continue;
    }
    if(step&&!gripEdit&&!gripSign&&key==='reaction'&&(b.effect==='grab'||b.effect==='dragCopy')){
      const copy=b.effect==='dragCopy';
      const travel=step[4]/rate*1000/(g.reaction?revealTime(copy?'prCursorID-5':null):clamp(+duration.value*.63,260,590)/(copy?1.22:1));
      v.reaction=clamp(v.reaction+clamp(g.reaction-v.reaction,-travel,travel));
      u.reaction=0;active=active||v.reaction!==g.reaction;continue;
    }
    const prior=v[key];
    const axis=key.startsWith('scroll')&&!sweep&&!v.bar&&!v.axis;
    let response=key==='reverse'||key==='tail'?wheel:axis?scroll:pen;
    if(key==='diameter'&&pen&&pen[4]>0){
      const dt=step[4]/rate;
      if(v.diameter>1.5*g.diameter||-u.diameter*dt>.45*g.diameter*pen[4])
        response=springStep(dt,Math.max(pen[4]/dt,-u.diameter/Math.max(v.diameter,g.diameter)),.84);
    }
    active=integrate(v,u,g,key,response)||active;
    if(!g[key]&&key!=='angle'&&prior*v[key]<=0)v[key]=u[key]=0;
  }
  if(g.tail&&(v.reaction>0&&b.effect!=='busy'||v.typing>0||b.handoff?.path==='dot'))v.tail=u.tail=0;
  return active||!!b.handoff;
}
const stamp=document.createElement('canvas'),detail=document.createElement('canvas');
const brush=stamp.getContext('2d'),fine=detail.getContext('2d');
let pixels=brush.createImageData(256,256),finePixels,previewKey='';
stamp.width=stamp.height=256;
let normalRGB,activeRGB,outline='auto',borderColor,borderRGB,opposing;
function cursorTint(ink=0,ease=true){
  const t=ease?smooth(clamp(ink)):clamp(ink);
  const rgb=t===0?normalRGB:t===1?activeRGB:normalRGB.map((v,k)=>Math.round(lerp(v,activeRGB[k],t)));
  return {t,rgb,border:borderColor,fill:t===0?color:t===1?accent:'rgb('+rgb.join(',')+')'};
}
function washSlope(t,r){
  return opposing&&+$('edge').value&&t>0&&t<1?4*t*(1-t)/Math.max(.75,r-.75):0;
}
function washFill(c,tone,r,y=0){
  const slope=washSlope(tone.t,r);
  if(!slope)return tone.fill;
  const wash=c.createLinearGradient(0,y+tone.t/slope,0,y-(1-tone.t)/slope);
  wash.addColorStop(0,color);wash.addColorStop(1,accent);
  return wash;
}
function join(a,b,k){
  if(k<=0)return Math.min(a,b);
  const overlap=Math.max(k-Math.abs(a-b),0);
  return Math.min(a,b)-.25*overlap*overlap/k;
}
function scrollSpan(d){
  return 12.4*(d/6)**.55*+$('scrollSize').value/100;
}
function inkTile(ctx,w,h){
  let image=ctx===fine?finePixels:pixels;
  if(!image||w+4>image.width||h+4>image.height){
    const surface=ctx.canvas;
    surface.width=Math.max(surface.width,Math.ceil((w+4)/128)*128);
    surface.height=Math.max(surface.height,Math.ceil((h+4)/128)*128);
    image=ctx.createImageData(surface.width,surface.height);
    if(ctx===fine)finePixels=image;else pixels=image;
  }
  return image;
}
function stampTile(c,ctx,image,w,h,startX,startY,unit){
  // Resampling can read neighbours left by a larger stamp.
  ctx.clearRect(w,0,4,h+4);ctx.clearRect(0,h,w,4);
  ctx.putImageData(image,0,0,0,0,w,h);
  c.imageSmoothingQuality=ctx===fine?'low':'high';
  c.drawImage(ctx.canvas,0,0,w,h,-startX/unit,-startY/unit,w/unit,h/unit);
}
// Both pairs meet the original pose before the pan and typing handoffs start.
function followPair(t){return .2+.8*smooth(clamp(t/.74))}
// The same ink stretches into a line or splits into pairs. Only the small cursor tile is sampled.
function paint(c,p,resolution,cap,press,tone){
  const grip=clamp(p.grip);
  const pinch=p.pinch||0;
  const r=Math.max(1,cap.diameter*.5)*(1+.14*pinch);
  const extent=Math.max(0,p.bar)/(6.8*Math.sqrt((p.previewSize||+radius.value)/6));
  const stem=Math.max(0,p.bar)*(1-.26*pinch)/(1+cap.length**2/(2.25*r*r));
  const clip=p.clip||0;
  const axis=Math.max(0,p.axis),cross=Math.max(0,p.cross),span=axis+cross;
  const tiltAxis=pairAngle(p,axis,stem);
  const cos=Math.cos(tiltAxis),sin=Math.sin(tiltAxis);
  const heft=cross&&p.heft?p.heft*Math.min(1,+$('otherDeform').value*.01):0;
  const xx=1+(p.xx||0)-.44*heft,xy=p.xy||0,yy=1+(p.yy||0)+heft;
  const hx=span*(xx*cos+xy*sin),hy=span*(yy*sin+xy*cos);
  const fan=cross&&axis?axis/span:0;
  const second=cross?cross*followPair(span*Math.SQRT2/(2*r+.36*p.gap)):0;
  const vx=second*(xy*cos-xx*sin)+fan*hx,vy=second*(yy*cos-xy*sin)+fan*hy;
  const xSpan=Math.max(Math.hypot(hx,hy),Math.hypot(vx,vy));
  const parting=stem>0&&xSpan>.001&&!cross&&!p.reaction&&!p.typing;
  const travel=Math.hypot(p.scrollX,p.scrollY),scrolling=travel>.001;
  let ux=p.scrollX/(travel||1),uy=p.scrollY/(travel||1);
  const rush=p.rush||0;
  const depth=clamp(travel);
  let length=scrolling?scrollSpan(2*r)*travel*(.86+.34*rush):0;
  const keyFlow=p.glyphs&&!p.nav&&p.typing&&scrolling&&!stem?travel/(travel+p.typing):0;
  if(keyFlow){
    const roll=p.wheelTurn*lerp(keyFlow,smooth(keyFlow),.38),a=p.glyphs[0],b=p.glyphs[2];
    ux=p.wheelSide*Math.cos(roll);uy=p.wheelSide*Math.sin(roll);
    length=lerp(Math.hypot(b.x-a.x,b.y-a.y),length,smooth(clamp((keyFlow-.34)/.66)));
  }
  const pair=scrolling&&xSpan>.001&&!cross;
  // The caret and the wheel share the same centreline. Only the ends change.
  const writing=scrolling&&(stem>0||clip||p.glyphs&&p.nav&&!p.typing);
  const axial=clip?smooth(clamp(Math.max(p.caretPaste||0,p.relay))):0,pickup=clip?clamp(1.12*p.pickup):0;
  const closure=clamp(p.gather||0,-.32,1);
  const separate=(lerp(clip*(r+p.gap*.5),pickup*(r+Math.max(1.5,p.gap*.5)),axial)+
    (p.relay>0?.21*r*Math.sqrt(+spring.value*.01)*Math.sin(Math.PI*clamp(p.relay))*clip:0))*(1-closure);
  const bar=(stem*(1-smooth(clamp(clip/.78))*(1-clamp(p.relay||0)))+
    (writing?length*.5:p.glyphs&&(p.bar||p.nav&&p.ny>.001)?p.typing*6.8*Math.sqrt(+radius.value/6):0))*(1-(p.nav||0))+(writing?.5*length*(p.nav||0):0);
  const beadY=separate+(writing?length*.5:0),shift=separate*axial*(1-.53*smooth(clamp(p.relay||0))*pickup);
  const beadTint=lerp(1,smooth(clamp(pickup*2)),axial)*(1-smooth(clamp((closure-.23)/.77)));
  let weld=0;
  if(p.pairKeys){
    const flex=Math.sqrt(+spring.value*.01);
    for(const [i,dot] of p.keys.entries()){
      let k=smooth(clamp(p.reaction/.78));
      const lifted=i===2&&!clip;
      if(lifted){
        dot.x*=Math.cos(k*Math.PI*.5);
        dot.y=dot.y*(1-k)-p.lift*Math.sin(k*Math.PI*.5);
      }else{
        const reach=shift+(i===2?separate:-separate);
        let bow=0;
        if(clip){
          k=smooth(clamp((p.reaction-(i===1?.17:0))/(i===2?.82:i===1?.63:.86)));
          bow=4*k*(1-k)*r;
          if(i===0)weld=bow*.62;
        }
        dot.x=lerp(dot.x,reach*sin,k)+bow*(i===2?.48:i===1?.15:-.32)*flex;
        dot.y=lerp(dot.y,-reach*cos,k)+bow*(i===2?-.57:i===1?-.22:.50)*(.52+.48*flex);
      }
      dot.h*=1-k;
      dot.size=lerp(dot.size,lifted?p.bead:r,k);
      dot.tint=lerp(dot.tint,lifted?p.dye:i===2?beadTint:0,k);
    }
  }
  let waist=clip?Math.min(beadY,p.clipGlue*8*(1-axial*pickup)+r*axial*4*pickup*(1-pickup)):0;
  if(clip&&!writing&&!p.caretPaste)waist=Math.max(waist,beadY*(1-smooth(clamp((beadY/r-.72)/.57))));
  const direct=clip&&p.caretPaste?smooth(p.caretPaste):0;
  const shaftLength=stem*(1-(p.nav||0));
  const slide=direct?p.pickup*(.56+.44*p.pickup):0;
  const landed=direct?smooth(clamp((slide-.84)/.16)):0;
  const charge=direct?smooth(clamp(clip/(.8+.2*landed))):0;
  const unwind=landed*(1-charge),cushion=1.6*r*unwind*charge*charge,relief=charge*(1-.5*unwind);
  const lift=charge*(1-smooth(clamp(slide/.83)));
  const landing=-shaftLength-1.6*r*lift+1.87*shaftLength*slide+cushion;
  const bandY=lerp(landing,-1.11*(stem+r),unwind),bandWidth=lerp(1.46*r,stem+r,unwind*(1+.5*charge));
  const dropY=lerp(landing,bandY,.78);
  const top=-shaftLength+1.24*r*lift,bottom=shaftLength*(1-.09*lift)+cushion;
  const tilt=clip&&writing?p.angle*(extent+clip)/(extent+clip+travel):p.angle;
  const stemCos=tilt===p.angle?cos:Math.cos(tilt),stemSin=tilt===p.angle?sin:Math.sin(tilt);
  const sideSign=p.wheelSide||1,rawX=p.rawX??p.scrollX,rawY=p.rawY??p.scrollY;
  const turn=(p.wheelTurn||0)+Math.atan2(uy*rawX-ux*rawY,ux*rawX+uy*rawY);
  const fraction=writing?travel/(travel+extent*(1-(p.nav||0))+clip):0;
  const bearing=writing&&!p.wheelSide?Math.atan2(-ux,uy):writing&&p.glyphs?turn-(p.wheelTurn||0)*(1-fraction):turn*fraction;
  const retire=writing&&p.glyphs?p.retire*(1-smooth(clamp(depth/.52))):p.retire;
  let turnCos=Math.cos(bearing),turnSin=Math.sin(bearing);
  if(writing){ux=0;uy=sideSign}
  const progress=pair?travel/(travel+xSpan/(r+p.gap*.5)):0;
  if(pair){
    // Rotate the two centres by the shortest arc as the wheel fills the gap.
    const angle=p.angle+turn*progress;
    ux=sideSign*Math.cos(angle);uy=sideSign*Math.sin(angle);
  }
  const splitShare=pair?smooth(clamp(xSpan/(.74*r))):0;
  const gather=scrolling&&!clip?smooth(clamp(p.tail))*(1-depth)*(1-splitShare)*(writing?1-smooth(clamp(stem/r)):1)*(1-smooth(clamp((p.nav||0)/.5))):0;
  const direction=1-2*clamp(p.reverse||0);
  const dye=p.reverseSpeed?direction+.38*Math.tanh(p.reverseSpeed)*(1-direction*direction):direction;
  const dyePeak=.5+.5*dye;
  let steer=0;
  if(scrolling&&cap.length>.05&&!clip&&splitShare<1){
    const across=((uy*turnCos+ux*turnSin)*cap.x-(ux*turnCos-uy*turnSin)*cap.y)*cap.length/r;
    steer=1.28*Math.tanh(across*1.1*+$('otherDeform').value*.01)*direction*(1-smooth(clamp(stem/r)))*(1-splitShare);
    if(writing){turnCos=Math.cos(bearing+steer);turnSin=Math.sin(bearing+steer)}
    else{
      const cos=Math.cos(steer),sin=Math.sin(steer),tx=ux;
      ux=tx*cos-uy*sin;uy=tx*sin+uy*cos;
    }
  }
  const bias=direction*(.048+.105*steer*steer);
  const alignment=dye*dye,dyeFocus=1+.36*(1-alignment*alignment);
  const focus=p.focus||0,half=pair?xSpan:p.reach||0;
  const dash=scrolling?0:half,zoomTint=scrolling?0:focus;
  if(focus&&p.reach){
    const sign=p.wheelSide||(ux<0||!ux&&uy<0?-1:1);
    const angle=Math.atan2(sign*uy,sign*ux)*(1-focus*smooth(clamp(p.reach/(.42*r))));
    ux=sign*Math.cos(angle);uy=sign*Math.sin(angle);
  }
  const front=length*(1-focus)*(.5+bias)+half,back=length*(1-focus)*(.5-bias)+half;
  const rounding=smooth(clamp(gather*1.7))*smooth(clamp(Math.abs(p.wheelSquash||0)/.09))*(1-focus);
  const roundAxis=r/(r+.5*length*(1-focus));
  const split=pair?xSpan*(1-smooth(progress)):0;
  const neck=pair?r*Math.sin(Math.PI*clamp(split/(1.45*r))):0;
  const preview=c.canvas===zoom||c===previewLayer;
  const unit=Math.max(4,resolution*(preview?1.18:1.25));
  const inkRadius=r*(1+.26*depth);
  const dots=p.glyphs;
  const all=p.all||0,weight=p.handles??1,dot=+radius.value*.5;
  const pairExit=clip&&!p.caretPaste?smooth(clamp(p.reaction/.32)):0;
  const opening=p.pairHandles?pairExit*(1-smooth(clamp((all-.24)/.76))):0;
  const fold=pairExit*lerp(smooth(clamp((1-weight)/.9)),1,opening);
  let reveal=smooth(clamp(all/.58))*smooth(clamp(weight/lerp(.52,.26,pairExit)));
  const handle=lerp(.65*dot,r,fold),halfHeight=lerp(bar,1.08*dot,smooth(clamp(all)))*(1-fold)*(1-.66*(p.search||0));
  const bandHeight=.494*dot-r*smooth(clamp(fold/.9)),angle=(Math.PI*.5-p.angle)*fold;
  const spanX=lerp(all,1,opening)*(1.5*dot+.4*p.gap)*(1-.76*(p.search||0))*(1-.78*(1-weight)*(1-pairExit));
  const spread=lerp(spanX,separate,fold)*Math.cos(angle);
  const splitY=angle?lerp(spanX,separate,fold)*Math.sin(angle):0;
  const pivotX=sin*shift*fold,pivotY=cos*shift*fold;
  const rimJoin=p.keys&&p.search?.52*r*Math.sin(Math.PI*p.search):0;
  const spanWheel=Math.max(front,back);
  const ramp=Math.max(1.45*r*focus,front+back);
  const ex=Math.max(r+xSpan+(parting?bar:0),inkRadius+Math.abs(ux)*spanWheel,clip?r+Math.abs(sin)*stem:0,p.boundX||0,all?spread+handle:0,
    writing?inkRadius+Math.abs(turnSin)*(Math.max(bar,beadY+shift)+length*.02):0)+1;
  const ey=Math.max(r+xSpan+Math.max(bar,beadY+shift),inkRadius+Math.abs(uy)*spanWheel,p.boundY||0,all?halfHeight+handle:0,
    direct?Math.max(stem,Math.abs(dropY))+1.6*r:0)+1+.08*cap.length;
  const dx=cap.length*cap.x,dy=cap.length*cap.y;
  const junction=Math.min(r,length,1.35*Math.abs((ux*turnCos-uy*turnSin)*dy-(uy*turnCos+ux*turnSin)*dx));
  const path=[];
  let minX=Math.min(0,dx,p.offsetX||0),minY=Math.min(0,dy,-p.lift||0);
  let maxX=Math.max(0,dx,p.offsetX||0),maxY=Math.max(0,dy,-p.lift||0);
  if((!cap.bend||scrolling)&&cap.length>.05&&cap.weight){
    const {point,trail}=cap.track||desktop;
    let x=0,y=0;
    // Sample the preview parabola as a cubic so the wheel joins it only at the hotspot.
    const ax=cap.bend?(dx+cap.bend*dy)/3:(trail[0].x-point.x)*cap.weight;
    const ay=cap.bend?(dy-cap.bend*dx)/3:(trail[0].y-point.y)*cap.weight;
    const bx=cap.bend?ax+dx/3:(trail[1].x-point.x)*cap.weight;
    const by=cap.bend?ay+dy/3:(trail[1].y-point.y)*cap.weight;
    for(let i=1;i<=6;i++){
      const t=i/6,u=1-t,a=3*u*u*t,b=3*u*t*t;
      const endX=ax*a+bx*b+dx*t*t*t;
      const endY=ay*a+by*b+dy*t*t*t;
      const vx=endX-x,vy=endY-y;
      path.push({x,y,vx,vy,inv:1/(vx*vx+vy*vy||1)});x=endX;y=endY;
      minX=Math.min(minX,x);minY=Math.min(minY,y);maxX=Math.max(maxX,x);maxY=Math.max(maxY,y);
    }
  }
  const startX=Math.ceil((ex-minX)*unit),startY=Math.ceil((ey-minY)*unit);
  const w=startX+Math.ceil((ex+maxX)*unit),h=startY+Math.ceil((ey+maxY)*unit);
  const ctx=preview?fine:brush;
  // Pointer motion often changes only the transform of the high-resolution preview.
  if(preview){
    const key=[...Object.values(p),...Object.values(cap),resolution,press,color,accent,borderColor,opposing,tone.t,$('edge').value,radius.value].join('|');
    if(!p.history&&!cap.length&&key===previewKey){
      c.drawImage(detail,0,0,w,h,-startX/unit,-startY/unit,w/unit,h/unit);
      return;
    }
    previewKey=p.history||cap.length?'':key;
  }
  const image=inkTile(ctx,w,h);
  const baseEdge=lerp(Math.min(+$('edge').value,r*lerp(.46,.3,clamp(stem/r))),Math.min(+$('edge').value,.44*r),focus);
  let edge=lerp(baseEdge,Math.min(+$('edge').value,.41*handle),reveal);
  if(p.keys)edge=lerp(edge,Math.min(+$('edge').value,.46*p.keys[1].size),p.keyMix*(1-smooth(clamp(all))));
  if(p.search)edge=lerp(edge,Math.min(+$('edge').value,.42*.53*dot),p.search);
  const wash=washSlope(tone.t,r-edge),matrix=wash?c.getTransform():null;
  const slope=wash?wash/Math.hypot(matrix.b,matrix.d):0;
  const rgb=wash?normalRGB:tone.rgb;
  const fusion=Math.max(0,Math.sin(Math.PI*clamp(xSpan/(1.45*r))))*r;
  const two=xSpan>.001,four=cross>.001,ink=image.data,stride=image.width;
  const lensStem=p.search&&bar>0&&!two?smooth(clamp(p.search/.23))*smooth(clamp(bar/r))*
    (1-smooth(clamp(Math.max(reveal,p.keyMix||0,depth,clip,p.typing||0)))):0;
  const blend=clamp(p.blend),bx=Math.cos(p.heading),by=Math.sin(p.heading);
  const keyMix=p.pairKeys?p.keyMix*(1-reveal):p.keyMix;
  if(p.pairKeys&&reveal)reveal/=Math.max(reveal,1-keyMix);
  for(let j=0;j<h;j++){
    const py=(j+.5-startY)/unit;
    for(let i=0;i<w;i++){
      const px=(i+.5-startX)/unit;
      let s=path.length?0:clamp(px*cap.x+py*cap.y,0,cap.length),lift=0;
      if(!path.length&&cap.bend&&cap.length>.01){
        // Project onto the same curved path during a transition as in the resting preview.
        const slope=cap.bend*(1-2*s/cap.length);
        const error=px*cap.y-py*cap.x-cap.bend*s*(1-s/cap.length);
        s=clamp(s+error*slope/(1+slope*slope),0,cap.length);
        lift=cap.bend*s*(1-s/cap.length);
      }
      const x=writing?px*turnCos+py*turnSin:px-s*cap.x-lift*cap.y;
      const y=writing?py*turnCos-px*turnSin-sideSign*length*.02:py-s*cap.y+lift*cap.x;
      const stemX=clip?x*stemCos-y*stemSin:x,stemY=clip?x*stemSin+y*stemCos:y;
      const yy=Math.max(0,Math.abs(stemY)-bar);
      let d,tint=zoomTint;
      if(!two){
        d=dash?Math.sqrt(Math.max(0,Math.abs(stemX)-dash)**2+stemY*stemY):Math.sqrt(stemX*stemX+yy*yy);
      }
      else if(parting){
        tint=clamp(press)*smooth(clamp(axis/r));
        const along=Math.abs(x*cos+y*sin),side=x*sin-y*cos;
        d=Math.sqrt(side*side+(along-clamp(along,xSpan,xSpan+bar))**2);
        if(fusion>0)d=join(d,Math.sqrt(side*side+(along+xSpan)**2),fusion);
      }
      else{
        const sum=x*x+y*y+hx*hx+hy*hy,proj=2*Math.abs(x*hx+y*hy);
        d=Math.sqrt(Math.max(0,sum-proj));
        if(fusion>0)d=join(d,Math.sqrt(sum+proj),fusion);
        if(four){
          const other=Math.sqrt(Math.max(0,x*x+y*y+vx*vx+vy*vy-2*Math.abs(x*vx+y*vy)));
          tint=lerp(clamp(press)*smooth(clamp(axis/r)),grip*smooth(clamp(cross/r-.5))*smooth(clamp(.5+(d-other)/r)),smooth(clamp(cross/r)));
          d=join(d,other,Math.min(cross*1.3,Math.max(fusion,Math.min(axis,r)*.72)));
        }else tint=p.duplicate?p.duplicate*smooth(clamp(.5+x/r*.63)):clamp(press)*smooth(clamp(axis/r));
      }
      if(bar>0){
        const at=stemY/(bar+r);
        tint=lerp(tint,smooth(clamp(.34-at)),clamp(bar/r));
        if(p.history)tint=p.history(tint,at/.78);
      }
      if(clip){
        let offset=Math.abs(y+shift);
        if(offset<waist)offset=.5*(waist+offset*offset/waist);
        offset-=beadY;
        d=lerp(d,Math.sqrt(x*x+offset*offset),p.clipRhythm)-p.clipGlue;
        tint=lerp(tint,beadTint*smooth(clamp(.5-(y+shift)/r*.63)),p.clipRhythm);
        if(direct){
          const shaft=Math.sqrt(stemX**2+(stemY-clamp(stemY,top,bottom))**2)+.09*r*relief;
          const bead=Math.sqrt(stemX**2+(stemY-dropY)**2)-.24*r*relief;
          const pigment=smooth(clamp(1.45-Math.abs(stemY-bandY)/bandWidth));
          d=lerp(d,join(shaft,bead,.84*r*relief),direct);
          let base=smooth(clamp(.34-stemY/(shaftLength+r)));
          if(dots)base*=clamp(shaftLength/r);
          if(p.history)base=p.history(base,stemY/((shaftLength+r)*.78));
          tint=lerp(tint,lerp(base,pigment,charge+unwind*(1-unwind)),direct);
        }
      }
      if(dots){
        d+=retire;
        for(let n=0;n<3;n++){
          const dot=dots[n],a=px-dot.x,b=py-dot.y;
          if(dot.size<=0)continue;
          const h=clamp(a*p.nx+b*p.ny,-dot.h,dot.h);
          const other=Math.sqrt((a-h*p.nx)**2+(b-h*p.ny)**2)+r-dot.size;
          const weight=smooth(clamp(.5+(d-other)/r));
          tint=lerp(tint,dot.tint,weight*p.rhythm);
          d=join(d,other,p.glue);
        }
      }
      if(scrolling){
        // Sweep a variable-radius disk along the signed wheel axis.
        const along=x*ux+y*uy,side=x*uy-y*ux;
        const station=Math.abs(along)<split?(along<0?-split:split):clamp(along,-back,front);
        const position=(station+back)/Math.max(.00001,front+back);
        const f=.5+direction*(position-.5);
        const colorAt=focus?clamp(.5+(along+.5*(back-front))/ramp):position;
        const pigment=1-Math.abs(colorAt-dyePeak)*dyeFocus;
        const thickness=(.23+.03*rush)*smooth(clamp((f-.18)/.78))+.042*smooth(clamp(1-f/.4));
        const offset=lerp(along-station,along*roundAxis,rounding);
        let stroke=Math.sqrt(side*side+offset*offset)-r*depth*(1-focus)*thickness*(1-rounding);
        if(neck>0)stroke=join(stroke,Math.sqrt(side*side+(Math.abs(along)+split)**2),neck);
        const weight=keyFlow?smooth(clamp((keyFlow-.13)/.85)):lerp(clamp(travel*2.4+gather),1,focus);
        if(writing){
          d=lerp(d-r*depth*thickness,Math.hypot(side,along*roundAxis),rounding);
          if(!clip&&!p.glyphs&&weight<1)d=lerp(Math.hypot(x,Math.max(0,Math.abs(y)-stem)),d,weight);
        }else d=lerp(d,stroke,lerp(weight,1,splitShare));
        const dye=smooth(clamp(pigment*1.32-.12));
        if(pair&&p.duplicate)tint=p.duplicate*smooth(clamp(.5+along*sideSign/r*.63));
        tint=lerp(tint,dye,keyFlow?smooth(keyFlow):lerp(depth*(1-.5*gather),progress,splitShare));
        if(focus)tint=lerp(tint,1,focus);
      }
      if(p.lift||p.offsetX){
        const incoming=Math.sqrt(((writing&&!clip?px:stemX)-(p.offsetX||0))**2+((writing&&!clip?py:stemY)+p.lift)**2)+r-p.bead;
        tint=lerp(tint,p.dye,smooth(clamp(.5+(d-incoming)/r)));
        d=join(d,incoming,p.neck);
      }
      if(path.length){
        let closest=Infinity;
        for(const part of path){
          const x0=px-part.x,y0=py-part.y,f=clamp((x0*part.vx+y0*part.vy)*part.inv);
          closest=Math.min(closest,(x0-part.vx*f)**2+(y0-part.vy*f)**2);
        }
        const tail=Math.sqrt(closest)+xSpan;
        if(tail<d)tint*=1-smooth(clamp((d-tail)/r));
        d=join(d,tail,junction);
      }
      const ax=dots?px*p.ny-py*p.nx:stemX,ay=dots?px*p.nx+py*p.ny:stemY;
      if(reveal){
        const sx=ax-pivotX,sy=ay+pivotY,left=sx*spread<sy*splitY,dist=(left?-sx:sx)-spread;
        const end=Math.sqrt(dist**2+Math.max(0,Math.abs(sy+(left?-splitY:splitY))-halfHeight)**2)-handle;
        const band=Math.max(Math.abs(sx)-spread,Math.abs(sy)-bandHeight);
        d=lerp(d,Math.min(end,band)+r,reveal);
        tint=lerp(tint,lerp(clamp(.5+(dist+handle-edge)*unit),left?0:1,fold),reveal);
      }
      let rim=0;
      if(p.keys){
        const mid=p.keys[1];
        let form=Math.sqrt(Math.max(0,Math.abs(ax-mid.x)-p.reachX)**2+Math.max(0,Math.abs(ay-mid.y)-mid.h)**2)-mid.size;
        let color=mid.tint;
        for(let i=0;i<3;i+=2){
          const dot=p.keys[i],limb=Math.sqrt((ax-dot.x)**2+Math.max(0,Math.abs(ay-dot.y)-dot.h)**2)-dot.size;
          color=lerp(color,dot.tint,clamp(.5-(limb+edge)*unit));
          if(p.search&&!p.pairKeys)rim=i===0?limb:Math.min(rim,limb);
          else form=i===0&&weld?join(form,limb,weld):Math.min(form,limb);
        }
        d=lerp(d,r+form,keyMix);
        tint=lerp(tint,color,keyMix);
      }
      let line=edge;
      if(p.search){
        const radial=Math.sqrt(ax*ax+ay*ay);
        let face=lerp(d-r,radial-p.lens,p.search);
        if(lensStem)face=lerp(face,Math.sqrt(ax*ax+Math.max(0,Math.abs(ay)-bar*(1-p.search))**2)-lerp(r,p.lens,p.search),lensStem);
        if(p.keys&&!p.pairKeys)face=lerp(face,join(face,rim,rimJoin),keyMix);
        const along=(ax+ay)*Math.SQRT1_2;
        const shaft=Math.sqrt(.5*(ax-ay)**2+(along-clamp(along,0,p.stick))**2)-Math.min(.53*dot,p.stick);
        d=r+(p.stick?Math.min(face,shaft):face);
        tint=lerp(tint,clamp(.5-face*unit-edge*unit),p.search);
      }
      if(p.aperture>0){
        const cut=r+p.aperture-Math.hypot(ax,ay);
        if(cut>d){d=cut;line=p.search?Math.min(edge,.48*p.aperture):0}
      }
      const offset=(stride*j+i)*4,coverage=(r-d)*unit+.5;
      if(coverage<=0){ink[offset+3]=0;continue}
      const trim=clamp(1-coverage+line*unit)*clamp(edge*unit);
      if(blend)tint=lerp(tint,smooth(clamp(.46+.42*(x*bx+y*by)/r)),.74*blend);
      if(wash)tint=lerp(clamp(tone.t-slope*(matrix.b*px+matrix.d*py)),1,tint);
      for(let k=0;k<3;k++)ink[offset+k]=lerp(lerp(rgb[k],activeRGB[k],tint),borderRGB[k],trim);
      ink[offset+3]=255*clamp(coverage);
    }
  }
  stampTile(c,ctx,image,w,h,startX,startY,unit);
}
function disc(c,x,y,r,fill,alpha=1){
  if(r<=0||alpha<=0)return;
  c.globalAlpha=clamp(alpha);c.fillStyle=fill;
  c.beginPath();c.arc(x,y,r,0,Math.PI*2);c.fill();c.globalAlpha=1;
}
function saveShape(c,p,ms,weight=1,follow=null){
  const ramp=t=>smooth(clamp(t)),r=+radius.value*.5;
  const arrive=ramp(ms/105)*weight,fall=1-(1-ramp((ms-82)/222))*weight;
  const absorb=ramp((ms-170)/90),pigment=ramp((ms-190)/110);
  const glow=pigment*(1-ramp((ms-300)/260));
  const lag=.38*r*arrive*(1-fall);
  const offsetX=r*(1.9-.38*arrive-.87*fall)*(1-fall)+lag*(follow?.lagX||0);
  const lift=r*(1.2+1.02*arrive+.8*fall)*(1-fall)-lag*(follow?.lagY||0);
  const bounce=.215*absorb*(1-ramp((ms-260)/300))*Math.min(1,+$('dotDeform').value*.01)*weight;
  c.scale(1+bounce,1+bounce);
  const bound=Math.max(Math.hypot(offsetX,lift)+r,p.boundX||0,p.boundY||0);
  return {...p,offsetX,lift,bead:r*arrive*(1-.31*absorb),neck:.56*r*arrive*(1-absorb),dye:arrive*(1-pigment),
    glow:.72*glow*weight,boundX:bound,boundY:bound};
}
function drawDrop(c,cap,live,tone){
  const width=cap.diameter,edge=Math.min(+$('edge').value,width*.23);
  const border=tone.border,fill=washFill(c,tone,width/2-edge);
  if(cap.length<.05){
    if(edge)disc(c,0,0,width/2,border);
    disc(c,0,0,width/2-edge,fill);
    return;
  }
  const x=cap.x*cap.length,y=cap.y*cap.length;
  c.beginPath();c.moveTo(0,0);
  if(live){
    const {point,trail}=cap.track,[a,b]=trail;
    c.bezierCurveTo((a.x-point.x)*cap.weight,(a.y-point.y)*cap.weight,(b.x-point.x)*cap.weight,(b.y-point.y)*cap.weight,x,y);
  }else c.quadraticCurveTo((x+cap.bend*y)*.5,(y-cap.bend*x)*.5,x,y);
  c.lineCap=c.lineJoin='round';
  if(edge){c.lineWidth=width;c.strokeStyle=border;c.stroke()}
  c.lineWidth=width-2*edge;c.strokeStyle=fill;c.stroke();
}
function typingBeat(kind,time,i){
  const wave=.5+.5*Math.sin(time-i*1.45);
  return kind===1?wave*wave:kind===2?smooth(wave):wave;
}
function typingLayout(r,t,kind,time,gap,blend,xx,xy,yy,intensity=1,enter=0){
  const pulse=kind===1?.245*t*intensity:0,center=pulse?r*(1+pulse*typingBeat(1,time,0)):r;
  return [-1,0,1].map(i=>{
    const beat=typingBeat(kind,time,i);
    const size=r*(1+pulse*beat);
    let dx=i*(size+center+gap)*t*(i===1?followPair(t):1),dy=kind===0?(1-2*beat)*r*.82*t:0;
    if(i&&enter){
      dx-=i*Math.min(.76*gap,.66*r)*enter*t;
      dy-=.32*r*enter*t;
    }
    const h=kind===2?r*(.085+1.28*beat)*t:0;
    const tint=lerp(t*beat,.52,blend);
    return {x:dx*(1+xx)+dy*xy,y:dy*(1+yy)+dx*xy,h,size,tint};
  });
}
function typingDots(c,r,t,kind,mini,gap,blend,xx,xy,yy,tone,now,enter=0){
  const time=mini||reduce.matches?1.5:now*.008;
  const dots=typingLayout(r,t,kind,time,gap,blend,xx,xy,yy,1,enter);
  const edge=Math.min(r*.46,+$('edge').value);
  // One shared outline while the three dots separate.
  for(const border of [true,false]){
    if(border&&!edge)continue;
    for(const {x,y,h,size,tint} of dots){
      c.beginPath();c.moveTo(x,y-h);c.lineTo(x,y+h+.001);c.lineCap='round';
      c.lineWidth=(size-(border?0:edge))*2;
      c.strokeStyle=border?borderColor:washFill(c,cursorTint(lerp(tone.t,1,tint),false),c.lineWidth/2,y);
      c.stroke();
    }
  }
}
function prepareText(c,b,r,xx,xy,yy,pinch,p,nav,v,transfer){
  const full=6.8*Math.sqrt(+radius.value/6);
  const carry=nav?.fromTyping?1-smooth(clamp((nav.elapsed-100)/74)):0;
  const typing=carry?lerp(p.typing,nav.fromTyping,carry):p.typing;
  const amount=typing+(carry?lerp(p.bar,nav.fromBar,carry):p.bar)/full;
  const live=p.typing+p.bar/full,bend=live>0?clamp(p.typing/live):0;
  const t=carry?lerp(bend,nav.fromTyping/(nav.fromTyping+nav.fromBar/full),carry):bend;
  const turn=lerp(t,smooth(t),.36)*Math.PI/2,nx=Math.sin(turn),ny=Math.cos(turn);
  const rhythm=smooth(clamp((t-.15)/.85)),clock=bodyClock(b)*.008;
  const flex=smooth(t),lift=.12*(xx+yy);
  const glyphs=typingLayout(r,1,b.typing,clock,p.gap,0,(xx+lift)*flex,xy*flex,(yy+lift)*flex,clamp(amount));
  c.transform(1+(xx-.34*yy)*(1-flex),1.34*xy*(1-flex),1.34*xy*(1-flex),1+(yy-.34*xx)*(1-flex),0,0);
  let boundX=p.boundX||0,boundY=p.boundY||0;
  // The two serifs become the outer dots. Keep the same wave phase on reversal.
  for(const [i,dot] of glyphs.entries()){
    const tip=(i-1)*full*(1-.26*pinch);
    const arrive=i===2?t*followPair(t):t;
    const end=i===2?dot.x*followPair(amount):dot.x;
    const along=lerp(tip,end,smooth(arrive))*clamp(amount);
    const across=dot.y*rhythm*clamp(amount);
    dot.x=nx*across;dot.y=-along+ny*across;dot.h*=rhythm*clamp(amount);
    dot.tint*=clamp(amount);
    dot.size=lerp(r*.92,dot.size,smooth(clamp(t/.68)));
    boundX=Math.max(boundX,Math.abs(dot.x)+dot.h+dot.size);
    boundY=Math.max(boundY,Math.abs(dot.y)+dot.h+dot.size);
  }
  const ink={...p,pinch,glyphs,nx,ny,boundX,boundY,rhythm,clock,
    glue:.56*r*Math.sin(t*Math.PI)*clamp(amount),retire:1.65*r*smooth(clamp((t-.12)/.61))*clamp(amount)};
  if(nav)rollText(ink,r,amount*(1-transfer),nav,v);
  return {...ink,turn};
}
function writeTransition(c,b,r,scale,tone,xx,xy,yy,pinch,p,nav,v,cap){
  const transfer=smooth(clamp(p.reaction/.48));
  const ink=prepareText(c,b,r,xx,xy,yy,pinch,p,nav,v,transfer);
  const {glyphs,nx,ny,turn}=ink;
  if(p.reaction>0){
    const axis=b.clipboard?p.angle:0,cos=Math.cos(turn-axis),sin=Math.sin(turn-axis);
    for(const dot of glyphs){
      const {x,y}=dot;
      dot.x=x*cos-y*sin;dot.y=x*sin+y*cos;
    }
    glyphs[1].size*=1-smooth(clamp((transfer-.66)/.34));
    ink.nx=Math.sin(axis);ink.ny=Math.cos(axis);
    ink.nav*=1-transfer;ink.glue*=1-transfer;
    ink.retire*=(1-transfer)/(1+42*p.reaction);
    ink.boundX=ink.boundY=5*r+p.gap;
    reactionShape(c,b,r,false,scale,tone,ink);
    return;
  }
  ink.scrollX=ny*p.scrollX+nx*p.scrollY;
  ink.scrollY=ny*p.scrollY-nx*p.scrollX;
  if(ink.offsetX||ink.lift){
    const x=ink.offsetX||0,y=ink.lift||0;
    ink.offsetX=x*ny-y*nx;ink.lift=x*nx+y*ny;
  }
  c.rotate(turn);
  paint(c,ink,scale,cap||{length:0,x:0,y:0,diameter:2*r},0,tone);
}
function rightRing(c,t,diameter,ink,push=0){
  const close=smooth(clamp((t-.155)/.68));
  const outer=clamp(diameter*1.75,10,25)*(1.105+.195*smooth(clamp(t/.18))-.99*close-.165*push*(1-close));
  const stroke=Math.min(2.4,1.15+.075*diameter)*(.70+.38*smooth(clamp(t/.29))-.50*close);
  const opacity=.84*smooth(clamp(t/.12))*(1-smooth(clamp((t-.32)/.64)));
  if(!opacity)return;
  c.save();
  c.beginPath();c.arc(0,0,outer-stroke*.5,0,2*Math.PI);
  c.globalAlpha*=opacity;c.lineWidth=stroke;c.strokeStyle=ink;c.stroke();
  c.restore();
}
function reactionShape(c,b,r,mini,scale,tone=cursorTint(),p=b.value,trailRoom=1){
  const kind=b.effect||b.nextEffect,fixed=mini||reduce.matches;
  const time=fixed?.26:Math.max(0,(bodyClock(b)-b.started)/1000);
  const t=clamp(b.value.reaction+(b.clipboard?b.value.typing:0));
  const rise=smooth(clamp(time/.3)),fall=smooth(clamp((time-.24)/.46));
  const contact=clamp((time-.5)/.52);
  const bounce=t*Math.sin(contact*Math.PI*3)*Math.exp(-4.3*contact);
  const now=bodyClock(b);
  if(b.clipboard){
    const deposit=clamp(p.relay)*(1-clamp(p.pickup));
    const ink={...p,clip:t,pairHandles:b===cursorBody&&pairHandles,clipGlue:.16*r*Math.sin(Math.PI*t)*(1-deposit)*(1-smooth(clamp(p.gather||0))),
      clipRhythm:smooth(clamp(t/.94))*(1-deposit*smooth(clamp((1-t)/.52)))};
    if(p.all||p.search)ink.boundX=ink.boundY=Math.max(2*+radius.value+p.gap,p.boundX||0,p.boundY||0);
    c.rotate(p.angle);
    const squeeze=.17*t*(p.landing||0);
    c.scale(1+squeeze,1-.77*squeeze);
    paint(c,ink,scale,{length:0,x:0,y:0,diameter:2*r},0,tone);
    return;
  }
  if(kind==='copy'){
    const axis=b.value.axis+(r+b.value.gap*.5)*clamp(b.value.reaction,0,1.1)*(1-fall);
    c.scale(1-.16*bounce,1+.3*bounce);
    paint(c,{...p,axis,duplicate:t*(1-smooth(fall))},scale,{length:0,x:0,y:0,diameter:2*r},0,tone);
    return;
  }
  const edge=Math.min(r*.46,+$('edge').value);
  if(kind==='longPress'){
    const growth=fixed?.78:smooth(clamp(time/.68)),width=.41*r*t;
    c.beginPath();c.arc(0,0,r*(1+1.23*t),-Math.PI/2,Math.PI*(2*growth*t-.5));
    c.lineCap='round';c.globalAlpha=t;
    if(edge){c.lineWidth=2*width;c.strokeStyle=borderColor;c.stroke()}
    c.lineWidth=2*(width-Math.min(edge,width*.39));c.strokeStyle=accent;c.stroke();
    c.globalAlpha=1;
    drawDrop(c,{length:0,diameter:2*r},false,tone);
    return;
  }
  if(kind==='busy'){
    const ink={...b.value};
    const work=clamp(ink.background),shift=ink.orbitShift-work,lead=shift/Math.sqrt(1+6*shift*shift);
    const carry=fixed?0:t*(1-t)*smooth(clamp(-b.velocity.reaction*.21))*clamp(+$('otherDeform').value*.01);
    const bead=t+carry,span=(t+.55*carry)*r*2.52;
    const orbit=span*(1+.19*lead),angle=fixed?.75:time*4.65;
    const turn=angle+.85*work*(1-work)+.42*lead;
    const ux=Math.sin(turn),uy=-Math.cos(turn),pivot=span*(.5+.5*work+.7*lead);
    c.translate(pivot*Math.sin(angle)-orbit*ux,-pivot*Math.cos(angle)-orbit*uy);
    const live=b===cursorBody&&!fixed;
    const follower=live?springValues:b===sample&&study?.control==='followDelay'?study.springValues:null;
    const lx=follower?follower.lagX*r*t:0,ly=follower?follower.lagY*r*t:0;
    const inward=Math.min(0,ux*lx+uy*ly);
    const join=p.bead?smooth(clamp(t/.48)):1;
    Object.assign(ink,{offsetX:lerp(p.offsetX||0,ux*(orbit-.86*inward)+lx,join),lift:lerp(p.lift||0,-(uy*(orbit-.86*inward)+ly),join),
      neck:lerp(p.neck||0,r*bead*.97,join),bead:lerp(p.bead||0,r*bead*lerp(.93,.83,work),join),dye:lerp(p.dye||0,bead,join)});
    const dx=live?trail[2].x-point.x:0,dy=live?trail[2].y-point.y:0,dist=Math.hypot(dx,dy);
    const alignment=(dx*ux+dy*uy)/Math.max(r,dist);
    const weight=trailRoom*smooth(clamp(ink.tail))*(1-.8*t*smooth(clamp((alignment-.24)/.76)));
    const diameter=2*r*(1-.07*t*(1-work)+.38*carry*smooth(clamp((.59-t)/.33)));
    paint(c,ink,scale,{length:dist*weight,x:dx/(dist||1),y:dy/(dist||1),weight,diameter},0,tone);
    return;
  }
  if(kind==='right'){
    c.save();c.globalAlpha*=smooth(clamp(t/.24))*(1-smooth(clamp((p.ban||0)/.56)));
    rightRing(c,fixed?.32:time*1000/rightMs,2*r,accent);
    c.restore();
    if(edge)disc(c,0,0,r,tone.border);
    disc(c,0,0,r-edge,washFill(c,tone,r-edge));
    return;
  }
  if(kind==='middle'){
    const age=fixed?.155:time;
    const step=(s,k,d)=>s<=0?0:1-Math.exp(-d*s)*(Math.cos(k*s)+d/k*Math.sin(k*s));
    const amount=(1-smooth(clamp((age-.52)/.13)))*(b.nextEffect==='middle'&&!b.replay?1:t);
    const open=(step(age,20,17)-step(age-.192,21,13))*amount;
    const radius=r*(1+open*(open>0?.94:.3025));
    const room=radius-Math.min(+$('edge').value,.46*radius)-.8;
    const hole=Math.min(1.16*r*(step(age-.027,20,19)-step(age-.19,20,17))*amount,room);
    const fill=cursorTint(lerp(tone.t,1,clamp(open)),false);
    paint(c,{...p,aperture:Math.max(p.aperture||0,hole)},scale,
      {length:0,x:0,y:0,diameter:2*radius},0,fill);
    return;
  }
  if(kind==='pan'){
    const reach=r*(1.16+1.28*t),angle=.21*t,width=.44*r*t;
    c.lineCap='round';
    for(let i=0;i<4;i++){
      const mid=i*Math.PI/2,phase=i%2?followPair(t):1,w=width*phase;
      c.beginPath();c.arc(0,0,reach,mid-angle*phase,mid+angle*phase);
      if(edge){c.lineWidth=2*w;c.strokeStyle=borderColor;c.stroke()}
      c.lineWidth=2*(w-Math.min(edge,w*.38));c.strokeStyle=accent;c.stroke();
    }
    if(p.all||p.search||p.lift)paint(c,p,scale,{length:0,x:0,y:0,diameter:2*r},0,tone);
    else{
      if(edge)disc(c,0,0,r,tone.border);
      disc(c,0,0,r-edge,washFill(c,tone,r-edge));
    }
    return;
  }
  if(kind==='sleep'){
    const phase=time*2.35,breath=Math.sin(phase),rock=Math.sin(phase*.5);
    const arc=t*(1-b.deep);
    const span=r*arc*(1.48+.21*breath),sag=r*arc*(.88-.23*breath);
    const width=r*(1-arc*(.30+.065*breath)-b.deep*t*(.29-.085*breath));
    c.rotate(.18*arc*rock);
    c.beginPath();c.moveTo(-span,-sag*.5);
    c.quadraticCurveTo(0,sag*1.5,span+.001,-sag*.5);c.lineCap='round';
    if(edge){c.lineWidth=2*width;c.strokeStyle=tone.border;c.stroke()}
    c.lineWidth=2*(width-Math.min(edge,width*.44));c.strokeStyle=washFill(c,tone,c.lineWidth/2);c.stroke();
    return;
  }
  // Paste lands on the hotspot. The two circles share one outline as they merge.
  const arrive=clamp(t+p.typing)*rise;
  const flex=Math.sqrt(+spring.value*.01),pop=1+.22*flex*smooth(clamp((time-.115)/.137))*(1-smooth(clamp((time-.252)/.155)));
  const lift=(2*r+Math.min(b.value.gap,1.14*r))*rise*pop*(1-fall)*(1-clamp(b.value.blend));
  const anchor=p.all?smooth(clamp(p.all/.58))*smooth(clamp((p.handles??1)/.52)):0;
  c.translate(0,(.31*lift*arrive*(1-(p.keyMix||0))+.22*r*bounce)*(1-anchor));
  c.scale(1+.56*flex*bounce,1-.36*flex*bounce);
  let share=1-smooth(clamp((p.offsetX||0)/(.32*r)))*(1-smooth(t));
  if(p.offsetX>0)share=lerp(share,1,smooth(clamp(time/.096))*(1-smooth(clamp(shortcutPulse(now,outgoing.get('saveOn')).age/96))));
  const lag=b===cursorBody&&!fixed?.38*r*arrive*(1-fall)*share:0;
  const ink={...p,offsetX:(p.offsetX||0)*(1-share)+lag*springValues.lagX,lift:lerp(p.lift||0,lift,share)-lag*springValues.lagY,
    bead:lerp(p.bead||0,r*arrive,share),dye:lerp(p.dye||0,arrive*(1-smooth(fall)),share),
    neck:lerp(p.neck||0,r*arrive*Math.sin(Math.PI*Math.sqrt(fall)),share)};
  paint(c,ink,scale,{length:0,x:0,y:0,diameter:2*r},0,tone);
}
const shadowOn=$('shadowOn');
let previewLayer,pointerLayer;
function cursorLayer(c){
  if(!shadowOn.checked)return c;
  const {width,height}=c.canvas;
  const ink=c.canvas===zoom?(previewLayer??=document.createElement('canvas').getContext('2d')):
    (pointerLayer??=document.createElement('canvas').getContext('2d'));
  if(ink.canvas.width!==width||ink.canvas.height!==height){
    ink.canvas.width=width;ink.canvas.height=height;
  }else ink.clearRect(0,0,width,height);
  ink.save();ink.setTransform(c.getTransform());
  return ink;
}
function compositeCursor(c,ink,scale){
  ink.restore();c.resetTransform();
  c.shadowColor='rgba(0,0,0,.36)';
  c.shadowBlur=2.3*scale;
  c.shadowOffsetX=.75*scale;c.shadowOffsetY=1.5*scale;
  c.drawImage(ink.canvas,0,0);
}
function render(c,b,scale,phase,live,mini=false,track=desktop,back=c){
  const p=b.value;
  let gather=0;
  if(p.ban>0&&p.ban<.92&&b.effect!=='dragCopy'){
    const v=track.springValues,r=Math.max(1,p.diameter*.5);
    const mixed=p.cross?Math.max(Math.min(p.axis+p.cross,p.bar),Math.min(p.axis,p.cross))/r:0;
    let mass=Math.max(mixed,Math.hypot(p.scrollX,p.scrollY),p.typing,p.reaction,p.blend,Math.abs(v.heft||0),
      p.axis&&!p.bar?Math.abs(b.velocity.angle)*.012*clamp(p.axis/r):0,live?v.duplicate||0:0);
    if(b===cursorBody){
      if(shortcutOn)mass=1;
      for(const exit of outgoing.values())mass=Math.max(mass,shortcutPulse(bodyClock(b),exit).weight);
    }
    if(live&&b.navigation?.foldText)mass=Math.max(mass,b.navigation.fromTyping||0,navigationPose(b.navigation.value,bodyClock(b)-b.navigation.at,b.navigation.initial).side);
    const flight=(bodyClock(b)-b.ringAt)/440;
    if(flight>=0&&flight<1&&bodyClock(b)<b.ringEnd)
      mass=Math.max(mass,b.ringPower*(1-smooth(flight))*smooth(clamp((b.ringEnd-bodyClock(b))/116)));
    if(b.handoff)mass=1;
    const closed=p.ban/.92;
    gather=smooth(clamp(mass/(.095+.14*closed)))*(1-closed);
  }
  if(gather)c.save();
  renderBody(c,b,scale,phase,live,mini,track,back,gather);
  if(gather){
    c.restore();
    drawNoDrop(c,+radius.value*.5,+$('edge').value,p.ban,0,false,null,null,null,gather);
  }
}
function renderBody(c,b,scale,phase,live,mini,track,back,gather){
  const now=bodyClock(b),wake=clamp((now-b.wakeAt)/600);
  const bloom=wake>0&&wake<.64?Math.sin(Math.PI*wake/.64)**2:0;
  const {springValues:v,motion,point,trail}=track;
  let p=b.value,tone=cursorTint(lerp(smooth(clamp(p.ink)),1,.68*bloom),false);
  const wheel=Math.hypot(p.scrollX,p.scrollY);
  const lock=mini?0:smooth(clamp(Math.max(wheel,p.typing)/.86));
  let diameter=lock?lerp(p.diameter,+radius.value,lock):p.diameter;
  let r=Math.max(.65,diameter*.5);
  const mirror=live||b===sample&&lastTarget===zoom&&!demoTimer;
  const demoClick=!live&&demoTimer&&previewMode==='link'&&!reduce.matches;
  const enter=live?clamp(v.enter,-.32,1.12):0;
  const tapEnter=enter*(1-clamp(p.typing));
  const press=mirror?clamp(v.press+Math.max(0,tapEnter),-.3,1.22):demoClick?Math.exp(-((phase-.54)**2)/.003):0;
  const pop=mirror?clamp(v.pop+Math.max(0,-tapEnter),-.4,1):demoClick?.72*Math.exp(-((phase-.69)**2)/.006):0;
  const active=clamp(Math.max(p.cross/r,p.axis/r,p.bar/(r*2.4),wheel,p.typing,p.reaction));
  let free=live?smooth(clamp(p.tail))*(1-smooth(.8*active))*(1-smooth(clamp(p.bar/(1.15*r)))):wheel?1-smooth(.8*active):1;
  const breathing=b.effect==='sleep'&&!reduce.matches?Math.sin((now-b.started)*.00235):0;
  const halo=1-.12*press+.14*pop-(.17-.08*breathing)*clamp(p.reaction)*+(b.effect==='sleep');
  if(!mini&&$('diskOn').checked){
    const size=+$('diskSize').value;
    const lag=live&&$('liveHalo').checked&&!reduce.matches?Math.hypot(v.haloX,v.haloY):0;
    if(lag){
      const drift=lag/Math.sqrt(1+lag*lag)*free*(1-clamp(p.ink));
      back.save();back.rotate(Math.atan2(v.haloY,v.haloX));
      back.translate(.16*size*drift,0);back.scale(1+.25*drift,1-.13*drift);
    }
    disc(back,0,0,halo*(1+.24*bloom)*size/2,diskColor,(1-.22*b.relaxed)*(1-b.faded)*+$('backing').value/100);
    if(lag)back.restore();
  }
  const copy=b.effect==='dragCopy',copyAxes=live&&copy?dragStretch(v,press,p.reaction,p.ban):null;
  const roll=live&&b.navigation;
  const pose=roll?.foldText?{...navigationPose(roll.value,now-roll.at,roll.initial),fromTyping:roll.fromTyping,fromBar:roll.fromBar}:null;
  const nav=pose&&(p.reaction<=0||b.clipboard||b.effect==='paste')&&(!wheel||p.reaction||pose.fromTyping||p.bar&&(shortcutOn||outgoing.size))&&
    (!p.axis||p.bar&&!p.typing)&&!p.cross&&!b.handoff&&!typingShortcut?pose:null;
  const folded=nav?.fromTyping||nav?.side>.01;
  const side=pose?pose.side:roll?drawCue(c,roll.kind,roll.value,now-roll.at,+radius.value*.5,+$('edge').value,v,p,roll.initial):0;
  if(pose&&(pose.fromTyping||side>.01)){
    const hold=pose.fromTyping?smooth(clamp(pose.fromTyping/.86))*(1-smooth(clamp((pose.elapsed-100)/74)))*(pose.fromBar?smooth(clamp(pose.elapsed/53)):1):0;
    const orbitRadius=lerp(r,+radius.value*.5,Math.max(hold,pose.fold));
    pose.radius=orbitRadius;
  }
  const tag=live&&b.cues?drawCue(null,b.cues.kind,b.cues.value,now-b.cues.at,+radius.value*.5,+$('edge').value,{},{},b.cues.initial):0;
  const cue=Math.max(side,tag);
  const landed=b.handoff?.path==='text'?smooth(clamp((b.handoff.ms-180)/175))*(1-smooth(b.handoff.settle)):0;
  const pinch=p.bar&&mirror&&!reduce.matches?
    lerp((1-smooth(clamp(2*Math.max(p.axis/r,wheel,p.typing,p.reaction))))*smooth(clamp(p.bar/(2*r))),1,landed)*
    clamp(press-.68*pop,-.32,1.2)*Math.min(1,+$('otherDeform').value*.01)*(1-(pose?.fold||0)):0;
  const release=(now-b.ringAt)/440;
  if(release>=0&&release<1&&now<b.ringEnd){
    const eased=1-(1-release)**3,orbit=b.ringSize*(1+1.23*b.ringPower+1.58*eased);
    const width=b.ringSize*b.ringPower*(.41-.19*eased),edge=+$('edge').value;
    c.save();c.lineCap='round';c.globalAlpha=b.ringPower*(1-smooth(release))*smooth(clamp((b.ringEnd-now)/116));
    c.beginPath();c.arc(0,0,orbit,-Math.PI/2,Math.PI*(2*b.ringSweep-.5));
    if(edge){c.lineWidth=2*width;c.strokeStyle=borderColor;c.stroke()}
    c.lineWidth=2*(width-Math.min(edge,width*.39));c.strokeStyle=accent;c.stroke();
    c.restore();
  }
  if(p.ban>0&&!gather){
    const contact=1+(1-smooth(clamp(p.axis/r)))*(1-clamp(p.bar/(2.4*r)))*(-.16*press+.18*pop);
    const caret=p.bar&&(!p.cross||p.bar>=p.axis+p.cross)&&!copy?{radius:Math.max(1,r)*(1+.14*pinch)*contact,bar:p.bar*(1-.26*pinch)*contact}:null;
    const pair=(!caret||!p.cross)&&(p.axis||p.cross)?{...p,press:clamp(press),pop,tension:1.6*motion.slider.slider*+$('otherDeform').value*.01}:null;
    drawNoDrop(c,+radius.value*.5,+$('edge').value,p.ban,copy?clamp(p.reaction):0,false,copyAxes,caret,pair);
    return;
  }
  if(gather){
    const size=b.effect==='right'&&p.reaction?1:1-.42*(p.ban/.92)**2;
    c.scale(size,size);
  }

  c.save();
  const keepSize=copy||b.effect==='grab'||b.effect==='longPress';
  const tap=1-clamp(Math.max((p.axis+p.cross)/r,p.bar/(2.4*r),wheel,p.typing,keepSize?p.reaction:0));
  const contactWeight=release>=0&&release<.25?1-b.ringPower*(1-smooth(4*release)):1;
  const scaleOnPress=1+tap*contactWeight*(1-landed)*(b.handoff?smooth(clamp(Math.max(b.handoff.settle,(b.handoff.ms-155)/195))):1)*(-.16*press+.18*pop);
  c.scale(scaleOnPress,scaleOnPress);
  const deformation=+$('otherDeform').value*.01;
  const freedom=deformation*(1-smooth(clamp(2*press)));
  const strength=Math.hypot(v.pullX,v.pullY)*freedom;
  const limit=!live?0:strength>.18?(.18+.12*Math.tanh((strength-.18)/.12))/strength:1;
  const pullX=limit*v.pullX*freedom,pullY=limit*v.pullY*freedom;
  const contact=smooth(clamp(p.tail))*(1-active);
  if(p.wheelSquash&&contact){
    const squeeze=p.wheelSquash*contact*Math.min(1,freedom);
    const squeezeScale=squeeze>0?1+squeeze:1/(1-squeeze);
    c.scale(squeezeScale,1/squeezeScale);
  }
  if(live&&contact&&(v.brakeX||v.brakeY||v.recoil))
    recoilTransform(c,v.brakeX-motion.recoilX*v.recoil,v.brakeY-motion.recoilY*v.recoil,contact);
  if(wake<1){
    const x=b.wakeX,y=b.wakeY,impulse=.54*Math.sin(2.5*Math.PI*wake)*(1-wake)**1.55;
    c.scale(1+.28*bloom,1+.28*bloom);
    const shear=1.48*impulse*x*y;
    c.transform(1+impulse*(x*x-.48*y*y),shear,shear,1+impulse*(y*y-.48*x*x),0,0);
  }
  if(p.blend>0&&!b.handoff){
    // Keep the ink travelling toward the new axis while the two contours exchange.
    const bend=.19*clamp(p.blend)*(1-.64*active);
    c.rotate(p.heading);c.scale(1+bend,1-.23*bend);c.rotate(-p.heading);
  }
  if(!nav&&pose?.radius){
    r=pose.radius;diameter=2*r;
    const shape=prepareText(c,b,r,0,0,0,pinch,p,pose,v,0);
    tone=detachRoll(c,shape,r,tone);
    if(p.bar)p={...p,bar:p.bar*(1-shape.nav)*(pose.fromTyping?smooth(clamp((pose.elapsed-100)/74)):1)};
  }
  const strain=live&&!(p.reaction>0&&(b.effect==='longPress'||b.effect==='busy'))?freedom*active*(p.reaction>0&&(copy||b.effect==='grab')?.68:1):0;
  const xx=v.xx*strain,xy=copy?0:v.xy*strain,yy=v.yy*strain;
  if(b.handoff){
    paintHandoff(c,b,xx,xy,yy,pinch);
    c.restore();return;
  }
  const command=b===cursorBody&&shortcutOn&&shortcutOn!=='saveOn';
  if(b===cursorBody&&outgoing.size){
    for(const [kind,exit] of outgoing){
      if(kind==='saveOn')continue;
      const {age,weight}=shortcutPulse(now,exit);
      p=shortcutShape(c,p,kind,age,weight);
    }
    tone=shortcutTone(p,tone);
  }
  if(b===cursorBody&&(shortcutOn==='saveOn'||outgoing.has('saveOn'))){
    const {age,weight}=shortcutPulse(now,outgoing.get('saveOn'));
    p=saveShape(c,p,age,weight,springValues);
    tone=cursorTint(lerp(tone.t,1,p.glow),false);
  }
  if(b===cursorBody&&typingShortcut){
    const carry=shortcutPulse(now,outgoing.get(typingShortcut.kind)).weight;
    p=typingToShortcut(p,typingShortcut,now-typingShortcut.at,carry,xx,xy,yy);
  }else if(!folded&&(b.clipboard||b.effect==='paste')&&p.typing>0&&p.reaction>0&&p.reaction<.88){
    let keys;
    if(p.bar&&b.goal.typing){
      c.save();
      const {glyphs,nx,ny}=prepareText(c,b,r,xx,xy,yy,pinch,p,null,v,0);
      c.restore();
      keys=glyphs.map(g=>({...g,x:g.x*ny-g.y*nx,y:g.y*ny+g.x*nx}));
    }else keys=typingLayout(r,clamp(p.typing+p.reaction),b.typing,now*.008,p.gap,0,xx,xy,yy);
    const keyMix=Math.min(smooth(clamp(p.typing/(.44*(p.typing+p.reaction)))),1-smooth(clamp((p.reaction-.52)/.36)));
    p={...p,keys,keyMix,pairKeys:true,reachX:0,boundX:5*r+p.gap,boundY:5*r+p.gap};
  }
  if(command&&(folded||p.reaction>0||p.typing>0&&!p.keys)){
    const {age,weight}=shortcutPulse(now);
    p=shortcutShape(c,p,shortcutOn,age,weight);
    tone=shortcutTone(p,tone);
  }
  let trailRoom=1;
  if(live&&(cue>.15||v.duplicate>.15)){
    const nearby=Math.max(v.duplicate||0,side);
    const room=r*(.33+.32*smooth(clamp(tag))*(1-smooth(clamp(nearby))));
    const distance=Math.hypot(trail[2].x-point.x,trail[2].y-point.y);
    trailRoom=lerp(1,room/Math.hypot(room,distance),smooth(clamp((Math.max(nearby,cue)-.15)/.56)));
    free*=trailRoom;
  }
  if(p.reaction>0&&!folded){
    c.transform(1+xx-.34*yy,1.34*xy,1.34*xy,1+yy-.34*xx,0,0);
    if(b.effect==='grab')c.scale(1+.72*pullX,1-.72*pullX);
    if(copy)drawAdobe(c,'prCursorID-5',r,accent,color,+$('edge').value,clamp(p.reaction),.72,1,'prCursorID-5',1,{stretch:copyAxes,grip:p.cross?p:null});
    else if(b.effect==='grab')drawAdobe(c,'aeHand',r,accent,color,+$('edge').value,clamp(p.reaction),.72,clamp(press),'aeHand',1,
      {caret:p.bar,pinch,spread:live?.8*clamp(press)*(v.xx+v.yy)*deformation:0});
    else reactionShape(c,b,r,mini,scale,tone,p,trailRoom);
    c.restore();return;
  }
  const writing=p.typing>0&&(!p.keys||b.goal.typing>0);
  if(folded||writing&&p.bar>0){
    let cap;
    if(folded&&live&&!p.typing&&free>0){
      const dx=trail[2].x-point.x,dy=trail[2].y-point.y,length=Math.hypot(dx,dy);
      cap={length:length*free,x:dx/(length||1),y:dy/(length||1),diameter:2*nav.radius,weight:free,track};
    }
    writeTransition(c,b,nav?nav.radius:r,scale,tone,xx,xy,yy,pinch,p,nav,v,cap);
    c.restore();return;
  }
  if(writing){
    const lift=.12*(xx+yy);
    const wheel=Math.hypot(p.scrollX,p.scrollY);
    if(!mini&&p.typing<1||wheel>.001||p.keys||p.all||p.search||b===cursorBody&&outgoing.has('saveOn')){
      const glyphs=typingLayout(r,clamp(p.typing),b.typing,now*.008,p.gap,.31*clamp(p.blend),xx+lift,xy,yy+lift,1,enter);
      let glue=0;
      if(wheel>.001){
        const flow=wheel/(wheel+p.typing),mass=clamp(wheel+p.typing);
        const half=.5*scrollSpan(2*r)*mass*(.86+.34*(p.rush||0)),speed=Math.sqrt(+spring.value*.01);
        glue=r*.93*Math.sin(Math.PI*flow)*mass;
        for(const [i,bead] of glyphs.entries()){
          const reversed=clamp(p.reverse||0),head=i===1?0:(i-1)*p.wheelSide>0?1-reversed:reversed;
          const wind=lerp(flow,smooth(flow),.38)+.028*(2*head-1)*Math.sin(Math.PI*flow);
          const turn=p.wheelTurn*(wind+.062*speed*Math.sin(Math.PI*wind));
          const reach=bead.x+(i-1)*half*flow*(1+.17*speed*Math.sin(Math.PI*wind));
          const height=bead.y*(1-wind);
          bead.x=reach*Math.cos(turn)-height*Math.sin(turn);bead.y=reach*Math.sin(turn)+height*Math.cos(turn);
          bead.h*=1-wind;bead.tint=lerp(bead.tint,head,wind);
        }
      }
      paint(c,{...p,glyphs,nx:0,ny:1,retire:3*r,rhythm:1,glue,boundX:5*r+p.gap,boundY:wheel>.001?5*r+p.gap:3*r},scale,
        {length:0,x:0,y:0,diameter:2*r},0,tone);
      c.restore();return;
    }
    typingDots(c,r,clamp(p.typing),b.typing,mini,mini?3:p.gap,.31*clamp(p.blend),xx+lift,xy,yy+lift,tone,now,enter);
    c.restore();return;
  }
  const end=trail[2],reach=+stretch.value?clamp(p.flow*+$('dotDeform').value*.01)*+$('trailSize').value:0;
  const dx=live?end.x-point.x:-reach*.91,dy=live?end.y-point.y:reach*.41;
  const distance=Math.hypot(dx,dy);
  const cap={length:distance*free,x:dx/(distance||1),y:dy/(distance||1),
    diameter:Math.max(2,diameter),bend:live?0:.84,weight:free,track:live?track:null};
  if(command||b===cursorBody&&v.duplicate>0){
    const {age,weight}=shortcutPulse(now);
    drawShortcut(c,shortcutOn||'ctrlDragOn',p,scale,cap,tone,age,clamp(v.duplicate,0,1.1),weight);
    c.restore();return;
  }
  if(active<.001&&!p.blend&&!p.all&&!p.search&&!p.keys&&!p.lift){
    drawDrop(c,cap,live,tone);
    c.restore();return;
  }
  let ink=pinch?{...p,pinch}:p;
  if(p.axis||p.cross){
    const spin=b.velocity.angle**2,rigid=b.rigidity||0,flex=1-rigid,lift=.18*(xx+yy);
    const reach=1+.18*Math.max(0,press)+rigid*(.52*Math.max(0,xx+yy)+.105*deformation*spin/(spin+64));
    const tension=live?.75*clamp(press)*(v.xx+v.yy)*deformation*(p.cross&&!$('weightOn').checked?1-clamp(p.grip):1):0;
    ink={...p,pinch,axis:p.axis*reach,xx:tension,yy:tension};
    if(live&&(motion.slider.active||motion.slider.slider>0))ink.axis*=1+1.6*motion.slider.slider*deformation;
    else Object.assign(ink,{xx:tension+(xx+lift+.64*pullX)*flex,xy:(xy+.64*pullY)*flex,yy:tension+(yy+lift-.64*pullX)*flex});
  }
  if(wheel){
    // Keep the diameter constant while the spine extends.
    const lift=.25*(xx+yy);
    const gather=1/(1+cap.length**2/(r*r*2.25));
    const align=smooth(clamp(p.axis/(.74*r)));
    ink={...ink,rawX:p.scrollX,rawY:p.scrollY,
      reverseSpeed:b.velocity.reverse?b.velocity.reverse*.0014*+$('followDelay').value*Math.min(1,deformation):0,
      scrollX:lerp(gather*(p.scrollX*(1+xx+lift)+p.scrollY*xy),p.scrollX,align),
      scrollY:lerp(gather*(p.scrollY*(1+yy+lift)+p.scrollX*xy),p.scrollY,align)};
  }else if(!p.bar&&!p.axis&&!p.cross){
    c.transform(1+xx-.34*yy,1.34*xy,1.34*xy,1+yy-.34*xx,0,0);
  }
  paint(c,ink,scale,cap,press,tone);
  c.restore();
}
function toolPreview(c,now,scale,back=c){
  returnLens(now);
  const amount=reduce.matches?1:clamp((now-entryStart)/revealTime(toolKind()));
  const press=reduce.matches||study?0:previewPressure(now);
  if($('diskOn').checked)disc(back,0,0,(1-.12*press)*+$('diskSize').value/2,diskColor,+$('backing').value/100);
  if(demoTimer?.scroll){
    const u=reduce.matches?1:clamp((now-demoStart)/zoomRise),kind=toolKind();
    drawAdobe(c,kind,+radius.value/2,accent,color,+$('edge').value,demoTimer.toScroll?1-u:u,.72,0,
      kind,1,{scroll:demoTimer.scroll,scale});
    return;
  }
  let drag=null;
  if(study?.tools){
    const v=study.springValues,k=.68*+$('otherDeform').value*.01*amount,kind=toolKind();
    if(kind==='aeLayerMove'||kind==='prCursorID-5'||motionKey(kind)==='aeSlip'||adobeMarks[kind]?.family==='edit')drag={stretch:dragStretch(v,1,amount)};
    else{
      if(adobeMarks[kind]?.corner||adobeMarks[previousTool]?.corner)drag={stretch:dragStretch(v,0,amount)};
      const xy=/^pr(Slip|Slide)(NA)?$/.test(kind)?0:1.34*k*v.xy;
      c.transform(1+k*(v.xx-.34*v.yy),xy,xy,1+k*(v.yy-.34*v.xx),0,0);
    }
  }
  drawAdobe(c,displayedTool,+radius.value/2,accent,color,+$('edge').value,amount,.72,press,
    previousTool||displayedTool,!previousTool||reduce.matches?1:clamp((now-toolStart)/transitionMs),
    study?.tools?drag:!reduce.matches&&now-pulseAt<zoomCycle?{zoom:isLens(toolKind())?1:zoomStage(now-pulseAt,zoomResume),wheel:zoomPulse(now)}:
      toolAction(toolKind(),holdingPick?Math.min(now-clickAt+pickRise,195):now-clickAt+pickRise));
}
function draw(canvas,large,now){
  if(large)now=previewClock(now);
  const c=canvas.getContext('2d'),w=canvas.width,h=canvas.height;
  c.resetTransform();c.clearRect(0,0,w,h);
  const dotDemo=large&&experiment?.dotDemo;
  if(large&&experiment&&!dotDemo){drawExperiment(c,now);return}
  if(!custom&&!large)return;
  const b=large?sample:cursorBody,p=b.value;
  let scale=w/192,offset=0;
  if(large){
    const unit=w/canvas.clientWidth;
    const disk=$('diskOn').checked?+$('diskSize').value:0;
    const tail=+stretch.value?clamp(p.flow*+$('dotDeform').value*.01)*+$('trailSize').value:0;
    // Keep a constant camera scale through the entire morph.
    const d=+radius.value,gap=+$('gap').value;
    const room=family==='reaction'||demoTimer?d+36*Math.sqrt(d/6):0;
    const limit=app?Math.max(disk+3,30,5.5*d):Math.max(24,disk+3,room,23*Math.sqrt(d/6),d*+$('hoverSize').value*.017,
      d*1.2+scrollSpan(d)*1.44,d*3.4,d+gap+14,d+.5*+$('trailSize').value);
    const width=app?Math.max(limit,7.6*d):Math.max(limit,3.35*d+2*gap,1.15*+$('trailSize').value+d);
    const travel=study?Math.max(width+30,2*+$('trailSize').value+d+30):width;
    const inset=document.body.classList.contains('compact')?54:study?148:app?138:100;
    let magnify=clamp(Math.min((canvas.clientHeight-inset)/limit,(canvas.clientWidth-48)/travel),1,21);
    if(dotDemo){
      const age=now-experiment.start;
      const span=disk*1.35+9;
      const fit=Math.min((canvas.clientHeight-inset)/span,(canvas.clientWidth-48)/Math.max(span+20,2*+$('trailSize').value+d+18));
      magnify=lerp(magnify,clamp(fit,1,magnify),smooth(clamp(age/170))*smooth(clamp((1450-age)/300)));
    }
    const factor='×'+String(Math.floor(magnify*10)/10).replace('.',root.lang==='en'?'.':',');
    if($('factor').textContent!==factor)$('factor').textContent=factor;
    scale=unit*magnify;
    offset=app?0:tail*.39;
  }
  c.save();
  c.translate(w*.5+offset*scale,h*.5-offset*scale*.43-(large&&app?12*w/canvas.clientWidth:0));
  c.scale(scale,scale);
  const phase=clamp((now-demoStart)/(+duration.value+550));
  if(large&&study)c.translate(study.point.x*.115,study.point.y*.115);
  const ink=cursorLayer(c);
  const badge=!large&&b.cues;
  if(badge)ink.save();
  if(dotDemo)drawDotDemo(ink,c,scale,now-experiment.start);
  else if(large&&app&&(!study||study.tools))toolPreview(ink,now,scale,c);
  else render(ink,b,scale,phase,!large||!!study,false,large&&study?study:desktop,c);
  if(badge){
    ink.restore();
    drawCue(ink,b.cues.kind,b.cues.value,now-b.cues.at,+radius.value*.5,+$('edge').value,desktop.springValues,{},b.cues.initial);
  }
  if(c!==ink)compositeCursor(c,ink,scale);
  c.restore();
}
function thumbnails(){
  toolThumbnails();
  for(const button of poseButtons){
    const b=body(),kind=button.dataset.pose,canvas=button.querySelector('canvas'),c=canvas.getContext('2d');
    aim(b,kind);
    Object.assign(b.value,b.goal);
    b.effect=b.nextEffect;b.typing=typingChoice;
    if(kind==='resize')b.value.angle=Math.PI/4;
    const d=b.value.diameter,tail=kind==='flow'?+$('trailSize').value:0;
    const k=Math.min(6.6,112/Math.max(17,2.4*d,d+2*(b.value.bar+b.value.cross),d+scrollSpan(d)),182/(kind==='typing'?3*d+2*b.value.gap:d+tail));
    c.resetTransform();c.clearRect(0,0,canvas.width,canvas.height);
    c.translate(96+tail*k*.43,60-tail*k*.18);c.scale(k,k);
    render(c,b,k,1,false,true);
  }
  for(const group of [typing,reactions]){
    const b=body(),isTyping=group===typing;
    Object.assign(b.value,{diameter:6,typing:+isTyping});
    group.forEach((button,i)=>{
      b.typing=i;
      const kind=button.dataset.effect;
      if(group===reactions){
        b.effect=kind;b.value.reaction=1;b.value.diameter=6.5;b.value.gap=3;
        b.clipboard=kind==='cut';b.value.angle=b.clipboard?Math.PI/4:0;
      }
      const scale=kind==='right'?4.5:kind==='paste'?6.5:isTyping?5.8:7.5;
      const canvas=button.querySelector('canvas'),c=canvas.getContext('2d');
      c.resetTransform();c.clearRect(0,0,canvas.width,canvas.height);
      c.translate(canvas.width/2,canvas.height/2);c.scale(scale,scale);
      render(c,b,scale,1,false,true);
    });
  }
  reactionThumbnails();
}
function drawReactionThumbnail(canvas,kind){
  const b=body(),p=b.value,c=canvas.getContext('2d');
  p.diameter=6;
  const scale=canvas.height/(kind==='longPress'?18:19.5);
  c.resetTransform();c.clearRect(0,0,canvas.width,canvas.height);
  c.translate(canvas.width/2,canvas.height/2);c.scale(scale,scale);
  b.effect=kind==='working'?'busy':kind;
  p.reaction=1;p.background=p.orbitShift=+(kind==='working');
  if(kind==='working'){c.translate(-2.4,0);c.rotate(Math.PI/2-.75)}
  if(kind==='sleep'){p.diameter=5;disc(c,0,0,8,diskColor,.28)}
  render(c,b,scale,1,false,true);
}
// Only the trailing points follow each other. The head follows the pointer directly.
function idleStage(b,dt,soft){
  if(soft)b.ringAt=b.wakeAt=-1e9;
  const stage=(value,start,duration)=>soft?0:Math.max(smooth(clamp((b.idleMs-start)/duration)),value-dt*5);
  const delay=sleepDelay.valueAsNumber*1000;
  const relaxed=stage(b.relaxed,.32*delay,.132*delay),faded=stage(b.faded,delay+5000,2000),deep=stage(b.deep,delay+13000,2000);
  const changed=relaxed!==b.relaxed||faded!==b.faded||deep!==b.deep;
  b.relaxed=relaxed;b.faded=faded;b.deep=deep;
  const now=bodyClock(b);
  return changed||now-b.wakeAt<600||now-b.ringAt<440&&now<b.ringEnd;
}
function tick(now){
  frame=0;
  const dt=clamp((now-previous)/1000,.001,.064);previous=now;
  if(pan?.speed)advancePan(dt);
  const bounce=+spring.value/100,soft=reduce.matches;
  const enabled=showLocalPointer()&&morph.checked&&!soft;
  if(shortcutOn&&(!enabled||down||!canRest()||shortcutOn==='saveOn'&&mode!=='dot'||
    !shortcutEnabled(shortcutOn)||now-shortcutAt>=shortcutDuration(shortcutOn)))retireShortcut(now);
  const yielding=outgoing.size&&!cursorBody.value.reaction&&(mode==='grab'||mode==='dragCopy');
  if(outgoing.size)for(const [kind,exit] of outgoing){
    if(yielding)exit.at-=1500*dt;
    if(!enabled||now-exit.at>=176||!shortcutEnabled(kind))outgoing.delete(kind);
  }
  if(yielding)aim(cursorBody,outgoing.size?(cursorBody.value.bar?'text':'dot'):mode,now);
  if(typingShortcut&&(now-typingShortcut.at>=192||typingShortcut.kind!==shortcutOn&&!outgoing.has(typingShortcut.kind)))
    typingShortcut=null;
  let {tempo,target,moving}=advanceTrail(dt,soft,bounce,desktop,cursorBody,custom,over,down,mode,now);
  if(speed.enter||springValues.enter){
    if(!enabled||down||(!canRest()&&mode!=='typing'))speed.enter=springValues.enter=0;
    else moving=integrate(springValues,speed,{enter:0},'enter',enterStep(dt,tempo))||moving;
  }
  if(cursorBody.cues){
    if(!enabled||!$(cursorBody.cues.kind).checked||now-cursorBody.cues.at>=960)cursorBody.cues=null;
    else moving=true;
  }
  if(cursorBody.navigation){
    if(!enabled||!$('navigationOn').checked||now-cursorBody.navigation.at>=navigationReturn+navigationExit)cursorBody.navigation=null;
    else moving=true;
  }
  if(copyPress||springValues.duplicate||speed.duplicate){
    if(!enabled||!$('ctrlDragOn').checked||mode==='dragCopy'){
      springValues.duplicate=speed.duplicate=0;
    }else{
      const copying=copyPress?.moved&&copyPress.ctrl&&(mode==='dot'||mode==='link');
      const response=copying?springStep(dt,32,1-.6*Math.sqrt(bounce)):springStep(dt,25,.86);
      moving=integrate(springValues,speed,{duplicate:copying?1:0},'duplicate',response)||moving;
    }
  }
  const clock=previewClock(now);
  if(experiment?.dotDemo&&(soft||!experiment.input.checked||clock-experiment.start>=1450))stopExperiment();
  if(activeCard)moving=stepCard(clock)||moving;
  if(!app&&(demos[previewMode]||sample.scrollAt!=null||sample.resizeAt!=null||sample.holdAt!=null))aim(sample,previewMode,clock);
  moving=moving||sample.scrollAt!=null||sample.resizeAt!=null||sample.holdAt!=null;
  const animatePreview=app?toolEnd>0:!soft&&scene.parentElement.hidden&&(previewMode==='typing'||effects.includes(previewMode)||!!demos[previewMode]);
  if(soft||clock>=toolEnd)toolEnd=0;
  moving=moving||animatePreview||!!pan?.speed||!soft&&(mode==='typing'||!!effect||!!demoTimer&&previewMode==='link');
  cursorBody.idleMs=over&&custom&&morph.checked&&sleepOn.checked&&$('idleOn').checked&&!down&&(canRest()||mode==='sleep')?Math.max(0,now-cursorBody.restAt):0;
  moving=idleStage(cursorBody,dt,soft)||moving||mode==='longPress'&&now-cursorBody.started<760&&!soft;
  cursorBody.goal.rush=wheelMode&&!soft?
    smooth(clamp((burst-1.12)/1.36))*smooth(clamp((255-(now-lastWheel))/195)):0;
  if(!demoTimer&&sample.scrollAt==null)sample.goal.rush=cursorBody.goal.rush;
  if(pull&&down){
    const x=point.x-pull.x,y=point.y-pull.y,d=x*x+y*y;
    if(d>16){
      const amplitude=clamp((Math.sqrt(d)-4)/24)/d;
      pull.a=amplitude*(x*x-y*y);pull.b=amplitude*2*x*y;
    }else pull.a=pull.b=0;
  }
  target.pullX=pull?.a*.115||0;target.pullY=pull?.b*.115||0;
  moving=moving||!!experiment&&!soft||!!shortcutOn||outgoing.size>0;
  const damping=1-.69*bounce**.55;
  const step=soft?null:springStep(dt,6800/+duration.value,damping);
  const impact=soft?null:springStep(dt,34/tempo,Math.max(.54,damping));
  const elastic=soft?null:elasticStep(dt,tempo,bounce);
  const wheel=soft?null:springStep(dt,clamp(8500/+duration.value,11,24),Math.max(.48,damping));
  const tension=soft||!$('releaseOn').checked?null:springStep(dt,down?34:26,down?.79:1-.48*Math.sqrt(bounce));
  for(const key in target){
    const response=key==='recoil'?releaseSpring(dt,bounce):key==='press'?impact:key.startsWith('pull')?tension:key==='pop'?wheel:elastic;
    moving=integrate(springValues,speed,target,key,response)||moving;
  }
  moving=stepBody(cursorBody,step,wheel)||moving;
  const slow=previewRate!==1&&!soft,delta=dt*previewRate;
  if(study&&!soft&&!study.still){
    advanceStudy(study,delta,bounce);
    moving=!study.still||moving;
  }
  const idleChanged=idleStage(sample,delta,soft);
  const previewStep=slow?springStep(delta,6800/+duration.value,damping):step;
  const previewWheel=slow?springStep(delta,clamp(8500/+duration.value,11,24),Math.max(.48,damping)):wheel;
  const changing=stepBody(sample,previewStep,previewWheel)||idleChanged;
  orientWheel(cursorBody);orientWheel(sample);
  moving=changing||moving;
  if(showLocalPointer())draw(pointer,false,now);
  if(zoom.width&&zoom.height&&(experiment||previewDirty||changing||lastTarget===zoom&&(springValues.press||springValues.pop)||demoTimer||animatePreview))draw(zoom,true,now);
  previewDirty=changing;
  if(moving)frame=requestAnimationFrame(tick);
}
function clearEffect(){
  clearTimeout(effectTimer);clearTimeout(restTimer);clearTimeout(settleTimer);
  pan=null;
  effect='';
}
function react(kind){
  if(!custom||!morph.checked||!over||touch||down||drag||wheelMode)return;
  const brief=(mode==='text'||cursorBody.clipboard)&&clipboardActions.includes(kind)
    ||kind==='paste'&&(outgoing.get('selectAll')?.paste||cursorBody.goal.typing&&cursorBody.value.typing>=.8);
  clearEffect();
  effect=kind;
  cursorBody.replay=cursorBody.effect===kind;
  evaluate();
  if(kind!=='sleep')effectTimer=setTimeout(()=>{
    effect='';evaluate();rest();
  },kind==='copy'||kind==='cut'?610:brief?390:effectDuration(kind));
}
function canRest(){return mode==='dot'||mode==='text'||mode==='link'}
function rest(){
  clearTimeout(restTimer);clearTimeout(settleTimer);
  cursorBody.restAt=performance.now();
  if(over&&custom&&morph.checked&&sleepOn.checked&&!touch&&!down&&!effect&&typed<typingThreshold.valueAsNumber){
    const delay=sleepDelay.valueAsNumber*1000;
    if($('idleOn').checked&&!reduce.matches)settleTimer=setTimeout(wake,.32*delay+10);
    restTimer=setTimeout(()=>{if(canRest()&&sleepOn.checked)react('sleep')},delay);
  }
}
// Only the browser event matters. Clipboard contents stay with the editor.
for(const name of clipboardActions)document.addEventListener(name,()=>{
  if(name==='cut'&&(reduce.matches||$('hotkeyOn').checked&&hotkeyMods===2&&hotkeyKey===88))return;
  retireShortcut(performance.now(),name==='paste');
  clearTyping();react(name);
});
function startPan(el){
  if(el.closest('a,button,textarea,input,label'))return;
  const rail=el.closest('#rollX,#rollY');
  const panels=el.closest('#panels');
  const page=document.scrollingElement;
  let x,y;
  if(rail){if(rail.id==='rollX')x=rail;else y=rail}
  else if(panels&&panels.scrollHeight>panels.clientHeight)y=panels;
  else if(scene.contains(el)){x=$('rollX');y=$('rollY')}
  else if(page.scrollHeight>page.clientHeight)y=page;
  else if(el!==zoom)return;
  if(!x&&!y)react('middle');
  pan={x,y,ox:point.x,oy:point.y,left:x?.scrollLeft||0,top:y?.scrollTop||0,speed:0,moved:false};
}
function steerPan(){
  const p=pan;
  const dx=p.x||!p.y?point.x-p.ox:0,dy=p.y||!p.x?point.y-p.oy:0;
  const distance=Math.hypot(dx,dy);
  p.speed=Math.min(1750,Math.max(0,distance-9)**1.4*1.12);
  p.ux=dx/(distance||1);p.uy=dy/(distance||1);
  if(p.speed)p.moved=true;
}
function advancePan(dt){
  const p=pan;
  p.left+=p.ux*p.speed*dt;p.top+=p.uy*p.speed*dt;
  if(p.x)p.x.scrollLeft=p.left=clamp(p.left,0,p.x.scrollWidth-p.x.clientWidth);
  if(p.y)p.y.scrollTop=p.top=clamp(p.top,0,p.y.scrollHeight-p.y.clientHeight);
  // The unscrollable preview uses its dot grid as the test surface.
  if(!p.x&&!p.y)$('monitor').style.backgroundPosition='calc(50% - '+p.left+'px) calc(50% - '+p.top+'px)';
}
function endPan(){
  if(!pan.moved&&(pan.x||pan.y))return;
  if(pan.moved)clearEffect();else pan=null;
  evaluate(document.elementFromPoint(point.x,point.y));rest();
}
const plainCtrl=e=>e.ctrlKey&&!e.metaKey&&!e.altKey&&!e.shiftKey;
function updateCopyModifier(e){
  if(!copyPress||copyPress.ctrl===plainCtrl(e))return;
  copyPress.ctrl=plainCtrl(e);
  if(copyPress.ctrl&&held){endHold();evaluate()}
  wake();
}
document.addEventListener('keyup',updateCopyModifier);
document.addEventListener('keydown',e=>{
  const wasPan=!!pan;
  if(pan&&e.key==='Escape'||effect==='sleep'){clearEffect();evaluate()}
  if(e.key==='Escape'&&copyPress){
    copyPress=null;springValues.duplicate=speed.duplicate=0;wake();
  }else updateCopyModifier(e);
  const kind=plainCtrl(e)&&({KeyA:'selectAll',KeyF:'findOn',KeyS:'saveOn'})[e.code];
  if(e.key==='Enter'&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&!e.shiftKey&&!e.repeat&&!e.isComposing&&
    !wasPan&&!down&&showLocalPointer()&&morph.checked&&!reduce.matches&&(canRest()||mode==='typing')){
    speed.enter=55/motionTempo();wake();
  }
  if(kind&&!wasPan&&!down&&!e.repeat&&!e.isComposing&&showLocalPointer()&&morph.checked&&!reduce.matches&&
    shortcutEnabled(kind)&&!(e.ctrlKey&&hotkeyMods===2&&hotkeyKey===virtualKey(e.code)&&$('hotkeyOn').checked)&&
    (kind!=='saveOn'||mode==='dot')){
    const now=performance.now();
    const {value,goal,typing}=cursorBody;
    if(kind!=='saveOn'&&value.typing>=.8&&value.bar<=.1&&value.reaction<=.05&&goal.typing&&!cursorBody.handoff)
      typingShortcut={kind,at:now,amount:clamp(value.typing),style:typing};
    clearTyping();clearWheel();clearEffect();evaluate();
    if(canRest()&&(shortcutOn!==kind||now-shortcutAt>=shortcutDuration(shortcutOn))){
      const exit=outgoing.get(kind);
      const resume=exit&&now-exit.at<176?shortcutPulse(now,exit):null;
      if(kind==='selectAll'&&!resume)
        pairHandles=cursorBody.clipboard&&!value.caretPaste&&value.reaction>.2&&value.gather<.8;
      outgoing.delete(kind);
      retireShortcut(now);
      shortcutOn=kind;resuming=resume;
      shortcutAt=now+(kind!=='saveOn'&&cursorBody.handoff?96:0);wake();
    }
  }
  rest();
});
function endHold(){
  clearTimeout(holdTimer);held=null;
}
function updateHold(){
  if(!held||!down)return;
  const x=point.x-held.x,y=point.y-held.y;
  if(x*x+y*y>=16)endHold();
}
function locate(e){
  const entered=!over||touch!==(e.pointerType==='touch');
  if(entered){
    motion.x=motion.lastX=e.clientX;motion.y=motion.lastY=e.clientY;motion.gain=motion.travel=0;
    motion.lastPress=-Infinity;motion.run=0;
    springValues.lagX=springValues.lagY=speed.lagX=speed.lagY=0;
    springValues.haloX=springValues.haloY=speed.haloX=speed.haloY=0;
    springValues.badgeX=springValues.badgeY=speed.badgeX=speed.badgeY=0;
    motion.dragging=motion.held=cursorBody.wheelCatch=false;
    springValues.recoil=speed.recoil=0;
    springValues.brakeX=springValues.brakeY=speed.brakeX=speed.brakeY=0;
    for(const dot of trail){dot.x=e.clientX;dot.y=e.clientY;dot.vx=dot.vy=0}
  }
  touch=e.pointerType==='touch';over=true;
  const dx=e.clientX-point.x,dy=e.clientY-point.y,dist=Math.hypot(dx,dy);
  point.x=e.clientX;point.y=e.clientY;
  if(copyPress){
    copyPress.ctrl=plainCtrl(e);
    if(!copyPress.moved&&Math.hypot(point.x-copyPress.x,point.y-copyPress.y)>=4)copyPress.moved=true;
  }
  const heldState=held?.state;
  updateHold();
  if(wheelMode&&e.type==='pointermove'){
    const x=point.x-wheelX,y=point.y-wheelY;
    if((wheelMode==='scrollY'?4*x*x+y*y:x*x+4*y*y)>=144){
      for(const key of ['scrollX','scrollY']){
        if(cursorBody.value[key]*cursorBody.velocity[key]>0)cursorBody.velocity[key]=0;
      }
      clearWheel();evaluate(e.target);
    }
  }
  const waking=effect==='sleep'&&dist>0;
  if(waking&&!entered&&$('wakeOn').checked&&!reduce.matches){
    cursorBody.wakeAt=performance.now();cursorBody.wakeX=dx/dist;cursorBody.wakeY=dy/dist;
  }
  if(entered||waking)clearEffect();
  if(pan)steerPan();
  if(!effect&&(entered||dist>0))rest();
  pointer.style.transform='translate3d('+point.x+'px,'+point.y+'px,0)';
  if(followRipple.checked&&!touch&&waves.length){
    for(const wave of waves)positionWave(wave,e);
  }
  if(pan){
    lastTarget=e.target;mode=identify(e.target);aim(cursorBody,mode);wake();
  }else if(waking||heldState!==held?.state||lastTarget!==e.target||root.classList.contains('live-pointer')!==showLocalPointer())evaluate(e.target);
  else if(custom)wake();
}
function clearWheel(){
  clearTimeout(wheelTimer);wheelMode='';
  burst=0;
}
$('rollX').addEventListener('wheel',e=>{
  if(e.ctrlKey||e.deltaX||!e.deltaY)return;
  e.preventDefault();
  $('rollX').scrollLeft+=e.deltaY*(e.deltaMode===1?32:e.deltaMode===2?260:1);
},{passive:false});
document.addEventListener('wheel',e=>{
  if(e.deltaX||e.deltaY){copyPress=null;retireShortcut(performance.now());wake()}
  if(!custom||!morph.checked||e.ctrlKey||down||pan||(!e.deltaX&&!e.deltaY))return;
  if(document.activeElement===title&&(e.target===title||typed))return;
  resumeUntil=0;
  const sideways=e.shiftKey||e.target.closest('#rollX');
  const x=sideways&&!e.deltaX?e.deltaY:e.deltaX;
  const horizontal=x&&(sideways||Math.abs(x)>Math.abs(e.deltaY));
  const kind=horizontal?'scrollX':'scrollY',sign=Math.sign(horizontal?x:e.deltaY);
  if(!over)locate(e);
  const delta=Math.abs(horizontal?x:e.deltaY)*(e.deltaMode===1?32:e.deltaMode===2?500:1);
  const now=performance.now(),gap=now-lastWheel;
  cursorBody.wakeAt=-1e9;
  clearEffect();clearTimeout(wheelTimer);
  const carry=smooth(clamp((210-gap)/90));
  burst=Math.min(3,burst*Math.exp(-gap/145)*carry+delta/100);
  lastWheel=now;wheelX=point.x;wheelY=point.y;wheelMode=kind;wheelSign=sign;evaluate(e.target);
  wheelTimer=setTimeout(()=>{clearWheel();evaluate(document.elementFromPoint(point.x,point.y));rest()},400);
},{passive:true});
function leave(){
  shortcutOn='';outgoing.clear();resuming=typingShortcut=copyPress=null;springValues.duplicate=speed.duplicate=0;
  releasePick();
  if(followRipple.checked)clearWaves();
  pull=null;stopExperiment();
  stopCard();
  endHold();cursorBody.ringAt=cursorBody.wakeAt=-1e9;
  clearEffect();clearWheel();
  if(document.activeElement!==title||!document.hasFocus())clearTyping();
  down=false;over=false;finishDrag();evaluate(null);
}
document.addEventListener('pointermove',locate,{passive:true});
document.addEventListener('pointerover',locate,{passive:true});
// Reserve the bare test surfaces for clicks, leaving menus on editable fields and links.
function clickSurface(e){
  return custom&&morph.checked&&(e.target===zoom||e.target===scene);
}
document.addEventListener('contextmenu',e=>{if(e.button===2&&clickSurface(e))e.preventDefault()});
document.addEventListener('mousedown',e=>{
  if(e.button===1&&pan)e.preventDefault();
  if(e.button!==0||touch)return;
  if(drag)e.preventDefault();
  clickWave(e,false);
});
document.addEventListener('pointerdown',e=>{
  if(!e.isPrimary)return;
  if(e.button===3||e.button===4){
    localCue('navigationOn',e.button===3?-1:1);
    if(typed||resumeUntil)stopTyping();
    return;
  }
  retireShortcut(performance.now());copyPress=null;wake();
  cursorBody.ringEnd=Math.min(cursorBody.ringEnd,performance.now()+116);
  cursorBody.wakeAt=-1e9;
  if(typed||resumeUntil)stopTyping();
  if(effect==='sleep'){clearEffect();evaluate();rest()}
  if(pan){
    clearEffect();evaluate(e.target);rest();
    if(e.button===1){e.preventDefault();return}
  }
  if(e.button===2){
    if(custom&&morph.checked&&!touch)clickWave(e,true);
    return;
  }
  if(e.button===1){
    if(!custom||!morph.checked||down||drag||e.pointerType==='touch')return;
    clearEffect();clearWheel();locate(e);startPan(e.target);
    if(pan)evaluate(e.target);else react('middle');
    return;
  }
  if(e.button!==0)return;
  clearWheel();clearEffect();locate(e);down=true;evaluate(e.target);
  pull=custom&&!reduce.matches&&$('releaseOn').checked&&['dot','link','move','hold','grab','slider','resize'].includes(mode)?
    {...point,a:0,b:0}:null;
  endHold();
  if(custom&&morph.checked&&!touch){
    if((mode==='link'||mode==='dot')&&showLocalPointer()&&!reduce.matches&&$('ctrlDragOn').checked)
      copyPress={...point,ctrl:plainCtrl(e),moved:false};
    if((mode==='link'||mode==='dot')&&$('longPressOn').checked&&!copyPress?.ctrl){
      held={...point,kind:mode};
      holdTimer=setTimeout(()=>{if(held&&down){held.state='longPress';evaluate()}},420);
    }
  }
  // Even a tap completed between frames must leave a visible compression.
  if(custom&&!reduce.matches){
    const now=performance.now();
    motion.run=(.54+.46*motion.run)*smooth(clamp((540-(now-motion.lastPress))/460));
    motion.lastPress=now;
    speed.press=32*(1-.48*motion.run);speed.pop=0;springValues.recoil=speed.recoil=0;catchWheel();
  }
  if(touch)clickWave(e,false);
});
function clearWaves(){
  while(waves.length)waves[0].remove();
}
function syncRipples(){
  followRipple.disabled=!ripple.checked;
  if(!ripple.checked||!custom||nativePointer||reduce.matches)clearWaves();
}
ripple.oninput=syncRipples;
function positionWave(wave,e){
  wave.x=e.clientX;wave.y=e.clientY;
  wave.style.left=e.clientX+'px';wave.style.top=e.clientY+'px';
}
function drawRipple(c,wave,group,now){
  const age=now-wave.start,t=age/(wave.inward?rightMs:470);
  if(t>=1)return false;
  if(t<0)return true;
  const radius=clamp(wave.diameter*1.75,10,25);
  let push=0,overlap=0;
  for(const other of group){
    if(other===wave)continue;
    const elapsed=now-other.start,u=elapsed/(other.inward?rightMs:470);
    if(u<0||u>=.96)continue;
    const reach=radius+clamp(other.diameter*1.75,10,25);
    const near=1-smooth(clamp(Math.hypot(wave.x-other.x,wave.y-other.y)/reach));
    const fade=near*(1-smooth(clamp((u-.32)/.64)));
    const direction=age>elapsed?1:wave.inward===other.inward?-.45:.8;
    push+=direction*fade*smooth(clamp(Math.min(age,elapsed)/95));
    overlap+=fade*(age>elapsed?smooth(clamp(elapsed/65)):1);
  }
  push/=Math.sqrt(1+push*push);
  c.save();
  c.globalAlpha/=1+.55*overlap+.13*overlap*overlap;
  if(wave.inward)rightRing(c,t,wave.diameter,wave.ink,push);
  else{
    const u=1-t,left=u*(.4+.6*u*u);
    c.scale(1.32-1.08*left+.13*push,1.32-1.14*left+.13*push);
    c.globalAlpha*=.62*left;
    c.strokeStyle=wave.ink;c.lineWidth=2;
    c.beginPath();c.arc(0,0,radius-1,0,Math.PI*2);c.stroke();
  }
  c.restore();
  return true;
}
function clickWave(e,inward){
  if(nativePointer||!custom||!ripple.checked||reduce.matches)return;
  if(waves.length>=6)waves[0].remove();
  const wave=document.createElement('canvas');
  Object.assign(wave,{className:'wave',inward,start:performance.now(),
    diameter:cursorBody.value.diameter,ink:inward||mode==='link'?accent:color});
  positionWave(wave,e);
  const c=wave.getContext('2d');
  document.body.append(wave);
  requestAnimationFrame(function tick(now){
    if(!wave.isConnected)return;
    canvasSize(wave,76,76);
    const scale=wave.width/76;
    c.setTransform(scale,0,0,scale,wave.width/2,wave.height/2);
    c.clearRect(-38,-38,76,76);
    if(drawRipple(c,wave,waves,now))requestAnimationFrame(tick);
    else wave.remove();
  });
}
document.addEventListener('pointerup',e=>{
  if(!e.isPrimary)return;
  if(e.button===1&&pan){endPan();return}
  if(e.button!==0)return;
  copyPress=null;
  releasePick();
  endHold();
  if(custom&&down&&!reduce.matches){
    const bounce=(+spring.value/100)**.55,strength=1-.52*clickRun(motion,performance.now());
    if($('releaseOn').checked&&pull&&(pull.a||pull.b)){
      letGo(pull,bounce,strength);
    }else speed.pop=20*bounce*strength;
  }
  pull=null;
  down=false;
  if(touch){leave();return}
  evaluate(document.elementFromPoint(e.clientX,e.clientY));rest();
});
document.addEventListener('pointercancel',leave);
root.addEventListener('pointerleave',()=>{if(!drag)leave()});
window.addEventListener('blur',leave);
document.addEventListener('visibilitychange',()=>{if(document.hidden)leave()});
window.addEventListener('focus',()=>{if(!touch)wake()});
document.addEventListener('keydown',e=>{
  if((e.key==='Tab'||e.key==='Escape')&&(typed||resumeUntil))stopTyping();
  if(e.key==='Tab')leave();
  if(e.key==='Escape'&&held){endHold();evaluate()}
});
document.querySelector('aside').addEventListener('focusin',()=>{if(!over)evaluate()});
function selectMode(on){
  if(!on){play(false);clearTyping();clearWheel();clearEffect();endHold();cursorBody.ringAt=-1e9}
  custom=on;syncRipples();$('morph').setAttribute('aria-checked',on);
  $('morph').querySelector('span').textContent=on?tr('Включён'):tr('Выключен');evaluate();
  rest();
}
$('morph').onclick=()=>selectMode(!custom);
function nameButton(el,name){el.setAttribute('aria-label',name);el.title=name}
function setTheme(light){
  root.classList.toggle('light',light);
  if($('adaptiveOn').checked)setOutline(outline);
  nameButton($('theme'),light?tr('Тёмная тема'):tr('Светлая тема'));
}
$('theme').onclick=()=>setTheme(!root.classList.contains('light'));
const sliders=[...document.querySelectorAll('input[type=range]')];
const originalPalette=$('custom').closest('.palette'),accentPalette=$('accentPalette'),diskPalette=$('diskPalette');
for(const palette of [accentPalette,diskPalette]){
  for(const child of originalPalette.children)palette.append(child.cloneNode(true));
  const picker=palette.querySelector('input');
  picker.id=palette===diskPalette?'customDisk':'customAccent';
  picker.setAttribute('aria-label',palette===diskPalette?tr('Свой цвет ореола'):tr('Свой цвет акцента'));
}
diskPalette.firstElementChild.style.setProperty('--color','#959595');
diskPalette.firstElementChild.setAttribute('aria-label',tr('Серый'));
diskPalette.children[3].style.setProperty('--color','#161616');
diskPalette.children[3].setAttribute('aria-label',tr('Чёрный'));
const luma=([r,g,b])=>299*r+587*g+114*b;
function setOutline(value){
  outline=value;
  const adaptive=$('adaptiveOn');
  if(value!=='auto')adaptive.checked=false;
  const a=luma(normalRGB),b=luma(activeRGB);
  const lightGround=$('bench').hidden?root.classList.contains('light'):$('monitor').dataset.ground==='light';
  const auto=adaptive.checked?(lightGround?'#101010':'#ffffff'):
    Math.min(a,b)<55000&&Math.max(a,b)>210000?'#767676':a+b>=300000?'#000000':'#ffffff';
  borderColor=outline==='auto'?auto:outline;
  opposing=outline==='auto'&&borderColor==='#767676';
  borderRGB=borderColor.match(/\w\w/g).map(n=>parseInt(n,16));
  $('autoOutline').style.setProperty('--resolved',auto);
  let preset=false;
  for(const button of document.querySelectorAll('[data-outline]')){
    const chosen=button.dataset.outline===value;
    button.setAttribute('aria-pressed',chosen);preset||=chosen;
  }
  const picker=$('customOutline');
  picker.value=borderColor;
  picker.parentNode.classList.toggle('chosen',!preset);
  picker.parentNode.style.setProperty('--color',borderColor);
  picker.parentNode.style.setProperty('--contrast',luma(borderRGB)>=150000?'#161616':'white');
  picker.parentNode.title=tr('Свой цвет контура · ')+borderColor.toUpperCase();
  previewDirty=true;
  thumbnails();wake();
}
for(const button of document.querySelectorAll('[data-outline]'))button.onclick=()=>setOutline(button.dataset.outline);
$('customOutline').oninput=e=>setOutline(e.target.value);
function tint(palette,value){
  const rgb=value.match(/\w\w/g).map(n=>parseInt(n,16));
  if(palette===originalPalette){color=value;normalRGB=rgb;root.style.setProperty('--cursor',value)}
  else if(palette===diskPalette)diskColor=value;
  else{accent=value;activeRGB=rgb;root.style.setProperty('--cursorAccent',value)}
  palette.parentElement.querySelector('output').value=value.toUpperCase();
  palette.querySelector('input').value=value;
  let preset=false;
  for(const button of palette.querySelectorAll('button')){
    const chosen=button.style.getPropertyValue('--color').trim()===value;
    button.setAttribute('aria-pressed',chosen);preset||=chosen;
  }
  palette.querySelector('.custom').classList.toggle('chosen',!preset);
  previewDirty=true;
  if(activeRGB&&palette!==diskPalette)setOutline(outline);
  wake();
}
for(const palette of [originalPalette,accentPalette,diskPalette]){
  for(const button of palette.querySelectorAll('button'))button.onclick=()=>tint(palette,button.style.getPropertyValue('--color').trim());
  palette.querySelector('input').oninput=e=>tint(palette,e.target.value);
}
function settings(){
  syncRipples();
  for(const input of document.querySelectorAll('#haloOptions input,#diskPalette input,#diskPalette button'))input.disabled=!$('diskOn').checked;
  for(const input of $('sleepTiming').querySelectorAll('input'))input.disabled=!sleepOn.checked;
  $('sleepHint').textContent=sleepOn.checked?tr('Через ')+sleepDelay.value+tr(' с'):tr('Выключен');
  for(const input of sliders){
    input.style.setProperty('--progress',100*(input.value-input.min)/(input.max-input.min)+'%');
    const unit=[duration,typingDelay,typingStartDelay,$('followDelay')].includes(input)?tr(' мс'):input===typingThreshold?tr(' симв.'):input===sleepDelay?tr(' с'):
      ['size','gap','edge','diskSize','trailSize'].includes(input.id)?' px':' %';
    document.querySelector('output[for="'+input.id+'"]').value=input.value.replace('.',root.lang==='en'?'.':',')+unit;
  }
  evaluate();
}
const tabs=[...document.querySelectorAll('.tabs button')];
for(const tab of tabs)tab.onclick=()=>{
  stopExperiment();
  if(study)play(false);
  $('panels').scrollTop=0;
  for(const b of tabs){
    b.setAttribute('aria-pressed',b===tab);
    $(b.getAttribute('aria-controls')).hidden=b!==tab;
  }
  $('panelTitle').textContent=tab.dataset.title;
  if(tab.getAttribute('aria-controls')==='effectsPanel'&&$('bench').hidden)setTest(false);
  if(!app && $('playground').hidden){
    if(tab.getAttribute('aria-controls')==='timingPanel')showPose('typing');
    else if(tab.getAttribute('aria-controls')==='effectsPanel')showPose('reaction');
    else if(tab.getAttribute('aria-controls')!=='systemPage')gallery('state');
  }
  if(!$('motionPanel').hidden&&!$('bench').hidden&&!demoTimer?.pair&&!reduce.matches&&!binding)play(true);
  evaluate();
};
const motionHints={
  all:'Выбери настройку, чтобы увидеть её в движении.',
  context:'При выключенном морфинге остаётся точка.',
  feel:'Смотри, как капля меняет направление и тормозит на поворотах.',
  duration:'Чем больше время, тем дольше точка меняет форму.',
  spring:'Отскок виден в конце перехода, когда форма возвращается к своему размеру.',
  dotDeform:'Точка вытягивается при разгоне и собирается на поворотах.',
  otherDeform:'Сдвинь ползунок, чтобы увидеть растяжение и возврат в покой.',
  followDelay:'Чем больше задержка, тем дольше дополнительные элементы догоняют точку.',
  stretch:'Чем выше инерция, тем позже хвост поворачивает вслед за точкой.',
  scrollSize:'Длина меняется по обеим осям прокрутки.'
};
function motionSequence(control){
  if(!morph.checked)return ['dot'];
  if(control==='scrollSize')return ['scrollY','scrollX','dot'];
  if(control==='followDelay')return ['working'];
  if(control==='otherDeform')return [app==='ae'?'aeLayerMove':app==='pr'?'prSlip':'move'];
  if(app&&!['stretch','dotDeform','feel'].includes(control))return app==='ae'?
    ['aeHandPointSlider','aeResizeHorizontal','aeTextEdit','aeResizeHorizontal']:
    ['prRazor','prRazorNA','prRazor','prIn','prRollingTrim','prOut','prIn','prSlip','prSlide','prSlip'];
  if(['feel','dotDeform','stretch'].includes(control))return ['dot','link'];
  return ['text','resizeEdge','move','dot','scrollY','dot'];
}
function focusMotion(input){
  if(!study||!(input.id in motionHints))return;
  const sequence=motionSequence(input.id);
  const stopped=study.control==='otherDeform'||study.control==='followDelay';
  const once=input.id==='otherDeform'||input.id==='followDelay';
  study.control=input.id;
  study.still=false;
  if(once)study.stopAt=study.time+(input.id==='followDelay'?1.25:.95);
  if(stopped&&!once||!sequence.includes(study.tools?toolKind():previewMode)){
    cancelPreview(demoTimer);
    demoIndex=-1;
    demoTimer.run();
  }else evaluate();
  if(once)cancelPreview(demoTimer);
}
$('motionPanel').addEventListener('focusin',e=>focusMotion(e.target));
$('motionPanel').addEventListener('input',e=>focusMotion(e.target));
$('tryMotion').onclick=()=>{
  if($('bench').hidden)setTest(false);
  if(!study)play(true);
};
function playbackLabels(on,pair){
  $('demo').setAttribute('aria-pressed',on);
  nameButton($('demo'),on?tr('Остановить показ'):tr('Показать переходы'));
  $('monitor').classList.toggle('paired',!!pair&&on);
  if($('pair')){
    $('pair').querySelector('span').textContent=on&&pair?tr('Остановить'):tr('Два состояния');
    nameButton($('pair'),on&&pair?tr('Остановить показ пары'):tr('Переход между двумя состояниями'));
  }
}
function play(on,pair=null){
  if(experiment?.click||experiment?.card||experiment?.dotDemo)stopExperiment();
  typingPreview='';
  if(reactionTimer||loops(shown)){
    cancelPreview(reactionTimer);reactionTimer=0;
    if(effects.includes(shown)||demos[shown])shown='dot';
  }
  cancelPreview(demoTimer);demoTimer=0;
  study=on&&!pair&&!$('motionPanel').hidden&&!reduce.matches?
    {...pointerState(),time:0,travel:0,control:morph.checked?'all':'context'}:null;
  $('motionHint').hidden=!study;
  $('tryMotion').hidden=!!study;
  $('toolHint').hidden=$('toolPlay').hidden=!app||!!study;
  $('demo').hidden=!!app&&!study;
  playbackLabels(on,pair);
  if(on){
    demoIndex=pair||study?-1:0;
    function next(){
      const sequence=study?motionSequence(study.control):pair||poses;
      if(study)study.tools=!!app&&sequence[0].startsWith(app);
      demoIndex=(demoIndex+1)%sequence.length;
      const state=sequence[demoIndex];
      demoStart=previewClock();
      demoTimer=previewAfter(next,+duration.value+(study?285:550));
      demoTimer.pair=!!pair;
      const scroll=app&&pair?.find(k=>k==='scrollX'||k==='scrollY');
      if(scroll){
        demoTimer.scroll=scroll;
        demoTimer.toScroll=state===scroll;
        const lens=pair.find(isLens);
        const index=lens?tools[app].length+adobeTools[app].findIndex(row=>row[0]===lens):6;
        selectTool(index,pair.includes(app+'ZoomOut'),true);
        toolEnd=demoStart+zoomRise;
      }else if(app&&(!study||study.tools)){
        const quick=state===app+'ZoomOut'?6:tools[app].findIndex(row=>row[0]===state);
        const index=quick<0?tools[app].length+adobeTools[app].findIndex(row=>row[0]===state):quick;
        selectTool(index,state===app+'ZoomOut',true);
        if(study&&displayedTool===state&&toolStart<demoStart)previousTool='';
      }else previewMode=state;
      evaluate();
    }
    next();
  }else evaluate();
}
$('demo').onclick=()=>play(!demoTimer);
$('liveHalo').oninput=({target:input})=>{
  settings();
  if(app||$('bench').hidden)return;
  showPose('dot');
  if(!input.checked||reduce.matches)return;
  experiment={input,dotDemo:true,label:input.closest('label').querySelector('span').firstChild.textContent,
    pose:body(),track:pointerState(),start:previewClock()};
  evaluate();
};
for(const el of [...sliders,morph,$('diskOn'),shadowOn])el.oninput=()=>{
  if(el===morph){
    if(!morph.checked){clearTyping();clearEffect();endHold();cursorBody.ringAt=-1e9;if(!study)play(false)}
    rest();
  }
  if(['edge','scrollSize','size','gap','hoverSize','trailSize'].includes(el.id))thumbnails();
  if(el===sleepDelay){if(effect==='sleep')clearEffect();rest()}
  if(typingPreview&&el.closest('#typingTiming'))play(false);
  const preview=previewMode==='typing'&&(el===radius||el.id==='gap')?'typing':el.closest('[data-preview]')?.dataset.preview;
  if(preview&&!demoTimer?.pair&&!study)showPose(preview);
  settings();
};
for(const input of [typingThreshold,typingStartDelay,typingDelay])input.onchange=()=>{
  if(app||!$('playground').hidden)return;
  showPose('dot');
  const reached=previewClock(),start=reached+typingStartDelay.valueAsNumber,end=reached+typingDelay.valueAsNumber;
  function preview(){
    const now=previewClock();
    reactionTimer=nextTypingChange(now,start,end,preview,previewAfter);
    typingPreview=now>=end?'':now<start?'dot':'typing';
    evaluate();
  }
  preview();
};
sleepDelay.onchange=()=>{
  if(!app&&$('playground').hidden){showPose('reaction');previewReaction('sleep')}
};
for(const el of reactionChecks)el.oninput=()=>{
  if(el===sleepOn||el.id==='idleOn'){
    if(!sleepOn.checked){
      cursorBody.wakeAt=-1e9;
      if(effect==='sleep')clearEffect();
    }
    settings();rest();return;
  }
  if(!el.checked){
    if(el.id==='longPressOn'){endHold();cursorBody.ringAt=-1e9}
    if(el.id==='wakeOn')cursorBody.wakeAt=-1e9;
  }
  evaluate();
};
$('trySleep').onclick=()=>{if(app||!$('playground').hidden)setTest(false);showReactionGroup(2);previewReaction('sleep')};
function position(cx,cy,width){
  const W=scene.clientWidth,H=scene.clientHeight;
  const size=clamp(width,Math.min(100,W*.32),Math.min(W,H)-38);
  const half=size/2+15;
  const x=clamp(cx,half,W-half),y=clamp(cy,half,H-half);
  art.style.left=100*x/W+'%';art.style.top=100*y/H+'%';art.style.width=size+'px';
  layout={x:x/W,y:y/H,size:size/Math.min(W,H)};
}
function geometry(){
  return {x:art.offsetLeft,y:art.offsetTop,size:art.offsetWidth};
}
art.addEventListener('pointerdown',e=>{
  if(!e.isPrimary||e.button!==0)return;
  // Mouse presses also use mousedown to start the ripple.
  if(e.pointerType==='touch')e.preventDefault();
  const corner=e.target.dataset.corner;
  drag={...geometry(),el:e.target,id:e.pointerId,x0:e.clientX,y0:e.clientY,
    dx:corner?.includes('e')?1:corner?.includes('w')?-1:0,dy:corner?.includes('s')?1:corner?.includes('n')?-1:0};
  art.setPointerCapture(e.pointerId);art.classList.add('held');
});
art.addEventListener('pointermove',e=>{
  if(!drag||e.pointerId!==drag.id)return;
  let d=drag,dx=e.clientX-d.x0,dy=e.clientY-d.y0;
  if(!d.dx&&!d.dy){position(d.x+dx,d.y+dy,d.size);return}
  const X=d.x-d.dx*d.size/2,Y=d.y-d.dy*d.size/2;
  const room=(pos,total,dir)=>dir?(dir>0?total-pos:pos)-16:2*Math.min(pos-16,total-pos-16);
  const limit=Math.min(room(X,scene.clientWidth,d.dx),room(Y,scene.clientHeight,d.dy));
  const size=clamp(d.size+(dx*d.dx+dy*d.dy)/(Math.abs(d.dx)+Math.abs(d.dy)),Math.min(100,limit),limit);
  position(X+d.dx*size/2,Y+d.dy*size/2,size);
});
function finishDrag(){
  if(!drag)return;
  const id=drag.id;drag=null;art.classList.remove('held');
  if(art.hasPointerCapture(id))art.releasePointerCapture(id);
}
art.addEventListener('pointerup',finishDrag);
art.addEventListener('lostpointercapture',()=>{if(drag){finishDrag();down=false;evaluate()}});
art.onkeydown=e=>{
  const key=e.key,delta=e.shiftKey?24:6,{x,y,size}=geometry();
  if(key.startsWith('Arrow')){
    position(x+(key==='ArrowRight'?delta:key==='ArrowLeft'?-delta:0),y+(key==='ArrowDown'?delta:key==='ArrowUp'?-delta:0),size);
  }else if(['+','=','-'].includes(key))position(x,y,size+(key==='-'?-delta:delta));
  else return;
  e.preventDefault();
};
const samples=[['Коралл','FF7166'],['Персик','FFAE7F'],['Мёд','F7CC65'],['Лайм','B9D873'],['Мята','77C6AE'],['Волна','58ABCB'],['Небо','80AEFD'],['Сирень','BD9DEE'],['Роза','ED8FB4'],['Графит','352F37']];
samples.forEach(([name,hex],i)=>{
  const row=document.createElement('div'),chip=document.createElement('span'),code=document.createElement('span');
  row.style.setProperty('--sw','#'+hex);row.textContent=name;code.textContent='#'+hex;row.append(code);
  chip.style.background='#'+hex;chip.style.color=i===9?'white':'#251f21';chip.textContent=String(i+1).padStart(2,'0');
  $('rollY').append(row);$('rollX').append(chip);
});
function flower(){
  const canvas=document.createElement('canvas'),c=canvas.getContext('2d');
  canvas.width=canvas.height=1024;c.translate(512,512);
  const gradient=c.createLinearGradient(-90,-270,140,365);
  gradient.addColorStop(0,'#ff7464');gradient.addColorStop(.52,'#d94f4d');gradient.addColorStop(1,'#211d24');
  c.beginPath();
  for(let i=0;i<6;i++){
    c.moveTo(0,0);c.lineTo(0,-267);c.rotate(Math.PI/3);
  }
  c.lineCap='round';c.lineWidth=350;c.strokeStyle='white';c.stroke();
  c.lineWidth=286;c.strokeStyle=gradient;c.stroke();
  disc(c,0,0,123,'white');disc(c,0,0,92,'#221e23');
  return canvas.toDataURL();
}
$('bloom').src=flower();
const objects=[...art.querySelectorAll('img')];
function updateDownload(){
  $('download').href=objects[shape].src;
  $('download').download=['hypr-bloom','hypr-knot','hypr-flower','hypr-spring'][shape]+'.png';
}
updateDownload();
$('change').onclick=()=>{
  objects[shape].hidden=true;shape=(shape+1)%objects.length;
  const next=objects[shape];next.hidden=false;updateDownload();
  if(!reduce.matches)next.animate([{transform:'scale(.64) rotate(-17deg)',opacity:.3},{transform:'scale(1.05) rotate(2deg)',offset:.68},{transform:'none'}],{duration:420,easing:'cubic-bezier(.22,.74,.34,1)'});
};
function expand(on){
  document.body.classList.toggle('focus',on);
  document.querySelector('header').inert=on;
  nameButton($('expand'),on?tr('Свернуть'):tr('Развернуть'));
  $('expand').focus({preventScroll:true});
}
$('expand').onclick=()=>expand(!document.body.classList.contains('focus'));
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&document.body.classList.contains('focus'))expand(false)});
function fitTitle(){
  title.style.fontSize='';title.style.overflowY='hidden';
  let size=parseFloat(getComputedStyle(title).fontSize);
  const height=title.clientHeight;
  title.style.height=height+'px';
  for(let n=0;n<18&&title.scrollHeight>height+1&&size>17;n++){
    size*=.925;title.style.fontSize=size+'px';
  }
  if(title.scrollHeight>height+1)title.style.overflowY='auto';
}
function fit(){title.style.height='';fitTitle()}
function nextTypingChange(now,start,end,refresh,schedule=setTimeout){
  const next=now<start?Math.min(start,end):end;
  return now<end?schedule(refresh,Math.ceil(next-now)):0;
}
function clearTyping(expired=false){
  clearTimeout(typeTimer);typed=typeTimer=typeEnd=0;typeStart=Infinity;
  if(!expired)resumeUntil=0;
}
function stopTyping(expired=false){
  clearTyping(expired);evaluate();rest();
}
function refreshTyping(){
  const now=performance.now();
  if(now>=typeEnd){stopTyping(true);return}
  if(now>=typeStart)resumeUntil=typeEnd+650;
  typeTimer=nextTypingChange(now,typeStart,typeEnd,refreshTyping);
  evaluate();
}
title.addEventListener('keydown',e=>{
  if(e.ctrlKey||e.altKey||e.metaKey||e.shiftKey||e.isComposing)return;
  if((wheelMode||effect)&&['Backspace','Delete','Enter'].includes(e.key)){clearWheel();clearEffect();evaluate()}
});
title.oninput=e=>{
  if(e.inputType==='insertText')retireShortcut(performance.now());
  if(wheelMode){clearWheel();evaluate()}
  fit();
  if(e.isComposing||!custom||!morph.checked)return;
  const now=performance.now();
  if(now>=typeEnd)clearTyping(true);
  if(e.inputType==='insertText'&&e.data){
    if(effect){clearEffect();evaluate()}
    if(!typed&&now<resumeUntil){
      typed=typingThreshold.valueAsNumber;
      typeStart=now;
    }
    typed+=Array.from(e.data).length;
    if(typed>=typingThreshold.valueAsNumber&&typeStart===Infinity)typeStart=now+typingStartDelay.valueAsNumber;
  }else if(['deleteContentBackward','deleteContentForward','insertLineBreak','insertParagraph'].includes(e.inputType)){
    if(typed<typingThreshold.valueAsNumber)return;
  }else{
    stopTyping();return;
  }
  typeEnd=now+typingDelay.valueAsNumber;
  clearTimeout(typeTimer);rest();refreshTyping();
};
title.onblur=()=>{stopTyping();if(!title.value.trim()){title.value=title.defaultValue;fit()}};
function measure(){
  if(canvasSize(pointer,192,192)&&showLocalPointer())draw(pointer,false,performance.now());
  if(canvasSize(zoom,zoom.clientWidth,zoom.clientHeight)&&zoom.width&&zoom.height)
    draw(zoom,true,performance.now());
  if(!$('playground').hidden){
    if(layout)position(layout.x*scene.clientWidth,layout.y*scene.clientHeight,layout.size*Math.min(scene.clientWidth,scene.clientHeight));
    fit();
  }
  previewDirty=true;wake();
}
const observer=new ResizeObserver(measure);observer.observe(scene);observer.observe($('monitor'));
window.addEventListener('resize',measure);
reduce.addEventListener('change',()=>{if(study&&reduce.matches)play(false);syncRipples();evaluate();rest()});
document.fonts.ready.then(fit);
tint(originalPalette,color);tint(accentPalette,accent);tint(diskPalette,diskColor);settings();measure();

const host=window.chrome?.webview;
// The native overlay sees the original wheel axis. Send the test rail in physical client pixels.
function syncScrollRail(){
  const r=$('rollX').getBoundingClientRect();
  const bounds=r.width&&r.height&&!document.querySelector('dialog[open]')
    ?[r.left,r.top,r.right,r.bottom].map(v=>Math.round(v*devicePixelRatio)):null;
  host.postMessage({type:'scrollRail',bounds});
}
if(host){
  const railObserver=new ResizeObserver(()=>{
    syncScrollRail();
    for(const a of $('playground').getAnimations())a.finished.then(syncScrollRail,()=>{});
  });
  railObserver.observe($('rollX'));
  window.addEventListener('scroll',syncScrollRail);
  window.addEventListener('resize',syncScrollRail);
  const dialogs=new MutationObserver(syncScrollRail);
  for(const d of document.querySelectorAll('dialog'))dialogs.observe(d,{attributeFilter:['open']});
  // Only the native overlay can be excluded from captures of the settings window.
  const captureOptions=[$('hideScreenshots'),$('hideVideo')];
  function syncPointer(){
    const native=captureOptions.some(input=>input.checked&&!input.disabled);
    if(native===nativePointer)return;
    nativePointer=native;
    syncRipples();
    if(showLocalPointer())draw(pointer,false,performance.now());
    root.classList.toggle('live-pointer',showLocalPointer());
  }
  document.addEventListener('hypr-settings',syncPointer);
  const supportObserver=new MutationObserver(syncPointer);
  for(const input of captureOptions)supportObserver.observe(input,{attributeFilter:['disabled']});
  syncPointer();
  $('bindAdobe').disabled=false;
  $('bindAdobe').onclick=()=>{
    if(binding){cancelBinding();return}
    if(study)play(false);
    if(boundTools.has(toolKind())){host.postMessage({type:'unbindAdobe',kind:toolKind()});return}
    binding=toolKind();
    showBinding('armed');
    host.postMessage({type:'bindAdobe',kind:binding});
  };
  const startup=$('startup');
  host.addEventListener('message',e=>{
    const data=e.data;
    if(data?.type==='binding'){
      if(Array.isArray(data.bound))boundTools=new Set(data.bound);
      if(app&&data.kind===toolKind()&&(data.kind===binding||data.status==='removed'))showBinding(data.status,data.error);
      return;
    }
    if(data?.type!=='state')return;
    if(data.settings&&typeof data.settings==='object')window.hyprStudio.restore(data.settings);
    if(typeof data.startup==='boolean'){startup.checked=data.startup;startup.disabled=false}
    if(data.error){
      $('error').textContent=String(data.error);
      $('notice').hidden=false;
    }
  });
  $('dismiss').onclick=()=>$('notice').hidden=true;
  startup.onchange=()=>{
    startup.disabled=true;
    host.postMessage({type:'startup',enabled:startup.checked});
  };
  $('download').onclick=e=>{
    e.preventDefault();
    host.postMessage({type:'download',data:objects[shape].src});
  };
}else{
  document.addEventListener('keydown',e=>{
    if(e.isComposing||e.metaKey||e.target.closest?.('input,textarea,select,dialog,[contenteditable]'))return;
    const mods=(e.altKey?1:0)|(e.ctrlKey?2:0)|(e.shiftKey?4:0);
    if(mods===hotkeyMods&&virtualKey(e.code)===hotkeyKey&&$('hotkeyOn').checked){
      e.preventDefault();
      if(!e.repeat){selectMode(!custom);window.hyprStudio.save()}
    }
  });
}
