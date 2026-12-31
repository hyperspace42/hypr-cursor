using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Hypr
{
    internal sealed class Studio : Form
    {
        const string Home="https://hypr.local/";
        internal readonly WebView2 web=new WebView2 { Dock=DockStyle.Fill, DefaultBackgroundColor=Color.FromArgb(245,227,220) };
        readonly Desktop app;
        readonly byte[] replayPage;
        internal bool ready;
        internal int[] scrollRail;
        internal Exception failure;
        internal Action refreshBasic;
        readonly Timer loading=new Timer { Interval=15000 };
        readonly Timer sampling=new Timer { Interval=1000 };
        internal CursorDiagnostics diagnostics;
        bool watching;
        bool compact,restoreMaximized;
        Size fullSize;
        double fullDpi;
        Label basicReadout;
        internal byte[] testDownload;
        static bool configured;

        public sealed class Request
        {
            public string type {get;set;}
            public string kind {get;set;}
            public string[] muted {get;set;}
            public string data {get;set;}
            public Dictionary<string,object> settings {get;set;}
            public bool? enabled {get;set;}
            public int[] bounds {get;set;}
            internal Settings ReadSettings(Desktop app)
            {
                if (!settings.ContainsKey("language")) settings["language"]=app.settings.language;
                return app.prefs.json.ConvertToType<Settings>(settings);
            }
        }

        internal Studio(Desktop owner,byte[] replay=null)
        {
            app=owner;
            replayPage=replay;
            captureTimer.Tick+=(a,b)=>{ Binding(capture,"expired"); CancelCapture(); };
            sampling.Tick+=(a,b)=>ReportDiagnostics();
            Resize+=SyncDiagnostics;
            VisibleChanged+=SyncDiagnostics;
            FormClosed+=(a,b)=>{
                Watch(false);
                sampling.Dispose();
                CancelCapture(); captureTimer.Dispose(); loading.Dispose();
            };
            Icon=app.icon; Text=Startup.Name;
            BackColor=web.DefaultBackgroundColor;
            AutoScaleMode=AutoScaleMode.None;
            Point position=Cursor.Position;
            var bounds=Screen.FromPoint(position).WorkingArea;
            double dpi=Display.Scale(Display.At(new XY(position.X,position.Y)),1);
            WindowLimits(bounds,dpi);
            Size=new Size(Math.Min(bounds.Width,(int)(1320*dpi)),Math.Min(bounds.Height,(int)(875*dpi)));
            if(replay!=null)
            {
                Text+=" · "+app.settings.T("Cursor replay","Повтор курсора");
                Size=new Size(Math.Min(bounds.Width,(int)(940*dpi)),Math.Min(bounds.Height,(int)(640*dpi)));
                BackColor=web.DefaultBackgroundColor=Color.FromArgb(19,19,21);
            }
            StartPosition=FormStartPosition.Manual;
            Location=new Point(bounds.X+(bounds.Width-Width)/2,bounds.Y+(bounds.Height-Height)/2);
            if (owner.test) { ShowInTaskbar=false; Location=new Point(-27000,-27000); Opacity=0; }
            Controls.Add(web);
            loading.Tick+=(a,b)=>Basic(new TimeoutException(app.settings.T("WebView2 did not respond within 15 seconds.","WebView2 не ответил за 15 секунд.")));
            Shown+=Initialize;
        }
        void Watch(bool enabled)
        {
            watching=enabled;
            SyncDiagnostics(this,EventArgs.Empty);
        }
        void SyncDiagnostics(object sender,EventArgs e)
        {
            bool active=watching && Visible && WindowState!=FormWindowState.Minimized;
            if(active==(diagnostics!=null))return;
            diagnostics=active?new CursorDiagnostics():null;
            app.SetDiagnostics(diagnostics);
            sampling.Enabled=active;
            if(basicReadout!=null)basicReadout.Text=active?app.settings.T("Measuring…","Измеряю…"):"";
        }
        void ReportDiagnostics()
        {
            if(diagnostics==null)return;
            var sample=diagnostics.Read();
            if(basicReadout==null)
                Send(app.prefs.json.Serialize(new {type="diagnostics",sample=sample}));
            else if(!String.IsNullOrEmpty(sample.blocker))
                basicReadout.Text=app.settings.T("Window above the cursor","Окно поверх курсора")+"\n"+sample.blocker;
            else basicReadout.Text=String.Format("{0:0} FPS  ·  {1} ms  ·  CPU {2:0.0}%  ·  {3:0.0} MiB\nP99 {4} ms  ·  Max {5} ms  ·  {6} {7}",
                sample.fps,sample.frameMs.HasValue?sample.frameMs.Value.ToString("0.00"):"—",sample.cpu,sample.memory,
                sample.p99Ms.HasValue?sample.p99Ms.Value.ToString("0.00"):"—",sample.maxMs.HasValue?sample.maxMs.Value.ToString("0.00"):"—",
                app.settings.T("Slow frames","Долгие кадры"),sample.frameMs.HasValue?sample.slowFrames.ToString():"—");
        }
        void WindowLimits(Rectangle work,double dpi)
        {
            MaximumSize=Size.Empty;
            MinimumSize=new Size(Math.Min(work.Width,(int)((compact?410:780)*dpi)),Math.Min(work.Height,(int)(570*dpi)));
            if(compact) MaximumSize=new Size(Math.Min(work.Width,(int)(524*dpi)),work.Height);
        }
        void SetCompact(bool enabled)
        {
            if(compact==enabled || WindowState==FormWindowState.Minimized)return;
            var area=Screen.FromControl(this).WorkingArea;
            double dpi=Display.Scale(Display.At(new XY(area.Left,area.Top)),1);
            if(enabled)
            {
                restoreMaximized=WindowState==FormWindowState.Maximized;
                if(restoreMaximized)WindowState=FormWindowState.Normal;
                fullSize=Size;
                fullDpi=dpi;
            }
            // Keep the settings side in place, even after moving the panel to another display.
            int width=enabled?(int)(452*dpi):(int)Math.Round(fullSize.Width*dpi/fullDpi);
            int height=enabled?Height:(int)Math.Round(fullSize.Height*dpi/fullDpi);
            var target=new Rectangle(Bounds.Right-width,Top,width,height);
            compact=enabled;
            MaximizeBox=!enabled;
            WindowLimits(area,dpi);
            Bounds=app.test?target:Fit(area,target,MinimumSize);
            if(!enabled && restoreMaximized)WindowState=FormWindowState.Maximized;
        }
        internal static Rectangle Fit(Rectangle area,Rectangle desired,Size minimum)
        {
            int w=Math.Min(area.Width,Math.Max(minimum.Width,desired.Width));
            int h=Math.Min(area.Height,Math.Max(minimum.Height,desired.Height));
            return new Rectangle(Math.Max(area.Left,Math.Min(desired.X,area.Right-w)),
                Math.Max(area.Top,Math.Min(desired.Y,area.Bottom-h)),w,h);
        }
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int l,t,r,b; }
        void AdjustDisplay(Message m)
        {
            if (app==null || app.test || IsDisposed) return;
            Rectangle target=Bounds;
            if (m.Msg==0x2e0 && m.LParam!=IntPtr.Zero)
            {
                var r=(Rect)Marshal.PtrToStructure(m.LParam,typeof(Rect));
                target=Rectangle.FromLTRB(r.l,r.t,r.r,r.b);
            }
            var area=Screen.FromRectangle(target).WorkingArea;
            double dpi=Display.Scale(Display.At(new XY(area.Left,area.Top)),1);
            WindowLimits(area,dpi);
            if (WindowState==FormWindowState.Normal) Bounds=Fit(area,target,MinimumSize);
        }
        protected override bool ShowWithoutActivation { get { return app!=null && app.test; } }
        async void Initialize(object sender,EventArgs args)
        {
            loading.Start();
            try
            {
                if (!configured)
                {
                    CoreWebView2Environment.SetLoaderDllFolderPath(Program.Loader(app.prefs.folder));
                    configured=true;
                }
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(app.prefs.folder,"WebView"));
                if (IsDisposed || refreshBasic!=null) return;
                await web.EnsureCoreWebView2Async(env);
                if (IsDisposed || refreshBasic!=null) return;
                var core=web.CoreWebView2;
                core.ProcessFailed+=(s,e)=>{
                    if (!IsDisposed && (e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                        e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited))
                        BeginInvoke(new Action(()=>Basic(new InvalidOperationException(app.settings.T("WebView2 stopped.","WebView2 остановлен.")))));
                };
                core.Settings.AreDevToolsEnabled=false;
                core.Settings.AreHostObjectsAllowed=false;
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.AreBrowserAcceleratorKeysEnabled=false;
                core.Settings.IsStatusBarEnabled=false;
                core.Settings.IsZoomControlEnabled=false;
                core.NavigationStarting+=(s,e)=>{ if (e.Uri!=Home) e.Cancel=true; };
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
                core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                core.WebResourceRequested+=(s,e)=>{
                    if (e.Request.Uri==Home)
                        e.Response=env.CreateWebResourceResponse(new MemoryStream(replayPage??Program.Resource("studio")),200,"OK",
                            "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; font-src data:");
                    else e.Response=env.CreateWebResourceResponse(null,404,"Not found","");
                };
                core.WebMessageReceived+=MessageFromPage;
                core.Navigate(Home);
            }
            catch (Exception ex) { Basic(ex); }
        }
        internal void Basic(Exception error)
        {
            if (IsDisposed || refreshBasic!=null) return;
            if (compact)SetCompact(false);
            if(replayPage!=null)
            {
                loading.Stop();
                if(!app.test && MessageBox.Show(this,app.settings.T("Preview unavailable. Save the replay as HTML?",
                    "Просмотр недоступен. Сохранить повтор как HTML?"),Text,MessageBoxButtons.YesNo)==DialogResult.Yes)SaveReplay();
                Close();
                return;
            }
            loading.Stop();
            Watch(false);
            ready=false; failure=error;
            CancelCapture();
            app.SetWindow(IntPtr.Zero);
            var panel=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false,
                Padding=new Padding(24), AutoScroll=true, Font=new Font("Segoe UI",11), BackColor=SystemColors.Window, ForeColor=SystemColors.WindowText };
            var title=new Label {AutoSize=true,Font=new Font(panel.Font,FontStyle.Bold)};
            var language=new ComboBox {Name="language",DropDownStyle=ComboBoxStyle.DropDownList,Width=164};
            language.Items.AddRange(new[]{"English","Русский"});
            var hint=new Label {AutoSize=true};
            panel.ClientSizeChanged+=(a,b)=>hint.MaximumSize=new Size(Math.Max(180,panel.ClientSize.Width-84),0);
            var link=new LinkLabel {AutoSize=true,Margin=new Padding(3,4,3,18)};
            link.LinkClicked+=(a,b)=>{
                try { System.Diagnostics.Process.Start("https://developer.microsoft.com/microsoft-edge/webview2/"); }
                catch (Exception ex) { app.Fail(app.settings.T("Could not open the WebView2 download page. ","Не удалось открыть страницу загрузки WebView2. ")+ex.Message); }
            };
            var live=new CheckBox {AutoSize=true};
            var context=new CheckBox {AutoSize=true};
            var hotkey=new CheckBox {AutoSize=true};
            var startup=new CheckBox {AutoSize=true};
            var sizeLabel=new Label {AutoSize=true};
            var size=new NumericUpDown {Minimum=5,Maximum=20,Name="size"};
            var delayLabel=new Label {AutoSize=true};
            var delay=new NumericUpDown {Maximum=150,Increment=5,Name="followDelay"};
            panel.Controls.AddRange(new Control[]{title,language,hint,link,live,context,hotkey,startup,sizeLabel,size,delayLabel,delay});
            var halo=new CheckBox {AutoSize=true,Name="diskOn"};
            var liveHalo=new CheckBox {AutoSize=true,Name="liveHalo"};
            var release=new CheckBox {AutoSize=true,Name="releaseOn"};
            var pick=new CheckBox {AutoSize=true,Name="pickOn"};
            var pen=new CheckBox {AutoSize=true,Name="penOn"};
            var save=new CheckBox {AutoSize=true,Name="saveOn"};
            var weight=new CheckBox {AutoSize=true,Name="weightOn"};
            var ctrlDrag=new CheckBox {AutoSize=true,Name="ctrlDragOn"};
            var volume=new CheckBox {AutoSize=true,Name="volumeOn"};
            var linkDrag=new CheckBox {AutoSize=true,Name="linkDragOn"};
            var systemZoom=new CheckBox {AutoSize=true,Name="systemZoomOn"};
            var windowsKeys=new CheckBox {AutoSize=true,Name="shortcutsOn"};
            var media=new CheckBox {AutoSize=true,Name="mediaOn"};
            var navigation=new CheckBox {AutoSize=true,Name="navigationOn"};
            var layout=new CheckBox {AutoSize=true,Name="languageOn"};
            var caps=new CheckBox {AutoSize=true,Name="capsOn"};
            var find=new CheckBox {AutoSize=true,Name="findOn"};
            var effects=new[] {halo,liveHalo,release,weight,ctrlDrag,linkDrag,systemZoom,navigation,volume,windowsKeys,media,layout,caps,find,save,pick,pen};
            var effectsTitle=new Label {AutoSize=true,Font=new Font(panel.Font,FontStyle.Bold),Margin=new Padding(3,14,3,4)};
            panel.Controls.Add(effectsTitle);
            panel.Controls.AddRange(effects);
            var updates=new CheckBox {AutoSize=true,Name="checkUpdates",Margin=new Padding(3,14,3,4)};
            var status=new Label {AutoSize=true,MaximumSize=new Size(350,0)};
            var action=new Button {AutoSize=true,Name="updateAction"};
            var github=new LinkLabel {AutoSize=true,Text="GitHub Releases"};
            panel.Controls.AddRange(new Control[]{updates,status,action,github});
            var stats=new CheckBox {AutoSize=true,Name="diagnostics"};
            var covered=new CheckBox {AutoSize=true,Name="coveredDot"};
            basicReadout=new Label {AutoSize=true};
            panel.Controls.AddRange(new Control[]{covered,stats,basicReadout});
            stats.CheckedChanged+=(a,b)=>Watch(stats.Checked);
            bool updating=false;
            refreshBasic=()=>{
                updating=true;
                var s=app.settings;
                title.Text=s.T("hypr Cursor  ·  Basic settings","hypr Cursor  ·  Базовые настройки");
                language.AccessibleName=s.T("Language","Язык");
                language.SelectedIndex=s.language=="ru"?1:0;
                hint.Text=s.T("Preview unavailable. Install or update Microsoft Edge WebView2 Runtime and reopen settings to use the full interface.",
                    "Окно с превью недоступно. Для полного интерфейса установите или обновите Microsoft Edge WebView2 Runtime и заново откройте настройки.");
                link.Text=s.T("Get WebView2 from Microsoft","WebView2 на сайте Microsoft");
                live.Text=s.T("Custom cursor","Живой курсор");
                context.Text=s.T("Morphing and reactions","Морфинг и реакции");
                hotkey.Text=s.T("Toggle with a keyboard shortcut","Переключать по горячей клавише");
                startup.Text=s.T("Start with Windows","Запускать с Windows");
                size.AccessibleName=sizeLabel.Text=s.T("Dot diameter, px","Диаметр точки, пикс.");
                delay.AccessibleName=delayLabel.Text=s.T("Follow delay, ms","Задержка движения, мс");
                effectsTitle.Text=s.T("Effects","Эффекты");
                halo.Text=s.T("Halo","Ореол"); halo.Checked=s.diskOn;
                liveHalo.Text=s.T("Live halo","Живой ореол"); liveHalo.Checked=s.liveHalo; liveHalo.Enabled=s.diskOn;
                release.Text=s.T("Bounce after dragging","Отскок после перетаскивания");
                pick.Text=s.T("Adobe · Eyedropper","Adobe · Пипетка");
                pen.Text=s.T("Adobe · Pen","Adobe · Перо");
                save.Text=s.T("Save","Сохранение")+" · Ctrl+S"; save.Checked=s.saveOn;
                weight.Text=s.T("Window weight","Вес окна"); weight.Checked=s.weightOn;
                ctrlDrag.Text=s.T("Ctrl + drag","Перетаскивание с Ctrl"); ctrlDrag.Checked=s.ctrlDragOn;
                volume.Text=s.T("Volume","Громкость"); volume.Checked=s.volumeOn;
                linkDrag.Text=s.T("Create shortcut","Создание ярлыка"); linkDrag.Checked=s.linkDragOn;
                systemZoom.Text=s.T("Ctrl + wheel","Масштаб с Ctrl"); systemZoom.Checked=s.systemZoomOn;
                windowsKeys.Text=s.T("Windows shortcuts","Команды Windows"); windowsKeys.Checked=s.shortcutsOn;
                media.Text=s.T("Media keys","Медиаклавиши"); media.Checked=s.mediaOn;
                navigation.Text=s.T("Side buttons","Боковые кнопки"); navigation.Checked=s.navigationOn;
                layout.Text=s.T("Keyboard language","Язык ввода"); layout.Checked=s.languageOn;
                caps.Text=s.T("Caps Lock indicator","Индикатор Caps Lock"); caps.Checked=s.capsOn;
                find.Text=s.T("Find","Поиск")+" · Ctrl+F"; find.Checked=s.findOn;
                updates.Text=s.T("Check for updates automatically","Проверять обновления автоматически");
                updates.Checked=s.checkUpdates;
                covered.Text=s.T("Use a static dot when the arrow is covered","Статичная точка при перекрытии стрелки");
                covered.Checked=s.coveredDot;
                stats.Text=s.T("Show cursor performance","Показать нагрузку курсора");
                var info=app.UpdateView();
                status.Text=info.version+" · "+info.status;
                action.Text=info.button; action.Enabled=!info.busy;
                action.Tag=info.install;
                if(info.focus)panel.ScrollControlIntoView(action);
                live.Checked=s.enabled; context.Checked=s.context; hotkey.Checked=s.hotkeyOn;
                release.Checked=s.releaseOn; pick.Checked=s.pickOn;
                pen.Checked=s.penOn;
                size.Value=(decimal)s.size;
                delay.Value=s.followDelay;
                try { startup.Checked=app.startup.Active; }
                catch (Exception ex) { startup.Enabled=false; app.Fail(s.T("Could not read startup settings. ","Не удалось прочитать настройки автозапуска. ")+ex.Message); }
                updating=false;
            };
            EventHandler change=(a,b)=>{
                if (updating) return;
                var s=app.settings.Copy();
                s.language=language.SelectedIndex==1?"ru":"en";
                s.enabled=live.Checked; s.context=context.Checked; s.hotkeyOn=hotkey.Checked; s.size=(double)size.Value;
                s.followDelay=(int)delay.Value;
                s.diskOn=halo.Checked; s.liveHalo=liveHalo.Checked;
                s.releaseOn=release.Checked; s.pickOn=pick.Checked;
                s.penOn=pen.Checked;
                s.checkUpdates=updates.Checked;
                s.coveredDot=covered.Checked;
                s.saveOn=save.Checked; s.weightOn=weight.Checked;
                s.ctrlDragOn=ctrlDrag.Checked; s.volumeOn=volume.Checked;
                s.linkDragOn=linkDrag.Checked; s.systemZoomOn=systemZoom.Checked; s.shortcutsOn=windowsKeys.Checked; s.mediaOn=media.Checked;
                s.navigationOn=navigation.Checked; s.languageOn=layout.Checked; s.capsOn=caps.Checked;
                s.findOn=find.Checked;
                app.Apply(s); app.Send();
            };
            live.Click+=change; context.Click+=change; hotkey.Click+=change; size.ValueChanged+=change;
            delay.ValueChanged+=change;
            language.SelectedIndexChanged+=change;
            foreach (var effect in effects) effect.Click+=change;
            updates.Click+=change; covered.Click+=change;
            action.Click+=(a,b)=>app.UpdateAction((bool)action.Tag);
            github.LinkClicked+=(a,b)=>app.ReleasePage();
            startup.Click+=(a,b)=>app.SetStartup(startup.Checked);
            refreshBasic();
            web.Dispose();
            Controls.Add(panel);
        }
        internal void Send(string json)
        {
            if (ready && !IsDisposed) web.CoreWebView2.PostWebMessageAsJson(json);
        }
        void SaveReplay()
        {
            using(var dlg=new SaveFileDialog { Filter="HTML|*.html",FileName="hypr-replay.html" })
                if(dlg.ShowDialog(this)==DialogResult.OK)
                    try { File.WriteAllBytes(dlg.FileName,replayPage); }
                    catch(Exception ex) { app.Fail(ex.Message); }
        }
        void MessageFromPage(object sender,CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (e.Source!=Home || IsDisposed || refreshBasic!=null) return;
            try
            {
                Request message=app.prefs.json.Deserialize<Request>(e.WebMessageAsJson);
                if(replayPage!=null)
                {
                    if(message.type=="ready"){loading.Stop();ready=true;}
                    if(ready && message.type=="exportReplay" && !app.test)BeginInvoke(new Action(SaveReplay));
                    return;
                }
                switch (message.type)
                {
                    case "ready": loading.Stop(); ready=true; app.Send(); break;
                    case "diagnostics": if(ready)Watch(message.enabled==true); break;
                    case "compact": if(ready && message.enabled.HasValue)SetCompact(message.enabled.Value); break;
                    case "scrollRail":
                        scrollRail=message.bounds;
                        app.SetWindow(Handle);
                        break;
                    case "settings":
                        if (ready && message.settings!=null)
                        {
                            var update=message.ReadSettings(app);
                            update.bindings=app.settings.bindings;
                            app.Apply(update);
                        }
                        break;
                    case "bindAdobe": if (ready) Bind(message.kind); break;
                    case "unbindAdobe":
                        if (ready && AdobeCatalog.Known(message.kind))
                        {
                            CancelCapture();
                            app.Apply(app.settings.Bind(message.kind,null));
                            Binding(message.kind,"removed");
                        }
                        break;
                    case "startup": if (ready && message.enabled.HasValue) app.SetStartup(message.enabled.Value); break;
                    case "checkUpdate": if(ready)app.UpdateAction(false); break;
                    case "installUpdate": if(ready)app.UpdateAction(true); break;
                    case "releasePage": if(ready)app.ReleasePage(); break;
                    case "presets": case "presetSave": case "presetRemove": case "presetImport":
                    case "presetExport": case "pickExe": case "pickProfileExe": case "assignProfile":
                        if(ready)BeginInvoke(new Action(()=>Library(message)));
                        break;
                    case "download": if (ready) Download(message.data); break;
                }
            }
            catch (Exception ex) { app.Fail(ex.Message); }
        }
        void Library(Request m)
        {
            if(IsDisposed || !ready)return;
            var s=app.settings;
            try
            {
                var json=app.prefs.json;
                if(m.type=="pickExe" || m.type=="pickProfileExe")
                {
                    if(app.test)return;
                    bool profile=m.type=="pickProfileExe";
                    using(var open=new OpenFileDialog {Filter=s.T("Windows app","Приложение Windows")+"|*.exe",
                        Title=profile?s.T("Select an app","Выбрать приложение"):s.T("Add an exclusion","Добавить исключение"),RestoreDirectory=true})
                        if(open.ShowDialog(this)==DialogResult.OK)
                            Send(json.Serialize(new {type=profile?"profileExe":"exe",name=Path.GetFileName(open.FileName)}));
                    return;
                }
                var store=new Presets(app.prefs,s);
                string filter=s.T("hypr Cursor preset","Пресет hypr Cursor")+"|*.json";
                string note=null;
                if(m.type=="presetSave" && m.settings!=null){store.Save(m.data,m.ReadSettings(app));note=s.T("Preset saved","Пресет сохранён");}
                if(m.type=="presetRemove"){store.Remove(m.data);app.SetProfiles(store);note=s.T("Preset deleted","Пресет удалён");}
                if(m.type=="assignProfile")
                {
                    store.Assign(m.data,m.kind,m.muted);
                    app.SetProfiles(store);
                    note=m.kind==null?s.T("Using global settings","Действуют общие настройки"):
                        SystemPolicy.Matches(s.excluded,m.data)?s.T("Profile saved. The app is excluded.","Профиль сохранён. Приложение в исключениях."):
                        s.T("Profile saved","Профиль сохранён");
                }
                if(m.type=="presetImport" && !app.test)
                {
                    using(var open=new OpenFileDialog {Filter=filter,Title=s.T("Import a preset","Импортировать пресет"),RestoreDirectory=true})
                    {
                        if(open.ShowDialog(this)!=DialogResult.OK)return;
                        store.Import(open.FileName);
                        note=s.T("Preset added to the list","Пресет добавлен в список");
                    }
                }
                if(m.type=="presetExport" && !app.test)
                {
                    var contents=store.Export(m.data);
                    using(var save=new SaveFileDialog {Filter=filter,Title=s.T("Export preset","Экспортировать пресет"),FileName=m.data+".json",RestoreDirectory=true})
                    {
                        if(save.ShowDialog(this)!=DialogResult.OK)return;
                        File.WriteAllText(save.FileName,contents);
                        note=s.T("File saved","Файл сохранён");
                    }
                }
                Send(json.Serialize(new {type="presets",items=store.items,muted=store.muted,effectIds=Presets.EffectIds,
                    note=note,capture=EyeSampler.Supported,assigned=m.type=="assignProfile"}));
            }
            catch(Exception e) { Send(app.prefs.json.Serialize(new {type="presets",note=s.T("Could not complete the action. ","Не удалось выполнить действие. ")+e.Message})); }
        }
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        readonly Timer captureTimer=new Timer { Interval=30000 };
        string capture;
        void Binding(string kind,string status)
        {
            Send(app.prefs.json.Serialize(new {type="binding",kind=kind,status=status,bound=app.settings.bindings.Keys}));
        }
        void CancelCapture()
        {
            if (capture==null) return;
            captureTimer.Stop();
            if (!app.test) UnregisterHotKey(Handle,1);
            capture=null;
        }
        void Bind(string kind)
        {
            string old=capture;
            CancelCapture();
            if (String.IsNullOrEmpty(kind)) { Binding(old,"cancelled"); return; }
            if (!AdobeCatalog.Known(kind) || (!app.test && !RegisterHotKey(Handle,1,0x4000,(uint)Keys.F8)))
            {
                Binding(kind,"error");
                return;
            }
            capture=kind;
            captureTimer.Start();
            Binding(kind,"armed");
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x312 && m.WParam==(IntPtr)1 && capture!=null)
            {
                string kind=capture;
                CancelCapture();
                try
                {
                    Pointers.Info info;
                    double angle;
                    if (Pointers.Read(out info) && info.flags==1 && info.cursor!=IntPtr.Zero &&
                        new Pointers().Identify(info,out angle)==null &&
                        InputWindow.ProgramAt(Engine.RootAt(info.point))==kind.Substring(0,2))
                    {
                        string id=AdobeCatalog.Capture(info.cursor);
                        if (AdobeCatalog.Valid(kind,id))
                        {
                            app.Apply(app.settings.Bind(kind,id));
                            Binding(kind,"saved");
                            return;
                        }
                    }
                    Binding(kind,"error");
                }
                catch (Exception ex) { Binding(kind,"error"); app.Fail(app.settings.T("Could not map this cursor. ","Не удалось привязать курсор. ")+ex.Message); }
                return;
            }
            base.WndProc(ref m);
            if (m.Msg==0x2e0 || m.Msg==0x7e) AdjustDisplay(m);
        }
        void Download(string value)
        {
            const string prefix="data:image/png;base64,";
            if (value==null || !value.StartsWith(prefix,StringComparison.Ordinal)) throw new FormatException(app.settings.T("Unknown format","Неизвестный формат"));
            byte[] data=Convert.FromBase64String(value.Substring(prefix.Length));
            if (data.Length<8 || BitConverter.ToUInt64(data,0)!=0x0a1a0a0d474e5089UL) throw new FormatException(app.settings.T("Invalid PNG","Некорректный PNG"));
            if (app.test) { testDownload=data; return; }
            using (var dialog=new SaveFileDialog { Title=app.settings.T("Save image","Сохранить изображение"),Filter="PNG (*.png)|*.png", FileName="hypr.png", RestoreDirectory=true })
                if (dialog.ShowDialog(this)==DialogResult.OK) File.WriteAllBytes(dialog.FileName,data);
        }
    }
}
