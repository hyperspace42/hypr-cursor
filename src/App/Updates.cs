using System;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;

namespace Hypr
{
    internal sealed partial class Desktop
    {
        readonly System.Windows.Forms.Timer updateTimer=new System.Windows.Forms.Timer();
        enum UpdatePhase { Idle, Checking, Current, Available, Installing, Offline, Failed }
        UpdatePhase phase;
        Release available;
        bool showUpdates;

        void InitUpdates()
        {
            if(test)return;
            updateTimer.Tick+=(a,b)=>{updateTimer.Interval=86400000;CheckRelease(true);};
            tray.BalloonTipClicked+=(a,b)=>{
                if(available==null)return;
                showUpdates=true;
                Open();
                SendUpdate();
            };
            ScheduleUpdates();
        }
        void ScheduleUpdates()
        {
            updateTimer.Stop();
            if(!test && settings.checkUpdates)
            {
                updateTimer.Interval=15000;
                updateTimer.Start();
            }
        }
        internal sealed class UpdateInfo
        {
            public string type="updates", version, status, button;
            public bool busy, install, focus;
        }
        internal UpdateInfo UpdateView()
        {
            var s=settings;
            var view=new UpdateInfo {version=Release.Current.ToString(),focus=showUpdates,
                button=s.T("Check for updates","Проверить обновления"),status=s.T("Stable releases from GitHub","Стабильные версии с GitHub")};
            switch(phase)
            {
                case UpdatePhase.Checking:
                    view.status=s.T("Checking GitHub…","Проверяю GitHub…");view.busy=true;break;
                case UpdatePhase.Current:
                    view.status=s.T("You’re up to date.","Установлена последняя версия.");break;
                case UpdatePhase.Available:
                    view.status=s.T("Available on GitHub · ","Доступна версия · ")+available.version;
                    view.button=s.T("Update and restart","Обновить и перезапустить");view.install=true;break;
                case UpdatePhase.Installing:
                    view.status=s.T("Keep the app open until it restarts.","Дождись перезапуска приложения.");
                    view.button=s.T("Downloading and verifying…","Загружаю и проверяю…");view.busy=true;break;
                case UpdatePhase.Offline:
                    view.status=s.T("Could not check the release. Try again later.","Не удалось проверить версию. Повтори позже.");break;
                case UpdatePhase.Failed:
                    view.status=s.T("Update stopped. Your app is unchanged. Get the ZIP from GitHub.","Обновление прервано. Текущая версия сохранена. Скачай ZIP с GitHub.");break;
            }
            return view;
        }
        void SendUpdate()
        {
            if(disposed || window==null)return;
            if(window.refreshBasic!=null)window.refreshBasic();
            else if(window.ready)window.Send(prefs.json.Serialize(UpdateView()));
            else return;
            showUpdates=false;
        }
        void CheckRelease(bool background)
        {
            if(test || phase==UpdatePhase.Installing || phase==UpdatePhase.Checking)return;
            phase=UpdatePhase.Checking;
            SendUpdate();
            ThreadPool.QueueUserWorkItem(_=>{
                Release result=null; bool failed=false;
                try { result=Release.Latest(); }
                catch(Exception) { failed=true; }
                Post(()=>{
                    if(disposed)return;
                    bool notify=background && settings.checkUpdates && result!=null &&
                        (available==null || available.version!=result.version);
                    if(!(background && (failed || !settings.checkUpdates)))available=result;
                    phase=available!=null?UpdatePhase.Available:
                        background && !settings.checkUpdates?UpdatePhase.Idle:failed?UpdatePhase.Offline:UpdatePhase.Current;
                    SendUpdate();
                    if(notify)tray.ShowBalloonTip(7000,Startup.Name+" "+result.version,
                        settings.T("Update available. Open System to install it.","Доступно обновление. Открой «Система», чтобы установить."),ToolTipIcon.Info);
                });
            });
        }
        internal void UpdateAction(bool install)
        {
            if(!install){CheckRelease(false);return;}
            if(test || phase!=UpdatePhase.Available || available==null)return;
            Flush();
            if(dirty)return;
            phase=UpdatePhase.Installing;
            SendUpdate();
            var release=available;
            string language=settings.language;
            ThreadPool.QueueUserWorkItem(_=>{
                try
                {
                    var bytes=release.Download();
                    if(disposed)return;
                    Installer.Prepare(release,bytes,language);
                }
                catch(Exception)
                {
                    Post(()=>{available=null;phase=UpdatePhase.Failed;SendUpdate();});
                    return;
                }
                Post(()=>{if(!disposed)ExitThread();});
            });
        }
        internal void ReleasePage()
        {
            if(test)return;
            try { Process.Start(Release.Page); }
            catch(Exception) { Fail(Release.Page); }
        }
    }
}
