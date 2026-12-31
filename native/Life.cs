using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        enum Activity { None, Turn, Sit, Daily, Lie, Sleep, Wake, Greet, RubIn, Rub, RubOut, Ready, Bat, Flight, BackOff,
                        Startle, Watch }
        Activity activity;
        // Average side-on walking silhouette at unit scale. Keep the radius
        // stable when the cat curls up, turns or stretches out.
        const double BodyLength=88,WatchRadius=2*BodyLength;
        const double FocusSeconds=.18,StartleSeconds=.22;
        const double DailyDelay=5,PlayDelay=10;
        bool idleReset,waitingForPlay;
        Point noticedAt;
        bool seatedWatch,watchContact;
        double outsideTime;
        readonly Dictionary<string,int> clips;
        readonly Random random;
        readonly string[] repertoire={"hunt","loaf","knead","wash","stretch","yawn","chase",
            "dream","rub","belly","talk","tilt","pounce"};
        readonly Joint[] transition=new Joint[EarStart+2];
        float[] lengths;
        float priorOpen,priorAttention;
        Joint priorExpression;
        double quiet,elapsed,originX,originY,goalX,goalY,goalYaw,travelTime;
        double homeX,homeY;
        int choice,rounds;
        string daily,lastDaily;
        public bool Living { get { return activity!=Activity.None; } }
        public bool Sleeping { get { return activity==Activity.Sleep; } }
        public bool SlowIdle { get { return (activity==Activity.Sleep || activity==Activity.Sit ||
            (activity==Activity.None && Resting)) && typingEnergy<.02 && buttonWiggle<.05 && linkMarkFx<.02 &&
            petLevel<.02 && petLingerTime<=0 && petAfterglow<.02 && headShakeAge<0 && musicEnergy<.04 && winPerchStage==WindowPerchStage.None && !HandoffActive; } }
        public Joint LifeFx;
        public bool AllowPlay,InputHeld;
        public bool ToyActive { get; private set; }
        public Point ToyPoint { get; private set; }
        public ToyState Toy { get; private set; }
        Point launch,landing;
        int batDirection,catches;
        string batClip;
        ToyState toyBase=ToyState.Identity();
        double toyGroundX,toyGroundY,toyPrevScreenX,toyPrevScreenY;
        double toyDirX=1,toyDirY,toySpinBias;
        double toyTailAngle=.78,toyTailWave,toyTailCurl=1;
        double toyAngleAccum,pubSquashX=1,pubSquashY=1,pubTailAngle=.78,pubTailCurl=1;
        bool toyFlying;
        int toyRevision;

        void ReadLife(BinaryReader b)
        {
            int start=actions.Length;
            Array.Resize(ref actions,start+b.ReadByte());
            lengths=new float[actions.Length];
            for(int n=start;n<actions.Length;n++) {
                clips.Add(b.ReadString(),n);
                lengths[n]=b.ReadSingle();
                actions[n]=ReadClip(b);
            }
        }

        void ClearLife()
        {
            activity=Activity.None;
            quiet=elapsed=0;
            idleReset=true;
            waitingForPlay=false;
            rounds=catches=0;
            ToyActive=false;
            toyFlying=false;
            toyAngleAccum=0;
            playBubbleAge=-1; playBubble=0;
            toyBase=ToyState.Identity();
            toyTailAngle=.78; toyTailWave=0; toyTailCurl=1;
            pubSquashX=1; pubSquashY=1; pubTailAngle=.78; pubTailCurl=1;
            Toy=toyBase;
            LifeFx=new Joint();
        }

        public void InterruptLife()
        {
            if(Living) {
                // Preserve the displayed pose and feet at the moment of input,
                // even halfway through a walk, roll onto the back or leap.
                ReleasePose();
                tracking=false;
                ResetStride();
                cooldown=.14;
                if(ToyActive) previous=ToyPoint;
                dodgePointer=previous;
                rejoining=true;
            }
            ClearLife();
        }

        public void PointerMoved()
        {
            quiet=0;
            idleReset=true;
            // Packets during a reaction update the target, never its clock.
            if(!Living || activity==Activity.Startle || activity==Activity.Watch) return;
            bool sleeping=activity==Activity.Sleep || (activity==Activity.Daily && daily=="dream") ||
                (activity==Activity.Lie && elapsed>1.35) || (activity==Activity.Wake && elapsed<1.8);
            seatedWatch=sleeping || activity==Activity.Sit || (activity==Activity.Daily &&
                (daily=="tilt" || daily=="talk" || daily=="wash" || daily=="yawn"));
            if(ToyActive) previous=ToyPoint;
            noticedAt=previous;
            watchContact=false;
            outsideTime=0;
            ClearLife();
            ResetStride();
            tracking=false;
            if(Attention<.05f) {
                neckYaw=neckPitch=0;
                GazeX=GazeY=EarTurn=0;
            }
            Enter(sleeping?Activity.Startle:Activity.Watch);
        }

        void AlertSeat(double scale)
        {
            DailyPose("sit",0,scale);
            // The sampled seat looks off to one side. Let the live gaze
            // supply that turn, keeping the ears rigid on the skull.
            double center=-Math.Atan2(J[7].X,J[7].Z);
            for(int i=5;i<=7;i++) J[i]=Twist(J[i],center);
        }

        void Startle(double scale)
        {
            // The head comes up before the shoulders. Keep the rump down
            // and the gaze neutral until the ears and eyes are awake.
            double t=elapsed/StartleSeconds;
            AlertSeat(scale);
            Joint head=J[4],neck=J[3];
            BlendEntry(StartleSeconds);
            float rise=(float)Smooth(t/.83);
            float spring=(float)(Smooth(t/.62)*(1-Smooth((t-.62)/.38)));
            J[4]=Joint.Mix(transition[4],head,rise)+new Joint(0,4*spring,-2*spring);
            J[3]=Joint.Mix(transition[3],neck,rise)+new Joint(0,2*spring,0);
            for(int i=EarStart;i<EarStart+2;i++) J[i].X-=.23f*spring;
            Open=(float)(Smooth(t/.36)*(1+.24*spring));
            Attention=0;
            if(t>=1) Enter(Activity.Watch);
        }

        void Watch(Point p,double dt,double scale)
        {
            if(seatedWatch) AlertSeat(scale);
            else {
                // Unwind a sideways or backwards clip once, on planted
                // feet. Subsequent pointer movements only turn the head.
                heading=0;
                AnimateStride(0,0,dt);
            }
            BlendEntry(FocusSeconds);
            Attention=1;
            Open=Math.Max(Open,(float)Smooth(elapsed/.065));
            LookAt(p,dt,scale);
            if(quiet>=1.35) Enter(seatedWatch?Activity.Sit:Activity.Turn);
        }

        string ChooseDaily()
        {
            return ChooseMoodDaily();
        }

        string sleepClip="sleepBack";
        void Enter(Activity next)
        {
            if(next==Activity.Sleep) sleepClip=sleepClip=="sleepSide"?"sleepBack":"sleepSide";
            if(next==Activity.Daily && daily=="talk") { IdleWord(chat); SoundMeowEvents++; }
            if(next==Activity.Greet && daily=="meow") { IdleWord(greetings); SoundMeowEvents++; }
            if(next==Activity.Greet) TriggerHeadShake();
            if(next==Activity.Startle) { TriggerAlert(); TriggerTrill(); }
            activity=next;
            elapsed=0;
            originX=X; originY=Y;
            Array.Copy(J,transition,J.Length);
            priorOpen=Open; priorExpression=Expression; priorAttention=Attention;
        }

        void BlendEntry(double seconds)
        {
            if(elapsed>=seconds) return;
            float w=(float)Smooth(elapsed/seconds);
            double turn=0;
            if(breed.Kind!=AnimalKind.Cat) {
                Joint a=transition[2]-transition[0], b=J[2]-J[0];
                turn=AngleDelta(Math.Atan2(b.X,b.Z),Math.Atan2(a.X,a.Z));
            }
            for(int i=0;i<J.Length;i++) {
                if(i>=TailBase && i<=TailTip) continue;
                // Express both poses in the same heading before mixing opposite views.
                if(i<EarStart && Math.Abs(turn)>.001)
                    J[i]=Joint.Mix(Twist(transition[i],turn*w),Twist(J[i],turn*(w-1)),w);
                else J[i]=Joint.Mix(transition[i],J[i],w);
            }
            BlendTailSegmentChain(J,transition,J,w);
            Open=priorOpen+(Open-priorOpen)*w;
            Expression=Joint.Mix(priorExpression,Expression,w);
            Attention=priorAttention+(Attention-priorAttention)*w;
            LifeFx=LifeFx*w;
        }

        Joint Channel(int clip,int channel,double u)
        {
            var a=actions[clip];
            double f=Math.Min(1,Math.Max(0,u))*(a.Length/Channels-1);
            int lo=(int)f*Channels+channel;
            return Joint.Mix(a[lo],a[Math.Min(a.Length-Channels+channel,lo+Channels)],(float)(f-(int)f));
        }

        void DailyPose(string name,double u,double scale)
        {
            if(breed.Kind!=AnimalKind.Cat) {
                X=originX; Y=originY; yaw=heading=0;
                Pose(clock/4,phase,0,0,0);
                AnimalDaily(name,Bound(u,0,1));
                return;
            }
            int id=clips[name];
            Joint root=Channel(id,43,u);
            X=originX+root.X*scale; Y=originY+root.Y*CameraSin*scale;
            yaw=heading=root.Z;
            Pose(clock/4,phase,0,0,0);
            Apply(id,u,0,1);
            LifeFx=Channel(id,44,u);
            if(LifeFx.Z>.01f) BubbleFrame=(int)(elapsed*7)%3;
        }

        void Route(Activity next,double x,double y,double angle,double seconds)
        {
            Enter(next);
            goalX=x; goalY=y; goalYaw=angle; travelTime=seconds;
        }

        bool WalkRoute(double dt,double scale)
        {
            double u=elapsed/travelTime;
            double dx=goalX-originX,dy=goalY-originY;
            double v=Smooth((u-.10)/.80);
            // Cross to the opposite side above the stationary pointer so the
            // chest never has to slide over the point the paw is aiming for.
            double arc=activity==Activity.Ready && (originX-launch.X)*(goalX-launch.X)<0
                ?Math.Min(Math.Abs(dx)*.36,33*scale):0;
            double direction=Math.Atan2(dx,(dy-arc*Math.PI*Math.Cos(Math.PI*v))/CameraSin);
            if(Length(dx,dy)<5*scale) direction=goalYaw;
            heading=direction+AngleDelta(goalYaw,direction)*Smooth((u-.64)/.31);
            double sx=originX+dx*v-X,sy=originY+dy*v-Y-arc*Math.Sin(Math.PI*v);
            X+=sx; Y+=sy;
            AnimateStride(sx/scale,sy/scale,dt);
            BlendEntry(.14);
            LookAt(ToyActive?ToyPoint:previous,dt,scale);
            return u>=1;
        }

        static double Bound(double n,double lo,double hi) { return Math.Max(lo,Math.Min(hi,n)); }

        void BeginDaily(Point p,Rectangle bounds,double scale)
        {
            daily=ChooseDaily();
            if(daily==null) { waitingForPlay=true; return; }
            if(daily!="rub") { Enter(Activity.Daily); return; }
            homeX=X; homeY=Y;
            int side=p.X<X?-1:1;
            if(p.X<bounds.Left+60*scale) side=-1;
            if(p.X>bounds.Right-60*scale) side=1;
            daily=side<0?"rub":"rubRight";
            bool low=p.Y>bounds.Bottom-38*scale;
            if(low) daily+="Low";
            double x=Bound(p.X-side*(low?14:23)*scale,bounds.Left+38*scale,bounds.Right-38*scale);
            double y=Bound(p.Y+23*scale,bounds.Top+85*scale,bounds.Bottom-16*scale);
            Route(Activity.RubIn,x,y,0,1.45);
        }

        bool IdleStep(Point p,double now,double dt,double scale,Rectangle bounds,bool onCat,double dx,double dy)
        {
            if(InputHeld || Stunned || edge!=0 || rolling>0 || dodging>0 || contact>0 ||
               striking || taps.Count>0 || returning>0 || Meow>0 || sliderDragging || (ToyActive && !AllowPlay)) {
                InterruptLife();
                return false;
            }
            // Active keyboard typing inside a hovered input box or active petting counts as live
            // interaction, keeping the cat engaged instead of wandering into idle actions.
            if((activeControl==ControlKind.Input && typingEnergy>.05) || petActive || petLingerTime>0 || petAfterglow>.05) {
                quiet=0;
                idleReset=true;
            }
            // The frame containing input is not time spent idle.
            if(!idleReset) quiet+=dt;
            idleReset=false;
            // While system music/audio is actively playing or a fullscreen video/game is active,
            // suppress Daily/Sleep/Play idle antics so music vibing and fullscreen viewing stay undisturbed.
            if(MusicListening && quiet>3.2) quiet=3.2;
            if(FullscreenQuiet && quiet>2.4) quiet=2.4;
            if(!Living) {
                double sitDelay=(activeControl!=ControlKind.None && controlBlend>.35 && !MusicListening)?3.6:1.35;
                if(quiet<sitDelay || !Resting || !tracking) return false;
                Enter(Activity.Turn);
            }
            if(activity==Activity.Startle || activity==Activity.Watch) {
                // Measure from the torso, not the floor below the paws.
                double radius=Length((p.X-X)/scale,(p.Y-Y)/scale+26);
                outsideTime=radius>WatchRadius?outsideTime+dt:0;
                if(outsideTime==0) noticedAt=p;
                bool pettedOnWatch=CanPet && activity==Activity.Watch && UpdatePetProbe(p,now,dt,scale,onCat,dx,dy);
                if(CanPet && activity==Activity.Watch) {
                    petUpdatedThisFrame=true;
                    petSuppressedThisFrame=pettedOnWatch;
                }
                if(CanPet) {
                    watchContact=false;
                    if(pettedOnWatch) quiet=0;
                    if(petActive) {
                        // Seamlessly transition from seated watch into standing/settled petting!
                        InterruptLife();
                        dodgePointer=p;
                        return false;
                    }
                } else {
                    if(!onCat) watchContact=false;
                    else if(!watchContact && (dx!=0 || dy!=0)) {
                        watchContact=true;
                        fast=Length(dx,dy)/dt>540;
                    }
                }
                bool far=outsideTime>=.055 || radius>WatchRadius+16;
                // Wait for the eyes to catch up. Bound the wait on a moving
                // target so a fast sweep cannot keep the cat rooted forever.
                bool circling=arcHold>0;
                if(activity==Activity.Watch && elapsed>=(circling?.065:FocusSeconds) &&
                   (circling || (!CanPet && watchContact) || (far && (Math.Abs(GazeError(p,scale))<.14 ||
                    Math.Min(elapsed,outsideTime)>.32)))) {
                    InterruptLife();
                    dodgePointer=noticedAt;
                    if(!CanPet && watchContact && !circling) { cooldown=0; contact=dt; }
                    return false;
                }
            }
            clock+=dt;
            elapsed+=dt;
            LifeFx=new Joint();
            if(ToyActive && PlayStep(p,now,dt,scale,bounds)) return true;
            switch(activity) {
                case Activity.Startle: Startle(scale); break;
                case Activity.Watch: Watch(p,dt,scale); break;
                case Activity.Turn:
                    heading=0;
                    AnimateStride(0,0,dt);
                    LookAt(p,dt,scale);
                    if(elapsed>.48 && Math.Abs(AngleDelta(0,yaw))<.04) {
                        ResetStride();
                        Enter(Activity.Sit);
                    }
                    break;
                case Activity.Sit:
                    string seat=rounds==1?"loading":"sit";
                    DailyPose(seat,elapsed/ActionSeconds(seat)%1,scale);
                    Attention=.68f;
                    BlendEntry(.38);
                    LookAt(p,dt,scale);
                    if(!MusicListening && AllowPlay && !ToyActive && quiet>=PlayDelay) {
                        ToyActive=true; ToyPoint=p;
                        InitToy(p);
                        PrepareBat(p,scale,bounds);
                    } else if(!MusicListening && quiet>DailyDelay+1e-8 && elapsed>.85 && (!AllowPlay || (rounds==0 && !waitingForPlay))) {
                        if(!AllowPlay && rounds>=SleepRounds) Enter(Activity.Lie);
                        else BeginDaily(p,bounds,scale);
                    }
                    break;
                case Activity.Daily:
                    double length=ActionSeconds(daily)/DailyTempo;
                    DailyPose(daily,elapsed/length,scale);
                    BlendEntry(.36);
                    if(elapsed>=length) FinishDaily(p,scale,bounds);
                    break;
                case Activity.RubIn:
                    if(WalkRoute(dt,scale)) Enter(Activity.Rub);
                    break;
                case Activity.Rub:
                    DailyPose(daily,elapsed/ActionSeconds(daily),scale);
                    BlendEntry(.19);
                    if(elapsed>=ActionSeconds(daily)) Route(Activity.RubOut,homeX,homeY,0,1.6);
                    break;
                case Activity.RubOut:
                    if(WalkRoute(dt,scale)) FinishDaily(p,scale,bounds);
                    break;
                case Activity.Lie:
                    DailyPose("lieDown",elapsed/ActionSeconds("lieDown"),scale);
                    BlendEntry(.47);
                    if(musicActiveTime>=1.2) Enter(Activity.Sit);
                    else if(elapsed>=ActionSeconds("lieDown")) Enter(Activity.Sleep);
                    break;
                case Activity.Sleep:
                    DailyPose(sleepClip,elapsed/ActionSeconds(sleepClip),scale);
                    if(musicActiveTime>=1.0) {
                        seatedWatch=true;
                        Enter(Activity.Startle);
                    } else if(elapsed>=ActionSeconds(sleepClip)) Enter(Activity.Wake);
                    break;
                case Activity.Wake:
                    DailyPose("wake",elapsed/ActionSeconds("wake"),scale);
                    if(elapsed>=ActionSeconds("wake")) {
                        daily=random.Next(2)==0?"purr360":"meow";
                        Enter(Activity.Greet);
                    }
                    break;
                case Activity.Greet:
                    DailyPose(daily,elapsed/ActionSeconds(daily),scale);
                    BlendEntry(.15);
                    if(elapsed>=ActionSeconds(daily)) { rounds=0; Enter(Activity.Sit); }
                    break;
            }
            return true;
        }

        void FinishDaily(Point p,double scale,Rectangle bounds)
        {
            if(ToyActive) PrepareBat(p,scale,bounds);
            else { rounds++; Enter(Activity.Sit); }
        }

        // Only request motion of the system pointer after the paw actually
        // contacts it. The window checks hardware input again before committing.
        void PrepareBat(Point p,double scale,Rectangle bounds)
        {
            launch=p;
            double pad=Math.Min(110*scale,bounds.Width*.2);
            double distance=(105+random.NextDouble()*80)*scale;
            double a=(random.NextDouble()-.5)*1.85;
            int dir=random.Next(2)==0?-1:1;
            if(p.X<bounds.Left+pad+90*scale) dir=1;
            if(p.X>bounds.Right-pad-90*scale) dir=-1;
            double bx=Bound(p.X+dir*distance*Math.Cos(a),bounds.Left+pad,bounds.Right-pad);
            double by=Bound(p.Y+distance*Math.Sin(a),bounds.Top+Math.Min(130*scale,bounds.Height*.4),
                            bounds.Bottom-28*scale);
            landing=new Point((int)Math.Round(bx),(int)Math.Round(by));
            batDirection=dir;
            if(p.X<bounds.Left+90*scale) batDirection=-1;
            if(p.X>bounds.Right-90*scale) batDirection=1;
            batClip="bat"+batDirection+"_"+(p.Y<bounds.Top+65*scale?1:0);
            Joint toe=BatTarget();
            double x=p.X-toe.X*scale,y=p.Y-Project(toe)*scale;
            Route(Activity.Ready,x,y,batDirection*1.25,Bound(Length(x-X,y-Y)/(130*scale),.55,1.25));
        }

        void PublishToy(ToyState orientation,double sx,double sy,double angle)
        {
            toyRevision++;
            toyAngleAccum=0;
            pubSquashX=sx;
            pubSquashY=sy;
            pubTailAngle=toyTailAngle;
            pubTailCurl=toyTailCurl;
            orientation.SquashX=(float)sx;
            orientation.SquashY=(float)sy;
            orientation.SquashAngle=(float)angle;
            orientation.TailAngle=(float)toyTailAngle;
            orientation.TailWave=(float)toyTailWave;
            orientation.TailCurl=(float)toyTailCurl;
            orientation.Revision=toyRevision;
            Toy=orientation;
        }

        void InitToy(Point p)
        {
            toyBase=ToyState.Identity();
            toyGroundX=toyPrevScreenX=p.X;
            toyGroundY=toyPrevScreenY=p.Y;
            toyDirX=1; toyDirY=0; toySpinBias=0;
            toyFlying=false;
            toyTailAngle=.78; toyTailWave=0; toyTailCurl=1;
            PublishToy(toyBase,1,1,0);
        }

        void LaunchBall(double now,double scale)
        {
            impactStart=now; Impact=1; ImpactPoint=launch; ImpactYaw=yaw; BothPaws=false;
            int dir=Math.Sign(landing.X-launch.X);
            double dx=landing.X-launch.X,dy=landing.Y-launch.Y;
            double dist=Length(dx,dy);
            toyDirX=dist>1e-3?dx/dist:(dir>=0?1:-1);
            toyDirY=dist>1e-3?dy/dist:0;
            toyGroundX=toyPrevScreenX=launch.X;
            toyGroundY=toyPrevScreenY=launch.Y;
            toySpinBias=(random.NextDouble()-.5)*.28;
            toyAngleAccum=0;
            toyFlying=true;
            if(random.NextDouble()<.35) TriggerPlayBubble();
            Route(Activity.Flight,landing.X-dir*52*scale,landing.Y-9*scale,dir*1.25,1.12);
        }

        static double Bounce(double u,double start,double end,double height)
        {
            double t=Bound((u-start)/(end-start),0,1);
            return 4*t*(1-t)*height;
        }

        static double ImpactSquash(double u,double center,double width,double amplitude)
        {
            double t=(u-center)/width;
            if(t<=0 || t>=1) return 0;
            return Math.Sin(t*Math.PI)*(1-t*.35)*amplitude;
        }

        bool PlayStep(Point p,double now,double dt,double scale,Rectangle area)
        {
            switch(activity) {
                case Activity.Ready:
                    if(WalkRoute(dt,scale)) Enter(Activity.Bat);
                    break;
                case Activity.Bat:
                    yaw=heading=batDirection*1.25;
                    Pose(clock/4,phase,yaw,0,0);
                    double t=elapsed/ActionSeconds(batClip);
                    if(breed.Kind==AnimalKind.Cat) Apply(clips[batClip],t,0,1);
                    else AnimalBat(t);
                    BlendEntry(.12);
                    if(t>=1) LaunchBall(now,scale);
                    break;
                case Activity.Flight:
                    const double flightSeconds=1.02;
                    double u=Math.Min(1,elapsed/flightSeconds);
                    double v=1-Math.Pow(1-u,2.15);
                    double hScale=Bound((Math.Min(launch.Y,landing.Y)-area.Top)/scale/42,0,1);
                    double h=(Bounce(u,0,.40,32)+Bounce(u,.40,.62,11)+Bounce(u,.62,.75,3.5))*hScale;
                    double gx=launch.X+(landing.X-launch.X)*v;
                    double gy=launch.Y+(landing.Y-launch.Y)*v;
                    double sx=gx,sy=gy-h*scale;
                    ToyPoint=new Point((int)Math.Round(sx),(int)Math.Round(sy));
                    if(toyFlying) {
                        double dgx=gx-toyGroundX,dgy=gy-toyGroundY;
                        double gDist=Length(dgx,dgy);
                        if(gDist>1e-4) {
                            double ux=dgx/gDist,uy=dgy/gDist;
                            double dTheta=(gDist/(12.5*scale))*(h>.5?1.15:1.0);
                            // Left-multiplying rotates the front hemisphere point (0,0,1)
                            // along (ux,uy) on screen (+X right, +Y down, +Z toward viewer).
                            ToyState delta=ToyState.FromAxisAngle((float)-uy,(float)ux,(float)toySpinBias,(float)dTheta);
                            toyBase=ToyState.Multiply(delta,toyBase);
                            toyBase.Orthonormalize();
                            toyAngleAccum+=dTheta;
                            toyGroundX=gx; toyGroundY=gy;
                        }
                        double dsx=sx-toyPrevScreenX,dsy=sy-toyPrevScreenY;
                        double sDist=Length(dsx,dsy);
                        double speed=sDist/Math.Max(.001,dt);
                        toyPrevScreenX=sx; toyPrevScreenY=sy;
                        if(speed>18*scale) {
                            double targetTail=Math.Atan2(-dsy,-dsx);
                            toyTailAngle+=AngleDelta(targetTail,toyTailAngle)*(1-Math.Exp(-14*dt));
                        }
                        toyTailWave+=dt*(4.0+Math.Min(18.0,speed/Math.Max(1.0,scale)*.045));
                        double speedCurl=Bound(1-speed/Math.Max(1.0,scale*220),0,1);
                        double endCurl=Smooth((u-.62)/.38);
                        double targetCurl=Math.Max(speedCurl,endCurl);
                        toyTailCurl+=(targetCurl-toyTailCurl)*(1-Math.Exp(-8*dt));
                        double sqX=1,sqY=1,sqAngle=0;
                        if(u<.09) {
                            double stretch=Math.Sin(u/.09*Math.PI)*.10;
                            sqX=1+stretch; sqY=1-stretch*.85;
                            sqAngle=Math.Atan2(toyDirY,toyDirX);
                        } else {
                            double squash=(ImpactSquash(u,.40,.075,.13)+ImpactSquash(u,.62,.07,.08)+
                                ImpactSquash(u,.75,.065,.045))*hScale;
                            if(squash>0) { sqX=1+squash; sqY=1-squash*.92; sqAngle=0; }
                        }
                        if(u>=1) {
                            toyFlying=false;
                            toyTailCurl=1;
                            if(toyAngleAccum>1e-4 || Math.Abs(pubSquashX-1)>1e-4 ||
                               Math.Abs(pubSquashY-1)>1e-4 || Math.Abs(pubTailCurl-1)>1e-4)
                                PublishToy(toyBase,1,1,0);
                        } else if(toyAngleAccum>=.045 ||
                                  Math.Abs(sqX-pubSquashX)>=.015 ||
                                  Math.Abs(sqY-pubSquashY)>=.015 ||
                                  Math.Abs(AngleDelta(toyTailAngle,pubTailAngle))>=.05 ||
                                  Math.Abs(toyTailCurl-pubTailCurl)>=.045) {
                            PublishToy(toyBase,sqX,sqY,sqAngle);
                        }
                    }
                    if(WalkRoute(dt,scale)) {
                        if(++catches%5==0) {
                            double x=Bound(X+(X<landing.X?-36:36)*scale,area.Left+60*scale,area.Right-60*scale);
                            Route(Activity.BackOff,x,Y,0,.62);
                        } else PrepareBat(landing,scale,area);
                    }
                    break;
                case Activity.BackOff:
                    if(WalkRoute(dt,scale)) BeginDaily(p,area,scale);
                    break;
                default: return false;
            }
            return true;
        }
    }
}
