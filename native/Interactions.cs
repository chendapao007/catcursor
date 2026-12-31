using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        const int Channels=47, Roll=3, Spin=4, Tug=5;
        const int TailBase=28, TailTip=40;
        const double RollSeconds=.30, RollBlend=.062;
        const double StunCooldown=30, WheelWindow=10;
        const int WheelUnit=120, DizzyTurns=20;
        Joint[][] actions;
        public float Lift, Stars, Dizzy;
        public float RollFx { get; private set; }
        public float RollFxTurnU { get; private set; }
        public float RollFxAngle { get { return (float)rollYaw; } }
        public int RollFxDir { get { return rollDirection >= 0 ? 1 : -1; } }
        public float RollFxWeight { get { return rollVisWeight; } }
        float rollVisWeight;
        Rectangle lastStepBounds;
        public double Time { get { return clock; } }
        public int Hits { get; private set; }
        public bool Stunned { get { return stunned>0; } }
        public bool Pulling { get { return sector>=0; } }
        public bool EdgeHolding { get { return edge!=0; } }
        public double Rotation { get { return rotation; } }
        public bool Busy { get { return Stunned || dodging>0 || contact>0 || rolling>0 || Meow>0 || Impact>0 ||
            taps.Count>0 || striking || edge!=0 || iconHold || iconDrag || iconTumble>0 || returning>0 || WindowPerched || typingAvoiding || HandoffActive; } }

        static Joint[] ReadClip(BinaryReader b)
        {
            var a=new Joint[Channels*b.ReadInt32()];
            for(int i=0;i<a.Length;i++) a[i]=new Joint(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
            return a;
        }

        static Joint Rotate(Joint v,float c,float s)
        {
            return new Joint(v.X*c+v.Z*s,v.Y,v.Z*c-v.X*s);
        }
        static double Project(Joint v) { return CameraSin*v.Z-CameraCos*v.Y; }

        readonly Joint[] applyTarget=new Joint[EarStart+2];

        // Actions are non-looping, including the exact start and end poses.
        Joint Apply(int clip,double u,double angle,float weight)
        {
            if(clip==Roll && breed.Kind!=AnimalKind.Cat) {
                AnimalRoll(u,angle,weight);
                return new Joint();
            }
            var a=actions[clip];
            double f=Math.Max(0,Math.Min(1,u))*(a.Length/Channels-1);
            int lo=(int)f*Channels,hi=Math.Min(lo+Channels,a.Length-Channels);
            float t=(float)(f-(int)f),c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
            bool partialTail=clip>=Roll && weight>.001f && weight<.999f;
            for(int i=0;i<J.Length;i++) {
                // Paw clips were baked facing forward. Keep the live tail
                // that Pose already evaluated for this view and idle phase.
                if(clip<Roll && i>=TailBase && i<=TailTip) continue;
                Joint v=Joint.Mix(a[lo+i],a[hi+i],t);
                if(i<EarStart) v=Rotate(v,c,s);
                if(partialTail && i>=TailBase && i<=TailTip) applyTarget[i]=v;
                else J[i]=Joint.Mix(J[i],v,weight);
            }
            if(partialTail) BlendTailSegmentChain(J,J,applyTarget,weight);
            Joint face=Joint.Mix(a[lo+45],a[hi+45],t);
            Open+=(face.X-Open)*weight;
            Dizzy=face.Y*weight;
            Stars=face.Z*weight;
            Expression=Joint.Mix(Expression,Joint.Mix(a[lo+46],a[hi+46],t),weight);
            if(clip>=Roll) Attention*=1-weight;
            Run*=1-weight;
            Joint left=Joint.Mix(a[lo+43],a[hi+43],t),right=Joint.Mix(a[lo+44],a[hi+44],t);
            return Rotate(clip==0?left:clip==1?right:(left+right)*.5f,c,s);
        }

        struct Tap { public Point At; public int Paw; public double When; }
        readonly Queue<Tap> taps=new Queue<Tap>();
        Tap strike;
        Point dragOrigin,previous,dodgePointer;
        int edge,sector=-1,swings;
        bool striking,observed,fast,repeat,fromStride,rejoining;
        double strikeYaw,launchX,launchY,launchYaw,hitTime,rolling,rotation,rollYaw;
        double rollStart,rollDirection,rollGoal,rollEnd;
        readonly Queue<double> completedTurns=new Queue<double>(DizzyTurns);
        double rollMark,lastRollFrame;
        int wheelPartial;
        double lastWheel,immuneUntil;
        Joint landingAnchor,landingCorrection;
        readonly Joint[] launchPose=new Joint[43];
        readonly Joint[] priorTail=new Joint[TailTip-TailBase+1];
        double stunned,contact,dodging,cooldown,escapeX,escapeY,beat,grip,lastScale=1;

        Point lastGrip;
        double swingX,swingY,dirX,dirY,swingStart,shakeStart,swingPath;
        bool swinging;
        double orbitX,orbitY,orbitAngle,orbitStart;
        double arcDX,arcDY,arcTime,arcAngle,arcHold,arcBoost;
        readonly Joint[] outgoing=new Joint[43];
        double returning,tailReturn;
        float outgoingOpen;
        Joint outgoingExpression;

        void ReleasePose()
        {
            Array.Copy(J,outgoing,J.Length);
            outgoingOpen=Open;
            outgoingExpression=Expression;
            returning=.105;
        }

        public void Reset()
        {
            CancelHandoff();
            ClearLife();
            ClearFeedback();
            ClearMomentum();
            ClearLiveliness();
            ResetMoodMotion();
            taps.Clear();
            tracking=hasFacing=observed=striking=false;
            sector=-1;
            edge=0;
            rolling=rotation=stunned=contact=dodging=cooldown=returning=tailReturn=0;
            lastScale=1;
            // Monitor changes discard the gesture, not immunity.
            ClearGestures();
            Lift=Dizzy=Stars=0;
            RollFx=RollFxTurnU=rollVisWeight=0;
            GazeX=GazeY=EarTurn=0;
            neckYaw=neckPitch=0;
            hasSmoothTail=false;
            ResetStride();
        }

        public void Press(string button,Point at,double now,int resize)
        {
            Press(button,at,now,resize,new IconHitInfo());
        }

        public void Press(string button,Point at,double now,int resize,bool iconHit)
        {
            Press(button,at,now,resize,new IconHitInfo { Hit=iconHit });
        }

        public void Press(string button,Point at,double now,int resize,IconHitInfo iconHit)
        {
            Press(button,at,now,resize,iconHit,false);
        }

        public void Press(string button,Point at,double now,int resize,IconHitInfo iconHit,bool onWindowCaption)
        {
            Press(button,at,now,resize,iconHit,onWindowCaption,new WindowEdgeInfo());
        }

        public void Press(string button,Point at,double now,int resize,IconHitInfo iconHit,bool onWindowCaption,WindowEdgeInfo neighborWindow)
        {
            if(HandoffActive && handoffAge>.14) CancelHandoff();
            if(HandlePerchPress(button,at,resize,iconHit.Hit,onWindowCaption,neighborWindow)) return;
            InterruptLife();
            if(WindowPerched) CancelWindowPerchImmediate();
            if(typingAvoiding) CancelTypingAvoid();
            if(rolling>0) AdvanceRoll(now);
            if(Stunned || Pulling || iconDrag) return;
            // Grabbing a desktop icon must never be silently dropped just because the cat
            // happened to be mid-dodge or mid-tumble after a previous drop.
            if(button=="L" && resize==0 && iconHit.Hit) {
                ClearMomentum();
                dodging=contact=iconTumble=0;
                Lift=0;
                BeginIconHold(at,iconHit);
                return;
            }
            if(dodging>0 || iconTumble>0) return;
            ClearMomentum();
            if(button=="L" && resize!=0) {
                ClearExcitement();
                iconHold=iconDrag=false;
                edge=resize; lastGrip=dragOrigin=at;
                taps.Clear(); striking=false; rolling=0;
                return;
            }
            if(button!="L" && button!="R" && button!="M") return;
            rejoining=false;
            if(button=="L") LeftDown(now);
            rolling=0;
            if(taps.Count<12) {
                CountTap(now);
                NudgeMoodInteraction(.04,.02);
                taps.Enqueue(new Tap { At=at, Paw=button=="L"?0:button=="R"?1:2, When=now });
            }
        }

        public void Release(Point at,double now)
        {
            ReleasePerchHold();
            if(ReleaseIconHold(at,now)) return;
            if(edge==0) return;
            edge=0;
            if(Pulling) {
                BeginRecoil();
                ReleasePose();
                tailReturn=.29;
                sector=-1; tracking=false; cooldown=.16;
            } else if(Length(dragOrigin.X-at.X,dragOrigin.Y-at.Y)<8*lastScale) Press("L",at,now,0);
        }

        void ClearGestures()
        {
            completedTurns.Clear();
            wheelPartial=0;
            ClearArc();
            ClearPointerGesture();
        }

        void ClearArc() { arcDX=arcDY=arcTime=arcAngle=arcHold=arcBoost=0; }

        void ClearPointerGesture()
        {
            swinging=false;
            swings=0;
            dirX=dirY=swingPath=orbitAngle=0;
        }

        void Stun(double now)
        {
            immuneUntil=now+StunCooldown;
            CancelHandoff();
            if(WindowPerched) CancelWindowPerchImmediate();
            if(typingAvoiding) CancelTypingAvoid();
            ClearGestures();
            ClearLife();
            stunned=3.6;
            ClearMomentum();
            contact=dodging=rolling=returning=tailReturn=0;
            taps.Clear();
            striking=tracking=rejoining=false;
        }

        // Input may extend a roll between frames. Settle the old trajectory
        // before changing its goal, including a landing exactly at the event.
        void AdvanceRoll(double now)
        {
            rolling=Math.Max(0,rollEnd-now);
            if(rolling<1e-8) rolling=0;
            rotation=rollGoal-rollDirection*rolling/RollSeconds;
            // Crossing the same upright pose after a partial reversal is
            // not another turn. Only advance the mark a full revolution.
            while((rotation-rollMark)*rollDirection>=1-1e-8) {
                rollMark+=rollDirection;
                double landed=rollEnd-(rollGoal-rollMark)*rollDirection*RollSeconds;
                double began=landed-RollSeconds;
                if(began+1e-8<immuneUntil || lastRollFrame<=began+1e-8) continue;
                while(completedTurns.Count>0 && landed-completedTurns.Peek()>WheelWindow+1e-8)
                    completedTurns.Dequeue();
                completedTurns.Enqueue(landed);
                if(completedTurns.Count>=DizzyTurns) { Stun(now); return; }
            }
        }

        public void Scroll(int delta,double now)
        {
            Scroll(delta,now,previous);
        }

        public void Scroll(int delta,double now,Point at)
        {
            if(delta==0) return;
            if(HandoffActive && handoffAge>.14) CancelHandoff();
            if(WindowPerched && HandlePerchScroll(delta,at)) return;
            InterruptLife();
            if(WindowPerched) CancelWindowPerchImmediate();
            if(typingAvoiding) CancelTypingAvoid();
            if(Stunned || edge!=0 || iconHold || iconDrag || iconTumble>0 || dodging>0) return;
            if(rolling>0) AdvanceRoll(now);
            if(Stunned) return;
            // Normalize fractional and coalesced Windows wheel packets.
            if(now-lastWheel>RollSeconds || lastWheel<immuneUntil && now>=immuneUntil) wheelPartial=0;
            lastWheel=now;
            long units=wheelPartial+Math.Abs((long)delta);
            int count=(int)(units/WheelUnit);
            wheelPartial=(int)(units%WheelUnit);
            if(count==0) return;
            ClearMomentum();
            ClearExcitement();
            taps.Clear(); striking=false;
            int sign=-Math.Sign(delta);
            if(rolling<=0) {
                rollYaw=yaw;
                rotation=rollGoal=rollMark=0;
                lastRollFrame=rollStart=now;
            }
            double progress=sign*rotation;
            double goal=Math.Max(Math.Round(progress),sign*rollGoal)+count;
            goal=sign*Math.Min(goal,Math.Floor(progress+1e-8)+2);
            if(goal==rollGoal) return;
            rollGoal=goal;
            rollDirection=sign;
            rolling=Math.Abs(rollGoal-rotation)*RollSeconds;
            rollEnd=now+rolling;
        }

        void Hold(Point p,double scale)
        {
            pointerX=p.X; pointerY=p.Y;
            offsetX=(p.X-X)/scale; offsetY=(p.Y-Y)/scale;
            tracking=hasFacing=true;
            ResetStride();
        }

        // Detect sustained bending of the pointer path, independent of the
        // moving cat and of the cooldown on the separate dizziness gesture.
        void TrackArc(double dx,double dy,double dt)
        {
            arcHold=Math.Max(0,arcHold-dt);
            double speed=Length(dx,dy)/dt,prior=Length(arcDX,arcDY);
            if(speed<300) dx=dy=0;
            else {
                dx/=dt; dy/=dt;
                if(prior>0 && speed>prior*.4 && speed<prior*2.5) {
                    double keep=Math.Exp(-dt/.018);
                    dx+=(arcDX-dx)*keep;
                    dy+=(arcDY-dy)*keep;
                } else arcDX=arcDY=0;
            }
            double turn=Math.Atan2(arcDX*dy-arcDY*dx,arcDX*dx+arcDY*dy);
            if((dx==0 && dy==0) || (arcDX==0 && arcDY==0) || Math.Abs(turn)>1.1) {
                arcAngle=arcTime=0;
                arcHold=0;
            } else {
                arcAngle+=turn;
                arcTime+=dt;
                if(arcTime>=.065 && Math.Abs(arcAngle)>=Math.Max(.56,6*arcTime)) {
                    arcHold=.14;
                    arcTime=arcAngle=0;
                } else if(arcTime>=.12) arcTime=arcAngle=0;
            }
            arcDX=dx; arcDY=dy;
            arcBoost+=((arcHold>0?1:0)-arcBoost)*(1-Math.Exp(-dt/.035));
            if(arcBoost<.001) arcBoost=0;
        }

        void WatchSwings(Point p,double dx,double dy,double dt,double now,double scale)
        {
            if(dx==0 && dy==0) return;
            bool rapid=Length(dx,dy)>=dt*360;
            // Keep the torso's initial center fixed while the cat pursues.
            // Signed angles cancel reversals. Crossings are handled below.
            if(now-orbitStart>2.0) orbitAngle=0;
            if(orbitAngle==0 && rapid) {
                orbitX=X; orbitY=Y-26*scale;
                orbitStart=now;
            }
            if(rapid || orbitAngle!=0) {
                // Include slow return samples too, or repeated short arcs
                // in one direction could add up to a phantom circle.
                double ax=(p.X-orbitX)/scale,ay=(p.Y-orbitY)/scale;
                double r=Length(ax,ay),prior=Length(ax-dx,ay-dy);
                double angle=AngleDelta(Math.Atan2(ay,ax),Math.Atan2(ay-dy,ax-dx));
                if(r<24 || r>185 || prior<24 || prior>185 || Math.Abs(angle)>1.5) orbitAngle=0;
                else if(orbitAngle!=0 && orbitAngle*(orbitAngle+angle)<=0) orbitAngle=0;
                else orbitAngle+=angle;
                if(Math.Abs(orbitAngle)>=4*Math.PI-1e-6) { Stun(now); return; }
            }

            // Measure each stroke from its actual turning point, never from
            // the sum of selected fast samples. Require real stroke speed and
            // straightness so wide fast shakes anywhere on screen reliably
            // trigger dizziness while slow moves, short jitter and wide circles do not.
            double minSpan=Math.Max(115,BodyLength*scale);
            if(!swinging || now-swingStart>.42 || now-shakeStart>2.2) {
                swinging=rapid;
                swings=0; dirX=dirY=swingPath=0;
                if(!rapid) return;
                swingX=p.X-dx*scale; swingY=p.Y-dy*scale;
                shakeStart=swingStart=now-dt;
            }
            double vx=p.X-swingX,vy=p.Y-swingY;
            if(dirX==0 && dirY==0) {
                double prevVx=vx-dx*scale,prevVy=vy-dy*scale;
                if(prevVx*dx+prevVy*dy<0) {
                    swingX=p.X-dx*scale; swingY=p.Y-dy*scale;
                    shakeStart=swingStart=now-dt;
                    swingPath=0;
                    vx=dx*scale; vy=dy*scale;
                }
            } else if(vx*dirX+vy*dirY>0) {
                swingX=p.X; swingY=p.Y; swingStart=now;
                if(swings==0) shakeStart=now;
                swingPath=0;
                return;
            }
            swingPath+=Length(dx,dy)*scale;
            double span=Length(vx,vy);
            if(span<minSpan) return;
            double strokeTime=Math.Max(dt,now-swingStart);
            double minSpeed=Math.Max(360,400*scale);
            if(swingPath>span*1.38 || span/strokeTime<minSpeed) {
                swinging=false;
                return;
            }
            double x=vx/span,y=vy/span;
            if(dirX==0 && dirY==0) {
                swings=0;
                shakeStart=now-strokeTime;
            } else if(x*dirX+y*dirY<-.68) {
                swings++;
            } else {
                swings=0;
                shakeStart=now-strokeTime;
            }
            dirX=x; dirY=y;
            swingX=p.X; swingY=p.Y; swingStart=now;
            swingPath=0;
            if(swings>=5) Stun(now);
        }

        // Carry inertia across lift, impact and alternating clicks. Interpolate
        // directions so a tail turning with the body never shrinks or stretches.
        void BlendTail(Joint anchor,float keep)
        {
            Joint basePoint=J[TailBase];
            J[TailBase]=anchor;
            for(int i=1;i<priorTail.Length;i++) {
                int k=TailBase+i;
                Joint direction=J[k]-basePoint;
                basePoint=J[k];
                Joint previous=priorTail[i]-priorTail[i-1];
                Joint blended=Joint.Mix(direction,previous,keep);
                if(blended.Length<.001f) blended=direction;
                J[k]=J[k-1]+blended.Unit*(52f/12);
            }
        }

        void Strike(double now,double dt,double scale,Rectangle bounds)
        {
            if(taps.Count>0 && (!striking || hitTime>0)) {
                Point p=taps.Peek().At;
                bool sameSpot=striking && Length(p.X-strike.At.X,p.Y-strike.At.Y)<=5*scale;
                if(!sameSpot) {
                    double dx=p.X-X,dy=(p.Y-Y+4*scale)/CameraSin;
                    if(p.X<bounds.Left+55*scale) dx=-60*scale;
                    if(p.X>bounds.Right-55*scale) dx=60*scale;
                    if(p.Y<bounds.Top+80*scale) dy=-90*scale;
                    if(p.Y>bounds.Bottom-24*scale) dy=90*scale;
                    strikeYaw=Math.Atan2(dx,dy);
                    returning=0;
                }
                repeat=striking && now-hitTime<.16 && Math.Abs(AngleDelta(strikeYaw,yaw))<.75;
                fromStride=!repeat && moveWeight>.01 && Math.Abs(AngleDelta(strikeYaw,yaw))<1.2;
                if(repeat || fromStride) Array.Copy(J,launchPose,J.Length);
                strike=taps.Dequeue();
                if(breed.Kind!=AnimalKind.Cat) {
                    landingAnchor=Twist(AnimalContact(),strikeYaw);
                    landingCorrection=new Joint();
                } else {
                    // Correct only the offset at contact. Projecting the raised
                    // toe onto the ground during windup throws it forward in depth.
                    var clip=actions[strike.Paw];
                    int frame=(int)Math.Round((clip.Length/Channels-1)*.4)*Channels;
                    Joint toe=strike.Paw==2?(clip[frame+43]+clip[frame+44])*.5f:clip[frame+43+strike.Paw];
                    float c=(float)Math.Cos(strikeYaw),s=(float)Math.Sin(strikeYaw);
                    landingAnchor=Rotate(new Joint(0,4.4f,48.28f),c,s);
                    landingCorrection=landingAnchor-Rotate(toe,c,s);
                }
                // Leave time for a visible lift even after a long approach.
                strike.When=Math.Max(strike.When,now-.05);
                launchX=X; launchY=Y; launchYaw=yaw;
                striking=true; hitTime=0;
            }
            double age=now-strike.When;
            double u=Math.Min(.4,4*Math.Max(0,age+1e-7));
            if(hitTime>0) u=.4+(now-hitTime)*2.65;
            if(u>=1) { striking=false; Pose(clock/4,phase,yaw,0,0); return; }
            // Keep the body inside the same monitor bounds as Go() so clicking
            // near the top/screen edge never pushes the cat offscreen and snaps it back.
            double rawGx=strike.At.X-landingAnchor.X*scale;
            double rawGy=strike.At.Y-Project(landingAnchor)*scale;
            double gx=Bound(rawGx,bounds.Left+40*scale,bounds.Right-40*scale);
            double gy=Bound(rawGy,bounds.Top+92*scale,bounds.Bottom-22*scale);
            double topGap=Math.Max(0,(gy-rawGy)/scale);
            bool clamped=Math.Abs(gx-rawGx)>1 || Math.Abs(gy-rawGy)>1;
            double t=Smooth(age/.1);
            X=launchX+(gx-launchX)*t; Y=launchY+(gy-launchY)*t;
            yaw=launchYaw+AngleDelta(strikeYaw,launchYaw)*t;
            Hold(strike.At,scale);
            Array.Copy(J,TailBase,priorTail,0,priorTail.Length);
            Pose(clock/4,phase,yaw,0,0);
            Joint pelvis=J[0];
            float lift=(float)Smooth(age/.064);
            float strength=repeat || fromStride?1:lift;
            if(breed.Kind==AnimalKind.Cat) Apply(strike.Paw,u,strikeYaw,strength);
            else AnimalStrike(strike.Paw,u,strength);
            if((repeat || fromStride) && u<.4) {
                // Carry the running pose into the lift. In a rapid series
                // keep the shoulders low across successive contacts.
                float w=repeat?(float)Smooth(u/.4):lift;
                for(int i=0;i<J.Length;i++) {
                    if(i>=TailBase && i<=TailTip) continue;
                    J[i]=Joint.Mix(launchPose[i],J[i],repeat && (i<8 || i>=18)?w*w*w:w);
                }
            }
            float keep=(float)(Math.Exp(-dt/.06)*(1-Smooth((u-.64)/.36)));
            Joint anchor=J[TailBase]+(J[0]-pelvis)*.55f;
            Joint strikeFwd=new Joint((float)Math.Sin(yaw),0f,(float)Math.Cos(yaw));
            // Do not carry forward a sleeping or mid-roll tucked tail that sat on the chest side
            // of the pelvis — otherwise BlendTail drags it straight through the belly/back!
            if((priorTail[1]-priorTail[0]).Length<.01f ||
               Dot(priorTail[0]-J[0],strikeFwd)>2f ||
               Dot(priorTail[3]-priorTail[0],strikeFwd)>6f) keep=0;
            // Keep the tail attached when a tap also turns the hips sharply.
            Joint offset=Joint.Mix(anchor,priorTail[0],keep)-J[0];
            if(offset.Length>15) offset=offset.Unit*15;
            BlendTail(J[0]+offset,keep);
            float adjust=(float)(Smooth((u-.28)/.12)*(1-Smooth((u-.6)/.16)));
            Joint gap=landingCorrection*adjust;
            float reachUp=(float)(Math.Min(16,topGap*.30)*adjust);
            if(reachUp>.01f) {
                J[2].Y+=reachUp*.10f; J[3].Y+=reachUp*.12f; J[4].Y+=reachUp*.10f;
            }
            for(int i=0;i<2;i++) if(strike.Paw==2 || strike.Paw==i) {
                int k=8+5*i;
                Joint extra=reachUp>.01f?new Joint(0,reachUp,-reachUp*.25f):new Joint();
                J[k+1]+=(gap+extra)*.45f; J[k+2]+=gap+extra; J[k+3]+=gap+extra;
            }
            if(u>=.4 && hitTime==0) {
                Land(now);
                if(clamped) {
                    Joint foot=strike.Paw==0?J[11]:strike.Paw==1?J[16]:(J[11]+J[16])*.5f;
                    ImpactPoint=new Point(
                        (int)Math.Round(Bound(X+foot.X*scale,bounds.Left+4,bounds.Right-4)),
                        (int)Math.Round(Bound(Y+Project(foot)*scale,bounds.Top+4,bounds.Bottom-4)));
                }
            }
        }

        int DragDirection(Point p,double scale)
        {
            // Only the initial grip is measured from mouse-down. After that
            // use short strokes, including motion slower than a pixel per frame.
            const int stroke=6;
            int x=p.X-dragOrigin.X,y=p.Y-dragOrigin.Y;
            bool horizontal=edge==10 || edge==11,vertical=edge==12 || edge==15;
            if(horizontal) y=0;
            else if(vertical) x=0;
            else if(Pulling && Length(p.X-lastGrip.X,p.Y-lastGrip.Y)>=stroke) {
                // A clear new corner stroke supersedes residual jitter.
                x=p.X-lastGrip.X; y=p.Y-lastGrip.Y;
            }
            if(Length(x,y)<(Pulling?stroke:8*scale)) {
                // On straight borders, measure a reversal from the last extreme.
                if(Pulling && horizontal && (sector==0?x>0:x<0)) dragOrigin=p;
                if(Pulling && vertical && (sector==2?y>0:y<0)) dragOrigin=p;
                return sector;
            }
            dragOrigin=p;
            double angle=Math.Atan2(y,x);
            // Keep the grip through small fluctuations around the 22.5° seam.
            if(Pulling && Math.Abs(AngleDelta(angle,sector*Math.PI/4))<=Math.PI/6) return sector;
            return (int)Math.Round(angle*4/Math.PI)&7;
        }

        public void Step(Point p,double now,double dt,double scale,Rectangle bounds,bool onCat)
        {
            lastScale=scale;
            lastStepBounds=bounds;
            if(ToyActive && p==ToyPoint) previous=p;
            double dx=observed?(p.X-previous.X)/scale:0,dy=observed?(p.Y-previous.Y)/scale:0;
            UpdateMood(dt,Length(dx,dy));
            if(dx!=0 || dy!=0) PointerMoved();
            previous=p; observed=true;
            Lift=Dizzy=Stars=0;
            RollFx=RollFxTurnU=rollVisWeight=0;
            petUpdatedThisFrame=petSuppressedThisFrame=false;
            cooldown=Math.Max(0,cooldown-dt);
            bool wasCircling=arcHold>0;
            double cursorSpeed=Length(dx,dy)/Math.Max(.001,dt);
            bool pettableTouch=CanPet && (petActive || (onCat && cursorSpeed<=520));
            bool gestureBlocked=Stunned || InputHeld || pettableTouch || edge!=0 || iconHold || iconDrag || iconTumble>0 || rolling>0 || WindowPerched || HandoffActive || typingAvoiding || FullscreenQuiet;
            if(!gestureBlocked && dodging<=0 && !striking && taps.Count==0)
                TrackArc(dx,dy,dt);
            else ClearArc();
            if(now>=immuneUntil && !gestureBlocked) WatchSwings(p,dx,dy,dt,now,scale);
            else if(swinging || orbitAngle!=0) ClearPointerGesture();
            if(Stunned) {
                ClearFeedback();
                iconHold=iconDrag=false;
                clock+=dt; Pose(clock/4,0,breed.Kind==AnimalKind.Cat?yaw:0,0,0);
                double spinYaw=Math.Atan2(Math.Sin(yaw),Math.Cos(yaw))*Smooth((stunned-3.2)/.4);
                if(breed.Kind==AnimalKind.Cat) Apply(Spin,1-stunned/3.6,spinYaw,1);
                else AnimalDizzy(1-stunned/3.6,spinYaw);
                stunned=Math.Max(0,stunned-dt);
                if(stunned==0) { cooldown=.32; yaw=0; hasSmoothTail=false; ResetStride(); }
                UpdateLiveliness(p,now,dt,scale);
                return;
            }
            UpdateFeedback(now);
            UpdateExcitement(now,dt);
            UpdateTypingKeyWindow(p,dt,scale);
            if(StepBreedHandoff(p,now,dt,scale,bounds)) return;
            if(StepWindowPerch(p,now,dt,scale,bounds,onCat,dx,dy)) return;
            if(StepTypingAvoid(p,now,dt,scale,bounds,dx,dy)) return;
            if(StepFullscreenQuiet(p,now,dt,scale,bounds,dx,dy)) return;
            if(IdleStep(p,now,dt,scale,bounds,onCat,dx,dy)) {
                SyncSmoothTail();
                UpdateLiveliness(p,now,dt,scale);
                return;
            }
            while(taps.Count>0 && now-taps.Peek().When>.32) taps.Dequeue();
            // Commit through ground contact. From the next frame the paws
            // can recover over the live stride, even if the cursor moved
            // before we ever drew the first frame of this tap.
            Point target=taps.Count>0?taps.Peek().At:p;
            double reachY=Math.Max(target.Y,bounds.Top+70*scale);
            bool inReach=taps.Count>0 && Length(target.X-X,reachY-Y)<110*scale;
            if(striking && hitTime>0 && !inReach &&
               Length(target.X-strike.At.X,target.Y-strike.At.Y)>5*scale) {
                ReleasePose(); tailReturn=.45;
                striking=false;
            }
            // Two distinct temperaments:
            // - Pettable cats (CanPet) never dodge the cursor; touching or stroking melts into petting.
            // - Aloof cats (!CanPet) strictly dodge/jump on body contact without petting conflict.
            bool petSuppressed=CanPet && (petUpdatedThisFrame?(petActive || petSuppressedThisFrame):UpdatePetProbe(p,now,dt,scale,onCat,dx,dy));
            if(!CanPet && petActive) ClearPetState();
            if(CanPet || !onCat || arcHold>0 || cooldown>0 || edge!=0 || iconHold || iconDrag || iconTumble>0 || striking || taps.Count>0 || rolling>0) contact=0;
            else if(contact>0 || wasCircling || dx!=0 || dy!=0) {
                if(contact==0) fast=Length(dx,dy)/dt>540;
                contact+=Math.Min(dt,.02);
                if(contact>=(fast?.055:.10)) {
                    double ax=(X-p.X)/scale,ay=(Y-32*scale-p.Y)/scale;
                    if(Math.Abs(ax)<12) ax=X<bounds.Left+bounds.Width/2?30:-30;
                    double d=(fast?98:74)/Length(ax,ay);
                    escapeX=X+scale*ax*d; escapeY=Y+scale*ay*d;
                    if(escapeX<bounds.Left+40*scale || escapeX>bounds.Right-40*scale)
                        escapeX=X-scale*ax*d;
                    dodgePointer=p;
                    ClearMomentum();
                    ClearExcitement();
                    rejoining=false;
                    dodging=fast?.32:.38; contact=0; cooldown=.8;
                    if(fast) TriggerAlert();
                }
            }
            if(dodging>0 || edge!=0 || iconHold || iconDrag || iconTumble>0 || rolling>0 || striking || taps.Count>0) tailReturn=0;
            if(dodging>0 && !onCat && Length(p.X-dodgePointer.X,p.Y-dodgePointer.Y)>24*scale) {
                dodging=0; tracking=false;
            }
            if(dodging>0) {
                double t=1-dodging/(fast?.32:.38);
                double k=Math.Min(1,dt/Math.Max(dt,dodging*.58));
                Go(X+(escapeX-X)*k,Y+(escapeY-Y)*k,dt,scale,bounds);
                if(fast) Lift=(float)(25*Math.Sin(Math.PI*t));
                // Release the last look while turning away to dodge.
                LookAt(p,dt,scale);
                dodging=Math.Max(0,dodging-dt);
                if(dodging==0) {
                    Hold(p,scale);
                    // Remember the pointer at landing, including any movement
                    // during the dodge. Wait here until the next mouse input.
                    dodgePointer=p;
                    rejoining=true;
                }
                SyncSmoothTail();
                UpdateLiveliness(p,now,dt,scale);
                return;
            }

            if(tailReturn>0 || edge!=0) Array.Copy(J,TailBase,priorTail,0,priorTail.Length);
            int next=edge!=0?DragDirection(p,scale):-1;
            if(Pulling && next!=sector) BeginGripTurn(next);
            if(contact>0 || petSuppressed) {
                clock+=dt;
                AnimateStride(0,0,dt);
            } else if(edge!=0) {
                clock+=dt;
                Pose(clock/4,phase,yaw,0,0);
                Pull(p,dt,scale,next,bounds);
            } else if(iconTumble>0) {
                StepIconTumble(p,dt,scale,bounds);
            } else if(iconHold && (iconDrag || Length(p.X-iconStart.X,p.Y-iconStart.Y)>=8*scale || (!striking && !inReach))) {
                StepIconHold(p,dt,scale,bounds);
            } else if(striking || inReach) {
                clock+=dt;
                Strike(now,dt,scale,bounds);
            } else {
                Follow(target.X,target.Y,dt,scale,bounds);
                ApplyHoverTypingCompanion(dt);
            }
            if(returning>0) {
                returning=Math.Max(0,returning-dt);
                float w=(float)Smooth(returning/.105);
                for(int i=0;i<J.Length;i++) {
                    if(i>=TailBase && i<=TailTip) continue;
                    J[i]=Joint.Mix(J[i],outgoing[i],w);
                }
                if(tailReturn<=0) BlendTailSegmentChain(J,J,outgoing,w);
                Open+=(outgoingOpen-Open)*w;
                Expression=Joint.Mix(Expression,outgoingExpression,w);
            }
            // Blend onto the departing seat or stride with a smooth in-place parabolic hop arc
            // and motion-arc telemetry (no positional drift) while preserving exact rotation & dizzy timing.
            if(rolling>0) {
                AdvanceRoll(now);
                lastRollFrame=now;
                float weight=(float)(Smooth((now-rollStart)/RollBlend)*Smooth(rolling/RollBlend));
                double turnU=rotation-Math.Floor(rotation);
                double arc=Math.Max(0,Math.Sin(Math.PI*turnU));
                Lift=Math.Max(Lift,(float)(14.5*Math.Pow(arc,.82)*weight));
                RollFx=(float)(Math.Pow(arc,.75)*weight);
                RollFxTurnU=(float)turnU;
                rollVisWeight=weight;
                Apply(Roll,turnU,rollYaw,weight);
            }
            // The body can resume pursuit immediately. Let the tip catch up
            // over a longer arc, even if the pointer reversed on impact.
            if(tailReturn>0) {
                tailReturn=Math.Max(0,tailReturn-dt);
                Joint anchor=Joint.Mix(J[TailBase],outgoing[TailBase],(float)Smooth(returning/.105));
                BlendTail(anchor,(float)(Math.Exp(-dt/.067)*Smooth(tailReturn/.16)));
            }
            LookAt(p,dt,scale);
            // Never capture tucked/under-belly tail poses from Roll or iconTumble into smoothTailDir,
            // or the tail will sweep forward through the torso after landing and appear detached from the rump!
            if(rolling<=0 && iconTumble<=0) SyncSmoothTail();
            UpdateLiveliness(p,now,dt,scale);
        }
    }
}

