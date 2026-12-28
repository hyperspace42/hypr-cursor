function tr(text){
  return document.documentElement.lang==='en' && Object.hasOwn(english,text) ? english[text] : text;
}

function installLanguages(){
  const menu=$('language'),entries=[];
  // Capture only the app's initial labels. User text and preset names never enter the dictionary.
  const walker=document.createTreeWalker(document.body,NodeFilter.SHOW_TEXT);
  while(walker.nextNode()){
    const node=walker.currentNode;
    if(node.parentElement.matches('script,style,textarea,option[lang]'))continue;
    const text=node.data.trim();
    if(Object.hasOwn(english,text)){
      const original=node.data;
      entries.push(()=>{if(node.isConnected)node.data=original.replace(text,tr(text))});
    }
  }
  for(const name of ['aria-label','title','placeholder','data-title']){
    for(const el of document.querySelectorAll('['+name+']')){
      const text=el.getAttribute(name);
      if(Object.hasOwn(english,text))entries.push(()=>el.setAttribute(name,tr(text)));
    }
  }
  const greeting=title.defaultValue;
  return value=>{
    if(value!=='ru'&&value!=='en')return;
    menu.value=value;
    if(root.lang===value)return;
    const untouched=title.value===title.defaultValue;
    root.lang=value;
    for(const update of entries)update();
    title.defaultValue=tr(greeting);
    if(untouched)title.value=title.defaultValue;
    $('panelTitle').textContent=document.querySelector('.tabs [aria-pressed=true]').dataset.title;
    $('morph').querySelector('span').textContent=tr(custom?'Включён':'Выключен');
    $('hotkeyHint').textContent=tr('Включать и выключать живой курсор');
    $('systemNote').textContent=host?'':tr('Исключения и автозапуск доступны в приложении Windows.');
    renderHotkey();renderExcluded();
    playbackLabels(!!demoTimer,demoTimer?.pair);
    if($('hideCapture').disabled&&host)$('captureHint').textContent=tr('Требуется Windows 10 версии 2004 или новее');
    if($('customOutline').parentNode.title)setOutline(outline);
    setTheme(root.classList.contains('light'));
    if(app)openTools(true);
    settings();fit();
  };
}
