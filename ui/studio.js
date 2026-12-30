// Preview controls only affect the large canvas, never the active desktop cursor.
;(()=>{
  const monitor=$('monitor');
  const grounds=[...$('grounds').children];
  grounds.forEach((button,index)=>button.onclick=()=>{
    mark(grounds,index);
    monitor.dataset.ground=button.dataset.ground;
    if($('adaptiveOn').checked)setOutline(outline);
  });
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

  $('editsDock').append($('edits'));
  $('previewBar').insertBefore($('demo'),$('pair'));
  $('previewBar').insertBefore($('toolPlay'),$('pair'));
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
  const compact=$('compact');
  let restoreTest=false;
  compact.onclick=()=>{
    hidePair();
    const enabled=document.body.classList.toggle('compact');
    if(enabled){
      restoreTest=$('bench').hidden;
      if(restoreTest)setTest(false);
    }else if(restoreTest){
      setTest(true);
    }
    compact.setAttribute('aria-pressed',enabled);
    host?.postMessage({type:'compact',enabled});
  };
  function validate(){
    if(app)for(const [el,other] of [[from,to],[to,from]]){
      const wheel=other.value==='scrollX'||other.value==='scrollY';
      for(const o of el.options){
        const axis=o.value==='scrollX'||o.value==='scrollY';
        o.hidden=axis&&!isZoomTool(other.value)&&!isLens(other.value);
        o.disabled=o.hidden||wheel&&!isZoomTool(o.value)&&!isLens(o.value);
      }
    }
    run.disabled=from.value===to.value;
    run.textContent=run.disabled?tr('Выбери другое состояние'):tr('Запустить');
  }
  pair.onclick=()=>{
    if(!menu.hidden){hidePair();return}
    if(monitor.classList.contains('paired')){play(false);return}
    const options=app?[...adobeTools[app],['scrollY',labels.scrollY],['scrollX',labels.scrollX]]:Object.entries(labels);
    const current=app?toolKind():previewMode;
    const fallback=app?(app==='ae'?'aePen':'prRazor'):'text';
    const initial=current===fallback?(app?app+'Hand':'typing'):fallback;
    const selected=pairs[app]||[current,initial];
    for(const [index,el] of [from,to].entries()){
      el.replaceChildren(...options.map(([kind,name])=>new Option(toolName(kind,name),kind)));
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

  // Move one marker from its current onscreen position, even on a rapid reversal.
  for(const group of document.querySelectorAll('.tabs,.switch,#families,.subtabs')){
    const selected=()=>group.querySelector('button[aria-pressed=true]');
    const marker=document.createElement('i');
    marker.className='tabMark';marker.setAttribute('aria-hidden','true');
    selected().append(marker);
    const observer=new MutationObserver(()=>{
      const button=selected();
      if(!button||button===marker.parentElement)return;
      const from=marker.getBoundingClientRect();
      marker.getAnimations().forEach(a=>a.cancel());
      button.append(marker);
      const to=marker.getBoundingClientRect();
      if(reduce.matches||!from.width||!to.width)return;
      const dx=from.x-to.x,dy=from.y-to.y;
      const vertical=Math.abs(dy)>Math.abs(dx);
      const direction=Math.sign(vertical?dy:dx);
      const travel=Math.hypot(dx,dy);
      marker.animate([
        {transform:'translate('+dx+'px,'+dy+'px) scale('+from.width/to.width+','+from.height/to.height+')'},
        {transform:'none'}
      ],{duration:270+Math.min(travel*.21,105),easing:'cubic-bezier(.23,.82,.22,1.04)'});

      function enter(el,delay=0){
        if(!el||el.hidden)return;
        for(const a of el.getAnimations())if(a.id==='tabEnter')a.cancel();
        const offset=-direction*9;
        el.animate([{opacity:.34,translate:vertical?'0 '+offset+'px':offset+'px 0'},
          {opacity:1,translate:'0 0'}],{id:'tabEnter',duration:310,delay,fill:'backwards',easing:'cubic-bezier(.21,.8,.24,1)'});
      }
      if(group.matches('.switch')){
        if($('bench').hidden)enter($('playground'));
        else {enter($('state'));enter($(app?'appShelf':'windowsShelf'),35)}
      }else if(group.id==='families'){
        enter(family==='reaction'?$('reactionRows'):families[family][0].parentNode);
      }else{
        if(group.matches('.tabs'))enter($('panelTitle'));
        enter($(button.getAttribute('aria-controls')),25);
      }
    });
    observer.observe(group,{subtree:true,attributes:true,attributeFilter:['aria-pressed']});
  }

  const checks=[...new Set([morph,$('diskOn'),$('ripple'),$('aeOn'),$('prOn'),$('hotkeyOn'),
    ...reactionChecks,...document.querySelectorAll('input[type=checkbox][data-setting]')])];
  const undo=$('undo'),compare=$('compare'),edits=[];
  const setLanguage=installLanguages();
  // Capture the shipped controls before restoring the user's preferences.
  const defaults=snapshot();
  const keep=new Set(['language','hotkeyOn','hotkeyKey','hotkeyMods','excluded','batterySaver','gamePause','hideScreenshots','hideVideo','checkUpdates','enabled']);
  let last=null,queued=0,gesture=null,comparing=false;
  if(!host){setLanguage(defaults.language);last=snapshot()}
  $('language').onchange=e=>{
    hidePair();
    setLanguage(e.target.value);
    save(false);
  };
  function snapshot(){
    const data={language:root.lang,typingChoice,color,accent,diskColor,outline,enabled:custom,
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
    if(Number.isInteger(data.typingChoice)&&typing[data.typingChoice]){
      typingChoice=data.typingChoice;
      mark(typing,typingChoice);
    }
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
    compare.title=comparing?tr('Вернуть текущие настройки'):tr('Показать предыдущие настройки');
    compare.querySelector('span').textContent=comparing?tr('Было'):tr('Сравнить');
    document.dispatchEvent(new CustomEvent('hypr-settings',{detail:snapshot()}));
  }
  function restore(data){
    gesture=null;comparing=false;
    setLanguage(data.language||'en');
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
  const prompt=$('resetPrompt');
  $('reset').onclick=()=>{
    showPrevious(false);
    const tab=tabs.find(b=>b.getAttribute('aria-pressed')==='true');
    const section=tab.getAttribute('aria-controls')==='effectsPanel'?
      effectGroups.find(b=>b.getAttribute('aria-pressed')==='true'):tab;
    const panel=$(section.getAttribute('aria-controls'));
    const name=section.dataset.title||section.getAttribute('aria-label')||section.textContent.trim();
    $('resetTitle').textContent=tr('Сбросить «{name}»?').replace('{name}',name);
    $('resetNote').textContent=tr(panel.id==='systemPage'?
      'Сбросятся горячая клавиша, пауза в играх, экономия заряда, проверка обновлений и настройки захвата. Автозапуск и исключения сохранятся.':
      'Только настройки этой вкладки вернутся к исходным значениям.');
    $('confirmReset').onclick=()=>{
      prompt.close();
      const data=snapshot();
      const extra={stylePanel:['color','accent','diskColor','outline'],systemPage:['hotkeyMods','hotkeyKey']};
      for(const key of Object.keys(defaults)){
        if(panel.contains($(key))||extra[panel.id]?.includes(key))data[key]=defaults[key];
      }
      gesture=null;
      applyControls(data);
      save();
    };
    prompt.showModal();
  };
  $('cancelReset').onclick=()=>prompt.close();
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
  host?.addEventListener('message',({data})=>{
    if(data?.type==='inputLanguage'&&typeof data.code==='string'&&/^[A-Z]{2}$/.test(data.code))
      localCue('languageOn',data.code);
  });
  host?.postMessage({type:'ready'});
})();
