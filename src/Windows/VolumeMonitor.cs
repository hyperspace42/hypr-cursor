using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Hypr
{
    // Core Audio reports the default output's master control, never audio samples.
    [ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IVolumeNotice
    {
        [PreserveSig] int OnNotify([In] ref VolumeNotice data);
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct VolumeNotice { public Guid context; public int muted; public float level; }

    [ComVisible(true), Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDeviceNotice
    {
        [PreserveSig] int State(IntPtr id,int state);
        [PreserveSig] int Added(IntPtr id);
        [PreserveSig] int Removed(IntPtr id);
        [PreserveSig] int Default(int flow,int role,IntPtr id);
        [PreserveSig] int Property(IntPtr id,DeviceProperty key);
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceProperty { public Guid format; public uint id; }

    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class VolumeMonitor : IDeviceNotice,IVolumeNotice,IDisposable
    {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices {}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices
        {
            void EnumAudioEndpoints(int flow,int state,out IntPtr collection);
            void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
            void GetDevice(IntPtr id,out IDevice device);
            void RegisterEndpointNotificationCallback(IDeviceNotice callback);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IDeviceNotice callback);
        }
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            void Activate(ref Guid iid,int context,IntPtr parameters,out IVolume endpoint);
        }
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            void RegisterControlChangeNotify(IVolumeNotice callback);
            [PreserveSig] int UnregisterControlChangeNotify(IVolumeNotice callback);
        }

        readonly AutoResetEvent rebind=new AutoResetEvent(false);
        Thread listener;
        volatile bool enabled,closed,listening;
        object pending;
        int previousKey;
        double repeatAt;

        int IDeviceNotice.State(IntPtr id,int state) {return 0;}
        int IDeviceNotice.Added(IntPtr id) {return 0;}
        int IDeviceNotice.Removed(IntPtr id) {return 0;}
        int IDeviceNotice.Property(IntPtr id,DeviceProperty key) {return 0;}
        int IDeviceNotice.Default(int flow,int role,IntPtr id)
        {
            if(flow==0 && role==1 && !closed)rebind.Set();
            return 0;
        }
        int IVolumeNotice.OnNotify(ref VolumeNotice data)
        {
            if(enabled && !closed && data.level>=0 && data.level<=1)
                Interlocked.Exchange(ref pending,new VolumeChange{changed=true,level=data.level,muted=data.muted!=0});
            return 0;
        }

        // Register and release on a worker. Neither a device switch nor a slow driver stalls the cursor.
        void Listen()
        {
            while(!closed)
            {
                if(!enabled){rebind.WaitOne();continue;}
                IDevices devices=null;
                IDevice device=null;
                IVolume endpoint=null;
                try
                {
                    devices=(IDevices)new Devices();
                    devices.RegisterEndpointNotificationCallback(this);
                    devices.GetDefaultAudioEndpoint(0,1,out device);
                    Guid iid=typeof(IVolume).GUID;
                    device.Activate(ref iid,23,IntPtr.Zero,out endpoint);
                    endpoint.RegisterControlChangeNotify(this);
                    listening=true;
                    rebind.WaitOne();
                }
                catch(Exception)
                {
                    // There may be no endpoint or Windows Audio may be restarting.
                    if(!closed && enabled)rebind.WaitOne(5000);
                }
                finally
                {
                    listening=false;
                    if(endpoint!=null)
                    {
                        try {endpoint.UnregisterControlChangeNotify(this);} catch(COMException) {}
                        Marshal.ReleaseComObject(endpoint);
                    }
                    if(device!=null)Marshal.ReleaseComObject(device);
                    if(devices!=null)
                    {
                        try {devices.UnregisterEndpointNotificationCallback(this);} catch(COMException) {}
                        Marshal.ReleaseComObject(devices);
                    }
                    Interlocked.Exchange(ref pending,null);
                }
            }
        }

        internal VolumeChange Read(bool use,double now)
        {
            if(enabled!=use)
            {
                enabled=use;
                previousKey=0;
                if(listener==null)
                {
                    listener=new Thread(Listen){IsBackground=true,Name="hypr Cursor output notifications"};
                    listener.Start();
                }
                else rebind.Set();
            }
            if(!use)return new VolumeChange();
            if(listening)
            {
                object next=Interlocked.Exchange(ref pending,null);
                var change=next==null?new VolumeChange():(VolumeChange)next;
                change.held=InputWindow.Down(174) || InputWindow.Down(175);
                return change;
            }
            return MediaKeys(InputWindow.Down,now);
        }

        internal VolumeChange MediaKeys(Func<int,bool> down,double now)
        {
            int key=down(173)?173:down(174)?174:down(175)?175:0;
            bool first=key!=previousKey;
            previousKey=key;
            if(key==0 || !first && (key==173 || now<repeatAt))return new VolumeChange {held=key>=174};
            repeatAt=now+(first?290:110);
            return new VolumeChange {changed=true,held=key>=174,muted=key==173,level=key==175?.85:.22};
        }

        public void Dispose()
        {
            closed=true;
            rebind.Set();
            if(listener==null || listener.Join(200))rebind.Dispose();
        }
    }
}
