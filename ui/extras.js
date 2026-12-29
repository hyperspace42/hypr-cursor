let excluded=[],hotkeyMods=7,hotkeyKey=70;
function virtualKey(code){
  return /^Key[A-Z]$/.test(code)?code.charCodeAt(3):
    /^Digit\d$/.test(code)?code.charCodeAt(5):/^Numpad\d$/.test(code)?96+Number(code.slice(-1)):
    /^F\d+$/.test(code)?111+Number(code.slice(1)):0;
}
function renderHotkey(){
  const keys=[];
  if(hotkeyMods&2)keys.push('Ctrl');
  if(hotkeyMods&1)keys.push('Alt');
  if(hotkeyMods&4)keys.push('Shift');
  keys.push(hotkeyKey>=112?'F'+(hotkeyKey-111):hotkeyKey>=96?'Num '+(hotkeyKey-96):String.fromCharCode(hotkeyKey));
  const label=document.getElementById('hotkeyText');
  label.replaceChildren();
  for(const key of keys){
    if(label.childElementCount)label.append(' + ');
    const k=document.createElement('kbd');k.textContent=key;label.append(k);
  }
  document.getElementById('hotkeyOn').setAttribute('aria-label',tr('Переключать курсор по ')+keys.join(' + '));
}
function renderExcluded(){
  const list=document.getElementById('excludedList');
  document.getElementById('exceptionCount').textContent=excluded.length;
  list.replaceChildren();
  for(const exe of excluded){
    const row=document.createElement('div'),remove=document.createElement('button');
    row.className='exeRow';
    remove.textContent=tr('Убрать');remove.setAttribute('aria-label',tr('Убрать')+' '+exe);
    remove.onclick=()=>{excluded=excluded.filter(v=>v!==exe);renderExcluded();window.hyprStudio.save()};
    row.append(exe,remove);list.append(row);
  }
}
(()=>{
  const el=id=>document.getElementById(id),lib=el('library'),note=el('libraryNote');
  const bridge=window.chrome?.webview;
  const update=el('updateAction'),systemTab=document.querySelector('[aria-controls=systemPage]');
  bridge?.addEventListener('message',({data})=>{
    if(data?.type!=='updates')return;
    el('updates').hidden=false;
    el('currentBuild').textContent='v'+data.version;
    el('releaseStatus').textContent=data.status;
    update.textContent=data.button;
    update.disabled=data.busy;
    update.classList.toggle('available',data.install);
    systemTab.classList.toggle('hasUpdate',data.install);
    update.onclick=()=>send(data.install?'installUpdate':'checkUpdate');
    if(data.focus){
      systemTab.click();
      el('systemSettingsTab').click();
      el('updates').open=true;
      el('updates').scrollIntoView({block:'center'});
      update.focus({preventScroll:true});
    }
  });
  el('releasePage').onclick=()=>send('releasePage');
  const shots=el('hideScreenshots'),video=el('hideVideo'),captureHint=el('captureHint');
  function renderCapture(){
    el('captureSummary').textContent=shots.disabled?'—':tr(shots.checked?
      video.checked?'Без курсора':'Скрыт на снимках':video.checked?'Скрыт в видео':'С курсором');
    const text=tr(shots.disabled?'Требуется Windows 10 версии 2004 или новее':
      shots.checked===video.checked?'На экране курсор и волны останутся видны. Работает в совместимых приложениях.':
      shots.checked?'При нажатии Win + Shift + S или Print Screen курсор может на миг исчезнуть и из записи. Для других снимков действует настройка видео.':
      'При нажатии Win + Shift + S или Print Screen курсор может на миг появиться и в записи. Для других снимков действует настройка видео.');
    if(captureHint.textContent!==text)captureHint.textContent=text;
  }
  document.addEventListener('hypr-settings',renderCapture);
  renderCapture();
  const record=el('recordHotkey'),hint=el('hotkeyHint');
  let listening=false;
  function stop(){
    listening=false;record.classList.remove('listening');renderHotkey();
    hint.textContent=tr('Включать и выключать живой курсор');
  }
  record.onclick=()=>{
    if(listening){stop();return}
    listening=true;record.classList.add('listening');
    el('hotkeyText').textContent=tr('Нажми сочетание');
    hint.textContent=tr('Esc — отменить · Backspace — по умолчанию');
  };
  record.onblur=()=>{if(listening)stop()};
  window.addEventListener('keydown',e=>{
    if(lib.open){
      e.stopImmediatePropagation();
      if(e.key==='Enter'&&!e.isComposing){
        if(e.target===el('presetName'))el('saveStyle').click();
        if(e.target===el('profileExe'))el('assignProfile').click();
      }
      return;
    }
    if(e.key==='Enter'&&e.target===el('exeName')&&!e.isComposing)el('addExe').click();
    if(!listening)return;
    if(e.key==='Tab'){stop();return}
    e.preventDefault();e.stopImmediatePropagation();
    if(e.repeat||['Control','Alt','Shift','Meta'].includes(e.key))return;
    if(e.key==='Escape'){stop();return}
    const reset=e.key==='Backspace';
    const mods=reset?7:(e.altKey?1:0)|(e.ctrlKey?2:0)|(e.shiftKey?4:0);
    const key=reset?70:virtualKey(e.code);
    if(!key||e.metaKey||key===123||key>135||(!mods&&key<112)){
      el('hotkeyText').textContent=tr('Ctrl, Alt или Shift + клавиша');
      hint.textContent=tr('Или F1–F24, кроме F12. Esc — отменить');return;
    }
    hotkeyKey=key;hotkeyMods=mods;stop();window.hyprStudio.save();
  },true);
  renderHotkey();
  el('adaptiveOn').oninput=()=>setOutline('auto');
  el('feel').onchange=()=>{evaluate();wake()};
  function send(type,data,settings){bridge?.postMessage({type,data,settings})}
  el('openLibrary').onclick=()=>{
    const s=window.hyprStudio.snapshot();
    const [main,dot]=el('swatchDemo').children;
    main.style.background=s.color;dot.style.background=s.accent;
    el('styleSummary').textContent=s.size+' px · '+el('feel').selectedOptions[0].textContent+' · '+s.accent.toUpperCase();
    lib.showModal();
    if(bridge)send('presets');
    else note.textContent=tr('Сохранение пресетов доступно в приложении Windows.');
  };
  el('closeLibrary').onclick=()=>lib.close();
  lib.onclose=()=>{note.textContent='';el('presetName').value=el('profileExe').value=''};
  function page(profiles){
    el('presetPage').hidden=profiles;el('profilesPage').hidden=!profiles;
    el('stylesTab').setAttribute('aria-pressed',!profiles);
    el('profilesTab').setAttribute('aria-pressed',profiles);
    note.textContent='';
  }
  el('stylesTab').onclick=el('makeProfile').onclick=()=>page(false);
  el('profilesTab').onclick=()=>page(true);
  const status=el('systemNote');
  if(!bridge){
    for(const item of document.querySelectorAll('#library input,#exeName,#pickExe,#saveStyle,#importStyle,#addExe,#profilesTab,[data-starter]'))item.disabled=true;
    status.textContent=tr('Исключения и автозапуск доступны в приложении Windows.');
    return;
  }
  function exeName(name){
    name=name.trim();
    if(name&&!name.toLowerCase().endsWith('.exe'))name+='.exe';
    return name.length<=4||name.length>220||/[\\/:*?"<>|\x00-\x1f]/.test(name)?'':name;
  }
  function add(name){
    name=exeName(name);
    if(!name){status.textContent=tr('Введите имя файла, например game.exe');return}
    if(excluded.some(v=>v.toLowerCase()===name.toLowerCase())){status.textContent=tr('Уже в списке');return}
    if(excluded.length>=64){status.textContent=tr('Сохранено 64 исключения');return}
    excluded.push(name);renderExcluded();window.hyprStudio.save();
    el('exeName').value='';status.textContent=tr('Добавлено в исключения');
  }
  el('addExe').onclick=()=>add(el('exeName').value);
  el('pickExe').onclick=()=>send('pickExe');
  el('saveStyle').onclick=()=>{
    const name=el('presetName').value.trim();
    if(!name){el('presetName').focus();note.textContent=tr('Дай пресету название');return}
    send('presetSave',name,window.hyprStudio.snapshot());
  };
  el('importStyle').onclick=()=>send('presetImport');
  const starters={
    work:{feel:'precise',accent:'#998bef',spring:25,duration:350,diskOn:true},
    browser:{feel:'elastic',accent:'#479df5',spring:50,duration:500,diskOn:true},
    game:{feel:'precise',accent:'#ffbd42',size:6,context:false,ripple:false,diskOn:false}
  };
  for(const button of document.querySelectorAll('[data-starter]')){
    const style=starters[button.dataset.starter];
    button.style.setProperty('--swatch',style.accent);
    button.onclick=()=>send('presetSave',button.textContent,{...window.hyprStudio.snapshot(),...style});
  }
  const exe=el('profileExe'),selectStyle=el('profileStyle');
  el('pickProfileExe').onclick=()=>send('pickProfileExe');
  function assign(name,style){
    bridge.postMessage({type:'assignProfile',data:name,kind:style});
  }
  el('assignProfile').onclick=()=>{
    const name=exeName(exe.value);
    if(!name){exe.focus();note.textContent=tr('Введите имя файла, например game.exe');return}
    if(selectStyle.value)assign(name,selectStyle.value);
  };
  function showProfiles(items){
    el('profileEditor').hidden=!items.length;
    el('makeProfile').hidden=!!items.length;
    const rows=el('profileRows'),previous=selectStyle.value;
    rows.replaceChildren();
    selectStyle.replaceChildren(...items.map(p=>new Option(p.name,p.name)));
    if(items.some(p=>p.name===previous))selectStyle.value=previous;
    const apps=items.flatMap(item=>item.apps.map(name=>({name,item})));
    if(!apps.length&&items.length)rows.textContent=tr('Профилей пока нет');
    for(const {name,item} of apps.sort((a,b)=>a.name.localeCompare(b.name))){
      const row=document.createElement('div'),label=document.createElement('span');
      row.className='appProfile';row.style.setProperty('--swatch',item.style.accent);
      label.textContent=name;label.title=name;
      if(excluded.some(v=>v.toLowerCase()===name.toLowerCase())){
        const hint=document.createElement('small');hint.textContent=tr('В исключениях');label.append(hint);
      }
      const style=selectStyle.cloneNode(true);
      style.removeAttribute('id');style.value=item.name;style.setAttribute('aria-label',name);
      style.onchange=()=>{assign(name,style.value);style.value=item.name};
      const remove=document.createElement('button');
      remove.textContent=tr('Отвязать');remove.className='libLink';remove.onclick=()=>assign(name,'');
      remove.setAttribute('aria-label',remove.textContent+' · '+name);
      row.append(label,style,remove);rows.append(row);
    }
  }
  function show(items){
    showProfiles(items);
    const list=el('savedStyles');
    list.replaceChildren();
    if(!items.length)list.textContent=tr('Здесь появятся твои пресеты.');
    for(const item of items){
      const row=document.createElement('div');row.className='styleRow';
      function button(title,act){
        const b=document.createElement('button');
        b.textContent=title;b.onclick=act;row.append(b);
        b.setAttribute('aria-label',title+' · '+item.name);
        return b;
      }
      const apply=button(tr('Применить'),()=>{lib.close();window.hyprStudio.apply(item.style)});
      const label=document.createElement('span');
      label.textContent=item.name;apply.replaceChildren(label);
      apply.style.setProperty('--first',item.style.color);
      apply.style.setProperty('--second',item.style.accent);
      apply.title=tr('Применить пресет «')+item.name+'»';
      button(tr('Экспорт'),()=>send('presetExport',item.name));
      const remove=button(tr('Удалить'),()=>{
        if(remove.dataset.confirm){send('presetRemove',item.name);return}
        remove.dataset.confirm='1';remove.textContent=item.apps.length?tr('Удалить и отвязать?'):tr('Точно?');
        remove.onblur=()=>{delete remove.dataset.confirm;remove.textContent=tr('Удалить')};
      });
      list.append(row);
    }
  }
  document.querySelector('[aria-controls=systemPage]').addEventListener('click',()=>send('presets'),{once:true});
  bridge.addEventListener('message',e=>{
    const data=e.data;
    if(data?.type==='exe'){add(data.name);return}
    if(data?.type==='profileExe'){exe.value=data.name;selectStyle.focus();return}
    if((data?.type==='state'||data?.type==='presets')&&typeof data.capture==='boolean'){
      shots.disabled=video.disabled=!data.capture;
      renderCapture();
    }
    if(data?.type!=='presets')return;
    if(Array.isArray(data.items)){
      show(data.items);el('presetName').value='';
      if(data.assigned)exe.value='';
    }
    note.textContent=data.note||'';
  });
})();
