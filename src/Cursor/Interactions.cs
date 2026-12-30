using System;

namespace Hypr
{
    internal sealed class Interactions
    {
        internal readonly Motion motion=new Motion();
        internal string kind;
        internal bool pan;
        internal XY origin;
        internal double sx,sy;
        int typed;
        double resumeUntil;
        bool held, tracking, autoScroll, panDismissed, dragging, grabbing;
        bool pulling,projectDrag,copyCandidate,displaced;
        double dropGrace;
        XY previous, pressPoint, wheelPoint;
        double rest, thresholdAt, lastTyped, scrollEnd, effectEnd, editEnd, pressedAt, lastWheel, burst, rushSpeed;
        string scroll, effect, press;

        internal void Reset(XY p,double scale,double now)
        {
            motion.Reset(p.x/scale,p.y/scale);
            previous=p;
            CancelTyping();
            held=tracking=autoScroll=panDismissed=pan=dragging=grabbing=false;
            pulling=projectDrag=copyCandidate=displaced=false;
            dropGrace=0;
            scroll=kind=effect=press=null;
            sx=sy=editEnd=burst=rushSpeed=0;
            rest=now;
        }

        void CancelTyping()
        {
            typed=0; resumeUntil=0;
        }

        internal bool IsTyping(Settings s,double now)
        {
            return s.enabled && s.context && (now<resumeUntil || typed>0 && now-lastTyped<s.typingDelay);
        }

        string HeldKind(Input f,Settings s,double now,double scale)
        {
            double x=(f.p.x-pressPoint.x)/scale, y=(f.p.y-pressPoint.y)/scale;
            bool displaced=x*x+y*y>=16;
            if (!s.longPressOn || displaced || f.ctrl && s.ctrlDragOn || (press!="dot" && press!="link")) press=null;
            else if (now-pressedAt>=420)
            {
                motion.longLink=press=="link";
                return "longPress";
            }
            return f.kind;
        }

        void Drag(Input f,Settings s,double scale)
        {
            if((f.taps&1)!=0)
            {
                pulling=f.kind=="dot" || f.kind=="link" || f.kind=="move" || f.kind=="grab" ||
                    f.kind=="grabbing" || f.kind=="resize" || f.kind=="slider" || f.kind=="aeHand" || f.kind=="prHand";
                motion.dragX=motion.dragY=0;
            }
            if (!s.enabled || s.reduced || f.escape || f.middle || (f.taps&6)!=0 || f.wheel!=0)
                pulling=false;
            pulling &= s.releaseOn;
            if (!pulling) motion.dragX=motion.dragY=0;
            else
            {
                double x=(f.p.x-pressPoint.x)/scale,y=(f.p.y-pressPoint.y)/scale;
                double d=x*x+y*y;
                if(d>16)
                {
                    // A double angle describes an axis without snapping at a direction reversal.
                    double amplitude=Math.Min(1,(Math.Sqrt(d)-4)/24)/d;
                    motion.dragX=amplitude*(x*x-y*y); motion.dragY=amplitude*2*x*y;
                }
                else motion.dragX=motion.dragY=0;
            }
        }

        void PremiereDrop(ref Input f,bool enabled,double now)
        {
            bool held=enabled && f.left && !f.escape && !f.middle;
            if(!held || (f.taps&1)!=0)
            {
                projectDrag=false;
                dropGrace=0;
            }
            if(!enabled || f.prResource==null)return;
            bool blocked=f.kind=="prFistNo",add=f.prResource=="FistAdd";
            if(!held)
            {
                // Premiere can keep reporting the drop cursor for a few frames after release.
                if(blocked || add)f.kind="dot";
                return;
            }
            if(blocked)
            {
                projectDrag=true;
                // The track boundary can report FistNo for up to 94 ms inside a valid drop.
                if(dropGrace<0)dropGrace=now+110;
                f.kind=now<dropGrace?"prCursorID-5":"forbidden";
            }
            else if(add || projectDrag && f.prResource=="UIFOverlay")
            {
                projectDrag=true;
                dropGrace=-1;
                f.kind="prCursorID-5";
            }
            else
            {
                projectDrag=false;
                dropGrace=0;
            }
        }

        internal bool Step(Input f,Settings s,double now,double dt,double scale)
        {
            bool context=s.enabled && s.context;
            if(f.kind=="dropLink")
            {
                f.dropLink=f.left && s.linkDragOn;
                f.kind=f.dropLink?"prCursorID-5":"dot";
            }
            if(projectDrag || f.prResource!=null)PremiereDrop(ref f,context && s.prOn,now);
            // Only a native Zoom tool gets the lens. Wheel gestures arrive separately in f.zoom.
            if(Motion.Zoom(f.kind))f.kind=f.kind=="aeZoomIn"?"aeLensIn":f.kind=="aeZoomOut"?"aeLensOut":
                f.kind=="prZoomIn"?"prLensIn":"prLensOut";
            if(f.shortcut=="cut" && (s.reduced || f.middle || f.taps!=0 ||
                s.hotkeyOn && s.hotkeyMods==2 && s.hotkeyKey==88))f.shortcut=null;
            if(f.gesture==EditGesture.Save && (f.kind!="dot" || kind=="typing" || f.cancelTyping || f.wheel!=0 || f.taps!=0))
                f.gesture=EditGesture.None;
            if(f.gesture>=EditGesture.SelectAll && f.kind!="dot" && f.kind!="text" && f.kind!="link")
                f.gesture=EditGesture.None;
            bool command=context && !s.reduced && !f.left && !f.middle && ActionMotion.Enabled(f.gesture,s);
            if (!context || !(s.aeOn || s.prOn) || f.cancelTyping || f.taps!=0) motion.undoUntil=0;
            else if (f.undo) motion.undoUntil=now+400;
            bool sleepAllowed=context && s.sleepOn;
            if(f.snipping)f.systemCue=SystemCue.Snip;
            bool system=f.snipping || f.kind=="busy" || f.kind=="working";
            bool moved=f.p.x!=previous.x || f.p.y!=previous.y;
            bool edit=f.chars>0 || f.editing;
            bool webBusy=f.browser && s.browserLoadOn && system;
            if(webBusy) { f.kind="dot"; system=false; }
            if(f.kind=="forbidden")system=true;
            bool handPan=context && f.middle && (s.aeOn && f.kind=="aeHand" || s.prOn && f.kind=="prHand") && !f.panCursor;
            if(handPan){tracking=autoScroll=false;effect=scroll=null;}
            // A browser can keep its pan cursor for a few frames after cancellation.
            bool stopPan=tracking && autoScroll && (f.taps!=0 || f.escape);
            bool panInput=f.panCursor || f.middle && f.kind!="grab" && f.kind!="grabbing" && !Motion.Adobe(f.kind);
            panDismissed=f.panCursor && (panDismissed || stopPan);
            bool action=f.taps!=0 || f.wheel!=0 || edit || f.shortcut!=null || f.left || f.middle || f.panCursor ||
                f.web!=WebAction.None || webBusy || command || f.systemCue!=SystemCue.None || f.volume.changed || f.navigation!=0 || f.caps!=0 || f.language!=null;
            if (!sleepAllowed || system || action) motion.wakeAt=-1e9;
            else if (kind=="sleep" && moved && s.wakeOn && !s.reduced)
                motion.Wake((f.p.x-previous.x)/scale,(f.p.y-previous.y)/scale,now);
            // GetLastInputInfo also changes on zero-distance mouse reports.
            if (moved || action) rest=now;
            if (moved && !IsTyping(s,now)) editEnd=0;
            if (edit)
            {
                // Discard the previous wheel burst and any residual deltas while editing in place.
                if (scroll!=null || pan) motion.b.velocity.scrollX=motion.b.velocity.scrollY=0;
                scroll=effect=null; tracking=false; sx=sy=0;
                editEnd=now+180;
            }
            if (f.cancelTyping || f.navigation!=0 || f.taps!=0 || f.left || f.middle) CancelTyping();
            if ((f.navigation!=0 || f.zoom!=null) && !edit) editEnd=0;
            bool webCommand=f.browser && (f.web==WebAction.Open || f.web==WebAction.Close ||
                f.web==WebAction.Next || f.web==WebAction.Previous || BrowserMotion.IsZoom(f.web)) &&
                BrowserInput.Enabled(f.web,s);
            if(command || webCommand)
            {
                CancelTyping();
                scroll=effect=null;
                editEnd=0;
            }
            if (now-lastTyped>=s.typingDelay) typed=0;
            if (now>=effectEnd) effect=null;
            if (now>=scrollEnd) scroll=null;
            bool zooming=scroll!=null && scroll!="scrollX" && scroll!="scrollY";
            if (scroll!=null && f.wheel==0 && !zooming && moved)
            {
                double dx=(f.p.x-wheelPoint.x)/scale, dy=(f.p.y-wheelPoint.y)/scale;
                // Allow more travel along the wheel axis than across it.
                if (scroll=="scrollY" ? 4*dx*dx+dy*dy>=144 : dx*dx+4*dy*dy>=144)
                {
                    scroll=null;
                    burst=0;
                    var v=motion.b.velocity;
                    if (v.scrollX*motion.b.value.scrollX>0) v.scrollX=0;
                    if (v.scrollY*motion.b.value.scrollY>0) v.scrollY=0;
                }
            }
            if (f.editing && typed>=s.typingThreshold) lastTyped=now;
            if ((f.taps&1)!=0)
            {
                if (!s.reduced) motion.Press(now);
                dragging=f.kind=="move";
                copyCandidate=f.kind=="dot" || f.kind=="link";
                displaced=false;
                press=f.kind; pressPoint=f.p; pressedAt=now;
                scroll=effect=null;
                tracking=false;
            }
            Drag(f,s,scale);
            if(!f.left || f.escape || f.middle || f.wheel!=0 || (f.kind!="dot" && f.kind!="link" && f.kind!="prCursorID-5"))copyCandidate=false;
            if(copyCandidate && !displaced)
            {
                double dx=f.p.x-pressPoint.x,dy=f.p.y-pressPoint.y;
                displaced=dx*dx+dy*dy>=16*scale*scale;
            }
            XY last=previous;
            previous=f.p;
            if (!f.left || press!=f.kind || f.middle || (f.taps&6)!=0 || edit || f.wheel!=0 || f.escape || f.shortcut!=null)
                press=null;
            if (!f.left)
            {
                if (!s.reduced && (held || (f.taps&1)!=0)) motion.Release(s,now);
                dragging=grabbing=pulling=false;
                motion.dragX=motion.dragY=0;
            }
            held=f.left;
            if (f.left && f.kind=="move") dragging=true;
            if (f.left && (f.kind=="grab" || f.kind=="grabbing")) grabbing=true;
            if (f.kind=="prCursorID-5" || f.kind=="aeLayerMove") dragging=grabbing=false;
            if (!context || system)
            {
                CancelTyping(); tracking=dragging=grabbing=false; effect=scroll=press=null;
                sx=sy=editEnd=0;
            }
            else if (!f.left && !handPan)
            {
                if (f.shortcut!=null || ((f.taps&4)!=0 && !stopPan))
                {
                    bool middle=(f.taps&4)!=0;
                    effect=middle?"middle":f.shortcut;
                    bool brief=(f.kind=="text" || motion.b.clipboard) && Motion.Clipboard(effect)
                        || effect=="paste" && (motion.actions.HasSelection(now) ||
                            motion.b.goal.typing>0 && motion.b.value.typing>=.8);
                    effectEnd=now+(middle?Math.Max(410,s.duration*.85+70):effect=="copy" || effect=="cut"?610:brief?390:Math.Max(1120,s.duration+480));
                    if (effect!=null && motion.b.effect==effect) motion.Replay();
                    if (middle) { origin=f.p; tracking=true; autoScroll=false; }
                    editEnd=0;
                    scroll=null; CancelTyping();
                }
                if (f.panCursor && !tracking && !panDismissed)
                {
                    // The browser can confirm autoscroll after the button was released.
                    if (effect!="middle") origin=f.p;
                    tracking=autoScroll=true;
                    scroll=effect=null; CancelTyping();
                }
                if (f.chars>0)
                {
                    effect=null;
                    if (typed==0 && now<resumeUntil)
                    {
                        typed=s.typingThreshold;
                        thresholdAt=now-s.typingStartDelay;
                    }
                    else if (typed<s.typingThreshold && typed+f.chars>=s.typingThreshold) thresholdAt=now;
                    typed+=f.chars; lastTyped=now;
                }
                // The wheel still reaches the app. Keep the pan origin even on the first frame of a drag.
                if (f.wheel!=0 && !(tracking && panInput) && !edit && now>=editEnd && f.shortcut==null)
                {
                    // Integrate fractions of a Windows wheel detent, including high-resolution trackpads.
                    string axis=f.zoom??(f.horizontal?"scrollX":"scrollY");
                    // Speed survives a reversal. Direction belongs to the centreline and gradient.
                    double gap=now-lastWheel;
                    double carry=Math.Min(1,Math.Max(0,(210-gap)/90));
                    burst=f.fastScroll?3:Math.Min(3,burst*Math.Exp(-gap/145)*carry*carry*(3-2*carry)+Math.Abs((double)f.wheel)/120);
                    lastWheel=now;
                    wheelPoint=f.p;
                    sx=f.zoom==null && f.horizontal?Math.Sign(f.wheel):0;
                    sy=f.zoom==null && !f.horizontal?Math.Sign(f.wheel):0;
                    scroll=axis;
                    scrollEnd=now+(f.zoom==null?400:Motion.ZoomHold);
                    tracking=false; effect=null; CancelTyping();
                    if (!s.reduced && f.zoom!=null) motion.ZoomPulse(f.wheel);
                }
            }
            if (!(f.middle || f.panCursor) || f.escape || (f.taps&3)!=0 || stopPan)
            {
                if (f.escape) effect=null;
                tracking=false;
            }
            pan=false;
            kind=f.kind;
            if (!context || (kind=="busy" && !s.busyOn) || (kind=="working" && !s.workingOn)) kind="dot";
            else if (tracking)
            {
                double x=(f.p.x-origin.x)/scale, y=(f.p.y-origin.y)/scale, d=Math.Sqrt(x*x+y*y);
                pan=d>9 && panInput;
                autoScroll|=f.panCursor || pan;
                if (autoScroll) effect=null;
                if (pan)
                {
                    double power=.72+.5*Math.Min(1,Math.Pow(d-9,1.4)*1.12/930);
                    sx=x/d*power; sy=y/d*power;
                    kind=Math.Abs(x)>Math.Abs(y)?"scrollX":"scrollY";
                }
                else if (autoScroll) kind="pan";
                else if (effect!=null) kind=effect;
            }
            else if (grabbing) kind="grabbing";
            else if (dragging) kind="hold";
            else if (press!=null) kind=HeldKind(f,s,now,scale);
            else if (scroll!=null) kind=scroll;
            else if (effect!=null) kind=effect;
            else if (typed>=s.typingThreshold && now-thresholdAt>=s.typingStartDelay)
            {
                kind="typing";
                // Only an indicator that actually appeared can resume after the visible timeout.
                resumeUntil=lastTyped+s.typingDelay+650;
            }
            if (!sleepAllowed || typed>=s.typingThreshold || (kind!="dot" && kind!="link" && kind!="text")) rest=now;
            motion.idleMs=s.idleOn && !s.reduced ? now-rest : 0;
            if (sleepAllowed && now-rest>=1000*s.sleepDelay) kind="sleep";

            if (scroll!="scrollX" && scroll!="scrollY") burst=0;
            if (s.reduced || pan || f.panCursor || f.middle)
                burst=motion.rush=rushSpeed=0;
            else if (burst>1.12 || motion.rush>0)
            {
                double fade=Math.Min(1,Math.Max(0,(255-(now-lastWheel))/195));
                double k=Math.Min(1,Math.Max(0,(burst-1.12)/1.36));
                double target=k*k*(3-2*k)*fade*fade*(3-2*fade);
                new Motion.Spring(dt,24,1).Step(ref motion.rush,ref rushSpeed,target);
            }
            bool blocked=stopPan || tracking && autoScroll || system || kind=="typing" || kind=="middle";
            // A stationary pointer needs one final redraw when an accent ends or is cancelled.
            bool hadAccent=motion.actions.gesture!=EditGesture.None || motion.web.Active;
            bool gesture=motion.actions.Step(f,s,last,scale,now,dt,blocked || webCommand,
                copyCandidate && displaced && f.ctrl && kind==f.kind);
            if(f.gesture>=EditGesture.SelectAll && motion.actions.gesture==f.gesture && motion.actions.start==now)
                motion.actions.FromTyping(motion.b,motion.handoff,now);
            bool web=motion.web.Step(f,s,now,webBusy,blocked || motion.actions.gesture!=EditGesture.None);
            bool audio=motion.volume.Step(f,s,now,dt,kind,blocked || gesture || web);
            bool cue=motion.cues.Step(f,s,now,dt,system || autoScroll && tracking || f.left || f.middle || f.wheel!=0);
            bool enter=f.enterTap && context && !system && !webCommand && !command && !f.left && !f.middle &&
                f.taps==0 && f.wheel==0 && f.shortcut==null && f.navigation==0 &&
                (f.kind=="dot" || f.kind=="link" || f.kind=="text");
            return motion.Tick(s,kind,f.p.x/scale,f.p.y/scale,f.left || handPan,f.angle,sx,sy,now,dt,f.timelineDrag,f.numericMode,enter,f.numberDelta) ||
                web || gesture || hadAccent || audio || cue;
        }
    }
}
