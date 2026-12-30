using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Hypr
{
    // A render-only sample. Keep the trail relative to the hotspot and omit the picked screen color.
    internal sealed class CursorHistory
    {
        internal sealed class Frame
        {
            internal string label;
            internal double time,dx,dy;
            internal Motion pose;
            internal Settings style;
            internal Wave.Ripple[] rings;
        }

        const int Capacity=601;
        readonly Queue<Frame> frames=new Queue<Frame>(Capacity);
        double next,previousTime;
        XY previous;
        internal void Expire(double now)
        {
            lock(frames)
                while(frames.Count>0 && now-frames.Peek().time>10000)frames.Dequeue();
        }
        internal Frame[] Read() { lock(frames)return frames.ToArray(); }

        internal void Sample(string kind,Motion m,Settings s,double now,double scale,XY point,Wave.Ripple[] rings)
        {
            if(now<next-.001)return;
            next=Math.Max(next+1000.0/60,now+1000.0/120);
            var pose=new Motion {
                b=m.b.Snapshot(),springValues=m.springValues.Snapshot(),actions=m.actions.Snapshot(),
                web=m.web.Snapshot(),volume=m.volume,cues=m.cues,handoff=m.handoff,toolDrag=m.toolDrag,scrub=m.scrub,rush=m.rush,
                relaxed=m.relaxed,faded=m.faded,deep=m.deep,wakeAt=m.wakeAt,wakeX=m.wakeX,wakeY=m.wakeY,
                ringAt=m.ringAt,ringSize=m.ringSize,ringPower=m.ringPower,ringSweep=m.ringSweep,
                recoilX=m.recoilX,recoilY=m.recoilY
            };
            for(int i=0;i<pose.trail.Length;i++)
            {
                pose.trail[i].x=m.trail[i].x-m.point.x;
                pose.trail[i].y=m.trail[i].y-m.point.y;
            }
            var style=s.Copy();
            style.profiles=null; style.muted=null; style.bindings=null; style.excluded=null;
            string label=m.web.action!=WebAction.None ? "web · "+m.web.action :
                m.actions.gesture!=EditGesture.None ? m.actions.gesture.ToString() :
                m.cues.label!=null?(m.cues.label.Length==2?"keyboardLanguage":"capsLock"):
                m.cues.direction!=0?(m.cues.direction<0?"back":"forward"):
                m.cues.system.active?"system"+m.cues.system.kind:
                m.actions.link>.5 && kind=="prCursorID-5"?"systemLink":
                m.volume.presenting?"volume":m.actions.duplicate>.05?"ctrlDrag":kind;
            var frame=new Frame { time=now,label=label,pose=pose,style=style };
            if(previousTime>0 && now-previousTime<100)
            {
                frame.dx=Math.Round((point.x-previous.x)/scale);
                frame.dy=Math.Round((point.y-previous.y)/scale);
            }
            previous=point;previousTime=now;
            for(int i=0;i<rings.Length;i++)
            {
                if(rings[i]==null || rings[i].color==null)continue;
                if(frame.rings==null)frame.rings=new Wave.Ripple[rings.Length];
                var copy=frame.rings[i]=rings[i].Snapshot(point);
                copy.point.x=(int)Math.Round(copy.point.x/scale);
                copy.point.y=(int)Math.Round(copy.point.y/scale);
                copy.scale=1;
            }
            Expire(now);
            lock(frames)
            {
                if(frames.Count>=Capacity)frames.Dequeue();
                frames.Enqueue(frame);
            }
        }

        static Bitmap Tile(int size) { return new Bitmap(size,size,PixelFormat.Format32bppPArgb); }

        // Do the expensive rasterization only on request, off the live pointer thread.
        internal static byte[] Page(Frame[] samples,bool russian)
        {
            var json=new JavaScriptSerializer();
            var english=russian?null:json.Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(Program.Resource("english")));
            var data=new StringBuilder();
            var painter=new Renderer();
            const int scale=3;
            using(var wave=Tile(76*scale))
            using(var png=new MemoryStream())
            {
                foreach(var f in samples)
                {
                    int extent=Math.Max(44,(int)Math.Ceiling(4.8*f.style.size));
                    using(var image=Tile(2*extent*scale))
                    using(var pointer=f.rings==null?null:Tile(image.Width))
                    {
                        var cursor=pointer??image;
                        var pixels=cursor.LockBits(new Rectangle(0,0,image.Width,image.Height),ImageLockMode.WriteOnly,image.PixelFormat);
                        try { painter.Draw(pixels.Scan0,image.Width,image.Height,pixels.Stride,scale,f.pose,f.style,f.time); }
                        finally { cursor.UnlockBits(pixels); }
                        if(f.rings!=null)
                        using(var g=Graphics.FromImage(image))
                        {
                            var waves=new Wave.Ripple[f.rings.Length];
                            for(int i=0;i<waves.Length;i++)
                            {
                                if(f.rings[i]==null)continue;
                                var w=waves[i]=f.rings[i].Snapshot(new XY());
                                w.point.x*=scale; w.point.y*=scale; w.scale=scale;
                            }
                            foreach(var w in waves)
                            {
                                if(w==null)continue;
                                using(var clear=Graphics.FromImage(wave))clear.Clear(Color.Transparent);
                                var tile=wave.LockBits(new Rectangle(0,0,wave.Width,wave.Height),ImageLockMode.ReadWrite,wave.PixelFormat);
                                try
                                {
                                    if(w.penBorder==null) Wave.Draw(tile.Scan0,wave.Width,tile.Stride,w,waves,f.time);
                                    else Wave.Pen(tile.Scan0,wave.Width,tile.Stride,scale,f.time-w.start,w.diameter,w.color,w.penBorder,f.style.edge);
                                }
                                finally { wave.UnlockBits(tile); }
                                g.DrawImageUnscaled(wave,w.point.x+(extent-38)*scale,w.point.y+(extent-38)*scale);
                            }
                            g.DrawImageUnscaled(pointer,0,0);
                        }
                        png.SetLength(0);
                        image.Save(png,ImageFormat.Png);
                        if(data.Length>0)data.Append(',');
                        string label=f.label;
                        string[] tool;
                        if(AdobeTools.tools.TryGetValue(label,out tool))
                        {
                            string name=tool[1];
                            if(english!=null && english.ContainsKey(name))name=english[name];
                            label=(label.StartsWith("ae")?"AE · ":"Pr · ")+name;
                        }
                        data.Append(json.Serialize(new object[]{(int)Math.Round(f.time-samples[0].time),
                            label,f.dx,f.dy,extent*2,Convert.ToBase64String(png.GetBuffer(),0,(int)png.Length)}));
                    }
                }
            }
            string html=Encoding.UTF8.GetString(Program.Resource("replay"));
            return Encoding.UTF8.GetBytes(html.Replace("__LOCALE__",russian?"ru":"en")
                .Replace("__FRAMES__",data.ToString().Replace("<","\\u003c")));
        }
    }
}
