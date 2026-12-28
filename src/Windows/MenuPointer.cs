using System;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace Hypr
{
    // Shell flyouts can be higher than any desktop window. Only borrow the active stock cursor.
    internal sealed class MenuPointer : IDisposable
    {
        [DllImport("user32.dll")] static extern IntPtr CopyImage(IntPtr image,int type,int w,int h,int flags);
        [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr cursor,int role);
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
        static extern bool SystemParametersInfo(int action,int parameter,IntPtr data,int flags);

        static readonly int[] roles={32512,32649,32513}; // arrow, link, caret
        const int HashSize=64;
        readonly MemoryMappedFile shared;
        readonly MemoryMappedViewAccessor state;
        readonly IntPtr[] backups;
        Settings last;
        double scale;
        int requested,attempt;
        IntPtr saved;

        internal static bool Supported(int id) { return Array.IndexOf(roles,id)>=0; }
        static IntPtr Stock(int role) { return Pointers.LoadCursor(IntPtr.Zero,(IntPtr)role); }
        static IntPtr Copy(int role) { return CopyImage(Stock(role),2,0,0,0); }

        internal MenuPointer(string token,bool guard=false)
        {
            string key=token+"-menu";
            shared=guard ? MemoryMappedFile.OpenExisting(key) : MemoryMappedFile.CreateNew(key,4+2*HashSize);
            state=shared.CreateViewAccessor();
            if(guard)
            {
                // Cursor copies belong to their process. Hold independent backups for crash recovery.
                backups=Array.ConvertAll(roles,Copy);
            }
        }
        static bool Install(ref IntPtr handle,int role)
        {
            if(handle==IntPtr.Zero || !SetSystemCursor(handle,role))return false;
            handle=IntPtr.Zero; // Windows consumes the private handle.
            return true;
        }
        static void Free(ref IntPtr handle)
        {
            if(handle!=IntPtr.Zero)DestroyCursor(handle);
            handle=IntPtr.Zero;
        }
        bool Restore()
        {
            int role=state.ReadInt32(0);
            int index=Array.IndexOf(roles,role);
            if(index<0)return true;
            var bytes=new byte[2*HashSize];
            state.ReadArray(4,bytes,0,bytes.Length);
            string current=AdobeCatalog.ExactCursor(Stock(role));
            // A theme change while the menu was open takes precedence over our backup.
            if(current==Encoding.ASCII.GetString(bytes,0,HashSize) || current.Length==0)
            {
                if(backups!=null && AdobeCatalog.ExactCursor(backups[index])==Encoding.ASCII.GetString(bytes,HashSize,HashSize))
                {
                    saved=backups[index];
                    backups[index]=IntPtr.Zero;
                }
                if(!Install(ref saved,role) && !SystemParametersInfo(0x57,0,IntPtr.Zero,0))return false;
            }
            state.Write(0,0);
            Free(ref saved);
            return true;
        }
        internal void Update(int role,Settings s,double dpi)
        {
            if(!s.enabled)role=0;
            if(role==requested && (role==0 || last==s && dpi==scale &&
                (saved!=IntPtr.Zero || unchecked((uint)(Environment.TickCount-attempt))<500)))return;
            if(!Restore())throw new InvalidOperationException(s.T("Could not restore the system cursor.","Не удалось вернуть системный курсор."));
            requested=role; last=s; scale=dpi;
            if(!Supported(role))return;
            // A transient failure while Explorer is changing bands must not stick until the mouse leaves.
            attempt=Environment.TickCount;
            IntPtr dot=Layer.MenuDot(s,dpi);
            if(dot==IntPtr.Zero)return;
            try
            {
                saved=Copy(role);
                if(saved==IntPtr.Zero)return;
                string image=AdobeCatalog.ExactCursor(dot), original=AdobeCatalog.ExactCursor(saved);
                if(image.Length!=HashSize || original.Length!=HashSize || image==original ||
                    original!=AdobeCatalog.ExactCursor(Stock(role)))return;
                var bytes=Encoding.ASCII.GetBytes(image+original);
                state.WriteArray(4,bytes,0,bytes.Length);
                state.Write(0,role);
                if(!Install(ref dot,role))state.Write(0,0);
            }
            finally
            {
                Free(ref dot);
                if(state.ReadInt32(0)==0)Free(ref saved);
            }
        }
        public void Dispose()
        {
            try { Restore(); }
            finally
            {
                Free(ref saved);
                if(backups!=null)for(int i=0;i<backups.Length;i++)Free(ref backups[i]);
                state.Dispose();
                shared.Dispose();
            }
        }
    }
}
