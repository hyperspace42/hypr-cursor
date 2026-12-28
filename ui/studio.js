// Preview controls only affect the large canvas, never the active desktop cursor.
;(()=>{
  const monitor=$('monitor');
  monitor.insertAdjacentHTML('beforeend',`
    <div id="previewBar">
      <div id="rates" role="group" aria-label="Скорость предпросмотра">
        <button data-rate=".25" title="В четыре раза медленнее" aria-pressed="false">¼×</button>
        <button data-rate=".5" title="Вдвое медленнее" aria-pressed="false">½×</button>
        <button data-rate="1" title="Обычная скорость" aria-pressed="true">1×</button>
      </div>
      <button id="pair" aria-controls="pairMenu" aria-expanded="false" title="Переход между двумя состояниями">
        <svg viewBox="0 0 24 24"><circle cx="4.5" cy="12" r="2.8"/><path d="M10 12h10m-4-4 4 4-4 4"/></svg>
        <span>Два состояния</span>
      </button>
      <div id="edits" role="group" aria-label="Изменения настроек">
        <button id="compare" aria-pressed="false" title="Показать предыдущие настройки" disabled>
          <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="8.5"/><path d="M12 3.5a8.5 8.5 0 0 1 0 17Z" fill="currentColor"/></svg>
          <span>Сравнить</span>
        </button>
        <button id="undo" aria-label="Отменить изменение" title="Отменить изменение · Ctrl + Z" aria-keyshortcuts="Control+z" disabled>
          <svg viewBox="0 0 24 24"><path d="m8 4-5 5 5 5M3 9h11a6 6 0 0 1 0 12h-2"/></svg>
        </button>
      </div>
    </div>
    <div id="pairMenu" role="group" aria-label="Выбор перехода" hidden>
      <span>Переход по кругу</span>
      <button id="closePair" aria-label="Закрыть выбор перехода"><svg viewBox="0 0 24 24"><path d="m6 6 12 12M6 18 18 6"/></svg></button>
      <label>Из<select id="pairFrom"></select></label>
      <label>В<select id="pairTo"></select></label>
      <button id="playPair">Запустить</button>
    </div>`);

  const rates=[...$('rates').children];
  rates.forEach((button,i)=>button.onclick=()=>{
    mark(rates,i);
    previewSpeed(+button.dataset.rate);
  });
  const pair=$('pair'),menu=$('pairMenu'),from=$('pairFrom'),to=$('pairTo'),run=$('playPair');
  const pairs={};
  function hidePair(){
    menu.hidden=true;pair.setAttribute('aria-expanded',false);
  }
  function validate(){
    run.disabled=from.value===to.value;
    run.textContent=run.disabled?'Выбери другое состояние':'Запустить';
  }
  pair.onclick=()=>{
    if(!menu.hidden){hidePair();return}
    if(monitor.classList.contains('paired')){play(false);return}
    const options=app?adobeTools[app]:Object.entries(labels);
    const current=app?toolKind():previewMode;
    const fallback=app?(app==='ae'?'aePen':'prRazor'):'text';
    const initial=current===fallback?(app?app+'Hand':'typing'):fallback;
    const selected=pairs[app]||[current,initial];
    for(const [index,el] of [from,to].entries()){
      el.replaceChildren(...options.map(([kind,name])=>new Option(name,kind)));
      if([...el.options].some(o=>o.value===selected[index]))el.value=selected[index];
    }
    validate();menu.hidden=false;pair.setAttribute('aria-expanded',true);from.focus();
  };
  from.onchange=to.onchange=validate;
  run.onclick=()=>{
    if(run.disabled)return;
    pairs[app]=[from.value,to.value];
    hidePair();pair.focus();play(true,pairs[app]);
  };
  $('closePair').onclick=()=>{hidePair();pair.focus()};
  document.addEventListener('pointerdown',e=>{if(!e.target.closest('#pair,#pairMenu'))hidePair()},true);
  document.addEventListener('keydown',e=>{
    if(e.key==='Escape'&&!menu.hidden){hidePair();pair.focus();e.preventDefault()}
  });

  const tabsToAnimate='.tabs button,.switch button,#families button,#effectGroups button,#library [aria-controls]';
  document.addEventListener('click',e=>{
    const button=e.target.closest(tabsToAnimate);
    if(!button||reduce.matches)return;
    const next=button.getAttribute('aria-controls');
    const target=next?$(next):button.closest('#families')?families[family][0].parentNode:
      $('bench').hidden?$('playground'):$('bench');
    if(!target||target.hidden)return;
    target.animate([{opacity:.55,transform:'translateY(4px)'},{opacity:1,transform:'none'}],
      {duration:255,easing:'cubic-bezier(.18,.78,.28,1)'});
  });

  const checks=[...new Set([morph,$('diskOn'),$('ripple'),$('aeOn'),$('prOn'),$('hotkeyOn'),
    ...reactionChecks,...document.querySelectorAll('input[type=checkbox][data-setting]')])];
  const undo=$('undo'),compare=$('compare'),edits=[];
  const keep=new Set(['hotkeyOn','hotkeyKey','hotkeyMods','excluded','batterySaver','gamePause','hideCapture','enabled']);
  let last=host?null:snapshot(),queued=0,gesture=null,comparing=false;
  function snapshot(){
    const data={profile,textChoice,typingChoice,color,accent,diskColor,outline,enabled:custom,
      light:root.classList.contains('light'),feel:$('feel').value,hotkeyMods,hotkeyKey,excluded:excluded.slice()};
    for(const input of sliders)data[input.id]=input.valueAsNumber;
    for(const input of checks)data[input.id]=input.checked;
    return data;
  }
  function applyControls(data){
    for(const input of sliders){
      const value=data[input.id];
      if(Number.isFinite(value)&&input.valueAsNumber!==value&&!input.matches(':active'))input.valueAsNumber=value;
    }
    for(const input of checks)if(typeof data[input.id]==='boolean')input.checked=data[input.id];
    if([...$('feel').options].some(o=>o.value===data.feel))$('feel').value=data.feel;
    if(Array.isArray(data.excluded)&&JSON.stringify(data.excluded)!==JSON.stringify(excluded)){
      excluded=data.excluded.slice();renderExcluded();
    }
    if(Number.isInteger(data.hotkeyMods)&&Number.isInteger(data.hotkeyKey)){
      hotkeyMods=data.hotkeyMods;hotkeyKey=data.hotkeyKey;renderHotkey();
    }
    function choice(items,value,current){
      if(!Number.isInteger(value)||!items[value])return current;
      mark(items,value);return value;
    }
    profile=choice(profiles,data.profile,profile);
    textChoice=choice(texts,data.textChoice,textChoice);
    typingChoice=choice(typing,data.typingChoice,typingChoice);
    for(const [palette,value] of [[originalPalette,data.color],[accentPalette,data.accent],[diskPalette,data.diskColor]]){
      if(typeof value==='string'&&/^#[a-f0-9]{6}$/i.test(value)&&palette.querySelector('input').value!==value.toLowerCase())tint(palette,value.toLowerCase());
    }
    setOutline(/^#[a-f0-9]{6}$/i.test(data.outline)?data.outline.toLowerCase():'auto');
    if(typeof data.light==='boolean')setTheme(data.light);
    if(typeof data.enabled==='boolean'&&custom!==data.enabled)selectMode(data.enabled);
    settings();
  }
  function refresh(){
    compare.disabled=undo.disabled=!edits.length;
    compare.setAttribute('aria-pressed',comparing);
    compare.title=comparing?'Вернуть текущие настройки':'Показать предыдущие настройки';
    compare.querySelector('span').textContent=comparing?'Было':'Сравнить';
    document.dispatchEvent(new CustomEvent('hypr-settings',{detail:snapshot()}));
  }
  function restore(data){
    gesture=null;comparing=false;
    boundTools=new Set(Object.keys(data.bindings||{}));
    if(app&&!binding)showBinding();
    applyControls(data);last=snapshot();refresh();
  }
  function applyAppearance(patch){
    const data={...snapshot(),...patch};
    for(const name of keep)delete data[name];
    applyControls(data);
  }
  // Store only changed appearance controls. System toggles and native state remain independent.
  function remember(data){
    const previous=gesture?.initial||last;
    const patch={};
    for(const name in data)if(!keep.has(name)&&data[name]!==previous[name])patch[name]=previous[name];
    if(gesture?.recorded)edits.pop();
    const recorded=Object.keys(patch).length>0;
    if(recorded){
      edits.push(patch);
      if(edits.length>64)edits.shift();
    }
    if(gesture)gesture.recorded=recorded;
  }
  function save(history=true){
    if(queued)cancelAnimationFrame(queued);
    queued=0;
    if(!last||comparing)return;
    const data=snapshot();
    if(JSON.stringify(data)===JSON.stringify(last))return;
    if(history)remember(data);
    host?.postMessage({type:'settings',settings:data});
    last=data;refresh();
  }
  function showPrevious(on){
    if(comparing===on||!edits.length)return;
    if(on)save();
    comparing=on;
    applyAppearance(on?edits.at(-1):last);
    refresh();
  }
  function apply(data){
    showPrevious(false);
    gesture=null;
    applyAppearance(data);save();
  }
  function undoEdit(){
    if(!edits.length)return;
    gesture=null;
    comparing=false;
    applyAppearance(edits.pop());
    save(false);
  }
  compare.onclick=()=>showPrevious(!comparing);
  undo.onclick=undoEdit;
  document.addEventListener('pointerdown',e=>{
    if(!e.target.closest('#compare'))showPrevious(false);
  },true);
  window.addEventListener('blur',()=>showPrevious(false));
  document.addEventListener('keydown',e=>{
    if(e.isComposing||document.querySelector('dialog[open]')||(!$('playground').hidden&&!e.target.closest?.('aside'))||
       e.target.closest?.('textarea,input:not([type=range]):not([type=checkbox]),[contenteditable]'))return;
    if(e.ctrlKey&&!e.altKey&&!e.shiftKey&&!e.metaKey&&(e.code==='KeyZ'||e.key?.toLowerCase()==='z')){
      e.preventDefault();e.stopImmediatePropagation();
      if(!e.repeat)undoEdit();
    }else if(e.key==='Escape'||e.target!==compare)showPrevious(false);
  },true);
  document.addEventListener('input',e=>{
    if(e.target.matches('input[type=range],input[type=color]')){
      if(gesture?.target!==e.target)gesture={target:e.target,initial:last};
      if(!queued)queued=requestAnimationFrame(()=>save());
    }
  });
  document.addEventListener('change',e=>{
    if(e.target.matches('input:not(#startup),#feel')){save();gesture=null}
  });
  document.addEventListener('click',e=>{if(e.target.closest('button'))save()});
  document.addEventListener('keydown',e=>{if(/^[1-3]$/.test(e.key)&&!e.target.closest('textarea'))save()});
  window.hyprStudio={snapshot,save,apply,refresh,restore};
  host?.postMessage({type:'ready'});
})();
