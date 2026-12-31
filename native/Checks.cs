using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using SkiaSharp;

namespace CatCursorLite
{
    // Synthetic input only. Use the same Step and Draw paths as the overlay.
    sealed partial class Motion
    {
        static void Check(bool ok,string detail)
        {
            if(!ok) throw new InvalidDataException(detail);
        }

        public void VerifyAnimalGait()
        {
            const int frames=96;
            Joint[] previous=new Joint[4];
            for(int gait=1;gait<=2;gait++) {
                float step=(float)AnimalStride(gait-1)/frames;
                for(int direction=0;direction<8;direction++) {
                    double angle=direction*Math.PI/4;
                    Joint travel=Twist(new Joint(0,0,step),angle);
                    int contacts=0,flight=0;
                    for(int frame=0;frame<=frames;frame++) {
                        Clip(gait,frame/(double)frames,angle);
                        Joint expression;
                        Joint[] pose=FacePose(out expression);
                        bool airborne=true;
                        for(int leg=0;leg<4;leg++) {
                            Joint foot=pose[11+leg*5];
                            float ground=AnimalStand(leg).Y;
                            Check(foot.Y>=ground-.001f && foot.Length<100,"Invalid paw "+BreedKey);
                            if(foot.Y<=ground+.0001f) {
                                airborne=false;
                                if(frame>0 && previous[leg].Y<=ground+.0001f) {
                                    Check((foot-previous[leg]+travel).Length<.03f,"Stance slide "+BreedKey);
                                    contacts++;
                                }
                            }
                            if(breed.Kind==AnimalKind.Rabbit && leg%2==1)
                                Check(Math.Abs(foot.Y-previous[leg-1].Y)<.001f,"Unpaired bound");
                            previous[leg]=foot;
                        }
                        if(airborne) flight++;
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check(Math.Abs((pose[k]-pose[k-1]).Length-breed.TailLength/12)<.01f,
                                "Tail joint length "+BreedKey);
                    }
                    Check(contacts>60,"Insufficient stance "+BreedKey);
                    if(breed.Kind==AnimalKind.Rabbit) Check(flight>20,"Missing flight");
                }
            }
        }

        public void SampleAnimalAction(string name,double u,double time)
        {
            clock=time;
            LifeFx=new Joint();
            if(name=="roll") {
                Pose(clock/4,0,0,0,0);
                Apply(Roll,u,0,1);
            } else DailyPose(name,u,1);
        }

        public Joint PreviewIndependent(int scene,double seconds)
        {
            clock=seconds;
            LifeFx=new Joint();
            double u=seconds/3.5;
            if(scene<2) {
                string action=scene==0?"purr360":"rubRight";
                SampleAnimalAction(action,Math.Min(1,seconds/ActionSeconds(action)),seconds);
            } else if(scene==2) {
                batDirection=u<.5?1:-1;
                batClip=u<.5?"bat1_0":"bat-1_1";
                yaw=batDirection*1.25;
                Pose(clock/4,0,yaw,0,0);
                double t=(seconds%1.75-.15)/ActionSeconds(batClip);
                AnimalBat(t<=1?t:1-Smooth((t-1)/1.4));
                Joint target=BatTarget();
                double flight=Bound((t-1)*ActionSeconds(batClip),0,1);
                return target+new Joint((float)(batDirection*flight*106),(float)(50*Math.Abs(Math.Sin(6*flight))*(1-flight)),0);
            } else if(scene==3) {
                Joint anchor,expr;
                float open;
                yaw=CarryYaw(0);
                SampleCarry(0,.8,.55,seconds/(.44*MotionTempo)%1,J,out anchor,out open,out expr);
                Expression=expr; Open=open;
                return anchor;
            } else {
                yaw=1.48*Math.Cos(u*2*Math.PI);
                SampleCenteredSeat(seconds/ActionSeconds("sit"),yaw);
            }
            return new Joint();
        }

        public void PreviewDizzy(double time)
        {
            if(time==0) Stun(0);
            Step(new Point(800,625),time,1.0/30,1,new Rectangle(0,0,1600,1200),false);
        }

        public void VerifyAnimalActions()
        {
            Joint[] last=new Joint[J.Length];
            bool first=true;
            foreach(string action in new[]{"lieDown","sleepSide","sleepBack","wake","wash","stretch","roll"}) {
                for(int frame=0;frame<=96;frame++) {
                    double u=frame/96.0;
                    SampleAnimalAction(action,u,u*4);
                    Joint expression;
                    Joint[] pose=FacePose(out expression);
                    if(!first && frame==0 && action!="roll")
                        for(int k=0;k<28;k++)
                            Check((pose[k]-last[k]).Length<.1f,"Rest seam "+BreedKey+" "+action+" "+k);
                    if(action.StartsWith("sleep")) Check(Open==0,"Sleeping eyes "+BreedKey);
                    for(int k=0;k<pose.Length;k++) {
                        Check(pose[k].Length<150,"Invalid action "+BreedKey);
                        if(frame>0 && k<28)
                            Check((pose[k]-last[k]).Length<9,"Action jump "+action+" "+BreedKey+" "+k);
                    }
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((pose[k]-pose[k-1]).Length-breed.TailLength/12)<.01f,"Action tail "+BreedKey);
                    if(action=="roll" && frame==48) Check(pose[6].Y<-.7f,"Incomplete roll "+BreedKey);
                    Array.Copy(pose,last,pose.Length);
                    first=false;
                }
            }
        }

        // Use only on a disposable, single-breed verification instance.
        public void VerifyIndependentMotion()
        {
            Check(breed.Kind!=AnimalKind.Cat,"Animal isolation requires a non-cat");
            clips.Clear();
            actions=null;
            lengths=null;
            Array.Clear(keys,0,keys.Length);
            Array.Clear(tails,0,tails.Length);
            VerifyAnimalGait();
            var area=new Rectangle(0,0,2560,1440);
            foreach(double scale in new[]{.72,1.0,1.85})
                foreach(int x in new[]{16,2544})
                    foreach(int y in new[]{18,680}) {
                        Reset(); X=900; Y=720;
                        Point p=new Point(x,y);
                        PrepareBat(p,scale,area);
                        for(int f=0;f<160 && activity!=Activity.Flight;f++) {
                            elapsed+=1.0/60;
                            PlayStep(p,f/60.0,1.0/60,scale,area);
                        }
                        Joint paw=J[batDirection>0?16:11];
                        Check(activity==Activity.Flight && Length(X+scale*paw.X-x,Y+scale*Project(paw)-y)<.01,
                            "Missed yarn "+BreedKey);
                    }
            Reset();
            var dest=new Joint[J.Length];
            for(int d=0;d<8;d++) {
                Joint first=new Joint();
                for(int f=0;f<=60;f++) {
                    Joint anchor,expr;
                    float open;
                    SampleCarry(d,.85,.7,f/60.0,dest,out anchor,out open,out expr);
                    Check((anchor-(dest[11]+dest[16])*.5f).Length<.001,"Carry contact "+BreedKey);
                    if(f==0) first=dest[21];
                    if(f==15) Check((first-dest[21]).Length>1,"Frozen carry "+BreedKey);
                    if(f==60) Check((first-dest[21]).Length<.01,"Carry loop "+BreedKey);
                    double angle=d*Math.PI/4;
                    SampleCenteredSeat(f/60.0,angle);
                    Check(Math.Abs(AngleDelta(angle,Math.Atan2(J[7].X,J[7].Z)))<.001,"Seat heading "+BreedKey);
                }
            }
            for(int f=0;f<=60;f++) {
                double progress=f/60.0;
                BuildFelineCrouchPose(.85,(float)progress);
                Check(Math.Abs(J[11].Y-AnimalStand(0).Y)<.01,"Jump crouch foot slide "+BreedKey);
                BuildFelineAirborneLeapPose(.85,progress);
                if(f==30) Check(J[21].Y>AnimalStand(2).Y+3,"Missing hind tuck "+BreedKey);
            }
            foreach(string suffix in new[]{"","Low"}) {
                DailyPose("rub"+suffix,.45,1);
                Joint left=J[4];
                DailyPose("rubRight"+suffix,.45,1);
                Check(left.X<-1 && Math.Abs(left.X+J[4].X)<.01,"Rub symmetry "+BreedKey);
            }
            Reset();
        }

        public void VerifyAnimalInteractions()
        {
            var area=new Rectangle(0,0,2560,1440);
            VerifyTugChanges(area);
            foreach(string name in new[]{"rub","rubRight","rubLow","rubRightLow","loading","meow","talk","yawn","tilt","loaf","knead","hunt","pounce","chase","belly","dream","purr360"}) {
                Reset();
                Joint initial=new Joint();
                float motionRange=0;
                for(int frame=0;frame<=120;frame++) {
                    SampleAnimalAction(name,frame/120.0,frame/30.0);
                    Joint expression;
                    var pose=FacePose(out expression);
                    for(int k=0;k<pose.Length;k++)
                        Check(pose[k].Length<160,"Invalid joint "+name+" "+BreedKey);
                    if(frame==0) initial=pose[4];
                    motionRange=Math.Max(motionRange,(pose[4]-initial).Length);
                }
                Check(motionRange>.25f,"Static daily pose "+name+" "+BreedKey);
            }
            const double dt=1.0/60;
            for(int direction=0;direction<8;direction++) {
                Reset(); X=860; Y=630;
                Point p=new Point(900,650);
                Step(p,0,dt,1,area,false);
                Press("L",p,0,17);
                for(int i=1;i<=72;i++) {
                    int target=i<=36?direction:(direction+4)%8;
                    double a=target*Math.PI/4;
                    p.Offset((int)Math.Round(9*Math.Cos(a)),(int)Math.Round(9*Math.Sin(a)));
                    Step(p,i*dt,dt,1,area,false);
                    Joint ex; Joint[] dp=FacePose(out ex);
                    if(i==34 || i==70) {
                        Joint center=(dp[11]+dp[16])*.5f;
                        Check(sector==target && Length(X+center.X-p.X,Y+Project(center)-p.Y)<.1,
                              "Grip drift "+BreedKey+" sector "+direction);
                    }
                    for(int k=0;k<dp.Length;k++) Check(dp[k].Length<155,"Invalid grip "+BreedKey);
                }
                Release(p,72*dt);
                Check(recoil,"Missing recoil "+BreedKey);
                for(int i=73;i<=108;i++) Step(p,i*dt,dt,1,area,false);
                Check(!recoil && !Pulling && returning==0,"Grip stuck "+BreedKey);
            }
            Reset(); X=800; Y=640;
            Point point=new Point(800,660);
            Step(point,0,dt,1,area,false);
            RequestAnimalAction("purr360");
            bool seen=false;
            for(int i=1;i<=300;i++) {
                Step(point,i*dt,dt,1,area,false);
                if(activity==Activity.Daily && daily=="purr360") {
                    if(breed.Kind==AnimalKind.Hamster) seen|=J[11].Y>30;
                    else if(breed.Kind==AnimalKind.Rabbit) seen|=J[21].Y>14;
                    else seen|=J[7].Z<-.5f;
                }
            }
            Check(seen,"Missing signature action "+BreedKey);
            // Repeated circles should return to the same head direction.
            Reset(); X=800; Y=600;
            Point dragAt=new Point(820,610);
            Step(dragAt,0,dt,1,area,false);
            Press("L",dragAt,0,17);
            Joint firstHeading=new Joint();
            for(int i=0;i<25;i++) {
                double a=(i%8)*Math.PI/4;
                for(int f=1;f<=18;f++) {
                    dragAt.Offset((int)Math.Round(9*Math.Cos(a)),(int)Math.Round(9*Math.Sin(a)));
                    Step(dragAt,(18*i+f)*dt,dt,1,area,false);
                }
                if(i==0) firstHeading=J[7].Unit;
                if(i%8==0) Check(Dot(firstHeading,J[7].Unit)>.95,"Grip neck drift "+BreedKey);
            }
            Release(dragAt,7.51);
            Reset(); X=800; Y=640;
            Stun(6);
            bool stars=false;
            for(int n=0;n<238;n++) {
                Step(point,6+n*dt,dt,1,area,false);
                stars|=Dizzy>.9f && Stars>.9f;
                Joint ex; var dp=FacePose(out ex);
                for(int k=0;k<dp.Length;k++) Check(dp[k].Length<155,"Invalid spin "+BreedKey);
            }
            Check(stars && !Stunned && Stars<.01f,"No dizzy recovery "+BreedKey);
        }

        public void VerifyAnimalStrikes()
        {
            var area=new Rectangle(0,0,1920,1080);
            VerifyMovingTaps(new Rectangle(0,0,2560,1440));
            // Isolate the paw motion from the approach and the camera turn.
            for(int paw=0;paw<3;paw++) {
                yaw=.83;
                Pose(0,0,yaw,0,0);
                Joint[] stand=(Joint[])J.Clone();
                AnimalStrike(paw,.18,1);
                for(int leg=0;leg<4;leg++) {
                    int k=11+leg*5;
                    if(leg<2 && (paw==leg || paw==2))
                        Check(J[k].Y>stand[k].Y+8,"Missing paw lift "+BreedKey);
                    else Check((J[k]-stand[k]).Length<.001f,"Supporting paw drift "+BreedKey);
                }
                Pose(0,0,yaw,0,0);
                AnimalStrike(paw,1,1);
                for(int i=0;i<28;i++)
                    Check((J[i]-stand[i]).Length<.001f,"Paw recovery seam "+BreedKey);
            }
            string[] buttons={"L","R","M"};
            foreach(int hz in new[]{30,60,120}) for(int d=0;d<8;d++) {
                double angle=d*Math.PI/4,dt=1.0/hz,scale=d%2==0?1:1.65;
                Point point=new Point(960,540);
                Reset();
                X=point.X-56*Math.Sin(angle)*scale;
                Y=point.Y-(56*CameraSin*Math.Cos(angle)-4)*scale;
                int prior=Hits;
                for(int frame=1;frame<=hz;frame++) {
                    int index=(frame-1)/(hz/10);
                    if(index<3 && (frame-1)%(hz/10)==0)
                        Press(buttons[index],point,(frame-1)*dt,0);
                    int before=Hits;
                    Step(point,frame*dt,dt,scale,area,false);
                    Joint expression;
                    Joint[] p=FacePose(out expression);
                    if(before==Hits) continue;
                    int paw=before-prior;
                    Joint spot=paw==0?p[11]:paw==1?p[16]:(p[11]+p[16])*.5f;
                    double error=Length(X+spot.X*scale-point.X,Y+Project(spot)*scale-point.Y);
                    Check(paw==strike.Paw && error<.05 && ImpactPoint==point,
                        "Missed paw contact "+BreedKey+" "+paw+" "+error);
                    if(paw==2) Check((p[11]-p[16]).Length>=breed.PawR*2,"Overlapping paws "+BreedKey);
                }
                Check(Hits==prior+3 && !striking,"Incomplete strike recovery "+BreedKey);
            }
        }

        public void VerifyAnimalChase()
        {
            var area=new Rectangle(0,0,1600,1000);
            Reset(); X=640; Y=480;
            const double dt=1.0/60;
            double farthest=0;
            for(int i=0;i<300;i++) {
                Point target=i<75?new Point(1050,480):i<140?new Point(1010,220):
                    i<210?new Point(440,650):new Point(720,560);
                Step(target,(i+1)*dt,dt,1,area,false);
                farthest=Math.Max(farthest,X);
                Joint expression;
                Joint[] pose=FacePose(out expression);
                for(int k=0;k<pose.Length;k++)
                    Check(pose[k].Length<200,"Invalid chase joint "+BreedKey);
                for(int k=TailBase+1;k<=TailTip;k++)
                    Check(Math.Abs((pose[k]-pose[k-1]).Length-breed.TailLength/12)<.01f,
                        "Invalid chase tail "+BreedKey);
            }
            Check(farthest>900 && Math.Abs(X-720)<120 && Math.Abs(Y-560)<120,"Chase failed "+BreedKey);
        }

        void VerifyGaze(Rectangle area,Renderer renderer)
        {
            // Project the displayed head and eye rotation back to the screen.
            // Include an upward turn and a reversal from the initial rightward gap.
            foreach(double scale in new[]{.95,1.4})
            for(int i=0;i<10;i++) {
                Reset(); X=800; Y=700;
                double a=i*Math.PI/4;
                double vx=i==8?0:i==9?-2:5*Math.Cos(a);
                double vy=i==8?-1:i==9?0:5*Math.Sin(a);
                for(int n=0;n<=154;n++) {
                    int t=Math.Min(n,80);
                    Point p=new Point(800+(int)Math.Round((56+t*vx)*scale),
                                      700+(int)Math.Round((12+t*vy)*scale));
                    Step(p,n/60.0,1.0/60,scale,area,false);
                    if(n!=154 && !(n==80 && i<8)) continue;
                    double error=GazeError(p,scale);
                    Check(Math.Abs(error)<8*Math.PI/180,"Gaze error in degrees "+error*180/Math.PI+
                          " on path "+i+" at frame "+n+" scale "+scale);
                }
            }

            // Follow a rightward stroke with a vertical one. A face that
            // drifts under the pointer here would trigger an unintended dodge.
            Reset(); X=575; Y=678;
            using(var tile=new SKBitmap(320,320))
            using(var canvas=new SKCanvas(tile)) {
                for(int n=0;n<=182;n++) {
                    double t=n/60.0;
                    var p=new Point(631+(int)Math.Round(240*Smooth((t-.33)/1.1)),
                                    690-(int)Math.Round(120*Smooth((t-1.87)/.93)));
                    int x=p.X-(int)Math.Round(X)+160,y=p.Y-(int)Math.Round(Y)+160;
                    bool over=n>0 && tile.GetPixel(x,y).Alpha>180 && renderer.OnBody(x,y);
                    Step(p,t,1.0/60,1,area,over);
                    Check(dodging==0,"Spurious dodge on upward turn");
                    canvas.Clear(SKColors.Transparent);
                    renderer.Draw(canvas,this,160+(float)(X-Math.Round(X)),160+(float)(Y-Math.Round(Y)),1);
                }
            }
        }

        void VerifyTurns(Rectangle area)
        {
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.95,1.4})
            foreach(int sign in new[]{-1,1})
            foreach(bool inPlace in new[]{false,true}) {
                Reset(); X=500; Y=400;
                double dt=1.0/hz;
                var start=new Point(500+(int)(sign*56*scale),400);
                var end=new Point(500-(int)(sign*116*scale),400);
                for(int i=0;i<hz/2;i++) Step(start,i*dt,dt,scale,area,false);
                double initialX=X,initialYaw=yaw,bend=0,plantedTime=0;
                int lifted=0;
                for(int i=0;i<hz;i++) {
                    double oldX=X,oldYaw=yaw;
                    Joint left=J[11],right=J[16];
                    if(inPlace) {
                        // Isolate rotation from all forward stride input.
                        pointerX=end.X; pointerY=end.Y;
                        clock+=dt;
                        AnimateStride(0,0,dt);
                    } else Step(end,1+i*dt,dt,scale,area,false);
                    Check(Math.Abs(AngleDelta(yaw,oldYaw))<=16*dt,"Turn snapped");
                    Joint shoulders=J[8]-J[13],hips=J[18]-J[23];
                    double twist=AngleDelta(Math.Atan2(shoulders.X,shoulders.Z),Math.Atan2(hips.X,hips.Z));
                    bend=Math.Max(bend,-sign*twist);
                    if(Math.Abs(AngleDelta(yaw,initialYaw))>=Math.PI/2) continue;
                    Check(Math.Abs(X-initialX)<10*scale,"Slid backwards before turning");
                    double dx=(X-oldX)/scale;
                    double slip=Math.Min(Length(J[11].X-left.X+dx,J[11].Z-left.Z),
                                         Length(J[16].X-right.X+dx,J[16].Z-right.Z));
                    if(slip<65*dt) plantedTime+=dt;
                    for(int n=0;n<4;n++) {
                        int k=8+5*n;
                        if(J[k+3].Y>6.5) lifted|=1<<n;
                        Check(J[k+3].Y>=4.3 && (J[k+2]-J[k]).Length<25,"Turn leg stretched or sank");
                    }
                }
                Check(lifted==15 && plantedTime>=.05 && bend>.25,"Missing steps or spine bend in reversal");
                Check(Resting && Math.Abs(AngleDelta(yaw,-initialYaw))<.02,"Turn did not settle");
            }
        }

        void VerifyDodgeRecovery(Rectangle area)
        {
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.95,1.4})
            foreach(bool jump in new[]{false,true})
            foreach(int test in new[]{0,1,2,3}) {
                Reset(); X=800; Y=600;
                double dt=1.0/hz,now=0;
                var p=new Point(800,600-(int)Math.Round(30*scale));
                Step(new Point(p.X+(jump?80:2),p.Y),now,dt,scale,area,false);
                for(int i=0;i<hz && !rejoining;i++) Step(p,now+=dt,dt,scale,area,i<hz*.2);
                Check(rejoining && fast==jump,"Did not land after avoidance");
                double x=X,y=Y;
                if(test!=0) {
                    int wait=test==3?hz*2:hz;
                    for(int i=0;i<wait;i++) Step(p,now+=dt,dt,scale,area,false);
                    Check(Length(X-x,Y-y)<.01 && (Resting || Living),"Drifted from the dodge landing");
                }
                if(test==2) {
                    var far=new Point(300,p.Y);
                    Step(far,now+=dt,dt,scale,area,false);
                    Check(x-X>500*dt,"Dodge limited a real sweep");
                    for(int i=0;i<hz/2;i++) Step(far,now+=dt,dt,scale,area,false);
                    Check(Length(X-far.X,Y-far.Y)<65*scale,"Did not resume pursuit");
                    continue;
                }
                // One pixel either immediately after landing or after an idle
                // frame. A long held offset must not become a one-frame leap.
                var nudge=new Point(p.X+1,p.Y);
                bool walking=false;
                for(int i=0;i<hz*2;i++) {
                    double elapsed=i==0 && test==1?1.0/24:dt;
                    double ox=X,oy=Y;
                    Step(nudge,now+=elapsed,elapsed,scale,area,false);
                    double distance=Length(X-ox,Y-oy)/scale;
                    Check(distance<=101*elapsed,"Snapped back after a one-pixel nudge");
                    if(distance>.05 && moveWeight>.2) walking=true;
                }
                bool close=test==3 && Length((nudge.X-x)/scale,(nudge.Y-y)/scale+26)<=WatchRadius;
                Check(!rejoining && (Resting || Living) && (close || Length(X-nudge.X,Y-nudge.Y)<90.1*scale),
                      "Dodge recovery did not settle");
                if(close) Check(Length(X-x,Y-y)<.01,"Left the watch zone on a nudge");
                else if(jump) Check(walking && Length(X-x,Y-y)>10*scale,"Skipped return stride");
            }
        }

        void VerifySlowMotion(Rectangle area)
        {
            // Reproduce stair-stepped cursor coordinates, including unchanged
            // frames. A perfectly smooth floating-point path hides the jitter.
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.95,1.4})
            foreach(int rate in new[]{8,18,40})
            foreach(double slope in new[]{0,.36,-.36}) {
                Reset(); X=500; Y=400;
                double dt=1.0/hz,initial=X;
                for(int i=0;i<=hz*5;i++) {
                    double x=rate*i*dt,angle=yaw,weight=moveWeight;
                    Joint head=J[4],tail=J[40];
                    var p=new Point(556+(int)x,400+(int)(x*slope));
                    Step(p,i*dt,dt,scale,area,false);
                    if(i<hz) continue;
                    Check(Math.Abs(AngleDelta(yaw,angle))<2.5*dt,"Low-speed heading jitter");
                    Check(Math.Abs(moveWeight-weight)<5*dt,"Low-speed gait jitter");
                    Check((J[4]-head).Length<85*dt && (J[40]-tail).Length<520*dt,"Head or tail snapped");
                }
                Check(X>initial+3*rate,"Slow movement was filtered out");
            }
        }

        void VerifyEars(Rectangle area)
        {
            // Check the actual presentation pose throughout double clicks,
            // including the two paw strikes and the return to idle.
            var p=new Point(800,600);
            foreach(int hz in new[]{30,60,120})
            for(int direction=0;direction<8;direction++) {
                Reset();
                double a=direction*Math.PI/4,dt=1.0/hz;
                X=p.X-48*Math.Sin(a); Y=p.Y+4-18*Math.Cos(a);
                for(int n=0;n<=hz*1.5;n++) {
                    if(n==1 || n==hz/5+1) Press("L",p,(n-1)*dt,0);
                    Step(p,n*dt,dt,1,area,false);
                    Joint face;
                    var display=FacePose(out face);
                    var left=new Renderer.EarFrame(display,0);
                    var right=new Renderer.EarFrame(display,1);
                    Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.05f,"Ear roots drifted apart");
                    Check(Math.Abs((left.Tip-left.Root).Length-20.046f)<.05f &&
                          Math.Abs((right.Tip-right.Root).Length-20.046f)<.05f,"Ear length changed");
                    if(Meow>.95f) {
                        Check((display[EarStart]-J[EarStart]).Length<.071f &&
                              (display[EarStart+1]-J[EarStart+1]).Length<.071f,"Meow displaced ear angles");
                    }
                }
                Check(Meow==0,"Meow did not end");
            }
        }

        void VerifyExpressions(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;
            var p=new Point(800,600);
            using(var sheet=new SKBitmap(1280,656))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(320,328))
            using(var c=new SKCanvas(tile)) {
                g.Clear(new SKColor(230,222,214));
                for(int i=0;i<8;i++) {
                    Reset();
                    X=800; Y=586;
                    Pose(i==1?.9:0,0,0,0,0);
                    if(i==1) Check(Open<.01,"Blink did not close");
                    if(i==2) {
                        Press("L",p,0,15);
                        for(int n=1;n<=35;n++) Step(new Point(800,660),n*dt,dt,1,area,false);
                        Check(Expression.X>.4 && Expression.Y>.2,"Tug expression missing");
                    } else if(i==3) {
                        Apply(Spin,.4,0,1);
                        Check(Dizzy>.5 && Expression.Z>0,"Missing eye spiral phase");
                    } else if(i>=4) {
                        double a=i==4?0:i==5?Math.PI/2:i==6?-Math.PI/2:Math.PI;
                        X=800-48*Math.Sin(a); Y=604-18*Math.Cos(a);
                        Step(p,0,dt,1,area,false);
                        for(int n=1;n<=42;n++) {
                            if(n==1 || n==13) Press("L",p,(n-1)*dt,0);
                            Step(p,n*dt,dt,1,area,false);
                        }
                        Joint face;
                        var display=FacePose(out face);
                        Check(face.X>.95 && face.Y>.85 && display[4].Y>J[4].Y+4,"Meow did not lift head or smile");
                        Check((display[11]-J[11]).Length==0 && (display[40]-J[40]).Length==0,"Meow moved paw or tail");
                    }
                    c.Clear(SKColors.Transparent);
                    renderer.Draw(c,this,160,i==2?182:i<4?232:276,2);
                    g.DrawBitmap(tile,(i%4)*tile.Width,(i/4)*tile.Height);
                    int reds=0,amber=0;
                    for(int row=0;row<tile.Height;row++) for(int col=0;col<tile.Width;col++) {
                        SKColor px=tile.GetPixel(col,row);
                        if(px.Alpha<220) continue;
                        if(px.Red>110 && px.Green<90 && px.Blue<100) reds++;
                        if(px.Red>140 && px.Green>105 && px.Blue<95) amber++;
                    }
                    if(i==7) Check(reds==0 && amber==0,"Face visible through back of head");
                    else Check(amber>10,"Missing eye strokes");
                    if(i>=4 && i<7) Check(reds>25,"Open mouth was not rendered");
                    if(i<2) Check(reds==0,"Mouth stayed open at rest");
                    if(i==2) {
                        Release(p,1);
                        for(int n=0;n<10;n++) Step(p,1+n*dt,dt,1,area,false);
                        Check(Expression.Length==0,"Tug expression lingered");
                    }
                }
                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".expressions.png")) png.SaveTo(stream);
            }
        }

        void VerifyFeedback(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;
            const float scale=1.4f;
            var p=new Point(800,600);
            Reset(); X=752; Y=604;
            Press("L",p,0,0);
            Press("L",p,.321,0);
            Step(p,.55,dt,scale,area,false);
            Check(Meow==0,"Late second click produced a bubble");
            using(var sheet=new SKBitmap(1080,500))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(270,250))
            using(var c=new SKCanvas(tile)) {
                g.Clear(new SKColor(230,222,214));
                for(int i=0;i<8;i++) {
                    Reset();
                    double a=(i%4)*Math.PI/2;
                    X=p.X-48*scale*Math.Sin(a); Y=p.Y+scale*(4-18*Math.Cos(a));
                    Step(p,0,dt,scale,area,false);
                    string button=i==1?"R":i==2?"M":"L";
                    Press(button,p,0,0);
                    for(int n=1;n<=90;n++) {
                        if(i>=4 && n==13) Press("L",p,12*dt,0);
                        Step(p,n*dt,dt,scale,area,false);
                        if(n<6) Check(Impact==0,"Impact preceded contact");
                        if(n==6 || (i>=4 && n==18))
                            Check(Impact==1 && BothPaws==(i==2) && ImpactPoint==p,"Impact missed the paw");
                        if(i<4) Check(Meow==0,"Single click produced a bubble");
                        if(n==16) Check(Impact==0,"Impact lasted too long");
                        if(n!=(i<4?6:24+(i-4)*9)) continue;
                        if(i>=4) Check(Meow>.99,"Double click missed the bubble");
                        c.Clear(SKColors.Transparent);
                        float y=i==7?127:183;
                        renderer.Draw(c,this,135,y,scale);
                        Check(renderer.OnBody(135+J[4].X*scale,y+(float)Project(J[4])*scale),"Head hit test");
                        if(i>=4) {
                            int opaque=0;
                            for(int row=0;row<60;row++) for(int col=0;col<270;col++)
                                if(tile.GetPixel(col,row).Alpha>200 && !renderer.OnBody(col,row)) opaque++;
                            Check(opaque>450,"Missing or clipped bubble");
                        } else {
                            int rays=0;
                            for(int row=135;row<228;row++) for(int col=25;col<245;col++) {
                                SKColor pixel=tile.GetPixel(col,row);
                                if(pixel.Alpha>190 && pixel.Red>=35 && pixel.Red<50 &&
                                    !renderer.OnBody(col,row)) rays++;
                            }
                            Check(rays>=6,"No visible impact rays");
                        }
                        g.DrawBitmap(tile,(i%4)*270,(i/4)*250);
                    }
                    Check(Impact==0 && Meow==0 && Resting,"Feedback did not clear");
                }
                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".feedback.png")) png.SaveTo(stream);
            }
        }

        void VerifyWords(Renderer renderer,string file)
        {
            var seen=new System.Collections.Generic.HashSet<string>();
            var samples=new System.Collections.Generic.HashSet<int>();
            Pose(0,0,0,0,0);
            using(var sheet=new SKBitmap(1100,520))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(220,260))
            using(var c=new SKCanvas(tile)) {
                for(int n=0;n<replies.Length;n++) {
                    double now=n*2;
                    LeftDown(now); LeftDown(now+.15);
                    string word=BubbleWord;
                    Check(seen.Add(word),"Repeated caption before completing the vocabulary");
                    LeftDown(now+.3); LeftDown(now+.45);
                    Check(BubbleWord==word,"Rapid clicks flickered between captions");
                    for(int f=0;f<3;f++) {
                        UpdateFeedback(now+.75+f/7.0);
                        Check(Meow>.99 && BubbleWord==word,"Caption changed during playback");
                        c.Clear(new SKColor(230,222,214));
                        renderer.Draw(c,this,110,222,1.55f);
                        // Compare only the interior of the bubble. Missing
                        // lettering or overlapping words must not look alike.
                        int hash=17,ink=0;
                        for(int y=20;y<66;y++) for(int x=66;x<154;x++) {
                            int red=tile.GetPixel(x,y).Red;
                            if(red<80) ink++;
                            hash=unchecked(hash*31+red);
                        }
                        Check(ink>100 && samples.Add(hash),"Missing or duplicate speech frame: "+word);
                        if(f==n%3) g.DrawBitmap(tile,n%5*220,n/5*260);
                    }
                    UpdateFeedback(now+1.75);
                }
                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".words.png")) png.SaveTo(stream);
            }
            for(int n=0;n<20;n++) {
                string before=BubbleWord;
                daily=n%2==0?"talk":"meow";
                Enter(n%2==0?Activity.Daily:Activity.Greet);
                Check(seen.Contains(BubbleWord) && BubbleWord!=before,"Missing or repeated idle word");
                string chosen=BubbleWord;
                DailyPose(daily,.4,1);
                DailyPose(daily,.5,1);
                Check(LifeFx.Z>.1 && BubbleWord==chosen,"Idle speech changed mid-clip");
            }
        }

        void VerifyMovingTaps(Rectangle area)
        {
            string[] buttons={"L","R","M"};
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.95,1.4})
            for(int direction=0;direction<8;direction++) {
                Reset(); X=900; Y=650;
                double dt=1.0/hz,a=direction*Math.PI/4;
                Func<int,Point> path=delegate(int n) {
                    double d=scale*(56+360*n*dt);
                    return new Point(900+(int)Math.Round(d*Math.Cos(a)),650+(int)Math.Round(d*Math.Sin(a)));
                };
                for(int n=0;n<=hz/2;n++) Step(path(n),n*dt,dt,scale,area,false);
                int start=Hits,landed=0;
                for(int n=hz/2+1;n<=hz*2;n++) {
                    int since=n-1-hz/2;
                    if(since<3*hz/10 && since%(hz/10)==0)
                        Press(buttons[since/(hz/10)],path(n-1),(n-1)*dt,0);
                    // The cursor already moved between the button event and
                    // this frame. Keep moving through lift, contact and release.
                    Step(path(Math.Min(n,hz)),n*dt,dt,scale,area,false);
                    if(Hits==start+landed) continue;
                    Check(landed<3 && strike.Paw==landed && Impact==1 &&
                          ImpactPoint==path(hz/2+landed*(hz/10)),"Moving tap missed its original point");
                    Check(Math.Abs(n*dt-(.6+.1*landed))<dt+.001,"Moving tap cadence");
                    Joint foot=landed==0?J[11]:landed==1?J[16]:(J[11]+J[16])*.5f;
                    Check(Length((ImpactPoint.X-X)/scale-foot.X,(ImpactPoint.Y-Y)/scale-Project(foot))<8,
                          "Impact is disconnected from the moving paw");
                    landed++;
                }
                Check(landed==3 && !striking && taps.Count==0 && Resting,"Lost a tap while moving");
                Check(Length(X-path(hz).X,Y-path(hz).Y)<100*scale,"Did not catch up after moving clicks");
            }

            // The second press can arrive before the first paw lands.
            Reset(); X=500; Y=400;
            Point first=new Point(556,400),second=new Point(580,400),end=new Point(920,400);
            Step(first,0,1.0/60,1,area,false);
            int prior=Hits;
            Press("L",first,0,0);
            for(int n=1;n<=40;n++) {
                if(n==4) Press("R",second,.05,0);
                Step(n<=3?second:end,n/60.0,1.0/60,1,area,false);
                if(n==6) Check(Hits==prior+1 && ImpactPoint==first,"New press interrupted the lift");
                if(n==12) Check(Hits==prior+2 && ImpactPoint==second,"Second tap lost after a flick");
            }
            Check(Hits==prior+2 && end.X-X<65 && !striking,"Pursuit stalled after overlapping taps");

            // A click during a fast sweep can be out of reach on the first frame.
            Reset(); X=500; Y=400;
            Step(first,0,1.0/60,1,area,false);
            Press("M",end,0,0);
            for(int n=1;n<=40;n++) Step(new Point(1160,400),n/60.0,1.0/60,1,area,false);
            Check(Hits==prior+3 && BothPaws && ImpactPoint==end && X>1095,"Missed a distant moving tap");

            // Clicking at the very top of the screen must keep the cat inside monitor
            // bounds during the strike and never flash/snap back down after landing.
            foreach(double s in new[]{.72,.95,1.25}) {
                Reset(); X=800; Y=92*s;
                Point topPt=new Point(800,2);
                Step(topPt,0,1.0/60,s,area,false);
                int beforeTop=Hits;
                Press("L",topPt,0,0);
                double minY=Y,maxJump=0;
                for(int n=1;n<=60;n++) {
                    double prevY=Y;
                    Step(topPt,n/60.0,1.0/60,s,area,false);
                    minY=Math.Min(minY,Y);
                    maxJump=Math.Max(maxJump,Math.Abs(Y-prevY));
                    Check(Y>=area.Top+92*s-.01,"Top-edge strike pushed cat above monitor bounds");
                }
                Check(Hits==beforeTop+1 && maxJump<1 && Math.Abs(Y-92*s)<1,"Top-edge strike flashed back or missed tap");
                // Offset click along the top strip (e.g., after a top-edge dodge) must still be reachable.
                Reset(); X=800-75*s; Y=92*s;
                Step(topPt,0,1.0/60,s,area,false);
                int beforeOff=Hits;
                Press("L",topPt,0,0);
                for(int n=1;n<=40;n++) {
                    Step(topPt,n/60.0,1.0/60,s,area,false);
                    Check(Y>=area.Top+92*s-.01,"Offset top-edge strike left monitor bounds");
                }
                Check(Hits==beforeOff+1,"Offset top-edge click expired out of reach");
            }
        }

        void VerifyTapTail(Rectangle area)
        {
            Point target=new Point(800,600);
            foreach(int hz in new[]{30,60,120})
            for(int direction=0;direction<8;direction++)
            for(int test=0;test<5;test++) {
                Reset();
                double a=direction*Math.PI/4,dt=1.0/hz;
                X=target.X-48*Math.Sin(a); Y=target.Y-18*Math.Cos(a);
                Step(target,0,dt,1,area,false);
                int start=Hits;
                for(int i=0;i<hz;i++) {
                    double now=1+i*dt;
                    bool chain=test==3;
                    if(i==0 || (chain && i<hz*.6 && i%(hz/10)==0)) {
                        string button=test==2?"M":test==1 || (chain && i/(hz/10)%2!=0)?"R":"L";
                        Press(button,target,now,0);
                    }
                    Joint before=J[TailTip]-J[TailBase];
                    bool chase=test==4 && i>=hz/10+1;
                    Step(chase?new Point(840,600):target,now,dt,1,area,false);
                    Joint after=J[TailTip]-J[TailBase];
                    if(!chase) {
                        Check((after-before).Length<360*dt,"Tail snapped during paw strike or recovery");
                        Check((J[TailBase]-J[0]).Length<15.01,"Tail detached from hips");
                    }
                    for(int j=TailBase;j<TailTip;j++)
                        Check(Math.Abs((J[j+1]-J[j]).Length-52f/12)<.001,"Tail segment changed length");
                }
                Check(Hits-start==(test==3?6:1) && !striking,"Tap timing changed");
            }
        }

        void VerifyRoll(Rectangle area,Renderer renderer,string file)
        {
            const double dt=RollSeconds/32;
            using(var sheet=new SKBitmap(1344,420))
            using(var g=new SKCanvas(sheet)) {
                g.Clear(new SKColor(230,222,214));
                foreach(int sign in new[]{-1,1}) for(int i=0;i<8;i++) {
                    Reset();
                    double a=i*Math.PI/4;
                    X=800-48*Math.Sin(a);
                    Y=600-48*(Math.Cos(a)<0?1:CameraSin)*Math.Cos(a);
                    Step(new Point(800,600),0,dt,1,area,false);
                    Check(Math.Abs(AngleDelta(yaw,a))<.001,"Roll setup did not face the intended direction");
                    float x=84+168*i;
                    if(sign<0) renderer.Draw(g,this,x,123,1.2f);
                    Scroll(120*sign,0);
                    Scroll(120*sign,0);
                    for(int n=1;n<=64;n++) {
                        Step(new Point(800+Math.Min(n,20)*5,600-3*Math.Min(n,20)),n*dt,dt,1,area,false);
                        Check(Math.Abs(rotation+sign*n/32.0)<.001,"Chained wheel direction");
                        if(n!=8 && n!=40) continue;
                        int start=(sign<0?16:48)*Channels;
                        for(int k=0;k<J.Length;k++) {
                            Joint local=actions[Roll][start+k];
                            Joint expected=k<EarStart?Rotate(local,(float)Math.Cos(a),(float)Math.Sin(a)):local;
                            Check((expected-J[k]).Length<.01,"Roll lost initial facing");
                        }
                        if(n==8) renderer.Draw(g,this,x,sign<0?245:370,1.2f);
                    }
                    Check(rolling==0,"Chained rolls did not finish");
                }
                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".roll.png")) png.SaveTo(stream);
            }
        }

        void VerifyAttention(Rectangle area)
        {
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.95,1.4})
            foreach(string key in new[]{"sit","hunt","chase","belly","sleep","dream"}) {
                bool asleep=key=="sleep" || key=="dream";
                double dt=1.0/hz;
                foreach(bool near in new[]{false,true}) {
                    Reset(); X=800; Y=600;
                    var initial=new Point(850,600);
                    Step(initial,0,dt,scale,area,false);
                    daily=key;
                    Enter(key=="sleep"?Activity.Sleep:key=="sit"?Activity.Sit:Activity.Daily);
                    DailyPose(key,.5,scale);
                    double x=X,y=Y,head=J[4].Y,firstStep=0;
                    for(int i=1;i<=hz*2;i++) {
                        double now=i*dt;
                        double a=near?Math.PI*now:0;
                        double dx=near?165*Math.Cos(a):205+60*now;
                        double dy=near?165*Math.Sin(a):10;
                        var p=new Point((int)Math.Round(x+scale*dx),(int)Math.Round(y+scale*(dy-26)));
                        // Several raw input packets can precede one sample.
                        PointerMoved(); PointerMoved();
                        double prior=GazeError(p,scale);
                        Step(p,now,dt,scale,area,false);
                        if(asleep && now<StartleSeconds) {
                            Check(activity==Activity.Startle && Attention==0,"Gaze preceded waking");
                            if(now>.12) Check(Open>.9 && J[4].Y>head+14,"No startled head lift");
                        }
                        if(Length(X-x,Y-y)>.001 && firstStep==0) {
                            firstStep=now;
                            Check(!near && now>=FocusSeconds+(asleep?StartleSeconds:0),"Moved before looking");
                            Check(Math.Abs(prior)<.15,"Eyes missed target before chasing "+key);
                        }
                        if(near && now>.65) Check(activity==Activity.Watch &&
                            Math.Abs(GazeError(p,scale))<.32,"Lost nearby pointer during "+key);
                    }
                    if(near) Check(firstStep==0,"Walked inside observation radius");
                    else Check(firstStep>0 && firstStep<.65 && X>x+180*scale,"Input restarted reaction indefinitely");
                }
            }
            // Tiny excursions across the boundary must not launch a chase.
            const double step=1.0/60;
            Reset(); X=800; Y=600;
            Point start=new Point(850,600);
            for(int i=0;i<150;i++) Step(start,i*step,step,1,area,false);
            Check(activity==Activity.Sit,"Expected idle seat");
            for(int i=0;i<60;i++) {
                var p=new Point(800+(int)WatchRadius+(i%2==0?1:-1),574);
                Step(p,2.5+i*step,step,1,area,false);
                Check(activity==Activity.Watch && X==800 && Y==600,"Chased boundary jitter");
            }
            int before=Hits;
            Press("L",start,3.5,0);
            for(int i=1;i<=8;i++) Step(start,3.5+i*step,step,1,area,false);
            Check(!Living && Hits==before+1 && ImpactPoint==start,"Watch swallowed a click");
            Reset(); X=800; Y=600;
            for(int i=0;i<150;i++) Step(start,i*step,step,1,area,false);
            var close=new Point(740,576);
            for(int i=0;i<100;i++) Step(close,2.5+i*step,step,1,area,false);
            Check(activity==Activity.Sit && X==800 && Y==600,"Did not return to idle after watching");
            // A sustained crossing by one pixel must eventually start pursuit,
            // even after a full stop exactly two body lengths away.
            for(int i=0;i<45;i++) Step(new Point(624,574),4.2+i*step,step,1,area,false);
            Check(activity==Activity.Watch && X==800 && Y==600,"Moved at two body lengths");
            for(int i=0;i<45;i++) Step(new Point(623,574),5+i*step,step,1,area,false);
            Check(X<790,"Did not follow beyond two body lengths");
            Reset();
        }

        void VerifyTugChanges(Rectangle area)
        {
            var start=new Point(800,600);
            foreach(double scale in new[]{.72,.95,1.85})
            foreach(int hz in new[]{30,60,120})
            foreach(int ht in new[]{10,11,12,15,13,14,16,17}) {
                Reset(); X=750; Y=600;
                double dt=1.0/hz,now=0;
                Action<Point> drag=delegate(Point p) { Step(p,now+=dt,dt,scale,area,false); };
                drag(start);
                Press("L",start,now,ht);
                drag(new Point(802,602));
                Check(!Pulling,"Minor border jitter started a tug");
                bool vertical=ht==12 || ht==15;
                bool corner=ht==13 || ht==14 || ht==16 || ht==17;
                int dx=vertical?0:1,dy=vertical?1:0;
                Point end=new Point(start.X+300*dx,start.Y+300*dy);
                for(int i=0;i<hz/3;i++) drag(end);
                int forward=vertical?2:0,reverse=forward+4;
                Check(sector==forward,"Wrong initial tug");
                // Stay on the original side of the mouse-down point throughout.
                // A perpendicular sweep on a straight border must be ignored.
                for(int i=0;i<10;i++) {
                    int jitter=i%2==0?-2:2;
                    int drift=corner?0:i*8;
                    drag(new Point(end.X+dx*jitter+dy*drift,end.Y+dy*jitter+dx*drift));
                    Check(sector==forward,"Jitter or cross-axis movement flipped a tug");
                }
                for(int n=1;n<=10;n++) drag(new Point(end.X-n*dx,end.Y-n*dy));
                Check(sector==reverse,"Small reversal still depends on the press point");
                var back=new Point(end.X-10*dx,end.Y-10*dy);
                for(int n=0;n<hz/4;n++) drag(back);
                Check(sector==reverse && returning==0,"Paused tug lost its new grip");
                if(!vertical) Check(X<back.X,"The cat did not reach the other side of the grip");
                if(corner) {
                    drag(new Point(back.X-10,back.Y+10));
                    Check(sector==3,"Failed to switch from left to down-left");
                    drag(new Point(back.X-10,back.Y+26));
                    Check(sector==2,"Failed to switch from diagonal to down");
                    drag(new Point(back.X-2,back.Y+46));
                    Check(sector==2,"Direction flickered near a sector boundary");
                }
                drag(end);
                Check(sector==(corner?6:forward),"Failed to change direction again");
                if(corner) {
                    // Start from the upward grip and gradually add rightward
                    // movement. A one-pixel sample alone cannot clear the threshold.
                    for(int n=1;n<=10;n++) drag(new Point(end.X+n,end.Y-n));
                    Check(sector==7,"Slow diagonal corner drag failed to accumulate");
                    end.Offset(10,-10);
                }
                Release(end,now);
                for(int n=0;n<hz/4;n++) drag(end);
                Check(!Pulling && edge==0 && returning==0,"Tug stuck after release");
            }
            Reset();
        }

        void VerifyActionDetails(Rectangle area)
        {
            foreach(int hz in new[]{30,60,120}) {
                double dt=1.0/hz,now=0;
                Point p=new Point(800,600);
                Action tick=delegate { Step(p,now+=dt,dt,1,area,false); };
                double fastRecoil=0;
                foreach(bool pause in new[]{false,true}) {
                    Reset(); X=750; Y=600; p=new Point(800,600);
                    tick();
                    Press("L",p,now,11);
                    for(int i=0;i<hz/3;i++) { p.X+=840/hz; tick(); }
                    Check(effort>.97 && Expression.Y>.56,"Fast drag did not load the grip");
                    double reach=Math.Abs(J[0].X-gripAnchor.X);
                    if(pause) {
                        for(int i=0;i<hz;i++) tick();
                        Check(effort<.01 && Math.Abs(J[0].X-gripAnchor.X)<reach-3,"No relaxed drag posture");
                        double low=1,high=0;
                        Joint tip=J[TailTip],ear=J[EarStart],other=J[EarStart+1];
                        double curl=0,flick=0;
                        for(int i=0;i<2*hz;i++) {
                            tick();
                            Check(Length(X+gripAnchor.X-p.X,Y+Project(gripAnchor)-p.Y)<.01,"Drifting paused grip");
                            low=Math.Min(low,Expression.Y); high=Math.Max(high,Expression.Y);
                            curl=Math.Max(curl,(tip-J[TailTip]).Length);
                            flick=Math.Max(flick,(ear-J[EarStart]).Length);
                            flick=Math.Max(flick,(other-J[EarStart+1]).Length);
                        }
                        Check(high-low>.14 && curl>2 && flick>.1,"No breathing, tail or ear movement at rest");
                        p.X-=12;
                        for(int i=0;i<(int)Math.Round(.085*hz);i++) tick();
                        int free=looseLeg+3,held=(looseLeg==8?13:8)+3;
                        Check(turnLeft>0 && J[free].Y-previousGrip[free].Y>6 &&
                            (J[held]-previousGrip[held]).Length<.001 && (J[2]-J[0]).Length>20,"Paw exchange collapsed");
                        for(int i=0;i<hz;i++) tick();
                        Check(turnLeft==0 && sector==4 && X<p.X && (J[free]-previousGrip[free]).Length<.001,"Failed to re-grip");
                    }
                    Release(p,now);
                    double peak=0;
                    for(int i=0;i<hz/2;i++) { tick(); peak=Math.Max(peak,Length(slideX,slideY)); }
                    if(!pause) fastRecoil=peak;
                    else Check(peak>1 && fastRecoil>peak*3,"Recoil did not reflect drag effort");
                    Check(!Pulling && brace==0 && !recoil,"Release never settled");
                }
                for(int start=0;start<8;start++)
                for(int end=0;end<8;end++) {
                    if(start==end) continue;
                    Reset(); X=750; Y=600; p=new Point(800,600);
                    tick();
                    Press("L",p,now,17);
                    for(int frame=0;frame<hz/2;frame++) {
                        bool turning=frame>=hz/4;
                        double angle=(turning?end:start)*Math.PI/4;
                        p.Offset((int)Math.Round(10*Math.Cos(angle)),(int)Math.Round(10*Math.Sin(angle)));
                        tick();
                        if(!turning) continue;
                        for(int k=TailBase+1;k<=TailTip;k++) {
                            int i=k-TailBase;
                            Joint bone=J[k]-J[k-1];
                            Check(Math.Abs(bone.Length-52.0/12)<.001 &&
                                Dot(bone.Unit,(priorTail[i]-priorTail[i-1]).Unit)>=Math.Cos(34*dt),
                                "Tail discontinuity on a grip turn");
                        }
                    }
                    Check(sector==end && turnLeft==0,"Corner grip did not finish turning");
                }
                foreach(int rate in new[]{120,960}) {
                    Reset(); X=744; Y=600; p=new Point(800,600);
                    tick();
                    for(int i=0;i<hz/3;i++) { p.X+=rate/hz; tick(); }
                    double peak=0;
                    for(int i=0;i<hz/6;i++) {
                        tick();
                        peak=Math.Max(peak,slideX);
                        Check(X<p.X-35,"Brake overshot the pointer");
                    }
                    Check(rate==120?peak==0:peak>6,"Brake speed threshold");
                    double before=X;
                    p.X+=50; tick();
                    Check(brace==0 && X>before,"Slide delayed the next chase");
                }

                Reset(); X=750; Y=600; p=new Point(800,600);
                tick();
                int hits=Hits;
                for(int i=0;i<6;i++) {
                    Press(i%2==0?"L":"R",p,now,0);
                    for(int j=0;j<hz/10;j++) tick();
                    if(i==1) Check(excited==0,"Double-click alone caused a streak");
                }
                Joint face;
                var view=FacePose(out face);
                Check(excited>.75 && view[EarStart].X<J[EarStart].X-.2 &&
                      (view[11]-J[11]).Length==0 && Hits-hits==6,"Click streak changed contacts or failed to perk ears");
                double swing=0;
                for(int i=0;i<hz/5;i++) {
                    tick(); view=FacePose(out face);
                    swing=Math.Max(swing,(view[TailTip]-J[TailTip]).Length);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((view[k]-view[k-1]).Length-52.0/12)<.001,"Wag stretched the tail");
                }
                for(int i=0;i<hz;i++) tick();
                Check(swing>3 && excited==0,"Wag missing or excitement did not settle");
            }

            string last=null;
            for(int i=0;i<2;i++) {
                Reset(); X=800; Y=600; Enter(Activity.Sleep);
                Check(last!=sleepClip,"Repeated sleep posture"); last=sleepClip;
                double duration=lengths[clips[sleepClip]];
                DailyPose(sleepClip,0,1);
                Joint head=J[4],left=J[EarStart],right=J[EarStart+1];
                DailyPose(sleepClip,.17,1);
                Check(Math.Max((J[EarStart]-left).Length,(J[EarStart+1]-right).Length)>.3,"No dream ear twitch");
                DailyPose(sleepClip,.5,1);
                Check((J[4]-head).Length>12 && Open==0 && J[TailTip].Y>0 && J[TailTip].Y<8,"Sleep turn or tail clearance");
                elapsed=duration*.5;
                PointerMoved();
                Check(activity==Activity.Startle,"Turning sleeper skipped startle");
            }
            Reset();
        }

        void VerifyFastCircles(Rectangle area,Renderer renderer)
        {
            foreach(int hz in new[]{30,60,120})
            foreach(double scale in new[]{.72,.95,1.85})
            foreach(int direction in new[]{-1,1})
            foreach(int radius in new[]{140,220}) {
                Reset(); X=800; Y=600;
                // Near circles during immunity must still launch a chase.
                immuneUntil=radius==140?30:0;
                double dt=1.0/hz;
                for(int i=0;i<3*hz;i++) Step(new Point(850,600),i*dt,dt,scale,area,false);
                Check(activity==Activity.Sit,"Expected a seat before circling");
                double x=X,y=Y,first=-1,lag=0;
                Point p=Point.Empty;
                for(int n=0;n<2*hz;n++) {
                    double a=direction*6*Math.PI*n*dt;
                    p=new Point((int)Math.Round(x+scale*radius*Math.Cos(a)),
                                (int)Math.Round(y+scale*(radius*Math.Sin(a)-26)));
                    Step(p,3+n*dt,dt,scale,area,false);
                    double distance=Length(X-x,Y-y)/scale;
                    if(first<0 && distance>.01) {
                        first=n*dt;
                        Check(distance<15,"Jumped into circular pursuit");
                    }
                    if(n>=hz) lag+=Length((p.X-X)/scale-offsetX,(p.Y-Y)/scale-offsetY)/hz;
                }
                Check(first>=.06 && first<=.19 && !Stunned && lag<80,"Fast circle lost target at "+hz+" Hz, lag "+lag);
                for(int n=0;n<hz;n++) Step(p,5+n*dt,dt,scale,area,false);
                Check(arcBoost==0 && Resting,"Circle boost did not settle");
            }
            // A tight orbit repeatedly intersects the cat's actual silhouette.
            // A stationary point left on the body must still cause a dodge.
            Reset(); X=800; Y=600; immuneUntil=30;
            const double frame=1.0/60;
            for(int i=0;i<150;i++) Step(new Point(850,600),i*frame,frame,1,area,false);
            using(var tile=new SKBitmap(320,320))
            using(var canvas=new SKCanvas(tile)) {
                int contacts=0;
                Point p=Point.Empty;
                for(int i=0;i<120;i++) {
                    double a=i*Math.PI/15;
                    p=new Point(800+(int)Math.Round(50*Math.Cos(a)),574+(int)Math.Round(50*Math.Sin(a)));
                    int x=p.X-(int)Math.Round(X)+160,y=p.Y-(int)Math.Round(Y)+160;
                    bool over=i>0 && x>=0 && y>=0 && x<320 && y<320 &&
                        tile.GetPixel(x,y).Alpha>180 && renderer.OnBody(x,y);
                    Step(p,3+i*frame,frame,1,area,over);
                    if(over && arcHold>0) contacts++;
                    Check(dodging==0,"Dodged a moving circle");
                    canvas.Clear(SKColors.Transparent);
                    renderer.Draw(canvas,this,160+(float)(X-Math.Round(X)),160+(float)(Y-Math.Round(Y)),1);
                }
                Check(contacts>0 && arcHold>0,"Tight orbit missed the silhouette");
                for(int i=0;i<10;i++) Step(p,5+i*frame,frame,1,area,true);
                Check(dodging>0,"Ignored pointer resting on body after circling");
            }
            immuneUntil=0;
        }

        void VerifyTiming(Rectangle area)
        {
            const double dt=1.0/60;
            var p=new Point(850,600);
            foreach(int sign in new[]{-1,1}) foreach(int ticks in new[]{1,2,3}) {
                Reset(); X=800; Y=600;
                Step(p,0,dt,1,area,false);
                Scroll(sign*(ticks==2?240:120),0);
                int frames=ticks==1?18:36;
                for(int i=1;i<=frames;i++) {
                    if(i==7 && ticks==3) Scroll(sign*120,6.5*dt);
                    Step(p,i*dt,dt,1,area,false);
                    Check(Math.Abs(rotation+sign*i/18.0)<.001 && (rolling>0)==(i<frames),
                          "Wheel speed changed while chaining turns");
                }
                Check(rotation==-sign*(ticks==1?1:2),"Wrong number of turns at landing");
            }

            Reset(); X=800; Y=600;
            for(int i=0;i<=600;i++) {
                if(i==299) p.X++;
                Step(p,i*dt,dt,1,area,false);
                if(i<600) Check(activity!=Activity.Daily && activity!=Activity.RubIn,"Daily before five idle seconds");
            }
            Check(activity==Activity.Daily,"Daily did not start after five idle seconds");

            foreach(double scale in new[]{.72,.95,1.25,1.85}) {
                Reset(); X=800; Y=92*scale;
                for(int i=0;i<180;i++) {
                    Step(new Point(800+(i%2==0?43:-43),i%4),i*dt,dt,scale,area,false);
                    Check(!Stunned,"Top edge jitter caused dizziness");
                }
                Reset(); X=800; Y=600;
                for(int i=0;i<180;i++) {
                    // Short rapid flicks followed by a slower return.
                    int n=i%12;
                    Step(new Point(800+(n<6?30-5*n:-30+5*(n-6)),600),i*dt,dt,scale,area,false);
                    Check(!Stunned,"Short flicks accumulated into a long swing");
                }
            }
            // Realistic smooth 60 Hz mouse shakes (wide horizontal, vertical, diagonal,
            // figure-8 wobble, and starting away from the cat) must trigger dizziness,
            // while slow deliberate back-and-forth movement must not.
            foreach(double scale in new[]{.72,.95,1.25,1.48}) {
                // Wide 500px horizontal shake starting 250px away from the cat.
                Reset(); X=500; Y=600; immuneUntil=0;
                bool stunnedWide=false;
                for(int i=0;i<110;i++) {
                    double t=i*dt;
                    int px=(int)Math.Round(1000+260*scale*Math.Sin(2*Math.PI*2.8*t));
                    int py=(int)Math.Round(520+35*scale*Math.Sin(4*Math.PI*2.8*t));
                    Step(new Point(px,py),t,dt,scale,area,false);
                    if(Stunned) { stunnedWide=true; break; }
                }
                Check(stunnedWide,"Smooth wide rapid mouse shake did not trigger dizziness at scale "+scale);
                // Continuous 2-second glide in one direction followed immediately by a fast shake
                // must not expire mid-shake due to a stale shakeStart timestamp.
                Reset(); X=200; Y=600; immuneUntil=0;
                double glideT=0;
                int glideX=200;
                for(int i=0;i<120;i++) {
                    glideT=i*dt;
                    glideX=200+i*10;
                    Step(new Point(glideX,600),glideT,dt,scale,area,false);
                }
                Check(!Stunned,"One-way glide falsely triggered dizziness");
                bool stunnedAfterGlide=false;
                for(int i=1;i<=100;i++) {
                    double t=i*dt;
                    int px=(int)Math.Round(glideX-220*scale*(1-Math.Cos(2*Math.PI*2.8*t))*.5);
                    Step(new Point(px,600),glideT+t,dt,scale,area,false);
                    if(Stunned) { stunnedAfterGlide=true; break; }
                }
                Check(stunnedAfterGlide,"Fast shake right after continuous glide expired at scale "+scale);
                // Slow deliberate back-and-forth (~250 px/s) must NOT trigger dizziness.
                Reset(); X=800; Y=600; immuneUntil=0;
                for(int i=0;i<240;i++) {
                    double t=i*dt;
                    int px=(int)Math.Round(800+140*scale*Math.Sin(2*Math.PI*0.35*t));
                    Step(new Point(px,600),t,dt,scale,area,false);
                    Check(!Stunned,"Slow back-and-forth motion falsely caused dizziness");
                }
            }
            immuneUntil=0;
            Reset(); X=800; Y=600;
            Action<double,int> playFrames=delegate(double start,int count) {
                for(int i=1;i<=count;i++) Step(p,start+i*dt,dt,1,area,false);
            };
            Scroll(-2400,0);
            Check(!Stunned && completedTurns.Count==0,"Batched input counted before playback");
            playFrames(0,36);
            Check(!Stunned && completedTurns.Count==2,"Dropped wheel events counted as rolls");
            Scroll(-120,.7);
            playFrames(.7,9);
            Scroll(120,.85);
            playFrames(.85,9);
            Check(completedTurns.Count==2,"Half-turn reversal counted as a revolution");
            Press("L",p,1,0);
            Scroll(120,1.1);
            playFrames(1.1,12);
            Press("L",p,1.3,0);
            playFrames(1.3,30);
            Check(completedTurns.Count==2,"Interrupted roll counted");
            Reset();
            for(int n=0;n<19;n++) {
                Scroll(n%2==0?120:-120,3+n*.5);
                playFrames(3+n*.5,30);
            }
            Check(!Stunned && completedTurns.Count==19,"Nineteen completed turns");
            Scroll(-120,13.01);
            playFrames(13.01,18);
            Check(!Stunned && completedTurns.Count==19,"Expired turn counted");
            for(int i=1;i<=4;i++) Scroll(30,13.31+i*.01);
            playFrames(13.35,17);
            Check(!Stunned && completedTurns.Count==19,"Dizzy before twentieth landing");
            playFrames(13.35+17*dt,1);
            Check(Stunned,"Missed twentieth landing");
            playFrames(13.65,240);
            Check(!Stunned,"Wheel stun did not recover");
            Scroll(-2400,18);
            playFrames(18,36);
            Check(!Stunned && rotation>0 && completedTurns.Count==0,"Immunity blocked or banked rolls");
            Reset();
            for(int i=0;i<8;i++) Step(new Point(700+200*(i%2),574),20+i*dt,dt,1,area,false);
            Check(!Stunned,"Pointer swings bypassed wheel immunity");
            Scroll(120,43.6);
            playFrames(43.6,18);
            Check(!Stunned && completedTurns.Count==0,"Immune roll carried over");
            for(int n=0;n<20;n++) {
                Scroll(240,44+n*.30);
                playFrames(44+n*.30,18);
                Check(Stunned==(n==19),"Chained rolls or immunity expiry");
            }

            foreach(int sign in new[]{-1,1}) {
                Reset(); X=800; Y=600;
                double start=sign<0?80:120;
                for(int i=0;i<=63;i++) {
                    double a=sign*i*Math.PI/15;
                    var q=new Point(800+(int)Math.Round(56*Math.Cos(a)),574+(int)Math.Round(56*Math.Sin(a)));
                    Step(q,start+i*dt,dt,1,area,false);
                    if(i<=30) Check(!Stunned,"Single circle caused dizziness");
                }
                Check(Stunned,"Rapid circles did not cause dizziness");
                for(int i=64;i<=300;i++) Step(p,start+i*dt,dt,1,area,false);
                Scroll(2400,start+6);
                Check(!Stunned,"Wheel bypassed pointer immunity");
            }
            double burst=200;
            foreach(int hz in new[]{30,60,120}) {
                Reset(); X=800; Y=600;
                // Keep the two-turn queue saturated. Hundreds of extra
                // events must not bring forward the twentieth landing.
                for(int n=0;n<6*hz;n++) {
                    Scroll(hz==60?120:-120,burst+(double)n/hz);
                    Check(!Stunned,"Wheel flood triggered early dizziness");
                    Step(p,burst+(n+1.0)/hz,1.0/hz,1,area,false);
                    Check(Stunned==(n+1==6*hz),"Expected the twentieth landing at six seconds");
                }
                burst+=40;
            }
        }

        static void CheckOrthonormal(ToyState m)
        {
            double[,] a={
                {m.M00,m.M01,m.M02},
                {m.M10,m.M11,m.M12},
                {m.M20,m.M21,m.M22}
            };
            for(int i=0;i<3;i++) for(int j=0;j<3;j++) {
                double dot=a[0,i]*a[0,j]+a[1,i]*a[1,j]+a[2,i]*a[2,j];
                double want=i==j?1:0;
                Check(Math.Abs(dot-want)<1e-3,"Yarn rotation matrix drifted from orthonormal");
            }
            double det=a[0,0]*(a[1,1]*a[2,2]-a[1,2]*a[2,1])
                      -a[0,1]*(a[1,0]*a[2,2]-a[1,2]*a[2,0])
                      +a[0,2]*(a[1,0]*a[2,1]-a[1,1]*a[2,0]);
            Check(Math.Abs(det-1)<1e-3,"Yarn rotation determinant is not +1");
        }

        void VerifyLife(Rectangle area)
        {
            const double dt=1.0/60;
            var p=new Point(800,600);
            Reset(); X=750; Y=600;
            bool seated=false,asleep=false,awake=false,hearts=false,bubble=false;
            var seen=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<60*210 && seen.Count<repertoire.Length;i++) {
                Activity before=activity;
                double x=X,y=Y;
                Step(p,i*dt,dt,1,area,false);
                Check(!ToyActive && Length(X-x,Y-y)<8,"Idle discontinuity or unrequested pointer play");
                seated|=activity==Activity.Sit;
                asleep|=activity==Activity.Sleep && LifeFx.Y>.5;
                awake|=asleep && activity==Activity.Wake;
                hearts|=LifeFx.X>.4;
                bubble|=LifeFx.Z>.4;
                if(before!=activity && activity==Activity.Sit && (before==Activity.Daily || before==Activity.RubOut))
                    Check(seen.Add(before==Activity.RubOut?"rub":daily),"Repeated daily before the cycle completed");
            }
            Check(seen.Count==13 && seated && asleep && awake && hearts && bubble,"Incomplete idle sequence");
            Scroll(120,0);
            for(int n=1;n<=30;n++) {
                Step(p,n*dt,dt,1,area,false);
                Check(!Living,"Idle pose overrode wheel input");
                if(n==18) Check(rolling==0 && Math.Abs(rotation+1)<.001,"Roll missed its 300 ms target");
            }

            // Simulate the OS echoing only confirmed moves. No cursor APIs here.
            AllowPlay=true;
            foreach(Point initial in new[]{p,new Point(2,2),new Point(area.Right-2,area.Bottom-2)}) {
                Reset(); X=Math.Max(50,initial.X-50); Y=Bound(initial.Y,100,area.Bottom-30);
                Point cursor=initial;
                bool paused=false,sawSquash=false,checkedRollDir=false,checkedSettleStop=false;
                bool checkingFlight=false;
                int hits=0,prevRev=-1,flightRevIncreases=0,steadyRev=-1,steadyFrames=0;
                double fDirX=0,fDirY=0;
                ToyState launchToy=ToyState.Identity(),prevToy=ToyState.Identity();
                for(int i=0;i<60*45;i++) {
                    Activity before=activity;
                    Step(cursor,i*dt,dt,1,area,false);
                    if(!ToyActive) { Check(i*dt<10.1,"Idle play never started"); continue; }
                    Check(i*dt>=9.98 && area.Contains(ToyPoint),"Early or offscreen pointer request");
                    CheckOrthonormal(Toy);
                    if(before==Activity.Bat && activity==Activity.Flight) {
                        Joint toe=Channel(clips[batClip],batDirection>0?44:43,1);
                        Check(Length(X+toe.X-cursor.X,Y+Project(toe)-cursor.Y)<.1 &&
                              ImpactPoint==cursor && ToyPoint==cursor,"Bat failed to contact pointer");
                        hits++;
                        if(hits==1 && initial==p) {
                            checkingFlight=true;
                            launchToy=Toy;
                            prevToy=Toy;
                            double dl=Length(landing.X-launch.X,landing.Y-launch.Y);
                            fDirX=(landing.X-launch.X)/Math.Max(1,dl);
                            fDirY=(landing.Y-launch.Y)/Math.Max(1,dl);
                            flightRevIncreases=0;
                        }
                    }
                    if(activity==Activity.Flight) {
                        if(Toy.Revision>prevRev) flightRevIncreases++;
                        if(Math.Abs(Toy.SquashX-1)>.02 || Math.Abs(Toy.SquashY-1)>.02) sawSquash=true;
                        if(initial==p && hits>=1 && elapsed>.85*1.02) {
                            // Verify smooth deceleration and settle transition without snap/flicker.
                            double trace=Toy.M00*prevToy.M00+Toy.M10*prevToy.M10+Toy.M20*prevToy.M20
                                        +Toy.M01*prevToy.M01+Toy.M11*prevToy.M11+Toy.M21*prevToy.M21
                                        +Toy.M02*prevToy.M02+Toy.M12*prevToy.M12+Toy.M22*prevToy.M22;
                            double cosA=Bound((trace-1)*.5,-1,1);
                            Check(Math.Acos(cosA)<.12,"Yarn snapped at end of roll");
                        }
                        if(checkingFlight && !checkedRollDir && Length(ToyPoint.X-launch.X,ToyPoint.Y-launch.Y)>6) {
                            // delta = M * M0^T; front point (0,0,1) moves to (delta.M02, delta.M12).
                            ToyState m0T=new ToyState {
                                M00=launchToy.M00,M01=launchToy.M10,M02=launchToy.M20,
                                M10=launchToy.M01,M11=launchToy.M11,M12=launchToy.M21,
                                M20=launchToy.M02,M21=launchToy.M12,M22=launchToy.M22
                            };
                            ToyState delta=ToyState.Multiply(Toy,m0T);
                            double dot=delta.M02*fDirX+delta.M12*fDirY;
                            Check(dot>0,"Yarn rolled backwards relative to travel direction");
                            checkedRollDir=true;
                        }
                    }
                    if(initial==p && hits>=1 && activity==Activity.Ready && !toyFlying) {
                        if(steadyRev!=Toy.Revision) { steadyRev=Toy.Revision; steadyFrames=1; }
                        else steadyFrames++;
                        if(steadyFrames>=5) {
                            Check(Math.Abs(Toy.SquashX-1)<1e-4 && Math.Abs(Toy.SquashY-1)<1e-4 &&
                                  Math.Abs(Toy.TailCurl-1)<1e-4,"Yarn did not settle cleanly");
                            checkedSettleStop=true;
                        }
                    }
                    prevToy=Toy;
                    prevRev=Toy.Revision;
                    paused|=hits==5 && (activity==Activity.Daily || activity==Activity.Rub);
                    if(cursor!=ToyPoint) Check(hits>0 && before==Activity.Flight,"Pointer moved before impact");
                    cursor=ToyPoint;
                    if(hits==6 && cursor!=launch) break;
                }
                if(initial==p)
                    Check(checkedRollDir && sawSquash && checkedSettleStop && flightRevIncreases>10,
                          "Incomplete 3D yarn rolling physics");
                Check(paused && hits==6,"Play did not resume after five catches");
                if(initial==p) cursor.X++;
                else if(initial.X==2) Scroll(-120,46-dt);
                else Press("L",cursor,46,0);
                Step(cursor,46,dt,1,area,false);
                Check(!ToyActive && activity==(initial==p?Activity.Watch:Activity.None),
                      "Input did not cancel pointer play");
                if(initial.X==2) Check(rotation>0,"Wheel was lost during play");
                if(initial.X==area.Right-2) Check(striking || taps.Count>0,"Click was lost during play");
            }
            Reset(); InputHeld=true;
            for(int i=0;i<720;i++) Step(p,i*dt,dt,1,area,false);
            Check(!Living && !ToyActive,"Played during drag");
            InputHeld=AllowPlay=false;
            Reset();
        }

        void VerifyLivelinessAndIconDrag(Rectangle area,Renderer renderer,string file)
        {
            // Verify DesktopIconProbe class-chain filtering (read-only desktop only).
            Check(DesktopIconProbe.IsDesktopListViewChain("SysListView32","SHELLDLL_DefView","Progman"),"Missed Progman desktop");
            Check(DesktopIconProbe.IsDesktopListViewChain("SysListView32","SHELLDLL_DefView","WorkerW"),"Missed WorkerW desktop");
            Check(DesktopIconProbe.IsDesktopListViewChain("SHELLDLL_DefView","Progman","Progman"),"Missed Progman DefView desktop");
            Check(DesktopIconProbe.IsDesktopListViewChain("SHELLDLL_DefView","WorkerW","WorkerW"),"Missed WorkerW DefView desktop");
            Check(!DesktopIconProbe.IsDesktopListViewChain("SysListView32","SHELLDLL_DefView","CabinetWClass"),"Matched File Explorer window");
            Check(!DesktopIconProbe.IsDesktopListViewChain("SHELLDLL_DefView","CabinetWClass","CabinetWClass"),"Matched File Explorer DefView");
            Check(!DesktopIconProbe.IsDesktopListViewChain("DirectUIHWND","SHELLDLL_DefView","CabinetWClass"),"Matched non-ListView explorer");

            const double dt=1.0/60;
            using(var sheet=new SKBitmap(840,520))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(280,260))
            using(var c=new SKCanvas(tile)) {
                g.Clear(new SKColor(230,222,214));
                Action<int,float> snap=delegate(int slot,float yOff) {
                    c.Clear(SKColors.Transparent);
                    renderer.Draw(c,this,140,yOff,1.45f);
                    g.DrawBitmap(tile,(slot%3)*280,(slot/3)*260);
                };

                // 1. Calm watch: natural blink, ear twitch, curious head tilt with rigid ear geometry.
                Reset(); X=800; Y=600;
                var start=new Point(855,600);
                double now=0;
                for(int i=0;i<140;i++) Step(start,now+=dt,dt,1,area,false);
                Check(activity==Activity.Sit,"Expected sit before watch liveliness check");
                var watchPt=new Point(890,565);
                bool sawBlink=false,sawTwitch=false,sawTilt=false,sawTailSway=false;
                for(int i=0;i<60*8;i++) {
                    Step(watchPt,now+=dt,dt,1,area,false);
                    if(i==28) snap(0,185);
                    if(LiveOpen<.2f) sawBlink=true;
                    Joint face;
                    var view=FacePose(out face);
                    var left=new Renderer.EarFrame(view,0);
                    var right=new Renderer.EarFrame(view,1);
                    Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.06f,"Head tilt drifted ear roots");
                    Check(Math.Abs((left.Tip-left.Root).Length-20.046f)<.06f &&
                          Math.Abs((right.Tip-right.Root).Length-20.046f)<.06f,"Head tilt stretched ears");
                    if(Math.Abs(NeckRoll)>.05) sawTilt=true;
                    if(earTwitchAge>=0) sawTwitch=true;
                    if((view[TailTip]-J[TailTip]).Length>.5f) sawTailSway=true;
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((view[k]-view[k-1]).Length-(J[k]-J[k-1]).Length)<.001,"Liveliness tail sway stretched segment");
                }
                Check(sawBlink && sawTilt && sawTwitch && sawTailSway,"Missing blink, head tilt, ear twitch or watch tail sway");

                // 2. Fast jump dodge: alert '!' mark, airplane ears, widened eyes.
                Reset(); X=800; Y=600; now=0;
                Point bodyPt=new Point(800,570);
                Step(new Point(880,570),now+=dt,dt,1,area,false);
                bool sawAlert=false,sawWide=false,sawAirplane=false;
                for(int i=0;i<30;i++) {
                    Step(bodyPt,now+=dt,dt,1,area,i<8);
                    if(AlertFx>.5f) sawAlert=true;
                    if(LiveOpen>1.05f) sawWide=true;
                    if(earBack>.35) sawAirplane=true;
                    if(dodging>0 && AlertFx>.5f && i==10) snap(1,195);
                }
                Check(sawAlert && sawWide && sawAirplane,"Fast dodge missed alert mark, wide eyes or airplane ears");

                // 3. High-speed sprint brake: brake dust wisps & tail inertia.
                Reset(); X=744; Y=600; now=0;
                Point sprintPt=new Point(800,600);
                Step(sprintPt,now+=dt,dt,1,area,false);
                for(int i=0;i<24;i++) { sprintPt.X+=16; Step(sprintPt,now+=dt,dt,1,area,false); }
                bool sawBrake=false;
                for(int i=0;i<15;i++) {
                    Step(sprintPt,now+=dt,dt,1,area,false);
                    if(BrakeFx>.3f) {
                        if(!sawBrake) snap(2,190);
                        sawBrake=true;
                    }
                }
                Check(sawBrake,"High-speed stop missed brake dust wisps");
                for(int i=0;i<40;i++) Step(sprintPt,now+=dt,dt,1,area,false);
                Check(BrakeFx==0,"Brake dust did not clear");

                // 3b. Upward sprint brake occlusion check + 8-direction brake dust contact sheet:
                //     braking upward must render ground dust strictly BEHIND the cat silhouette (exact A/B diff:
                //     0 changed pixels on the opaque cat body/border, while dust puffs stay clearly visible outside).
                using(var bSheet=new SKBitmap(1120,520,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var bg=new SKCanvas(bSheet))
                using(var bTile=new SKBitmap(280,260,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var bRef=new SKBitmap(280,260,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var bc=new SKCanvas(bTile))
                using(var rc=new SKCanvas(bRef)) {
                    bg.Clear(new SKColor(232,226,218));
                    for(int dir=0;dir<8;dir++) {
                        double ang=dir*Math.PI/4;
                        double vx=Math.Cos(ang), vy=Math.Sin(ang);
                        SetBreed("black");
                        Reset(); X=900; Y=700; now=0;
                        Point bp=new Point((int)Math.Round(900+vx*56),(int)Math.Round(700+vy*56));
                        Step(bp,now+=dt,dt,1,area,false);
                        for(int i=0;i<24;i++) {
                            bp=new Point((int)Math.Round(bp.X+vx*15),(int)Math.Round(bp.Y+vy*15));
                            Step(bp,now+=dt,dt,1,area,false);
                        }
                        bool snappedDir=false;
                        for(int i=0;i<14;i++) {
                            Step(bp,now+=dt,dt,1,area,false);
                            if(!snappedDir && BrakeFx>.45f) {
                                bc.Clear(SKColors.Transparent);
                                renderer.Draw(bc,this,140,185,1.5f);
                                double savedBrake=brakeFx;
                                brakeFx=0;
                                rc.Clear(SKColors.Transparent);
                                renderer.Draw(rc,this,140,185,1.5f);
                                brakeFx=savedBrake;
                                int clippedOnBody=0, visibleOutside=0;
                                for(int py=0;py<260;py++)
                                for(int px=0;px<280;px++) {
                                    SKColor a=bTile.GetPixel(px,py), r=bRef.GetPixel(px,py);
                                    bool changed=Math.Abs(a.Red-r.Red)+Math.Abs(a.Green-r.Green)+Math.Abs(a.Blue-r.Blue)+Math.Abs(a.Alpha-r.Alpha)>24;
                                    if(!changed) continue;
                                    if(r.Alpha==255) clippedOnBody++;
                                    else visibleOutside++;
                                }
                                if(vy<-.15)
                                    Check(clippedOnBody==0,"Upward brake dust overdrew opaque cat silhouette (dir="+dir+", pixels="+clippedOnBody+")");
                                Check(visibleOutside>18,"Brake dust not visible outside cat silhouette (dir="+dir+", pixels="+visibleOutside+")");
                                bg.DrawBitmap(bTile,(dir%4)*280,(dir/4)*260);
                                snappedDir=true;
                            }
                        }
                        Check(snappedDir,"Direction "+dir+" missed brake dust during sprint stop");
                    }
                    using(var bpng=bSheet.Encode(SKEncodedImageFormat.Png,100))
                    using(var bstream=File.Create(file+".brake-8dir.png")) bpng.SaveTo(bstream);
                }

                // 4. Desktop icon short click & double-click must still open/tap/meow normally.
                Reset(); X=752; Y=604; now=0;
                Point iconPt=new Point(800,600);
                Step(iconPt,now+=dt,dt,1,area,false);
                int beforeHits=Hits;
                Press("L",iconPt,now,0,true);
                Check(IconHolding && !IconDragging,"Short press should hold before drag threshold");
                for(int i=0;i<3;i++) Step(iconPt,now+=dt,dt,1,area,false);
                Release(iconPt,now);
                Check(!IconHolding && !IconDragging,"Short release stayed in icon hold");
                for(int i=0;i<12;i++) Step(iconPt,now+=dt,dt,1,area,false);
                Check(Hits==beforeHits+1,"Short desktop icon click lost paw tap");
                // Fast double-click on desktop icon: second press must not cancel tap 1 mid-swing, and bubble must fire.
                int dblStart=Hits;
                Press("L",iconPt,now,0,true);
                Step(iconPt,now+=dt,dt,1,area,false);
                Release(iconPt,now);
                for(int i=0;i<4;i++) Step(iconPt,now+=dt,dt,1,area,false);
                Press("L",iconPt,now,0,true);
                for(int i=0;i<3;i++) Step(iconPt,now+=dt,dt,1,area,false);
                Release(iconPt,now);
                for(int i=0;i<22;i++) Step(iconPt,now+=dt,dt,1,area,false);
                Check(Hits==dblStart+2 && Meow>.5f,"Fast desktop icon double-click lost a tap or bubble");

                // 5. Desktop icon drag: 8-direction 3D push/lift/pull, pause tilt, drop pat + hearts + bubble.
                Reset(); X=750; Y=600; now=0;
                Point dragPt=new Point(800,600);
                Step(dragPt,now+=dt,dt,1,area,false);
                var iconInfo=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                Press("L",dragPt,now,0,iconInfo);
                bool dragAlert=false,dragPerk=false,dragTilt=false;
                for(int i=0;i<40;i++) {
                    dragPt.X+=6; dragPt.Y+=(i%2==0?1:0);
                    // Even with onCat=true during drag, cat must carry rather than dodge away.
                    Step(dragPt,now+=dt,dt,1,area,true);
                    Check(dodging==0,"Cat dodged while carrying a dragged desktop icon");
                    if(IconDragging && AlertFx>.4f) dragAlert=true;
                    if(IconDragging && earPerk>.35) dragPerk=true;
                    if(i==14) snap(3,190);
                }
                Check(IconDragging && dragAlert && dragPerk && CarrySector==0,"Desktop icon drag failed to engage carry state");
                Check(Length(X-dragPt.X,Y-dragPt.Y)<125,"Cat fell too far behind dragged desktop icon");
                // Pause mid-drag: cat rests paws on icon edge and tilts head curiously.
                for(int i=0;i<36;i++) {
                    Step(dragPt,now+=dt,dt,1,area,false);
                    if(Math.Abs(NeckRoll)>.05) dragTilt=true;
                    if(i==28) snap(4,190);
                }
                Check(dragTilt,"Cat did not tilt head curiously during desktop icon drag pause");
                // Drop icon: finishing paw pat + happy hearts + cheerful bubble, then clean settle.
                int preDropHits=Hits;
                Release(dragPt,now);
                Check(!IconHolding && !IconDragging,"Icon drag did not clear on release");
                bool sawHappy=false,sawBubble=false,snappedDrop=false;
                for(int i=0;i<90;i++) {
                    Step(dragPt,now+=dt,dt,1,area,false);
                    if(HappyFx>.4f) sawHappy=true;
                    if(ExtraBubble>.4f) sawBubble=true;
                    if(!snappedDrop && HappyFx>.6f && ExtraBubble>.6f && i>=18) { snap(5,185); snappedDrop=true; }
                }
                Check(Hits==preDropHits+1 && sawHappy && sawBubble,"Desktop icon drop missed finishing pat, hearts or bubble");
                for(int i=0;i<60;i++) Step(dragPt,now+=dt,dt,1,area,false);
                Check(HappyFx==0 && ExtraBubble==0 && AlertFx==0 && Resting,"Icon drop celebration did not settle");

                // 6. Small icon nudge (15px): enters drag, releases cleanly without bubble spam or immediate dodge.
                Reset(); X=750; Y=600; now=0;
                Point nudgePt=new Point(800,600);
                Step(nudgePt,now+=dt,dt,1,area,false);
                Press("L",nudgePt,now,0,iconInfo);
                for(int i=0;i<6;i++) { nudgePt.X+=3; Step(nudgePt,now+=dt,dt,1,area,false); }
                Check(IconDragging,"Small icon nudge did not enter drag");
                Release(nudgePt,now);
                for(int i=0;i<15;i++) Step(nudgePt,now+=dt,dt,1,area,true);
                Check(ExtraBubble==0 && !IconDragging && dodging==0,"Small icon nudge triggered unexpected bubble, stuck or dodged immediately");

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".liveliness.png")) png.SaveTo(stream);
            }

            // 7. Dedicated 8-direction icon carry, fast cling sweat, Recycle Bin alert, and sudden-release tumble check + preview sheet.
            Check(DesktopIconProbe.IsRecycleName("回收站") && DesktopIconProbe.IsRecycleName("Recycle Bin") && !DesktopIconProbe.IsRecycleName("Chrome"),"Recycle bin classifier mismatch");
            using(var sheet=new SKBitmap(1120,520))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(280,260))
            using(var c=new SKCanvas(tile)) {
                g.Clear(new SKColor(230,222,214));
                Action<int,Point,bool> drawIconPanel=delegate(int slot,Point iconCenter,bool showRecycle) {
                    c.Clear(SKColors.Transparent);
                    // Draw a translucent reference desktop icon square so paw-to-icon alignment is directly inspectable.
                    float ix=140+(float)(iconCenter.X-X),iy=185+(float)(iconCenter.Y-Y);
                    using(var iconFill=new SKPaint { IsAntialias=true, Color=new SKColor(78,154,241,150) })
                    using(var iconRim=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=2, Color=new SKColor(255,255,255,210) }) {
                        c.DrawRoundRect(ix-24,iy-24,48,48,7,7,iconFill);
                        c.DrawRoundRect(ix-24,iy-24,48,48,7,7,iconRim);
                    }
                    if(showRecycle) {
                        float rx=140+(float)(1060-X),ry=185+(float)(600-Y);
                        using(var rFill=new SKPaint { IsAntialias=true, Color=new SKColor(224,96,96,120) })
                            c.DrawRoundRect(rx-24,ry-24,48,48,7,7,rFill);
                    }
                    renderer.Draw(c,this,140,185,1.25f);
                    g.DrawBitmap(tile,(slot%4)*280,(slot/4)*260);
                };

                // All 8 sectors carry check + snap 0=Right, 1=Left, 2=Up(Lift), 3=Down(Hold).
                int[] snapSectors={0,4,6,2};
                for(int s=0;s<8;s++) {
                    Reset(); X=750; Y=600; double now=0;
                    Point p0=new Point(800,600);
                    Step(p0,now+=dt,dt,1,area,false);
                    var info=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                    Press("L",p0,now,0,info);
                    double ang=s*Math.PI/4;
                    Point pt=p0;
                    for(int i=1;i<=26;i++) {
                        pt=new Point(p0.X+(int)Math.Round(i*5.5*Math.Cos(ang)),p0.Y+(int)Math.Round(i*5.5*Math.Sin(ang)));
                        Step(pt,now+=dt,dt,1,area,false);
                    }
                    Check(IconDragging && CarrySector==s && carryEffort>.45,"Carry sector "+s+" did not engage");
                    int idx=Array.IndexOf(snapSectors,s);
                    if(idx>=0) drawIconPanel(idx,pt,false);
                    Release(pt,now);
                }

                // Panel 4: Fast cling (>900 px/s) + Sweat drops; then Panel 7: Sudden high-speed release tumble roll.
                {
                    Reset(); X=750; Y=600; double now=0;
                    Point pt=new Point(800,600);
                    Step(pt,now+=dt,dt,1,area,false);
                    var info=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                    Press("L",pt,now,0,info);
                    bool sawSweat=false;
                    for(int i=1;i<=24;i++) {
                        pt.X+=19; // ~1140 px/s
                        Step(pt,now+=dt,dt,1,area,false);
                        if(SweatFx>.4f) sawSweat=true;
                        if(i==20) drawIconPanel(4,pt,false);
                    }
                    Check(sawSweat && carryFast>.5,"High-speed icon cling missed sweat drops");
                    Release(pt,now);
                    Check(IconTumbling,"Sudden high-speed icon release did not trigger inertia tumble");
                    double startX=X;
                    bool snappedTumble=false;
                    for(int i=0;i<30;i++) {
                        Step(pt,now+=dt,dt,1,area,false);
                        if(!snappedTumble && i==9) { drawIconPanel(7,pt,false); snappedTumble=true; }
                    }
                    Check(!IconTumbling && X>startX+35,"Inertia tumble did not roll forward and land cleanly");
                }

                // Panel 5: Mid-drag pause tilt; Panel 6: Dragging close to Recycle Bin -> warning alert + worried bubble + recovery.
                {
                    Reset(); X=750; Y=600; double now=0;
                    Point pt=new Point(800,600);
                    Step(pt,now+=dt,dt,1,area,false);
                    var info=new IconHitInfo {
                        Hit=true, IconRect=new Rectangle(776,576,48,48),
                        HasRecycleBin=true, RecycleRect=new Rectangle(1036,576,48,48)
                    };
                    Press("L",pt,now,0,info);
                    for(int i=0;i<18;i++) { pt.X+=5; Step(pt,now+=dt,dt,1,area,false); }
                    for(int i=0;i<30;i++) Step(pt,now+=dt,dt,1,area,false);
                    drawIconPanel(5,pt,false);
                    bool sawWarn=false,sawAlert=false,sawWarnBubble=false;
                    for(int i=0;i<32;i++) {
                        pt.X+=5; // Move into Recycle Bin proximity (1060, 600)
                        Step(pt,now+=dt,dt,1,area,false);
                        if(RecycleWarning) sawWarn=true;
                        if(RecycleWarning && AlertFx>.3f) sawAlert=true;
                        if(RecycleWarning && ExtraBubble>.3f) sawWarnBubble=true;
                        if(i==24) drawIconPanel(6,pt,true);
                    }
                    Check(sawWarn && sawAlert && sawWarnBubble,"Dragging near Recycle Bin missed warning, alert or bubble");
                    for(int i=0;i<40;i++) { pt.X-=6; Step(pt,now+=dt,dt,1,area,false); }
                    Check(!RecycleWarning,"Recycle Bin warning did not clear after moving away");
                    Release(pt,now);
                }

                // White-box regressions: rapid <0.18s icon reversals must not snap; scroll/right-click
                // during icon carry must be ignored; high-DPI jitter below 8*scale must still tap on release.
                {
                    Reset(); X=750; Y=600; double now=0;
                    Point pt=new Point(800,600);
                    Step(pt,now+=dt,dt,1,area,false);
                    var info=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                    Press("L",pt,now,0,info);
                    for(int i=0;i<14;i++) { pt.X+=5; Step(pt,now+=dt,dt,1,area,false); }
                    Check(IconDragging,"Rapid-reversal test failed to enter icon drag");
                    // Trigger two opposite sector switches within 0.08s (< 0.18s turn duration).
                    for(int i=0;i<5;i++) { pt.X-=8; double px=X; Step(pt,now+=dt,dt,1,area,false); Check(Math.Abs(X-px)<35,"First reversal snapped"); }
                    for(int i=0;i<5;i++) { pt.X+=8; double px=X; Step(pt,now+=dt,dt,1,area,false); Check(Math.Abs(X-px)<35,"Rapid second reversal snapped"); }
                    // Scroll and right-click while dragging an icon must not start a roll or queue taps.
                    Scroll(120,now);
                    Press("R",pt,now,0);
                    Step(pt,now+=dt,dt,1,area,false);
                    Check(rolling==0 && taps.Count==0 && IconDragging,"Scroll or right-click interrupted icon carry");
                    Release(pt,now);

                    // High-DPI (scale=1.48): 9px click jitter is < 8*1.48 (11.84px) and must preserve tap on release.
                    Reset(); X=750; Y=600; now=0;
                    Point hiPt=new Point(800,600);
                    Step(hiPt,now+=dt,dt,1.48,area,false);
                    int beforeHi=Hits;
                    Press("L",hiPt,now,0,info);
                    Point jitterPt=new Point(809,600);
                    Step(jitterPt,now+=dt,dt,1.48,area,false);
                    Check(!IconDragging,"9px jitter at 1.48x DPI prematurely entered icon drag");
                    Release(jitterPt,now);
                    for(int i=0;i<18;i++) Step(jitterPt,now+=dt,dt,1.48,area,false);
                    Check(Hits==beforeHi+1 && ParcelStage==0,"High-DPI icon click with 9px jitter was dropped or packed");
                }

                // 8. Pack -> Carry -> Unpack parcel choreography + 4-stage visual contact sheet.
                using(var psheet=new SKBitmap(1120,260))
                using(var pg=new SKCanvas(psheet)) {
                    pg.Clear(new SKColor(230,222,214));
                    Action<int,Point> drawParcelPanel=delegate(int slot,Point iconCenter) {
                        c.Clear(SKColors.Transparent);
                        float ix=140+(float)((iconCenter.X-X)*1.25),iy=175+(float)((iconCenter.Y-Y)*1.25);
                        using(var iconFill=new SKPaint { IsAntialias=true, Color=new SKColor(78,154,241,150) })
                        using(var iconRim=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=2, Color=new SKColor(255,255,255,210) }) {
                            c.DrawRoundRect(ix-24,iy-24,48,48,7,7,iconFill);
                            c.DrawRoundRect(ix-24,iy-24,48,48,7,7,iconRim);
                        }
                        renderer.Draw(c,this,140,175,1.25f);
                        pg.DrawBitmap(tile,slot*280,0);
                    };
                    Reset(); X=740; Y=600; double now=0;
                    Point pt=new Point(800,600);
                    Step(pt,now+=dt,dt,1,area,false);
                    int pk0=SoundPackEvents, up0=SoundUnpackEvents;
                    var info=new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) };
                    Press("L",pt,now,0,info);
                    Check(ParcelStage==0,"Parcel appeared before crossing drag threshold");
                    bool sawPacking=false,sawCarrying=false;
                    for(int i=1;i<=28;i++) {
                        pt.X+=5;
                        Step(pt,now+=dt,dt,1,area,false);
                        if(ParcelStage==1) sawPacking=true;
                        if(ParcelStage==2) sawCarrying=true;
                        if(i==5) drawParcelPanel(0,pt);  // Mid-pack: flaps folding + ribbon zipping
                        if(i==22) drawParcelPanel(1,pt); // Sealed parcel carried right
                    }
                    Check(sawPacking && sawCarrying && SoundPackEvents==pk0+1,"Icon pack->carry transition or pack audio missed");
                    Point dropAt=pt;
                    Release(dropAt,now);
                    Check(ParcelStage==3 && SoundUnpackEvents==up0+1 && Math.Abs(ParcelX-dropAt.X)<1 && Math.Abs(ParcelY-dropAt.Y)<1,
                          "Icon release did not anchor parcel and begin unpacking");
                    for(int i=1;i<=40;i++) {
                        Step(dropAt,now+=dt,dt,1,area,false);
                        if(i==12) drawParcelPanel(2,dropAt); // Flaps springing open + golden glow + sparkles
                        if(i==22) drawParcelPanel(3,dropAt); // Unpack celebration + fading box + hearts/bubble
                    }
                    Check(ParcelStage==0,"Unpacking parcel did not finish and clear cleanly");
                    using(var ppng=psheet.Encode(SKEncodedImageFormat.Png,100))
                    using(var pstream=File.Create(file+".parcel.png")) ppng.SaveTo(pstream);

                    // 8b. Regression: grabbing a desktop icon mid-dodge OR mid-tumble OR via late-drag recovery
                    //     must never silently drop the packing animation!
                    {
                        Reset(); X=750; Y=600; double dNow=0;
                        Point over=new Point(750,570);
                        Step(new Point(830,570),dNow+=dt,dt,1,area,false);
                        Step(over,dNow+=dt,dt,1,area,true);
                        for(int k=0;k<8;k++) Step(over,dNow+=dt,dt,1,area,true);
                        Check(dodging>0,"Mid-dodge icon drag test failed to enter dodge");
                        var midInfo=new IconHitInfo { Hit=true, IconRect=new Rectangle(726,546,48,48), TileRect=new Rectangle(714,536,74,80) };
                        Press("L",over,dNow,0,midInfo);
                        Check(dodging==0 && IconHolding,"Grabbing icon mid-dodge did not cancel dodge and hold icon");
                        Point dPt=over;
                        for(int k=0;k<6;k++) { dPt.X+=5; Step(dPt,dNow+=dt,dt,1,area,false); }
                        Check(IconDragging && ParcelStage==1,"Dragging icon grabbed mid-dodge missed packing animation");
                        Release(dPt,dNow);

                        // Late-drag recovery (simulating missed WM_INPUT hit recovered on drag motion)
                        Reset(); X=700; Y=600; dNow=0;
                        Point downAt=new Point(760,600);
                        Step(downAt,dNow+=dt,dt,1,area,false);
                        StartLateIconDrag(downAt,midInfo);
                        Point dragAt=new Point(772,600);
                        Step(dragAt,dNow+=dt,dt,1,area,false);
                        Check(IconDragging && ParcelStage==1,"StartLateIconDrag did not enter packing animation");
                        Release(dragAt,dNow);
                    }

                    // Fast-drag full-coverage check: even starting 260px away with a realistic
                    // 74x84 desktop icon tile dragged at ~1200 px/s, the parcel must immediately
                    // cover the entire icon footprint (all 4 corners alpha>=240) with gentle tilt.
                    Reset(); X=540; Y=600; now=0;
                    Point fpt=new Point(800,600);
                    Step(fpt,now+=dt,dt,1,area,false);
                    var tileInfo=new IconHitInfo {
                        Hit=true,
                        IconRect=new Rectangle(776,568,48,48),
                        TileRect=new Rectangle(763,558,74,84)
                    };
                    Press("L",fpt,now,0,tileInfo);
                    for(int i=1;i<=26;i++) {
                        fpt.X+=(i<=14?20:-20); // ~1200 px/s right, then sudden 180-deg whip left
                        Step(fpt,now+=dt,dt,1,area,false);
                        if(i==2 || i==10 || i==18 || i==24) {
                            Check(ParcelHalfW>=35 && ParcelHalfH>=35 && Math.Abs(ParcelTilt)<=.12f,
                                  "Fast-drag parcel too small or over-tilted");
                            Check(Length(ParcelX-X,ParcelY-Y)<105,"Fast-drag sprite window lagged behind parcel at step "+i);
                            c.Clear(SKColors.Transparent);
                            renderer.Draw(c,this,140,140,1);
                            int cxPx=140+(int)Math.Round(ParcelX-X), cyPx=140+(int)Math.Round(ParcelY-Y);
                            foreach(int dx in new[]{-30,0,30})
                            foreach(int dy in new[]{-32,0,32}) {
                                int px=cxPx+dx, py=cyPx+dy;
                                Check(px>=0 && px<280 && py>=0 && py<260 && tile.GetPixel(px,py).Alpha>=240,
                                      "Dragged icon corner exposed behind parcel during fast drag at step "+i);
                            }
                        }
                    }
                    Release(fpt,now);
                }

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".icondrag.png")) png.SaveTo(stream);
            }
            Reset();
        }

        void VerifyBiomechanics(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;
            var headY=new System.Collections.Generic.Dictionary<string,float>();
            var tailY=new System.Collections.Generic.Dictionary<string,float>();
            var peakWaddle=new System.Collections.Generic.Dictionary<string,double>();
            var peakBank=new System.Collections.Generic.Dictionary<string,double>();
            bool sawOppositeSWave=false,sawInwardBank=false;
            double minLandingSettle=0,finalLandingSettle=99;

            using(var sheet=new SKBitmap(1280,540+256*((BreedSpec.All.Length-1)/8),SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var card=new SKPaint { IsAntialias=true, Color=new SKColor(236,230,221) }) {
                g.Clear(new SKColor(248,246,242));

                for(int bi=0;bi<BreedSpec.All.Length;bi++) {
                    BreedSpec b=BreedSpec.All[bi];
                    if(b.Kind!=AnimalKind.Cat) continue;
                    SetBreed(b.Key);
                    Reset(); X=900; Y=650;
                    double now=0;

                    // 1. Calm idle: asymmetric breath + S-wave tail + per-breed posture & tail carriage
                    for(int i=0;i<90;i++) {
                        Step(new Point(900,720),now+=dt,dt,1,area,false);
                        Joint expr; var disp=FacePose(out expr);
                        // Zero foot slide + exact tail bone length preservation
                        for(int leg=0;leg<4;leg++)
                            Check((disp[11+leg*5]-J[11+leg*5]).Length<.001f,"Planted foot slid during idle for "+b.Key);
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check(Math.Abs((disp[k]-disp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Tail bone stretched for "+b.Key);
                        if(i==45) {
                            headY[b.Key]=disp[4].Y;
                            tailY[b.Key]=disp[TailTip].Y;
                        }
                        if(b.Key=="black") {
                            // Verify traveling S-wave bends mid and tip segments in opposite directions at some phase
                            float midDx=disp[TailBase+4].X-J[TailBase+4].X;
                            float tipDx=disp[TailTip].X-J[TailTip].X;
                            if(midDx*tipDx<-.02f) sawOppositeSWave=true;
                        }
                    }

                    // Bottom row: side-by-side calm carriage of all 8 breeds (shows Siamese neck, Ragdoll plume, Calico "?" hook)
                    c.Clear(SKColors.Transparent);
                    renderer.Draw(c,this,160,210,1.25f);
                    for(int k=0;k<320;k+=4)
                        Check(tile.GetPixel(k,0).Alpha==0 && tile.GetPixel(k,319).Alpha==0 &&
                              tile.GetPixel(0,k).Alpha==0 && tile.GetPixel(319,k).Alpha==0,
                              "Idle biomechanics clipped sprite edge for "+b.Key);
                    g.DrawRoundRect(8+(bi%8)*158,284+(bi/8)*256,150,244,12,12,card);
                    g.DrawBitmap(tile,new SKRect(55,60,265,280),new SKRect(8+(bi%8)*158,296+(bi/8)*256,158+(bi%8)*158,520+(bi/8)*256));

                    // 2. Steady walk stroll: measure walk waddle
                    Reset(); X=500; Y=650; now=0;
                    double maxW=0;
                    for(int i=0;i<75;i++) {
                        Step(new Point(558+(int)(i*1.35),650),now+=dt,dt,1,area,false);
                        Joint expr; var disp=FacePose(out expr);
                        for(int leg=0;leg<4;leg++)
                            Check((disp[11+leg*5]-J[11+leg*5]).Length<.001f,"Foot slid during walk for "+b.Key);
                        maxW=Math.Max(maxW,Math.Abs(BioWaddleAngle));
                    }
                    peakWaddle[b.Key]=maxW;

                    // 3. High-speed curved chase + sharp corner banking + sudden stop settle
                    Reset(); X=600; Y=650; now=0;
                    double maxB=0;
                    for(int i=0;i<60;i++) {
                        double a=i*.095;
                        Point target=new Point((int)(900+360*Math.Cos(a)),(int)(650+240*Math.Sin(a)));
                        Step(target,now+=dt,dt,1,area,false);
                        Joint expr; var disp=FacePose(out expr);
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check(Math.Abs((disp[k]-disp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Tail stretched in turn for "+b.Key);
                        if(Math.Abs(BioBankAngle)>maxB) maxB=Math.Abs(BioBankAngle);
                        if(Math.Abs(yawRate)>.8 && BioBankAngle*yawRate<0) sawInwardBank=true;
                        if(i==28 && (b.Key=="silver" || b.Key=="orange" || b.Key=="siamese" || b.Key=="ragdoll")) {
                            int slot=b.Key=="silver"?0:b.Key=="orange"?1:b.Key=="siamese"?2:3;
                            c.Clear(SKColors.Transparent);
                            renderer.Draw(c,this,160,210,1.45f);
                            for(int k=0;k<320;k+=4)
                                Check(tile.GetPixel(k,0).Alpha==0 && tile.GetPixel(k,319).Alpha==0 &&
                                      tile.GetPixel(0,k).Alpha==0 && tile.GetPixel(319,k).Alpha==0,
                                      "Turn biomechanics clipped sprite edge for "+b.Key);
                            g.DrawRoundRect(12+slot*316,12,304,258,14,14,card);
                            g.DrawBitmap(tile,new SKRect(20,30,300,290),new SKRect(24+slot*316,18,304+slot*316,266));
                        }
                    }
                    peakBank[b.Key]=maxB;

                    // 4. Dodge jump landing elastic settle spring (tested on aloof Calico)
                    if(b.Key=="calico") {
                        Reset(); X=900; Y=650; now=0;
                        Step(new Point(980,620),now+=dt,dt,1,area,false);
                        Step(new Point(900,620),now+=dt,dt,1,area,true);
                        for(int i=0;i<70;i++) {
                            Step(new Point(900,620),now+=dt,dt,1,area,i<8);
                            if(BioSettleOffset<minLandingSettle) minLandingSettle=BioSettleOffset;
                        }
                        finalLandingSettle=Math.Abs(BioSettleOffset);
                    }
                }

                Check(headY["siamese"]>headY["british"]+1.5f,"Siamese neck posture not taller than British");
                Check(tailY["ragdoll"]>tailY["british"]+2.5f,"Ragdoll plume tail not lifted above British");
                Check(peakWaddle["orange"]>peakWaddle["siamese"]*1.7,"Orange walk waddle did not exceed Siamese");
                Check(peakBank["silver"]>peakBank["british"]*1.35,"Silver corner banking did not exceed British");
                Check(sawInwardBank,"Corner banking did not lean inward into turn");
                Check(sawOppositeSWave,"Tail did not exhibit traveling S-wave curvature");
                Check(minLandingSettle<-.45 && finalLandingSettle<.12,"Elastic landing cushion did not compress and settle cleanly");

                // 5. Backward retreat stride: pushing cursor toward cat must reverse walk phase so
                //    planted paws stay pinned to the floor (zero moonwalk) without galloping backwards.
                SetBreed("black");
                Reset(); X=700; Y=650; double bNow=0;
                Point push=new Point(756,650);
                for(int i=0;i<15;i++) Step(push,bNow+=dt,dt,1,area,false);
                double phase0=phase, maxWorldFootSlip=0;
                int stanceSamples=0;
                double prevFootWorldX=0; bool hadPlanted=false;
                for(int i=0;i<36;i++) {
                    push.X-=2; // Approach pushing the cat backward (~120 px/s) while cursor stays in front
                    Step(push,bNow+=dt,dt,1,area,false);
                    bool planted=J[11].Y<4.8f && moveWeight>.85;
                    double footWorldX=X+J[11].X;
                    if(planted && hadPlanted) {
                        maxWorldFootSlip=Math.Max(maxWorldFootSlip,Math.Abs(footWorldX-prevFootWorldX));
                        stanceSamples++;
                    }
                    prevFootWorldX=footWorldX;
                    hadPlanted=planted;
                }
                Check(X<670 && Math.Sin(yaw)>.9,"Cat did not back up while facing approaching cursor");
                Check(phase<phase0-.4 && cadence<-.5 && runWeight<.05,
                      "Backward retreat did not reverse walk cycle (moonwalk detected)");
                Check(stanceSamples>=4 && maxWorldFootSlip<2.2,
                      "Planted paw skidded in world space during backward retreat (slip="+maxWorldFootSlip+")");

                // 6. Vertical alignment downward mouse approach onto cat (both standing facing UP and
                //    seated facing DOWN front-view pose): tail must sweep continuously with zero
                //    front-view cliff flicker, zero walk<->run flip pop, and zero dodge bioBlend snap.
                SetBreed("ragdoll");
                using(var hitTile=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var hitCanvas=new SKCanvas(hitTile)) {
                    foreach(bool fromSit in new[]{false,true})
                    foreach(int vy in new[]{2,5}) {
                        Reset(); X=800; Y=600; double vNow=0;
                        if(fromSit) {
                            for(int i=0;i<150;i++) Step(new Point(800,500),vNow+=dt,dt,1,area,false);
                        }
                        Joint prevRawTip=new Joint(), prevDispTip=new Joint();
                        bool hasTip=false;
                        double maxRawStep=0, maxDispStep=0;
                        for(int i=0;i<150;i++) {
                            int py=fromSit?Math.Min(710,500+i*vy):Math.Min(720,i<30?500:500+(i-30)*vy);
                            Point vp=new Point(800,py);
                            int hx=vp.X-(int)Math.Round(X)+160, hy=vp.Y-(int)Math.Round(Y)+160;
                            bool over=i>0 && hx>=0 && hy>=0 && hx<320 && hy<320 &&
                                hitTile.GetPixel(hx,hy).Alpha>180 && renderer.OnBody(hx,hy);
                            Step(vp,vNow+=dt,dt,1,area,over);
                            hitCanvas.Clear(SKColors.Transparent);
                            renderer.Draw(hitCanvas,this,160+(float)(X-Math.Round(X)),160+(float)(Y-Math.Round(Y)),1f);
                            Joint vex; var vdisp=FacePose(out vex);
                            for(int k=TailBase+1;k<=TailTip;k++) {
                                double rawBone=(J[k]-J[k-1]).Length;
                                if(!Living && returning<=0)
                                    Check(Math.Abs(rawBone-52.0/12)<.005,"SmoothStrideTail stretched tail bone");
                                Check(Math.Abs((vdisp[k]-vdisp[k-1]).Length-rawBone)<.01,
                                      "ApplyBioTail stretched tail bone during vertical approach");
                            }
                            if(hasTip) {
                                maxRawStep=Math.Max(maxRawStep,(J[TailTip]-prevRawTip).Length);
                                maxDispStep=Math.Max(maxDispStep,(vdisp[TailTip]-prevDispTip).Length);
                            }
                            prevRawTip=J[TailTip]; prevDispTip=vdisp[TailTip]; hasTip=true;
                        }
                        Check(maxRawStep<16 && maxDispStep<16,
                              "Vertical downward approach caused tail flicker (fromSit="+fromSit+", vy="+vy+
                              ", maxRaw="+maxRawStep+", maxDisp="+maxDispStep+")");
                    }
                }

                // 7. Post-roll tail anchor integrity: rolling 1 full turn (both directions, all 4 headings,
                //    standing & from Sit) must never poison smoothTailDir with the under-belly tucked roll
                //    tail or sweep the tail forward through the torso after landing.
                SetBreed("ragdoll");
                foreach(bool fromSit in new[]{false,true})
                foreach(int scrollDir in new[]{120,-120})
                foreach(double headingAngle in new[]{0,Math.PI/2,Math.PI,-Math.PI/2}) {
                    Reset(); X=800; Y=600; double rNow=0;
                    Point rp=new Point(800+(int)Math.Round(70*Math.Sin(headingAngle)),
                                       600+(int)Math.Round(45*Math.Cos(headingAngle)));
                    int preFrames=fromSit?150:40;
                    for(int i=0;i<preFrames;i++) Step(rp,rNow+=dt,dt,1,area,false);
                    Scroll(scrollDir,rNow);
                    for(int f=1;f<=38;f++) {
                        Step(rp,rNow+=dt,dt,1,area,false);
                        if(f<18) continue; // After 300ms 1-turn roll has landed
                        Joint rex; var rd=FacePose(out rex);
                        float anchorGap=(rd[TailBase]-rd[0]).Length;
                        Check(anchorGap>10.5f && anchorGap<14.5f,
                              "Post-roll tail base anchor drifted from pelvis (gap="+anchorGap+")");
                        Joint fwd=new Joint((float)Math.Sin(yaw),0f,(float)Math.Cos(yaw));
                        for(int k=TailBase+1;k<=TailBase+6;k++) {
                            double intoTorso=Dot(rd[k]-rd[0],fwd);
                            Check(intoTorso<2.0,
                                  "Post-roll tail clipped forward through torso (k="+k+", intoTorso="+intoTorso+
                                  ", yaw="+yaw+", scroll="+scrollDir+", fromSit="+fromSit+")");
                        }
                    }
                }

                // 8. Transition skeletal integrity audit: Roll entry/exit (RollBlend), Sit/Sleep BlendEntry,
                //    Sleep->ClickWake (no tail slicing through belly), and IconCarry 180-deg + overhead reversal
                //    must preserve tail bone lengths and pelvis anchor without spine/skull pancake collapse.
                SetBreed("ragdoll");
                {
                    // (a) RollWhileMoving: RollBlend frames must keep exact tail bone lengths (no bobtail stub!)
                    Reset(); X=800; Y=600; double sNow=0;
                    for(int i=0;i<20;i++) Step(new Point(870+i*5,600),sNow+=dt,dt,1,area,false);
                    Scroll(-120,sNow);
                    for(int i=0;i<24;i++) {
                        Step(new Point(970+i*5,600),sNow+=dt,dt,1,area,false);
                        Joint sex; var sd=FacePose(out sex);
                        for(int k=TailBase+1;k<=TailTip;k++) {
                            double bl=(sd[k]-sd[k-1]).Length;
                            Check(bl>4.0 && bl<4.6,"RollBlend crushed/stretched tail bone ("+bl+")");
                        }
                    }
                    // (b) Sleep -> ClickWake: tail must stay clear of mid-chest/belly (zero detached brown dots!)
                    Reset(); X=800; Y=600; sNow=0;
                    Enter(Activity.Sleep);
                    for(int i=0;i<25;i++) Step(new Point(860,600),sNow+=dt,dt,1,area,false);
                    Press("L",new Point(860,600),sNow,0);
                    for(int i=0;i<20;i++) {
                        Step(new Point(860,600),sNow+=dt,dt,1,area,false);
                        Joint sex; var sd=FacePose(out sex);
                        Joint fwd=new Joint((float)Math.Sin(yaw),0f,(float)Math.Cos(yaw));
                        for(int k=TailBase+1;k<=TailBase+6;k++)
                            Check(Dot(sd[k]-sd[0],fwd)<6.0,"Sleep->ClickWake dragged tail forward through torso");
                    }
                    // (c) IconCarry 180-deg + overhead reversal: rotating-frame turn keeps full anchor & bone length
                    Reset(); X=760; Y=600; sNow=0;
                    Point cp=new Point(800,600);
                    for(int i=0;i<15;i++) Step(cp,sNow+=dt,dt,1,area,false);
                    Press("L",cp,sNow,0,new IconHitInfo { Hit=true, IconRect=new Rectangle(776,576,48,48) });
                    for(int i=0;i<25;i++) { cp.X+=6; Step(cp,sNow+=dt,dt,1,area,false); }
                    for(int i=0;i<45;i++) {
                        if(i<25) cp.X-=6; else cp.Y-=5;
                        Step(cp,sNow+=dt,dt,1,area,false);
                        Joint sex; var sd=FacePose(out sex);
                        Check((sd[TailBase]-sd[0]).Length>10.5f,"IconCarry reversal collapsed tail anchor");
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check((sd[k]-sd[k-1]).Length>4.0f,"IconCarry reversal crushed tail bone");
                    }
                    Release(cp,sNow);
                }

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".biomechanics.png")) png.SaveTo(stream);
            }

            SetBreed("black");
            Reset();
        }

        void VerifyControlInteract(Rectangle area,Renderer renderer,string file)
        {
            // 1. Classifier unit checks (UIA ControlType IDs, read-only browser Document exclusion,
            //    Win32 class fallback, cursor semantic fallback)
            Check(ControlProbe.Classify(50004,null,0)==ControlKind.Input,"UIA Edit not classified as Input");
            Check(ControlProbe.Classify(50004,null,0,true,false)==ControlKind.None,"Read-only UIA Edit misclassified as Input");
            Check(ControlProbe.Classify(50030,null,CatCursor.Arrow,true,false)==ControlKind.None,"Read-only browser Document misclassified as Input");
            Check(ControlProbe.Classify(50030,null,CatCursor.Arrow,false,false)==ControlKind.None,"Non-editable browser Document with Arrow cursor misclassified as Input");
            Check(ControlProbe.Classify(50030,null,CatCursor.Text,false,false)==ControlKind.Input,"Editable Document with IBEAM not classified as Input");
            Check(ControlProbe.Classify(50030,null,0,false,true)==ControlKind.Input,"Writable Document not classified as Input");
            Check(ControlProbe.Classify(50000,null,0)==ControlKind.Button,"UIA Button not classified as Button");
            Check(ControlProbe.Classify(50002,null,0)==ControlKind.Button,"UIA CheckBox not classified as Button");
            Check(ControlProbe.Classify(50005,null,0)==ControlKind.Link,"UIA Hyperlink not classified as Link");
            Check(ControlProbe.Classify(50019,null,0)==ControlKind.Link,"UIA TabItem not classified as Link");
            Check(ControlProbe.Classify(50015,null,0)==ControlKind.Slider,"UIA Slider not classified as Slider");
            Check(ControlProbe.Classify(0,"Edit",0)==ControlKind.Input,"Win32 Edit fallback failed");
            Check(ControlProbe.Classify(0,"msctls_trackbar32",0)==ControlKind.Slider,"Win32 trackbar fallback failed");
            Check(ControlProbe.Classify(0,"Button",0)==ControlKind.Button,"Win32 Button fallback failed");
            Check(ControlProbe.Classify(0,"SysLink",0)==ControlKind.Link,"Win32 SysLink fallback failed");
            Check(ControlProbe.Classify(0,null,CatCursor.Text)==ControlKind.Input,"IBEAM cursor fallback failed");
            Check(ControlProbe.Classify(0,null,CatCursor.Link)==ControlKind.Link,"HAND cursor fallback failed");
            Check(ControlProbe.Classify(0,null,CatCursor.Arrow)==ControlKind.None,"Arrow cursor misclassified");
            Check(ControlProbe.Classify(50020,"Chrome_RenderWidgetHostHWND",CatCursor.Text,false,false)==ControlKind.None,
                  "Selectable read-only browser webpage text falsely classified as Input");
            Check(ControlProbe.Classify(50006,"Chrome_RenderWidgetHostHWND",CatCursor.Text,false,false)==ControlKind.None,
                  "Static browser image leaf falsely classified as Input");
            Check(ControlProbe.Classify(50025,"Chrome_RenderWidgetHostHWND",CatCursor.Text,false,false)==ControlKind.None,
                  "Custom UIA leaf (50025) falsely classified as Input");
            Check(ControlProbe.Classify(50007,"Chrome_RenderWidgetHostHWND",CatCursor.Text,false,false)==ControlKind.None,
                  "ListItem UIA leaf (50007) falsely classified as Input");
            Check(ControlProbe.ClassifyFocus(50004,null,false,false,false,false),"UIA Edit focus rejected");
            Check(!ControlProbe.ClassifyFocus(50004,null,true,false,false,false),"Read-only UIA Edit focus falsely accepted");
            Check(!ControlProbe.ClassifyFocus(50030,null,false,false,false,false),"Read-only browser Document focus falsely accepted");
            Check(ControlProbe.ClassifyFocus(50030,null,false,true,false,false),"Writable Document focus rejected");
            Check(ControlProbe.ClassifyFocus(50030,null,false,false,false,true),"ContentEditable Document with caret rejected");
            Check(ControlProbe.ClassifyFocus(0,"Scintilla",false,false,false,false),"Win32 Scintilla focus rejected");
            Check(ControlProbe.ClassifyFocus(0,null,false,false,true,false),"Win32 Caret focus rejected");

            const double dt=1.0/60;
            using(var sheet=new SKBitmap(1120,280,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(280,280,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var bg=new SKPaint { IsAntialias=true, Color=new SKColor(238,233,225) })
            using(var uiFill=new SKPaint { IsAntialias=true })
            using(var uiStroke=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=1.8f }) {
                g.Clear(new SKColor(248,246,242));

                // Panel 0: Input box hover + polite side perch + keyboard typing companion
                SetBreed("ragdoll");
                Reset(); X=770; Y=610; double now=0;
                var inputBox=new Rectangle(760,570,150,36);
                var inputInfo=new ControlHitInfo { Kind=ControlKind.Input, Bounds=inputBox, LargeArea=false, FromUia=true };
                Point inPt=new Point(820,588);
                for(int i=0;i<36;i++) {
                    bool key=(i>=10 && i%5==0);
                    SetControlHover(inputInfo,key,false);
                    Step(inPt,now+=dt,dt,1,area,false);
                    Joint ex; var dp=FacePose(out ex);
                    for(int leg=0;leg<4;leg++)
                        Check((dp[11+leg*5]-J[11+leg*5]).Length<.001f,"Input perch slid planted paw");
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Input perch stretched tail");
                }
                Check(ActiveControl==ControlKind.Input && TypingEnergy>.55f,"Input hover or typing energy failed");
                Check(X<inputBox.Left-16 || X>inputBox.Right+16,"Cat did not perch outside Input box");
                // Sustained keyboard typing (>6s without mouse movement) must NOT be interrupted by idle Turn/Sit/Daily
                // and once perched, head motion must stay silky-smooth across keystrokes (zero sudden head jitter!).
                double prevHeadY=0, prevRawY=0, prevBreath=0, prevBlend=0, prevTyping=0, maxHeadJump=0;
                string worstDiag="";
                bool hasPrevHead=false;
                for(int i=0;i<390;i++) {
                    bool key=(i%14==0);
                    SetControlHover(inputInfo,key,false);
                    Step(inPt,now+=dt,dt,1,area,false);
                    Joint hex; var hdisp=FacePose(out hex);
                    if(i>=60) {
                        if(hasPrevHead) {
                            double dj=Math.Abs(hdisp[4].Y-prevHeadY);
                            if(dj>maxHeadJump) {
                                maxHeadJump=dj;
                                worstDiag=string.Format(CultureInfo.InvariantCulture,
                                    "i={0} dDisp={1:F4} dRaw={2:F4} dBreath={3:F4} dBlend={4:F4} dTyp={5:F4} liv={6} act={7} clk={8:F3} spd={9:F4}",
                                    i,hdisp[4].Y-prevHeadY,J[4].Y-prevRawY,breathLevel-prevBreath,controlBlend-prevBlend,
                                    typingEnergy-prevTyping,Living,activity,clock,speed);
                            }
                        }
                        prevHeadY=hdisp[4].Y; prevRawY=J[4].Y; prevBreath=breathLevel; prevBlend=controlBlend; prevTyping=typingEnergy;
                        hasPrevHead=true;
                    }
                }
                Check(ActiveControl==ControlKind.Input && !Living && TypingEnergy>.5f,
                      "Sustained keyboard typing inside Input box was interrupted by idle actions");
                Check(maxHeadJump<.11,"Typing companion head motion jittered ("+worstDiag+")");
                {
                    g.DrawRoundRect(8,8,264,264,14,14,bg);
                    c.Clear(SKColors.Transparent);
                    float ox=110,oy=176,sc=1.18f;
                    float rx=ox+(float)((inputBox.Left-X)*sc), ry=oy+(float)((inputBox.Top-Y)*sc);
                    uiFill.Color=new SKColor(255,255,255,245); uiStroke.Color=new SKColor(96,154,232,240);
                    c.DrawRoundRect(rx,ry,inputBox.Width*sc,inputBox.Height*sc,6,6,uiFill);
                    c.DrawRoundRect(rx,ry,inputBox.Width*sc,inputBox.Height*sc,6,6,uiStroke);
                    uiStroke.Color=new SKColor(52,52,60,220);
                    c.DrawLine(rx+16,ry+9,rx+16,ry+inputBox.Height*sc-9,uiStroke);
                    renderer.Draw(c,this,ox,oy,sc);
                    g.DrawBitmap(tile,0,0);
                }

                // Panel 1: Button anti-flicker dwell + hunter crouch + rump wiggle + click still strikes
                SetBreed("black");
                Reset(); X=760; Y=600; now=0;
                var btnBox=new Rectangle(790,572,96,38);
                var btnInfo=new ControlHitInfo { Kind=ControlKind.Button, Bounds=btnBox, LargeArea=false, FromUia=true };
                Point btnPt=new Point(838,591);
                // Brief 50ms sweep must NOT trigger Button crouch
                for(int i=0;i<3;i++) { SetControlHover(btnInfo,false,false); Step(btnPt,now+=dt,dt,1,area,false); }
                Check(ActiveControl==ControlKind.None,"Button triggered before anti-flicker dwell");
                for(int i=0;i<42;i++) { SetControlHover(btnInfo,false,false); Step(btnPt,now+=dt,dt,1,area,false); }
                Joint btnEx; var btnDisp=FacePose(out btnEx);
                Check(ActiveControl==ControlKind.Button && btnDisp[2].Y<J[2].Y-1.5f,"Button hunter crouch missing");
                Check(X<btnBox.Left-14 || X>btnBox.Right+14,"Cat covered Button instead of perching beside it");
                {
                    g.DrawRoundRect(288,8,264,264,14,14,bg);
                    c.Clear(SKColors.Transparent);
                    float ox=104,oy=178,sc=1.22f;
                    float rx=ox+(float)((btnBox.Left-X)*sc), ry=oy+(float)((btnBox.Top-Y)*sc);
                    uiFill.Color=new SKColor(68,132,232,235); uiStroke.Color=new SKColor(42,92,184,245);
                    c.DrawRoundRect(rx,ry,btnBox.Width*sc,btnBox.Height*sc,8,8,uiFill);
                    c.DrawRoundRect(rx,ry,btnBox.Width*sc,btnBox.Height*sc,8,8,uiStroke);
                    renderer.Draw(c,this,ox,oy,sc);
                    g.DrawBitmap(tile,280,0);
                }
                int h0=Hits;
                Press("L",btnPt,now,0);
                for(int i=0;i<12;i++) Step(btnPt,now+=dt,dt,1,area,false);
                Check(Hits==h0+1,"Clicking a hovered Button did not fire paw strike");

                // Panel 2: Link curious upward peek + "?" mark + "?" tail hook
                SetBreed("calico");
                Reset(); X=760; Y=600; now=0;
                var linkBox=new Rectangle(795,578,105,24);
                var linkInfo=new ControlHitInfo { Kind=ControlKind.Link, Bounds=linkBox, LargeArea=false, FromUia=true };
                Point linkPt=new Point(840,590);
                for(int i=0;i<22;i++) { SetControlHover(linkInfo,false,false); Step(linkPt,now+=dt,dt,1,area,false); }
                Joint lnkEx; var lnkDisp=FacePose(out lnkEx);
                Check(ActiveControl==ControlKind.Link && LinkQuestionFx>.45f && lnkDisp[4].Y>J[4].Y+1.0f,
                      "Link curious peek or ? mark missing");
                {
                    g.DrawRoundRect(568,8,264,264,14,14,bg);
                    c.Clear(SKColors.Transparent);
                    float ox=104,oy=182,sc=1.22f;
                    float rx=ox+(float)((linkBox.Left-X)*sc), ry=oy+(float)((linkBox.Top-Y)*sc);
                    uiStroke.Color=new SKColor(46,112,218,240);
                    c.DrawLine(rx+4,ry+linkBox.Height*sc-4,rx+linkBox.Width*sc-4,ry+linkBox.Height*sc-4,uiStroke);
                    uiFill.Color=new SKColor(46,112,218,175);
                    c.DrawRoundRect(rx+6,ry+5,linkBox.Width*sc-12,7,3,3,uiFill);
                    renderer.Draw(c,this,ox,oy,sc);
                    g.DrawBitmap(tile,560,0);
                }

                // Panel 3: Slider hover + drag lock tracking below track
                SetBreed("silver");
                Reset(); X=750; Y=620; now=0;
                var sldBox=new Rectangle(740,564,160,22);
                var sldInfo=new ControlHitInfo { Kind=ControlKind.Slider, Bounds=sldBox, LargeArea=false, FromUia=true };
                Point sldPt=new Point(780,575);
                for(int i=0;i<14;i++) { SetControlHover(sldInfo,false,false); Step(sldPt,now+=dt,dt,1,area,false); }
                // Now hold mouse button and drag across slider (even passing ControlKind.None mid-drag!)
                for(int i=0;i<16;i++) {
                    sldPt.X+=5;
                    SetControlHover(new ControlHitInfo(),false,true);
                    Step(sldPt,now+=dt,dt,1,area,false);
                }
                Check(SliderDragging && ActiveControl==ControlKind.Slider,"Slider drag lock failed");
                Check(Y>sldBox.Bottom+45,"Cat head/ears obscured Slider track instead of clearing below it");
                {
                    g.DrawRoundRect(848,8,264,264,14,14,bg);
                    c.Clear(SKColors.Transparent);
                    float ox=135,oy=214,sc=1.18f;
                    float rx=ox+(float)((sldBox.Left-X)*sc), ry=oy+(float)((sldBox.Top-Y)*sc);
                    float thumbX=ox+(float)((sldPt.X-X)*sc), trackY=ry+sldBox.Height*sc*.5f;
                    uiFill.Color=new SKColor(196,200,206,245);
                    c.DrawRoundRect(rx,trackY-3,sldBox.Width*sc,6,3,3,uiFill);
                    uiFill.Color=new SKColor(92,188,96,245);
                    c.DrawRoundRect(rx,trackY-3,Math.Max(6,thumbX-rx),6,3,3,uiFill);
                    uiFill.Color=new SKColor(255,255,255,255); uiStroke.Color=new SKColor(62,146,68,255);
                    c.DrawCircle(thumbX,trackY,8,uiFill);
                    c.DrawCircle(thumbX,trackY,8,uiStroke);
                    renderer.Draw(c,this,ox,oy,sc);
                    g.DrawBitmap(tile,840,0);
                }
                // Release mouse button: slider lock must clear smoothly
                SetControlHover(new ControlHitInfo(),false,false);
                for(int i=0;i<40;i++) Step(sldPt,now+=dt,dt,1,area,false);
                Check(!SliderDragging && ActiveControl==ControlKind.None,"Slider drag lock did not clear after release");

                // Top-edge left/right sweep across browser tabs (TabItem=Link) and empty top strip
                // must NEVER cause left-right teleportation / flashing!
                SetBreed("black");
                Reset(); X=500; Y=92; now=0;
                double maxTopStep=0;
                for(int i=0;i<180;i++) {
                    // Sweep smoothly left <-> right along y=12 across 4 adjacent 220px browser tabs
                    double phaseT=i/60.0;
                    int tx=(int)Math.Round(600+260*Math.Sin(phaseT*1.6));
                    int tabIdx=Math.Max(0,tx/220);
                    var tabRect=new Rectangle(tabIdx*220,0,220,36);
                    var tabInfo=new ControlHitInfo { Kind=ControlKind.Link, Bounds=tabRect, LargeArea=false, FromUia=true };
                    SetControlHover(tabInfo,false,false);
                    double prevX=X;
                    Step(new Point(tx,12),now+=dt,dt,1,area,false);
                    if(i>2) maxTopStep=Math.Max(maxTopStep,Math.Abs(X-prevX));
                }
                Check(maxTopStep<18,"Top-edge tab sweep caused horizontal flash (maxStep="+maxTopStep+")");

                // Also test empty top edge (y=0, no controls) sweeping left <-> right (both slow and fast)
                foreach(double amp in new[]{240.0,360.0}) {
                    Reset(); X=500; Y=92; now=0;
                    double maxEmptyTopStep=0;
                    for(int i=0;i<120;i++) {
                        int tx=(int)Math.Round(600+amp*Math.Sin(i/20.0));
                        SetControlHover(new ControlHitInfo(),false,false);
                        double prevX=X;
                        Step(new Point(tx,0),now+=dt,dt,1,area,false);
                        if(i>2) maxEmptyTopStep=Math.Max(maxEmptyTopStep,Math.Abs(X-prevX));
                    }
                    Check(maxEmptyTopStep<28,"Empty top-edge left/right sweep caused flash (maxStep="+maxEmptyTopStep+")");
                }

                // Browser webpage / large-editor left <-> right traversal (even while LargeArea Input is
                // reported, e.g. over selectable webpage text or an editor!) must NEVER lock perchSide
                // or cause sideways crab-walking: cat must turn cleanly RIGHT when moving right and
                // turn cleanly LEFT when moving left (both at normal and slow browsing speeds).
                var bigDoc=new ControlHitInfo { Kind=ControlKind.Input, Bounds=new Rectangle(0,80,1920,960), LargeArea=true, FromUia=true };
                foreach(double stepPx in new[]{5.0,1.2}) {
                    Reset(); X=600; Y=500; now=0;
                    Point bp=new Point(680,500);
                    // First dwell so LargeArea Input perch engages on the left (perchSide = -1).
                    for(int i=0;i<30;i++) { SetControlHover(bigDoc,false,false); Step(bp,now+=dt,dt,1,area,false); }
                    Check(ActiveControl==ControlKind.Input,"Expected LargeArea Input to perch on stationary hover");
                    // Now move steadily LEFT across the browser/editor: cat MUST release perchSide and turn LEFT!
                    int frames=(int)Math.Round(340/stepPx);
                    double leftFacingSin=1;
                    for(int i=0;i<frames;i++) {
                        bp.X=(int)Math.Round(680-(i+1)*stepPx);
                        SetControlHover(bigDoc,false,false);
                        Step(bp,now+=dt,dt,1,area,false);
                        if(i>frames*2/3) leftFacingSin=Math.Min(leftFacingSin,Math.Sin(yaw));
                    }
                    Check(leftFacingSin<-.75,"Cat failed to turn LEFT while moving left over browser/editor (minSin="+leftFacingSin+", stepPx="+stepPx+")");
                    // Now reverse and move steadily RIGHT: cat MUST turn RIGHT!
                    double rightFacingSin=-1;
                    for(int i=0;i<frames;i++) {
                        bp.X=(int)Math.Round(340+(i+1)*stepPx);
                        SetControlHover(bigDoc,false,false);
                        Step(bp,now+=dt,dt,1,area,false);
                        if(i>frames*2/3) rightFacingSin=Math.Max(rightFacingSin,Math.Sin(yaw));
                    }
                    Check(rightFacingSin>.75,"Cat failed to turn RIGHT while moving right over browser/editor (maxSin="+rightFacingSin+", stepPx="+stepPx+")");
                }

                // Browser top-bar (y=18) left <-> right sweep: vertically clamped cat must turn clearly
                // RIGHT when moving right and LEFT when moving left instead of facing straight up and gliding.
                {
                    Reset(); X=500; Y=92; now=0;
                    double maxSinR=-1, minSinL=1;
                    for(int i=0;i<70;i++) {
                        SetControlHover(new ControlHitInfo(),false,false);
                        Step(new Point(520+i*6,18),now+=dt,dt,1,area,false);
                        if(i>=35) maxSinR=Math.Max(maxSinR,Math.Sin(yaw));
                    }
                    for(int i=0;i<70;i++) {
                        SetControlHover(new ControlHitInfo(),false,false);
                        Step(new Point(940-i*6,18),now+=dt,dt,1,area,false);
                        if(i>=35) minSinL=Math.Min(minSinL,Math.Sin(yaw));
                    }
                    Check(maxSinR>.82 && minSinL<-.82,"Cat translated sideways along browser top bar instead of turning left/right (maxSinR="+maxSinR+", minSinL="+minSinL+")");
                }

                // Slider left <-> right drag must turn cleanly RIGHT then LEFT below the track.
                {
                    Reset(); X=750; Y=640; now=0;
                    var sl=new Rectangle(500,564,480,22);
                    var slInfo=new ControlHitInfo { Kind=ControlKind.Slider, Bounds=sl, LargeArea=false, FromUia=true };
                    Point sp=new Point(640,575);
                    for(int i=0;i<14;i++) { SetControlHover(slInfo,false,false); Step(sp,now+=dt,dt,1,area,false); }
                    double maxSinR=-1, minSinL=1;
                    for(int i=0;i<50;i++) {
                        sp.X+=5;
                        SetControlHover(slInfo,false,true);
                        Step(sp,now+=dt,dt,1,area,false);
                        if(i>=28) maxSinR=Math.Max(maxSinR,Math.Sin(yaw));
                    }
                    for(int i=0;i<50;i++) {
                        sp.X-=5;
                        SetControlHover(slInfo,false,true);
                        Step(sp,now+=dt,dt,1,area,false);
                        if(i>=28) minSinL=Math.Min(minSinL,Math.Sin(yaw));
                    }
                    Check(maxSinR>.75 && minSinL<-.75,"Slider drag failed to turn right then left (maxSinR="+maxSinR+", minSinL="+minSinL+")");
                    SetControlHover(new ControlHitInfo(),false,false);
                }

                // Mid-screen wide control midpoint crossing must stay locked smoothly without side-flip flashing
                Reset(); X=700; Y=520; now=0;
                var wideBtn=new Rectangle(620,480,220,38);
                var wideInfo=new ControlHitInfo { Kind=ControlKind.Button, Bounds=wideBtn, LargeArea=false, FromUia=true };
                double maxMidStep=0;
                for(int i=0;i<120;i++) {
                    int tx=(int)Math.Round(730+60*Math.Sin(i/16.0));
                    SetControlHover(wideInfo,false,false);
                    double prevX=X;
                    Step(new Point(tx,499),now+=dt,dt,1,area,false);
                    if(i>2) maxMidStep=Math.Max(maxMidStep,Math.Abs(X-prevX));
                }
                Check(maxMidStep<16,"Mid-screen wide control crossing caused horizontal flash (maxStep="+maxMidStep+")");

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".controls.png")) png.SaveTo(stream);
            }

            // Focus & caret-aware typing avoidance checks (works even when cursor moved away or cat was sitting!)
            using(var tSheet=new SKBitmap(1080,340,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var tg=new SKCanvas(tSheet))
            using(var tile=new SKBitmap(340,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var tc=new SKCanvas(tile))
            using(var cardBg=new SKPaint { IsAntialias=true, Color=new SKColor(238,233,225) })
            using(var boxFill=new SKPaint { IsAntialias=true, Color=new SKColor(255,255,255,245) })
            using(var boxStroke=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=1.8f, Color=new SKColor(82,144,232,245) })
            using(var imeFill=new SKPaint { IsAntialias=true, Color=new SKColor(236,244,255,155) })
            using(var caretPaint=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=2.2f, Color=new SKColor(42,46,56,235) })
            using(var tagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,195) })
            using(var tagFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),13f))
            using(var tagTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                tg.Clear(new SKColor(248,246,242));

                // 1. Compact input box + mouse moved far away + cat was sitting right on top of the box
                SetBreed("ragdoll");
                Reset(); X=700; Y=560; double tNow=0;
                Point farCur=new Point(1200,720);
                Enter(Activity.Sit);
                var compactBox=new Rectangle(600,520,240,40);
                var compactCaret=new Rectangle(660,528,2,22);
                var compactFocus=new TypingFocusInfo { Active=true, FieldBounds=compactBox, HasCaret=true, CaretRect=compactCaret, LargeArea=false };
                Rectangle compactProtect=BuildTypingProtectRect(compactFocus,farCur,1);
                Check(CatOverlapsRect(X,Y,1,compactProtect),"Setup expected cat overlapping compact input box");
                double maxWalkStep=0;
                for(int i=0;i<90;i++) {
                    double prevX=X, prevY=Y;
                    SetControlHover(new ControlHitInfo(),false,false);
                    SetTypingFocus(compactFocus,i%8==0);
                    Step(farCur,tNow+=dt,dt,1,area,false);
                    if(i>0) maxWalkStep=Math.Max(maxWalkStep,Length(X-prevX,Y-prevY));
                    Joint tex; var tdp=FacePose(out tex);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((tdp[k]-tdp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Typing avoid stretched tail");
                }
                Check(TypingAvoiding && !Living && !CatOverlapsRect(X,Y,1,compactProtect),
                      "Sitting cat did not walk cleanly clear of focused compact input box");
                Check(maxWalkStep<14,"Typing avoid teleported instead of walking smoothly (maxStep="+maxWalkStep+")");
                Check(ActiveControl==ControlKind.Input && TypingEnergy>.45f,"Typing avoid did not enter listening state");
                // Continue typing briefly so cat settles into cozy seated companion posture with visible lively motion
                double swayMinX=1e9, swayMaxX=-1e9;
                for(int i=0;i<60;i++) {
                    SetTypingFocus(compactFocus,i%8==0);
                    Step(farCur,tNow+=dt,dt,1,area,false);
                    Joint lex; var ldp=FacePose(out lex);
                    swayMinX=Math.Min(swayMinX,ldp[4].X);
                    swayMaxX=Math.Max(swayMaxX,ldp[4].X);
                }
                Check(TypingSitBlend>.75f,"Typing companion did not settle into seated posture (blend="+TypingSitBlend+")");
                Check(swayMaxX-swayMinX>1.2,"Typing companion head stayed frozen while typing (dx="+(swayMaxX-swayMinX)+")");
                {
                    tg.DrawRoundRect(12,10,340,320,14,14,cardBg);
                    tc.Clear(SKColors.Transparent);
                    float cx=170, cy=176, sc=0.90f;
                    float refX=compactBox.Left+compactBox.Width*.5f, refY=compactBox.Top+compactBox.Height*.5f;
                    float rx=cx+(compactBox.Left-refX)*sc, ry=cy+(compactBox.Top-refY)*sc;
                    tc.DrawRoundRect(rx,ry,compactBox.Width*sc,compactBox.Height*sc,7,7,boxFill);
                    tc.DrawRoundRect(rx,ry,compactBox.Width*sc,compactBox.Height*sc,7,7,boxStroke);
                    float kx=cx+(compactCaret.Left-refX)*sc, ky=cy+(compactCaret.Top-refY)*sc;
                    tc.DrawLine(kx,ky,kx,ky+compactCaret.Height*sc,caretPaint);
                    renderer.Draw(tc,this,cx+(float)(X-refX)*sc,cy+(float)(Y-refY)*sc,sc);
                    tg.DrawBitmap(tile,12,10);
                    tg.DrawRoundRect(22,20,210,22,7,7,tagBg);
                    tg.DrawText("Input Box · Zero Occlusion",30,36,tagFont,tagTxt);
                }

                // 2. Large editor + blinking caret shifts onto cat's new spot -> cat sidesteps again!
                //    Also verify smooth caret-following escort when caret jumps far away (>260px) along a document.
                SetBreed("siamese");
                Reset(); X=710; Y=540; tNow=0;
                Point edCur=new Point(1400,820);
                var edField=new Rectangle(120,100,1680,960);
                var edCaret1=new Rectangle(700,510,2,24);
                var edFocus=new TypingFocusInfo { Active=true, FieldBounds=edField, HasCaret=true, CaretRect=edCaret1, LargeArea=true };
                Rectangle edProt1=BuildTypingProtectRect(edFocus,edCur,1);
                for(int i=0;i<90;i++) {
                    SetTypingFocus(edFocus,i%8==0);
                    Step(edCur,tNow+=dt,dt,1,area,false);
                }
                Check(TypingAvoiding && !CatOverlapsRect(X,Y,1,edProt1),"Cat did not clear large editor caret/IME zone");
                // Move caret far away (>320px right) -> cat should politely escort closer while staying zero-occlusion!
                double beforeEscortX=X;
                edFocus.CaretRect=new Rectangle((int)Math.Round(X+340),510,2,24);
                Rectangle edProtEscort=BuildTypingProtectRect(edFocus,edCur,1);
                for(int i=0;i<95;i++) {
                    SetTypingFocus(edFocus,i%8==0);
                    Step(edCur,tNow+=dt,dt,1,area,false);
                }
                Check(TypingAvoiding && X>beforeEscortX+80 && !CatOverlapsRect(X,Y,1,edProtEscort),
                      "Typing companion stayed frozen instead of escorting moving caret (dx="+(X-beforeEscortX)+")");
                // Move caret right onto where the cat is standing -> must sidestep again!
                edFocus.CaretRect=new Rectangle((int)Math.Round(X),(int)Math.Round(Y-35),2,24);
                Rectangle edProt2=BuildTypingProtectRect(edFocus,edCur,1);
                for(int i=0;i<95;i++) {
                    SetTypingFocus(edFocus,i%8==0);
                    Step(edCur,tNow+=dt,dt,1,area,false);
                }
                Check(TypingAvoiding && !CatOverlapsRect(X,Y,1,edProt2),"Cat failed to re-avoid when caret moved onto it");
                {
                    tg.DrawRoundRect(370,10,340,320,14,14,cardBg);
                    tc.Clear(SKColors.Transparent);
                    float cx=170, cy=166, sc=0.68f;
                    float refX=(float)((edFocus.CaretRect.Left+X)*.5), refY=(float)((edFocus.CaretRect.Top+Y)*.5);
                    float px0=cx+(edProt2.Left-refX)*sc, py0=cy+(edProt2.Top-refY)*sc;
                    tc.DrawRoundRect(px0,py0,edProt2.Width*sc,edProt2.Height*sc,8,8,imeFill);
                    tc.DrawRoundRect(px0,py0,edProt2.Width*sc,edProt2.Height*sc,8,8,boxStroke);
                    float kx=cx+(edFocus.CaretRect.Left-refX)*sc, ky=cy+(edFocus.CaretRect.Top-refY)*sc;
                    tc.DrawLine(kx,ky,kx,ky+edFocus.CaretRect.Height*sc,caretPaint);
                    renderer.Draw(tc,this,cx+(float)(X-refX)*sc,cy+(float)(Y-refY)*sc,sc);
                    tg.DrawBitmap(tile,370,10);
                    tg.DrawRoundRect(380,20,224,22,7,7,tagBg);
                    tg.DrawText("Editor Caret · Dynamic Sidestep",388,36,tagFont,tagTxt);
                }

                // 3. Top wide address bar -> cat must clear BELOW with ears completely under bar
                SetBreed("black");
                Reset(); X=620; Y=115; tNow=0;
                var addrBox=new Rectangle(320,52,640,36);
                var addrFocus=new TypingFocusInfo { Active=true, FieldBounds=addrBox, HasCaret=true, CaretRect=new Rectangle(520,58,2,22), LargeArea=true };
                Rectangle addrProt=BuildTypingProtectRect(addrFocus,new Point(1100,400),1);
                for(int i=0;i<90;i++) {
                    SetTypingFocus(addrFocus,i%8==0);
                    Step(new Point(1100,400),tNow+=dt,dt,1,area,false);
                }
                Check(TypingAvoiding && !CatOverlapsRect(X,Y,1,addrProt) && !CatOverlapsRect(X,Y,1,addrBox),
                      "Cat ears overlapped top address bar during typing");
                {
                    tg.DrawRoundRect(728,10,340,320,14,14,cardBg);
                    tc.Clear(SKColors.Transparent);
                    float cx=170, cy=74, sc=0.82f;
                    float refX=(float)X, refY=addrBox.Top+addrBox.Height*.5f;
                    float rx=cx+(addrBox.Left-refX)*sc, ry=cy+(addrBox.Top-refY)*sc;
                    tc.DrawRoundRect(rx,ry,addrBox.Width*sc,addrBox.Height*sc,7,7,boxFill);
                    tc.DrawRoundRect(rx,ry,addrBox.Width*sc,addrBox.Height*sc,7,7,boxStroke);
                    float kx=cx+(addrFocus.CaretRect.Left-refX)*sc, ky=cy+(addrFocus.CaretRect.Top-refY)*sc;
                    tc.DrawLine(kx,ky,kx,ky+addrFocus.CaretRect.Height*sc,caretPaint);
                    renderer.Draw(tc,this,cx+(float)(X-refX)*sc,cy+(float)(Y-refY)*sc,sc);
                    tg.DrawBitmap(tile,728,10);
                    tg.DrawRoundRect(738,20,214,22,7,7,tagBg);
                    tg.DrawText("Top Address Bar · Ear Clearance",746,36,tagFont,tagTxt);
                }

                // 4. Bottom chat box near monitor floor -> cat must clear above/beside without clipping floor
                Reset(); X=720; Y=1390; tNow=0;
                var chatBox=new Rectangle(460,1340,560,46);
                var chatFocus=new TypingFocusInfo { Active=true, FieldBounds=chatBox, HasCaret=true, CaretRect=new Rectangle(620,1350,2,22), LargeArea=true };
                Rectangle chatProt=BuildTypingProtectRect(chatFocus,new Point(1300,700),1);
                for(int i=0;i<110;i++) {
                    SetTypingFocus(chatFocus,i%8==0);
                    Step(new Point(1300,700),tNow+=dt,dt,1,area,false);
                }
                Check(TypingAvoiding && !CatOverlapsRect(X,Y,1,chatProt) && !CatOverlapsRect(X,Y,1,chatBox),
                      "Cat overlapped bottom chat input box during typing");

                // 5. Far-away sitting cat must NOT be disturbed when typing elsewhere
                Reset(); X=220; Y=1200; tNow=0;
                Enter(Activity.Sit);
                for(int i=0;i<30;i++) {
                    SetTypingFocus(compactFocus,i%6==0);
                    Step(new Point(1400,400),tNow+=dt,dt,1,area,false);
                }
                Check(!TypingAvoiding && activity==Activity.Sit,"Far-away sitting cat was needlessly disturbed by typing");

                // 6. Window-perched cat must hop off if Ctrl+L focuses top address bar right under its paws
                SetBreed("ragdoll");
                Reset(); X=520; Y=310; tNow=0;
                var pWin=new Rectangle(360,260,640,420);
                SetWindowEdge(new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x3333), Rect=pWin });
                for(int i=0;i<90;i++) Step(new Point(580,266),tNow+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before Ctrl+L typing clash test");
                var pAddr=new TypingFocusInfo { Active=true, FieldBounds=new Rectangle(400,266,520,34), HasCaret=true, CaretRect=new Rectangle((int)Math.Round(X),272,2,20), LargeArea=false };
                Rectangle pAddrProt=BuildTypingProtectRect(pAddr,new Point(580,266),1);
                for(int i=0;i<120;i++) {
                    SetTypingFocus(pAddr,i%8==0);
                    Step(new Point(580,266),tNow+=dt,dt,1,area,false);
                }
                Check(!WindowPerched && !CatOverlapsRect(X,Y,1,pAddrProt),"Perched cat did not hop down and clear focused address bar");
                SetWindowEdge(new WindowEdgeInfo());

                // 7. Moving mouse cleanly exits typing avoidance without snap
                for(int i=0;i<15;i++) {
                    SetTypingFocus(pAddr,false);
                    Step(new Point(740+i*10,500),tNow+=dt,dt,1,area,false);
                }
                Check(!TypingAvoiding,"Mouse movement did not exit typing avoidance");
                SetTypingFocus(new TypingFocusInfo(),false);

                // 7B. 180-degree walk-away -> sit blend in StepTypingAvoid must preserve torso length (no pancake collapse)
                //     and exit smoothly via ReleasePose (returning > 0).
                SetBreed("orange"); Reset(); X=720; Y=560; tNow=0;
                var upBox=new TypingFocusInfo { Active=true, FieldBounds=new Rectangle(500,580,440,42), HasCaret=true, CaretRect=new Rectangle(720,588,2,24), LargeArea=false };
                double minSpineLen=999;
                for(int i=0;i<90;i++) {
                    SetTypingFocus(upBox,i%6==0);
                    Step(new Point(1300,600),tNow+=dt,dt,1,area,false);
                    if(TypingAvoiding) minSpineLen=Math.Min(minSpineLen,(J[2]-J[0]).Length);
                }
                Check(TypingAvoiding && minSpineLen>14.0,"Typing avoid 180-deg sit collapsed spine (minSpine="+minSpineLen+")");
                SetTypingFocus(new TypingFocusInfo(),false);
                Step(new Point(1340,600),tNow+=dt,dt,1,area,false);
                Check(!TypingAvoiding && returning>0,"Exiting seated typing avoid did not call ReleasePose()");

                // 7C. Stun() while TypingAvoiding must immediately clear TypingAvoiding.
                SetBreed("black"); Reset(); X=720; Y=560; tNow=0;
                for(int i=0;i<15;i++) { SetTypingFocus(compactFocus,i%5==0); Step(farCur,tNow+=dt,dt,1,area,false); }
                Check(TypingAvoiding,"Expected TypingAvoiding before Stun check");
                Stun(tNow);
                Check(Stunned && !TypingAvoiding,"Stun() did not cancel TypingAvoiding");
                SetTypingFocus(new TypingFocusInfo(),false);

                // 8. Passive hover over a LargeArea Input with zero typing must release after ~1.2s
                //    instead of holding a permanent browser-page crouch retreat!
                SetBreed("black");
                Reset(); X=700; Y=500; tNow=0;
                var passiveDoc=new ControlHitInfo { Kind=ControlKind.Input, Bounds=new Rectangle(0,80,1920,960), LargeArea=true, FromUia=true };
                for(int i=0;i<25;i++) { SetControlHover(passiveDoc,false,false); Step(new Point(780,500),tNow+=dt,dt,1,area,false); }
                Check(ActiveControl==ControlKind.Input,"Expected passive LargeArea Input to engage briefly");
                for(int i=0;i<140;i++) { SetControlHover(passiveDoc,false,false); Step(new Point(780,500),tNow+=dt,dt,1,area,false); }
                Check(ActiveControl==ControlKind.None,"Passive LargeArea Input held retreat indefinitely without typing");

                using(var png=tSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".typing-avoid.png")) png.SaveTo(stream);
            }

            SetBreed("black");
            Reset();
        }

        void VerifyMoodAndPersonality(Rectangle area)
        {
            const double dt=1.0/60;
            // 1. Validate custom mood parser & all 8 personality definitions.
            Check(ValidMood("auto")=="auto" && ValidMood("0,50,100,25,75")=="0,50,100,25,75","Valid mood rejected");
            Check(ValidMood("101,0,0,0,0")=="auto" && ValidMood("-1,0,0,0,0")=="auto" &&
                  ValidMood("1,2,3,4")=="auto" && ValidMood("01,2,3,4,5")=="auto" && ValidMood("bad")=="auto",
                  "Invalid mood string was not rejected");
            Check(Personalities.Length==8,"Expected 8 personality profiles");
            foreach(var prof in Personalities) {
                Check(prof.Base.Length==5 && prof.Favorites.Length==3,"Malformed personality "+prof.Key);
                foreach(int v in prof.Base) Check(v>=0 && v<=100,"Personality stat out of range");
                foreach(string fav in prof.Favorites)
                    Check(Array.IndexOf(repertoire,fav)>=0,"Unknown favorite daily "+fav);
            }

            // 2. Auto mood dynamically responds to rapid movement vs quiet rest.
            ConfigurePersonality("hunter","auto");
            Reset(); X=750; Y=600;
            double baseExcite=MoodExcitement, baseSleepy=MoodSleepiness;
            for(int i=0;i<120;i++) Step(new Point(800+(i%2==0?80:-80),600),i*dt,dt,1,area,false);
            Check(MoodExcitement>baseExcite+.15 && MoodSleepiness<baseSleepy,"Auto mood did not rise on activity");
            double activeExcite=MoodExcitement, activeSleepy=MoodSleepiness;
            for(int i=120;i<120+60*12;i++) Step(new Point(800,600),i*dt,dt,1,area,false);
            Check(MoodExcitement<activeExcite-.15 && MoodSleepiness>activeSleepy+.08,"Auto mood did not calm during rest");

            // 3. Fixed mood presets produce distinct tempo, sleep cadence, eyelid droop, smile and first daily.
            ConfigurePersonality("hunter","26,30,16,65,86"); // Sleepy
            Reset(); X=750; Y=600;
            Check(DailyTempo<1.0 && SleepRounds==1,"Sleepy mood tempo or sleep rounds wrong");
            for(int i=0;i<120;i++) Step(new Point(800,600),i*dt,dt,1,area,false);
            Check(LiveOpen<.82f,"Sleepy mood did not show drowsy calm eyelids");
            Check(ChooseDaily()=="dream","Sleepy mood did not prefer dream");

            ConfigurePersonality("hunter","95,65,82,40,5"); // Energetic
            Reset(); X=750; Y=600;
            Check(DailyTempo>1.10 && SleepRounds==3,"Energetic mood tempo or sleep rounds wrong");
            Check(ChooseDaily()=="pounce","Energetic mood did not prefer pounce");

            ConfigurePersonality("hunter","52,45,33,93,26"); // Affectionate
            Reset(); X=750; Y=600;
            for(int i=0;i<120;i++) Step(new Point(800,600),i*dt,dt,1,area,false);
            Joint affExpr; FacePose(out affExpr);
            Check(affExpr.X>.10f,"Affectionate mood did not show warm calm smile");
            Check(ChooseDaily()=="rub","Affectionate mood did not prefer rub");

            ConfigurePersonality("hunter","68,93,42,35,22"); // Curious
            Reset(); X=750; Y=600;
            Check(ChooseDaily()=="tilt","Curious mood did not prefer tilt");

            // 4. Every personality & fixed mood still covers all 13 daily actions without duplicates per round.
            foreach(string pk in new[]{"hunter","lazy","clingy","chatty","hyper","mischief","curious","gentle"}) {
                ConfigurePersonality(pk,"auto");
                var round=new System.Collections.Generic.HashSet<string>();
                string first=ChooseDaily();
                Check(first==FindPersonality(pk).Favorites[0],"Personality "+pk+" did not open with signature action");
                round.Add(first);
                for(int k=1;k<repertoire.Length;k++)
                    Check(round.Add(ChooseDaily()),"Duplicate daily inside cycle for "+pk);
                Check(round.Count==13,"Missing daily actions for "+pk);
            }
            ConfigurePersonality("hunter","auto");
            Reset();

            // 5. Audio event hooks (meow, swat, tug start/end, sleep purr) and high-effort tug sweat drops.
            int m0=SoundMeowEvents, sw0=SoundSwatEvents, ts0=SoundTugStartEvents, te0=SoundTugEndEvents;
            X=750; Y=600;
            Step(new Point(800,600),0,dt,1,area,false);
            TriggerMeow(.05);
            Step(new Point(800,600),.25,dt,1,area,false);
            Check(SoundMeowEvents==m0+1 && Meow>.3f,"TriggerMeow did not fire meow sound or bubble");
            Press("L",new Point(800,600),.3,0);
            for(int i=1;i<=12;i++) Step(new Point(800,600),.3+i*dt,dt,1,area,false);
            Check(SoundSwatEvents>sw0,"Paw strike did not fire swat audio event");
            Press("L",new Point(800,600),.6,11);
            bool sawTugSweat=false;
            for(int i=1;i<=25;i++) {
                Step(new Point(800+i*14,600),.6+i*dt,dt,1,area,false);
                if(SweatFx>.25f) sawTugSweat=true;
            }
            Check(SoundTugStartEvents==ts0+1 && sawTugSweat,"Window tug missed start sound or high-effort sweat");
            Release(new Point(800+25*14,600),1.1);
            Check(SoundTugEndEvents==te0+1,"Window tug release missed end sound");
            Reset(); Enter(Activity.Sleep);
            Check(Sleeping,"Sleep state flag not exposed for purr audio");
            Reset();
        }

        void VerifyLivelinessV2(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;

            // 1. Dynamic feline pupil dilation (narrow calm slit vs wide hunter boba) + button chatter sound
            SetBreed("black");
            ConfigurePersonality("hunter","26,30,16,65,86"); // Sleepy/calm
            Reset(); X=800; Y=600; double now=0;
            for(int i=0;i<150;i++) Step(new Point(800,680),now+=dt,dt,1,area,false);
            Check(PupilDilation<.28f,"Calm/drowsy pupil did not narrow into a feline slit (dil="+PupilDilation+")");

            ConfigurePersonality("hunter","auto");
            Reset(); X=760; Y=600; now=0;
            int ch0=SoundChatterEvents;
            var btnBox=new Rectangle(790,572,96,38);
            var btnInfo=new ControlHitInfo { Kind=ControlKind.Button, Bounds=btnBox, LargeArea=false, FromUia=true };
            Point btnPt=new Point(838,591);
            for(int i=0;i<60;i++) {
                SetControlHover(btnInfo,false,false);
                Step(btnPt,now+=dt,dt,1,area,false);
            }
            Check(PupilDilation>.85f,"Button stalking did not dilate pupils wide (dil="+PupilDilation+")");
            Check(SoundChatterEvents==ch0+1,"Button pre-pounce wiggle did not fire hunter chatter sound");
            SetControlHover(new ControlHitInfo(),false,false);

            // High-speed sprint also dilates pupils wide
            Reset(); X=500; Y=600; now=0;
            for(int i=0;i<36;i++) Step(new Point(580+i*18,600),now+=dt,dt,1,area,false);
            Check(PupilDilation>.85f,"Sprint did not dilate pupils wide (dil="+PupilDilation+")");

            // 2. 1:1 Breed-to-Personality temperament mapping (4 Pettable breeds vs 4 Aloof breeds):
            //    - Aloof breeds (black, silver, calico, tuxedo): strictly non-pettable — ALWAYS dodge crisply,
            //      even when gently rubbed or set to Affectionate mood!
            //    - Pettable breeds (orange, british, siamese, ragdoll): NEVER dodge, welcome approaching hand,
            //      and melt seamlessly into head-rub bliss or rump elevator-butt!
            foreach(string bk in new[]{"black","silver","calico","tuxedo"}) {
                SetBreed(bk);
                SetMood("52,45,33,93,26"); // Even Affectionate mood cannot override aloof dodge
                Check(!CanPet,"Aloof breed "+bk+" should not be pettable");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<15;i++) Step(new Point(800,680),now+=dt,dt,1,area,false);
                int hxA=(int)Math.Round(X+J[4].X), hyA=(int)Math.Round(Y+Project(J[4]));
                bool aloofDodged=false;
                for(int i=0;i<40;i++) {
                    int rx=hxA+(int)Math.Round(10*Math.Sin(i*.28));
                    Step(new Point(rx,hyA),now+=dt,dt,1,area,true);
                    Check(!Petting,"Aloof breed "+bk+" falsely entered petting");
                    if(dodging>0) aloofDodged=true;
                }
                Check(aloofDodged,"Aloof breed "+bk+" failed to dodge cleanly on touch");
            }

            foreach(string bk in new[]{"orange","british","siamese","ragdoll"}) {
                SetBreed(bk);
                SetMood("auto");
                Check(CanPet,"Affectionate breed "+bk+" should be pettable");
            }

            // Verify fast jab on an aloof cat still triggers jump dodge cleanly
            SetBreed("black");
            ConfigurePersonality("hunter","auto");
            Reset(); X=800; Y=600; now=0;
            Step(new Point(890,570),now+=dt,dt,1,area,false);
            bool dodgedFast=false;
            for(int i=0;i<15;i++) {
                Step(new Point(800,570),now+=dt,dt,1,area,i<8);
                if(dodging>0) dodgedFast=true;
            }
            Check(dodgedFast && !Petting,"Fast jab onto aloof cat failed to dodge");

            // Gentle head rub on a pettable cat (both standing and from Activity.Watch)
            SetBreed("ragdoll");
            ConfigurePersonality("clingy","auto");
            foreach(bool fromWatch in new[]{false,true}) {
                Reset(); X=800; Y=600; now=0;
                int pre=fromWatch?140:20;
                for(int i=0;i<pre;i++) Step(new Point(800,690),now+=dt,dt,1,area,false);
                if(fromWatch) {
                    Step(new Point(804,686),now+=dt,dt,1,area,false);
                    Check(activity==Activity.Watch,"Expected Watch before seated-to-pet test");
                }
                int tr0=SoundTrillEvents;
                double aff0=MoodAffection;
                int hx=(int)Math.Round(X+J[4].X), hy=(int)Math.Round(Y+Project(J[4]));
                for(int i=0;i<90;i++) {
                    int rx=hx+(int)Math.Round(12*Math.Sin(i*.28));
                    int ry=hy+(int)Math.Round(3*Math.Cos(i*.28));
                    Step(new Point(rx,ry),now+=dt,dt,1,area,true);
                    Check(dodging==0,"Pettable cat dodged during head-rub petting (fromWatch="+fromWatch+")");
                    if(i>=35) {
                        Joint ex; var dp=FacePose(out ex);
                        for(int leg=0;leg<4;leg++)
                            Check((dp[11+leg*5]-J[11+leg*5]).Length<.001f,"Head rub slid planted paw");
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Head rub stretched tail");
                        var left=new Renderer.EarFrame(dp,0);
                        var right=new Renderer.EarFrame(dp,1);
                        Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.06f &&
                              Math.Abs((left.Tip-left.Root).Length-20.046f)<.06f &&
                              Math.Abs((right.Tip-right.Root).Length-20.046f)<.06f,"Head rub distorted ear geometry");
                    }
                }
                Check(Petting && PetRumpMix<.35f && HappyFx>.45f && PurrIntensity>.55f,
                      string.Format(CultureInfo.InvariantCulture,
                      "Head rub missed petting bliss/hearts/purr (fromWatch={0}, pet={1}, rump={2:F2}, happy={3:F2}, purr={4:F2}, rev={5}, path={6:F1})",
                      fromWatch,Petting,PetRumpMix,HappyFx,PurrIntensity,petReversals,petPath));
                Check(SoundTrillEvents>=tr0+1 && MoodAffection>aff0,"Head rub missed Brrp trill or affection gain");
            }

            // 3. Back/rump scratch ("elevator butt") on a naturally pettable breed (Orange Tabby)
            SetBreed("orange");
            SetMood("auto");
            Reset(); X=800; Y=600; now=0;
            // Face right so pelvis and chest are clearly separated laterally
            for(int i=0;i<30;i++) Step(new Point(875,600),now+=dt,dt,1,area,false);
            int rumpX=(int)Math.Round(X+J[0].X), rumpY=(int)Math.Round(Y+Project(J[0]));
            bool sawElevatorButt=false;
            for(int i=0;i<85;i++) {
                int rx=rumpX+(int)Math.Round(10*Math.Sin(i*.30));
                int ry=rumpY+(int)Math.Round(3*Math.Cos(i*.30));
                Step(new Point(rx,ry),now+=dt,dt,1,area,true);
                Check(dodging==0,"Pettable cat dodged during rump scratch");
                if(i>=45) {
                    Joint ex; var dp=FacePose(out ex);
                    for(int leg=0;leg<4;leg++)
                        Check((dp[11+leg*5]-J[11+leg*5]).Length<.001f,"Elevator butt slid planted paw");
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Elevator butt stretched tail");
                    if(PetRumpMix>.65f && dp[0].Y>J[0].Y+3.0f && dp[2].Y<J[2].Y-1.0f && dp[TailTip].Y>J[TailTip].Y+4.0f)
                        sawElevatorButt=true;
                }
            }
            Check(sawElevatorButt && PurrIntensity>.55f,"Rump scratch did not trigger elevator butt pelvis lift + chest dip + high tail");

            // 3b. Real pixel-mask desktop petting scenarios on Pettable cats (matching live Prototype.cs Alpha>180 && OnBody):
            //     sitting approach + wide overshoot rubs, quick flick + brisk scritches + stationary linger (zero dodge),
            //     ultra-slow [1,0,1,0] quantized stroke, circular head rub ("揉猫头"), and standing approach WITHOUT backing away!
            using(var hitTile=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var hitCanvas=new SKCanvas(hitTile)) {
                Func<Point,bool> hitStep=delegate(Point pt) {
                    int hx2=pt.X-(int)Math.Round(X)+160, hy2=pt.Y-(int)Math.Round(Y)+160;
                    bool over=hx2>=0 && hy2>=0 && hx2<320 && hy2<320 &&
                        hitTile.GetPixel(hx2,hy2).Alpha>180 && renderer.OnBody(hx2,hy2);
                    Step(pt,now+=dt,dt,1,area,over);
                    hitCanvas.Clear(SKColors.Transparent);
                    renderer.Draw(hitCanvas,this,160+(float)(X-Math.Round(X)),160+(float)(Y-Math.Round(Y)),1f);
                    return over;
                };

                // (a) Sitting cat: move from 85px away onto head then wide +-28px rubs
                SetBreed("ragdoll"); ConfigurePersonality("clingy","auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<145;i++) hitStep(new Point(885,574));
                Check(activity==Activity.Sit,"Expected Sit before sitting-cat petting test");
                Point cp=new Point(885,574);
                for(int i=1;i<=17;i++) { cp=new Point(885-i*5,574); hitStep(cp); Check(dodging==0,"Dodged while reaching onto sitting pettable cat"); }
                for(int i=0;i<90;i++) {
                    cp=new Point(800+(int)Math.Round(28*Math.Sin(i*.24)),574);
                    hitStep(cp);
                    Check(dodging==0,"Dodged during wide overshoot head rub on sitting pettable cat");
                }
                Check(Petting && PurrIntensity>.5f,"Failed to pet sitting cat with wide overshoot strokes");

                // (b) Standing pettable cat: cursor approaching head does NOT make the cat back away!
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) hitStep(new Point(860,574));
                double standX0=X;
                for(int i=1;i<=20;i++) {
                    hitStep(new Point(860-i*3,574)); // Move straight from 860 -> 800 onto cat's head
                    Check(dodging==0,"Pettable cat dodged during gentle standing approach");
                }
                Check(Math.Abs(X-standX0)<3.0,"Pettable cat backed away from approaching hand (dx="+(X-standX0)+")");
                // Smooth gentle one-way stroke over head also triggers petting without requiring rapid wiggle
                for(int i=0;i<20;i++) {
                    hitStep(new Point(800-i,574));
                    Check(dodging==0,"Pettable cat dodged during smooth stroke");
                }
                Check(Petting,"Smooth gentle stroke on pettable cat did not trigger petting");

                // (c) Quick flick + brisk 700 px/s scritches + stationary cursor parked on head -> ZERO dodge!
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) hitStep(new Point(890,574));
                for(int i=1;i<=8;i++) {
                    hitStep(new Point(890-i*12,574));
                    Check(dodging==0,"Pettable cat dodged quick flick");
                }
                int anchorX=(int)Math.Round(X+J[4].X), anchorY=(int)Math.Round(Y+Project(J[4]));
                for(int i=0;i<60;i++) {
                    hitStep(new Point(anchorX+(int)Math.Round(22*Math.Sin(i*.52)),anchorY));
                    Check(dodging==0,"Pettable cat dodged brisk scritches");
                }
                Check(Petting,"Failed to enter petting during brisk scritches");
                Point restPt=new Point(anchorX,anchorY);
                for(int i=0;i<90;i++) {
                    hitStep(restPt);
                    Check(dodging==0,"Pettable cat dodged stationary cursor resting on head");
                }

                // (d) Ultra-slow quantized petting ([1, 0, 1, 0] px/frame at 60 Hz)
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<145;i++) hitStep(new Point(850,574));
                int slowX=(int)Math.Round(X+J[4].X), slowY=(int)Math.Round(Y+Project(J[4]));
                hitStep(new Point(slowX,slowY));
                for(int i=0;i<130;i++) {
                    int stepPhase=i%32;
                    int offset=stepPhase<16?(stepPhase/2)-4:((32-stepPhase)/2)-4;
                    hitStep(new Point(slowX+offset*2,slowY));
                    Check(dodging==0,"Ultra-slow quantized petting triggered dodge");
                }
                Check(Petting,"Ultra-slow quantized strokes failed to trigger petting");

                // (e) Circular head rub ("揉猫头", r=15px) -> Petting, zero dodge, zero stun!
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<145;i++) hitStep(new Point(850,574));
                int cirX=(int)Math.Round(X+J[4].X), cirY=(int)Math.Round(Y+Project(J[4]));
                for(int i=0;i<110;i++) {
                    double a=i*.34;
                    hitStep(new Point(cirX+(int)Math.Round(15*Math.Cos(a)),cirY+(int)Math.Round(12*Math.Sin(a))));
                    Check(dodging==0 && !Stunned,"Circular head rub triggered dodge or stun");
                }
                Check(Petting,"Circular head rub failed to trigger petting");
            }

            // 4. Head shake ear invariance + sleep Startle Brrp trill
            SetBreed("siamese");
            Reset(); X=800; Y=600; now=0;
            Enter(Activity.Sleep);
            for(int i=0;i<15;i++) Step(new Point(800,680),now+=dt,dt,1,area,false);
            Check(PurrIntensity>.35f,"Sleeping cat did not emit purr intensity");
            int trWake0=SoundTrillEvents;
            Step(new Point(820,680),now+=dt,dt,1,area,false);
            Check(activity==Activity.Startle && SoundTrillEvents==trWake0+1,"Startle wake did not trigger Brrp trill");

            Reset(); X=800; Y=600; now=0;
            for(int i=0;i<15;i++) Step(new Point(800,690),now+=dt,dt,1,area,false);
            TriggerHeadShake();
            Check(HeadShaking,"TriggerHeadShake did not activate");
            float maxRollY=0;
            for(int i=0;i<26;i++) {
                Step(new Point(800,690),now+=dt,dt,1,area,false);
                Joint ex; var dp=FacePose(out ex);
                maxRollY=Math.Max(maxRollY,Math.Abs(dp[5].Y));
                var left=new Renderer.EarFrame(dp,0);
                var right=new Renderer.EarFrame(dp,1);
                Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.05f &&
                      Math.Abs((left.Tip-left.Root).Length-20.046f)<.05f &&
                      Math.Abs((right.Tip-right.Root).Length-20.046f)<.05f,"Head shake distorted ear roots or lengths");
            }
            Check(maxRollY>.14f && !HeadShaking,"Head shake did not visibly roll skull or settle cleanly");

            // 5. Render high-resolution visual showcase PNG:
            //    Row 0: 4 breeds Calm Slit Pupils (2.35x close-up)
            //    Row 1: 4 breeds Wide Boba Hunter Pupils (2.35x close-up)
            //    Row 2: Head-Rub Petting Bliss (Ragdoll) | Elevator Butt Rump Scratch (Calico) | Mid Head Shake (Siamese)
            using(var sheet=new SKBitmap(1280,760,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(360,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var cardBg=new SKPaint { IsAntialias=true, Color=new SKColor(235,229,221) })
            using(var tagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,195) })
            using(var tagFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),13f))
            using(var tagTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                g.Clear(new SKColor(248,246,242));
                string[] eyeBreeds={"black","ragdoll","silver","british"};
                string[] eyeNames={"Black","Ragdoll","Silver","British"};

                for(int col=0;col<4;col++) {
                    SetBreed(eyeBreeds[col]);
                    // Row 0: Relaxed slit pupils
                    ConfigurePersonality("hunter","26,30,16,65,86");
                    Reset(); X=800; Y=600; now=0;
                    for(int i=0;i<145;i++) Step(new Point(800,720),now+=dt,dt,1,area,false);
                    liveOpen=1.0; // Show full open iris with narrow relaxed vertical slit clearly
                    pupilDilation=.14;
                    c.Clear(SKColors.Transparent);
                    renderer.Draw(c,this,180,252,2.40f);
                    float x0=12+col*316, y0=12;
                    g.DrawRoundRect(x0,y0,304,214,14,14,cardBg);
                    g.DrawBitmap(tile,new SKRect(28,36,332,250),new SKRect(x0,y0,x0+304,y0+214));
                    g.DrawRoundRect(x0+10,y0+10,136,22,7,7,tagBg);
                    g.DrawText(eyeNames[col]+" · Slit (0.14)",x0+18,y0+26,tagFont,tagTxt);

                    // Row 1: Wide hunting boba pupils
                    ConfigurePersonality("hunter","auto");
                    Reset(); X=800; Y=600; now=0;
                    for(int i=0;i<35;i++) Step(new Point(800,720),now+=dt,dt,1,area,false);
                    liveOpen=1.10;
                    pupilDilation=.96;
                    c.Clear(SKColors.Transparent);
                    renderer.Draw(c,this,180,252,2.40f);
                    float y1=238;
                    g.DrawRoundRect(x0,y1,304,214,14,14,cardBg);
                    g.DrawBitmap(tile,new SKRect(28,36,332,250),new SKRect(x0,y1,x0+304,y1+214));
                    g.DrawRoundRect(x0+10,y1+10,144,22,7,7,tagBg);
                    g.DrawText(eyeNames[col]+" · Boba (0.96)",x0+18,y1+26,tagFont,tagTxt);
                }

                // Row 2 Card 0: Ragdoll Head-Rub Petting Bliss
                SetBreed("ragdoll");
                ConfigurePersonality("clingy","auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<20;i++) Step(new Point(800,690),now+=dt,dt,1,area,false);
                int hx0=(int)Math.Round(X+J[4].X), hy0=(int)Math.Round(Y+Project(J[4]));
                for(int i=0;i<115;i++) Step(new Point(hx0+(int)Math.Round(12*Math.Sin(i*.28)),hy0),now+=dt,dt,1,area,true);
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,180,232,1.65f);
                g.DrawRoundRect(12,464,412,284,14,14,cardBg);
                g.DrawBitmap(tile,new SKRect(0,0,360,284),new SKRect(38,464,398,748));
                g.DrawRoundRect(24,474,176,22,7,7,tagBg);
                g.DrawText("Petting · Head Rub Bliss",32,490,tagFont,tagTxt);

                // Row 2 Card 1: Orange Tabby Back/Rump "Elevator Butt"
                SetBreed("orange");
                SetMood("auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<30;i++) Step(new Point(880,600),now+=dt,dt,1,area,false);
                int rx0=(int)Math.Round(X+J[0].X), ry0=(int)Math.Round(Y+Project(J[0]));
                for(int i=0;i<78;i++) Step(new Point(rx0+(int)Math.Round(10*Math.Sin(i*.30)),ry0),now+=dt,dt,1,area,true);
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,180,236,1.65f);
                g.DrawRoundRect(434,464,412,284,14,14,cardBg);
                g.DrawBitmap(tile,new SKRect(0,0,360,284),new SKRect(460,464,820,748));
                g.DrawRoundRect(446,474,198,22,7,7,tagBg);
                g.DrawText("Petting · Rump Elevator Butt",454,490,tagFont,tagTxt);

                // Row 2 Card 2: Siamese Mid Head-Shake
                SetBreed("siamese");
                ConfigurePersonality("chatty","auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<22;i++) Step(new Point(800,700),now+=dt,dt,1,area,false);
                TriggerHeadShake();
                for(int i=0;i<6;i++) Step(new Point(800,700),now+=dt,dt,1,area,false);
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,180,238,1.72f);
                g.DrawRoundRect(856,464,412,284,14,14,cardBg);
                g.DrawBitmap(tile,new SKRect(0,0,360,284),new SKRect(882,464,1242,748));
                g.DrawRoundRect(868,474,186,22,7,7,tagBg);
                g.DrawText("Micro-Motion · Head Shake",876,490,tagFont,tagTxt);

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".liveliness-v2.png")) png.SaveTo(stream);
            }

            // 6. Progressive continuous-petting special actions across all pettable species + ledge safety + afterglow resume
            //    + 12-panel high-res visual showcase (3 rows x 4 cols)
            using(var psSheet=new SKBitmap(1280,760,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var psg=new SKCanvas(psSheet))
            using(var psTile=new SKBitmap(320,250,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var psc=new SKCanvas(psTile))
            using(var psCard=new SKPaint { IsAntialias=true, Color=new SKColor(235,229,221) })
            using(var psTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,200) })
            using(var psLedge=new SKPaint { IsAntialias=true, Color=new SKColor(206,214,226) })
            using(var psLedgeEdge=new SKPaint { IsAntialias=true, IsStroke=true, StrokeWidth=1.5f, Color=new SKColor(120,132,148) })
            using(var psFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),12f))
            using(var psTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                psg.Clear(new SKColor(248,246,242));
                Action<int,int,string,int,float,bool> psSnap=delegate(int row,int col,string label,int drawY,float drawScale,bool withLedge) {
                    float x0=12+col*316, y0=12+row*248;
                    psg.DrawRoundRect(x0,y0,304,236,14,14,psCard);
                    if(withLedge) {
                        var bar=new SKRect(x0+24,y0+186,x0+280,y0+220);
                        psg.DrawRoundRect(bar,6,6,psLedge);
                        psg.DrawRoundRect(bar,6,6,psLedgeEdge);
                    }
                    psc.Clear(SKColors.Transparent);
                    renderer.Draw(psc,this,160,drawY,drawScale);
                    psg.DrawBitmap(psTile,new SKRect(8,0,312,236),new SKRect(x0,y0,x0+304,y0+236));
                    psg.DrawRoundRect(x0+10,y0+10,218,22,7,7,psTagBg);
                    psg.DrawText(label,x0+18,y0+25,psFont,psTxt);
                };

                // (a) Ragdoll cat floor progression: S1 Kneading -> S2 Belly-Up -> S3 Doze zZz+Hearts -> Linger -> Afterglow -> Resume
                SetBreed("ragdoll"); SetMood("auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) Step(new Point(800,690),now+=dt,dt,1,area,false);
                int psHx=(int)Math.Round(X+J[4].X), psHy=(int)Math.Round(Y+Project(J[4]));
                float maxKneadLift=0, maxFlopRoll=0;
                bool snappedS1=false, snappedS2=false, snappedS3=false;
                for(int i=1;i<=590;i++) {
                    Step(new Point(psHx+(int)Math.Round(12*Math.Sin(i*.26)),psHy+(int)Math.Round(3*Math.Cos(i*.26))),now+=dt,dt,1,area,true);
                    Joint ex; var dp=FacePose(out ex);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Deep pet stretched tail bone at frame "+i);
                    var lf=new Renderer.EarFrame(dp,0);
                    var rt=new Renderer.EarFrame(dp,1);
                    Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                          Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                          Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Deep pet distorted ear geometry at frame "+i);
                    if(i>=160 && i<=260) {
                        maxKneadLift=Math.Max(maxKneadLift,Math.Max(dp[11].Y-J[11].Y,dp[16].Y-J[16].Y));
                        if(!snappedS1 && PetStage1>.6f && Math.Max(dp[11].Y-J[11].Y,dp[16].Y-J[16].Y)>2.2f) {
                            psSnap(0,0,"Ragdoll · S1 Kneading",196,1.45f,false); snappedS1=true;
                        }
                    }
                    if(i>=360 && i<=460) {
                        maxFlopRoll=Math.Max(maxFlopRoll,Math.Abs(dp[5].Y));
                        if(!snappedS2 && PetStage2>.65f && Math.Abs(dp[5].Y)>.55f) {
                            psSnap(0,1,"Ragdoll · S2 Belly-Up Melt",196,1.42f,false); snappedS2=true;
                        }
                    }
                    if(!snappedS3 && i>=585) {
                        Check(PetStage3>.6f && LiveOpen<.28f && PurrIntensity>.88f,
                              string.Format(CultureInfo.InvariantCulture,
                              "Ragdoll S3 doze missing (s3={0:F2}, open={1:F2}, purr={2:F2})",PetStage3,LiveOpen,PurrIntensity));
                        psSnap(0,2,"Ragdoll · S3 Doze zZz+♥",196,1.42f,false); snappedS3=true;
                    }
                }
                if(!snappedS1) psSnap(0,0,"Ragdoll · S1 Kneading",196,1.45f,false);
                if(!snappedS2) psSnap(0,1,"Ragdoll · S2 Belly-Up Melt",196,1.42f,false);
                Check(maxKneadLift>2.0f,"Ragdoll S1 kneading front paw lift missing ("+maxKneadLift+")");
                Check(maxFlopRoll>.55f,"Ragdoll S2 belly-up side roll missing ("+maxFlopRoll+")");

                // Stop petting by moving cursor smoothly away -> cozy linger -> wake stretch -> afterglow paw wave -> seamless resume
                bool sawLinger=false, sawAfterglow=false, snappedAfter=false;
                for(int i=1;i<=200;i++) {
                    Point offPt=i<=10
                        ? new Point(psHx+11*i,psHy+i)
                        : new Point(psHx+110,psHy+10);
                    Step(offPt,now+=dt,dt,1,area,false);
                    if(i==45 && Petting && PetStage3>.2f) sawLinger=true;
                    if(PetAfterglow>.4f) sawAfterglow=true;
                    if(sawAfterglow && !snappedAfter && PetStage2<.20f) {
                        psSnap(0,3,"Ragdoll · Afterglow Paw Wave",196,1.45f,false); snappedAfter=true;
                        // Resume right during afterglow!
                        break;
                    }
                }
                if(!snappedAfter) psSnap(0,3,"Ragdoll · Afterglow Paw Wave",196,1.45f,false);
                Check(sawLinger,"Stage 3 pet did not linger peacefully after stopping");
                Check(sawAfterglow,"Stopping deep pet did not trigger afterglow paw wave");
                for(int i=1;i<=8;i++)
                    Step(new Point(psHx+(int)Math.Round(10*Math.Sin(i*.4)),psHy),now+=dt,dt,1,area,true);
                Check(Petting && PetStage1>.4f,"Returning during afterglow did not seamlessly resume deep petting");

                // (b) Orange tabby continuous rump-scratch -> Stage 1 Turbo Elevator-Butt
                SetBreed("orange"); SetMood("auto");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<30;i++) Step(new Point(880,600),now+=dt,dt,1,area,false);
                int psRx=(int)Math.Round(X+J[0].X), psRy=(int)Math.Round(Y+Project(J[0]));
                for(int i=1;i<=210;i++) {
                    Step(new Point(psRx+(int)Math.Round(10*Math.Sin(i*.30)),psRy),now+=dt,dt,1,area,true);
                    Joint ex; var dp=FacePose(out ex);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Turbo rump stretched tail");
                }
                Check(PetStage1>.6f && PetRumpMix>.65f,"Orange S1 turbo elevator-butt missing");
                psSnap(1,0,"Orange · S1 Turbo Rump",198,1.45f,false);

                // (c) Ragdoll on Window Ledge -> safe chin-rest loaf (NO sideways roll!)
                SetBreed("ragdoll"); SetMood("auto");
                Reset(); X=560; Y=310; now=0;
                var ledgeWin=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7401), Rect=new Rectangle(300,260,560,400) };
                SetWindowEdge(ledgeWin);
                for(int i=0;i<95;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before ledge deep-pet test");
                int lpX=(int)Math.Round(X), lpY=(int)Math.Round(Y-18);
                for(int i=1;i<=395;i++)
                    Step(new Point(lpX+(int)Math.Round(10*Math.Sin(i*.28)),lpY),now+=dt,dt,1,area,true);
                Joint lEx; var lDp=FacePose(out lEx);
                Check(WinPerchStage==WindowPerchStage.Perched && PetStage2>.6f && Math.Abs(lDp[5].Y)<.25f,
                      "Window-ledge deep pet rolled sideways or lost perch (stage="+WinPerchStage+", s2="+PetStage2+", rollY="+lDp[5].Y+")");
                psSnap(1,1,"Ragdoll · Ledge Safe Melt",186,1.38f,true);
                SetWindowEdge(new WindowEdgeInfo());

                // (d) Golden Retriever: S1 Hind-Leg Kick + Open Smile -> S2 Belly-Up Melt
                SetBreed("golden"); SetMood("auto");
                Check(breed.Key=="golden" && CanPet,"Golden retriever should be pettable");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) Step(new Point(875,600),now+=dt,dt,1,area,false);
                int gHx=(int)Math.Round(X+J[4].X), gHy=(int)Math.Round(Y+Project(J[4]));
                bool dogSmile=false;
                for(int i=1;i<=210;i++) {
                    Step(new Point(gHx+(int)Math.Round(12*Math.Sin(i*.28)),gHy),now+=dt,dt,1,area,true);
                    Joint gEx; FacePose(out gEx);
                    if(i>=175 && gEx.Y>.15f) dogSmile=true;
                }
                Check(PetStage1>.6f && dogSmile,"Golden S1 hind-leg kick / open smile missing");
                psSnap(1,2,"Golden · S1 Hind-Leg Kick",194,1.32f,false);
                for(int i=211;i<=395;i++)
                    Step(new Point(gHx+(int)Math.Round(12*Math.Sin(i*.28)),gHy),now+=dt,dt,1,area,true);
                Check(PetStage2>.6f,"Golden S2 belly-up melt missing");
                psSnap(1,3,"Golden · S2 Belly-Up Melt",192,1.28f,false);

                // (e) Hamster: S1 Chest-Clasp Sway -> S2 Mochi Pancake Melt
                SetBreed("hamster"); SetMood("auto");
                Check(breed.Key=="hamster" && CanPet,"Hamster should be pettable");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) Step(new Point(800,690),now+=dt,dt,1,area,false);
                int hHx=(int)Math.Round(X+J[4].X), hHy=(int)Math.Round(Y+Project(J[4]));
                for(int i=1;i<=210;i++)
                    Step(new Point(hHx+(int)Math.Round(10*Math.Sin(i*.30)),hHy),now+=dt,dt,1,area,true);
                Check(PetStage1>.6f,"Hamster S1 chest-clasp sway missing");
                psSnap(2,0,"Hamster · S1 Chest Clasp",198,1.55f,false);
                for(int i=211;i<=395;i++)
                    Step(new Point(hHx+(int)Math.Round(10*Math.Sin(i*.30)),hHy),now+=dt,dt,1,area,true);
                Joint hEx; var hDp=FacePose(out hEx);
                Check(PetStage2>.6f && hDp[4].Y<J[4].Y-3.5f,
                      "Hamster S2 mochi pancake melt missing (s2="+PetStage2+", dy="+(hDp[4].Y-J[4].Y)+")");
                psSnap(2,1,"Hamster · S2 Mochi Pancake",198,1.55f,false);

                // (f) Pug: S1 Kick & Smile -> S2 Side Melt (visual row completion)
                SetBreed("pug"); SetMood("auto");
                Check(breed.Key=="pug" && CanPet,"Pug should be pettable");
                Reset(); X=800; Y=600; now=0;
                for(int i=0;i<25;i++) Step(new Point(875,600),now+=dt,dt,1,area,false);
                int pHx2=(int)Math.Round(X+J[4].X), pHy2=(int)Math.Round(Y+Project(J[4]));
                for(int i=1;i<=210;i++)
                    Step(new Point(pHx2+(int)Math.Round(12*Math.Sin(i*.28)),pHy2),now+=dt,dt,1,area,true);
                psSnap(2,2,"Pug · S1 Kick & Smile",196,1.42f,false);
                for(int i=211;i<=395;i++)
                    Step(new Point(pHx2+(int)Math.Round(12*Math.Sin(i*.28)),pHy2),now+=dt,dt,1,area,true);
                psSnap(2,3,"Pug · S2 Side Melt",196,1.38f,false);

                using(var psPng=psSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var psStream=File.Create(file+".pet-stages.png")) psPng.SaveTo(psStream);
            }

            SetBreed("black");
            SetMood("auto");
            Reset();
            // Verify non-cat pets zero Attention during rub/chase/hunt/pounce so stale gaze never twists heads.
            foreach(string act in new[]{"rub","chase","hunt","pounce"}) {
                SetBreed("golden"); Reset();
                Attention=1f;
                AnimalDaily(act,.5);
                Check(Attention==0f,"Non-cat AnimalDaily did not clear Attention for "+act);
            }
            SetBreed("black");
            Reset();
        }

        void VerifyBreedHandoff(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;
            string[] stageLabels={"1 Call & Enter","2 Approach","3 High-Five!","4 Outgoing Exit","5 New Pet Settled"};
            int[] snapFrames={18,38,58,96,148};

            using(var hSheet=new SKBitmap(1280,690,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var hg=new SKCanvas(hSheet))
            using(var hTile=new SKBitmap(320,220,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var hc=new SKCanvas(hTile))
            using(var hCard=new SKPaint { IsAntialias=true, Color=new SKColor(235,229,221) })
            using(var hLedge=new SKPaint { IsAntialias=true, Color=new SKColor(206,214,226) })
            using(var hLedgeEdge=new SKPaint { IsAntialias=true, IsStroke=true, StrokeWidth=1.5f, Color=new SKColor(120,132,148) })
            using(var hTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,205) })
            using(var hFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),11.5f))
            using(var hTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                hg.Clear(new SKColor(248,246,242));

                Action<int,int,string,bool> hSnap=delegate(int row,int col,string lbl,bool withLedge) {
                    float cx=14+col*252, cy=14+row*224;
                    hg.DrawRoundRect(cx,cy,240,210,12,12,hCard);
                    if(withLedge) {
                        var bar=new SKRect(cx+16,cy+156,cx+224,cy+186);
                        hg.DrawRoundRect(bar,6,6,hLedge);
                        hg.DrawRoundRect(bar,6,6,hLedgeEdge);
                    }
                    hc.Clear(SKColors.Transparent);
                    renderer.Draw(hc,this,160,withLedge?162:170,.78f);
                    hg.DrawBitmap(hTile,new SKRect(16,8,304,218),new SKRect(cx+4,cy+10,cx+236,cy+202));
                    hg.DrawRoundRect(cx+8,cy+8,220,20,6,6,hTagBg);
                    hg.DrawText(lbl,cx+14,cy+22,hFont,hTxt);
                };

                // Row 0: Cat (Ragdoll) -> Dog (Golden) on floor
                SetBreed("ragdoll"); Reset(); X=760; Y=600; double now=0;
                for(int i=0;i<20;i++) Step(new Point(760,700),now+=dt,dt,1,area,false);
                double x0=X, y0=Y;
                int sw0=SoundSwatEvents, mw0=SoundMeowEvents, tr0=SoundTrillEvents;
                BeginBreedHandoff("golden",area,now);
                Check(BreedKey=="golden" && CanPet && HandoffActive,"BeginBreedHandoff did not immediately bind new breed");
                Check(SoundTrillEvents==tr0+1,"Handoff did not fire greeting trill");
                float maxClap=0; int si=0;
                for(int i=1;i<=156;i++) {
                    Step(new Point(760,700),now+=dt,dt,1,area,false);
                    if(i==90) Check(HandoffActive,"Handoff finished too early before 1.5s mark");
                    maxClap=Math.Max(maxClap,HandoffClapFx);
                    if(HandoffActive && HandoffPeer!=null && HandoffPeer.Breed.Kind==AnimalKind.Cat) {
                        Joint ex; var odp=HandoffPeer.FacePose(out ex);
                        for(int k=TailBase+1;k<=TailTip;k++) {
                            float bl=(odp[k]-odp[k-1]).Length;
                            Check(bl>4.0f && bl<4.6f,"Handoff outgoing cat stretched tail bone ("+bl+")");
                        }
                        var lf=new Renderer.EarFrame(odp,0);
                        var rt=new Renderer.EarFrame(odp,1);
                        Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                              Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                              Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Handoff outgoing cat distorted ear geometry");
                    }
                    if(si<snapFrames.Length && i==snapFrames[si]) { hSnap(0,si,"Cat→Dog · "+stageLabels[si],false); si++; }
                }
                Check(!HandoffActive && maxClap>.7f && SoundSwatEvents>sw0 && SoundMeowEvents>mw0,
                      "Cat->Dog handoff did not complete with clap SFX & FX (active="+HandoffActive+", clap="+maxClap+")");
                Check(Math.Abs(X-x0)<.5 && Math.Abs(Y-y0)<.5,"Floor handoff drifted pet position");

                // Row 1: Rabbit -> Hamster on floor
                SetBreed("rabbit"); Reset(); X=760; Y=600; now=0;
                for(int i=0;i<20;i++) Step(new Point(760,700),now+=dt,dt,1,area,false);
                BeginBreedHandoff("hamster",area,now);
                si=0; maxClap=0;
                for(int i=1;i<=156;i++) {
                    Step(new Point(760,700),now+=dt,dt,1,area,false);
                    maxClap=Math.Max(maxClap,HandoffClapFx);
                    if(si<snapFrames.Length && i==snapFrames[si]) { hSnap(1,si,"Rabbit→Hamster · "+stageLabels[si],false); si++; }
                }
                Check(!HandoffActive && BreedKey=="hamster" && maxClap>.7f,"Rabbit->Hamster handoff failed");

                // Row 2: Orange -> Tuxedo on Window Ledge (must stay perched!)
                SetBreed("orange"); Reset(); X=560; Y=310; now=0;
                var hWin=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7501), Rect=new Rectangle(260,260,640,400) };
                SetWindowEdge(hWin);
                for(int i=0;i<95;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before ledge handoff");
                BeginBreedHandoff("tuxedo",area,now);
                si=0; maxClap=0;
                for(int i=1;i<=156;i++) {
                    Step(new Point(580,266),now+=dt,dt,1,area,false);
                    maxClap=Math.Max(maxClap,HandoffClapFx);
                    if(si<snapFrames.Length && i==snapFrames[si]) { hSnap(2,si,"Ledge · "+stageLabels[si],true); si++; }
                }
                Check(!HandoffActive && WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==hWin.Hwnd && maxClap>.7f,
                      "Window-ledge handoff dropped perch or changed hwnd");
                SetWindowEdge(new WindowEdgeInfo());

                // Rapid spam-switch & click interrupt safety
                SetBreed("black"); Reset(); X=760; Y=600; now=0;
                BeginBreedHandoff("siamese",area,now);
                for(int i=0;i<10;i++) Step(new Point(760,700),now+=dt,dt,1,area,false);
                BeginBreedHandoff("pug",area,now);
                Check(HandoffActive && BreedKey=="pug","Rapid spam-switch failed to re-target pug");
                for(int i=0;i<156;i++) Step(new Point(760,700),now+=dt,dt,1,area,false);
                Check(!HandoffActive && BreedKey=="pug","Rapid spam-switch did not settle on pug");
                BeginBreedHandoff("calico",area,now);
                for(int i=0;i<15;i++) Step(new Point(760,700),now+=dt,dt,1,area,false);
                Press("L",new Point(820,620),now,0);
                Check(!HandoffActive,"Clicking during handoff did not interrupt cleanly");

                using(var hPng=hSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var hs=File.Create(file+".handoff.png")) hPng.SaveTo(hs);
            }
        }

        void VerifyWindowPerchAndMusic(Rectangle area,Renderer renderer,string file)
        {
            const double dt=1.0/60;

            // 1. WindowPerchProbe eligibility rules (headroom, maximized/iconic/shell/tool exclusion).
            Check(WindowPerchProbe.IsEligibleWindow("Chrome_WidgetWin_1",0x14CF0000,0,false,false,
                new Rectangle(260,240,900,560),area,1.0),"Normal window rejected for perching");
            Check(!WindowPerchProbe.IsEligibleWindow("Chrome_WidgetWin_1",0x14CF0000,0,false,true,
                new Rectangle(0,0,2560,1400),area,1.0),"Maximized window falsely accepted");
            Check(!WindowPerchProbe.IsEligibleWindow("Chrome_WidgetWin_1",0x14CF0000,0,true,false,
                new Rectangle(260,240,900,560),area,1.0),"Minimized window falsely accepted");
            Check(!WindowPerchProbe.IsEligibleWindow("Chrome_WidgetWin_1",0x14CF0000,0,false,false,
                new Rectangle(260,40,900,560),area,1.0),"Window without top headroom falsely accepted");
            Check(!WindowPerchProbe.IsEligibleWindow("Shell_TrayWnd",0x14CF0000,0,false,false,
                new Rectangle(0,1380,2560,60),area,1.0),"Taskbar falsely accepted");
            Check(!WindowPerchProbe.IsEligibleWindow("Progman",0x14CF0000,0,false,false,
                new Rectangle(200,200,1000,600),area,1.0),"Desktop Progman falsely accepted");
            Check(!WindowPerchProbe.IsEligibleWindow("MyPopup",0x14CF0000,0x00000080,false,false,
                new Rectangle(260,240,400,300),area,1.0),"Tool window falsely accepted");
            // Fullscreen & maximized fallback unit rules (#3 & #6)
            Check(WindowPerchProbe.IsFullscreenWindow("Chrome_WidgetWin_1",0x14000000,0,false,area,area),
                  "Fullscreen video/app window not detected");
            Check(!WindowPerchProbe.IsFullscreenWindow("Progman",0x14000000,0,false,area,area),
                  "Desktop Progman falsely flagged as fullscreen app");
            Check(!WindowPerchProbe.IsFullscreenWindow("Chrome_WidgetWin_1",0x14CF0000,0,false,
                  new Rectangle(0,0,2560,1392),area),"Maximized window with visible taskbar falsely flagged as fullscreen");
            Check(!WindowPerchProbe.IsFullscreenWindow("Chrome_WidgetWin_1",0x17CF0000,0,false,
                  area,area),"Maximized decorated browser covering full monitor falsely flagged as fullscreen");
            Check(WindowPerchProbe.IsFullscreenWindow("PotPlayer64",0x15000000,0,false,
                  area,area),"Borderless WS_MAXIMIZE fullscreen media/game window not detected");
            var workArea=new Rectangle(0,0,2560,1392);
            var fbTb=WindowPerchProbe.BuildMaximizedFallback(new IntPtr(0x5001),area,workArea,new Point(1200,600),1.0,false);
            Check(fbTb.Valid && fbTb.AnchorKind==PerchAnchorKind.TaskbarTop && fbTb.Rect.Top==1392,
                  "Maximized taskbar fallback geometry invalid");
            var fbEdge=WindowPerchProbe.BuildMaximizedFallback(new IntPtr(0x5002),area,workArea,new Point(35,600),1.0,false);
            Check(fbEdge.Valid && fbEdge.AnchorKind==PerchAnchorKind.EdgePeek && fbEdge.EdgeSide==-1,
                  "Maximized left EdgePeek fallback invalid");

            // 2. Window Perch full choreography: Approach (real walk) -> HopUp -> Perched (dangling tail + ride drag + pet on ledge) -> HopDown.
            SetBreed("ragdoll"); // Pettable breed
            Reset(); X=540; Y=480; double now=0;
            var winRect=new Rectangle(320,260,720,460);
            var winInfo=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x1234), Rect=winRect };
            Point insidePt=new Point(540,420);
            Point edgePt=new Point(600,266);
            // Sit peacefully inside window first so idleInsideWin triggers real Approach -> HopUp -> Perched
            for(int i=0;i<190;i++) Step(insidePt,now+=dt,dt,1,area,false);
            SetWindowEdge(winInfo);
            bool sawApproach=false, sawHopUp=false, sawPerched=false, sawDangle=false;
            float maxHopLift=0, maxTailJump=0; string hopPeak="";
            Joint prevTailTip=new Joint(); bool hasPrevTip=false;
            for(int i=0;i<165;i++) {
                Step(insidePt,now+=dt,dt,1,area,false);
                if(WinPerchStage==WindowPerchStage.Approach) sawApproach=true;
                if(WinPerchStage==WindowPerchStage.HopUp) {
                    sawHopUp=true;
                    maxHopLift=Math.Max(maxHopLift,Lift);
                }
                if(WinPerchStage==WindowPerchStage.Perched) sawPerched=true;
                Joint ex; var dp=FacePose(out ex);
                for(int k=TailBase+1;k<=TailTip;k++)
                    Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Window perch stretched tail bone");
                var left=new Renderer.EarFrame(dp,0);
                var right=new Renderer.EarFrame(dp,1);
                Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.06f &&
                      Math.Abs((left.Tip-left.Root).Length-20.046f)<.06f &&
                      Math.Abs((right.Tip-right.Root).Length-20.046f)<.06f,"Window perch distorted ear geometry");
                if(hasPrevTip && WinPerchStage!=WindowPerchStage.None)
                    if((dp[TailTip]-prevTailTip).Length>maxTailJump) {
                        maxTailJump=(dp[TailTip]-prevTailTip).Length;
                        hopPeak=WinPerchStage+" frame "+i+" age "+winPerchAge+" yaw "+yaw;
                    }
                prevTailTip=dp[TailTip]; hasPrevTip=true;
                if(WinPerchStage==WindowPerchStage.Perched && Project(dp[TailTip])>6f) sawDangle=true;
            }
            Check(sawApproach && sawHopUp && maxHopLift>15f && sawPerched && sawDangle,
                  "Window perch missed walk approach, hop arc, landing, or dangling tail");
            Check(maxTailJump<15.5f,"Window perch tail popped across transition "+hopPeak+" (maxJump="+maxTailJump+")");
            Check(Math.Abs(Y-(winRect.Top-4.5))<2.0 && X<=winRect.Right-115,
                  "Window perch did not align paws cleanly on top border clear of title buttons");

            // Ride gentle window movement smoothly
            double xBeforeDrag=X;
            for(int i=1;i<=12;i++) {
                winRect.X+=2;
                winInfo.Rect=winRect;
                SetWindowEdge(winInfo);
                Step(edgePt,now+=dt,dt,1,area,false);
            }
            Check(WinPerchStage==WindowPerchStage.Perched && Math.Abs((X-xBeforeDrag)-24)<2.5,
                  "Perched cat did not ride gentle window drag");

            // Pettable Ragdoll accepts petting right on the window ledge without hopping down!
            int pHx=(int)Math.Round(X+J[4].X), pHy=(int)Math.Round(Y+Project(J[4]));
            for(int i=0;i<50;i++) {
                Step(new Point(pHx+(int)Math.Round(12*Math.Sin(i*.28)),pHy),now+=dt,dt,1,area,true);
            }
            Check(WinPerchStage==WindowPerchStage.Perched && Petting,"Pettable cat failed to accept petting on window ledge");
            // Rapid horizontal mouse shaking inside the watched window while perched must NOT trigger dizziness!
            int shY=winInfo.Rect.Top+180;
            for(int sw=0;sw<8;sw++) {
                int sx0=sw%2==0?winInfo.Rect.Left+80:winInfo.Rect.Left+460;
                int sx1=sw%2==0?winInfo.Rect.Left+460:winInfo.Rect.Left+80;
                for(int f=1;f<=8;f++) {
                    int sx=sx0+(sx1-sx0)*f/8;
                    Step(new Point(sx,shY),now+=dt,dt,1,area,false);
                }
            }
            Check(!Stunned && WinPerchStage==WindowPerchStage.Perched,"Rapid mouse shaking inside window dizzy-stunned perched cat");
            // Stun() while perched must immediately cancel WindowPerch (no frozen state / teleport).
            Stun(now);
            Check(Stunned && !WindowPerched,"Stun() did not cancel WindowPerch");
            SetBreed("ragdoll"); Reset(); X=520; Y=310; now=0;
            SetWindowEdge(winInfo);
            for(int i=0;i<90;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
            Check(WinPerchStage==WindowPerchStage.Perched,"Expected re-perch before ledge petting/sidestep check");
            // Approaching a CanPet pet on the ledge border must allow petting without sidestepping away!
            int petX0=(int)Math.Round(X);
            for(int i=0;i<36;i++) {
                Step(new Point(petX0+(int)Math.Round(10*Math.Sin(i*.35)),(int)Math.Round(Y-18)),now+=dt,dt,1,area,true);
            }
            Check(WinPerchStage==WindowPerchStage.Perched && Petting && !WinSidestepping,
                  "CanPet pet sidestepped away on window ledge while being petted");
            pHx=(int)Math.Round(X+J[4].X); pHy=(int)Math.Round(Y+Project(J[4]));
            // Move pointer off cat so pet ends, then close window -> must HopDown gracefully with zero tail pop!
            for(int i=0;i<45;i++) Step(new Point(pHx,pHy+120),now+=dt,dt,1,area,false);
            SetWindowEdge(new WindowEdgeInfo());
            bool sawHopDown=false;
            float maxDownTailJump=0; int peakDownFrame=0;
            hasPrevTip=false;
            for(int i=0;i<45;i++) {
                Step(new Point(pHx,pHy+120),now+=dt,dt,1,area,false);
                if(WinPerchStage==WindowPerchStage.HopDown) sawHopDown=true;
                Joint ex; var dp=FacePose(out ex);
                if(hasPrevTip && (dp[TailTip]-prevTailTip).Length>maxDownTailJump) {
                    maxDownTailJump=(dp[TailTip]-prevTailTip).Length;
                    peakDownFrame=i;
                }
                prevTailTip=dp[TailTip]; hasPrevTip=true;
            }
            Check(sawHopDown && WinPerchStage==WindowPerchStage.None,"Closing window did not trigger graceful HopDown");
            Check(maxDownTailJump<14.5f,"HopDown tail popped (maxJump="+maxDownTailJump+", frame="+peakDownFrame+")");

            // Clicking while perched must immediately cancel perch and execute paw strike
            Reset(); X=540; Y=320; now=0;
            winRect=new Rectangle(320,260,720,460);
            winInfo=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x1234), Rect=winRect };
            SetWindowEdge(winInfo);
            for(int i=0;i<90;i++) Step(edgePt,now+=dt,dt,1,area,false);
            Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before click cancel test");
            int hits0=Hits;
            Press("L",new Point(580,320),now,0);
            for(int i=0;i<15;i++) Step(new Point(580,320),now+=dt,dt,1,area,false);
            Check(!WindowPerched && Hits==hits0+1,"Click while perched did not immediately cancel perch and strike");
            SetWindowEdge(new WindowEdgeInfo());

            // 3. Music Rhythm DSP: ignore brief notification ding; groove cleanly to 120 BPM track; settle on silence.
            SetBreed("black");
            Reset(); X=800; Y=600; now=0;
            Point calmPt=new Point(800,690);
            for(int i=0;i<20;i++) Step(calmPt,now+=dt,dt,1,area,false);
            // Brief 0.12s notification ding must NOT trigger dancing
            for(int i=0;i<35;i++) {
                SetAudioPeak(i<7?.85f:0f);
                Step(calmPt,now+=dt,dt,1,area,false);
                Check(MusicEnergy<.12f,"Brief notification ding falsely triggered music dancing (energy="+MusicEnergy+")");
            }
            // Sustained 120 BPM beat (kick every 0.50s = 30 frames) for 3.2 seconds
            float minHeadY=999f, maxHeadY=-999f, maxRollY=0f;
            for(int i=0;i<192;i++) {
                int beatPhase=i%30;
                float kick=beatPhase<4?.88f:(beatPhase<9?.42f:.22f);
                SetAudioPeak(kick);
                Step(calmPt,now+=dt,dt,1,area,false);
                Joint ex; var dp=FacePose(out ex);
                for(int leg=0;leg<4;leg++)
                    Check((dp[11+leg*5]-J[11+leg*5]).Length<.001f,"Music vibing slid planted paw");
                for(int k=TailBase+1;k<=TailTip;k++)
                    Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.01f,"Music vibing stretched tail bone");
                var left=new Renderer.EarFrame(dp,0);
                var right=new Renderer.EarFrame(dp,1);
                Check(Math.Abs((left.Root-right.Root).Length-23.52f)<.05f &&
                      Math.Abs((left.Tip-left.Root).Length-20.046f)<.05f &&
                      Math.Abs((right.Tip-right.Root).Length-20.046f)<.05f,"Music vibing distorted ear geometry");
                if(i>=75) {
                    minHeadY=Math.Min(minHeadY,dp[4].Y-J[4].Y);
                    maxHeadY=Math.Max(maxHeadY,dp[4].Y-J[4].Y);
                    maxRollY=Math.Max(maxRollY,Math.Abs(dp[5].Y));
                }
            }
            Check(MusicEnergy>.60f && MusicBeatCount>=3 && (maxHeadY-minHeadY)>1.2f && maxRollY>.06f,
                  string.Format(CultureInfo.InvariantCulture,
                  "Music rhythm did not groove to 120 BPM track (energy={0:F2}, beats={1}, dHeadY={2:F2}, roll={3:F3})",
                  MusicEnergy,MusicBeatCount,maxHeadY-minHeadY,maxRollY));
            // Sustain music for 10 more seconds (> DailyDelay=5s): cat must stay dedicated to vibing
            // in Sit without being interrupted by Daily, Lie, or Sleep idle actions!
            for(int i=0;i<60*10;i++) {
                int beatPhase=i%30;
                SetAudioPeak(beatPhase<4?.88f:(beatPhase<9?.42f:.22f));
                Step(calmPt,now+=dt,dt,1,area,false);
                Check(activity!=Activity.Daily && activity!=Activity.RubIn && activity!=Activity.Lie && activity!=Activity.Sleep,
                      "Idle action interrupted active music listening (activity="+activity+")");
            }
            Check(activity==Activity.Sit && MusicListening && MusicEnergy>.55f,"Cat did not remain sitting and vibing during sustained music");

            // Turning audio off must settle music energy AND allow normal idle actions to resume cleanly!
            SetAudioPeak(0f);
            for(int i=0;i<110;i++) Step(calmPt,now+=dt,dt,1,area,false);
            Check(MusicEnergy<.02f && !MusicListening,"Music energy did not settle cleanly on silence");
            bool resumedIdle=false;
            for(int i=0;i<60*5;i++) {
                Step(calmPt,now+=dt,dt,1,area,false);
                if(activity==Activity.Daily || activity==Activity.RubIn) { resumedIdle=true; break; }
            }
            Check(resumedIdle,"Normal idle actions did not resume after audio stopped");

            // Sleeping cat should also wake gently when sustained music starts playing
            Reset(); X=800; Y=600; now=0;
            Enter(Activity.Sleep);
            for(int i=0;i<15;i++) Step(calmPt,now+=dt,dt,1,area,false);
            Check(Sleeping,"Expected Sleep before music wake test");
            for(int i=0;i<150;i++) {
                int bp=i%30;
                SetAudioPeak(bp<4?.88f:(bp<9?.42f:.22f));
                Step(calmPt,now+=dt,dt,1,area,false);
            }
            Check(!Sleeping && MusicEnergy>.4f,"Sustained music did not wake sleeping cat into groove mode");
            SetAudioPeak(0f);

            // 4. Render 4-panel visual showcase PNG (Window Perch HopUp, Perched Ragdoll, Perched+Music Siamese, Vibing Black)
            using(var sheet=new SKBitmap(1280,340,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var g=new SKCanvas(sheet))
            using(var tile=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var c=new SKCanvas(tile))
            using(var cardBg=new SKPaint { IsAntialias=true, Color=new SKColor(235,229,221) })
            using(var winBody=new SKPaint { IsAntialias=true, Color=new SKColor(252,251,249) })
            using(var winBar=new SKPaint { IsAntialias=true, Color=new SKColor(225,232,242) })
            using(var winStroke=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=1.8f, Color=new SKColor(168,178,194) })
            using(var dotPaint=new SKPaint { IsAntialias=true })
            using(var tagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,195) })
            using(var tagFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),13f))
            using(var tagTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                g.Clear(new SKColor(248,246,242));

                Action<int,float,float,string> drawMockWindow=delegate(int slot,float barY,float ox,string label) {
                    float x0=12+slot*316, y0=12;
                    g.DrawRoundRect(x0,y0,304,316,14,14,cardBg);
                    if(barY>0) {
                        var wr=new SKRect(x0+18,y0+barY,x0+286,y0+304);
                        g.DrawRoundRect(wr,8,8,winBody);
                        g.Save();
                        g.ClipRect(new SKRect(wr.Left,wr.Top,wr.Right,wr.Top+28));
                        g.DrawRoundRect(wr,8,8,winBar);
                        g.Restore();
                        g.DrawRoundRect(wr,8,8,winStroke);
                        // Subtle window control dots on top-right
                        dotPaint.Color=new SKColor(232,106,94); g.DrawCircle(wr.Right-16,wr.Top+14,4.2f,dotPaint);
                        dotPaint.Color=new SKColor(238,186,74); g.DrawCircle(wr.Right-30,wr.Top+14,4.2f,dotPaint);
                        dotPaint.Color=new SKColor(102,192,108); g.DrawCircle(wr.Right-44,wr.Top+14,4.2f,dotPaint);
                    }
                    g.DrawBitmap(tile,new SKRect(10,10,310,310),new SKRect(x0+2,y0+8,x0+302,y0+308));
                    g.DrawRoundRect(x0+10,y0+10,204,22,7,7,tagBg);
                    g.DrawText(label,x0+18,y0+26,tagFont,tagTxt);
                };

                // Panel 0: Orange Tabby mid-HopUp onto window top edge (from close launch position)
                SetBreed("orange"); Reset(); X=520; Y=310; now=0;
                var mr=new Rectangle(360,260,520,380);
                SetWindowEdge(new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x2001), Rect=mr });
                for(int i=0;i<42;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.HopUp,"Panel 0 expected HopUp");
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,156,192,1.52f);
                drawMockWindow(0,200,156,"Window Perch · Mid Leap");

                // Panel 1: Ragdoll perched seated on window top border with smooth hip-rooted dangling tail
                SetBreed("ragdoll"); Reset(); X=520; Y=310; now=0;
                SetWindowEdge(new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x2002), Rect=mr });
                for(int i=0;i<90;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                for(int i=0;i<30;i++) Step(new Point(580,350),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Panel 1 expected Perched");
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,156,192,1.52f);
                drawMockWindow(1,197,156,"Window Perch · Dangling Tail");

                // Panel 2: Siamese perched on window edge + vibing to music with floating notes!
                SetBreed("siamese"); Reset(); X=520; Y=310; now=0;
                SetWindowEdge(new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x2003), Rect=mr });
                for(int i=0;i<90;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                for(int i=0;i<130;i++) {
                    int bp=i%30;
                    SetAudioPeak(bp<4?.90f:(bp<9?.46f:.24f));
                    Step(new Point(580,350),now+=dt,dt,1,area,false);
                }
                Check(WinPerchStage==WindowPerchStage.Perched && MusicEnergy>.5f,"Panel 2 expected Perched + Music");
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,156,192,1.52f);
                drawMockWindow(2,197,156,"Perch + Music · Vibing");

                // Panel 3: Black Cat vibing to music on desktop with floating notes
                SetBreed("black"); Reset(); X=800; Y=600; now=0;
                SetWindowEdge(new WindowEdgeInfo());
                for(int i=0;i<152;i++) {
                    int bp=i%30;
                    SetAudioPeak(bp<4?.90f:(bp<9?.46f:.24f));
                    Step(new Point(800,690),now+=dt,dt,1,area,false);
                }
                c.Clear(SKColors.Transparent);
                renderer.Draw(c,this,156,214,1.65f);
                drawMockWindow(3,-1,156,"Audio Rhythm · Beat Groove");

                using(var png=sheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".perch-music.png")) png.SaveTo(stream);
            }

            // 4B. Idle Music Live Stage Verification & 2x2 High-Res Comparison Sheet (Dark/Light, Floor/Ledge, Cat/Dog)
            using(var msSheet=new SKBitmap(1280,680,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var msg=new SKCanvas(msSheet))
            using(var msTile=new SKBitmap(368,368,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var msc=new SKCanvas(msTile))
            using(var msDark=new SKPaint { IsAntialias=true, Color=new SKColor(24,28,38) })
            using(var msLight=new SKPaint { IsAntialias=true, Color=new SKColor(238,241,246) })
            using(var msBarDark=new SKPaint { IsAntialias=true, Color=new SKColor(46,52,70) })
            using(var msBarStroke=new SKPaint { IsAntialias=true, IsStroke=true, StrokeWidth=1.4f, Color=new SKColor(92,102,126) })
            using(var msTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(18,22,30,210) })
            using(var msFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),12.5f))
            using(var msTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                msg.Clear(new SKColor(20,24,32));
                Action<int,int,bool,bool,string> drawMsPanel=delegate(int row,int col,bool lightBg,bool withLedge,string label) {
                    float px=12+col*634, py=12+row*334;
                    var cr=new SKRect(px,py,px+622,py+322);
                    msg.DrawRoundRect(cr,14,14,lightBg?msLight:msDark);
                    if(withLedge) {
                        var wr=new SKRect(px+72,py+246,px+550,py+312);
                        msg.DrawRoundRect(wr,8,8,msBarDark);
                        msg.DrawRoundRect(wr,8,8,msBarStroke);
                    }
                    msc.Clear(SKColors.Transparent);
                    renderer.Draw(msc,this,184,withLedge?248:262,1.16f);
                    msg.DrawBitmap(msTile,px+127,py-16);
                    msg.DrawRoundRect(px+12,py+12,268,24,7,7,msTagBg);
                    msg.DrawText(label,px+20,py+29,msFont,msTxt);
                };

                // Panel (0,0): Dark Desktop · Ragdoll Floor Live Stage + verify stage activation & paw tap after > 4s
                SetWindowEdge(new WindowEdgeInfo());
                SetBreed("ragdoll"); Reset(); X=800; Y=600; now=0;
                float maxStage=0, maxTapLift=0; bool sawRipple=false;
                for(int i=1;i<=271;i++) {
                    int bp=(i-1)%30;
                    SetAudioPeak(bp<4?.92f:(bp<9?.46f:.24f));
                    Step(new Point(800,690),now+=dt,dt,1,area,false);
                    maxStage=Math.Max(maxStage,MusicStage);
                    for(int ri=0;ri<MusicRippleCount;ri++) if(GetMusicRippleAge(ri)>=0f) sawRipple=true;
                    if(i>=235) {
                        Joint ex; var dp=FacePose(out ex);
                        maxTapLift=Math.Max(maxTapLift,Math.Max(dp[11].Y-J[11].Y,dp[16].Y-J[16].Y));
                        for(int k=TailBase+1;k<=TailTip;k++)
                            Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Music stage stretched tail bone");
                        var lf=new Renderer.EarFrame(dp,0);
                        var rt=new Renderer.EarFrame(dp,1);
                        Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                              Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                              Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Music stage distorted ear geometry");
                    }
                }
                Check(maxStage>.65f && sawRipple,"Idle music Live Stage or beat ripples did not activate (stage="+maxStage+")");
                Check(maxTapLift>1.8f,"Idle music front-paw beat tap did not lift paw (lift="+maxTapLift+")");
                drawMsPanel(0,0,false,false,"Dark · Ragdoll · Floor Live Stage");

                // Panel (0,1): Light Desktop · Black Cat Floor Live Stage (readability on white webpage)
                SetBreed("black"); Reset(); X=800; Y=600; now=0;
                for(int i=1;i<=271;i++) {
                    int bp=(i-1)%30;
                    SetAudioPeak(bp<4?.92f:(bp<9?.46f:.24f));
                    Step(new Point(800,690),now+=dt,dt,1,area,false);
                }
                drawMsPanel(0,1,true,false,"Light · Black Cat · Floor Live Stage");

                // Panel (1,0): Dark Desktop · Ragdoll Window-Ledge Neon Strip + Upward EQ
                SetBreed("ragdoll"); Reset(); X=560; Y=310; now=0;
                SetWindowEdge(new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7601), Rect=new Rectangle(300,260,560,400) });
                for(int i=0;i<95;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                for(int i=1;i<=211;i++) {
                    int bp=(i-1)%30;
                    SetAudioPeak(bp<4?.92f:(bp<9?.46f:.24f));
                    Step(new Point(580,350),now+=dt,dt,1,area,false);
                }
                Check(WinPerchStage==WindowPerchStage.Perched && MusicStage>.60f,"Window-ledge music stage did not activate");
                drawMsPanel(1,0,false,true,"Dark · Ragdoll · Ledge Neon Stage");
                SetWindowEdge(new WindowEdgeInfo());

                // Panel (1,1): Dark Desktop · Golden Dog Floor Live Stage
                SetBreed("golden"); Reset(); X=800; Y=600; now=0;
                for(int i=1;i<=271;i++) {
                    int bp=(i-1)%30;
                    SetAudioPeak(bp<4?.92f:(bp<9?.46f:.24f));
                    Step(new Point(800,690),now+=dt,dt,1,area,false);
                }
                drawMsPanel(1,1,false,false,"Dark · Golden · Floor Live Stage");
                SetAudioPeak(0f);

                using(var msPng=msSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var msOut=File.Create(file+".music-stage.png")) msPng.SaveTo(msOut);
            }

            // 4C. Rhythm Gate (flat speech vs music), Fullscreen Suppression, Turn Continuity & Real-Spectrum PLL Lock
            SetWindowEdge(new WindowEdgeInfo());
            SetBreed("black"); Reset(); X=800; Y=600; now=0;
            for(int i=0;i<180;i++) { SetAudioPeak(.45f); Step(new Point(800,690),now+=dt,dt,1,area,false); }
            Check(MusicStage<.25f,"Flat non-rhythmic audio falsely opened Live Stage (stage="+MusicStage+")");

            Reset(); X=800; Y=600; now=0;
            SetWindowEdge(new WindowEdgeInfo { FullscreenApp=true });
            for(int i=0;i<180;i++) {
                int bp=i%30; SetAudioPeak(bp<4?.92f:(bp<9?.46f:.24f));
                Step(new Point(800,690),now+=dt,dt,1,area,false);
            }
            Check(MusicStage<.05f,"Fullscreen quiet mode did not suppress music Live Stage (stage="+MusicStage+")");
            SetWindowEdge(new WindowEdgeInfo());

            // Real 16-band spectrum input via SetAudioFrame at 128 BPM (~28 frames/beat): stage + bass band + PLL phase lock!
            Reset(); X=800; Y=600; now=0;
            float[] testBands=new float[16];
            bool sawTurnNoDrop=true;
            double stageBeforeTurn=0;
            float maxBand0=0f;
            for(int i=1;i<=210;i++) {
                int bp=(i-1)%28;
                float kick=bp<4?.95f:(bp<8?.48f:.18f);
                for(int b=0;b<16;b++) testBands[b]=b<3?kick:(bp<4?.70f:.32f);
                SetAudioFrame(.85f,kick,testBands);
                Step(new Point(800,690),now+=dt,dt,1,area,false);
                if(bp<4) maxBand0=Math.Max(maxBand0,GetMusicBand(0));
                if(i==80) stageBeforeTurn=MusicStage;
                if(activity==Activity.Turn && i>100 && MusicStage<stageBeforeTurn-.25) sawTurnNoDrop=false;
                if(i>=168 && bp==0)
                    Check(Math.Abs(Math.Sin(MusicPhase))>.70,"PLL phase did not lock onto real bass kick peak (sin="+Math.Sin(MusicPhase)+")");
            }
            Check(MusicStage>.65f && maxBand0>.50f && sawTurnNoDrop,
                  "Real-spectrum SetAudioFrame failed stage/band/Turn check (stage="+MusicStage+", maxB0="+maxBand0+", turnOk="+sawTurnNoDrop+")");
            SetAudioPeak(0f);

            // 4D. Audio-dance regressions: hovered Play button, loud compressed bass, vocal/acoustic midrange, low volume.
            // (1) Hovered Play Button + 120 BPM music must NOT block dancing or Live Stage!
            SetBreed("ragdoll"); Reset(); X=800; Y=600; now=0;
            SetWindowEdge(new WindowEdgeInfo());
            var playBtnInfo=new ControlHitInfo { Kind=ControlKind.Button, Bounds=new Rectangle(760,660,80,36), LargeArea=false, FromUia=true };
            for(int i=1;i<=180;i++) {
                int bp=(i-1)%30;
                SetControlHover(playBtnInfo,false,false);
                SetAudioPeak(bp<4?.90f:(bp<9?.46f:.22f));
                Step(new Point(800,678),now+=dt,dt,1,area,false);
            }
            Check(MusicEnergy>.55f && MusicStage>.60f,
                  "Hovered Play Button blocked music dancing (energy="+MusicEnergy+", stage="+MusicStage+")");
            SetControlHover(new ControlHitInfo(),false,false);
            SetAudioPeak(0f);

            // (2) Loud/saturated compressed bass track (bass oscillating 0.80..0.96) must still catch beats & open stage!
            Reset(); X=800; Y=600; now=0;
            for(int i=1;i<=210;i++) {
                int bp=(i-1)%30;
                float bass=bp<5?.96f:.80f;
                for(int b=0;b<16;b++) testBands[b]=b<3?bass:(bp<5?.86f:.66f);
                SetAudioFrame(.96f,bass,testBands);
                Step(new Point(800,690),now+=dt,dt,1,area,false);
            }
            Check(MusicBeatCount>=3 && MusicStage>.55f,
                  "Loud compressed bass failed beat/stage check (beats="+MusicBeatCount+", stage="+MusicStage+")");
            SetAudioPeak(0f);

            // (3) Vocal/piano/acoustic track (weak sub-bass 0.07, rhythmic mid-bands 4..9) must catch beats & open stage!
            Reset(); X=800; Y=600; now=0;
            for(int i=1;i<=210;i++) {
                int bp=(i-1)%30;
                float mid=bp<5?.62f:.16f;
                for(int b=0;b<16;b++) testBands[b]=(b>=4 && b<=9)?mid:(b<4?.07f:.10f);
                SetAudioFrame(bp<5?.55f:.20f,.07f,testBands);
                Step(new Point(800,690),now+=dt,dt,1,area,false);
            }
            Check(MusicBeatCount>=3 && MusicStage>.55f,
                  "Vocal/acoustic midrange track failed beat/stage check (beats="+MusicBeatCount+", stage="+MusicStage+")");
            SetAudioPeak(0f);

            // (4) Low-volume background music (peak 0.014..0.036, bass 0.018..0.048) must trigger MusicListening & energy!
            Reset(); X=800; Y=600; now=0;
            for(int i=1;i<=180;i++) {
                int bp=(i-1)%30;
                float lb=bp<5?.048f:.018f;
                for(int b=0;b<16;b++) testBands[b]=b<4?lb:.012f;
                SetAudioFrame(bp<5?.036f:.014f,lb,testBands);
                Step(new Point(800,690),now+=dt,dt,1,area,false);
            }
            Check(MusicListening && MusicEnergy>.25f,
                  "Low-volume background music failed to trigger listening (listening="+MusicListening+", energy="+MusicEnergy+")");
            SetAudioPeak(0f);

            // 5. Window Companion 6-Feature Suite & 6-Panel Visual Showcase:
            //    #1 Caption Ride + Brace, #2 Interior Click Peek, #3 Taskbar & EdgePeek,
            //    #4 Cross-Window Hop, #5 Ledge Sidestep + Cozy Nap, #6 Fullscreen Quiet Retreat.
            using(var cSheet=new SKBitmap(1280,680,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var cg=new SKCanvas(cSheet))
            using(var cTile=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var cc=new SKCanvas(cTile))
            using(var cBg=new SKPaint { IsAntialias=true, Color=new SKColor(235,229,221) })
            using(var cWinBody=new SKPaint { IsAntialias=true, Color=new SKColor(252,251,249) })
            using(var cWinBar=new SKPaint { IsAntialias=true, Color=new SKColor(220,230,244) })
            using(var cTaskbar=new SKPaint { IsAntialias=true, Color=new SKColor(48,54,66) })
            using(var cStroke=new SKPaint { IsAntialias=true, Style=SKPaintStyle.Stroke, StrokeWidth=1.8f, Color=new SKColor(162,174,192) })
            using(var cTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,200) })
            using(var cTagFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),13f))
            using(var cTagTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                cg.Clear(new SKColor(248,246,242));
                Action<int,string,Action<float,float>> drawPanel=delegate(int idx,string title,Action<float,float> drawBack) {
                    int col=idx%3, row=idx/3;
                    float x0=16+col*420, y0=12+row*332;
                    cg.DrawRoundRect(x0,y0,404,316,14,14,cBg);
                    if(drawBack!=null) drawBack(x0,y0);
                    cg.DrawBitmap(cTile,new SKRect(0,0,320,320),new SKRect(x0+42,y0+6,x0+362,y0+326));
                    cg.DrawRoundRect(x0+10,y0+10,236,22,7,7,cTagBg);
                    cg.DrawText(title,x0+18,y0+26,cTagFont,cTagTxt);
                };

                // #1 Caption Drag Ride: holding LMB on title bar keeps cat perched & riding fast with brace + inertial tail
                SetBreed("orange"); Reset(); X=520; Y=310; now=0;
                var capRect=new Rectangle(320,260,640,420);
                var capInfo=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x6001), Rect=capRect };
                SetWindowEdge(capInfo);
                for(int i=0;i<90;i++) Step(new Point(580,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before caption ride test");
                double capX0=X;
                Press("L",new Point(620,276),now,0,new IconHitInfo(),true); // onWindowCaption = true!
                InputHeld=true;
                float peakBrace=0;
                for(int i=1;i<=18;i++) {
                    capRect.X+=12; // ~720 px/s brisk window drag!
                    capInfo.Rect=capRect;
                    SetWindowEdge(capInfo);
                    Step(new Point(620+i*12,276),now+=dt,dt,1,area,false);
                    peakBrace=Math.Max(peakBrace,WinRideBrace);
                    Joint ex; var dp=FacePose(out ex);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Caption ride stretched tail");
                }
                Check(WinPerchStage==WindowPerchStage.Perched && WinCaptionRiding && peakBrace>.45f &&
                      Math.Abs((X-capX0)-216)<4.0,
                      "Caption drag ride failed (stage="+WinPerchStage+", riding="+WinCaptionRiding+", brace="+peakBrace+")");
                cc.Clear(SKColors.Transparent);
                renderer.Draw(cc,this,160,192,1.45f);
                drawPanel(0,"1. Caption Drag Ride · Brace",delegate(float x0,float y0) {
                    var wr=new SKRect(x0+24,y0+205,x0+380,y0+304);
                    cg.DrawRoundRect(wr,8,8,cWinBody);
                    cg.Save(); cg.ClipRect(new SKRect(wr.Left,wr.Top,wr.Right,wr.Top+26)); cg.DrawRoundRect(wr,8,8,cWinBar); cg.Restore();
                    cg.DrawRoundRect(wr,8,8,cStroke);
                });
                InputHeld=false;
                Release(new Point(836,276),now);

                // #2 Interior Work-Area Click: clicking deep inside window keeps cat perched & triggers curious peek
                int hitsBefore=Hits;
                Press("L",new Point(860,560),now,0,new IconHitInfo(),false);
                for(int i=0;i<16;i++) Step(new Point(860,560),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && Hits==hitsBefore && WinClickPeeking,
                      "Interior work-area click scared cat off ledge or missed curious peek");
                cc.Clear(SKColors.Transparent);
                renderer.Draw(cc,this,160,192,1.45f);
                drawPanel(1,"2. Interior Click · Curious Peek",delegate(float x0,float y0) {
                    var wr=new SKRect(x0+24,y0+205,x0+380,y0+304);
                    cg.DrawRoundRect(wr,8,8,cWinBody);
                    cg.Save(); cg.ClipRect(new SKRect(wr.Left,wr.Top,wr.Right,wr.Top+26)); cg.DrawRoundRect(wr,8,8,cWinBar); cg.Restore();
                    cg.DrawRoundRect(wr,8,8,cStroke);
                });
                Release(new Point(860,560),now);

                // #5 Ledge Sidestep Yielding + Cozy Ledge Nap
                double xPreSlide=X;
                for(int i=1;i<=40;i++) {
                    Step(new Point((int)Math.Round(xPreSlide-24+i*1.1),capRect.Top+4),now+=dt,dt,1,area,false);
                }
                Check(WinPerchStage==WindowPerchStage.Perched && Math.Abs(X-xPreSlide)>45,
                      "Cat did not sidestep along window ledge to yield to title-bar cursor");
                // Settle quietly for 23s -> enters cozy ledge nap with drooping lids & gentle purr!
                for(int i=0;i<60*23;i++) Step(new Point(capRect.Left+420,capRect.Top+320),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WinNapWeight>.70f && LiveOpen<.45f && PurrIntensity>.15f,
                      "Cat did not enter cozy ledge nap after quiet dwell (nap="+WinNapWeight+", open="+LiveOpen+")");
                cc.Clear(SKColors.Transparent);
                renderer.Draw(cc,this,160,192,1.45f);
                drawPanel(5,"5. Ledge Sidestep · Cozy Nap",delegate(float x0,float y0) {
                    var wr=new SKRect(x0+24,y0+205,x0+380,y0+304);
                    cg.DrawRoundRect(wr,8,8,cWinBody);
                    cg.Save(); cg.ClipRect(new SKRect(wr.Left,wr.Top,wr.Right,wr.Top+26)); cg.DrawRoundRect(wr,8,8,cWinBar); cg.Restore();
                    cg.DrawRoundRect(wr,8,8,cStroke);
                });

                // #4 Cross-Window 5-Phase Feline Leap: switch foreground to neighboring Window B -> direct CrossHop!
                SetBreed("orange"); Reset(); X=520; Y=310; now=0;
                var winA=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7001), Rect=new Rectangle(300,260,460,400) };
                var winB=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7002), Rect=new Rectangle(820,280,460,400) };
                SetWindowEdge(winA);
                for(int i=0;i<90;i++) Step(new Point(540,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==winA.Hwnd,"Expected Perched on Window A");
                double hopStartX0=X;
                SetWindowEdge(winB);
                bool sawCross=false, sawCrouchPhase=false, sawAirStretch=false, sawTouchdownDust=false;
                float maxCrossLift=0, maxCrossTailJump=0, maxAirSpan=0; int crossPeak=0;
                Joint prevCTip=new Joint(); bool hasCTip=false;
                bool capturedMidCross=false;
                int[] xFrames={1,6,11,17,24,31,37,48};
                int xIdx=0;
                string[] xLabels={"1 Perched A","2 Aim & Crouch","3 Push-Off","4 High Bound","5 Catch Reach","6 Touchdown","7 Pivot Sit","8 Perched B"};
                using(var xSheet=new SKBitmap(1280,240,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var xg=new SKCanvas(xSheet))
                using(var xTile=new SKBitmap(200,200,SKColorType.Bgra8888,SKAlphaType.Premul))
                using(var xc=new SKCanvas(xTile))
                using(var xCard=new SKPaint { IsAntialias=true, Color=new SKColor(236,230,221) })
                using(var xTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,205) })
                using(var xFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),11.5f))
                using(var xTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                    xg.Clear(new SKColor(248,246,242));
                    for(int i=1;i<=90;i++) {
                        Step(new Point(960,380),now+=dt,dt,1,area,false);
                        if(WinPerchStage==WindowPerchStage.CrossHop) {
                            sawCross=true;
                            maxCrossLift=Math.Max(maxCrossLift,Lift);
                            if(i<=6 && Math.Abs(X-hopStartX0)<3.0 && Lift==0 && Math.Sin(yaw)>.45)
                                sawCrouchPhase=true;
                            if(Lift>25f) {
                                float span=(J[4]-J[0]).Length;
                                maxAirSpan=Math.Max(maxAirSpan,span);
                                if(span>38f) sawAirStretch=true;
                            }
                            if(i>30 && Lift==0 && BrakeFx>.15f)
                                sawTouchdownDust=true;
                            if(!capturedMidCross && Lift>32f && i>=16) {
                                capturedMidCross=true;
                                cc.Clear(SKColors.Transparent);
                                renderer.Draw(cc,this,160,210,1.32f);
                                drawPanel(4,"4. Cross-Window Leap (A -> B)",delegate(float x0,float y0) {
                                    var wa=new SKRect(x0+18,y0+220,x0+188,y0+304);
                                    var wb=new SKRect(x0+214,y0+230,x0+386,y0+304);
                                    cg.DrawRoundRect(wa,7,7,cWinBody); cg.DrawRoundRect(wa,7,7,cStroke);
                                    cg.DrawRoundRect(wb,7,7,cWinBody); cg.DrawRoundRect(wb,7,7,cStroke);
                                });
                            }
                        }
                        Joint ex; var dp=FacePose(out ex);
                        for(int k=TailBase+1;k<=TailTip;k++) {
                            float bl=(dp[k]-dp[k-1]).Length;
                            Check(bl>4.0f && bl<4.6f,"CrossHop stretched/crushed tail bone ("+bl+")");
                        }
                        var lf=new Renderer.EarFrame(dp,0);
                        var rt=new Renderer.EarFrame(dp,1);
                        Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                              Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                              Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"CrossHop distorted ear geometry");
                        if(hasCTip && (dp[TailTip]-prevCTip).Length>maxCrossTailJump) { crossPeak=i; maxCrossTailJump=(dp[TailTip]-prevCTip).Length; }
                        prevCTip=dp[TailTip]; hasCTip=true;
                        if(xIdx<xFrames.Length && i==xFrames[xIdx]) {
                            float x0=8+xIdx*159;
                            xg.DrawRoundRect(x0,12,151,216,12,12,xCard);
                            // Subtle mock ledge bar at bottom of card
                            var bar=new SKRect(x0+14,174,x0+137,212);
                            xg.DrawRoundRect(bar,6,6,cWinBody);
                            xg.DrawRoundRect(bar,6,6,cStroke);
                            xc.Clear(SKColors.Transparent);
                            renderer.Draw(xc,this,100,152,1.02f);
                            xg.DrawBitmap(xTile,new SKRect(8,8,192,192),new SKRect(x0+4,26,x0+147,204));
                            xg.DrawRoundRect(x0+8,19,108,19,6,6,xTagBg);
                            xg.DrawText(xLabels[xIdx],x0+13,32,xFont,xTxt);
                            xIdx++;
                        }
                    }
                    using(var xPng=xSheet.Encode(SKEncodedImageFormat.Png,100))
                    using(var xs=File.Create(file+".cross-hop.png")) xPng.SaveTo(xs);
                }
                Check(sawCross && maxCrossLift>36f && WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==winB.Hwnd,
                      "Cross-window parabolic leap failed to land on Window B (lift="+maxCrossLift+", stage="+WinPerchStage+")");
                Check(sawCrouchPhase,"CrossHop missing Phase 1 aim & crouch on Window A");
                Check(sawAirStretch,"CrossHop missing stretched airborne feline bound (maxSpan="+maxAirSpan+")");
                Check(sawTouchdownDust,"CrossHop missing cushioned touchdown dust on Window B");
                Check(maxCrossTailJump<16.5f,"Cross-window leap tail popped at "+crossPeak+" (maxJump="+maxCrossTailJump+")");

                // #3A Maximized TaskbarTop perch
                SetBreed("ragdoll"); Reset(); X=900; Y=1280; now=0;
                SetWindowEdge(fbTb);
                for(int i=0;i<110;i++) Step(new Point(900,1380),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WinPerchAnchor==PerchAnchorKind.TaskbarTop &&
                      Math.Abs(Y-(1392-4.5))<2.5,"Maximized TaskbarTop fallback perch failed");
                cc.Clear(SKColors.Transparent);
                renderer.Draw(cc,this,160,206,1.45f);
                drawPanel(2,"3A. Maximized · Taskbar Perch",delegate(float x0,float y0) {
                    cg.DrawRect(x0+12,y0+220,380,46,cTaskbar);
                });

                // #3B Maximized EdgePeek (left monitor edge)
                SetBreed("calico"); Reset(); X=110; Y=560; now=0;
                SetWindowEdge(fbEdge);
                for(int i=0;i<110;i++) Step(new Point(35,560),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WinPerchAnchor==PerchAnchorKind.EdgePeek && X<=42,
                      "Maximized EdgePeek fallback failed");
                cc.Clear(SKColors.Transparent);
                renderer.Draw(cc,this,118,200,1.45f);
                drawPanel(3,"3B. Maximized · Side Edge Peek",delegate(float x0,float y0) {
                    cg.DrawRect(x0+16,y0+40,46,260,cTaskbar);
                });

                // #6 Fullscreen Quiet Mode: hops off perch, retreats from subtitle/center zone to quiet corner, suppresses Daily
                SetBreed("black"); Reset(); X=1280; Y=1260; now=0;
                SetWindowEdge(new WindowEdgeInfo { FullscreenApp=true });
                for(int i=0;i<60*8;i++) {
                    Step(new Point(1280,1260),now+=dt,dt,1,area,false);
                    Check(activity!=Activity.Daily && activity!=Activity.RubIn && !WindowPerched,
                          "Fullscreen quiet mode allowed distracting idle or perch");
                }
                Check(FullscreenQuiet && (X<110 || X>area.Right-110) && Y<150,
                      "Fullscreen quiet mode did not retreat from center/subtitle zone to quiet corner (X="+X+", Y="+Y+")");

                // #6B Going idle in the middle of a maximized browser page (TaskbarTop / EdgePeek fallback active)
                //     must NOT yank the cat away to the taskbar or screen edge — it stays calmly with the user!
                SetBreed("orange"); Reset(); X=1220; Y=720; now=0;
                SetWindowEdge(fbTb);
                for(int i=0;i<60*6;i++) Step(new Point(1280,720),now+=dt,dt,1,area,false);
                Check(!WindowPerched && !FullscreenQuiet && (activity==Activity.Sit || activity==Activity.Daily || activity==Activity.Turn),
                      "Cat retreated away when going idle in middle of maximized browser (perched="+WinPerchStage+", fs="+FullscreenQuiet+", act="+activity+")");
                SetBreed("calico"); Reset(); X=1220; Y=720; now=0;
                SetWindowEdge(fbEdge);
                for(int i=0;i<60*6;i++) Step(new Point(1280,720),now+=dt,dt,1,area,false);
                Check(!WindowPerched && !FullscreenQuiet && (activity==Activity.Sit || activity==Activity.Daily || activity==Activity.Turn),
                      "Cat retreated to side edge when going idle in middle of maximized browser (perched="+WinPerchStage+", act="+activity+")");

                // #4B Real-desktop Click-to-CrossHop across a wide ~700px gap:
                // Moving cursor from Window A toward Window B must NOT prematurely drop the cat,
                // and clicking Window B while LMB is held must immediately launch CrossHop A -> B!
                SetBreed("siamese"); Reset(); X=380; Y=310; now=0;
                var clickWinA=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7101), Rect=new Rectangle(160,260,560,420) };
                var clickWinB=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7102), Rect=new Rectangle(860,280,560,420) };
                SetWindowEdge(clickWinA);
                for(int i=0;i<90;i++) Step(new Point(400,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==clickWinA.Hwnd,"Expected Perched on Window A before click CrossHop");
                // Move cursor out of Window A toward Window B for 12 frames (~420 px/s, 0.20s) -> farSweep grace keeps cat perched!
                for(int i=1;i<=12;i++) Step(new Point(740+i*7,420),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==clickWinA.Hwnd,"farSweep prematurely dropped cat while moving to click Window B");
                // Click Window B (while foreground OS focus is still Window A for 2 frames and LMB stays held for 5 frames!)
                Press("L",new Point(1080,420),now,0,new IconHitInfo(),false,clickWinB);
                Check(WinPerchStage==WindowPerchStage.CrossHop && WindowPerchHwnd==clickWinB.Hwnd,
                      "Clicking neighboring Window B did not immediately launch CrossHop");
                float maxClickCrossLift=0, maxClickCrossTailJump=0;
                Joint prevCCTip=new Joint(); bool hasCCTip=false;
                for(int i=1;i<=90;i++) {
                    InputHeld=(i<=5);
                    SetWindowEdge(i<=2?clickWinA:clickWinB);
                    Step(new Point(1080,420),now+=dt,dt,1,area,false);
                    if(WinPerchStage==WindowPerchStage.CrossHop) maxClickCrossLift=Math.Max(maxClickCrossLift,Lift);
                    Joint ex; var dp=FacePose(out ex);
                    for(int k=TailBase+1;k<=TailTip;k++)
                        Check(Math.Abs((dp[k]-dp[k-1]).Length-(J[k]-J[k-1]).Length)<.02f,"Click CrossHop stretched tail bone");
                    var lf=new Renderer.EarFrame(dp,0);
                    var rt=new Renderer.EarFrame(dp,1);
                    Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                          Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                          Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Click CrossHop distorted ear geometry");
                    if(hasCCTip) maxClickCrossTailJump=Math.Max(maxClickCrossTailJump,(dp[TailTip]-prevCCTip).Length);
                    prevCCTip=dp[TailTip]; hasCCTip=true;
                }
                InputHeld=false;
                Check(maxClickCrossLift>25f && WinPerchStage==WindowPerchStage.Perched && WindowPerchHwnd==clickWinB.Hwnd,
                      "Click CrossHop failed to clear gap and land on Window B (lift="+maxClickCrossLift+", stage="+WinPerchStage+")");
                Check(maxClickCrossTailJump<16.5f,"Click CrossHop tail popped (maxJump="+maxClickCrossTailJump+")");

                // #7 Window companion scroll handling:
                // Scrolling inside watched Window B keeps cat perched with gentle reading nod/tail response;
                // scrolling on maximized TaskbarTop work area also stays perched;
                // scrolling near/on the cat OR outside Window B cancels perch and launches a roll.
                double perchScrollNow=now;
                float peakScrollStrength=0;
                Point winBInterior=new Point(clickWinB.Rect.Left+280,clickWinB.Rect.Top+260);
                Scroll(-120,perchScrollNow,winBInterior);
                Check(WinPerchStage==WindowPerchStage.Perched && rolling==0,"Scrolling inside watched window knocked cat off perch");
                for(int i=1;i<=10;i++) {
                    Step(winBInterior,perchScrollNow+=dt,dt,1,area,false);
                    peakScrollStrength=Math.Max(peakScrollStrength,WinScrollStrength);
                    Joint ex; var dp=FacePose(out ex);
                    for(int k=TailBase+1;k<=TailTip;k++) {
                        float bl=(dp[k]-dp[k-1]).Length;
                        Check(bl>4.0f && bl<4.6f,"Perch scroll stretched/crushed tail bone ("+bl+")");
                    }
                }
                Check(peakScrollStrength>.20f,"Perch scroll did not trigger reading-follow reaction (strength="+peakScrollStrength+")");
                Scroll(120,perchScrollNow,winBInterior);
                Check(WinPerchStage==WindowPerchStage.Perched && rolling==0,"Scrolling up inside watched window knocked cat off perch");
                for(int i=1;i<=6;i++) Step(winBInterior,perchScrollNow+=dt,dt,1,area,false);
                // Scroll near cat -> must detach & roll
                Point nearCatPt=new Point((int)Math.Round(X+10),(int)Math.Round(Y+5));
                Scroll(-120,perchScrollNow,nearCatPt);
                Check(WinPerchStage==WindowPerchStage.None && rolling>0,"Scrolling near cat while perched did not trigger roll");
                // Re-perch on maximized TaskbarTop and verify scrolling work area stays perched
                SetBreed("ragdoll"); Reset(); X=900; Y=1280; now=0;
                SetWindowEdge(fbTb);
                for(int i=0;i<110;i++) Step(new Point(900,1380),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched && WinPerchAnchor==PerchAnchorKind.TaskbarTop,"Expected TaskbarTop perch for scroll check");
                Scroll(-120,now,new Point(900,700));
                Check(WinPerchStage==WindowPerchStage.Perched && rolling==0,"Scrolling above taskbar knocked cat off TaskbarTop perch");
                // Re-perch on WindowTop and verify scrolling outside window detaches & rolls
                SetBreed("orange"); Reset(); X=380; Y=310; now=0;
                SetWindowEdge(clickWinA);
                for(int i=0;i<90;i++) Step(new Point(400,266),now+=dt,dt,1,area,false);
                Check(WinPerchStage==WindowPerchStage.Perched,"Expected WindowTop perch before outside-scroll check");
                Scroll(-120,now,new Point(1500,900));
                Check(WinPerchStage==WindowPerchStage.None && rolling>0,"Scrolling outside watched window did not trigger roll");

                using(var png=cSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".window-companion.png")) png.SaveTo(stream);
            }

            // 5B. Multi-Species Ledge Sidestep Locomotion Check & 4x5 Contact Sheet
            //     Verifies Cat (ragdoll), Dog (golden), Hamster, and Rabbit turn, rise, walk/trot/scurry/hop,
            //     turn back, and reseat smoothly along WindowTop with invariant geometry.
            string[] sideKeys={"ragdoll","golden","hamster","rabbit"};
            string[] sideNames={"Cat (Ragdoll)","Dog (Golden)","Hamster","Rabbit"};
            string[] sideStages={"1 Seated","2 Turn/Rise","3 Mid-Stride","4 Turn Back","5 Reseated"};
            using(var sSheet=new SKBitmap(1280,860,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var sg=new SKCanvas(sSheet))
            using(var sTile=new SKBitmap(240,210,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var sc=new SKCanvas(sTile))
            using(var sCard=new SKPaint { IsAntialias=true, Color=new SKColor(236,230,221) })
            using(var sBar=new SKPaint { IsAntialias=true, Color=new SKColor(206,214,226) })
            using(var sBarEdge=new SKPaint { IsAntialias=true, IsStroke=true, StrokeWidth=1.5f, Color=new SKColor(120,132,148) })
            using(var sTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,205) })
            using(var sFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),11.5f))
            using(var sTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                sg.Clear(new SKColor(248,246,242));
                var wideWin=new WindowEdgeInfo { Valid=true, Hwnd=new IntPtr(0x7301), Rect=new Rectangle(240,280,760,400) };
                for(int r=0;r<sideKeys.Length;r++) {
                    string key=sideKeys[r];
                    SetBreed(key);
                    Check(breed.Key==key,"Unknown breed key in sidestep check: "+key);
                    Reset(); X=600; Y=330; now=0;
                    SetWindowEdge(wideWin);
                    for(int i=0;i<95;i++) Step(new Point(600,286),now+=dt,dt,1,area,false);
                    Check(WinPerchStage==WindowPerchStage.Perched,"Expected Perched before sidestep check for "+key);
                    // Wait slightly so tail fully drapes before capturing frame 0
                    for(int i=0;i<35;i++) Step(new Point(600,480),now+=dt,dt,1,area,false);

                    double x0=X;
                    double maxAbsYaw=0, maxWalk=0;
                    float sMinHeadY=999f, sMaxHeadY=-999f, maxTipJump=0;
                    Joint prevTip=new Joint(); bool hasTip=false;
                    bool[] captured=new bool[5];

                    Action<int,string> snap=delegate(int col,string lbl) {
                        float cx=14+col*252, cy=14+r*211;
                        sg.DrawRoundRect(cx,cy,240,198,12,12,sCard);
                        var ledge=new SKRect(cx+18,cy+156,cx+222,cy+188);
                        sg.DrawRoundRect(ledge,6,6,sBar);
                        sg.DrawRoundRect(ledge,6,6,sBarEdge);
                        sc.Clear(SKColors.Transparent);
                        renderer.Draw(sc,this,120,162,1.25f);
                        sg.DrawBitmap(sTile,new SKRect(8,8,232,202),new SKRect(cx+4,cy+10,cx+236,cy+190));
                        sg.DrawRoundRect(cx+8,cy+8,162,20,6,6,sTagBg);
                        sg.DrawText(sideNames[r]+" · "+lbl,cx+14,cy+22,sFont,sTxt);
                    };

                    snap(0,sideStages[0]); captured[0]=true;
                    int totalSteps=48+85;
                    for(int i=1;i<=totalSteps;i++) {
                        Point cur=i<=48
                            ? new Point((int)Math.Round(x0-24+i*1.1),wideWin.Rect.Top+4)
                            : new Point(wideWin.Rect.Left+380,wideWin.Rect.Top+320);
                        Step(cur,now+=dt,dt,1,area,false);
                        Check(WinPerchStage==WindowPerchStage.Perched,"Lost perch during ledge sidestep for "+key+" at "+i);
                        maxAbsYaw=Math.Max(maxAbsYaw,Math.Abs(WinSidestepYaw));
                        maxWalk=Math.Max(maxWalk,WinSidestepWalk);
                        Joint ex; var dp=FacePose(out ex);
                        if(WinSidestepWalk>.35) {
                            sMinHeadY=Math.Min(sMinHeadY,dp[4].Y);
                            sMaxHeadY=Math.Max(sMaxHeadY,dp[4].Y);
                        }
                        if(key=="ragdoll") {
                            for(int k=TailBase+1;k<=TailTip;k++) {
                                float bl=(dp[k]-dp[k-1]).Length;
                                Check(bl>4.0f && bl<4.6f,"Ledge sidestep stretched/crushed tail bone ("+bl+")");
                            }
                            var lf=new Renderer.EarFrame(dp,0);
                            var rt=new Renderer.EarFrame(dp,1);
                            Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                                  Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                                  Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Ledge sidestep distorted ear geometry");
                            if(hasTip) maxTipJump=Math.Max(maxTipJump,(dp[TailTip]-prevTip).Length);
                            prevTip=dp[TailTip]; hasTip=true;
                        }
                        if(!captured[1] && i>=4 && Math.Abs(WinSidestepYaw)>.45) { snap(1,sideStages[1]); captured[1]=true; }
                        if(!captured[2] && i>=20 && WinSidestepWalk>.65) { snap(2,sideStages[2]); captured[2]=true; }
                        if(!captured[3] && captured[2] && !WinSidestepping && Math.Abs(WinSidestepYaw)>.15 && Math.Abs(WinSidestepYaw)<.95) { snap(3,sideStages[3]); captured[3]=true; }
                    }
                    if(!captured[1]) snap(1,sideStages[1]);
                    if(!captured[2]) snap(2,sideStages[2]);
                    if(!captured[3]) snap(3,sideStages[3]);
                    snap(4,sideStages[4]);
                    Check(Math.Abs(X-x0)>45,"Insufficient ledge sidestep travel for "+key+" (dx="+(X-x0)+")");
                    Check(maxAbsYaw>.65 && maxWalk>.55,"Ledge sidestep did not turn & walk for "+key+" (yaw="+maxAbsYaw+", walk="+maxWalk+")");
                    Check(Math.Abs(WinSidestepYaw)<.08 && WinSidestepWalk<.08,
                          "Ledge sidestep did not return to seated front pose for "+key+" (yaw="+WinSidestepYaw+", walk="+WinSidestepWalk+")");
                    if(key=="ragdoll")
                        Check(maxTipJump<15.5f,"Cat ledge sidestep tail popped (maxJump="+maxTipJump+")");
                    if(key=="rabbit")
                        Check(sMaxHeadY-sMinHeadY>4.0f,"Rabbit ledge hop missing vertical apex (delta="+(sMaxHeadY-sMinHeadY)+")");
                }
                using(var sPng=sSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var ss=File.Create(file+".ledge-sidestep.png")) sPng.SaveTo(ss);
            }

            // 6. Roll Animation Overhaul Check (Forward & Backward across Right/Left/Front/Back)
            //    + 4-Row Multi-Direction High-Res Visual Comparison Sheet
            SetWindowEdge(new WindowEdgeInfo());
            SetBreed("orange");
            int[] stripFrames={1,3,6,9,12,15,19,24};
            int[] halfFrames={5,9,13,19};
            string[] fullLabels={"1 Takeoff","2 Tuck","3 Ascend","4 Crest Arc","5 Mid Spin","6 Descend","7 Landing Dust","8 Settled"};
            string[] halfLabelsFwd={"Fwd Ascend","Fwd Crest","Fwd Descend","Fwd Land"};
            string[] halfLabelsBwd={"Bwd Ascend","Bwd Crest","Bwd Descend","Bwd Land"};
            int[][] dirCases={
                new[]{1,0},   // Right  (facing +X)
                new[]{-1,0},  // Left   (facing -X)
                new[]{0,1},   // Front  (facing +Z)
                new[]{0,-1}   // Back   (facing -Z)
            };
            string[] dirNames={"Right","Left","Front","Back"};
            float peakRollLift=0, minRollOpen=2f, peakRollFx=0, postRollBrake=0;

            using(var rSheet=new SKBitmap(1280,860,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var rg=new SKCanvas(rSheet))
            using(var rTile=new SKBitmap(200,200,SKColorType.Bgra8888,SKAlphaType.Premul))
            using(var rc=new SKCanvas(rTile))
            using(var rCard=new SKPaint { IsAntialias=true, Color=new SKColor(236,230,221) })
            using(var rTagBg=new SKPaint { IsAntialias=true, Color=new SKColor(42,38,34,205) })
            using(var rBannerBg=new SKPaint { IsAntialias=true, Color=new SKColor(72,64,56,225) })
            using(var rFont=new SKFont(SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold),11.5f))
            using(var rTxt=new SKPaint { IsAntialias=true, Color=SKColors.White }) {
                rg.Clear(new SKColor(248,246,242));
                Action<int,int,string,int> drawRollCell=delegate(int row,int col,string label,int drawW) {
                    float y0=28+row*208;
                    float x0=8+col*159;
                    rg.DrawRoundRect(x0,y0,151,188,12,12,rCard);
                    rg.DrawBitmap(rTile,new SKRect(12,12,188,188),new SKRect(x0+2,y0+14,x0+149,y0+182));
                    rg.DrawRoundRect(x0+8,y0+7,drawW,19,6,6,rTagBg);
                    rg.DrawText(label,x0+13,y0+20,rFont,rTxt);
                };
                string[] banners={
                    "ROW 1 · Facing RIGHT — Forward Roll (Scroll -120) · CW tapered ribbons, dust ahead of front paws",
                    "ROW 2 · Facing RIGHT — Backward Roll (Scroll +120) · CCW tapered ribbons, dust behind hind paws",
                    "ROW 3 · Facing LEFT — Forward (cols 1-4, CCW) & Backward (cols 5-8, CW) · mirrored direction",
                    "ROW 4 · Facing FRONT — Forward (cols 1-4) & Backward (cols 5-8) · 3D depth-sorted side ribbons"
                };
                for(int r=0;r<4;r++) {
                    float by=6+r*208;
                    rg.DrawRoundRect(8,by,1264,19,5,5,rBannerBg);
                    rg.DrawText(banners[r],16,by+13.5f,rFont,rTxt);
                }

                for(int dc=0;dc<dirCases.Length;dc++) {
                    int fx=dirCases[dc][0], fz=dirCases[dc][1];
                    Point settlePt=new Point(752+fx*58,600+fz*52);
                    for(int pass=0;pass<2;pass++) {
                        int wheelDelta=pass==0?-120:120;
                        int expectedDir=pass==0?1:-1;
                        Reset(); X=752; Y=600; now=0;
                        for(int i=0;i<36;i++) Step(settlePt,now+=dt,dt,1,area,false);
                        double rX0=X, rY0=Y;
                        double prevTurnU=-1;
                        float localLift=0, localOpen=2f, localFx=0, localBrake=0;
                        Scroll(wheelDelta,now);
                        Check(rolling>0 && RollFxDir==expectedDir,
                              "Wrong RollFxDir for "+dirNames[dc]+" pass="+pass+" (got "+RollFxDir+")");
                        double rYaw=RollFxAngle;
                        int fullIdx=0, halfIdx=0;
                        for(int i=1;i<=26;i++) {
                            Step(settlePt,now+=dt,dt,1,area,false);
                            localLift=Math.Max(localLift,Lift);
                            if(rolling>0) {
                                localOpen=Math.Min(localOpen,LiveOpen);
                                localFx=Math.Max(localFx,RollFx);
                                double tu=RollFxTurnU;
                                if(prevTurnU>=0 && i<=16) {
                                    if(expectedDir>0) Check(tu>=prevTurnU-1e-4,"Forward RollFxTurnU went backwards ("+prevTurnU+" -> "+tu+")");
                                    else Check(tu<=prevTurnU+1e-4,"Backward RollFxTurnU went forwards ("+prevTurnU+" -> "+tu+")");
                                }
                                prevTurnU=tu;
                            } else {
                                localBrake=Math.Max(localBrake,BrakeFx);
                                Check(!HeadShaking,"Roll landing unexpectedly triggered head shake");
                            }
                            Joint ex; var dp=FacePose(out ex);
                            for(int k=TailBase+1;k<=TailTip;k++) {
                                float bl=(dp[k]-dp[k-1]).Length;
                                Check(bl>4.0f && bl<4.6f,"Roll overhaul stretched/crushed tail bone ("+bl+")");
                            }
                            var lf=new Renderer.EarFrame(dp,0);
                            var rt=new Renderer.EarFrame(dp,1);
                            Check(Math.Abs((lf.Root-rt.Root).Length-23.52f)<.06f &&
                                  Math.Abs((lf.Tip-lf.Root).Length-20.046f)<.06f &&
                                  Math.Abs((rt.Tip-rt.Root).Length-20.046f)<.06f,"Roll overhaul distorted ear geometry");

                            bool drawFull=(dc==0);
                            bool drawHalf=(dc==1 || dc==2);
                            if(drawFull && fullIdx<stripFrames.Length && i==stripFrames[fullIdx]) {
                                rc.Clear(SKColors.Transparent);
                                renderer.Draw(rc,this,100,148,1.12f);
                                drawRollCell(pass,fullIdx,fullLabels[fullIdx],104);
                                fullIdx++;
                            } else if(drawHalf && halfIdx<halfFrames.Length && i==halfFrames[halfIdx]) {
                                rc.Clear(SKColors.Transparent);
                                renderer.Draw(rc,this,100,148,1.12f);
                                int col=pass*4+halfIdx;
                                drawRollCell(dc+1,col,pass==0?halfLabelsFwd[halfIdx]:halfLabelsBwd[halfIdx],96);
                                halfIdx++;
                            }
                        }
                        double drift=Length(X-rX0,Y-rY0);
                        Check(drift<.05,
                              string.Format(CultureInfo.InvariantCulture,
                              "Roll drifted position for {0} {1} (drift={2:F3}, yaw={3:F2})",
                              dirNames[dc],pass==0?"fwd":"bwd",drift,rYaw));
                        Check(localLift>11f && localOpen<.45f && localFx>.55f && localBrake>.20f,
                              string.Format(CultureInfo.InvariantCulture,
                              "Roll overhaul telemetry out of bounds for {0} {1} (lift={2:F1}, open={3:F2}, fx={4:F2}, dust={5:F2})",
                              dirNames[dc],pass==0?"fwd":"bwd",localLift,localOpen,localFx,localBrake));
                        if(dc==0 && pass==0) {
                            peakRollLift=localLift; minRollOpen=localOpen; peakRollFx=localFx; postRollBrake=localBrake;
                        }
                    }
                }
                using(var png=rSheet.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".roll-v2.png")) png.SaveTo(stream);
            }
            Check(peakRollLift>11f && minRollOpen<.45f && peakRollFx>.55f && postRollBrake>.20f,
                  "Baseline roll telemetry missing");

            // Continuous chained rolling (12 consecutive turns with stationary cursor) must exhibit zero drift.
            foreach(int wheelDelta in new[]{-120,120}) {
                Reset(); X=752; Y=600; now=0;
                Point stayPt=new Point(810,600);
                for(int i=0;i<36;i++) Step(stayPt,now+=dt,dt,1,area,false);
                double startX=X, startY=Y;
                double maxDrift=0;
                for(int turn=0;turn<12;turn++) {
                    Scroll(wheelDelta,now);
                    for(int f=0;f<18;f++) {
                        Step(stayPt,now+=dt,dt,1,area,false);
                        maxDrift=Math.Max(maxDrift,Length(X-startX,Y-startY));
                    }
                }
                for(int f=0;f<10;f++) {
                    Step(stayPt,now+=dt,dt,1,area,false);
                    maxDrift=Math.Max(maxDrift,Length(X-startX,Y-startY));
                }
                Check(maxDrift<.05,
                      string.Format(CultureInfo.InvariantCulture,
                      "Continuous 12-turn roll drifted position (wheel={0}, maxDrift={1:F3})",wheelDelta,maxDrift));
            }

            SetWindowEdge(new WindowEdgeInfo());
            SetAudioPeak(0f);
            SetBreed("black");
            SetMood("auto");
            Reset();
            // Verify non-cat pets zero Attention during rub/chase/hunt/pounce so stale gaze never twists heads.
            foreach(string act in new[]{"rub","chase","hunt","pounce"}) {
                SetBreed("golden"); Reset();
                Attention=1f;
                AnimalDaily(act,.5);
                Check(Attention==0f,"Non-cat AnimalDaily did not clear Attention for "+act);
            }
            SetBreed("black");
            Reset();
        }

        public string VerifyInput(string file,Renderer renderer)
        {
            var area=new Rectangle(0,0,2560,1440);
            double dt=1.0/60,now=0;
            Action<Point,bool> tick=delegate(Point point,bool hit) {
                now+=dt;
                Step(point,now,dt,1,area,hit);
            };
            double first=0,catchMs=0;
            foreach(int hz in new[]{30,60,120}) {
                dt=1.0/hz;
                foreach(int jump in new[]{5,1200}) {
                    Reset(); X=500; Y=400;
                    for(int i=0;i<hz;i++) tick(new Point(543,400),false);
                    Point p=new Point(543+jump,400);
                    tick(p,false);
                    Check(X-500>1,"Did not respond on first frame");
                    if(jump==5) { if(hz==60) first=X-500; continue; }
                    int frames=1;
                    while(p.X-X>60 && frames<hz) { tick(p,false); frames++; }
                    Check(frames*dt<.31,"Flick took too long");
                    if(hz==60) catchMs=frames*dt*1000;
                    double before=X;
                    tick(new Point(603,400),false);
                    Check(X<before,"Missed reversal");
                }
            }

            dt=1.0/60;
            Reset(); X=500; Y=400;
            for(int i=0;i<=30;i++) tick(new Point(556+i*2,400),false);
            double beforeTurn=X;
            for(int i=1;i<=6;i++) tick(new Point(616-i*2,400),false);
            Check(X<beforeTurn-2,"Slow inward movement stalled");
            Reset(); X=500; Y=900;
            for(int i=0;i<=50;i++) {
                var up=new Point(500,818-10*i);
                tick(up,false);
                Check(Y>up.Y && Y-up.Y<105,"Vertical pursuit lost its target");
            }
            using(var image=new SKBitmap(1000,620))
            using(var g=new SKCanvas(image)) {
                g.Clear(new SKColor(230,222,214));
                Action<int> sample=delegate(int i) {
                    renderer.Draw(g,this,122+250*(i%4),120+155*(i/4),1.3f);
                };
                Reset(); X=500; Y=400;
                Point target=new Point(548,400);
                int start=Hits;
                for(int i=0;i<146;i++) {
                    if(i<120 && i%6==0) Press(i%12==0?"L":"R",target,now,0);
                    tick(target,false);
                    if(i==5 || i==11) sample(i/6);
                    if(i>6) Check(Math.Abs(X-500)<2,"Alternating taps shifted body");
                }
                Check(Hits-start==20 && !striking && taps.Count==0,"Tap cadence or recovery");
                // Rapid alternating presses also contain left double-clicks.
                for(int i=0;i<45;i++) tick(target,false);
                Check(Resting,"Did not settle after the bubble faded");
                Press("M",target,now,0);
                for(int i=0;i<7;i++) tick(target,false);
                Check(Hits==start+21,"Middle click");
                sample(2);
                double old=X;
                tick(new Point(830,400),false);
                Check(!striking && X>old+10,"Tap blocked pursuit");
                for(int sign=-1;sign<=1;sign+=2) {
                    Scroll(120*sign,now);
                    for(int i=0;i<44;i++) {
                        tick(new Point(830,400),false);
                        if(i==12) { Check(rotation*sign<0,"Wheel sign"); if(sign>0) sample(3); }
                    }
                    Check(rolling==0,"Roll did not settle");
                }
                for(int sectorIndex=0;sectorIndex<8;sectorIndex++) {
                    double a=sectorIndex*Math.PI/4;
                    Point end=new Point(800+(int)(60*Math.Cos(a)),400+(int)(60*Math.Sin(a)));
                    Press("L",new Point(800,400),now,13);
                    for(int i=0;i<30;i++) tick(end,false);
                    Check(sector==sectorIndex,"Tug direction");
                    sample(4+sectorIndex);
                    Release(end,now);
                    for(int i=0;i<20;i++) tick(end,false);
                    Check(!Pulling && returning==0,"Tug release");
                }
                Press("L",new Point(800,400),now,10);
                for(int i=0;i<16;i++) tick(new Point(816,400),false);
                double side=X-816;
                tick(new Point(784,400),false);
                Check(Math.Abs(X-784-side)<12,"Grip snapped during reversal");
                for(int i=0;i<12;i++) tick(new Point(784,400),false);
                Check(X<784 && sector==4,"Grip reversal never completed");
                Release(new Point(784,400),now);

                foreach(bool jump in new[]{false,true}) {
                    Reset(); X=500; Y=400;
                    Point over=new Point(500,370);
                    tick(new Point(jump?580:502,370),false);
                    tick(over,true);
                    Check(!fast || jump,"Slow contact jumped");
                    Check(dodging==0,"Dodge started without dwell");
                    float height=0;
                    for(int i=0;i<45;i++) {
                        tick(over,true);
                        height=Math.Max(height,Lift);
                        if(i==12 && jump) sample(12);
                    }
                    Check((height>20)==jump && Math.Abs(X-500)>45 && dodging==0,"Dodge distance or height");
                }

                Reset(); X=500; Y=400;
                for(int i=0;i<7;i++) tick(new Point(400+200*(i%2),374),false);
                Check(Stunned,"Rapid swings did not cause dizziness");
                double x=X,y=Y;
                for(int i=0;i<214;i++) {
                    Press("L",target,now,10); Scroll(120,now);
                    tick(new Point(500+100*(i%2),400),true);
                    Check(Stunned && X==x && Y==y && Lift==0 && !Pulling,"Dizziness interrupted");
                    if(i==55 || i==120 || i==165) sample(i==55?13:i==120?14:15);
                }
                for(int i=0;i<3;i++) tick(target,false);
                Check(!Stunned,"Dizziness outlasted the recovery animation");
                // The wider swipe leaves a longer walk back to the target.
                for(int i=0;i<60;i++) tick(target,false);
                Check(Resting,"Did not settle after dizziness");
                using(var png=image.Encode(SKEncodedImageFormat.Png,100))
                using(var stream=File.Create(file+".png")) png.SaveTo(stream);
            }
            VerifyGaze(area,renderer);
            VerifyTurns(area);
            VerifyDodgeRecovery(area);
            VerifySlowMotion(area);
            VerifyMovingTaps(area);
            VerifyTapTail(area);
            VerifyRoll(area,renderer,file);
            VerifyFeedback(area,renderer,file);
            new Motion().VerifyWords(renderer,file);
            VerifyEars(area);
            VerifyExpressions(area,renderer,file);
            VerifyAttention(area);
            VerifyLife(area);
            VerifyTugChanges(area);
            VerifyActionDetails(area);
            VerifyFastCircles(area,renderer);
            VerifyLivelinessAndIconDrag(area,renderer,file);
            VerifyBiomechanics(area,renderer,file);
            VerifyControlInteract(area,renderer,file);
            VerifyMoodAndPersonality(area);
            VerifyLivelinessV2(area,renderer,file);
            VerifyWindowPerchAndMusic(area,renderer,file);
            VerifyBreedHandoff(area,renderer,file);
            new Motion().VerifyTiming(area);
            const string life="PASS 300 ms roll, all 13 daily actions, sleep and wake, six virtual pointer strikes at three locations, 3D yarn rolling/squash/settle, interruption and held buttons.";
            return "PASS window top-edge perching (DWM eligibility, HopUp/Perched/HopDown, dangling tail, drag ride, ledge petting) & system audio beat rhythm (ding rejection, 120 BPM groove, ♪ notes, silence settle)."+Environment.NewLine+
                "PASS 4:4 temperament split (pettable vs strictly aloof dodge), petting (head rub + rump elevator-butt + no-retreat welcome), dynamic slit-to-boba pupils & catchlights, head shake ear invariance, Brrp wake trill, hunter chatter and dynamic purr intensity."+Environment.NewLine+
                "PASS UI control interaction: UIA/Win32/cursor classification, anti-flicker dwell, polite non-overlapping perch, Input typing rhythm & dots, Button hunter crouch/wiggle, Link peek & ? mark, Slider drag lock."+Environment.NewLine+
                "PASS 8-breed biomechanics: zero foot-slide, invariant tail bone lengths, traveling S-wave tail, corner banking, elastic landing/brake settle, asymmetric breathing, and per-breed posture/waddle/plume differentiation."+Environment.NewLine+
                "PASS natural/slow blink, curious head tilt, radar ears, tail inertia, brake dust, alert mark, 8-dir 3D icon carry, fast sweat, recycle bin alert and sudden-release tumble."+Environment.NewLine+
                "PASS 8 personalities, dynamic auto mood evolution, 5 presets, drowsy eyes, affection smile, curiosity tilt, daily tempo and full 13-action coverage."+Environment.NewLine+
                "PASS projected gaze in 8 directions, upward turn and reversal at 2 scales."+Environment.NewLine+
                "PASS 72 near and far interruptions, including startle before gaze, moving targets and pursuit."+Environment.NewLine+
                "PASS 36 fast circle pursuits at 30/60/120 Hz, including near circles during immunity and smooth takeoff."+Environment.NewLine+
                "PASS 72 edge and corner drags with short reversals, jitter, pauses and direction changes far from the press."+Environment.NewLine+
                "PASS 10 handwritten captions, three variations each, rapid pairs, idle chat and wake greetings."+Environment.NewLine+
                "PASS effort, pause, paw exchange, recoil, braking and click excitement at 30/60/120 Hz, two sleep turns and startle."+Environment.NewLine+
                life+Environment.NewLine+
                "PASS two-body-length watch boundary, five-second idle reset, 300/600 ms rolls, 20 completed turns in ten seconds, partial reversals, top edge jitter, circles and shared 30-second immunity."+Environment.NewLine+
                "PASS support feet, four paw lifts and spine bend in 24 pivots and reversals."+Environment.NewLine+
                "PASS 48 dodge and jump recoveries including idle, one-pixel nudges and fast sweeps."+Environment.NewLine+
                "PASS 48 moving click traces, overlapping presses, ground contact and distant tap recovery."+Environment.NewLine+
                "PASS ear geometry in 24 double-click traces, facial expressions, impact and bubble feedback, slow pointer traces, 120 tap-tail cases and bidirectional chained rolls in 8 headings."+Environment.NewLine+string.Format(CultureInfo.InvariantCulture,
                "PASS synthetic input at 30/60/120 Hz. At 60 Hz: 5 px first frame {0:F2} px, 1200 px to within 60 px {1:F0} ms. Reversal, 20 alternating taps at 10 Hz, middle tap, wheel, 8 tugs, dodge, jump, dizzy lock and recovery.",first,catchMs);
        }
    }
}

