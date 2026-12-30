using System;

namespace Hypr
{
    internal static class VolumeTests
    {
        static void Check(bool ok,string why)
        {
            if(!ok)throw new InvalidOperationException("Volume: "+why);
        }

        internal static void Run()
        {
            using(var monitor=new VolumeMonitor())
            {
                Func<int,bool> up=key=>key==175,mute=key=>key==173;
                Check(monitor.MediaKeys(up,0).changed && !monitor.MediaKeys(up,50).changed && monitor.MediaKeys(up,80).held &&
                    monitor.MediaKeys(up,300).changed,"held media key");
                Check(monitor.MediaKeys(mute,320).muted && !monitor.MediaKeys(mute,990).changed,"mute is edge-triggered");
                Check(!monitor.MediaKeys(key=>false,1000).changed,"idle fallback");
            }
            var s=new Settings { diskOn=false };
            var renderer=new Renderer();
            foreach(int hz in new[]{60,144,240})
            {
                var model=new Interactions();
                model.Reset(new XY(),1,0);
                var m=model.motion;
                var f=new Input{kind="dot"};
                double dt=1.0/hz;
                for(int i=0;i<2*hz;i++)
                {
                    double now=i*1000*dt;
                    f.volume=new VolumeChange{changed=i==0 || i==hz/3 || i==hz/2 || i==hz,level=i<hz/3?.23:.87,muted=i>=hz};
                    double size=m.volume.inner;
                    model.Step(f,s,now,dt,1);
                    if(i==1)Check(m.volume.inner>0 && m.volume.outer==0,"stagger");
                    if(i==hz/3)Check(Math.Abs(size-m.volume.inner)<.05,"repeat preserves the first wave");
                    if(i==hz/2 || i==hz+hz/4)
                    {
                        byte[] image=Tests.Raster(renderer,m,s,now);
                        Check(image[4*(40*80+40)+3]==255 && image[4*(40*80+55)+3]>120,"hotspot and first crest");
                        Check(i<hz?m.volume.level>.8 && m.volume.mute==0:m.volume.mute>.98,"level or mute");
                    }
                }
                Check(!m.volume.active,"last animation frame");
                f.volume=new VolumeChange{changed=true,level=.37};
                s.reduced=true;
                model.Step(f,s,2010,dt,1);
                Check(!m.volume.active,"reduced motion");
                s.reduced=false;s.volumeOn=false;
                model.Step(f,s,2020,dt,1);
                Check(!m.volume.active,"switch off");
                s.volumeOn=true;
                f.kind="link";
                model.Step(f,s,2030,dt,1);
                Check(m.volume.active,"link");
                f.wheel=120;
                model.Step(f,s,2040,dt,1);
                Check(!m.volume.presenting,"scroll takes priority");
                foreach(var next in new[]{
                    new Input{kind="dot",wheel=120},new Input{kind="text",chars=s.typingThreshold},
                    new Input{kind="dot",shortcut="copy"},new Input{kind="text",shortcut="paste"},
                    new Input{kind="dot",gesture=EditGesture.SelectAll},new Input{kind="dot",gesture=EditGesture.Find},
                    new Input{kind="dot",taps=1}})
                {
                    model.Reset(new XY(),1,0);
                    var plain=new Input {kind=next.kind};
                    for(int i=0;i<hz/4;i++)
                    {
                        plain.volume=new VolumeChange{changed=i==0,level=.8,muted=next.wheel!=0};
                        model.Step(plain,s,i*dt*1000,dt,1);
                    }
                    double before=m.volume.inner,outer=m.volume.outer;
                    model.Step(next,s,250,dt,1);
                    Check(!m.volume.presenting && m.volume.inner>.90 && m.volume.inner<before &&
                        m.volume.outer/outer<m.volume.inner/before,"handoff retracts the outer crest first");
                    for(int i=1;i<=hz/8;i++)
                    {
                        double last=m.volume.inner;
                        model.Step(plain,s,250+i*dt*1000,dt,1);
                        Check(m.volume.inner<=last && m.volume.outer>=0,"one-frame interruption cannot restart the waves");
                        if(i==hz/20)Check(m.volume.inner>.55 && m.volume.outer>.48,"the fold stays legible at 50 ms");
                        if(i==hz/10)Check(m.volume.active,"the fold must not snap off before 100 ms");
                    }
                    Check(!m.volume.active,"handoff settles in about 125 ms");
                }
                var sustained=new VolumeMotion();
                for(int i=0;i<4*hz;i++)
                {
                    double ms=i*dt*1000;
                    var notch=new VolumeChange{changed=i==0 || i==hz*2/3 || i==hz*4/3 || i==hz*5/2,
                        held=ms>=1300 && ms<2800,level=ms<2500?.52:.7};
                    sustained.Step(new Input{volume=notch},s,ms,dt,"dot",false);
                    if(ms>300 && ms<3500)Check(sustained.inner>.98 && sustained.outer>.98,
                        "slow taps, a long auto-repeat delay and release keep both crests up");
                }
                Check(!sustained.active,"steady hold ends after key-up");
                var v=new VolumeMotion();
                f=new Input{kind="dot",volume=new VolumeChange{changed=true,level=.9}};
                for(int i=0;i<hz/4;i++)v.Step(f,s,i*dt*1000,dt,f.kind,false);
                v.Step(f,s,250,dt,f.kind,true);
                f.volume.level=.1;
                v.Step(f,s,250+dt*1000,dt,f.kind,false);
                Check(v.presenting && v.inner>.5 && v.outer>0 && v.level>.5,"a fresh notch reverses the fold in place");
                s.reduced=true;
                v.Step(f,s,300,dt,f.kind,false);
                Check(!v.active,"reduced motion stops an active wave immediately");
                s.reduced=false;
            }
            var wave=new VolumeMotion();
            var sample=new Input {kind="dot",volume=new VolumeChange{changed=true,level=.8}};
            wave.Step(sample,s,0,.005,sample.kind,false);
            sample.volume.muted=true;
            wave.Step(sample,s,1010,.005,sample.kind,false);
            Check(wave.outer==0 && wave.mute==1,"a new notch after release restarts the stagger");
        }
    }
}
