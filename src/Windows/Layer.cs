using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Hypr
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct XY
    {
        public int x,y;
        public XY(int x, int y) { this.x=x; this.y=y; }
    }

    // One small premultiplied BGRA surface per active effect. No full-screen compositor.
    internal sealed class Layer : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public int size,width,height;
            public short planes,bpp;
            public int compression,bytes,hRes,vRes,colors,important;
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header header,
            int usage, out IntPtr pixels, IntPtr section, int offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int width,int height,int planes,int depth,byte[] data);
        [StructLayout(LayoutKind.Sequential)] struct Icon { public int icon,x,y; public IntPtr mask,color; }
        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref Icon icon);
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr hwnd,
            IntPtr target, ref XY dest, ref XY size, IntPtr dc, ref XY origin, int key, ref int blend, int flags);
        [DllImport("user32.dll",EntryPoint="UpdateLayeredWindow",SetLastError=true)]
        static extern bool MoveLayer(IntPtr hwnd,IntPtr target,ref XY dest,IntPtr size,IntPtr dc,IntPtr origin,int key,IntPtr blend,int flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int show);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x,int y,int w,int h,int flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,int relation);
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int l,t,r,b; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder name,int limit);
        [DllImport("kernel32.dll",EntryPoint="RtlZeroMemory")] static extern void Clear(IntPtr dest, UIntPtr bytes);

        IntPtr dc, bitmap, original;
        internal IntPtr bits;
        internal int width;
        internal int stride { get { return width*4; } }
        internal bool visible;
        bool hiddenFromCapture;
        internal void Capture(bool hide)
        {
            if(hide==hiddenFromCapture)return;
            if(EyeSampler.ExcludeLayer(Handle,hide))hiddenFromCapture=hide;
        }
        readonly StringBuilder className=new StringBuilder(64);
        IntPtr classRoot;
        bool shell,menu;
        IntPtr lastRoot;
        double checkVisibility;
        internal bool DisplayChanged,SettingsChanged,NeedsRedraw;
        internal Layer()
        {
            CreateHandle(new CreateParams {
                Caption="hypr Cursor", Style=unchecked((int)0x80000000),
                ExStyle=0x80000|0x20|0x80|0x8000000|8 // layered, transparent, tool, no activate, topmost
            });
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x84) { m.Result=(IntPtr)(-1); return; }
            if (m.Msg==0x7e || (m.Msg==0x218 && m.WParam==(IntPtr)18)) // Display change or resume
            {
                DisplayChanged=SettingsChanged=NeedsRedraw=true;
                classRoot=lastRoot=IntPtr.Zero;
            }
            if (m.Msg==0x2e0) DisplayChanged=true;
            if (m.Msg==0x1a || m.Msg==0x31a) SettingsChanged=true;
            base.WndProc(ref m);
        }
        internal void Begin(double scale,int dip)
        {
            int side=(int)Math.Ceiling(scale*dip/2)*2;
            if (side!=width || NeedsRedraw)
            {
                Free();
                dc=CreateCompatibleDC(IntPtr.Zero);
                var h=new Header { size=40, width=side, height=-side, planes=1, bpp=32 };
                bitmap=CreateDIBSection(dc,ref h,0,out bits,IntPtr.Zero,0);
                if (dc==IntPtr.Zero || bitmap==IntPtr.Zero) throw new Win32Exception();
                original=SelectObject(dc,bitmap);
                if (original==IntPtr.Zero) throw new Win32Exception();
                width=side;
                NeedsRedraw=false;
            }
            Clear(bits,(UIntPtr)(stride*width));
        }
        internal static IntPtr MenuDot(Settings settings,double scale)
        {
            var s=settings.Copy();
            s.reduced=true;
            var m=new Motion();
            m.Reset(0,0);
            m.Tick(s,"dot",0,0,false,0,0,0,0,.01);
            s.diskSize=Math.Min(s.diskSize,256/scale);
            int size=(int)Math.Ceiling(Math.Max(32,s.diskOn?s.diskSize:0)*scale/2)*2;
            var header=new Header { size=40,width=size,height=-size,planes=1,bpp=32 };
            IntPtr data;
            var image=new Icon { x=size/2,y=size/2 };
            image.color=CreateDIBSection(IntPtr.Zero,ref header,0,out data,IntPtr.Zero,0);
            if(image.color==IntPtr.Zero)return IntPtr.Zero;
            try
            {
                Clear(data,(UIntPtr)(size*size*4));
                new Renderer().Draw(data,size,size,size*4,scale,m,s,0);
                image.mask=CreateBitmap(size,size,1,1,new byte[((size+15)/16)*2*size]);
                return image.mask==IntPtr.Zero ? IntPtr.Zero : CreateIconIndirect(ref image);
            }
            finally
            {
                if(image.mask!=IntPtr.Zero)DeleteObject(image.mask);
                DeleteObject(image.color);
            }
        }
        internal bool IsShell(IntPtr root)
        {
            if (root==IntPtr.Zero) return false;
            if (root==classRoot) return shell;
            classRoot=IntPtr.Zero;
            if (GetClassName(root,className,className.Capacity)==0) return false;
            string name=className.ToString();
            classRoot=root;
            menu=name=="#32768" || name=="Xaml_WindowedPopupClass" ||
                name=="Microsoft.UI.Content.PopupWindowSiteBridge" || name=="TopLevelWindowForOverflowXamlIsland";
            shell=menu || name=="Shell_TrayWnd" || name=="Shell_SecondaryTrayWnd" ||
                name=="NotifyIconOverflowWindow" || name=="TaskListThumbnailWnd" || name=="XamlExplorerHostIslandWindow";
            return shell;
        }
        internal static bool Fullscreen(IntPtr window)
        {
            Rect r;
            if(!GetWindowRect(window,out r))return false;
            var screen=Screen.FromHandle(window).Bounds;
            // Some Chromium windows include an invisible frame or round fractional DPI by one pixel.
            return r.l<=screen.Left+1 && r.t<=screen.Top+1 && r.r>=screen.Right-1 && r.b>=screen.Bottom-1;
        }
        XY location;
        internal void MoveTo(XY point)
        {
            if(!visible || NeedsRedraw || point.x==location.x && point.y==location.y)return;
            XY dest=new XY(point.x-width/2,point.y-width/2);
            // Keep the existing surface and its position in the window stack.
            if(!MoveLayer(Handle,IntPtr.Zero,ref dest,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,0,IntPtr.Zero,0))
                Present(point);
            else location=point;
        }
        internal void Present(XY point,IntPtr below=default(IntPtr))
        {
            XY dest=new XY(point.x-width/2,point.y-width/2), size=new XY(width,width), origin=new XY();
            int blend=0x01ff0000;
            if (!UpdateLayeredWindow(Handle,IntPtr.Zero,ref dest,ref size,dc,ref origin,0,ref blend,2))
                throw new Win32Exception();
            location=point;
            if (!visible || (below!=IntPtr.Zero && GetWindow(Handle,3)!=below))
            {
                IntPtr after=below==IntPtr.Zero?(IntPtr)(-1):below;
                if (!SetWindowPos(Handle,after,0,0,0,0,0x53)) throw new Win32Exception();
                visible=true;
            }
        }
        static bool Cloaked(IntPtr h)
        {
            int cloaked;
            return DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0;
        }
        // A click-through panel can cover the hotspot while WindowFromPoint reports its host.
        internal static bool Covers(IntPtr h,XY p)
        {
            Rect r;
            return IsWindowVisible(h) && GetWindowRect(h,out r) && p.x>=r.l && p.x<r.r && p.y>=r.t && p.y<r.b && !Cloaked(h);
        }
        internal bool AboveMenu(IntPtr h)
        {
            for (int i=0;i<256 && h!=IntPtr.Zero;i++)
            {
                h=GetWindow(h,3);
                if (h==Handle) return true;
            }
            return false;
        }
        bool Behind(IntPtr target,XY point)
        {
            IntPtr h=Handle;
            for (int i=0;i<256;i++)
            {
                h=GetWindow(h,3); // GW_HWNDPREV
                if (h==IntPtr.Zero) return false;
                if (h==target || Covers(h,point)) return true;
            }
            return true;
        }
        internal bool EnsureAbove(IntPtr root,XY point,double now)
        {
            if (!IsWindowVisible(Handle))
            {
                lastRoot=IntPtr.Zero;
                if (!SetWindowPos(Handle,(IntPtr)(-1),0,0,0,0,0x53) || !IsWindowVisible(Handle)) return false;
                visible=true;
            }
            IsShell(root);
            if (Behind(root,point))
            {
                lastRoot=IntPtr.Zero;
                if (!SetWindowPos(Handle,(IntPtr)(-1),0,0,0,0,0x13) || Behind(root,point)) return false;
            }
            if (root!=lastRoot || now>=checkVisibility)
            {
                if (Cloaked(Handle)) return false;
                checkVisibility=now+100;
            }
            lastRoot=root;
            // Only hide the system cursor over a menu when our own layer is confirmed above it.
            return !menu || root!=classRoot || AboveMenu(root);
        }
        internal void Hide()
        {
            if (visible) ShowWindow(Handle,0);
            visible=false;
            lastRoot=IntPtr.Zero;
        }
        void Free()
        {
            if (original!=IntPtr.Zero) SelectObject(dc,original);
            if (bitmap!=IntPtr.Zero) DeleteObject(bitmap);
            if (dc!=IntPtr.Zero) DeleteDC(dc);
            bitmap=dc=original=bits=IntPtr.Zero;
            width=0;
        }
        public void Dispose()
        {
            Hide();
            Free();
            if (Handle!=IntPtr.Zero) DestroyHandle();
        }
    }
}
