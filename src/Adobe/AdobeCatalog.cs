using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace Hypr
{
    internal sealed class AdobeCatalog
    {
        sealed class Raster
        {
            internal string hash="", name, kind;
            internal bool aeHorizontal;
            internal int aePid;
            internal string prResource;
            internal readonly string[] matches=new string[2];
            internal string browser;
            internal int[] grid;
            internal byte[] layout;
            internal int energy;
            internal double redGreen,blueGreen;
            internal int width, height, mass;
        }

        const int Side=16;
        static readonly Raster Empty=new Raster();
        readonly Dictionary<IntPtr,Raster> cache = new Dictionary<IntPtr,Raster>();
        readonly Dictionary<string,Raster>[] tools={new Dictionary<string,Raster>(),new Dictionary<string,Raster>()};
        volatile Dictionary<string,string[]> manual=new Dictionary<string,string[]>();
        volatile Dictionary<string,string> browserImages=new Dictionary<string,string>();
        volatile Dictionary<string,string> aeNames;
        volatile bool ready, loadingAe;
        int localPid=-1;
        int cachedAt=Environment.TickCount;
        internal bool Ready { get { return ready; } }

        internal AdobeCatalog() : this(true) {}
        AdobeCatalog(bool load)
        {
            if (!load) return;
            ThreadPool.QueueUserWorkItem(delegate { aeNames=ReadFingerprints(); Load("pr",0); ready=true; });
            ThreadPool.QueueUserWorkItem(delegate { browserImages=LoadBrowserImages(); });
        }

        internal static bool Known(string kind) { return AdobeTools.Known(kind); }
        internal static bool Valid(string kind, string fingerprint)
        {
            return Known(kind) && fingerprint!=null && fingerprint.Length==64
                && Regex.IsMatch(fingerprint, @"\A[0-9a-f]{64}\z");
        }

        internal void SetBindings(Dictionary<string,string> values)
        {
            var map=new Dictionary<string,string[]>();
            if (values!=null)
                foreach (var pair in values)
                {
                    if (!Valid(pair.Key,pair.Value)) continue;
                    string[] slots;
                    if (!map.TryGetValue(pair.Value,out slots)) map.Add(pair.Value,slots=new string[2]);
                    int i=pair.Key[0]=='a' ? 0 : 1;
                    slots[i]=slots[i]==null ? pair.Key : "";
                }
            manual=map;
        }

        internal string Identify(string app, IntPtr cursor)
        {
            string unused;
            return IdentifyResource(app,cursor,out unused);
        }

        internal string IdentifyResource(string app,IntPtr cursor,out string prResource,int pid=0)
        {
            // Explicit bindings take precedence over Premiere's contextual drag aliases.
            prResource=null;
            if (app!="ae" && app!="pr") return null;
            var image=Lookup(cursor);
            if (image==Empty) return null;
            int i=app=="ae" ? 0 : 1;
            string[] slots;
            if (manual.TryGetValue(image.hash,out slots) && slots[i]!=null)
                return slots[i]=="" ? null : slots[i];
            if (!ready && (i!=0 || aeNames==null)) return null;
            if (image.matches[i]==null || i==0 && image.aePid!=pid)
            {
                string match,name;
                if(i==0 && aeNames!=null && aeNames.TryGetValue(image.hash,out name))
                {
                    image.name=name;
                    match=AdobeTools.Kind("ae",name);
                }
                else
                {
                    if(i==0 && aeNames!=null && !LocalImagesReady(pid))return null;
                    match=MatchImage(tools[i],image);
                }
                if(i==0)
                {
                    image.aePid=pid;
                    image.aeHorizontal=match=="aeResizeHorizontal" && (image.name=="ResizeHorizontal" || image.name=="ScaleHorizontal");
                }
                if(i==1 && match!=null)image.prResource=image.name;
                image.matches[i]=match ?? (app=="ae"?Splitter(image):null) ?? "";
            }
            if(i==1)prResource=image.prResource;
            return image.matches[i]=="" ? null : image.matches[i];
        }

        internal bool HorizontalHandle(IntPtr cursor) { return Lookup(cursor).aeHorizontal; }

        internal string Fingerprint(IntPtr cursor) { return Lookup(cursor).hash; }
        internal bool Visible(IntPtr cursor) { return Lookup(cursor)!=Empty; }
        internal static string Capture(IntPtr cursor) { return Read(cursor).hash; }
        internal static string ExactCursor(IntPtr cursor) { return Read(cursor,true).hash; }

        internal string BrowserCursor(IntPtr cursor)
        {
            var image=Lookup(cursor);
            if(image.browser!=null)return image.browser==""?null:image.browser;
            var images=browserImages;
            string kind;
            if(!images.TryGetValue(image.hash,out kind))return null;
            // Copies have no resource ID. Check the original margins and hotspot once per handle.
            if(kind=="divider")image.browser=images.TryGetValue(ExactCursor(cursor),out kind)?kind:"";
            return kind;
        }

        static string BrowserKind(int start,int id)
        {
            if (start<0) return null;
            int open=start-(start==60767?3:2);
            if (id==open-2) return "col-resize";
            if (id==start+11) return "row-resize";
            if (id==open) return "grab";
            if (id==open+1) return "grabbing";
            return id>=start && id<start+11?"pan":null;
        }

        static int PanStart(string path)
        {
            if (path.EndsWith(@"\chrome.dll",StringComparison.OrdinalIgnoreCase))
                return path.IndexOf(@"\Helium\",StringComparison.OrdinalIgnoreCase)>=0 ? 50216 : 50116;
            if (path.EndsWith(@"\msedge.dll",StringComparison.OrdinalIgnoreCase)) return 60767;
            if (path.EndsWith(@"\libcef.dll",StringComparison.OrdinalIgnoreCase)) return 34066;
            return -1;
        }

        static Dictionary<string,string> LoadBrowserImages()
        {
            // Copies made by Electron may lose the module and resource ID.
            var images=new Dictionary<string,string>();
            foreach (var root in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                                       Environment.SpecialFolder.LocalApplicationData})
            foreach (string pattern in new[]{@"Google\Chrome\Application\*\chrome.dll",@"Microsoft\Edge\Application\*\msedge.dll",
                    @"Microsoft\EdgeWebView\Application\*\msedge.dll",@"imput\Helium\Application\*\chrome.dll",
                    @"Adobe\*\CEPHtmlEngine\libcef.dll",
                    @"Adobe\*\Support Files\CEPHtmlEngine\libcef.dll"})
            {
                string[] parts=pattern.Split('*');
                string dir=Path.Combine(Environment.GetFolderPath(root),parts[0]);
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string folder in Directory.GetDirectories(dir))
                    {
                        string path=folder+parts[1];
                        if (!File.Exists(path)) continue;
                        IntPtr module=LoadLibraryEx(path,IntPtr.Zero,0x22); // Data and image resources only.
                        if (module==IntPtr.Zero) continue;
                        try
                        {
                            int start=PanStart(path);
                            for (int id=start-5;id<=start+11;id++)
                            for (int size=24;size<=128;size+=8)
                            {
                                string kind=BrowserKind(start,id);
                                if (kind==null) continue;
                                IntPtr h=LoadImage(module,(IntPtr)id,2,size,size,0);
                                if (h==IntPtr.Zero) continue;
                                try
                                {
                                    string hash=Capture(h);
                                    if(hash.Length==0)continue;
                                    if(kind=="col-resize" || kind=="row-resize")
                                    {
                                        images[hash]="divider";
                                        hash=ExactCursor(h);
                                    }
                                    if(hash.Length!=0)images[hash]=kind;
                                }
                                finally { DestroyCursor(h); }
                            }
                            if (images.Count!=0) return images;
                        }
                        finally { FreeLibrary(module); }
                    }
                }
                catch (IOException) {}
                catch (UnauthorizedAccessException) {}
            }
            return images;
        }

        Raster Lookup(IntPtr cursor)
        {
            if (cursor==IntPtr.Zero) return Empty;
            lock (cache)
            {
                // Windows can recycle HCURSOR handles after their owner destroys them.
                int now=Environment.TickCount;
                if (cache.Count>=256 || unchecked((uint)(now-cachedAt))>=30000)
                {
                    cachedAt=now;
                    cache.Clear();
                }
                Raster image;
                if (cache.TryGetValue(cursor,out image)) return image;
                return cache[cursor]=Read(cursor);
            }
        }

        static Dictionary<string,string> ReadFingerprints()
        {
            var names=new Dictionary<string,string>(2400,StringComparer.Ordinal);
            using(var reader=new StreamReader(typeof(AdobeCatalog).Assembly.GetManifestResourceStream("ae-fingerprints")))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    string[] parts=line.Split(' ');
                    for(int i=1;i<parts.Length;i++)names.Add(parts[i],parts[0]);
                }
            }
            return names;
        }

        bool LocalImagesReady(int pid)
        {
            if(loadingAe)return false;
            if(pid==localPid)return true;
            localPid=pid;
            loadingAe=true;
            // Do not cache a miss until the matching installation has been indexed.
            ThreadPool.QueueUserWorkItem(delegate {
                try { tools[0].Clear(); Load("ae",pid); }
                finally { loadingAe=false; }
            });
            return false;
        }

        static string CursorFolder(int pid)
        {
            if(pid<=0)return null;
            try
            {
                using(var app=Process.GetProcessById(pid))
                {
                    string exe=app.MainModule.FileName;
                    if(!String.Equals(Path.GetFileName(exe),"AfterFX.exe",StringComparison.OrdinalIgnoreCase) ||
                        exe.StartsWith(@"\\",StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(exe)).DriveType!=DriveType.Fixed)return null;
                    return Path.Combine(Path.GetDirectoryName(exe),"cursors");
                }
            }
            catch(ArgumentException) {}
            catch(InvalidOperationException) {}
            catch(System.ComponentModel.Win32Exception) {}
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            return null;
        }

        void Load(string app,int pid)
        {
            using (var sha=SHA256.Create())
            {
                var files=new HashSet<string>();
                if(app=="ae")
                {
                    string actual=CursorFolder(pid);
                    if(actual!=null)ReadImages(app,actual,files,sha);
                    if(tools[0].Count!=0)return;
                }
                string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Adobe");
                string pattern=app=="ae"?"Adobe After Effects *":"Adobe Premiere Pro *";
                string[] folders;
                try { folders=Directory.GetDirectories(root,pattern); }
                catch (IOException) { return; }
                catch (UnauthorizedAccessException) { return; }
                foreach (string folder in folders)
                {
                    if(app=="ae")ReadImages(app,Path.Combine(folder,@"Support Files\cursors"),files,sha);
                    else
                    {
                        ReadImages(app,Path.Combine(folder,@"Settings\Cursor"),files,sha);
                        ReadImages(app,Path.Combine(folder,"png"),files,sha);
                    }
                }
            }
        }

        void ReadImages(string app, string path, HashSet<string> seen, SHA256 sha)
        {
            string[] files;
            try { files=Directory.GetFiles(path,"*.png"); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            var map=tools[app=="ae" ? 0 : 1];
            foreach (string file in files)
            {
                Match match=Regex.Match(Path.GetFileName(file),
                    @"\A(?:Cur_([A-Za-z0-9_]+?)(?:_v7)?_[0-9]+_[0-9]+|(CursorID-[0-9]+))(?:@(?:2|3|3to2|4)x?)?\.png\z");
                if (!match.Success) continue;
                string name=match.Groups[1].Value+match.Groups[2].Value;
                // Both vertical tools use the same name but different cursor hotspots.
                if(name=="VerticalText" && match.Value.Contains("_1_1"))name="VerticalTextBox";
                string kind=AdobeTools.Kind(app,name);
                if (kind==null) continue;
                try
                {
                    if(new FileInfo(file).Length>1024*1024)continue;
                    byte[] bytes=File.ReadAllBytes(file);
                    if (!seen.Add(app+name+Convert.ToBase64String(sha.ComputeHash(bytes)))) continue;
                    using (var stream=new MemoryStream(bytes))
                    using (var bitmap=new Bitmap(stream))
                    {
                        int w=bitmap.Width,h=bitmap.Height,n=w*h;
                        if (w>256 || h>256) continue;
                        var data=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                        int[] rgba=new int[n], pixels=new int[2*n];
                        try { Marshal.Copy(data.Scan0,rgba,0,n); }
                        finally { bitmap.UnlockBits(data); }
                        for (int pass=0;pass<3;pass++)
                        {
                            // Native 32-bit cursors use premultiplied RGB. GDI+ GetHicon applies alpha again.
                            for (int i=0;i<n;i++)
                            {
                                int c=rgba[i],a=(int)((uint)c>>24);
                                int rgb=pass!=1 ? c&0xffffff : ((c&255)*a/255) |
                                    ((c>>8&255)*a/255)<<8 | ((c>>16&255)*a/255)<<16;
                                // Premiere also supplies opaque antialiased pixels on a dark matte, plus a 1-bit mask.
                                if (pass==2 && a>0)
                                {
                                    rgb+=((255-a)*11+127)/255*0x10101;
                                    a=255;
                                }
                                pixels[i]=rgb;
                                pixels[i+n]=rgb+(255-a)*0x10101;
                            }
                            var image=Describe(pixels,w,h);
                            if (image==Empty) continue;
                            Raster old;
                            if (map.TryGetValue(image.hash,out old) && Compare(old.name,name)<=0) continue;
                            image.kind=kind; image.name=name;
                            map[image.hash]=image;
                        }
                    }
                }
                catch (Exception) { /* A missing or unreadable local asset disables just this match. */ }
            }
        }

        static int Compare(string a,string b)
        {
            // Prefer a named static tool over its identical animation frame or numbered alias.
            int order=Rank(a)-Rank(b);
            return order!=0 ? order : String.CompareOrdinal(a,b);
        }

        static int Rank(string name)
        {
            if (name.StartsWith("CursorID-",StringComparison.Ordinal)) return 2;
            if (name.StartsWith("SelectAnimation",StringComparison.Ordinal) ||
                (name.Length>8 && name.StartsWith("TextEdit",StringComparison.Ordinal))) return 1;
            return 0;
        }

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct IconEx {
            internal int size,icon,x,y;
            internal IntPtr mask,color;
            internal ushort id;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] internal string module;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] internal string name;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetIconInfoEx(IntPtr cursor,ref IconEx info);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string path,IntPtr file,int flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr module,IntPtr id,int type,int w,int h,int flags);
        [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);
        [DllImport("gdi32.dll")] static extern bool PatBlt(IntPtr dc,int x,int y,int w,int h,uint op);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int frame,IntPtr brush,int flags);

        static Raster Read(IntPtr cursor,bool exact=false)
        {
            var info=new IconEx{size=Marshal.SizeOf(typeof(IconEx))};
            if (!GetIconInfoEx(cursor,ref info)) return Empty;
            try
            {
                bool mono=info.color==IntPtr.Zero;
                using (var source=Image.FromHbitmap(mono ? info.mask : info.color))
                {
                    int w=source.Width, h=source.Height/(mono ? 2 : 1);
                    if (w<1 || h<1 || w>256 || h>256) return Empty;
                    using (var bitmap=new Bitmap(w,h*2,PixelFormat.Format32bppRgb))
                    {
                        // Both backgrounds preserve transparency, including AND/XOR monochrome cursors.
                        using (var graphics=Graphics.FromImage(bitmap))
                        {
                            IntPtr dc=graphics.GetHdc();
                            try
                            {
                                if (!PatBlt(dc,0,0,w,h,0x00000042) || !PatBlt(dc,0,h,w,h,0x00FF0062)
                                    || !DrawIconEx(dc,0,0,cursor,w,h,0,IntPtr.Zero,3)
                                    || !DrawIconEx(dc,0,h,cursor,w,h,0,IntPtr.Zero,3)) return Empty;
                            }
                            finally { graphics.ReleaseHdc(dc); }
                        }
                        var data=bitmap.LockBits(new Rectangle(0,0,w,h*2),ImageLockMode.ReadOnly,bitmap.PixelFormat);
                        int[] pixels=new int[w*h*2];
                        try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                        finally { bitmap.UnlockBits(data); }
                        if(exact)
                        {
                            // Recovery must distinguish identical shapes with different margins or hotspots.
                            var raw=new byte[16+pixels.Length*4];
                            Buffer.BlockCopy(new[]{w,h,info.x,info.y},0,raw,0,16);
                            Buffer.BlockCopy(pixels,0,raw,16,raw.Length-16);
                            return new Raster {hash=Hash(raw)};
                        }
                        var result=Describe(pixels,w,h,true);
                        int first=PanStart(info.module);
                        if (result!=Empty) result.browser=BrowserKind(first,info.id);
                        return result;
                    }
                }
            }
            catch (Exception) { return Empty; }
            finally
            {
                if (info.color!=IntPtr.Zero) DeleteObject(info.color);
                if (info.mask!=IntPtr.Zero) DeleteObject(info.mask);
            }
        }

        static string Hash(byte[] data)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
        }
        static int Luma(int c) { return ((c&255)+(c>>8&255)*2+(c>>16&255)+2)/4; }

        static Raster Describe(int[] pixels,int w,int h,bool live=false)
        {
            int left=w, top=h, right=-1, bottom=-1, x0=w, y0=h, x1=-1, y1=-1;
            int redGreen=0, blueGreen=0, opacity=0;
            for (int i=0;i<w*h;i++)
            {
                int black=pixels[i]&=0xffffff, white=pixels[i+w*h]&=0xffffff;
                if (black==0 && white==0xffffff) continue;
                int x=i%w,y=i/w;
                left=Math.Min(left,x); right=Math.Max(right,x);
                top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                // A faint resampling fringe must not change the normalized bounding box.
                int alpha=255+Luma(black)-Luma(white);
                if (alpha<32) continue;
                int red=black>>16,green=(black>>8)&255,blue=black&255;
                redGreen+=red-green; blueGreen+=blue-green;
                opacity+=alpha;
                x0=Math.Min(x0,x); x1=Math.Max(x1,x);
                y0=Math.Min(y0,y); y1=Math.Max(y1,y);
            }
            if (right<0) return Empty;
            int width=right-left+1, height=bottom-top+1;
            byte[] data=new byte[8+width*height*8];
            data[0]=(byte)width; data[1]=(byte)height;
            for (int y=0;y<height;y++)
            {
                int src=((y+top)*w+left)*4, dst=8+y*width*8;
                Buffer.BlockCopy(pixels,src,data,dst,width*4);
                Buffer.BlockCopy(pixels,src+w*h*4,data,dst+width*4,width*4);
            }
            var image=new Raster {hash=Hash(data)};
            if (x1<0) return image;
            image.redGreen=(double)redGreen/opacity; image.blueGreen=(double)blueGreen/opacity;
            if(w==h && (live ? w>LayoutSide : w==LayoutSide || w==2*LayoutSide))
                SampleLayout(image,pixels,w,live);
            int sx=image.width=x1-x0+1,sy=image.height=y1-y0+1;
            int[] grid=image.grid=new int[2*Side*Side];
            // Area-average the bright and dark layers independently at any DPI.
            for (int y=0;y<sy;y++) for (int x=0;x<sx;x++)
            {
                int i=(y+y0)*w+x+x0, light=Luma(pixels[i]), dark=255-Luma(pixels[i+w*h]);
                if (light+dark==0) continue;
                int l=x*Side,t=y*Side,r=l+Side,b=t+Side;
                for (int row=t/sy;row*sy<b;row++) for (int col=l/sx;col*sx<r;col++)
                {
                    int area=(Math.Min((row+1)*sy,b)-Math.Max(row*sy,t))*(Math.Min((col+1)*sx,r)-Math.Max(col*sx,l));
                    int dst=2*(row*Side+col);
                    grid[dst]+=area*light; grid[dst+1]+=area*dark;
                }
            }
            for (int i=0;i<grid.Length;i++) image.mass+=grid[i]=(grid[i]+sx*sy/2)/(sx*sy);
            return image;
        }

        const int LayoutSide=32;
        // A scaled Adobe cursor keeps its canvas. Small tool modifiers can move the cropped bounds.
        static void SampleLayout(Raster image,int[] pixels,int w,bool live)
        {
            const int stride=LayoutSide*2;
            var grid=image.layout=new byte[stride*LayoutSide];
            for(int y=0;y<LayoutSide;y++)for(int x=0;x<LayoutSide;x++)
            {
                int px=(2*x+1)*w,py=(2*y+1)*w,k=y*stride+2*x;
                if(live)
                {
                    // Bilinear sampling at cell centres compensates for fractional display scaling.
                    px-=LayoutSide; py-=LayoutSide;
                    int a=px%stride,b=py%stride,q=(py/stride)*w+px/stride;
                    for(int j=0;j<2;j++,q+=w*w)
                    {
                        int top=(stride-a)*Luma(pixels[q])+a*Luma(pixels[q+1]);
                        int bottom=(stride-a)*Luma(pixels[q+w])+a*Luma(pixels[q+w+1]);
                        int v=((stride-b)*top+b*bottom)/(stride*stride);
                        grid[k+j]=(byte)(j==0?v:255-v);
                    }
                    continue;
                }
                int i=(py/stride)*w+px/stride;
                grid[k]=(byte)Luma(pixels[i]);
                grid[k+1]=(byte)(255-Luma(pixels[i+w*w]));
            }
            if(!live && w==LayoutSide)
            {
                // Approximate the soft edge of a resampled 1x asset, preserving the transparent margin.
                var src=(byte[])grid.Clone();
                for(int y=1;y<LayoutSide-1;y++)for(int i=y*stride+2;i<(y+1)*stride-2;i++)
                    grid[i]=(byte)((6*src[i]+src[i-2]+src[i+2]+src[i-stride]+src[i+stride])/10);
            }
            foreach(int v in grid)image.energy+=v*v;
        }

        // Ripple and standard trims can differ mainly in their red or yellow centre.
        static double ColorDistance(Raster a,Raster b)
        {
            double r=a.redGreen-b.redGreen, blue=a.blueGreen-b.blueGreen;
            return r*r+blue*blue;
        }

        static bool ConfirmsLayout(Dictionary<string,Raster> map,Raster image,string guess)
        {
            if(image.layout==null || image.energy==0)return false;
            double best=1,other=1;
            foreach(var target in map.Values)
            {
                if(target.layout==null)continue;
                int total=image.energy+target.energy, error=0;
                // At 12.5% error a template can neither win nor disqualify a 10% match.
                for(int i=0;i<image.layout.Length && error*8<total;i++)
                {
                    int delta=image.layout[i]-target.layout[i];
                    error+=delta*delta;
                }
                double distance=(double)error/total+ColorDistance(target,image);
                if(target.kind==guess)best=Math.Min(best,distance);
                else other=Math.Min(other,distance);
            }
            return best<.10 && best*1.20<other;
        }

        // DVA panel dividers can be supplied by the UI itself, outside the installed tool images.
        static string Splitter(Raster image)
        {
            int small=Math.Min(image.width,image.height);
            if(image.grid==null || small<14 || 4*small<3*Math.Max(image.width,image.height))return null;
            int verticalRails=0,horizontalRails=0,corners=0,row=0,column=0;
            for(int y=0;y<Side;y++)for(int x=0;x<Side;x++)
            {
                int u=Math.Min(x,Side-1-x),v=Math.Min(y,Side-1-y),i=(y*Side+x)*2;
                int a=image.grid[i]+image.grid[i+1];
                // In the outer three rows/columns, the parallel rails flank a narrow gap.
                if(v<3 && u>=5)verticalRails+=u==7?-a:a;
                if(u<3 && v>=5)horizontalRails+=v==7?-a:a;
                if(v<3 && u<5 || u<3 && v<5)corners+=a;
                if(v==7)row+=a;
                if(u==7)column+=a;
            }
            if(corners>1150)return null;
            if(verticalRails-horizontalRails>1050 && row>6000)return "aeResizeHorizontal";
            if(horizontalRails-verticalRails>1050 && column>6000)return "aeResizeVertical";
            return null;
        }

        static string MatchImage(Dictionary<string,Raster> map,Raster image)
        {
            Raster exact;
            if (map.TryGetValue(image.hash,out exact)) {image.name=exact.name;return exact.kind;}
            if (image.mass==0) return null;
            string result=null;
            double first=1,second=1;
            foreach (var target in map.Values)
            {
                int a=image.width*target.height, b=image.height*target.width;
                if (target.mass==0 || Math.Min(a,b)<.8*Math.Max(a,b) || ColorDistance(target,image)>.25*.25) continue;
                int total=image.mass+target.mass;
                if (Math.Abs(image.mass-target.mass)>.23*total) continue;
                int delta=0,limit=(int)(.30*total);
                for (int i=0;i<image.grid.Length && delta<=limit;i++) delta+=Math.Abs(image.grid[i]-target.grid[i]);
                if(delta>limit)continue;
                double distance=(double)delta/total+.3*Math.Abs(a-b)/Math.Max(a,b);
                if (distance<first)
                {
                    if (target.kind!=result) second=first;
                    first=distance; result=target.kind; image.name=target.name;
                }
                else if (target.kind!=result && distance<second) second=distance;
            }
            if(first<.20 && first*1.25+.008<second)return result;
            // Use an independent match on the uncropped canvas only to confirm a close candidate.
            return first<.30 && ConfirmsLayout(map,image,result) ? result : null;
        }

        static Raster LayoutSample(int w,int left,int color)
        {
            int[] pixels=new int[w*w*2];
            for(int y=0;y<w;y++)for(int x=0;x<w;x++)
            {
                int i=y*w+x, u=x*LayoutSide/w-left, v=y*LayoutSide/w-6;
                if(u>=0 && u<10 && v>=0 && v<10)
                    pixels[i]=pixels[i+w*w]=u==4 && v==5 && left>10 ? 0x484848 : color;
                else pixels[i+w*w]=0xffffff;
            }
            return Describe(pixels,w,w,w>LayoutSide);
        }

        internal static void SelfTest()
        {
            foreach(var pair in new[]{new[]{50116,50112,50127},new[]{50216,50212,50227},
                                      new[]{60767,60762,60778},new[]{34066,34062,34077}})
                if(BrowserKind(pair[0],pair[1])!="col-resize" || BrowserKind(pair[0],pair[2])!="row-resize" ||
                    BrowserKind(pair[0],pair[1]+1)!=null || BrowserKind(pair[0],pair[2]-1)!="pan")
                    throw new InvalidOperationException("Chromium divider resources");
            foreach(bool horizontal in new[]{true,false})
            {
                var divider=new Raster { width=16,height=16,grid=new int[2*Side*Side] };
                for(int y=0;y<Side;y++)for(int x=0;x<Side;x++)
                    if(x==5 || x==10 || y==7 || y==8)
                        divider.grid[2*(horizontal?y*Side+x:x*Side+y)]=255;
                if(Splitter(divider)!=(horizontal?"aeResizeHorizontal":"aeResizeVertical"))
                    throw new InvalidOperationException("Adobe divider axis");
            }
            if(Splitter(LayoutSample(32,4,0x404040))!=null)
                throw new InvalidOperationException("False panel divider");
            // Similar cropped shapes. Only the full layout distinguishes them after scaling.
            var head=LayoutSample(32,4,0x404040);
            var tail=LayoutSample(32,16,0x404040);
            head.kind="prIn"; tail.kind="prOut";
            var map=new Dictionary<string,Raster>{{head.hash,head},{tail.hash,tail}};
            var scaled=LayoutSample(48,4,0x404040);
            if(MatchImage(map,scaled)!=head.kind || ConfirmsLayout(map,scaled,tail.kind) ||
               MatchImage(map,LayoutSample(48,4,0xff0000))!=null)
                throw new InvalidOperationException("Adobe scaled cursor layout or colour");
            var catalog=new AdobeCatalog(false);
            var index=ReadFingerprints();
            var portable=new AdobeCatalog(false){aeNames=index};
            var sample=(IntPtr)1;
            if(index.Count<2300)throw new InvalidOperationException("Incomplete AE fingerprint index");
            foreach(var pair in index)
            {
                string expected=AdobeTools.Kind("ae",pair.Value);
                portable.cache[sample]=new Raster {hash=pair.Key};
                if(!Valid(expected,pair.Key) || portable.Identify("ae",sample)!=expected || portable.localPid!=-1 ||
                    portable.HorizontalHandle(sample)!=(pair.Value=="ResizeHorizontal" || pair.Value=="ScaleHorizontal"))
                    throw new InvalidOperationException("Portable AE match "+pair.Value);
            }
            string builtIn=portable.Fingerprint(sample);
            portable.SetBindings(new Dictionary<string,string>{{"aePen",builtIn}});
            if(portable.Identify("ae",sample)!="aePen" || portable.Identify("pr",sample)!=null)
                throw new InvalidOperationException("Portable AE binding precedence");
            using (var bitmap=new Bitmap(32,32))
            {
                using (var g=Graphics.FromImage(bitmap)) g.FillEllipse(Brushes.Red,3,7,9,10);
                IntPtr icon=bitmap.GetHicon();
                try
                {
                    string hash=catalog.Fingerprint(icon);
                    if (!Valid("aeZoomIn",hash) || Valid("aeBad",hash) || Valid("prIn",hash+"x")
                        || catalog.Visible(IntPtr.Zero) || !catalog.Visible(icon) || catalog.BrowserCursor(icon)!=null
                        || catalog.Fingerprint(IntPtr.Zero)!="" || catalog.Identify("pr",icon)!=null)
                        throw new InvalidOperationException("Adobe fingerprint");
                    catalog.SetBindings(new Dictionary<string,string> { {"prIn",hash}, {"aePen",hash} });
                    if (catalog.Identify("pr",icon)!="prIn" || catalog.Identify("ae",icon)!="aePen"
                        || catalog.Identify("other",icon)!=null) throw new InvalidOperationException("Adobe binding");
                    catalog.SetBindings(null);
                    if (catalog.Identify("pr",icon)!=null) throw new InvalidOperationException("Adobe unbind");
                    catalog.ready=true;
                    foreach(var name in new[]{"ResizeHorizontal","ScaleHorizontal","SplitterHorizontal","SplitterHorizontalBig"})
                    {
                        catalog.cache.Clear();
                        catalog.tools[0][hash]=new Raster {kind="aeResizeHorizontal",name=name};
                        var hover=new Input();
                        if(Engine.CustomCursor(catalog,"ae",icon,new Settings(),ref hover)!="aeResizeHorizontal" ||
                            hover.timelineDrag==name.StartsWith("Splitter",StringComparison.Ordinal))
                            throw new InvalidOperationException("AE marker versus panel divider");
                    }
                    catalog.cache.Clear();
                    catalog.tools[1][hash]=new Raster {kind="prSelect",name="UIFOverlay"};
                    var drop=new Input {left=true};
                    if(Engine.CustomCursor(catalog,"pr",icon,new Settings(),ref drop)!="dot" || drop.prResource!="UIFOverlay")
                        throw new InvalidOperationException("Premiere overlay identity");
                    catalog.SetBindings(new Dictionary<string,string>{{"prFist",hash}});
                    if(Engine.CustomCursor(catalog,"pr",icon,new Settings(),ref drop)!="prFist" || drop.prResource!=null)
                        throw new InvalidOperationException("Manual tool overrides Premiere drag detection");
                    catalog.SetBindings(null);
                    catalog.browserImages[hash]="divider";
                    if(catalog.BrowserCursor(icon)!=null)throw new InvalidOperationException("Unconfirmed divider");
                    var input=new Input {angle=Math.PI/4};
                    foreach(bool row in new[]{false,true})
                    {
                        catalog.cache.Clear();
                        catalog.browserImages[ExactCursor(icon)]=row?"row-resize":"col-resize";
                        if(Engine.CustomCursor(catalog,null,icon,new Settings(),ref input)!="resize" ||
                            input.angle!=(row?Math.PI/2:0) || input.panCursor)
                            throw new InvalidOperationException("Copied divider axis");
                    }
                }
                finally { DestroyIcon(icon); }
            }
        }
    }
}
