using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Hypr
{
    internal sealed partial class Desktop : ApplicationContext
    {
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint param,out int value,uint flags);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        int hotkeyId=2,registeredMods,registeredKey;
        sealed class Dispatcher : Control
        {
            readonly Desktop app;
            internal Dispatcher(Desktop app) { this.app=app; }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg==0x0312 && m.WParam==(IntPtr)app.hotkeyId)
                {
                    if (app.registered) app.Hotkey();
                    return;
                }
                base.WndProc(ref m);
            }
        }
        internal readonly Preferences prefs;
        internal readonly Startup startup;
        internal readonly bool test;
        internal readonly Icon icon;
        internal Settings settings;
        internal Studio window;
        internal string error;
        readonly Control dispatcher;
        readonly Timer save=new Timer { Interval=250 };
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly ToolStripMenuItem open,live,autostart,quit;
        readonly ToolStripMenuItem historyMenu=new ToolStripMenuItem(),remember=new ToolStripMenuItem(),review=new ToolStripMenuItem();
        Studio player;
        bool preparing;
        readonly NotifyIcon tray;
        Engine engine;
        bool dirty, disposed, registered;

        internal Desktop(Preferences prefs,Startup startup,bool test)
        {
            this.prefs=prefs; this.startup=startup; this.test=test;
            dispatcher=new Dispatcher(this);
            dispatcher.CreateControl();
            try { settings=prefs.Load(); }
            catch (Exception ex) { settings=new Settings(); error=settings.T("Could not load settings. ","Не удалось загрузить настройки. ")+ex.Message; }
            settings.reduced=Reduced();
            try { SetProfiles(new Presets(prefs,settings)); }
            catch(Exception ex) { if(error==null)error=settings.T("Could not load app profiles. ","Не удалось загрузить профили. ")+ex.Message; }
            using (var stream=new MemoryStream(Program.Resource("icon"))) icon=new Icon(stream,32,32);
            open=new ToolStripMenuItem("",null,(a,b)=>Open());
            live=new ToolStripMenuItem("",null,(a,b)=>Toggle());
            autostart=new ToolStripMenuItem("",null,(a,b)=>SetStartup(!autostart.Checked));
            quit=new ToolStripMenuItem("",null,(a,b)=>ExitThread());
            remember.Click+=(a,b)=>{
                if(engine==null)return;
                engine.replay=engine.replay==null?new CursorHistory():null;
            };
            review.Click+=(a,b)=>ShowHistory();
            historyMenu.DropDownItems.AddRange(new ToolStripItem[]{remember,review});
            menu.Items.AddRange(new ToolStripItem[]{open,live,autostart,historyMenu,new ToolStripSeparator(),quit});
            TranslateMenu();
            menu.Opening+=(a,b)=>RefreshMenu();
            RefreshMenu();
            save.Tick+=(a,b)=>Flush();
            tray=new NotifyIcon {Icon=icon, Text=Startup.Name, ContextMenuStrip=menu, Visible=!test};
            tray.MouseClick+=(a,b)=>{ if (b.Button==MouseButtons.Left) Open(); };
            SyncHotkey();
            if (!test && settings.enabled) StartEngine();
            InitUpdates();
        }
        void Toggle()
        {
            Apply(settings.Toggle());
            Send();
        }
        internal void Hotkey()
        {
            if (!disposed && settings.hotkeyOn) Toggle();
        }
        internal bool SetHotkey(bool on)
        {
            if (registered==on && (!on || registeredMods==settings.hotkeyMods && registeredKey==settings.hotkeyKey))return true;
            if (on)
            {
                // Reserve the replacement before giving up a working shortcut.
                int id=hotkeyId==2?3:2;
                if (disposed || !RegisterHotKey(dispatcher.Handle,id,(uint)settings.hotkeyMods|0x4000,(uint)settings.hotkeyKey))return false;
                if(registered && !UnregisterHotKey(dispatcher.Handle,hotkeyId))
                {
                    UnregisterHotKey(dispatcher.Handle,id);
                    return false;
                }
                hotkeyId=id; registeredMods=settings.hotkeyMods; registeredKey=settings.hotkeyKey;
            }
            else if (!UnregisterHotKey(dispatcher.Handle,hotkeyId)) return false;
            registered=on;
            return true;
        }
        void SyncHotkey()
        {
            if ((test && settings.hotkeyOn) || SetHotkey(settings.hotkeyOn)) return;
            bool enable=settings.hotkeyOn;
            settings.hotkeyOn=registered;
            if(registered){ settings.hotkeyMods=registeredMods; settings.hotkeyKey=registeredKey; }
            Fail(!enable?settings.T("Could not release the shortcut.","Не удалось освободить сочетание клавиш."):registered?
                settings.T("That shortcut is in use. Your previous shortcut is still active.","Сочетание занято. Оставил прежнее."):
                settings.T("Windows could not assign that shortcut. Try another one.","Windows не разрешила назначить это сочетание. Попробуй другое."));
        }
        bool Reduced()
        {
            int value;
            return !test && SystemParametersInfo(0x1042,0,out value,0) && value==0;
        }
        void StartEngine()
        {
            engine=new Engine(settings,message=>Post(()=>{
                engine.Dispose(); engine=null;
                if (settings.enabled) settings=settings.Toggle();
                Fail(settings.T("Custom cursor disabled. ","Живой курсор отключён. ")+message);
            }),(handle,code)=>Post(()=>{
                if(!disposed && window!=null && window.IsHandleCreated && window.Handle==handle)
                    window.Send(prefs.json.Serialize(new {type="inputLanguage",code=code}));
            }));
            if (window!=null) SetWindow(window.Handle);
            if (window!=null) SetDiagnostics(window.diagnostics);
        }
        internal void SetDiagnostics(CursorDiagnostics meter)
        {
            if(engine!=null)engine.diagnostics=meter;
        }
        internal void SetWindow(IntPtr handle)
        {
            if (engine==null) return;
            engine.scrollRail=handle==IntPtr.Zero || window==null ? null : window.scrollRail;
            System.Threading.Interlocked.Exchange(ref engine.studio,handle);
        }
        internal void SetProfiles(Presets store)
        {
            var next=settings.Copy();
            next.profiles=store.profiles;
            next.muted=store.muted;
            settings=next;
            if(engine!=null)engine.settings=next;
        }
        internal void Apply(Settings value)
        {
            string language=settings.language;
            bool auto=settings.checkUpdates;
            value.reduced=Reduced();
            value.profiles=settings.profiles;
            value.muted=settings.muted;
            settings=value.Validate();
            if (settings.language!=language) { TranslateMenu(); SendUpdate(); }
            if (auto!=settings.checkUpdates) ScheduleUpdates();
            SyncHotkey();
            if (!test && engine==null && settings.enabled) StartEngine();
            if (engine!=null) engine.settings=settings;
            live.Checked=settings.enabled;
            dirty=true;
            save.Stop(); save.Start();
        }
        internal void Flush()
        {
            save.Stop();
            if (!dirty) return;
            try { prefs.Save(settings); dirty=false; }
            catch (Exception ex) { Fail(settings.T("Could not save settings. ","Не удалось сохранить настройки. ")+ex.Message); }
        }
        internal void SetStartup(bool on)
        {
            try { startup.Active=on; Send(); }
            catch (Exception ex) { Fail(settings.T("Could not change startup settings. ","Не удалось изменить автозапуск. ")+ex.Message); }
        }
        void TranslateMenu()
        {
            open.Text=settings.T("Open settings","Открыть настройки");
            live.Text=settings.T("Custom cursor","Живой курсор");
            autostart.Text=settings.T("Start with Windows","Запускать с Windows");
            historyMenu.Text=settings.T("Cursor replay","Повтор курсора");
            remember.Text=settings.T("Remember the last 10 seconds","Запоминать последние 10 секунд");
            review.Text=settings.T("View replay…","Открыть повтор…");
            quit.Text=settings.T("Quit","Выйти");
        }
        void RefreshMenu()
        {
            live.Checked=settings.enabled;
            historyMenu.Enabled=engine!=null;
            remember.Checked=engine!=null && engine.replay!=null;
            review.Enabled=remember.Checked && !preparing;
            try { autostart.Checked=startup.Active; }
            catch (Exception ex) { error=settings.T("Could not read startup settings. ","Не удалось прочитать настройки автозапуска. ")+ex.Message; }
        }
        internal void Send()
        {
            RefreshMenu();
            if (window==null) return;
            if (window.refreshBasic!=null) { window.refreshBasic(); return; }
            if (!window.ready) return;
            window.Send(prefs.json.Serialize(new { type="state",settings=settings,startup=autostart.Checked,
                capture=EyeSampler.Supported,error=error }));
            SendUpdate();
            error=null;
        }
        internal void Fail(string text)
        {
            error=text;
            if (window!=null && window.ready) Send();
            else if (!test) tray.ShowBalloonTip(4500,Startup.Name,text,ToolTipIcon.Warning);
        }
        void Post(Action callback)
        {
            try { if (!disposed) dispatcher.BeginInvoke(callback); }
            catch (InvalidOperationException) { if (!disposed) throw; }
        }
        async void ShowHistory()
        {
            var history=engine==null?null:engine.replay;
            if(history==null || preparing)return;
            var samples=history.Read();
            if(samples.Length<2)
            {
                tray.ShowBalloonTip(2000,Startup.Name,settings.T("Move the pointer and try again.","Подвигайте курсор и откройте повтор ещё раз."),ToolTipIcon.Info);
                return;
            }
            preparing=true;
            try
            {
                bool ru=settings.language=="ru";
                byte[] page=await System.Threading.Tasks.Task.Run(()=>CursorHistory.Page(samples,ru));
                if(disposed || engine==null || engine.replay!=history)return;
                if(player!=null)player.Close();
                player=new Studio(this,page);
                player.FormClosed+=(s,e)=>player=null;
                player.Show();
            }
            catch(Exception e) { if(!disposed)Fail(e.Message); }
            finally { preparing=false; }
        }
        internal void RequestOpen() { Post(Open); }
        internal void Open()
        {
            if (window==null)
            {
                window=new Studio(this);
                window.FormClosed+=(a,b)=>{ SetWindow(IntPtr.Zero); window=null; Flush(); };
                window.HandleCreated+=(a,b)=>SetWindow(window.Handle);
                window.Show();
            }
            if (!test)
            {
                if (window.WindowState==FormWindowState.Minimized) window.WindowState=FormWindowState.Normal;
                window.Activate();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed=true;
                updateTimer.Dispose();
                SetHotkey(false);
                if (engine!=null) engine.Dispose();
                if (player!=null) player.Close();
                if (window!=null) window.Close();
                Flush();
                tray.Dispose(); menu.Dispose(); save.Dispose(); icon.Dispose(); dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
