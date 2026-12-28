using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Hypr
{
    internal sealed class Desktop : ApplicationContext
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
        readonly ToolStripMenuItem live,autostart;
        readonly NotifyIcon tray;
        Engine engine;
        bool dirty, disposed, registered;

        internal Desktop(Preferences prefs,Startup startup,bool test)
        {
            this.prefs=prefs; this.startup=startup; this.test=test;
            dispatcher=new Dispatcher(this);
            dispatcher.CreateControl();
            try { settings=prefs.Load(); }
            catch (Exception ex) { settings=new Settings(); error="Не удалось загрузить настройки. "+ex.Message; }
            settings.reduced=Reduced();
            using (var stream=new MemoryStream(Program.Resource("icon"))) icon=new Icon(stream,32,32);
            menu.Items.Add("Открыть настройки",null,(a,b)=>Open());
            live=new ToolStripMenuItem("Живой курсор",null,(a,b)=>Toggle());
            autostart=new ToolStripMenuItem("Запускать с Windows",null,(a,b)=>SetStartup(!autostart.Checked));
            menu.Items.Add(live); menu.Items.Add(autostart);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выйти",null,(a,b)=>ExitThread());
            menu.Opening+=(a,b)=>RefreshMenu();
            RefreshMenu();
            save.Tick+=(a,b)=>Flush();
            tray=new NotifyIcon {Icon=icon, Text=Startup.Name, ContextMenuStrip=menu, Visible=!test};
            tray.MouseClick+=(a,b)=>{ if (b.Button==MouseButtons.Left) Open(); };
            SyncHotkey();
            if (!test && settings.enabled) StartEngine();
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
            Fail(!enable?"Не удалось освободить сочетание клавиш.":registered?
                "Сочетание занято. Оставил прежнее.":"Windows не разрешила назначить это сочетание. Попробуй другое.");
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
                Fail("Живой курсор отключён. "+message);
            }));
            if (window!=null) SetWindow(window.Handle);
        }
        internal void SetWindow(IntPtr handle)
        {
            if (engine!=null) System.Threading.Interlocked.Exchange(ref engine.studio,handle);
        }
        internal void Apply(Settings value)
        {
            value.reduced=Reduced();
            settings=value.Validate();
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
            catch (Exception ex) { Fail("Не удалось сохранить настройки. "+ex.Message); }
        }
        internal void SetStartup(bool on)
        {
            try { startup.Active=on; Send(); }
            catch (Exception ex) { Fail("Не удалось изменить автозапуск. "+ex.Message); }
        }
        void RefreshMenu()
        {
            live.Checked=settings.enabled;
            try { autostart.Checked=startup.Active; }
            catch (Exception ex) { error=ex.Message; }
        }
        internal void Send()
        {
            RefreshMenu();
            if (window==null) return;
            if (window.refreshBasic!=null) { window.refreshBasic(); return; }
            if (!window.ready) return;
            window.Send(prefs.json.Serialize(new { type="state",settings=settings,startup=autostart.Checked,error=error }));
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
                SetHotkey(false);
                if (engine!=null) engine.Dispose();
                if (window!=null) window.Close();
                Flush();
                tray.Dispose(); menu.Dispose(); save.Dispose(); icon.Dispose(); dispatcher.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
