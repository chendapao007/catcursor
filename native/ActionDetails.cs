using System;
using System.Drawing;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        const double GripTurnSeconds=.18;
        double effort,tension,turnLeft,turnFrom,gripYaw;
        Joint gripAnchor,turnAnchor;
        int looseLeg;
        readonly Joint[] previousGrip=new Joint[EarStart+2];

        double GripYaw(int direction)
        {
            if(breed.Kind!=AnimalKind.Cat) {
                double a=direction*Math.PI/4;
                return Math.Atan2(-Math.Cos(a),-Math.Sin(a)/CameraSin);
            }
            return direction==0?-Math.PI/2:direction==4?Math.PI/2:0;
        }

        void BeginGripTurn(int next)
        {
            // Snapshot the unfinished pivot before applying secondary motion.
            // Otherwise rapid reversals add another tuck on each frame.
            Array.Copy(previousGrip,outgoing,J.Length);
            outgoingExpression=Expression;
            turnAnchor=gripAnchor;
            turnFrom=gripYaw;
            turnLeft=GripTurnSeconds;
            looseLeg=((next-sector+8)%8<=4)?8:13;
        }

        Joint TugSample(int index)
        {
            return Joint.Mix(Channel(Tug+8+sector,index,beat%1),
                             Channel(Tug+sector,index,beat%1),(float)effort);
        }

        // Interpolate in the rotating body frame. Directly blending two
        // opposing side poses would collapse the spine halfway through.
        Joint TurnGrip(Joint from,Joint to,float t)
        {
            return Joint.Mix(Twist(from,gripYaw-turnFrom),Twist(to,gripYaw-GripYaw(sector)),t);
        }

        void Pull(Point p,double dt,double scale,int next,Rectangle bounds)
        {
            if(next<0) { lastGrip=p; return; }
            if(!Pulling) {
                grip=beat=effort=tension=turnLeft=returning=0;
                gripYaw=GripYaw(next);
                SoundTugStartEvents++;
            }
            sector=next;
            double dx=p.X-lastGrip.X,dy=p.Y-lastGrip.Y;
            if(edge==10 || edge==11) dy=0;
            if(edge==12 || edge==15) dx=0;
            double target=Smooth((Length(dx,dy)/(scale*dt)-35)/640);
            effort+=(target-effort)*(1-Math.Exp(-dt/(target>effort?.055:.15)));
            tension=Math.Max(effort,tension*Math.Exp(-dt/.24));
            beat+=dt*(.88+.24*MoodEnergy+.12*MoodExcitement)/(2*(.78-.37*effort));
            grip=Math.Min(1,grip+dt/.12);
            float w=(float)Smooth(grip);
            turnLeft=Math.Max(0,turnLeft-dt);
            double u=1-turnLeft/GripTurnSeconds;
            float turn=(float)Smooth((u-.055)/.90);
            double arc=Math.Sin(Math.PI*u);
            double oldYaw=gripYaw;
            bool animal=breed.Kind!=AnimalKind.Cat;
            double targetYaw=GripYaw(sector);
            gripYaw=turnFrom+(animal?AngleDelta(targetYaw,turnFrom):targetYaw-turnFrom)*turn;
            if(turnLeft>0 && Math.Abs(turnFrom-GripYaw(sector))<.1)
                gripYaw+=(looseLeg==8?1:-1)*.48*arc*arc;

            gripAnchor=animal?BuildAnimalGrip():(TugSample(43)+TugSample(44))*.5f;
            if(turnLeft>0) gripAnchor=TurnGrip(turnAnchor,gripAnchor,turn);
            double entry=w<1?AngleDelta(gripYaw,yaw):0;
            for(int k=0;k<J.Length;k++) {
                Joint v=animal?animalGrip[k]:TugSample(k);
                if(turnLeft>0) v=k<EarStart?TurnGrip(outgoing[k],v,turn):Joint.Mix(outgoing[k],v,turn);
                previousGrip[k]=v;
                if(w<1 && k<EarStart) {
                    J[k]=Twist(J[k],entry*w);
                    v=Twist(v,entry*(w-1));
                }
                J[k]=Joint.Mix(J[k],v,w);
            }
            if(turnLeft>0) {
                // Keep the supporting paw on its grip path. Lift and tuck
                // the other paw before pivoting, then reach out to re-grip.
                float lift=w*(float)(Smooth(u/.30)*(1-Smooth((u-.53)/.47)));
                Joint tuck=Twist(new Joint(looseLeg==8?3:-3,8,-8),gripYaw)*lift;
                J[looseLeg+1]+=tuck*.5f;
                J[looseLeg+2]+=tuck;
                J[looseLeg+3]+=tuck;
            }
            float pause=w*(float)(1-effort);
            float breath=(float)Math.Sin(clock*8);
            for(int k=2;k<=4;k++) J[k].Y+=pause*breath*1.2f;
            double earTime=clock%1.65;
            J[EarStart+(int)(clock/1.65)%2].Y+=pause*.29f*(float)Math.Pow(Math.Sin(Math.PI*Math.Min(1,earTime/.26)),2);
            BendTail(J,pause*(.42+.16*breath),0,dt,gripYaw-oldYaw);
            // Turn the muzzle toward the viewer enough for the effort
            // expression to remain visible even in the side grips.
            // Repeated pivots can wind gripYaw through several revolutions.
            // Use a periodic head offset so a full turn leaves no neck twist.
            double headTurn=animal?Math.Sin(gripYaw)*Math.PI*.5:gripYaw;
            for(int k=5;k<=7;k++) J[k]=Twist(J[k],-headTurn*w*(.22+.15*effort));
            Joint face=new Joint(.46f+.49f*(float)effort,.32f+.29f*(float)effort+.09f*pause*breath,0);
            Expression=Joint.Mix(Expression,turnLeft>0?Joint.Mix(outgoingExpression,face,turn):face,w);
            Open*=1-w*(animal?.55f:1);
            Attention*=1-w;
            Run*=1-w;
            double targetX=Bound(p.X-gripAnchor.X*scale,bounds.Left+40*scale,bounds.Right-40*scale);
            double targetY=Bound(p.Y-Project(gripAnchor)*scale,bounds.Top+92*scale,bounds.Bottom-22*scale);
            X+=(targetX-X)*w;
            Y+=(targetY-Y)*w;
            lastGrip=p;
            Hold(p,scale);
        }

        // Rebuild from unit tangents so the tip can lead or lag without
        // stretching a segment. A lateral bend also works with upright tails.
        void BendTail(Joint[] body,double curl,double sway,double dt=0,double pivot=0)
        {
            Joint last=body[TailBase];
            Joint side=Joint.Cross(new Joint(0,1,0),body[2]-body[0]).Unit;
            side.X+=.58f*Math.Abs(side.Z);
            side.Y=.34f*Math.Abs(side.Z);
            double limit=dt*15;
            float c=(float)Math.Cos(limit),s=(float)Math.Sin(limit);
            for(int k=TailBase+1;k<=TailTip;k++) {
                float t=(k-TailBase)/12f;
                Joint direction=(body[k]-last).Unit;
                last=body[k];
                direction=(Twist(direction,curl*t)+side*(float)(sway*t)).Unit;
                if(dt>0) {
                    // Vertical grip changes can put the old and new tangents
                    // almost opposite. Limit the angle, never the bone length.
                    int i=k-TailBase;
                    Joint from=Twist((priorTail[i]-priorTail[i-1]).Unit,pivot*.6);
                    float dot=(float)Dot(from,direction);
                    if(dot<c && from.Length>.99f) {
                        Joint across=direction-from*dot;
                        if(across.Length<.001f)
                            across=Joint.Cross(from,Math.Abs(from.X)<.9f?new Joint(1,0,0):new Joint(0,1,0));
                        direction=from*c+across.Unit*s;
                    }
                }
                body[k]=body[k-1]+direction*(52f/12);
            }
        }

        int streak;
        double lastTap,excited,wag;

        void ClearExcitement()
        {
            streak=0;
            excited=wag=0;
        }

        void CountTap(double now)
        {
            streak=now-lastTap<.32?Math.Min(streak+1,6):1;
            lastTap=now;
        }

        void UpdateExcitement(double now,double dt)
        {
            if(now-lastTap>=.8) streak=0;
            if(streak<3 && excited==0) return;
            double target=Math.Max(0,streak-2)*.25*(1-Smooth((now-lastTap-.23)/.57));
            excited+=(target-excited)*(1-Math.Exp(-dt/.075));
            if(target==0 && excited<.001) { excited=0; return; }
            wag+=dt*(7+13*excited);
        }

        void ExcitedPose()
        {
            if(excited==0) return;
            for(int i=EarStart;i<J.Length;i++) {
                displayed[i].X-=.30f*(float)excited;
                displayed[i].Y-=.10f*(float)excited;
            }
            BendTail(displayed,0,.52*excited*Math.Sin(wag));
        }

        double chaseTime,chaseVX,chaseVY,slowing,impulseTime,impulseDuration;
        double impulseX,impulseY,slideX,slideY,brace;
        bool recoil;

        void ClearMomentum()
        {
            chaseTime=chaseVX=chaseVY=slowing=impulseDuration=slideX=slideY=brace=0;
            recoil=false;
        }

        void Impulse(double x,double y,double distance,bool release)
        {
            double factor=distance/Math.Max(.001,Length(x,y));
            impulseX=x*factor;
            impulseY=y*factor;
            impulseDuration=release?.29:.245;
            impulseTime=0;
            recoil=release;
        }

        void BeginRecoil()
        {
            SoundTugEndEvents++;
            yaw=heading=gripYaw;
            float spring=breed.Kind==AnimalKind.Hamster?.68f:breed.Kind==AnimalKind.Rabbit?1.18f:breed.LegHeight;
            Impulse(-gripAnchor.X,-Project(gripAnchor)-26,(3+14*tension)*Smooth(grip)*spring,true);
        }

        void UpdateMomentum(double mx,double my,double dt)
        {
            double velocity=Length(mx,my)/dt;
            // Require a sustained chase. Ignore one-frame jumps, tight arcs,
            // approach after dodging, and movement to a pending tap.
            if(!recoil && (!tracking || rejoining || Living || Busy || arcHold>0)) {
                ClearMomentum();
                return;
            }
            if(velocity>100 && tracking && impulseDuration>0) ClearMomentum();
            if(!recoil && velocity>370 && speed>260) {
                double smooth=1-Math.Exp(-dt/.036);
                chaseVX+=(mx/dt-chaseVX)*smooth;
                chaseVY+=(my/dt-chaseVY)*smooth;
                chaseTime+=dt;
                slowing=0;
            } else if(chaseTime>=.05 && velocity>=105 && slowing+dt<.065) {
                // Allow a few decelerating samples between a run and rest.
                slowing+=dt;
            } else {
                double v=Length(chaseVX,chaseVY);
                if(chaseTime>=.05 && velocity<105 && v>350) {
                    double travel=Math.Min(Length(offsetX,offsetY)*.19,4+9*Smooth((v-350)/900));
                    Impulse(chaseVX,chaseVY,travel,false);
                }
                chaseVX=chaseVY=chaseTime=0;
            }
            if(impulseDuration<=0) return;
            impulseTime+=dt;
            double u=impulseTime/impulseDuration;
            if(u>=1) { ClearMomentum(); return; }
            double pulse=Smooth(u/.31)*(1-Smooth((u-.31)/.69));
            slideX=impulseX*pulse;
            slideY=impulseY*pulse;
            brace=pulse*Math.Min(1,Length(impulseX,impulseY)/10);
        }

        void BracePose()
        {
            float w=(float)brace;
            if(recoil && breed.Kind!=AnimalKind.Cat)
                for(int i=0;i<2;i++) J[EarStart+i].X-=w*(breed.Kind==AnimalKind.Rabbit?.62f:.32f);
            Joint shift=new Joint((float)impulseX,0,(float)(impulseY/CameraSin)).Unit;
            Joint dip=shift*(w*(recoil?2:3))-new Joint(0,5*w,0);
            for(int k=1;k<=4;k++) J[k]+=dip*(k==1?.45f:1);
            for(int n=0;n<4;n++) {
                int k=8+n*5;
                if(n<2) J[k]+=dip;
                Joint plant=Twist(breed.Kind==AnimalKind.Cat?keys[k+3]:AnimalStand(n),yaw)+shift*(n<2?7:3);
                Joint delta=(plant-J[k+3])*w;
                J[k+1]+=(delta+(n<2?dip:new Joint()))*.5f;
                J[k+2]+=delta;
                J[k+3]+=delta;
            }
            Run*=1-w;
        }
    }
}

