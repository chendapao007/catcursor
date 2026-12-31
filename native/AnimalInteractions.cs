using System;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        public string CallLabel {
            get {
                return breed.Kind==AnimalKind.Dog?"汪一声":breed.Kind==AnimalKind.Hamster?"吱一声":
                    breed.Kind==AnimalKind.Rabbit?"跺脚":"喵一声";
            }
        }

        public string SignatureLabel {
            get {
                return breed.Kind==AnimalKind.Dog?"摇尾转圈":breed.Kind==AnimalKind.Hamster?"双爪洗脸":"开心跳";
            }
        }

        public string CallWord {
            get {
                return breed.Kind==AnimalKind.Dog?(breed.Key=="pug"?"ARF!":"WOOF!"):
                    breed.Kind==AnimalKind.Hamster?"SQUEAK!":"THUMP!";
            }
        }

        public void RequestAnimalAction(string action)
        {
            if(breed.Kind==AnimalKind.Cat || Stunned || Pulling || iconDrag) return;
            InterruptLife();
            CancelWindowPerchImmediate();
            returning=tailReturn=rolling=dodging=0;
            ClearFeedback();
            ClearMomentum();
            daily=action;
            Enter(Activity.Daily);
        }

        // Local forward is +Z. Grip targets are converted to the sector
        // frame once, then use the same turn/entry interpolation as other pets.
        readonly Joint[] animalGrip=new Joint[EarStart+2];
        Joint BuildAnimalGrip()
        {
            return AnimalHold(sector,effort,beat,animalGrip,false,0);
        }

        Joint AnimalHold(int sector,double effort,double beat,Joint[] dest,bool carrying,double speed)
        {
            bool small=breed.Kind==AnimalKind.Hamster, rabbit=breed.Kind==AnimalKind.Rabbit;
            double angle=carrying?CarryYaw(sector):GripYaw(sector);
            float pull=(float)effort, cycle=AnimalPulse(beat*2);
            float strain=pull*(.75f+.25f*cycle);
            Joint contact=AnimalContact();
            contact.Z-=small?3:6;
            contact.Y+=small?6:9;
            float diagonal=(float)Math.Sin(sector*Math.PI/4);
            contact.Y+=diagonal*(small?4:7);
            float depth=breed.BodyLength*14;
            float width=small?5.1f:rabbit?7:7.8f;
            float level=6+21*breed.LegHeight;
            Joint hips=new Joint(0,level+(rabbit?2:0)-strain*4,-depth-strain*3);
            Joint chest=new Joint(0,level-2+diagonal*4-strain*4,depth+4-strain*2);
            if(carrying) {
                float lift=sector==6?1:sector==5 || sector==7?.42f:0;
                float down=sector==2?1:sector==1 || sector==3?.45f:0;
                float bounce=(rabbit?5:small?1.5f:2.5f)*(1+AnimalPulse(beat*(rabbit?1:2)))*pull;
                hips.Y+=bounce;
                chest.Y+=bounce*.6f+lift*(small?12:18)-down*4;
                chest.Z-=lift*depth*.65f;
                contact.Y=level+4+lift*(small?36:48)-down*(level-2);
                contact.Z=chest.Z+(small?19:22+breed.Snout*.55f)-lift*14;
                width+=lift*3;
                diagonal=lift-down;
            }
            dest[0]=hips;
            dest[1]=(hips+chest)*.5f+new Joint(0,2+strain*2,0);
            dest[2]=chest;
            dest[4]=chest+new Joint(0,(small?11:rabbit?17:15)+strain*2,small?4:7);
            dest[3]=Joint.Mix(chest,dest[4],.44f);
            double pitch=diagonal*.15-.18*strain;
            float c=(float)Math.Cos(pitch)*.8f,s=(float)Math.Sin(pitch)*.8f;
            dest[5]=new Joint(.8f,0,0);
            dest[6]=new Joint(0,c,-s);
            dest[7]=new Joint(0,s,c);
            for(int n=0;n<4;n++) {
                int k=8+5*n;
                float sign=n%2==0?1:-1;
                bool front=n<2;
                Joint foot=AnimalStand(n);
                if(front) foot=contact+new Joint(width*sign,0,0);
                else {
                    float step=AnimalPulse(beat+(n==2 || (carrying && rabbit)?0:.5));
                    if(carrying) {
                        foot.Z+=(float)((5+speed*4)*pull*AnimalPulse(beat+.25+(n==2 || rabbit?0:.5)));
                        foot.Y+=Math.Max(0,step)*pull*(rabbit?7:3);
                    }
                    foot.X+=sign*(rabbit?3:1.5f);
                    foot.Z+=(small?2:5)*step*pull;
                    foot.Y+=Math.Max(0,step)*pull*(small?2:4);
                }
                Joint hip=(front?chest:hips)+new Joint(sign*(small?6:8),-3,0);
                Joint ankle=foot+new Joint(0,front?-1:1,front?-2:-3);
                dest[k]=hip;
                dest[k+1]=(hip+ankle)*.5f+new Joint(sign*2,front?-3:2,front?-3:6);
                dest[k+2]=ankle;
                dest[k+3]=foot;
                dest[k+4]=new Joint(sign*.08f,front?.32f:0,1).Unit;
            }
            for(int n=0;n<2;n++)
                dest[EarStart+n]=new Joint((rabbit?.38f:0)+strain*(rabbit?.58f:.26f),.08f+pull*.14f,0);
            for(int k=0;k<=12;k++) dest[TailBase+k]=hips+new Joint(0,4+2*k,-10-3*k);
            for(int i=0;i<EarStart;i++) dest[i]=Twist(dest[i],angle);
            return Twist(contact,angle);
        }

        void AnimalDizzy(double u,double startYaw)
        {
            float spin=(float)Smooth(u/.32);
            float down=(float)(Smooth((u-.17)/.20)*Smooth((1-u)/.22));
            float wobble=AnimalPulse(u*5)*down;
            FoldAnimal(down,0,wobble);
            float amplitude=breed.Kind==AnimalKind.Hamster?3:5;
            J[4]+=new Joint(amplitude*wobble,down*2,0);
            J[3].X+=amplitude*wobble*.5f;
            for(int n=0;n<2;n++) J[EarStart+n].Y+=wobble*(n==0?.3f:-.3f);
            double turn=startYaw+Math.PI*2*spin;
            AnchorAnimalTail();
            for(int k=0;k<EarStart;k++) J[k]=Twist(J[k],turn);
            Dizzy=Stars=(float)(Smooth(u/.14)*Smooth((1-u)/.18));
            Attention=0;
            Open=1;
        }

        // Idle actions use the same joint space as the animal gait, so
        // the long back, muzzle and hind-foot lengths survive entry/exit.
        void AnimalDaily(string name,double u)
        {
            float w=(float)(Smooth(u/.22)*Smooth((1-u)/.22));
            float beat=AnimalPulse(3*u);
            bool small=breed.Kind==AnimalKind.Hamster;
            bool rabbit=breed.Kind==AnimalKind.Rabbit;
            if(name.StartsWith("rub",StringComparison.Ordinal)) { AnimalRub(name,u); Attention=0; return; }
            if(name=="purr360") { AnimalSignature(u); return; }
            if(name=="wash" || name=="stretch") { AnimalGroom(name,u); return; }
            if(name=="sleepSide" || name=="sleepBack" || name=="lieDown" || name=="wake") {
                AnimalRestPose(name,u); return;
            }
            if(name=="chase") {
                double circle=Smooth(u);
                yaw=heading=Math.PI*4*circle;
                Pose(clock/4,circle*(small?12:7),yaw,w,.42f);
                for(int k=5;k<=7;k++) J[k]=Twist(J[k],.7*w);
                J[4].X+=w*3*(float)Math.Cos(yaw);
                J[4].Z-=w*3*(float)Math.Sin(yaw);
                Attention=0;
                return;
            }
            if(name=="hunt" || name=="pounce") {
                bool jumping=name=="pounce";
                float load=jumping?(float)(Smooth(u/.2)*Smooth((.51-u)/.18)):w;
                float air=jumping?(float)Math.Sin(Math.PI*Bound((u-.39)/.35,0,1)):0;
                float landing=jumping?(float)(Smooth((u-.67)/.08)*Smooth((1-u)/.25)):0;
                float shift=air*(rabbit?12:small?4:9);
                FoldAnimal((load+landing)*.69f,0,0);
                for(int k=0;k<TailBase;k++) {
                    if(AnimalAxis(k)) continue;
                    bool back=k==0 || k>=18;
                    J[k].X+=back?load*beat*2:0;
                    J[k].Y+=air*(rabbit?16:small?8:12);
                    J[k].Z+=shift+(k>=8 && k<18?air*6:0);
                }
                J[4].Y+=load*4;
                for(int k=5;k<8;k++) J[k]=Twist(J[k],beat*load*.32);
                AnchorAnimalTail();
                Attention=0;
                return;
            }
            AnimalSeat(u);
            if(name=="sit") return;
            if(name=="meow" || name=="talk") {
                float call=(float)(Smooth(u/.12)*Smooth((1-u)/.32));
                AnimalCall(J,call,u*ActionSeconds(name),ref Expression);
                LifeFx=new Joint(0,0,call);
                BubbleFrame=(int)(elapsed*7)%3;
            } else if(name=="yawn") {
                float rise=(float)(Math.Sin(Math.PI*u)*w);
                J[4].Y+=(small?3:5)*rise;
                J[3].Y+=2*rise;
                float c=(float)Math.Cos(.44*rise),s=(float)Math.Sin(.44*rise);
                Joint up=J[6],front=J[7];
                J[6]=up*c-front*s; J[7]=front*c+up*s;
                Open=1-rise;
                Expression=new Joint(rise,rise,0);
            } else if(name=="tilt" || name=="loading") {
                float swing=name=="loading"?AnimalPulse(u)*.28f:w*AnimalPulse(u*1.5)*.48f;
                float c=(float)Math.Cos(swing),s=(float)Math.Sin(swing);
                Joint right=J[5],up=J[6];
                J[5]=right*c+up*s; J[6]=up*c-right*s;
                J[4].X-=swing*7;
                J[EarStart].Y-=swing*.45f;
                J[EarStart+1].Y+=swing*.45f;
            } else if(name=="knead") {
                for(int n=0;n<2;n++) {
                    int k=8+n*5;
                    float pad=w*(1+AnimalPulse(u*(small?6:4)+n*.5))*.5f;
                    Joint lift=new Joint(0,pad*(small?4:7),pad*3);
                    J[k+1]+=lift*.5f; J[k+2]+=lift; J[k+3]+=lift;
                }
                J[4].Y+=beat*w;
            } else if(name=="loaf" || name=="dream" || name=="belly") {
                FoldAnimal(w,beat*w,0);
                if(name=="loaf") {
                    for(int k=8;k<=13;k+=5) {
                        Joint slide=new Joint(0,2,-(small?9:16))*w;
                        J[k+1]+=slide*.5f; J[k+2]+=slide; J[k+3]+=slide;
                    }
                    Open=1-.76f*w;
                } else if(name=="belly") {
                    TurnAnimalOver((rabbit?-1.4:-2.7)*w,w);
                    LifeFx=new Joint(w,0,0);
                } else if(name=="dream") {
                    Open=1-w;
                    LifeFx=new Joint(0,w,0);
                    J[EarStart].X+=.29f*beat*w;
                    J[11].Y+=w*Math.Max(0,beat)*3;
                }
                AnchorAnimalTail();
            }
            Attention=0;
        }

        void AnimalSignature(double u)
        {
            if(breed.Kind==AnimalKind.Hamster) { AnimalGroom("wash",u); return; }
            float envelope=(float)(Smooth(u/.15)*Smooth((1-u)/.15));
            if(breed.Kind==AnimalKind.Dog) {
                bool golden=breed.Key=="golden", pug=breed.Key=="pug", longBody=breed.Key=="dachshund";
                double start=golden?.24:pug?.15:.10;
                double spin=Smooth((u-start)/(.89-start));
                yaw=heading=Math.PI*2*spin*(longBody?-1:1);
                float gait=(float)(Smooth(spin/.08)*Smooth((1-spin)/.08));
                Pose(clock/4,spin*(pug?6:longBody?5:4),yaw,gait,0);
                float nod=2*envelope;
                if(golden) {
                    // A play bow precedes the turn. The toes stay planted.
                    float bow=(float)(Smooth(u/.11)*Smooth((.30-u)/.11));
                    J[1].Y-=4*bow;
                    J[2].Y-=10*bow;
                    for(int k=8;k<=13;k+=5) { J[k].Y-=10*bow; J[k+1].Y-=6*bow; }
                    nod-=12*bow;
                } else if(longBody) {
                    nod-=envelope*(8+2*AnimalPulse(6*u));
                    J[4]+=Twist(new Joint(0,0,4*envelope),yaw);
                    for(int k=5;k<=7;k++) J[k]=Twist(J[k],-.42*envelope);
                } else if(pug) {
                    float sway=.32f*AnimalPulse(4*u)*envelope;
                    Joint right=J[5],up=J[6];
                    float c=(float)Math.Cos(sway),s=(float)Math.Sin(sway);
                    J[5]=right*c+up*s; J[6]=up*c-right*s;
                    nod+=3*envelope*AnimalPulse(4*u);
                } else {
                    float spring=(float)(Smooth((u-.7)/.12)*Smooth((1-u)/.16));
                    for(int k=0;k<TailBase;k++) if(!AnimalAxis(k))
                        J[k].Y+=spring*(k>=8 && k<18?12:7);
                    AnchorAnimalTail();
                }
                J[4].Y+=nod;
                J[3]=Joint.Mix(J[2],J[4],.42f);
                for(int i=0;i<2;i++) J[EarStart+i].Y+=.15f*envelope;
            } else {
                // Two bounds separated by a short crouch. Front paws land first.
                double t=u<.5?u*2:u*2-1;
                double a=Bound((t-.18)/.62,0,1);
                float air=(float)(4*a*(1-a));
                float crouch=(float)(Smooth(t/.13)*Smooth((.28-t)/.15)+
                    Smooth((t-.73)/.11)*Smooth((1-t)/.16));
                float rise=(u<.5?15:21)*air;
                for(int k=0;k<TailBase;k++) {
                    if(AnimalAxis(k)) continue;
                    bool foot=k>=8 && (k-8)%5>=2;
                    float tuck=foot?(k<18?4:7)*air:0;
                    if(foot && k>=18) tuck+=3*(float)(Smooth((t-.62)/.15)*Smooth((.90-t)/.10));
                    J[k].Y+=rise+tuck-(foot?0:4*crouch);
                    J[k].X+=air*(u<.5?5:-5);
                }
                J[4].Y-=air*4;
                for(int i=0;i<2;i++) J[EarStart+i].X+=air*.85f+.25f*crouch;
                AnchorAnimalTail();
            }
            LifeFx=new Joint(envelope,0,0);
            Attention=0;
        }

        // Applies to both the live double-click and the scripted greeting.
        void AnimalCall(Joint[] p,float amount,double seconds,ref Joint face)
        {
            bool rabbit=breed.Kind==AnimalKind.Rabbit, small=breed.Kind==AnimalKind.Hamster;
            float pulse=amount*(float)Math.Exp(-Math.Max(0,seconds-.16)*5);
            if(rabbit) {
                float lift=amount*(float)Math.Pow(Math.Sin(Math.PI*Bound(seconds/.22,0,1)),2);
                p[0].Y+=2*lift;
                p[24].Y+=6*lift; p[25].Y+=11*lift; p[26].Y+=11*lift;
                p[EarStart].X+=.34f*lift;
                p[EarStart+1].X+=.26f*lift;
            } else {
                float jump=pulse*(small?3:6);
                p[2].Y+=jump*.3f;
                p[3].Y+=jump*.65f;
                p[4].Y+=jump;
                p[4]+=p[7]*(pulse*(small?2:4));
                face.Y=Math.Max(face.Y,amount*(small?.55f:1));
                for(int n=0;n<2;n++) p[EarStart+n].X+=pulse*(small?-.16f:.36f);
            }
        }
    }
}
