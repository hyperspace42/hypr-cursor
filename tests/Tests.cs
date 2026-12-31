using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Hypr
{
    internal static class Tests
    {
        static void Check(bool ok,string info)
        {
            if (!ok) throw new Exception(info);
        }
        static void CheckDefaults(Settings s)
        {
            Check(s.size==8 && s.trailSize==15 && s.hoverSize==110 && s.gap==3 &&
                s.diskOn && s.diskSize==20 && s.backing==25 && !s.shadowOn && !s.liveHalo,"default shape and halo");
            Check(s.context && s.feel=="elastic" && s.duration==400 && s.spring==45 &&
                s.dotDeform==100 && s.otherDeform==150 && s.stretch==50 && s.followDelay==65 && s.scrollSize==100,"default motion");
            Check(s.edge==1.3 && s.accent=="#ff7166" && s.hideScreenshots && !s.hideVideo,"outline, accent and capture defaults");
            Check(s.typingThreshold==4 && s.typingStartDelay==0 && s.typingDelay==500 &&
                s.sleepOn && s.sleepDelay==10 && s.wakeOn && s.idleOn,"default typing and sleep");
            Check(s.findOn && s.ctrlDragOn && s.volumeOn && s.navigationOn && s.languageOn && s.capsOn,"default shortcut, drag and volume effects");
        }
        static void Wait(Func<bool> ready,string description)
        {
            Stopwatch timer=Stopwatch.StartNew();
            while (!ready())
            {
                if (timer.ElapsedMilliseconds>18000) throw new TimeoutException(description);
                Application.DoEvents();
                Thread.Sleep(8);
            }
        }
        static string Js(Studio window,string js)
        {
            var task=window.web.ExecuteScriptAsync("(()=>{"+js+"})()");
            Wait(()=>task.IsCompleted,js);
            return task.Result;
        }
        static void Ready(Studio w)
        {
            Wait(()=>w.ready || w.failure!=null,"WebView2 ready");
            if (w.failure!=null) throw w.failure;
            Wait(()=>Js(w,"return !document.querySelector('#startup').disabled")== "true","Native state");
        }
        static void CursorReplayTest(Desktop app)
        {
            var history=new CursorHistory();
            var m=new Motion();
            var s=new Settings { excluded=new[]{"private.exe"} };
            var rings=new[]{new Wave.Ripple {diameter=8,color="#ff8040",scale=2,start=10900}};
            for(int i=0;i<=2640;i++)
            {
                double ms=i*1000.0/240;
                var point=new XY(29876+i,21345);
                rings[0].point=point;
                m.Tick(s,"aeHand",point.x/2,point.y/2,false,0,0,0,ms,1.0/240);
                m.picked=123456;
                history.Sample("aeHand",m,s,ms,2,point,rings);
            }
            var frames=history.Read();
            var last=frames.Last();
            Check(frames.Length>=600 && frames.Length<=601 && last.time-frames[0].time<=10000 &&
                last.dx==2 && last.dy==0 && last.rings[0].point.x==0,"bounded cursor history and relative path");
            rings[0].color=null;
            m.b.value.diameter=0;
            Check(last.pose.b.value.diameter>0 && last.rings[0].color!=null && last.pose.picked==-1 &&
                last.style.excluded==null && last.pose.point.x==0,"replay owns a private render snapshot");
            history.Expire(22000);
            Check(history.Read().Length==0,"expired cursor history");
            byte[] data=CursorHistory.Page(frames.Skip(frames.Length-6).ToArray(),true);
            Check(!System.Text.Encoding.UTF8.GetString(data).Contains("private.exe"),"no private settings in HTML");
            using(var player=new Studio(app,data))
            {
                player.Show();
                Wait(()=>player.ready || player.failure!=null,"replay ready");
                if(player.failure!=null)throw player.failure;
                Wait(()=>Js(player,"return images.length===6 && images.every(i=>i.naturalWidth>0)")=="true","cursor frames loaded");
                Check(Js(player,@"play(false); jump(0); $('next').click(); $('mode').click();
                    return !playing && travel && index===1 && !$('save').hidden && $('state').textContent==='AE · Рука' &&
                        ['SelectAll','Find','ctrlDrag','volume'].map(nameOf).join('|')===
                        'Выделить всё|Поиск|Перетаскивание с Ctrl|Громкость'")=="true",
                    "localized cursor replay, pause, step and path");
                player.Close();
            }
        }

        static void StudioTest(Preferences storage,Startup startup,StreamWriter log)
        {
            using (var app=new Desktop(storage,startup,true))
            {
                Check(app.settings.hotkeyOn && app.settings.enabled,"default hotkey");
                if (app.SetHotkey(true))
                {
                    try
                    {
                        Check(app.SetHotkey(true),"idempotent hotkey registration");
                        app.settings.hotkeyKey=(int)Keys.F11;
                        if(app.SetHotkey(true))log.WriteLine("OK reassign global shortcut");
                        app.settings.hotkeyKey=(int)Keys.F;
                        Check(app.SetHotkey(true),"restore default shortcut");
                        log.WriteLine("OK Ctrl+Alt+Shift+F registered with Windows");
                    }
                    finally { Check(app.SetHotkey(false),"release shortcut"); }
                }
                else
                {
                    // A running copy can already own the default. Exercise the conflict without taking it away.
                    app.settings.hotkeyKey=(int)Keys.F10;
                    try
                    {
                        if(app.SetHotkey(true))
                        {
                            app.settings.hotkeyKey=(int)Keys.F;
                            if(!app.SetHotkey(true))
                            {
                                app.settings.hotkeyKey=(int)Keys.F10;
                                Check(app.SetHotkey(true),"keep the previous shortcut after a conflict");
                            }
                            log.WriteLine("OK alternate shortcut while the default is in use");
                        }
                        else log.WriteLine("SKIP both global test shortcuts are already in use");
                    }
                    finally
                    {
                        Check(app.SetHotkey(false),"release alternate shortcut");
                        app.settings.hotkeyKey=(int)Keys.F;
                    }
                }
                app.Hotkey();
                Check(!app.settings.enabled,"hotkey from tray");
                app.Hotkey();
                Check(app.settings.enabled,"hotkey restores live cursor");
                app.Open();
                var w=app.window;
                Ready(w);
                CursorReplayTest(app);
                log.WriteLine("OK bounded cursor history, privacy, rendering and WebView replay controls");
                var client=w.PointToScreen(new System.Drawing.Point(5,5));
                Check(Engine.InsideStudio(w.Handle,w.Handle,new XY(client.X,client.Y)),"studio web content");
                Check(!Engine.InsideStudio(w.Handle,w.Handle,new XY(client.X+100,client.Y-12)),"native title bar");
                Check(Js(w,"return document.querySelector('#size').valueAsNumber")=="13","restore saved settings");
                Js(w,"$('compact').click()");
                Wait(()=>!w.MaximizeBox && !w.MaximumSize.IsEmpty,"compact window");
                Check(Js(w,@"return $('compact').title==='Compact mode' && $('compact').getAttribute('aria-pressed')==='true' &&
                    !$('shelf').offsetWidth && $('panels').clientHeight>0 && $('size').value==='13'")=="true","compact settings and preview");
                Js(w,"$('compact').click()");
                Wait(()=>w.MaximizeBox && w.MaximumSize.IsEmpty,"restore full window");
                Check(Js(w,@"return !document.body.classList.contains('compact') && $('shelf').offsetWidth>0")=="true","restore cursor gallery");
                Check(Js(w,@"const lang=document.getElementById('language'),field=document.getElementById('title');
                    if(root.lang!=='en'||$('panelTitle').textContent!=='Shape & halo')return false;
                    field.value='Test 42';
                    for(const code of ['ru','en','ru']){
                        lang.value=code;lang.dispatchEvent(new Event('change',{bubbles:true}));
                        if(root.lang!==code||field.value!=='Test 42'||$('size').value!=='13')return false;
                        if($('panelTitle').textContent!==(code==='ru'?'Форма и ореол':'Shape & halo'))return false;
                    }
                    field.value=field.defaultValue;
                    return [...document.querySelectorAll('.tabs,.switch,#families,.subtabs')].every(group=>
                        group.querySelectorAll('.tabMark').length===1 && group.querySelector('[aria-pressed=true] > .tabMark'));
                    ")=="true","switch languages without resetting edits");
                Wait(()=>app.settings.language=="ru","Russian interface");
                Js(w,@"$('openLibrary').click();$('presetName').value='Video';$('saveStyle').click()");
                Wait(()=>Js(w,"return $('profileStyle').value==='Video'")=="true","saved profile available");
                Js(w,@"$('profilesTab').click();$('profileExe').value='AfterFX';$('assignProfile').click()");
                Wait(()=>app.settings.profiles.ContainsKey("afterfx.exe"),"profile attached by exe name");
                Wait(()=>Js(w,"return !!document.querySelector('.appProfile button')")=="true","profile visible");
                Check(Js(w,@"const menu=document.querySelector('.profileEffects select');
                    if(!menu||menu.value||[...menu.options].some(o=>!o.text.trim()))return false;
                    menu.value='volumeOn';menu.dispatchEvent(new Event('change'));return true")=="true","choose a profile effect");
                Wait(()=>app.settings.muted.ContainsKey("afterfx.exe") &&
                    Js(w,"return !!document.querySelector('.profileEffects button')")=="true","app effect persisted and removable");
                Js(w,"document.querySelector('.profileEffects button').click()");
                Wait(()=>!app.settings.muted.ContainsKey("afterfx.exe") &&
                    Js(w,"return !document.querySelector('.profileEffects button')")=="true","app effect inherits again");
                Check(Js(w,@"const dialog=$('library'),row=document.querySelector('.appProfile');
                    if(dialog.scrollWidth>dialog.clientWidth||row.querySelector('select').value!=='Video')return false;
                    row.querySelector('button').click();return true")=="true","app profile layout and removal");
                Wait(()=>app.settings.profiles.Count==0,"profile detached");
                Js(w,@"$('stylesTab').click();const remove=document.querySelector('.styleRow button:last-child');
                    remove.click();remove.click();$('closeLibrary').click()");
                Check(Js(w,@"const target=$('rollY');
                    const event=(type,y)=>target.dispatchEvent(new PointerEvent(type,
                        {bubbles:true,isPrimary:true,pointerType:'mouse',button:1,clientX:40,clientY:y}));
                    event('pointerdown',30);event('pointermove',80);
                    const start=pan;
                    target.dispatchEvent(new WheelEvent('wheel',{bubbles:true,deltaY:-120}));
                    const ok=pan===start && pan?.uy===1 && mode==='scrollY' && !wheelMode;
                    event('pointerup',80);
                    return ok && !pan && !wheelMode;")=="true","wheel during preview autoscroll");
                Check(Js(w,@"const ctx=document.createElement('canvas').getContext('2d',{willReadFrequently:true});
                    ctx.canvas.width=ctx.canvas.height=96;
                    ctx.translate(48,48);
                    for(const pair of [['scrollY','flow'],['scrollX','dot'],['scrollY','dot'],['resizeEdge','resize'],['busy','working'],['forbidden','dragCopy'],
                        ['text','resizeEdge'],['resize','move'],['text','forbidden']]){
                        const b=body(),dt=1/60,step=springStep(dt,6800/+duration.value,.6),wheel=springStep(dt,16,.6);
                        aim(b,pair[0]);stepBody(b,null,null);
                        for(const kind of [pair[1],pair[0]]){
                            aim(b,kind);
                            for(let i=0;i<36;i++){
                                stepBody(b,step,wheel);
                                if(b.fold||!Object.values(b.value).every(Number.isFinite))return false;
                                if(kind==='dot' && i===6 && b.value.wheelSquash*(pair[0]==='scrollY'?1:-1)<.1)return false;
                                if(i%5)continue;
                                ctx.clearRect(-48,-48,96,96);render(ctx,b,1,0,false,true);
                                if(pair[1]==='forbidden' && kind==='text' && i===5){
                                    const length=ctx.getImageData(48,0,1,96).data.filter((v,k)=>k%4===3&&v>127).length;
                                    if(length<14)return false;
                                }
                                if(!ctx.getImageData(14,14,68,68).data.some((v,i)=>i%4===3&&v>150))return false;
                            }
                        }
                    }
                    return true;")=="true","paint both directions of Windows transition previews");
                Check(Js(w,@"if(reduce.matches)return true;
                    const b=body(),track=pointerState(),ctx=document.createElement('canvas').getContext('2d',{willReadFrequently:true});
                    ctx.canvas.width=ctx.canvas.height=96;
                    ctx.translate(48,48);ctx.scale(2,2);
                    aim(b,'text');stepBody(b,null,null);
                    function sampleCaret(press){
                        track.springValues.press=press;
                        ctx.clearRect(-24,-24,48,48);
                        render(ctx,b,2,0,true,true,track);
                        return ctx.getImageData(48,0,1,96).data.filter((v,i)=>i%4===3&&v>150).length;
                    }
                    const rest=sampleCaret(0);
                    return sampleCaret(1)<rest-3 && sampleCaret(0)===rest;")=="true","caret press preview and release");
                Check(Js(w,@"const switches=document.querySelectorAll('input[role=switch]');
                    return document.querySelectorAll('input[id][role=switch]').length===46 && !document.getElementById('sparks') && [...switches].every(el=>{
                        const knob=getComputedStyle(el,'::after');
                        return knob.position==='absolute' && 2*parseFloat(knob.top)+parseFloat(knob.height)===parseFloat(getComputedStyle(el).height);
                    })")=="true","centered switch knobs");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    if(q('monitor').dataset.ground!=='dark')return false;
                    q('grounds').children[1].click();if(q('monitor').dataset.ground!=='light')return false;
                    q('grounds').firstElementChild.click();
                    q('rates').firstElementChild.click();
                    if(previewRate!==.25)return false;
                    q('rates').lastElementChild.click();
                    q('pair').click();
                    for(const id of ['scrollY','flow','resizeEdge','resize','busy','working','dragCopy','forbidden']){
                        q('pairFrom').value=id;
                        if(q('pairFrom').value!==id)return false;
                    }
                    q('pairFrom').value='text';q('pairTo').value='typing';
                    q('pairTo').dispatchEvent(new Event('change'));q('playPair').click();
                    if(previewMode!=='text'||!demoTimer)return false;
                    q('pair').click();if(demoTimer)return false;
                    window.hyprStudio.apply({size:11});q('compare').click();
                    if(q('size').valueAsNumber!==13)return false;
                    q('compare').click();if(q('size').valueAsNumber!==11)return false;
                    q('undo').click();return q('size').valueAsNumber===13")=="true","speed, pair, compare and undo");
                Check(Js(w,@"document.querySelector('[aria-controls=motionPanel]').click();
                    if(reduce.matches)return !study;
                    const loop=study,original=JSON.stringify(desktop);
                    for(const id of ['feel','duration','spring','dotDeform','stretch','otherDeform','followDelay','scrollSize']){
                        const el=$(id);
                        el.focus();el.dispatchEvent(new Event('input',{bubbles:true}));
                        const alarm=demoTimer;
                        el.dispatchEvent(new Event('input',{bubbles:true}));
                        if(!loop||study!==loop||demoTimer!==alarm||study.control!==id||!motionSequence(id).includes(previewMode))return false;
                        for(let i=0;i<36;i++)advanceStudy(study,1/144,.45);
                        draw(zoom,true,performance.now());
                        if(id==='stretch' && !study.motion.gain)return false;
                        if(id==='otherDeform'||id==='followDelay'){
                            if(!study.travel||alarms.has(demoTimer))return false;
                            if(id==='followDelay'&&(previewMode!=='working'||!study.springValues.lagX))return false;
                            for(let i=0;i<150;i++)advanceStudy(study,1/144,.45);
                            if(!study.still||study.point.x||study.point.y||study.springValues.xx)return false;
                            el.dispatchEvent(new Event('input',{bubbles:true}));
                            if(study.still)return false;
                        }
                    }
                    if(JSON.stringify(desktop)!==original)return false;
                    $('demo').click();
                    if(study||demoTimer)return false;
                    $('tryMotion').click();
                    if(!study)return false;
                    document.querySelector('[aria-controls=formPanel]').click();
                    return !study&&!demoTimer&&$('motionHint').hidden")=="true","continuous isolated motion preview");
                Check(Js(w,@"if(reduce.matches)return true;
                    document.querySelector('[aria-controls=motionPanel]').click();
                    const saved=JSON.stringify(hyprStudio.snapshot());
                    for(const code of ['ae','pr']){
                        $(code+'Mode').click();
                        if(!study?.tools || $('motionTrial'))return false;
                        if(code==='pr'){
                            for(const side of ['prRippleHead','prRippleTail','prIn','prOut'])
                                for(const t of [.1,.45,.9])
                                    drawAdobe(zoom.getContext('2d'),'prRollingTrim',4,accent,color,1,1,.72,.8,side,t);
                        }
                        for(const target of motionSequence(study.control).slice(1)){
                            toolStart=previewClock()-2000;entryStart=toolStart;
                            cancelPreview(demoTimer);demoTimer.run();
                            if(toolKind()!==target)return false;
                            draw(zoom,true,performance.now()+transitionMs*.55);
                        }
                        focusMotion($('otherDeform'));
                        if(toolKind()!==(code==='ae'?'aeLayerMove':'prSlip')||alarms.has(demoTimer))return false;
                        for(let i=0;i<160;i++)advanceStudy(study,1/144,.45);
                        if(!study.still)return false;
                        focusMotion($('spring'));
                        if(!alarms.has(demoTimer))return false;
                    }
                    $('previewMode').click();
                    document.querySelector('[aria-controls=formPanel]').click();
                    return !study && JSON.stringify(hyprStudio.snapshot())===saved")=="true","Adobe preview cycles through the live tools");
                Js(w,@"const q=id=>document.getElementById(id);
                    document.querySelector('[aria-controls=systemPage]').click();
                    q('diagnosticsTab').click();");
                Wait(()=>w.diagnostics!=null,"start diagnostics");
                Wait(()=>Js(w,"return $('memoryUsage').textContent!=='—' && $('fps').textContent==='0' && $('p99Ms').textContent==='—' && $('slowFrames').textContent==='—'")=="true","diagnostics sample without an overlay");
                w.diagnostics.Tick(false,false,true,60,false,w.Handle);
                Wait(()=>Js(w,"return $('metricsStatus').textContent==='Окно поверх курсора' && $('metricsHint').textContent.includes('.exe')")=="true","show the covering program in diagnostics");
                Js(w,"$('diagnosticsPause').click()");
                Wait(()=>w.diagnostics==null,"pause diagnostics");
                Js(w,"$('diagnosticsPause').click()");
                Wait(()=>w.diagnostics!=null,"resume diagnostics");
                using(var scene=new Scene())
                {
                    var f=new Input {kind="dot",p=new XY(-27000,-27000)};
                    var defaults=new Settings();
                    for(int i=0;i<5;i++)
                    {
                        f.p.x++;
                        w.diagnostics.Tick(scene.Frame(f,defaults,i*8,.008,1),scene.pointer.visible,false,144);
                    }
                }
                Wait(()=>Js(w,"return +$('fps').textContent>0 && ['frameMs','p99Ms','maxMs','slowFrames'].every(id=>$(id).textContent!=='—') && $('refreshHz').textContent==='144 Гц'")=="true","show offscreen cursor frames and simulated display rate");
                Js(w,"$('systemSettingsTab').click()");
                Wait(()=>w.diagnostics==null,"leave diagnostics");
                log.WriteLine("OK desktop frame measurements, pause, resume and stop on exit");
                Js(w,@"const q=id=>document.getElementById(id);
                    q('recordHotkey').click();
                    window.dispatchEvent(new KeyboardEvent('keydown',{code:'KeyK',key:'k',ctrlKey:true,shiftKey:true}));
                    q('openLibrary').click();q('closeLibrary').click();
                    q('exceptions').open=true;q('updates').open=true;q('captureOptions').open=true;
                    q('exeName').value='Example';q('addExe').click();
                    q('batterySaver').click();q('coveredDot').click();q('checkUpdates').click();");
                Check(Js(w,"return !$('updates').hidden && !$('updateAction').disabled && $('currentBuild').textContent==='v"+Release.Current+"' && $('updateAction').textContent==='Проверить обновления'")=="true","localized release controls");
                Wait(()=>app.settings.hotkeyMods==6 && app.settings.hotkeyKey==75 && app.settings.batterySaver && app.settings.coveredDot && !app.settings.checkUpdates &&
                    app.settings.excluded.SequenceEqual(new[]{"Example.exe"}),"record shortcut and set exclusions");
                if(EyeSampler.Supported)
                {
                    Check(Js(w,@"const shot=$('hideScreenshots'), video=$('hideVideo');
                        const e=new PointerEvent('pointerover',{bubbles:true,pointerType:'mouse',clientX:10,clientY:11});
                        root.dispatchEvent(e);
                        if(!showLocalPointer()||shot.checked||video.checked)return false;
                        clickWave(e,false);shot.click();
                        if(!nativePointer||video.checked||getComputedStyle(pointer).display!=='none'||
                           getComputedStyle(root).cursor==='none'||document.querySelector('.wave'))return false;
                        shot.click();
                        if(!showLocalPointer()||!root.classList.contains('live-pointer'))return false;
                        window.hyprStudio.apply({size:11,hideScreenshots:true});
                        video.click();$('undo').click();
                        return $('size').valueAsNumber===13 && !shot.checked && video.checked &&
                            nativePointer && !root.classList.contains('live-pointer');")=="true","independent capture controls, pointer and undo");
                    Wait(()=>app.settings.hideVideo && !app.settings.hideScreenshots && app.settings.size==13,"save video only");
                }
                Check(Js(w,@"$('testMode').click();
                    const roll=id=>$(id).firstElementChild.dispatchEvent(new WheelEvent('wheel',
                        {bubbles:true,cancelable:true,deltaY:120}));
                    roll('rollX');
                    const x=wheelMode==='scrollX' && $('rollX').scrollLeft>0;
                    roll('rollY');
                    const y=wheelMode==='scrollY';
                    clearWheel();evaluate();
                    return x && y;")=="true","test rail redirects only the horizontal samples");
                Wait(()=>w.scrollRail!=null,"native test rail bounds");
                foreach(string id in new[]{"rollX","rollY"})
                {
                    var xy=app.prefs.json.Deserialize<int[]>(Js(w,"const r=$('"+id+"').getBoundingClientRect();"+
                        "return [r.left+r.width/2,r.top+r.height/2].map(n=>Math.round(n*devicePixelRatio))"));
                    var center=w.web.PointToScreen(new System.Drawing.Point(xy[0],xy[1]));
                    var p=new XY(center.X,center.Y);
                    Check(Engine.OnScrollRail(w.Handle,w.Handle,p,w.scrollRail)==(id=="rollX") &&
                        !Engine.OnScrollRail(w.Handle,IntPtr.Zero,p,w.scrollRail),"native wheel over "+id);
                }
                Js(w,"$('previewMode').click()");
                Wait(()=>w.scrollRail==null,"hidden test rail");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    for(const app of ['pr','ae']){
                        q(app+'Mode').click();
                        q('allCursors').click();
                        if(!q('catalog').open || q('catalogItems').querySelectorAll('button').length!==(app==='ae'?52:78))return false;
                        q('catalogItems').querySelector('[data-cursor='+app+'LensIn]').click();
                        if(toolKind()!==app+'LensIn'||q('zoomDirection').hidden)return false;
                        q('zoomDirection').lastElementChild.click();
                        if(toolKind()!==app+'LensOut')return false;
                        if(!reduce.matches){
                            zoom.dispatchEvent(new WheelEvent('wheel',{deltaY:-120,cancelable:true}));
                            if(displayedTool!==app+'ZoomIn'||toolKind()!==app+'LensOut')return false;
                            returnLens(pulseAt+319);
                            if(displayedTool!==app+'ZoomIn')return false;
                            returnLens(pulseAt+320);
                            if(displayedTool!==app+'LensOut'||previousTool!==app+'ZoomIn')return false;
                        }
                        q('allCursors').click();
                        if(app==='pr'&&!q('catalogItems').querySelector('[data-cursor=prAudioFade]'))return false;
                        const card=q('catalogItems').children[1], icon=card.querySelector('canvas'), still=icon.toDataURL();
                        const chosen=q('catalogItems').querySelector('[aria-pressed=true]');
                        card.dispatchEvent(new PointerEvent('pointerenter',{pointerType:'mouse'}));
                        if(reduce.matches ? activeCard : !activeCard || !stepCard(activeCard.start) || icon.toDataURL()===still)return false;
                        card.dispatchEvent(new PointerEvent('pointerleave'));
                        if(activeCard || icon.toDataURL()!==still || !q('catalog').open ||
                            chosen!==q('catalogItems').querySelector('[aria-pressed=true]'))return false;
                        const search=q('catalogQuery');
                        search.value=app==='ae'?'FeatherAddEdge':'RippleNA';
                        search.dispatchEvent(new Event('input',{bubbles:true}));
                        const matches=q('catalogItems').querySelectorAll('button:not([hidden])');
                        if(matches.length!==1)return false;
                        matches[0].click();
                        if(q('catalog').open)return false;
                        const cards=[...q('toolCards').children];
                        if(cards.length!==7 || !cards.every(b=>b.dataset.tool.startsWith(app)&&
                            b.querySelector('canvas').getContext('2d').getImageData(0,0,192,144).data.some(x=>x)))return false;
                        if(app==='ae'&&!reduce.matches){
                            cards[4].click();
                            const options={isPrimary:true,button:0,pointerType:'mouse'};
                            q('zoom').dispatchEvent(new PointerEvent('pointerdown',options));
                            if(!holdingPick)return false;
                            clickAt=previewClock()-2300;
                            document.dispatchEvent(new PointerEvent('pointerup',options));
                            const age=previewClock()-clickAt;
                            if(holdingPick||age<195||age>225||toolAction('aePick',age).taken<.9)return false;
                        }
                        cards[6].click();q('zoomDirection').lastElementChild.click();
                        const wheel=new WheelEvent('wheel',{deltaY:-120,cancelable:true});
                        if(q('zoom').dispatchEvent(wheel) || q('zoomDirection').firstElementChild.getAttribute('aria-pressed')!=='true')return false;
                        if(zoomStage(300)!==1||zoomStage(400)!==.5)return false;
                        for(const delay of [240,295,340,430,480,640,780]){
                            const before=zoomStage(delay),after=zoomStage(0,before);
                            if(after!==before||zoomStage(160,before)!==1)return false;
                        }
                        for(let i=0;i<=160;i+=5)if(zoomStage(320+i)!==zoomStage(840-i))return false;
                        q('pair').click();
                        const a=q('pairFrom'),b=q('pairTo');
                        a.value=app+'ZoomOut';a.dispatchEvent(new Event('change'));
                        b.value=app==='ae'?'scrollY':'scrollX';b.dispatchEvent(new Event('change'));
                        if(!b.value||b.selectedOptions[0].disabled||b.selectedOptions[0].hidden)return false;
                        q('playPair').click();
                        if(demoTimer?.scroll!==b.value||!isZoomTool(toolKind()))return false;
                        draw(zoom,true,performance.now()+75);
                        q('pair').click();
                        q('pair').click();
                        a.value=app+'LensIn';a.dispatchEvent(new Event('change'));
                        if(!a.value||a.selectedOptions[0].disabled||b.selectedOptions[0].hidden)return false;
                        q('playPair').click();
                        if(demoTimer?.scroll!==b.value||!isLens(toolKind()))return false;
                        draw(zoom,true,demoStart+35);
                        q('pair').click();
                        q(app+'On').click();
                    }
                    q('bindAdobe').click();return true;")=="true","Adobe tools and hover previews");
                Wait(()=>!app.settings.aeOn && !app.settings.prOn &&
                    Js(w,"return document.getElementById('toolHint').dataset.status")=="\"armed\"","Adobe binding");
                Js(w,@"const q=id=>document.getElementById(id);
                    q('bindAdobe').click();
                    q('toolCards').children[1].click();
                    q('bindAdobe').click();");
                Wait(()=>!app.settings.bindings.ContainsKey("aePen") && app.settings.bindings.ContainsKey("prSlip"),
                    "remove binding without affecting Premiere");
                Js(w,"document.getElementById('previewMode').click()");
                Check(Js(w,@"document.querySelector('[data-pose=grab]').click();
                    return document.getElementById('state').textContent==='Рука'")=="true","grab preview");
                Check(Js(w,@"const hold=document.querySelector('[data-pose=hold]');
                    for(let i=0;i<2;i++){
                        hold.click();
                        if(reduce.matches)return sample.goal.grip===1;
                        const at=sample.holdAt;
                        if(at==null||sample.goal.grip)return false;
                        aim(sample,'hold',at+490);
                        if(!sample.goal.grip)return false;
                        aim(sample,'hold',at+910);
                        if(sample.goal.grip||sample.holdAt!=null)return false;
                    }
                    return true;")=="true","replay grab and release on each hold card click");
                Check(Js(w,@"const at=t=>typingLayout(4,t,0,0,3,0,0,0,0);
                    const [left,center,right]=at(.35), settled=at(.8);
                    return center.x===0 && right.x>0 && right.x < -left.x &&
                        settled[0].x===-settled[2].x && followPair(.75)===1;")=="true","stagger finishes before handoff");
                Check(Js(w,@"for(const style of [1,2]){
                    let peak=0;
                    for(let i=0;i<=120;i++){
                        const dots=typingLayout(4,1,style,i/120/.13,3,0,0,0,0);
                        for(const [a,b] of [[dots[0],dots[1]],[dots[1],dots[2]]])
                            if(Math.abs(b.x-a.x-b.size-a.size-3)>1e-6)return false;
                        peak=Math.max(peak,style===1?dots[1].size-4:dots[1].h);
                    }
                    if(peak<(style===1?.9:5))return false;
                }
                return true;")=="true","typing rhythm and pulse preserve bead spacing");
                Check(Js(w,@"return [...document.querySelectorAll('#poses canvas,.choices canvas,#reactionRows canvas')].every(c=>
                    c.getContext('2d').getImageData(0,0,c.width,c.height).data.some(x=>x>0))")=="true","preview canvas");
                Check(Js(w,@"for(const axis of ['scrollY','scrollX']){
                        poseButtons.find(b=>b.dataset.pose===axis).click();
                        if(reduce.matches)continue;
                        const at=sample.scrollAt;
                        if(demoPose(axis,at+100)!==axis||sample.goal.rush!==0)return false;
                        if(demoPose(axis,at+920)!==axis||sample.goal.rush!==1)return false;
                        if(demoPose(axis,at+1750)!==axis||sample.goal.rush!==0||sample.scrollAt!=null)return false;
                    }return true")=="true","both scroll cards show speed changes and settle");
                Check(Js(w,@"document.getElementById('reactionStyles').click();
                    const buttons=[...document.querySelectorAll('#reactionRows [data-effect]')];
                    document.querySelector('[aria-controls=keyReactions]').click();
                    if($('cutOn')||$('selectAllOn')||buttons.filter(b=>clipboardActions.includes(b.dataset.effect)).map(b=>b.dataset.effect).join(',')!=='copy,paste,cut')return false;
                    return buttons.length===6 && buttons.every(b=>{
                        const k=b.dataset.effect;
                        b.click();
                        if(!reduce.matches && clipboardActions.includes(k) &&
                            (demoPose(k,demoStart+360)!=='text'||demoPose(k,demoStart+800)!==k||demoPose(k,demoStart+1060)!=='text'))return false;
                        return document.getElementById('state').textContent.length>0;
                    })")=="true","reaction previews");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    const before=JSON.stringify(hyprStudio.snapshot());
                    const groups=[...q('reactionGroups').children];
                    if(groups.length!==3)return false;
                    for(const tab of groups){
                        tab.click();
                        const grid=q(tab.getAttribute('aria-controls'));
                        if(grid.hidden || q('reactionRows').querySelectorAll(':scope>div:not([hidden])').length!==1)return false;
                        for(const card of grid.querySelectorAll('[data-demo]')){
                            const id=card.dataset.demo,source=q(id),switcher=card.parentElement.querySelector('input');
                            if(switcher){
                                const value=source.checked;
                                switcher.click();
                                if(source.checked===value||switcher.checked!==source.checked)return false;
                                source.click();
                                if(source.checked!==value||switcher.checked!==value)return false;
                            }else if(id!=='forbidden'&&id!=='left'&&id!=='selectAll'&&id!=='enterKey')return false;
                            card.click();
                            if(experiment?.card!==card||!q('state').textContent)return false;
                            drawExperiment(zoom.getContext('2d'),experiment.start+515);
                            card.click();
                            if(experiment)return false;
                        }
                    }
                    return before===JSON.stringify(hyprStudio.snapshot()) && q('reactionRows').querySelectorAll('button').length===29")=="true","grouped reaction demos and linked switches");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    const buttons=[...q('reactionRows').querySelectorAll('[data-reaction]')];
                    q('idleOn').click();q('wakeOn').click();
                    return buttons.length===4 && buttons.every(b=>{
                        const toggle=q(b.dataset.reaction+'On');
                        if(!toggle.checked)return false;
                        toggle.click();b.click();
                        const cycle=b.dataset.reaction==='sleep'&&!reduce.matches;
                        if(toggle.checked || q('state').textContent!==(cycle?'Покой':labels[b.dataset.reaction]))return false;
                        if(!cycle)return true;
                        if(q('timingPanel').hidden || !q('sleepDelay').disabled)return false;
                        if(demoPose('sleep',demoStart+2000)!=='sleep' || sample.idleMs<=1000*q('sleepDelay').valueAsNumber)return false;
                        return demoPose('sleep',demoStart+6100)==='dot' && sample.wakeAt===demoStart+6000;
                    })")=="true","reaction demos independent of toggles");
                Check(Js(w,@"document.querySelector('[aria-controls=effectsPanel]').click();
                    const saved=JSON.stringify(hyprStudio.snapshot());
                    const buttons=document.querySelectorAll('#clickPreviews button');
                    for(const b of buttons){
                        b.click();
                        const first=experiment;
                        if(first?.click!==b.dataset.click||b.getAttribute('aria-pressed')!=='true')return false;
                        for(const ms of [0,150,650,1100,1720,2290])drawExperiment(zoom.getContext('2d'),first.start+ms);
                        b.click();
                        if(experiment===first||experiment?.click!==b.dataset.click)return false;
                    }
                    $('keyGroup').click();
                    if(experiment||$('clickPreviews').querySelector('[aria-pressed=true]'))return false;
                    $('commonGroup').click();
                    return buttons.length===5&&saved===JSON.stringify(hyprStudio.snapshot())")=="true","replay five click previews without changing settings");
                Check(Js(w,@"for(const direction of [-1,1])for(const ms of [75,122,190]){
                    const nav=navigationPose(direction,ms);
                    nav.fromTyping=1;
                    const ink={glyphs:typingLayout(4,1,0,0,3,0,0,0,0),nx:0,ny:1,boundX:0,boundY:0,rhythm:1,glue:0,retire:8};
                    rollText(ink,4,1,nav,{lagX:0,lagY:0});
                    const lead=ink.glyphs[1-direction],mate=ink.glyphs[1+direction];
                    if(ms===122){
                      if(!(lead.y>6&&mate.y< -6&&mate.size>2))return false;
                    }else if(!(lead.x*direction*(ms===75?-1:1)>4&&lead.size>2))return false;
                }return true;")=="true","typing to Back and Forward");
                Check(Js(w,@"const actions=['ctrlDragOn','systemZoomOn','mediaOn','shortcutsOn','linkDragOn','volumeOn','findOn','navigationOn','languageOn','capsOn'];
                    const keys=['releaseOn','weightOn','saveOn','pickOn','penOn','historyOn','sliderOn',...actions];
                    const thumb=document.createElement('canvas'),poses=new Set();
                    thumb.width=thumb.height=96;
                    const small=thumb.getContext('2d');
                    const ban=document.getElementById('forbidden');
                    ban.click();
                    if(experiment?.input!==ban || document.getElementById('forbiddenOn'))return false;
                    for(const ms of [0,80,240,1110,1180,1480])drawExperiment(zoom.getContext('2d'),experiment.start+ms);
                    return keys.every(key=>{
                        const el=document.getElementById(key),row=el.closest('label');
                        document.querySelector('[aria-controls='+row.parentElement.id+']').click();
                        row.dispatchEvent(new Event('pointerenter'));
                        if(experiment?.input!==el||!el.checked)return false;
                        const ctx=zoom.getContext('2d'),frames=new Set();
                        for(const ms of [0,80,240,450,620,805,970,1290,1980,2440]){
                            ctx.clearRect(0,0,zoom.width,zoom.height);
                            drawExperiment(ctx,experiment.start+ms);
                            if(!reduce.matches && actions.includes(key) && [0,240,450,620,805,970].includes(ms)){
                                small.clearRect(0,0,96,96);
                                small.drawImage(zoom,0,0,96,96);
                                const frame=thumb.toDataURL();
                                frames.add(frame);
                                if(ms===(key==='navigationOn'||key==='systemZoomOn'||key==='shortcutsOn'||key==='mediaOn'?240:620)){
                                    if(poses.has(frame))return false;
                                    poses.add(frame);
                                }
                            }
                        }
                        if(actions.includes(key)&&!reduce.matches&&frames.size<2)return false;
                        if(key==='historyOn')for(const ms of [2200,3200,4100,6100,8100]){
                            drawExperiment(zoom.getContext('2d'),experiment.start+ms);
                            if(!$('state').textContent.endsWith(Math.floor(ms/970)%2?'Ctrl+Y':'Ctrl+Z'))return false;
                        }
                        el.click();
                        row.dispatchEvent(new Event('pointerleave'));
                        return !experiment&&!el.checked;
                    })")=="true","interactive effect previews");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    function cross(a,b){
                        const row=q(a).closest('.toggle'),next=q(b).closest('.toggle');
                        document.querySelector('[aria-controls='+row.parentElement.id+']').click();
                        if(next.previousElementSibling===row && Math.abs(next.getBoundingClientRect().top-row.getBoundingClientRect().bottom)>.1)return false;
                        row.dispatchEvent(new PointerEvent('pointerenter'));
                        row.dispatchEvent(new PointerEvent('pointerleave',{relatedTarget:row.nextElementSibling}));
                        if(experiment?.input!==q(a))return false;
                        next.dispatchEvent(new PointerEvent('pointerenter'));
                        if(experiment?.input!==q(b))return false;
                        row.parentElement.dispatchEvent(new PointerEvent('pointerleave'));
                        return !experiment;
                    }
                    return cross('ctrlDragOn','linkDragOn') && cross('linkDragOn','systemZoomOn') && cross('systemZoomOn','sliderOn') && cross('sliderOn','forbidden') &&
                        cross('findOn','saveOn') && cross('historyOn','volumeOn') && cross('volumeOn','shortcutsOn') && cross('shortcutsOn','mediaOn') && cross('mediaOn','languageOn') && cross('languageOn','capsOn') &&
                        cross('penOn','browserOpenOn')")=="true","continuous hover across effects and divider");
                Check(Js(w,@"document.getElementById('browserGroup').click();
                    const rows=[...document.querySelectorAll('#appEffects input[id^=browser]')];
                    return rows.length===6 && rows.every(el=>{
                        const row=el.closest('label');
                        row.dispatchEvent(new Event('pointerenter'));
                        if(experiment?.input!==el||!el.checked||!row.offsetHeight)return false;
                        for(const ms of [0,150,480,1000,1650])drawExperiment(zoom.getContext('2d'),experiment.start+ms);
                        el.click();
                        row.dispatchEvent(new Event('pointerleave'));
                        return !experiment&&!el.checked;
                    })")=="true","six browser previews");
                Js(w,"document.getElementById('commonGroup').click()");
                Js(w,@"const q=s=>document.querySelector(s);
                    q('#morph').click(); q('#theme').click();
                    q('#trailSize').value=23;
                    q('#typingStyles').click();
                    q('#typing:not([hidden]) button:last-child').click();
                    q('#typingThreshold').value=7;q('#typingDelay').value=1550;
                    q('#typingStartDelay').value=300;q('#sleepDelay').value=23;
                    q('#hotkeyOn').click();
                    const hover=q('#hoverSize');hover.value=115;hover.dispatchEvent(new Event('input',{bubbles:true}));
                    const size=q('#size');size.value=9;size.dispatchEvent(new Event('input',{bubbles:true}));
                    size.dispatchEvent(new Event('change',{bubbles:true}));");
                Wait(()=>app.settings.size==9,"UI → settings");
                Settings s=app.settings;
                Check(!s.enabled && !s.hotkeyOn && !s.light && s.trailSize==23 && s.hoverSize==115 && s.typingChoice==2,
                    "UI choices: "+storage.json.Serialize(s));
                Check(s.typingThreshold==7 && s.typingDelay==1550,"typing settings");
                app.Hotkey();
                Check(!app.settings.enabled,"disabled hotkey");
                Check(s.typingStartDelay==300 && !s.sleepOn && s.sleepDelay==23,"independent timings");
                Check(!s.longPressOn && !s.busyOn && !s.workingOn &&
                    !s.wakeOn && !s.idleOn,"save reaction switches");
                Check(!s.releaseOn && !s.weightOn && !s.saveOn && !s.pickOn && !s.penOn && !s.historyOn && !s.sliderOn &&
                    !s.findOn && !s.systemZoomOn && !s.linkDragOn && !s.shortcutsOn && !s.mediaOn && !s.ctrlDragOn && !s.volumeOn && !s.navigationOn && !s.languageOn && !s.capsOn && !s.browserZoomOn,"save effect switches");
                Check(!s.browserOpenOn && !s.browserCloseOn && !s.browserSwitchOn &&
                    !s.browserLoadOn && !s.browserVideoOn,"save browser effects");
                Js(w,"document.querySelector('#startup').click()");
                Wait(()=>startup.Active,"startup on");
                Wait(()=>Js(w,"return !document.querySelector('#startup').disabled")=="true","startup confirm");
                Js(w,"document.querySelector('#startup').click()");
                Wait(()=>!startup.Active,"startup off");
                Js(w,"document.querySelector('#testMode').click();document.querySelector('#download').click()");
                Wait(()=>w.testDownload!=null,"PNG");
                Check(w.testDownload.Length>1000,"PNG data");
                Check(Js(w,"return !document.querySelector('#playground').hidden")=="true","playground");
                Wait(()=>storage.Load().size==9,"autosave");
                Check(Js(w,@"return outline==='auto' && borderColor==='#ffffff'")=="true","initial outline");
                Check(Js(w,@"document.querySelector('#accentPalette button:nth-child(2)').click();
                    const c=document.createElement('canvas').getContext('2d');
                    c.translate(10,10);c.scale(2,2);
                    drawDrop(c,{length:0,diameter:8},false,cursorTint(.5));
                    const p=c.getImageData(10,2,1,16).data;
                    return borderColor==='#767676' && p[4*4]-p[11*4]>100 && Math.abs(p[4]-p[14*4])<8")=="true","white accent on a dark cursor");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    if(!q('stylePanel').contains(q('diskPalette')) || !q('formPanel').contains(q('diskSize')))return false;
                    q('diskOn').click();
                    const disabled=q('customDisk').disabled && q('diskPalette').firstElementChild.disabled && q('diskSize').disabled;
                    if(q('shadowOn').disabled||q('shadowOn').checked||!q('formPanel').contains(q('shadowOn')))return false;
                    q('shadowOn').click();
                    if(!window.hyprStudio.snapshot().shadowOn)return false;
                    q('shadowOn').click();
                    q('diskOn').click();
                    return disabled && !q('customDisk').disabled && !q('diskSize').disabled;")=="true","halo color and size controls");
                Check(Js(w,@"const follow=$('followRipple');
                    if(follow.checked||follow.disabled)return false;
                    follow.click();$('ripple').click();return follow.checked&&follow.disabled;")=="true","follow clicks depends on ripples");
                Js(w,@"$('context').click();
                    for(const id of ['custom','customDisk','customAccent']){
                      const p=document.getElementById(id);p.value='#ffc64d';
                      p.dispatchEvent(new Event('input',{bubbles:true}));p.dispatchEvent(new Event('change',{bubbles:true}));
                    }");
                Js(w,"$('liveHalo').click(); $('diskOn').click()");
                Wait(()=>app.settings.diskColor=="#ffc64d" && app.settings.accent=="#ffc64d","color controls");
                Check(!app.settings.context && !app.settings.ripple && app.settings.followRipple && !app.settings.diskOn && app.settings.color=="#ffc64d","switches");
                Check(Js(w,@"return borderColor==='#000000'")=="true","auto outline for light colors");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    q('adaptiveOn').click();const first=borderColor;
                    q('theme').click();const second=borderColor;q('theme').click();
                    return first!==second && borderColor===first && outline==='auto';")=="true","adaptive preview contrast");
                Js(w,@"const p=document.getElementById('customOutline');p.value='#2475ac';
                    p.dispatchEvent(new Event('input',{bubbles:true}));");
                Wait(()=>app.settings.outline=="#2475ac","custom outline");
                Check(!app.settings.adaptiveOn,"manual outline takes priority");
                w.Close();
                Check(app.window==null,"close to tray");
                app.Open();
                w=app.window;
                Ready(w);
                Check(Js(w,"return document.querySelector('#size').valueAsNumber")=="9","reload UI");
                Check(Js(w,"return root.lang==='ru' && $('language').value==='ru'")=="true","reload language");
                Check(Js(w,"return outline==='#2475ac' && borderColor===outline && !!document.querySelector('#outlineControls .chosen')")=="true","reload outline");
                Check(Js(w,"return reactionChecks.length===29 && reactionChecks.every(x=>!x.checked) && !$('checkUpdates').checked")=="true","reload reactions and effects");
                Check(Js(w,@"return $('followRipple').checked&&$('followRipple').disabled")=="true","reload click ripple preference");
                Check(Js(w,"return hotkeyMods===6 && hotkeyKey===75 && excluded[0]==='Example.exe'")=="true","reload shortcut and exclusions");
                if(EyeSampler.Supported)
                    Check(Js(w,@"if(!$('hideVideo').checked||$('hideScreenshots').checked)return false;
                        $('hideScreenshots').click();return $('hideScreenshots').checked && $('hideVideo').checked;")=="true","reload separate capture options");
                Check(Js(w,"return document.getElementById('typingStartDelay').valueAsNumber===300 && sleepDelay.disabled && sleepDelay.valueAsNumber===23")=="true","reload timings");
                Check(Js(w,"return !document.getElementById('hotkeyOn').checked")=="true","reload hotkey preference");
                Check(Js(w,"return document.getElementById('typingThreshold').valueAsNumber===7 && document.getElementById('typingDelay').valueAsNumber===1550")=="true","reload typing settings");
                Check(Js(w,@"const q=id=>document.getElementById(id);
                    if(q('morph').getAttribute('aria-checked')==='false')q('morph').click();
                    if(!q('liveHalo').checked||!q('liveHalo').disabled)return false;
                    q('reset').click();if(!q('resetPrompt').open)return false;
                    q('cancelReset').click();if(q('size').valueAsNumber!==9)return false;
                    q('reset').click();q('confirmReset').click();
                    if(q('size').valueAsNumber!==8||q('context').checked||q('hotkeyOn').checked||outline!=='#2475ac')return false;
                    if(q('liveHalo').checked||q('liveHalo').disabled)return false;
                    q('undo').click();
                    if(q('size').valueAsNumber!==9||!q('liveHalo').checked)return false;
                    q('reset').click();q('confirmReset').click();
                    return !q('resetPrompt').open;")=="true","shape-only reset, cancellation and undo");
                Wait(()=>app.settings.enabled && app.settings.size==8,"reset");
                Check(Js(w,@"document.querySelector('[aria-controls=motionPanel]').click();
                    $('duration').value=900;
                    $('followDelay').value=120;
                    $('reset').click();
                    if(!$('resetTitle').textContent.includes($('panelTitle').textContent))return false;
                    $('confirmReset').click();
                    return $('context').checked && $('duration').value==='400' && $('followDelay').value==='65' && !$('hotkeyOn').checked;")=="true","motion-only reset");
                Wait(()=>app.settings.context && app.settings.duration==400,"motion defaults");
                app.Flush();
                var motionReset=storage.Load();
                Check(motionReset.outline=="#2475ac" && motionReset.accent=="#ffc64d" && !motionReset.hotkeyOn &&
                    !motionReset.ripple && motionReset.hotkeyKey==75 && motionReset.typingThreshold==7,"other tabs preserved on disk");
                Check(Js(w,@"function reset(id){
                        document.querySelector('[aria-controls='+id+']').click();
                        $('reset').click();$('confirmReset').click();
                    }
                    reset('effectsPanel');
                    if(!$('ripple').checked||$('browserOpenOn').checked)return false;
                    if($('saveOn').checked||$('penOn').checked)return false;
                    reset('keyEffects');
                    if(!$('saveOn').checked||$('penOn').checked)return false;
                    reset('appEffects');
                    reset('timingPanel');reset('stylePanel');
                    if(!$('browserOpenOn').checked||$('hotkeyOn').checked||!$('batterySaver').checked||!$('coveredDot').checked)return false;
                    reset('systemPage');
                    return !$('batterySaver').checked && !$('coveredDot').checked && $('hotkeyOn').checked && hotkeyMods===7 && hotkeyKey===70 &&
                        excluded[0]==='Example.exe' && !$('startup').checked;")=="true","separate effect groups, colors, timing and system");
                Wait(()=>app.settings.hotkeyOn && app.settings.hotkeyKey==70 && !app.settings.batterySaver,"system reset");
                app.Flush();
                var reset=storage.Load();
                Check(reset.ripple && !reset.followRipple,"restore stationary ripples by default");
                Check(reset.hideScreenshots && !reset.hideVideo && !reset.coveredDot && !startup.Active,"system defaults preserve startup");
                Check(reset.outline=="auto" && Js(w,"return borderColor==='#ffffff'")=="true","reset outline");
                CheckDefaults(reset);
                Check(!reset.longPressOn && !reset.busyOn && !reset.workingOn && reset.typingChoice==2,
                    "tab resets leave gallery choices alone");
                Check(reset.releaseOn && reset.weightOn && reset.saveOn && reset.pickOn && reset.penOn && reset.checkUpdates,"reset effects and updates");
                Check(reset.browserOpenOn && reset.browserCloseOn && reset.browserSwitchOn &&
                    reset.browserLoadOn && reset.browserVideoOn,"reset browser reactions");
                Check(reset.enabled && reset.hotkeyOn && !reset.aeOn && !reset.prOn &&
                    reset.bindings.ContainsKey("prSlip"),"reset keeps app switches and custom mapping");
                log.WriteLine("OK WebView2 bridge, themes, choices, live toggle, isolated startup, PNG, autosave, reopen, reset");
                w.Basic(new InvalidOperationException("test renderer exit"));
                Check(!w.ready && w.refreshBasic!=null && w.web.IsDisposed,"fallback after WebView2 failure");
                var size=(NumericUpDown)w.Controls.Find("size",true)[0];
                var delay=(NumericUpDown)w.Controls.Find("followDelay",true)[0];
                var language=(ComboBox)w.Controls.Find("language",true)[0];
                var stats=(CheckBox)w.Controls.Find("diagnostics",true)[0];
                Check(!stats.Checked && w.diagnostics==null,"fallback measurements start off");
                stats.Checked=true;
                Check(w.diagnostics!=null,"fallback measurements enabled");
                w.Hide();
                Check(w.diagnostics==null,"stop measurements while hidden");
                w.Show();
                Check(w.diagnostics!=null,"resume measurements on show");
                stats.Checked=false;
                Check(w.diagnostics==null,"disable fallback measurements");
                Check(language.SelectedIndex==1,"fallback language");
                var extra=new[]{"systemZoomOn","linkDragOn","shortcutsOn","mediaOn","ctrlDragOn","volumeOn","findOn","navigationOn","languageOn","capsOn"}
                    .Select(id=>(CheckBox)w.Controls.Find(id,true)[0]).ToArray();
                var captions=extra.Select(box=>box.Text).ToArray();
                language.SelectedIndex=0;
                Check(app.settings.language=="en","change language in basic settings");
                foreach(string id in new[]{"releaseOn","pickOn","penOn","saveOn","weightOn","checkUpdates"})
                    Check(((CheckBox)w.Controls.Find(id,true)[0]).Checked,"fallback "+id);
                for(int i=0;i<extra.Length;i++)
                {
                    var box=extra[i];
                    var panel=(FlowLayoutPanel)box.Parent;
                    panel.ScrollControlIntoView(box);
                    Check(box.Checked && box.CanSelect && panel.ClientRectangle.IntersectsWith(box.Bounds) &&
                        box.Text.Length>0 && captions[i].Length>0 && box.Text!=captions[i],"localized fallback "+box.Name);
                    box.Checked=false;
                }
                size.Value=12;
                delay.Value=95;
                app.Hotkey();
                app.Flush();
                var basic=storage.Load();
                Check(!basic.findOn && !basic.systemZoomOn && !basic.linkDragOn && !basic.shortcutsOn && !basic.mediaOn && !basic.ctrlDragOn && !basic.volumeOn && !basic.navigationOn && !basic.languageOn && !basic.capsOn,"fallback effect switches");
                Check(!basic.enabled && basic.size==12 && basic.followDelay==95 && basic.bindings.ContainsKey("prSlip"),"fallback settings and hotkey");
                log.WriteLine("OK built-in settings after WebView2 failure, preferences preserved");
                w.Close();
                const string browser="WEBVIEW2_BROWSER_EXECUTABLE_FOLDER";
                string original=Environment.GetEnvironmentVariable(browser);
                try
                {
                    Environment.SetEnvironmentVariable(browser,Path.Combine(storage.folder,"absent-runtime"));
                    app.Open(); w=app.window;
                    Wait(()=>w.refreshBasic!=null || w.ready,"missing WebView2 Runtime");
                    Check(w.refreshBasic!=null && !w.ready && w.failure!=null && !(w.failure is TimeoutException),"missing runtime fallback");
                    Check(((NumericUpDown)w.Controls.Find("size",true)[0]).Value==12,"basic settings persisted");
                    log.WriteLine("OK missing runtime, native controls available ({0})",w.failure.GetType().Name);
                }
                finally { Environment.SetEnvironmentVariable(browser,original); }
            }
        }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr handle,int message,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr handle,int message,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr handle,int cmd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string title,uint style,
            int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr handle);
        [DllImport("user32.dll",EntryPoint="CopyImage")] static extern IntPtr CopyImage(IntPtr h,int type,int w,int ht,int flags);
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);
        static void Displays(StreamWriter log)
        {
            using (var legacy=new FrameClock(false))
            {
                Check(!legacy.HighResolution,"legacy timer");
                Check(legacy.Delay(480,0,48000,true)==100 && legacy.Delay(480,125,48000,true)==75 &&
                    legacy.Delay(480,307,48000,true)==0 && legacy.Delay(480,315,48000,true)==85,
                    "immediate input after a missed display deadline");
                Check(legacy.Delay(480,24007,48000,true)==0 && legacy.Delay(480,24218,48000,true)==82 &&
                    legacy.Delay(480,24911,48000,false)==89 && legacy.Delay(240,24911,48000,true)==200,
                    "skip stalled frames, bound retries and preserve capped intervals");
                var elapsed=Stopwatch.StartNew();
                legacy.Wait(120); legacy.Wait(240);
                Check(elapsed.ElapsedMilliseconds>=8,"legacy timer deadlines");
            }
            var d=new Display();
            foreach (int hz in new[]{24,30,50,60,75,90,100,120,144,165,170,180,200,240,250,270,300,360,480,500,540,600})
            {
                d.SetRate(hz-.06,hz-1,false);
                Check(d.active>=120 && d.active%hz==0 && d.steady>=100 && d.steady%hz==0 &&
                    d.quiet>=60 && d.quiet<=d.steady && (hz!=240 || d.quiet==60) &&
                    (hz<60 || d.active==(hz<=250?2*hz:hz)),"rate "+hz);
            }
            d.SetRate(0,170,false);
            Check(d.active==340,"integer display mode fallback");
            d.SetRate(0,1,true);
            Check(d.active==340,"temporary mode query failure");
            d.SetRate(double.NaN,0,false);
            Check(d.active==240 && d.refresh==0,"unknown display");
            var work=new System.Drawing.Rectangle(-1280,-160,1280,720);
            var outside=new System.Drawing.Rectangle(1920,1080,1800,1024);
            Check(Studio.Fit(work,outside,new System.Drawing.Size(780,570))==work,"unplugged display");
            var small=new System.Drawing.Rectangle(-2900,-1500,410,200);
            var fitted=Studio.Fit(work,small,new System.Drawing.Size(780,570));
            Check(work.Contains(fitted) && fitted.Width==780 && fitted.Height==570,"negative origin and minimum");
            foreach (var screen in Screen.AllScreens)
            {
                var b=screen.Bounds;
                var point=new XY(b.Left+b.Width/2,b.Top+b.Height/2);
                d.Update(point,0,true);
                Check(d.device==screen.DeviceName && d.scale>=1 && d.scale<=5,"monitor identity and scale");
                log.WriteLine("OK display {0} {1}x{2} at ({3},{4}) {5:P0} {6:F3} Hz -> {7} active, {8} idle ticks/s",
                    d.device,b.Width,b.Height,b.Left,b.Top,d.scale,d.refresh,d.active,d.quiet);
            }
        }
        static void NativeTest()
        {
            Process helper;
            using (var safe=new Visibility())
            using (var input=new InputWindow())
            using (var bar=new TrackBar())
            {
                var sample=new Input {kind="dot"};
                using(var clock=new FrameClock())
                {
                    Application.DoEvents();
                    Check(PostMessage(input.Handle,0x8001,IntPtr.Zero,IntPtr.Zero),"post wake-up message");
                    var elapsed=Stopwatch.StartNew();
                    clock.Wait(4,true);
                    Check(elapsed.ElapsedMilliseconds<100,"queued message did not interrupt idle wait");
                    Application.DoEvents();
                }
                input.Refine(ref sample,bar.Handle);
                Check(sample.kind=="slider","Windows trackbar");
                InteractionTests.CheckTyping(input);
                ShortcutTests.Run(input);
                InteractionTests.CheckEditingAndWheel(input);
                using(var host=new Form { Width=1100,Height=760 })
                using(var pane=new Panel { Width=600,Height=320,Parent=host })
                using(var list=new Panel { Width=300,Height=250,Parent=host })
                using(var field=new TextBox { Parent=host })
                {
                    // A child created before its parent is parked under a WinForms helper window.
                    Check(host.Handle!=IntPtr.Zero,"create hidden panel host first");
                    foreach(string id in new[]{"aeTextEdit","prTextEdit","aeHorizontalText","prVerticalTextBox"})
                    {
                        sample.kind=id;
                        input.Refine(ref sample,pane.Handle);
                        Check(sample.kind==id,"keep canvas text tool");
                        input.Refine(ref sample,field.Handle);
                        Check(sample.kind=="text","use Windows caret in Adobe edit fields");
                    }
                    Check(!input.Composition(pane.Handle,host.Handle),"unnamed panel");
                    input.RememberViewer(host.Handle,host.Handle);
                    Check(!input.Composition(host.Handle,host.Handle),"never zoom whole host");
                    input.RememberViewer(pane.Handle,host.Handle);
                    Check(input.Composition(pane.Handle,host.Handle) && !input.Composition(list.Handle,host.Handle),
                        "recognize AE zoom panel only");
                    list.Text="Composition: Test";
                    Check(input.Composition(list.Handle,host.Handle),"explicit composition");
                    list.Text="Таймлайн: Test";
                    Check(input.Timeline(list.Handle,host.Handle) && !input.Timeline(pane.Handle,host.Handle),"Premiere timeline only");
                    Check(input.Timeline(list.Handle,host.Handle,ae:true),"localized AE timeline");
                    var marker=new Input {kind="aeResizeHorizontal",timelineDrag=true};
                    input.CheckTimelineDrag(ref marker,list.Handle,host.Handle);
                    Check(marker.timelineDrag,"named AE handle on the timeline");
                    input.CheckTimelineDrag(ref marker,pane.Handle,host.Handle);
                    Check(!marker.timelineDrag,"ordinary panel resize");
                    input.CheckTimelineDrag(ref marker,list.Handle,host.Handle);
                    Check(!marker.timelineDrag,"panel splitter in the timeline");
                    list.Text="";
                    Check(!input.RememberTimeline("aeHandPointSlider",list.Handle,host.Handle) &&
                        !input.RememberTimeline("prAudioFade",list.Handle,host.Handle) &&
                        !input.Timeline(list.Handle,host.Handle,ae:true) &&
                        input.RememberTimeline("aeSlip",list.Handle,host.Handle) &&
                        input.Timeline(list.Handle,host.Handle,ae:true) && !input.Timeline(list.Handle,host.Handle),
                        "recognize an unnamed AE timeline independently of Premiere");
                    list.Text="Таймлайн: Test";
                    foreach (int d in new[]{1,2})
                    {
                        var tab=new InputWindow.Bounds {right=2179*d,bottom=551*d};
                        var search=new InputWindow.Bounds {left=140*d,top=10*d,right=363*d,bottom=26*d};
                        Check(InputWindow.AeTimelineLayout(tab,search,d),"AE search beside the time display");
                        search.left=10*d;
                        Check(!InputWindow.AeTimelineLayout(tab,search,d),"left-aligned search in another AE panel");
                        var tools=new InputWindow.Bounds {left=439*d,top=79*d,right=508*d,bottom=1372*d};
                        var frame=new InputWindow.Bounds {left=508*d,top=79*d,right=2485*d,bottom=1372*d};
                        Check(InputWindow.TimelineLayout(frame,tools,d),"Premiere timeline before first tool hover");
                        frame.left=0; frame.right=2560*d;
                        Check(!InputWindow.TimelineLayout(frame,tools,d),"full-width Premiere export panel");
                        frame.left=508*d; frame.bottom=690*d;
                        Check(!InputWindow.TimelineLayout(frame,tools,d),"unrelated panel beside tools");
                    }
                    Check(input.Timeline(pane.Handle,host.Handle,true) && !input.Timeline(pane.Handle,host.Handle),
                        "Premiere selection hint lasts one frame");
                    Check(!input.RememberTimeline("prHand",pane.Handle,host.Handle) &&
                        input.RememberTimeline("prRazor",pane.Handle,host.Handle) && input.Timeline(pane.Handle,host.Handle),
                        "learn timeline for the ordinary selection dot");
                    pane.Text="Export";
                    Check(!input.Timeline(pane.Handle,host.Handle,true),"export overrides a reused timeline panel");
                    host.Text="Экспорт";
                    Check(!input.Timeline(list.Handle,host.Handle) && !input.Timeline(host.Handle,host.Handle,true),
                        "never apply timeline direction to an export window");
                }
                Pointers.Info info;
                for (int frame=0;frame<120;frame++)
                    Check(Pointers.Read(out info),"Windows cursor query at frame "+frame);
                safe.Cover(false);
                helper=Process.GetProcessById(safe.GuardId);
                Check(helper.Handle!=IntPtr.Zero,"hold the recovery process handle through renderer shutdown");
            }
            using(helper)
                Check(helper.WaitForExit(3000) && helper.ExitCode==0,"release recovery while the tray is still running");
        }
        internal static unsafe byte[] Raster(Renderer renderer,Motion motion,Settings s,double now=100)
        {
            const int w=80;
            var pixels=new byte[w*w*4];
            fixed(byte* ptr=pixels)renderer.Draw((IntPtr)ptr,w,w,w*4,2,motion,s,now);
            return pixels;
        }

        static void ShadowTest()
        {
            var renderer=new Renderer();
            var m=new Motion();
            var s=new Settings {reduced=true,diskOn=false};
            m.Reset(0,0);
            m.Tick(s,"dot",0,0,false,0,0,0,0,.01);
            byte[] flat=Raster(renderer,m,s);
            s.shadowOn=true;
            byte[] shadow=Raster(renderer,m,s);
            int center=4*(40*80+40),below=center+4*80*10+3;
            Check(shadow[below]>shadow[below-4*80*21] && shadow[below]>shadow[below+4*80*3] &&
                shadow[below+4*80*3]>0 && flat[below]==0,"soft downward shadow");
            for(int i=0;i<4;i++)Check(flat[center+i]==shadow[center+i],"shadow preserves the hotspot");
            s.diskOn=true;s.diskSize=26;
            byte[] halo=Raster(renderer,m,s);
            s.shadowOn=false;
            flat=Raster(renderer,m,s);
            for(int i=center+4*80*21;i<flat.Length;i++)Check(flat[i]==halo[i],"halo casts no shadow");
        }

        static void HistorySweepTest()
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false,size=8,edge=1,color="#101010",accent="#ff3010"};
            foreach(string kind in new[]{"text","aeTextEdit","prVerticalText","aeHandPointSlider","aeResizeHorizontal","prHandPointSlider","prResizeHorizontal"})
            foreach(EditGesture key in new[]{EditGesture.Undo,EditGesture.Redo})
            {
                var motion=new Motion();
                s.reduced=true;
                motion.Tick(s,kind,0,0,false,0,0,0,0,.005);
                s.reduced=false;
                var basis=Raster(renderer,motion,s,0);
                var f=new Input{kind=kind,gesture=key};
                var a=motion.actions;
                a.Step(f,s,f.p,1,0,.005,false);
                bool vertical=kind=="text" || kind=="aeTextEdit";
                foreach(int ms in new[]{103,330})
                {
                    var frame=Raster(renderer,motion,s,ms);
                    double moment=0;
                    for(int i=0;i<80*80;i++)
                    {
                        int j=4*i;
                        Check(frame[j+3]==basis[j+3],"history silhouette "+kind);
                        moment+=((vertical?i/80:i%80)-39.5)*(frame[j+2]-frame[j]);
                    }
                    Check(moment*(key==EditGesture.Undo?1:-1)*(ms<200?1:-1)>500,"history direction "+kind+" "+ms);
                }
                var prior=Raster(renderer,motion,s,340);
                f.gesture=key==EditGesture.Undo?EditGesture.Redo:EditGesture.Undo;
                a.Step(f,s,f.p,1,340,.005,false);
                Check(prior.SequenceEqual(Raster(renderer,motion,s,340)),"history reversal "+kind);
                Check(basis.SequenceEqual(Raster(renderer,motion,s,900)),"history recovery "+kind);
                f.kind="dot";
                prior=Raster(renderer,motion,s,440);
                a.Step(f,s,f.p,1,440,.005,false);
                Check(prior.SequenceEqual(Raster(renderer,motion,s,440)),"sweep to orbit "+kind);
                f.kind=kind;
                prior=Raster(renderer,motion,s,580);
                a.Step(f,s,f.p,1,580,.005,false);
                Check(prior.SequenceEqual(Raster(renderer,motion,s,580)),"orbit to sweep "+kind);
            }
        }

        static void WheelExitTest()
        {
            var renderer=new Renderer();
            var s=new Settings {diskOn=false,size=8,edge=0,color="#000000",accent="#ff0000"};
            foreach(bool horizontal in new[]{false,true})
            foreach(int sign in new[]{-1,1})
            {
                var input=new Input {kind="dot",horizontal=horizontal,wheel=120*sign};
                var state=new Interactions();
                state.Reset(new XY(0,0),1,0);
                for(int ms=5;ms<=500;ms+=5)
                {
                    if(ms>200){
                        int travel=(ms-200)*sign;
                        input.p=horizontal?new XY(0,travel):new XY(travel,0);
                    }
                    state.Step(input,s,ms,.005,1);
                    input.wheel=0;
                    if(ms==205)Check(state.kind!="dot","wheel ended on a small tremor");
                    if(ms!=285)continue;
                    Check(state.kind=="dot","wheel held after sideways motion");
                    var pixels=Raster(renderer,state.motion,s,ms);
                    double moment=0,mass=0;
                    for(int i=0;i<80*80;i++){
                        double red=pixels[i*4+2];
                        mass+=red;
                        moment+=red*((horizontal?i/80:i%80)-39.5);
                    }
                    Check(pixels[(40*80+40)*4+3]==255 && sign*moment>.4*mass,"scroll tip missed the turn");
                }
                var pose=state.motion.b.value;
                Check(pose.scrollX==0 && pose.scrollY==0 && pose.tail>.95,"wheel exit did not settle");
            }
        }

        static void OutlineTest()
        {
            var renderer=new Renderer();
            var motion=new Motion();
            var s=new Settings { reduced=true,diskOn=false,color="#ff0000",accent="#0000ff",outline="#00ff00" };
            foreach(string kind in new[]{"dot","link","text","typing","scrollY","busy","aePen","prRazorNA"})
            {
                motion.Reset(0,0);
                motion.Tick(s,kind,0,0,false,0,0,1,1,.01);
                var pixels=Raster(renderer,motion,s);
                int above=0,below=0;
                for(int i=0;i<pixels.Length;i+=4)
                {
                    // Pure RGB primaries make any stray grey or white contour measurable.
                    if(Math.Abs(pixels[i]+pixels[i+1]+pixels[i+2]-pixels[i+3])>3)
                        throw new Exception("Mixed outline on "+kind);
                    if(i<pixels.Length/2)above+=pixels[i+1];else below+=pixels[i+1];
                }
                Check(above>255 && below>255,"missing outline on "+kind);
            }
            s.color="#161616";s.accent="#ffffff";s.outline="auto";
            var automatic=Raster(renderer,motion,s);
            s.outline="#767676";
            Check(automatic.SequenceEqual(Raster(renderer,motion,s)),
                "dark and light accents need a single contrasting outline");
            s.outline="auto";
            foreach(int size in new[]{6,8})
            {
                s.size=size;
                motion.Reset(0,0);
                motion.Tick(s,"dot",0,0,false,0,0,0,1,.004);
                motion.b.value.ink=.44;
                var transition=Raster(renderer,motion,s);
                // At 2x scale the radius in pixels equals the logical diameter.
                int top=40-size+1,bottom=39+size-1;
                Check(transition[((top+2)*80+40)*4]-transition[((bottom-2)*80+40)*4]>100 &&
                      transition[(top*80+40)*4]==transition[(bottom*80+40)*4],"link fade vanished on grey or tinted the outline");
            }
            foreach(string kind in new[]{"aeSelect","prSelect","prCursorID-5"})
            {
                motion.Reset(0,0);
                motion.Tick(s,kind,0,0,false,0,0,0,1,.004);
                s.reduced=false;
                motion.Press();
                for(int i=1;i<=25;i++)motion.Tick(s,kind,0,0,true,0,0,0,i*4,.004);
                var pressed=Raster(renderer,motion,s);
                Check(pressed[(40*80+40)*4]==22,"pressed selection dot lost its colour on "+kind);
                s.reduced=true;
            }
            s.edge=0;
            motion.Tick(s,"dot",0,0,false,0,0,0,1,.01);
            motion.trail[2].x=-7;
            var trail=Raster(renderer,motion,s);
            s.outline="#00ff00";
            Check(trail.SequenceEqual(Raster(renderer,motion,s)),"disabled outline on moving drop");
            s.edge=1;s.outline="auto";s.accent="#9388ef";
            motion.Reset(0,0);
            motion.Tick(s,"aePick",0,0,false,0,0,0,1,.004);
            motion.picked=0xffffff;
            var picked=Raster(renderer,motion,s);
            Check(renderer.Border=="#767676" && picked.Any(x=>x!=0),"white sample needs contrast");
            s.outline="#00ff00";Raster(renderer,motion,s);
            Check(renderer.Border==s.outline,"pick preserves manual outline");
            s.size=8;s.color="#000000";s.accent="#ff0000";
            motion.Reset(0,0);
            motion.Tick(s,"scrollY",0,0,false,0,0,1,1,.004);
            s.reduced=false;motion.rush=1;
            Check(Raster(renderer,motion,s,40).SequenceEqual(Raster(renderer,motion,s,310)),"steady scroll pulsed");
            s.reduced=true;
            motion.Reset(0,0);
            motion.actions.ban=1;
            var sign=Raster(renderer,motion,s);
            // A black fill cannot contribute to pixels shared only by the red band and green rim.
            for(int i=0;i<80*80;i++)
            {
                double x=i%80-39.5,y=i/80-39.5;
                if(x*x+y*y>=144)Check(Math.Abs(sign[i*4+1]+sign[i*4+2]-sign[i*4+3])<=1,"dark no-drop seam");
            }
            foreach(string app in new[]{"ae","pr"})
            foreach(string tool in new[]{"TextEdit","VerticalText","HorizontalText","VerticalTextBox"})
            {
                motion.Reset(0,0);
                motion.Tick(s,app+tool,0,0,false,0,0,0,1,.004);
                var text=Raster(renderer,motion,s);
                int stride=tool.StartsWith("Vertical",StringComparison.Ordinal)?1:80;
                if(tool=="HorizontalText" || tool=="VerticalTextBox")
                {
                    motion.Reset(0,0);
                    motion.Tick(s,app+(stride==1?"VerticalText":"TextEdit"),0,0,false,0,0,0,1,.004);
                    Check(text.SequenceEqual(Raster(renderer,motion,s)),"matching text creation and edit tool "+app+tool);
                }
                foreach(int d in new[]{-18,17})
                    Check(text[(40*80+40+d*stride)*4+2]>225,"unbroken text cap "+app+tool);
            }
            using(var sampler=new EyeSampler())
                Check(sampler.Sample(IntPtr.Zero,new XY(),0,true)==-1,"unavailable sample");
        }

        static void HeldNumberTest(Renderer renderer)
        {
            var motion=new Motion();
            var s=new Settings {size=8,spring=100,reduced=true,diskOn=false,color="#182130"};
            const int mid=40*80*4+3, center=mid+4*40;
            motion.Reset(0,0);
            motion.Tick(s,"aeHandPointSlider",0,0,true,0,0,0,0,.005);
            var held=Raster(renderer,motion,s,0);
            Check(held[center-1]==0x18 && held[center-2]==0x21 && held[center-3]==0x30,"numeric press keeps the base colour");
            s.reduced=false;
            bool split=false;
            var reverse=new Motion();
            s.reduced=true;
            reverse.Tick(s,"aeHandPointSlider",0,0,true,0,0,0,0,.005);
            s.reduced=false;
            for(int ms=5;ms<=240;ms+=5)
            {
                motion.Tick(s,"aeResizeHorizontal",ms*.5,0,true,0,0,0,ms,.005);
                reverse.Tick(s,"aeResizeHorizontal",-ms*.5,0,true,0,0,0,ms,.005);
                var frame=Raster(renderer,motion,s,ms);
                var mirrored=Raster(renderer,reverse,s,ms);
                int parts=0;
                bool inside=false;
                for(int x=0;x<80;x++)
                {
                    int alpha=frame[mid+4*x];
                    Check(Math.Abs(alpha-mirrored[mid+4*(79-x)])<=1,"numeric drag mirrors the active side");
                    if(alpha>=128 && !inside)parts++;
                    inside=alpha>=128;
                }
                Check(frame[center]==255 && (parts==3 || !split && parts==1),"numeric beads stay separate at "+ms+" ms");
                Check(frame[center-1]==held[center-1],"numeric drag keeps the base colour");
                if(ms==80)Check(frame[mid+4*(40+28)]>128,"numeric rail ends stretch before release");
                split=parts==3;
            }
            Check(motion.scrub>.8 && reverse.scrub<-.8,"numeric drag tracks horizontal motion");
            var rightward=Raster(renderer,motion,s,240);
            Func<byte[],int> balance=pixels=>{
                int sum=0;
                for(int y=0;y<80;y++)for(int x=0;x<40;x++)
                    sum+=pixels[(80*y+79-x)*4+3]-pixels[(80*y+x)*4+3];
                return sum;
            };
            Check(balance(rightward)>3000,"leading bead grows on horizontal drag");
            for(int ms=245;ms<=640;ms+=5)
                reverse.Tick(s,"aeResizeHorizontal",-120,0,true,0,0,0,ms,.005);
            Check(Math.Abs(balance(Raster(renderer,reverse,s,640)))<40,"stationary numeric hold stays symmetric");
            Check(split,"numeric drag resolves into three beads");
            int edge=80;
            for(int ms=245;ms<=540;ms+=5)
            {
                motion.Tick(s,"aeHandPointSlider",120,0,false,0,0,0,ms,.005);
                var frame=Raster(renderer,motion,s,ms);
                int right=79;
                while(right>40 && frame[mid+4*right]<128)right--;
                Check(right<=edge+1 && frame[center-1]==held[center-1],"numeric release never kicks back out or flashes");
                edge=Math.Min(edge,right);
            }
            // Leaving the value entirely should pull both beads inward from the first third.
            motion.Reset(0,0);
            s.reduced=true;
            motion.Tick(s,"aeResizeHorizontal",0,0,true,0,0,0,0,.005);
            Check(motion.scrub==0,"plain resize stayed symmetric");
            s.reduced=false;
            motion.Release(s);
            edge=80;
            for(int ms=5;ms<=300;ms+=5)
            {
                motion.Tick(s,"dot",0,0,false,0,0,0,ms,.005);
                var frame=Raster(renderer,motion,s,ms);
                int right=79;
                while(right>40 && frame[mid+4*right]<128)right--;
                Check(right<=edge && frame[center]==255,"numeric beads converge without reversing");
                if(ms==80)Check(right<65 && right>55,"numeric exit moves before the old rebound");
                edge=right;
            }
            Check(edge==47 && motion.b.value.reaction==0,"numeric exit settles at the base dot radius");
        }

        static void LayerEdgeTest(Renderer renderer)
        {
            Check(AdobeTools.Kind("ae","ResizeHorizontal_Left")=="aeTrim" &&
                AdobeTools.Kind("ae","ResizeHorizontal_Right")=="aeTrim" &&
                AdobeTools.Kind("ae","ResizeHorizontal")=="aeResizeHorizontal","separate layer edge resources");
            foreach(int hz in new[]{60,144,240})
            foreach(string kind in new[]{"aeTrim","aeHandPointSlider","aeResizeHorizontal","marker"})
            {
                var options=new Settings {diskOn=false,size=8};
                var model=new Motion();
                double dt=1.0/hz;
                for(int i=0;i<3*hz;i++)
                {
                    int x=(int)(Math.Min(1,Math.Max(0,i*dt-1))*16);
                    model.Tick(options,kind=="marker" || kind=="aeHandPointSlider" && i>hz?"aeResizeHorizontal":kind,
                        x,0,i>=hz,0,0,0,1000*i*dt,dt,kind=="marker" && i>=hz);
                    if(i==hz-1 && kind=="aeTrim")
                    {
                        byte[] edge=Raster(renderer,model,options,1000);
                        Check(edge[(40*80+40)*4+3]==255 && edge[(53*80+40)*4+3]>180,"layer edge has a vertical stem");
                    }
                    if(i==hz*2-1)Check(kind=="aeResizeHorizontal"?model.scrub==0:model.scrub>.35,
                        "fine adjustment follows sparse pixels at "+hz);
                }
                Check(Math.Abs(model.scrub)<.001,"stationary handles settle");
            }
        }

        static void RetargetTest()
        {
            var renderer=new Renderer();
            HeldNumberTest(renderer);
            LayerEdgeTest(renderer);
            var motion=new Motion();
            var s=new Settings { reduced=true,diskOn=false };
            foreach(bool pressed in new[]{true,false})
            {
                motion.Reset(0,0);
                s.reduced=true;
                motion.Tick(s,pressed?"aeHandPointSlider":"text",0,0,pressed,0,0,0,0,.01);
                s.reduced=false;
                for(int ms=5;ms<=75;ms+=5)motion.Tick(s,"aeHandPointSlider",0,0,pressed,0,0,0,ms,.005);
                var start=Raster(renderer,motion,s);
                motion.b.nextEffect=pressed?"aeResizeHorizontal":"aePen";
                motion.b.Retarget();
                var end=Raster(renderer,motion,s);
                for(int i=0;i<start.Length;i++)
                    Check(Math.Abs(start[i]-end[i])<=1,"jump when leaving a numeric value");
            }
            foreach(string tool in new[]{"aeHandPointSlider","aeResizeHorizontal"})
            {
                motion.Reset(0,0);
                s.reduced=true;
                motion.Tick(s,tool,0,0,true,0,0,0,0,.01);
                s.reduced=false;
                for(int ms=5;ms<=900;ms+=5)
                {
                    string target=ms<=400 || ms>480 && ms<=540 ? "text" : tool;
                    motion.Tick(s,target,0,0,false,0,0,0,ms,.005);
                    var p=motion.b.value;
                    Check(p.reaction+p.bar/8>.65 && motion.b.fold==0,"continuous numeric edit "+ms);
                    if(ms==100)Check(p.reaction>0 && p.bar>2,"grow the caret before the number rails disappear");
                    if(ms==400)Check(p.reaction==0 && p.bar>7,"settle on the standard caret");
                    if(ms==900)Check(p.reaction>.99 && p.bar<.2,"reverse numeric edit");
                }
            }
            motion.Reset(0,0);
            s.reduced=true;
            motion.Tick(s,"aeResizeHorizontal",0,0,false,0,0,0,1,.01);
            var b=motion.b;
            foreach(string kind in new[]{"aeScaleTRBL","prResizeVertical","prScaleTLBR","aeResizeHorizontal",
                "prRazor","prRazorNA","prMultiRazor","prRazorNA","prSlideNA","prExtract","prUIFInsert","prSlideNA",
                "aeTextEdit","aeVerticalText","aeHorizontalText","aeVerticalTextBox",
                "aeHand","aeZoomIn","aeHand","prHand","prZoomIn","prSlip","prSlide","prSlip"})
            {
                var before=Raster(renderer,motion,s);
                b.nextEffect=kind;b.Retarget();
                var after=Raster(renderer,motion,s);
                for(int i=0;i<before.Length;i++)
                    Check(Math.Abs(before[i]-after[i])<=1,"jump on interrupted transition to "+kind);
                b.toolProgress=.43;
            }
            s.duration=560; // The family timing checkpoints below are calibrated at 560 ms.
            foreach(var pair in new[]{new[]{"aePen","aePenAdd"},new[]{"prRazor","prRazorNA"},
                                      new[]{"aePen","aePick"},new[]{"prRazor","prSlip"}})
            {
                motion.Reset(0,0);
                s.reduced=true;
                motion.Tick(s,pair[0],0,0,false,0,0,0,0,.01);
                s.reduced=false;
                for(int ms=10;ms<=370;ms+=10)
                {
                    motion.Tick(s,pair[1],0,0,false,0,0,0,ms,.01);
                    if(ms==150 && pair[1]=="aePick")
                    {
                        var pixels=Raster(renderer,motion,s);
                        bool stroke=false;
                        for(int y=0;y<40;y++)for(int x=40;x<80;x++)
                            if((x-40)*(x-40)+(40-y)*(40-y)>144 && pixels[(y*80+x)*4+3]>130)stroke=true;
                        Check(stroke,"AE eyedropper visible by 150 ms");
                    }
                    if(ms==160)Check(motion.b.mix>.35 && motion.b.mix<1,"tool visible mid-transition "+pair[1]);
                    if(ms==(Renderer.MotionKey(pair[1]).StartsWith("ae",StringComparison.Ordinal)?220:260))
                        Check((motion.b.toolFrom==null)==Renderer.Related(pair[0],pair[1]),
                        "faster transition within a tool family "+pair[1]);
                }
                Check(motion.b.toolFrom==null && motion.b.effect==pair[1],"tool settled by 370 ms "+pair[1]);
            }
        }

        static void OptionsTest(Preferences prefs)
        {
            var s=new Settings { feel="soft",dotDeform=166,otherDeform=-5,followDelay=101,hotkeyMods=3,hotkeyKey=74,
                findOn=false,ctrlDragOn=false,volumeOn=false,navigationOn=false,languageOn=false,capsOn=false,
                excluded=new[]{"Example.exe"},hideScreenshots=true,hideVideo=true,followRipple=true,adaptiveOn=true,shadowOn=true,
                liveHalo=true }.Validate();
            Check(s.dotDeform==150 && s.otherDeform==0 && SystemPolicy.Matches(s.excluded,"example.EXE") &&
                !SystemPolicy.Matches(s.excluded,"other.exe"),"deformation and app exclusions");
            Check(s.followDelay==100 && new Settings{followDelay=-5}.Validate().followDelay==0 &&
                new Settings{followDelay=160}.Validate().followDelay==150,"follow delay range and step");
            Check(SystemPolicy.Rate(240,false,false)==240 && SystemPolicy.Rate(240,true,false)==90 &&
                SystemPolicy.Rate(60,true,false)==60 && SystemPolicy.Rate(120,true,true)==30,"battery limits");
            var bg=new BackgroundContrast();
            Check(bg.Blend(0,0)=="#ffffff" && bg.Blend(130,50)=="#ffffff","outline stability");
            for(int i=1;i<=12;i++)bg.Blend(255,50+i*50);
            Check(bg.Blend(255,700)=="#101010","outline settles on light background");
            var library=new Presets(prefs);
            library.Save("Test",s);
            library.Assign("Editor.exe","Test");
            library=new Presets(prefs);
            var common=new Settings {size=12,hotkeyOn=false,reduced=true,checkUpdates=false,profiles=library.profiles};
            var local=Presets.ForApp(common,"EDITOR.EXE");
            Check(local.size==s.size && local.feel=="soft" && local.followDelay==100 && !local.hotkeyOn && local.reduced && !local.checkUpdates &&
                !local.findOn && !local.ctrlDragOn && !local.volumeOn && !local.navigationOn && !local.languageOn && !local.capsOn &&
                local.liveHalo && !common.liveHalo &&
                !local.hideVideo && local.excluded.Length==0 && common.size==12 &&
                Presets.ForApp(common,"Other.exe")==common,"switch app style without overriding system settings");
            using(var host=new Form())
            using(var self=Process.GetCurrentProcess())
            {
                string exe=self.ProcessName+".exe";
                library.Assign(exe,"Test");
                var policy=new SystemPolicy();
                Check(!policy.Pause(common,host.Handle,IntPtr.Zero,0) && policy.Active.size==s.size,"profile under cursor");
                Check(!policy.Pause(common,IntPtr.Zero,host.Handle,8) && policy.Active==common,"leave profiled app");
                var excluded=common.Copy();
                excluded.excluded=new[]{exe};
                Check(policy.Pause(excluded,host.Handle,IntPtr.Zero,16) && policy.Active==excluded,"exclusion priority");
                library.Assign(exe,null);
            }
            try {library.Assign(@"C:\Editor.exe","Test");throw new Exception("accepted app path");}
            catch(FormatException){}
            var path=Path.Combine(prefs.folder,"test-style.json");
            string data=library.Export("Test");
            Check(!data.Contains("Editor.exe") && !data.Contains("\"apps\"") && !prefs.json.Serialize(common).Contains("Editor.exe"),
                "local assignments stay out of exported presets and global settings");
            Check(!data.Contains("hotkey") && !data.Contains("excluded") && !data.Contains("hideCapture") &&
                !data.Contains("hideScreenshots") && !data.Contains("hideVideo") && !data.Contains("bindings") && !data.Contains("checkUpdates"),
                "portable style contains no system settings");
            Check(!data.Contains("sparks") && !data.Contains("cutOn") && !data.Contains("selectAllOn") && !data.Contains("forbiddenOn") && !data.Contains("fastScrollOn") && !data.Contains("\"profile\"") &&
                !data.Contains("textChoice") && !data.Contains("keyEffectsOn"),"retired preset options");
            File.WriteAllText(path,data.Replace("\"followRipple\":true,","").Replace("\"shadowOn\":true,","")
                .Replace("\"liveHalo\":true,","")
                .Replace("\"findOn\":","\"cutOn\":false,\"selectAllOn\":false,\"textChoice\":2,\"keyEffectsOn\":true,\"profile\":1,\"forbiddenOn\":false,\"fastScrollOn\":false,\"findOn\":"));
            library.Import(path);
            library=new Presets(prefs);
            var actions=new[]{"findOn","ctrlDragOn","volumeOn","navigationOn","languageOn","capsOn"};
            Check(library.items.Count==2 && library.items[0].name=="Test (2)" &&
                actions.All(id=>!(bool)library.items[0].style[id]) &&
                !(bool)library.items[0].style["followRipple"] && (bool)library.items[1].style["followRipple"] &&
                !(bool)library.items[0].style["shadowOn"] && (bool)library.items[1].style["shadowOn"] &&
                !(bool)library.items[0].style["liveHalo"] && !library.items[0].style.ContainsKey("sparks") &&
                (string)library.items[0].style["feel"]=="soft" && !library.items[0].style.ContainsKey("profile") &&
                !library.items[0].style.ContainsKey("cutOn") && !library.items[0].style.ContainsKey("selectAllOn") &&
                !library.items[0].style.ContainsKey("textChoice") && !library.items[0].style.ContainsKey("keyEffectsOn"),"preset round trip");
            var legacy=prefs.json.Deserialize<Presets.Item>(data);
            legacy.name="Legacy";
            legacy.style["escapeOn"]=true;
            legacy.style.Remove("followDelay");
            foreach(var id in actions)legacy.style.Remove(id);
            var additions=new[]{"mediaOn","systemZoomOn","linkDragOn","shortcutsOn"};
            foreach(var id in additions)legacy.style.Remove(id);
            File.WriteAllText(path,prefs.json.Serialize(legacy));
            library.Import(path);
            Check((int)library.items[0].style["followDelay"]==65 && actions.Concat(additions).All(id=>(bool)library.items[0].style[id]) && !library.Export("Legacy").Contains("escapeOn"),
                "migrate earlier reactions and retire Escape from presets");
            library.Remove("Legacy");
            library.Assign("EDITOR.exe","Test (2)");
            Check(library.profiles.Count==1 && library.items[1].apps.Count==0 && library.profiles["editor.exe"]==library.items[0],
                "reassign app without a duplicate");
            library.items[0].style["enabled"]=false;
            File.WriteAllText(path,library.Export("Test (2)"));
            try {library.Import(path);throw new Exception("injected preset accepted");}
            catch(InvalidDataException){}
            library.Remove("Test (2)");library.Remove("Test");
            Check(new Presets(prefs).items.Count==0 && library.profiles.Count==0,"preset removal clears app links");
            library.Assign("Tools.exe","",Presets.EffectIds);
            library=new Presets(prefs);
            common.muted=library.muted;
            common.profiles=library.profiles;
            var tools=Presets.ForApp(common,"tools.exe");
            Check(tools.size==common.size && tools.enabled && common.volumeOn && !tools.volumeOn &&
                Presets.EffectIds.All(id=>!(bool)typeof(Settings).GetField(id).GetValue(tools)) &&
                !prefs.json.Serialize(common).Contains("Tools.exe"),"local effects override globals without a preset");
            try {library.Assign("Tools.exe","",new[]{"enabled"});throw new Exception("system field accepted as an effect");}
            catch(InvalidDataException){}
            library.Save("Shared",new Settings());
            library.Assign("TOOLS.EXE","Shared");
            library.Assign("Other.exe","Shared");
            Check(!Presets.ForApp(common,"Tools.exe").ripple && Presets.ForApp(common,"Other.exe").ripple &&
                !library.Export("Shared").Contains("Tools.exe"),"effects only apply to one app sharing a preset");
            library.Remove("Shared");
            Check(!Presets.ForApp(common,"Tools.exe").ripple,"muted effects survive preset removal");
            library.Assign("Tools.exe",null);
            Check(new Presets(prefs).muted.Count==0 && Presets.ForApp(common,"Tools.exe")==common,"unassign clears local effects");
            var oldPrefs=new Preferences(Path.Combine(prefs.folder,"previous"));
            var oldStyle=prefs.json.Deserialize<Presets.Item>(data);
            foreach(var id in additions)oldStyle.style.Remove(id);
            oldStyle.style["sparks"]=true;
            oldStyle.apps.Add("Editor.exe");
            File.WriteAllText(Path.Combine(oldPrefs.folder,"presets.json"),prefs.json.Serialize(new[]{oldStyle}));
            File.WriteAllText(Path.Combine(oldPrefs.folder,"settings.json"),"{\"volumeOn\":true,\"navigationOn\":false,\"sparks\":true}");
            File.WriteAllText(Path.Combine(oldPrefs.folder,"app-effects.json"),prefs.json.Serialize(
                new System.Collections.Generic.Dictionary<string,string[]> {{"Editor.exe",new[]{"cutOn","selectAllOn","sparks"}},{"Other.exe",new[]{"cutOn","mediaOn","sparks"}}}));
            var upgraded=oldPrefs.Load();
            var upgradedLibrary=new Presets(oldPrefs,upgraded);
            upgraded.profiles=upgradedLibrary.profiles;
            var editor=Presets.ForApp(upgraded,"editor.exe");
            Check(upgraded.volumeOn && !upgraded.navigationOn && !editor.volumeOn && editor.followDelay==100 &&
                additions.All(id=>(bool)typeof(Settings).GetField(id).GetValue(editor)) && upgradedLibrary.muted.Count==1 &&
                upgradedLibrary.muted["Other.exe"].SequenceEqual(new[]{"mediaOn"}),
                "3.5 settings and app assignments keep previous values and inherit new effects");
            try {new Settings{hotkeyMods=0,hotkeyKey=70}.Validate();throw new Exception("bare letter accepted");}
            catch(FormatException){}
        }
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr window,out uint flags);
        sealed class WaveOrderProbe : NativeWindow, IDisposable
        {
            public int changes;
            public WaveOrderProbe(IntPtr layer) { AssignHandle(layer); }
            protected override void WndProc(ref Message m)
            {
                // WM_WINDOWPOSCHANGING, excluding moves and resizes with SWP_NOZORDER.
                if(m.Msg==0x46 && (Marshal.ReadInt32(m.LParam,2*IntPtr.Size+16)&4)==0)changes++;
                base.WndProc(ref m);
            }
            public void Dispose() { ReleaseHandle(); }
        }

        static void SceneCadence()
        {
            foreach(int hz in new[]{60,144,240,360})
            using(var scene=new Scene())
            {
                var s=new Settings {followRipple=true};
                var f=new Input {kind="dot",p=new XY(-27000,-27000)};
                int samples=hz>250?1:2;
                double dt=1.0/(hz*samples);
                for(int i=0;i<hz*samples/4;i++)
                {
                    f.p.x+=3;
                    f.p.y-=2;
                    bool drawn=scene.Frame(f,s,i*dt*1000,dt,1,refresh:hz);
                    Check(drawn==(i%samples==0),"one bitmap per refresh at "+hz);
                    int r=scene.pointer.width/2;
                    Check(Layer.Covers(scene.pointer.Handle,new XY(f.p.x-r,f.p.y-r)) &&
                          Layer.Covers(scene.pointer.Handle,new XY(f.p.x+r-1,f.p.y+r-1)),"sample position at "+hz);
                }
                Check(scene.Frame(f,s,250,dt,1,refresh:hz),"last sample rendered at rest");
                double half=500.0/hz;
                f.taps=1;
                Check(!scene.Frame(f,s,250+half,half/1000,1,refresh:hz) && scene.Animating,"queue click between paints");
                f.taps=0;
                Check(scene.Frame(f,s,250+2*half,half/1000,1,refresh:hz),"paint queued click");
                IntPtr wave=GetWindow(scene.pointer.Handle,2);
                f.p.x+=130;
                Check(!scene.Frame(f,s,250+3*half,half/1000,1,refresh:hz) && Layer.Covers(wave,f.p),
                    "wave follows existing bitmap between paints");
                Check(scene.Frame(f,s,350,.1,1,refresh:hz) && !scene.Frame(f,s,350.01,.00001,1,refresh:hz),
                    "no burst after missed frames");
                Check(scene.Frame(f,s,350.02,.00001,2,refresh:hz),"scale change bypasses cadence");
                scene.Hide();
                Check(scene.Frame(f,s,350.03,.00001,2,refresh:hz),"wake bypasses cadence");
            }
        }

        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window,int key,byte alpha,int flags);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr window,IntPtr region,bool redraw);
        [DllImport("gdi32.dll")] static extern IntPtr CreateEllipticRgn(int left,int top,int right,int bottom);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        static void OverlayRetry()
        {
            using (var pointer=new Layer())
            {
                var p=new XY(-27000,-27000);
                // An owned popup stays above its owner even when SetWindowPos reports success.
                var panel=CreateWindowEx(0x80800A8,"STATIC",null,0x90000000,p.x-10,p.y-10,40,40,
                    pointer.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                Check(panel!=IntPtr.Zero,"create offscreen overlay");
                try
                {
                    Check(SetLayeredWindowAttributes(panel,0,255,2) && Layer.Covers(panel,p),"opaque click-through overlay");
                    for(int i=0;i<20;i++)
                        Check(!pointer.CheckOrder(IntPtr.Zero,p) && pointer.Blocker==panel && !IsWindowVisible(pointer.Handle),
                            "blocked retry must never show a cursor frame");
                    var meter=new CursorDiagnostics();
                    meter.Tick(false,false,true,60,false,pointer.Blocker);
                    using(var app=Process.GetCurrentProcess())
                        Check(meter.Read().blocker==app.ProcessName+".exe","diagnostics identify the covering process");
                    Check(SetLayeredWindowAttributes(panel,0,0,2) && !Layer.Covers(panel,p) &&
                        pointer.CheckOrder(IntPtr.Zero,p) && pointer.Blocker==IntPtr.Zero && !IsWindowVisible(pointer.Handle),
                        "zero opacity allows hidden recovery");
                    Check(SetLayeredWindowAttributes(panel,0,128,2) && !pointer.CheckOrder(IntPtr.Zero,p),"partial opacity blocks again");
                    var region=CreateEllipticRgn(8,8,40,40);
                    Check(region!=IntPtr.Zero,"create overlay clip");
                    if(SetWindowRgn(panel,region,false)==0) { DeleteObject(region); throw new Exception("set overlay clip"); }
                    var inside=new XY(p.x+15,p.y+15);
                    Check(pointer.CheckOrder(IntPtr.Zero,p) && !pointer.CheckOrder(IntPtr.Zero,inside),
                        "check the actual overlay region");
                    pointer.Begin(1,80); pointer.Present(p);
                    Check(pointer.EnsureAbove(IntPtr.Zero,0),"clear at the first mouse sample");
                    pointer.MoveTo(inside);
                    Check(!pointer.EnsureAbove(IntPtr.Zero,2) && pointer.Blocker==panel,"cover at the late mouse sample");
                    pointer.MoveTo(p);
                    Check(pointer.EnsureAbove(IntPtr.Zero,4),"leave a partial overlay within the same window");
                    pointer.Hide();
                }
                finally { DestroyWindow(panel); }
                var hidden=new IntPtr[270];
                try
                {
                    for(int i=0;i<hidden.Length;i++)
                    {
                        hidden[i]=CreateWindowEx(0x8000088,"STATIC",null,0x80000000,p.x,p.y,25,25,
                            pointer.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                        Check(hidden[i]!=IntPtr.Zero,"create hidden test window");
                    }
                    Check(pointer.CheckOrder(IntPtr.Zero,p),"hidden windows above the cursor are not an obstruction");
                }
                finally { foreach(var h in hidden)if(h!=IntPtr.Zero)DestroyWindow(h); }
                Check(pointer.CheckOrder(IntPtr.Zero,p) && !IsWindowVisible(pointer.Handle),"hidden after obstruction clears");
                pointer.Begin(1,80); pointer.Present(p);
                Check(pointer.EnsureAbove(IntPtr.Zero,100) && IsWindowVisible(pointer.Handle),"visible on recovery");
            }
        }

        static void SceneTest()
        {
            OverlayRetry();
            SceneCadence();
            foreach(int tap in new[]{1,2})
            foreach(bool follow in new[]{false,true})
            using(var scene=new Scene())
            {
                var s=new Settings {followRipple=follow};
                var start=new XY(-27000,-27000);
                var f=new Input {kind="dot",p=start,taps=tap};
                scene.Frame(f,s,0,.01,1);
                var ring=GetWindow(scene.pointer.Handle,2);
                f.taps=0; f.p.x+=240;
                scene.Frame(f,s,60,.06,2);
                Check(Layer.Covers(ring,f.p)==follow && Layer.Covers(ring,start)!=follow,"click wave position "+tap+" "+follow);
                scene.Frame(f,s,800,.01,2);
                Check(!IsWindowVisible(ring),"following does not extend a wave");
            }
            using(var scene=new Scene())
            {
                var s=new Settings {followRipple=false};
                var f=new Input {kind="dot",p=new XY(-27000,-27000)};
                var waves=new IntPtr[3];
                for(int i=0;i<3;i++)
                {
                    f.taps=i==1?2:1;
                    f.p.x+=120;
                    scene.Frame(f,s,i*20,.02,1);
                    waves[i]=GetWindow(scene.pointer.Handle,2);
                    Check(Layer.Covers(waves[i],f.p),"wave starts at the clicked position");
                }
                f.taps=0;
                using(var probe=new WaveOrderProbe(waves[0]))
                {
                    for(int i=1;i<=6;i++)
                    {
                        f.p.y+=4;
                        scene.Frame(f,s,40+i*10,.01,1);
                    }
                    Check(probe.changes==0 && GetWindow(scene.pointer.Handle,2)==waves[2] &&
                        GetWindow(waves[2],2)==waves[1] && GetWindow(waves[1],2)==waves[0],
                        "overlapping waves retain their order without restacking");
                }
                scene.Frame(f,s,460,.01,1);
                Check(!IsWindowVisible(waves[1]) && GetWindow(waves[2],2)==waves[0],
                    "the shorter right click wave leaves no gap in the stack");
            }
            Check(InputWindow.ScreenshotChord(k=>k==44) &&
                InputWindow.ScreenshotChord(k=>k==91 || k==16 || k==83) &&
                InputWindow.ScreenshotChord(k=>k==92 || k==16 || k==83) &&
                !InputWindow.ScreenshotChord(k=>k==91 || k==16 || k==82) &&
                !InputWindow.ScreenshotChord(k=>k==16 || k==83),"screenshot shortcuts only");
            using (var scene=new Scene())
            {
                var s=new Settings();
                var f=new Input {kind="dot",p=new XY(-27000,-27000),taps=2};
                scene.Frame(f,s,0,.01,1);
                IntPtr handle=scene.pointer.Handle;
                if(EyeSampler.Supported)
                {
                    uint flags;
                    f.taps=0;
                    scene.Frame(f,new Settings {hideScreenshots=true,hideVideo=true},16,.016,1);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0x11,"capture exclusion");
                    IntPtr ring=GetWindow(handle,2);
                    Check(GetWindowDisplayAffinity(ring,out flags) && flags==0x11,"exclude the click wave too");
                    var shots=new Settings {hideScreenshots=true};
                    var video=new Settings {hideVideo=true,hideScreenshots=false};
                    scene.Frame(f,shots,18,.002,1);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0 &&
                        GetWindowDisplayAffinity(ring,out flags) && flags==0,"visible in recordings");
                    f.screenshot=true;
                    scene.Frame(f,shots,20,.002,1);
                    f.screenshot=false;
                    scene.Frame(f,shots,22,.002,1);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0x11 &&
                        GetWindowDisplayAffinity(ring,out flags) && flags==0x11,"hide pointer and wave during snip");
                    scene.Capture(shots,765,false,true);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0x11,"keep a long selection out of the screenshot");
                    scene.Capture(shots,770,false);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0,"recording resumes after snip");
                    scene.Capture(video,800,false);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0x11,"hide from recordings");
                    scene.Capture(video,820,true);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0,"show in screenshots");
                    scene.Capture(video,1600,false);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0x11,"resume recording exclusion");
                    scene.Frame(f,new Settings {hideScreenshots=false,hideVideo=false},32,.016,1);
                    Check(GetWindowDisplayAffinity(handle,out flags) && flags==0,"capture restored");
                    Check(GetWindowDisplayAffinity(ring,out flags) && flags==0,"restore the click wave too");
                }
                var routing=new ShellCursors(AdobeCatalog.Capture);
                Check(routing.NativePanel(IntPtr.Zero,handle,f.p)==ShellCursors.Panel.Other &&
                    routing.NativePanel(handle,handle,f.p)==ShellCursors.Panel.Desktop,
                    "resume after leaving a system panel");
                Check(IsWindowVisible(handle) && SendMessage(handle,0x84,IntPtr.Zero,IntPtr.Zero)==(IntPtr)(-1),"transparent layer");
                using (var popup=new Layer())
                using (var wave=new Layer())
                {
                    popup.Begin(1,80); wave.Begin(1,80);
                    for (int i=0;i<4;i++)
                    {
                        popup.Present(f.p);
                        Check(scene.pointer.EnsureAbove(popup.Handle,10+i),"raise pointer over topmost popup");
                        wave.Present(f.p,handle);
                        Check(GetWindow(handle,2)==wave.Handle,"wave behind cursor");
                        IntPtr h=handle;
                        for(int k=0;k<256 && h!=IntPtr.Zero && h!=popup.Handle;k++) h=GetWindow(h,2);
                        Check(h==popup.Handle && !scene.pointer.IsShell(h),"popup Z order");
                        popup.Hide(); wave.Hide();
                    }
                    // Windows may report the window behind a separate shell popup.
                    popup.Present(f.p);
                    Check(scene.pointer.EnsureAbove(popup.Handle,14),"above menu host");
                    // This panel is transparent to hit testing and has no recognised shell class.
                    wave.Present(f.p);
                    Check(!scene.pointer.AboveMenu(wave.Handle) && Layer.Covers(wave.Handle,f.p),"unrelated panel above pointer");
                    Check(scene.pointer.EnsureAbove(popup.Handle,14) && scene.pointer.AboveMenu(wave.Handle),"raise above unknown panel");
                    wave.Hide();
                    wave.Present(new XY(f.p.x+200,f.p.y));
                    Check(scene.pointer.EnsureAbove(popup.Handle,14) && !scene.pointer.AboveMenu(wave.Handle),"leave distant panel alone");
                    wave.Hide();
                    var menu=CreateWindowEx(0x8000088,"#32768",null,0x90000000,f.p.x-10,f.p.y-10,80,80,
                        IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                    Check(menu!=IntPtr.Zero,"offscreen menu");
                    try
                    {
                        Check(scene.pointer.IsShell(menu) && Layer.Covers(menu,f.p) && !Layer.Covers(menu,new XY(0,0)),"menu hit test");
                        Check(!scene.pointer.AboveMenu(menu),"native cursor needed under an unraised menu");
                        Check(scene.pointer.EnsureAbove(popup.Handle,15),"raise above separate menu");
                        Check(scene.pointer.AboveMenu(menu) && scene.pointer.EnsureAbove(menu,16),"cursor above separate menu");
                    }
                    finally { DestroyWindow(menu); }
                }
                f.taps=0; f.chars=s.typingThreshold;
                scene.Frame(f,s,16,.001,1); f.chars=0;
                Check(scene.IsTyping(s,16),"typing before display change");
                SendMessage(handle,0x7e,(IntPtr)32,IntPtr.Zero);
                Check(scene.pointer.DisplayChanged && scene.pointer.NeedsRedraw,"display mode notification");
                double now=17;
                foreach (double scale in new[]{1,1.25,1.5,1.75,2,2.25,2.5,3,4,5,1})
                {
                    scene.Frame(f,s,now,.008,scale);
                    Check(scene.pointer.width==144*scale && !scene.pointer.NeedsRedraw && scene.IsTyping(s,now),"state across DPI "+scale);
                    Check(Layer.Covers(scene.pointer.Handle,f.p),"physical hotspot "+scale);
                    now+=8;
                }
                scene.Hide();
                f.taps=4; f.middle=true;
                scene.Frame(f,s,16,.016,1);
                f.taps=0; f.p.x+=50;
                scene.Frame(f,s,32,.016,1);
                var pointers=new Pointers();
                IntPtr stockCopy=CopyImage(Pointers.LoadCursor(IntPtr.Zero,(IntPtr)32512),2,0,0,0);
                try
                {
                    Check(stockCopy!=IntPtr.Zero && pointers.MenuRole(stockCopy)==0 &&
                        pointers.ShellCopy(stockCopy)=="dot","recognize copied taskbar arrow without replacing a system role");
                }
                finally { if(stockCopy!=IntPtr.Zero)DestroyCursor(stockCopy); }
                IntPtr custom=CopyImage(Cursors.Arrow.Handle,2,32,32,0);
                Check(custom!=IntPtr.Zero,"test custom cursor copy");
                try
                {
                    f.kind=pointers.Identify(new Pointers.Info {cursor=custom,flags=1},out f.angle);
                    scene.Frame(f,s,48,.016,1);
                    Check(!IsWindowVisible(handle) && !scene.AnyVisible(),"custom cursor must clear all layers");
                }
                finally { DestroyCursor(custom); }
                f.kind="text"; f.middle=false;
                scene.Frame(f,s,64,.016,1.5);
                Check(IsWindowVisible(handle) && scene.pointer.width==216,"return and DPI change");
                s.enabled=false; scene.Frame(f,s,80,.016,1.5);
                Check(!scene.AnyVisible(),"disabled");
                s.enabled=true;
                var tools=new Settings { reduced=true,diskOn=false };
                Check(AdobeTools.tools.Count==130,"complete tool library");
                foreach (string app in new[]{"ae","pr"})
                    foreach (string name in new[]{"Move","DirectSelect","ObjectSelection"})
                        Check(AdobeTools.Kind(app,name)==app+"Select","selection dot for "+app+name);
                Check(AdobeTools.Kind("ae","MoveCrossArrow")=="aeSelect" && AdobeTools.Kind("pr","MoveCrossArrow")=="prAudioFade" &&
                    AdobeTools.Kind("pr","SelectVerticalAdjust")=="prResizeVertical" && AdobeTools.Kind("pr","TrimTail")=="prOut",
                    "Premiere audio fades stay distinct from clip trim, volume and AE selection");
                Check(AdobeTools.Kind("ae","DirectSelectAdd")=="aeSelect" && AdobeTools.Kind("pr","UIFOverlay")=="prSelect",
                    "plain selection and Premiere clip movement");
                foreach(string name in new[]{"CursorID-5","CursorID-202","DirectSelectAdd"})
                    Check(AdobeTools.Kind("pr",name)=="prCursorID-5","add clip "+name);
                Check(AdobeTools.Kind("ae","RotateTopLeftCorner")=="aeRotate" &&
                    AdobeTools.Kind("pr","DirectSelectNo")=="prNo","keep rotation and unavailable actions distinct");
                double time=80;
                foreach(string kind in AdobeTools.tools.Keys)
                {
                    f.kind=kind;
                    time+=.05;
                    scene.Frame(f,tools,time,.001,1);
                    int w=scene.pointer.width;
                    Check(AdobeCatalog.Known(kind) && Marshal.ReadByte(scene.pointer.bits,(w*w/2+w/2)*4+3)>160,
                        "Adobe tool center "+kind);
                }
                // Changing the modifier must preserve the blade.
                f.kind="prRazor"; scene.Frame(f,tools,94,.001,1);
                var grip=new byte[scene.pointer.width*scene.pointer.stride];
                Marshal.Copy(scene.pointer.bits,grip,0,grip.Length);
                f.kind="prMultiRazor"; scene.Frame(f,tools,95,.001,1);
                tools.reduced=false; f.kind="prRazorNA";
                double frameTime=Renderer.ToolSeconds("prMultiRazor",f.kind,tools.duration)/24;
                for(int i=1;i<=12;i++)scene.Frame(f,tools,95+i*frameTime*1000,frameTime,1);
                var mid=new byte[grip.Length];
                Marshal.Copy(scene.pointer.bits,mid,0,mid.Length);
                for(int i=0;i<mid.Length;i++)Check(Math.Abs(mid[i]-grip[i])<=1,"overlapping blade modifiers");
                tools.reduced=true; f.kind="aeSlip";
                scene.Frame(f,tools,260,.01,1,(IntPtr)1);
                Marshal.Copy(scene.pointer.bits,grip,0,grip.Length);
                scene.Hide(); tools.reduced=false;
                scene.Frame(f,tools,310,.01,1,(IntPtr)1);
                Marshal.Copy(scene.pointer.bits,mid,0,mid.Length);
                for(int i=0;i<mid.Length;i++)Check(mid[i]==grip[i],"AE slip restarted after a short gap");
                scene.Hide();
                s.hoverSize=100;
                f=new Input {kind="dot",p=new XY(-27000,-27000)};
                scene.Frame(f,s,100,.01,1);
                byte[] dot=new byte[scene.pointer.width*scene.pointer.stride], link=new byte[dot.Length];
                Marshal.Copy(scene.pointer.bits,dot,0,dot.Length);
                f.kind="link";
                for (int frame=1;frame<=60;frame++)
                {
                    scene.Frame(f,s,100+frame*4,.004,1);
                    Marshal.Copy(scene.pointer.bits,link,0,link.Length);
                    for (int a=3;a<dot.Length;a+=4)
                        if (link[a]!=dot[a]) throw new Exception("Hover changed the dot outline");
                }
                int center=(scene.pointer.stride+4)*(scene.pointer.width/2);
                Check(link[center]==0x66 && link[center+1]==0x71 && link[center+2]==0xff,"accent color on links");
                scene.Hide();
                f.kind="dot"; s.diskOn=false;
                scene.Frame(f,s,400,.01,1);
                Marshal.Copy(scene.pointer.bits,dot,0,dot.Length);
                scene.Frame(f,s,2900,.016,1);
                Marshal.Copy(scene.pointer.bits,link,0,link.Length);
                for(int i=0;i<dot.Length;i++)Check(link[i]==dot[i],"idle changed the dot before sleep");
                scene.Hide();
                var idle=new Settings {sleepDelay=1,size=8};
                for(int i=0;i<=240;i++)
                {
                    scene.Frame(f,idle,i*16,.016,1);
                    if(i==32)Check(!scene.Animating,"settled pointer");
                    if(i==64)Check(scene.Animating,"enter sleep at full speed");
                }
                Check(!scene.Animating && scene.pointer.visible,"quiet sleep");
                Marshal.Copy(scene.pointer.bits,dot,0,dot.Length);
                scene.Frame(f,idle,4100,.016,1);
                Marshal.Copy(scene.pointer.bits,link,0,link.Length);
                Check(!dot.SequenceEqual(link),"breathing stopped");
                f.p.x+=2;
                scene.Frame(f,idle,4102,.002,1);
                Check(scene.Animating,"wake on first movement");
                f.kind="busy";
                for(int i=0;i<160;i++)scene.Frame(f,idle,4110+i*16,.016,1);
                Check(scene.Animating,"keep busy animation at full speed");
                scene.Hide();
                f.kind="dot";
                scene.Frame(f,idle,7000,.016,1);
                bool painted;
                Check(scene.ShrinkVideo(f.p,7100,240,out painted) && painted,"video shrink starts");
                Check(scene.ShrinkVideo(f.p,7102,240,out painted) && !painted,"video stays visible between paints");
                Marshal.Copy(scene.pointer.bits,dot,0,dot.Length);
                Check(scene.ShrinkVideo(f.p,7280,240,out painted) && painted && scene.Animating,"video shrink running");
                Marshal.Copy(scene.pointer.bits,link,0,link.Length);
                Check(dot[center+3]==255 && link[center+3]==255 && dot[center+15]>link[center+15],
                    "video shrinks the radius without fading the center");
                Check(!scene.ShrinkVideo(f.p,7420,240,out painted),"video shrink completes");
                f.p.x++;
                scene.Frame(f,idle,7422,.002,1);
                Check(scene.pointer.visible && Marshal.ReadByte(scene.pointer.bits,center+15)>link[center+15],
                    "movement restores full size");
                scene.Hide();
                f.browser=true; f.web=WebAction.Open;
                scene.Frame(f,idle,7500,.016,1,(IntPtr)8);
                f.web=WebAction.None;
                scene.Hide();
                scene.Frame(f,idle,7570,.016,1,(IntPtr)8);
                Check(scene.Animating,"browser animation survives navigation gap");
                scene.Hide();
                scene.Frame(f,idle,7750,.016,1,(IntPtr)8);
                Check(!scene.Animating,"do not replay stale tab action");
            }
        }
        internal static int Run(string directory)
        {
            Directory.CreateDirectory(directory);
            using (var log=new StreamWriter(Path.Combine(directory,"result.txt")))
            {
                log.AutoFlush=true;
                string testKey=@"Software\HyprCursorTest-"+Guid.NewGuid().ToString("N");
                try
                {
                    DiagnosticsTests.Run();
                    SignalTests.Run(); CueTests.Run(); ChainTests.Run(); Physics34Tests.Run();
                    Motion.SelfTest(); Wave.SelfTest(); WavesTests.Run(); OutlineTest(); RetargetTest(); InteractionTests.Run(); AdobeCatalog.SelfTest(); ShellCursors.SelfTest();
                    BrowserTransitions.Run(); HandoffTests.Run(); Renderer.CheckToolBridges();
                    HistorySweepTest(); WheelExitTest(); LoadingTransitionTests.Run(); ResizeTransitionTests.Run(); DragTransitionTests.Run();
                    VolumeTests.Run();
                    MotionTests.Run(); ShadowTest();
                    log.WriteLine("OK adaptive response, direct resize transitions and loading inertia at 60/144/240 Hz");
                    log.WriteLine("OK scroll into motion, resize turns, busy orbit and blocked-to-copy transitions");
                    log.WriteLine("OK typing, paste, autoscroll, tab reversals and Adobe tool transitions");
                    Displays(log);
                    log.WriteLine("OK release, AE picker, pen and reduced motion");
                    log.WriteLine("OK browser-only tab shortcuts, middle click, autoscroll and load exits");
                    log.WriteLine("OK hold and release, wait, background task, wheel bursts, OLE drag, sleep delay and wake");
                    log.WriteLine("OK animation, waves, Windows handles, input state machine");
                    NativeTest();
                    log.WriteLine("OK safety process, MagInitialize, mouse registration, native slider, 120 consecutive cursor queries");
                    log.WriteLine("OK repeated keys, hidden caret, 3 typing styles, threshold, timeout, independent entry and return");
                    SceneTest();
                    log.WriteLine("OK hidden retries, clipped and transparent overlays, native menus, custom cursor, resume, 100-500% DPI");
                    log.WriteLine("OK shell gaps, Premiere wheel axes, caret selection, Enter bounce and quiet deletion keys");
                    var fresh=new Preferences(Path.Combine(directory,"empty-profile")).Load();
                    CheckDefaults(fresh);
                    Check(fresh.language=="ru" && !fresh.light,"fresh interface defaults");
                    var prefs=new Preferences(Path.Combine(directory,"profile"));
                    OptionsTest(prefs);
                    UpdateTests.Run(directory);
                    log.WriteLine("OK release selection, download integrity, delayed unlock, portable replacement and rollback");
                    log.WriteLine("OK preset round trip, system policy, shortcut validation, adaptive outline, capture flags");
                    var s=new Settings { size=13, edge=-1, gap=18, hoverSize=300, accent="red", outline="#WXYZ12" }.Validate();
                    Check(s.edge==0 && s.gap==12 && s.hoverSize==230 && s.accent=="#ff7166" && s.outline=="auto","validation");
                    var timing=new Settings {typingThreshold=11,typingDelay=976}.Validate();
                    Check(timing.typingThreshold==10 && timing.typingDelay==1000,"typing limits and step");
                    timing=new Settings {typingThreshold=0,typingDelay=3100}.Validate();
                    Check(timing.typingThreshold==1 && timing.typingDelay==3000,"typing limits");
                    Check(new Settings {typingDelay=170}.Validate().typingDelay==200,"minimum typing delay");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {hideCapture=true}));
                    var capture=prefs.Load();
                    Check(capture.hideScreenshots && capture.hideVideo,"migrate capture exclusion to both options");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {hideCapture=true,hideVideo=false}));
                    capture=prefs.Load();
                    Check(capture.hideScreenshots && !capture.hideVideo,"keep explicit video setting");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {hideCapture=true,hideScreenshots=false}));
                    capture=prefs.Load();
                    prefs.Save(capture);
                    Check(!capture.hideScreenshots && capture.hideVideo && !File.ReadAllText(prefs.file).Contains("hideCapture"),
                        "keep explicit screenshot setting and retire combined option");
                    prefs.Save(new Settings {size=6,hoverSize=100,typingThreshold=3,typingDelay=900,sleepDelay=5});
                    var existing=prefs.Load();
                    Check(existing.size==6 && existing.hoverSize==100 && existing.typingThreshold==3 &&
                        existing.typingDelay==900 && existing.sleepDelay==5,"preserve saved defaults from earlier versions");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {linkChoice=3,hoverSize=160,light=false}));
                    var migrated=prefs.Load();
                    Check(!migrated.light && migrated.hoverSize==100,"legacy dot size");
                    Check(migrated.language=="ru" && new Settings{language="invalid"}.Validate().language=="en","language migration");
                    Check(migrated.releaseOn && migrated.weightOn && migrated.saveOn && migrated.pickOn && migrated.checkUpdates &&
                        migrated.penOn && migrated.findOn && migrated.ctrlDragOn &&
                        migrated.volumeOn && migrated.navigationOn && migrated.languageOn && migrated.capsOn,"default effects when upgrading");
                    Check(migrated.typingThreshold==4 && migrated.typingDelay==500,"default missing typing settings");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {linkChoice=3,hoverSize=125}));
                    Check(prefs.Load().hoverSize==125,"keep custom scale");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {hoverSize=160,profile=1,trailSize=27,selectionOn=false,fastScrollOn=false,wakeOn=false,duration=730,textChoice=1,keyEffectsOn=false,typingChoice=2,typingIn=230,typingOut=510,typingDelay=1250}));
                    var upgraded=prefs.Load();
                    Check(upgraded.typingStartDelay==0 && upgraded.typingDelay==1250 && upgraded.duration==730 && upgraded.followDelay==65 &&
                        upgraded.sleepOn && upgraded.sleepDelay==10,"keep saved pause without treating morph speeds as delays");
                    string saved=prefs.json.Serialize(upgraded);
                    Check(upgraded.hoverSize==160 && !upgraded.wakeOn && !saved.Contains("selectionOn") &&
                        !saved.Contains("fastScrollOn") && upgraded.trailSize==27 && !saved.Contains("\"profile\"") &&
                        upgraded.typingChoice==2 && !saved.Contains("textChoice") && !saved.Contains("keyEffectsOn"),
                        "preserve scale and reaction preferences after upgrade");
                    prefs.Save(new Settings {hoverSize=160});
                    Check(prefs.Load().hoverSize==160,"keep scale set after upgrade");
                    string hash=new string('a',64);
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {size=11,bindings=new {aeDirectSelect=hash,prMove=hash,aeRotateTopLeftCorner=hash,prSlip=hash}}));
                    var legacyBindings=prefs.Load();
                    Check(legacyBindings.size==11 && legacyBindings.bindings.Count==2 && legacyBindings.bindings["aeRotate"]==hash &&
                        legacyBindings.bindings["prSlip"]==hash,"migrate merged bindings and retire plain selection");
                    File.WriteAllText(prefs.file,prefs.json.Serialize(new {size=12,bindings=new {aeFutureTool=hash,prSlip=hash}}));
                    var future=prefs.Load();
                    Check(future.size==12 && future.bindings.Count==1 && future.bindings["prSlip"]==hash,"unknown tool keeps other settings");
                    prefs.Save(new Settings {size=13,language="en",light=true,hideScreenshots=false}.Bind("aePen",hash).Bind("prRazor",hash).Bind("prSlip",hash));
                    var loaded=prefs.Load();
                    Check(loaded.size==13 && loaded.bindings.Count==2 && loaded.bindings["prSlip"]==hash &&
                        loaded.bindings["aePen"]==hash,"save and load settings and per-app bindings");
                    var start=new Startup(testKey,Application.ExecutablePath);
                    Check(!start.Active && start.command=="\""+Application.ExecutablePath+"\" --startup","quoted command");
                    start.Active=true;
                    Check(start.Active,"isolated registration");
                    start.Active=false;
                    Check(!start.Active,"isolated removal");
                    log.WriteLine("OK validation, profile roundtrip, isolated Run value");
                    StudioTest(prefs,start,log);
                    log.WriteLine("PASS");
                    return 0;
                }
                catch (Exception ex) { log.WriteLine(ex); return 1; }
                finally { Registry.CurrentUser.DeleteSubKey(testKey,false); }
            }
        }
    }
}
