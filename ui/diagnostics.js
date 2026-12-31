// The studio never estimates desktop FPS from WebView repaint intervals.
if(host){
  const groups=[...$('systemGroups').children],pause=$('diagnosticsPause'),status=$('metricsStatus');
  $('systemGroups').hidden=false;
  let active=false,paused=false,latest=null;
  const samples=[];

  function plot(){
    const now=samples.at(-1)?.time||0;
    const top=Math.max(60,...samples.map(p=>p.fps));
    const points=samples.map(p=>[266-(now-p.time)*262/30000,77-72*p.fps/top]);
    const line=points.length?'M'+points.join(' L'):'';
    $('fpsLine').setAttribute('d',line);
    $('fpsArea').setAttribute('d',line?line+' V81 H'+points[0][0]+' Z':'');
    $('fpsPoint').setAttribute('visibility',line?'visible':'hidden');
    if(line)$('fpsPoint').setAttribute('cy',points.at(-1)[1]);
  }
  function display(){
    const s=latest;
    const number=(value,places,unit='')=>Number.isFinite(value)?
      value.toLocaleString(root.lang,{maximumFractionDigits:places})+unit:'—';
    const state=paused?'На паузе':!s?'Измеряю…':s.blocker?'Окно поверх курсора':!s.visible?'Нет отрисовки':s.idle?'В покое':'В движении';
    status.textContent=tr(state);
    status.classList.toggle('live',!paused&&s?.visible);
    pause.textContent=tr(paused?'Продолжить':'Пауза');
    $('fps').textContent=number(s?.fps,0);
    const motion=samples.filter(p=>Number.isFinite(p.maxMs)),recent=motion.at(-1),ms=' '+tr('мс');
    $('frameMs').textContent=number(recent?.frameMs,2,ms);
    $('p99Ms').textContent=number(recent?.p99Ms,2,ms);
    $('maxMs').textContent=number(Math.max(...motion.map(p=>p.maxMs)),2,ms);
    $('slowFrames').textContent=number(recent&&motion.reduce((count,p)=>count+p.slowFrames,0),0);
    $('refreshHz').textContent=number(s?.refresh||null,1,' '+tr('Гц'));
    $('cpuUsage').textContent=number(s?.cpu,2,'%');
    $('memoryUsage').textContent=number(s?.memory,1,' '+tr('МиБ'));
    $('metricsHint').textContent=s?.blocker?
      tr('Окно {app} мешает отрисовке курсора. Анимация вернётся, когда окно перестанет его перекрывать.').replace('{app}',()=>s.blocker):
      tr(s&&!s.visible?
      'Включите курсор и подвигайте мышью за пределами окна настроек.':
      'В движении 99% интервалов между кадрами не превышают P99. Долгим считаем интервал больше полутора периодов обновления экрана.');
  }
  function sync(){
    const enabled=!$('systemPage').hidden&&!$('diagnostics').hidden&&!document.hidden&&!paused;
    if(active===enabled)return;
    active=enabled;
    if(active){
      samples.length=0;
      latest=null;
      plot();
    }
    display();
    host.postMessage({type:'diagnostics',enabled});
  }

  groups.forEach((button,index)=>button.onclick=()=>{
    mark(groups,index);
    for(const tab of groups)$(tab.getAttribute('aria-controls')).hidden=tab!==button;
    $('panels').scrollTop=0;
    if(index===0)paused=false;
    sync();
  });
  pause.onclick=()=>{paused=!paused;sync()};
  for(const tab of tabs)tab.addEventListener('click',sync);
  document.addEventListener('visibilitychange',sync);
  document.addEventListener('hypr-settings',()=>{if(!$('diagnostics').hidden)display()});
  host.addEventListener('message',({data})=>{
    if(!active||data?.type!=='diagnostics'||!Number.isFinite(data.sample?.fps))return;
    latest=data.sample;
    const time=performance.now();
    while(samples.length&&time-samples[0].time>30000)samples.shift();
    samples.push({time,...latest});
    plot();
    display();
  });
}
