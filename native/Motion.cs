using System;
using System.IO;

namespace CatCursorLite
{
    struct Joint
    {
        public float X, Y, Z;
        public Joint(float x,float y,float z) { X=x; Y=y; Z=z; }
        public static Joint operator +(Joint a,Joint b) { return new Joint(a.X+b.X,a.Y+b.Y,a.Z+b.Z); }
        public static Joint operator -(Joint a,Joint b) { return new Joint(a.X-b.X,a.Y-b.Y,a.Z-b.Z); }
        public static Joint operator *(Joint a,float k) { return new Joint(a.X*k,a.Y*k,a.Z*k); }
        public static Joint Cross(Joint a,Joint b)
        {
            return new Joint(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        }
        public static Joint Mix(Joint a,Joint b,float t) { return a+(b-a)*t; }
        public static Joint Curve(Joint a,Joint b,Joint c,float t) { return Mix(Mix(a,b,t),Mix(b,c,t),t); }
        public float Length { get { return (float)Math.Sqrt(X*X+Y*Y+Z*Z); } }
        public Joint Unit { get { return this*(1f/Math.Max(.0001f,Length)); } }
    }

    // Motion channels are model-space controls. Pose blending, yaw, projection,
    // skinning and visibility are evaluated each frame without a browser.
    sealed partial class Motion
    {
        const int Frames=48, Count=31;
        readonly Joint[] keys, tails;
        // The last two channels carry local ear pitch and splay, in radians.
        public const int EarStart=41;
        public readonly Joint[] J=new Joint[EarStart+2];
        public float Open=1, Run;
        double phase,clock,speed,yaw,moveWeight,runWeight;
        double heading,gaitSpeed,cadence,stationary,strideForwardDot=1;
        bool verticalConstrained;
        readonly Joint[] smoothTailDir=new Joint[12];
        bool hasSmoothTail;
        double smoothTailYaw;
        public double X,Y;
        public bool Resting { get { return speed<1 && moveWeight<.02 && pivotWeight<.02 && !Busy && Math.Abs(AngleDelta(heading,yaw))<.02; } }

        public Motion(int? seed=null)
        {
            random=seed.HasValue?new Random(seed.Value):new Random();
            keys=new Joint[Frames*Count*3];
            tails=new Joint[Frames*3*24*12];
            actions=new Joint[Tug+16][];
            voice=new Joint[21*VoiceChannels];
            clips=new System.Collections.Generic.Dictionary<string,int>();
            using (var b=new BinaryReader(typeof(Motion).Assembly.GetManifestResourceStream("motion"))) {
                for(int i=0;i<keys.Length;i++) keys[i]=new Joint(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
                for(int i=0;i<tails.Length;i++) tails[i]=new Joint(b.ReadInt16()/4095f,b.ReadInt16()/4095f,b.ReadInt16()/4095f);
                for(int i=0;i<actions.Length;i++) actions[i]=ReadClip(b);
                for(int i=0;i<voice.Length;i++) voice[i]=new Joint(b.ReadSingle(),b.ReadSingle(),b.ReadSingle());
                ReadLife(b);
            }
        }

        // Lightweight peer sharing immutable baked motion tables (zero duplicate memory for handoff animations).
        internal Motion(Motion shared)
        {
            random=new Random(17);
            keys=shared.keys;
            tails=shared.tails;
            actions=shared.actions;
            voice=shared.voice;
            clips=shared.clips;
            lengths=shared.lengths;
        }

        Joint Sample(int clip,int joint,double u)
        {
            double frac=u-Math.Floor(u);
            if(frac>=1 || frac<0) frac=0;
            double frame=frac*Frames;
            int n=(int)frame;
            if(n>=Frames) n=0;
            int start=clip*Count*Frames+joint;
            return Joint.Mix(keys[start+n*Count],keys[start+((n+1)%Frames)*Count],(float)(frame-n));
        }

        Joint Tail(int clip,int joint,double u,double yaw)
        {
            double frac=u-Math.Floor(u);
            if(frac>=1 || frac<0) frac=0;
            double f=frac*Frames;
            int fn=(int)f;
            if(fn>=Frames) fn=0;
            int a=(int)yaw,b=(a+1)%24;
            int i=(clip*Frames+fn)*288+joint;
            int k=(clip*Frames+(fn+1)%Frames)*288+joint;
            float t=(float)(yaw-a);
            return Joint.Mix(Joint.Mix(tails[i+a*12],tails[i+b*12],t),
                             Joint.Mix(tails[k+a*12],tails[k+b*12],t),(float)(f-fn));
        }

        public void Pose(double rest,double stride,double angle,float walking,float running)
        {
            float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
            animalStep=stride; animalRest=rest; animalMove=walking;
            Run=running;
            Expression=new Joint();
            Attention=1;
            if(breed.Kind!=AnimalKind.Cat) AnimalLocomotion(rest,stride,walking,running);
            else {
                for(int i=0;i<Count;i++) {
                    Joint v=Sample(0,i,rest);
                    if(walking>0) v=Joint.Mix(v,Joint.Mix(Sample(1,i,stride),Sample(2,i,stride),running),walking);
                    J[i>28?i+12:i]=v;
                }
                double view=angle/(2*Math.PI);
                view=(view-Math.Floor(view))*24;
                if(view>=24) view=0;
                for(int i=0;i<12;i++) {
                    Joint v=Tail(0,i,rest,view);
                    if(walking>0) v=Joint.Mix(v,Joint.Mix(Tail(1,i,stride,view),Tail(2,i,stride,view),running),walking);
                    J[29+i]=J[28+i]+v.Unit*(52f/12);
                }
            }
            for(int i=0;i<EarStart;i++) {
                Joint v=J[i];
                J[i]=new Joint(v.X*c+v.Z*s,v.Y,v.Z*c-v.X*s);
            }

            double blink=rest*4%4.7;
            Open=(float)Math.Min(1,Math.Abs(blink-3.6)/.098);
        }

        public void Clip(int kind,double u,double angle)
        {
            Pose(u,u,angle,kind==0?0:1,kind==2?1:0);
            Open=1;
        }

        static double Smooth(double x) { x=Math.Min(1,Math.Max(0,x)); return x*x*(3-2*x); }

        // Keep the last approach vector at rest. Recomputing it from the
        // clamped body every frame makes the pet orbit the pointer at edges.
        double pointerX,pointerY,offsetX,offsetY;
        bool tracking,hasFacing;
        static double Length(double x,double y) { return Math.Sqrt(x*x+y*y); }
        static double Bearing(double x,double y)
        {
            // Up-screen the head occupies part of the gap. Preserve the
            // screen diagonal there; down-screen aim along the paw plane.
            return Math.Atan2(x,y<0?y:y/CameraSin);
        }

        public void Follow(double tx,double ty,double dt,double scale,System.Drawing.Rectangle area)
        {
            double mx=(tx-pointerX)/scale,my=(ty-pointerY)/scale;
            UpdateMomentum(mx,my,dt);
            if(!tracking || mx!=0 || my!=0) {
                // Advance the gap by the pointer's actual displacement. Using
                // the lagging body here fed the old offset back into every turn.
                double previous=Length(offsetX,offsetY),travel=Length(mx,my);
                double inward=-(mx*offsetX+my*offsetY)/Math.Max(.001,previous*travel);
                // Affectionate pettable cats welcome an approaching hand instead of backing away;
                // aloof cats keep their crisp personal-space retreat stride.
                double advance=CanPet && previous<120
                    ?.84+.16*Smooth((inward-.15)/.45)
                    :.84-.34*Smooth(inward);
                double dx=tracking?offsetX+advance*mx:(tx-X)/scale;
                double dy=tracking?offsetY+advance*my:(ty-Y)/scale;
                double len=Length(dx,dy);
                if(len<.01) { dx=0; dy=1; len=1; }
                double reach=dy<0?56+34*dy*dy/(len*len):len/Length(dx/56,dy/24);
                double radius=Math.Min(reach,len);
                if(tracking && radius>previous) {
                    // Re-establish paw clearance after crossing the pointer.
                    // In an upward turn the forehead and ears are in the
                    // path of the cursor. Open that gap before the head
                    // reaches it, without pushing away an incoming pointer.
                    double rising=Smooth(-dy/32)*Smooth(-my/Math.Max(.001,travel));
                    double growth=(reach-previous)*(1+3*rising)/150+.48*Smooth((36-previous)/18);
                    radius=Math.Min(radius,previous+travel*growth);
                }
                offsetX=dx*radius/len;
                offsetY=dy*radius/len;
                if(!hasFacing) {
                    heading=Bearing(dx,dy);
                    if(rolling<=0) yaw=heading;
                    hasFacing=true;
                }
                pointerX=tx; pointerY=ty;
                tracking=true;
            }
            double gx = tx + (slideX - offsetX) * scale;
            double gy = ty + (slideY - offsetY) * scale;
            AdjustControlGoal(ref gx, ref gy, tx, ty, dt, scale, area);
            Go(gx, gy, dt, scale, area);
            if(brace>0) BracePose();
        }

        void Go(double gx,double gy,double dt,double scale,System.Drawing.Rectangle area)
        {
            clock+=dt;
            double minY=area.Top+92*scale, maxY=area.Bottom-22*scale;
            gx=Math.Max(area.Left+40*scale,Math.Min(area.Right-40*scale,gx));
            gy=Math.Max(minY,Math.Min(maxY,gy));
            verticalConstrained=(gy<=minY+.5 && pointerY<Y-24*scale) ||
                (gy>=maxY-.5 && pointerY>Y+20*scale) ||
                (sliderDragging && Math.Abs(pointerY-Y)>28*scale);
            double dx=(gx-X)/scale,dy=(gy-Y)/scale;
            double len=Length(dx,dy);
            double fraction=1-Math.Exp(-dt/(.028-.009*arcBoost));
            double step=Math.Min(len*fraction,Math.Max(2200+4800*arcBoost,len*13)*dt);
            // The first pointer delta after a dodge restores normal paw
            // clearance. Walk off that extra distance instead of treating
            // it as a sudden cursor jump. A real sweep still starts a chase.
            if(rejoining) {
                double moved=Length(pointerX-dodgePointer.X,pointerY-dodgePointer.Y)/scale;
                double chase=arcHold>0?1:Smooth((moved-6)/54);
                double walk=Math.Min(100,speed+900*dt)*dt;
                walk=Math.Min(walk,len*(1-Math.Exp(-dt/.085)));
                if(step>walk) step=walk+(step-walk)*chase;
                // Let the seated pose unfold before taking a full stride.
                if(returning>0) step*=.04+.96*Smooth(1-returning/.105);
                else if(chase>=1 || (len<.3 && (moved>0 || speed>.1))) rejoining=false;
            }
            // Plant and turn before accelerating into a reversal. A straight
            // chase and an escape keep their original position response.
            if(tracking && dodging<=0 && rolling<=0) {
                double error=Math.Abs(AngleDelta(Bearing(pointerX-X,pointerY-Y),yaw));
                if(error>.55) {
                    double brake=(1-arcBoost)*(1-Smooth((1.9-error)/1.35));
                    step=Math.Min(step,32*dt+step*(1-brake));
                }
            }
            if(len<.03) step=len;
            double sx=len>0?dx*step/len:0,sy=len>0?dy*step/len:0;
            X+=sx*scale; Y+=sy*scale;
            AnimateStride(sx,sy,dt);
        }

        void ResetStride()
        {
            rejoining=false;
            verticalConstrained=false;
            speed=moveWeight=runWeight=gaitSpeed=cadence=stationary=0;
            strideForwardDot=1;
            yawRate=spineBend=pivotWeight=0;
            heading=yaw;
        }

        // Capture the final world-space tail bone directions from J[28..40] so transitioning
        // between any action/idle/dodge/sit clip and live locomotion never pops the tail.
        void SyncSmoothTail()
        {
            for(int i=0;i<12;i++) {
                Joint d=J[29+i]-J[28+i];
                if(d.Length>.001f) smoothTailDir[i]=d.Unit;
                else if(!hasSmoothTail) smoothTailDir[i]=new Joint(0,0,-1);
            }
            smoothTailYaw=yaw;
            hasSmoothTail=true;
        }

        // Spherical linear rotation between two unit bone directions, keeping exact bone length
        // and preventing near-antipodal collapse when the baked pose flips across front-view yaw
        // or between walk (low right tail) and run (upright tail).
        static Joint SlerpDirection(Joint from,Joint to,double t,double maxRad)
        {
            double dot=Math.Max(-1.0,Math.Min(1.0,Dot(from,to)));
            double theta=Math.Acos(dot);
            if(theta<1e-4) return to;
            double step=Math.Min(theta*t,maxRad);
            if(step>=theta-1e-4) return to;
            if(theta>2.95) {
                // Near-antipodal flip: arc cleanly upward/sideways instead of collapsing through zero.
                Joint axis=Joint.Cross(from,new Joint(0,1,0));
                if(axis.Length<.05f) axis=Joint.Cross(from,new Joint(1,0,0));
                axis=axis.Unit;
                return RotateAround(from,axis,(float)Math.Cos(step),(float)Math.Sin(step)).Unit;
            }
            double sinT=Math.Sin(theta);
            float w0=(float)(Math.Sin(theta-step)/sinT);
            float w1=(float)(Math.Sin(step)/sinT);
            return (from*w0+to*w1).Unit;
        }

        // Direction-preserving tail transition between two 13-joint tail chains (TailBase..TailTip).
        // Linear point interpolation collapses opposing tail poses into a stub or slices through the torso;
        // blending segment directions on the unit sphere preserves exact bone lengths across Roll/Sit/Lie blends.
        static void BlendTailSegmentChain(Joint[] dest,Joint[] from,Joint[] to,float w)
        {
            Joint prevFrom=from[TailBase], prevTo=to[TailBase];
            dest[TailBase]=Joint.Mix(prevFrom,prevTo,w);
            for(int k=TailBase+1;k<=TailTip;k++) {
                Joint curFrom=from[k], curTo=to[k];
                Joint dFrom=curFrom-prevFrom, dTo=curTo-prevTo;
                prevFrom=curFrom; prevTo=curTo;
                float lenFrom=dFrom.Length, lenTo=dTo.Length;
                float segLen=lenFrom+(lenTo-lenFrom)*w;
                if(segLen<.001f) { dest[k]=dest[k-1]; continue; }
                Joint uFrom=lenFrom>.001f?dFrom*(1f/lenFrom):new Joint(0,0,-1);
                Joint uTo=lenTo>.001f?dTo*(1f/lenTo):uFrom;
                Joint dir=SlerpDirection(uFrom,uTo,w,Math.PI);
                dest[k]=dest[k-1]+dir*segLen;
            }
        }

        void SmoothStrideTail(double dt)
        {
            if(!hasSmoothTail) { SyncSmoothTail(); return; }
            // Carry previous tail directions partially with body yaw so rapid turns stay behind
            // the pelvis while filtering out steep view-angle/gait cliffs in the baked table.
            double dYaw=AngleDelta(yaw,smoothTailYaw);
            double carry=dYaw*.55;
            float cc=(float)Math.Cos(carry),cs=(float)Math.Sin(carry);
            double alpha=1-Math.Exp(-dt/.082);
            double maxRad=(4.6+2.2*runWeight)*dt;
            Joint fwdAxis=new Joint((float)Math.Sin(yaw),0f,(float)Math.Cos(yaw));
            for(int i=0;i<12;i++) {
                Joint raw=J[29+i]-J[28+i];
                Joint target=raw.Length>.001f?raw.Unit:smoothTailDir[i];
                Joint prev=Rotate(smoothTailDir[i],cc,cs).Unit;
                // Safety guard: if an upstream clip ever leaves a proximal tail segment pointing
                // forward into the torso while the target points outside/back, snap cleanly to target
                // so the tail never clips through the back and looks detached from the rump.
                if(i<4 && Dot(prev,fwdAxis)>.45 && Dot(target,fwdAxis)<.25) {
                    smoothTailDir[i]=target;
                } else {
                    // Tip follows base slightly softer for organic feline whip without single-frame snaps.
                    double segAlpha=alpha*(1.0-.16*(i/11.0));
                    double segCap=maxRad*(1.0-.12*(i/11.0));
                    smoothTailDir[i]=SlerpDirection(prev,target,segAlpha,segCap);
                }
                J[29+i]=J[28+i]+smoothTailDir[i]*(52f/12);
            }
            smoothTailYaw=yaw;
        }

        void AnimateStride(double sx,double sy,double dt)
        {
            double step=Length(sx,sy);
            speed=step/dt;
            stationary=step<.001?stationary+dt:0;
            double moveZ=sy/CameraSin;
            // Keep aiming at the actual hotspot when a stroke ends or the
            // sprite is constrained by a monitor edge. Only dodge faces away.
            double px=pointerX-X,py=pointerY-Y;
            if(dodging>0) {
                if(step>.001) heading=Math.Atan2(sx,moveZ);
            } else if(!Living && tracking && Length(px,py)>4) {
                double cursorHeading=Bearing(px,py);
                // When vertically pinned below the browser top bar or a horizontal slider
                // while running briskly left/right, align heading toward the horizontal travel
                // direction so the cat turns cleanly left/right instead of facing straight up
                // and translating sideways.
                if(verticalConstrained && speed>36 && Math.Abs(sx)>Math.Abs(sy)*1.35 && sx*px>=-8*step) {
                    double moveHeading=Math.Atan2(sx,moveZ);
                    double align=Smooth((speed-36)/85)*.82;
                    heading=cursorHeading+AngleDelta(moveHeading,cursorHeading)*align;
                } else {
                    heading=cursorHeading;
                }
            }
            Steer(dt);

            double travel=Length(sx,moveZ);
            double fwdDot=travel>1e-5?(sx*Math.Sin(yaw)+moveZ*Math.Cos(yaw))/travel:1.0;
            if(travel>1e-5) strideForwardDot=fwdDot;

            // Filter the gait independently of the pivot and position.
            double tau=stationary>.09?.035:.095;
            gaitSpeed+=(Math.Min(260,speed)-gaitSpeed)*(1-Math.Exp(-dt/tau));
            double walk=Smooth((gaitSpeed-2)/24);
            moveWeight+=(walk-moveWeight)*(1-Math.Exp(-dt/(gaitSpeed>45?.036:.105)));
            // Keep crisp alternating walk footsteps when stepping backward instead of a reverse gallop.
            double forwardRun=Smooth((fwdDot+.15)/.55);
            runWeight+=(Smooth((gaitSpeed-82)/75)*forwardRun-runWeight)*(1-Math.Exp(-dt/.065));
            double distance=breed.Kind==AnimalKind.Cat?40+60*runWeight:AnimalStride(runWeight);
            double rate=Math.Min(breed.Kind==AnimalKind.Hamster?8:5,travel/(dt*distance));
            // Reverse walk phase when backing away while facing the cursor so planted paws
            // push forward on the floor (zero moonwalk) and lifted paws step backward.
            double signedRate=rate*Math.Max(-1.0,Math.Min(1.0,fwdDot*1.35));
            double cadenceTau=signedRate*cadence<0?.02:.05;
            cadence+=(signedRate-cadence)*(1-Math.Exp(-dt/cadenceTau));
            phase+=dt*cadence;
            Pose(clock/4,phase,yaw,(float)(moveWeight*(1-pivotWeight)),(float)runWeight);
            TurnPose(sx,moveZ,dt);
            SmoothStrideTail(dt);
        }

        static double AngleDelta(double to,double from)
        {
            return Math.Atan2(Math.Sin(to-from),Math.Cos(to-from));
        }
    }
}
