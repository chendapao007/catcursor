using System;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        readonly Joint[] animalStart=new Joint[EarStart+2];

        // Axes and paw directions rotate about the origin, positions about the spine.
        static bool AnimalAxis(int k)
        {
            return (k>=5 && k<=7) || (k>=8 && k<28 && (k-8)%5==4);
        }

        void FoldAnimal(float amount,float breath,float kick)
        {
            bool small=breed.Kind==AnimalKind.Hamster, rabbit=breed.Kind==AnimalKind.Rabbit;
            float length=breed.BodyLength*13;
            Joint pelvis=new Joint(0,breed.PelvisR-.5f,-length);
            Joint chest=new Joint(0,breed.ChestR+breath,length);
            Joint head=new Joint(0,breed.SkullY*.82f+1+breath*.4f,length+(small?6:rabbit?11:15));
            J[0]=Joint.Mix(J[0],pelvis,amount);
            J[1]=Joint.Mix(J[1],(pelvis+chest)*.5f+new Joint(0,1+breath,0),amount);
            J[2]=Joint.Mix(J[2],chest,amount);
            J[3]=Joint.Mix(J[3],Joint.Mix(chest,head,.45f),amount);
            J[4]=Joint.Mix(J[4],head,amount);
            for(int leg=0;leg<4;leg++) {
                int k=8+leg*5;
                bool front=leg<2;
                float sign=leg%2==0?1:-1;
                float width=small?7:front?11:14;
                Joint hip=(front?chest:pelvis)+new Joint(sign*width*.7f,-2,0);
                Joint foot=new Joint(sign*width,breed.PawR*.88f,
                    front?length+(small?13:rabbit?15:23):-length+(rabbit?13:6));
                foot.Y+=Math.Max(0,sign*kick)*(front?3:5);
                Joint ankle=foot+new Joint(0,1,front?-3:-5);
                Joint knee=(hip+ankle)*.5f+new Joint(sign*2,0,front?-5:6);
                J[k]=Joint.Mix(J[k],hip,amount);
                J[k+1]=Joint.Mix(J[k+1],knee,amount);
                J[k+2]=Joint.Mix(J[k+2],ankle,amount);
                J[k+3]=Joint.Mix(J[k+3],foot,amount);
                J[k+4]=Joint.Mix(J[k+4],new Joint(.1f*sign,0,1),amount).Unit;
            }
            for(int e=0;e<2;e++) J[EarStart+e].X=J[EarStart+e].X*(1-amount)+
                amount*(rabbit?1.23f:small?.32f:-.38f);
        }

        void TurnAnimalOver(double angle,float weight)
        {
            if(weight<=0) return;
            float c=(float)Math.Cos(angle),s=(float)Math.Sin(angle);
            Joint pivot=(J[0]+J[2])*.5f;
            float floor=float.MaxValue;
            for(int k=0;k<TailBase;k++) {
                bool axis=AnimalAxis(k);
                Joint v=axis?J[k]:J[k]-pivot;
                Joint rotated=new Joint(v.X*c-v.Y*s,v.X*s+v.Y*c,v.Z);
                J[k]=axis?rotated:rotated+pivot;
                if(axis) continue;
                float radius=k==0?breed.PelvisR:k==2?breed.ChestR:k==4?
                    (float)Math.Sqrt(Math.Pow(.8*breed.SkullX*s,2)+Math.Pow(.8*breed.SkullY*c,2)):
                    k<4?breed.NeckR:breed.PawR;
                floor=Math.Min(floor,J[k].Y-radius);
            }
            Joint shift=new Joint(-s*weight*5,-floor*weight,0);
            for(int k=0;k<TailBase;k++) if(!AnimalAxis(k)) J[k]+=shift;
        }

        void AnchorAnimalTail()
        {
            Joint shift=J[0]+new Joint(0,3,-10)-J[TailBase];
            for(int k=TailBase;k<=TailTip;k++) J[k]+=shift;
        }

        // All sleep variants start and end on the same prone pose.
        void AnimalRestPose(string name,double progress)
        {
            double u=Bound(progress,0,1);
            bool waking=name=="wake", lying=name=="lieDown";
            bool rabbit=breed.Kind==AnimalKind.Rabbit, small=breed.Kind==AnimalKind.Hamster;
            double t=waking?1-u:u;
            float down=lying || waking?(float)Smooth(t/.88):1;
            float dream=lying || waking?0:(float)(Smooth(u/.21)*Smooth((1-u)/.21));
            float breath=dream*AnimalPulse(u*(small?9:rabbit?6:4))*(small?.8f:1.2f);
            float twitch=dream*(float)Math.Pow(Math.Max(0,AnimalPulse(u*4-.12)),6);
            AnimalSeat(0);
            FoldAnimal(down,breath,twitch*AnimalPulse(u*13));
            double tilt=name=="sleepBack"?(small?-2.83:rabbit?-1.52:-2.65):(small?-1.32:rabbit?-.72:-1.18);
            if(dream>0) {
                float tuck=(float)(1-Math.Cos(tilt*dream))*.5f;
                for(int n=0;n<4;n++) {
                    int k=8+n*5;
                    Joint delta=new Joint(0,-tuck*(small?6:9),(n<2?-1:1)*tuck*(small?6:10));
                    J[k+1]+=delta*.4f; J[k+2]+=delta; J[k+3]+=delta;
                }
                J[EarStart].X+=.26f*twitch;
                J[EarStart+1].Y+=.18f*twitch;
                TurnAnimalOver(tilt*dream,dream);
            }
            if(waking) {
                float stretch=(float)(Smooth(u/.26)*Smooth((.8-u)/.42));
                J[4].Y+=stretch*(small?4:7);
                J[3].Y+=stretch*3;
                for(int k=8;k<=13;k+=5) {
                    Joint pull=new Joint(0,small?6:0,small?1:rabbit?5:9)*stretch;
                    J[k+2]+=pull; J[k+3]+=pull;
                }
            }
            AnchorAnimalTail();
            yaw=heading=down*(small?.68:rabbit?.88:1.02);
            for(int k=0;k<EarStart;k++) J[k]=Twist(J[k],yaw);
            Open=waking?(float)Smooth(u/.34):lying?(float)Smooth((.84-u)/.36):0;
            Attention=0;
            LifeFx=new Joint(0,dream,0);
        }

        void AnimalGroom(string name,double progress)
        {
            double u=Bound(progress,0,1);
            float w=(float)(Smooth(u/.22)*Smooth((1-u)/.22));
            bool small=breed.Kind==AnimalKind.Hamster;
            bool dog=breed.Kind==AnimalKind.Dog;
            AnimalSeat(u);
            if(name=="wash") {
                // Move the paws together up the cheeks, then sweep out to the sides.
                float stroke=AnimalPulse(u*(small?5:3));
                J[4].Y-=w*(3+stroke);
                for(int leg=0;leg<2;leg++) {
                    int k=8+leg*5;
                    float sign=leg==0?1:-1;
                    float lift=dog?(leg==0?w:0):w;
                    Joint target=J[4]+J[5]*(sign*(10+3*stroke))+J[6]*(stroke*8-3)+J[7]*(breed.SkullZ+3);
                    Joint ankle=target-new Joint(0,4,2);
                    J[k+1]=Joint.Mix(J[k+1],(J[k]+ankle)*.5f+new Joint(sign*5,-4,1),lift);
                    J[k+2]=Joint.Mix(J[k+2],ankle,lift);
                    J[k+3]=Joint.Mix(J[k+3],target,lift);
                    J[k+4]=Joint.Mix(J[k+4],new Joint(0,1,.12f),lift).Unit;
                }
                Open=1-w*.96f;
            } else {
                // Bow over extended front paws while keeping the rear feet planted.
                J[0].Y+=w*(dog?13:6);
                J[2].Y+=(breed.ChestR+2-J[2].Y)*w;
                J[1]=Joint.Mix(J[1],(J[0]+J[2])*.5f+new Joint(0,1,-3),w);
                J[4]+=new Joint(0,breed.SkullY+2-J[4].Y,9)*w;
                J[3]=Joint.Mix(J[2],J[4],.45f);
                for(int leg=0;leg<4;leg++) {
                    int k=8+leg*5;
                    bool front=leg<2;
                    Joint hip=J[front?2:0]+new Joint(leg%2==0?8:-8,-3,0);
                    Joint foot=AnimalStand(leg);
                    foot.Z+=front?(dog?17:10):-5;
                    J[k]=hip;
                    J[k+3]=Joint.Mix(J[k+3],foot,w);
                    J[k+2]=Joint.Mix(J[k+2],foot+new Joint(0,1,front?-2:-5),w);
                    J[k+1]=Joint.Mix(J[k+1],(hip+J[k+2])*.5f+new Joint(0,0,front?-4:6),w);
                }
                Open=1-.75f*w;
            }
            Attention=0;
            LifeFx=new Joint();
            AnchorAnimalTail();
        }

        // Use the same ground point for body placement and paw contact.
        // For a two-paw strike this is the midpoint between the pads.
        Joint AnimalContact()
        {
            float reach=breed.Kind==AnimalKind.Hamster?16:
                breed.Kind==AnimalKind.Rabbit?23:15+9*breed.LegHeight;
            Joint foot=AnimalStand(0);
            return new Joint(0,foot.Y,foot.Z+reach);
        }

        void AnimalStrike(int paw,double u,float weight)
        {
            bool both=paw==2, small=breed.Kind==AnimalKind.Hamster;
            bool rabbit=breed.Kind==AnimalKind.Rabbit;
            float sign=both?0:paw==0?1:-1;
            float reach=(float)(Smooth((u-.055)/.345)*Smooth((1-u)/.47))*weight;
            float up=(float)(Smooth(u/.18)*Smooth((.4-u)/.22))*weight;
            float back=(float)(Smooth((u-.53)/.16)*Smooth((1-u)/.31))*weight;
            float press=(float)(Smooth((u-.22)/.18)*Smooth((.84-u)/.34))*weight;
            Joint forward=new Joint((float)Math.Sin(yaw),0,(float)Math.Cos(yaw));
            Joint side=new Joint(forward.Z,0,-forward.X);
            Joint vertical=new Joint(0,1,0);
            float push=small?6:rabbit?9:7*breed.LegHeight;
            float dip=(small?3:rabbit?5:6*breed.LegHeight)*press;
            Joint lean=forward*(push*reach-2*up)-side*(sign*2.8f*up)
                       +vertical*((both?4:2)*up-dip);
            J[0]+=lean*.15f;
            J[1]+=lean*.52f;
            J[2]+=lean;
            J[3]+=lean*.9f;
            // Keep a long muzzle clear of the contact pad as the chest dips.
            float clearance=breed.Snout*.34f;
            J[4]+=lean*.52f+vertical*(2*up+back+clearance*press)
                -forward*(.35f*clearance*reach)-side*(sign*2.4f*up);
            // Flex the neck toward the target, keeping its local axes orthogonal.
            double nod=.1*up-.105*press+.075*back;
            float c=(float)Math.Cos(nod),s=(float)Math.Sin(nod);
            Joint headUp=J[6],headFront=J[7];
            J[6]=headUp*c-headFront*s;
            J[7]=headFront*c+headUp*s;
            for(int leg=0;leg<4;leg++) {
                int k=8+5*leg;
                bool front=leg<2;
                Joint shift=lean*(front?1:.15f);
                J[k]+=shift;
                J[k+1]+=shift*.5f;
                if(!front) continue;
                float lateral=leg==0?1:-1;
                J[EarStart+leg].X+=(rabbit?.5f:small?.13f:-.28f)*(up-press*.55f);
                J[EarStart+leg].Y+=.12f*up*lateral*sign;
                if(!both && leg!=paw) continue;

                float spread=both?breed.PawR*1.04f*lateral:0;
                Joint contact=AnimalContact();
                Joint target=forward*contact.Z+vertical*contact.Y+side*spread;
                float height=small?10:rabbit?15:16*breed.LegHeight;
                Joint foot=Joint.Mix(J[k+3],target,reach)
                    +vertical*(height*up+height*.34f*back)
                    +side*(lateral*up*(small?3:6));
                Joint axis=(forward+vertical*(up*.55f-back*.3f)).Unit;
                float blend=Math.Min(1,reach+up+back);
                J[k+4]=Joint.Mix(J[k+4],axis,blend).Unit;
                Joint ankle=foot-J[k+4]*2;
                Joint span=ankle-J[k],unit=span.Unit;
                Joint pole=side*(lateral*.32f)-forward;
                Joint normal=(pole-unit*(float)Dot(pole,unit)).Unit;
                float bone=breed.LegHeight*10.8f+1;
                float bend=(float)Math.Sqrt(Math.Max(1,bone*bone-.25*Dot(span,span)));
                J[k+1]=Joint.Mix(J[k+1],(J[k]+ankle)*.5f+normal*bend,blend);
                J[k+2]=ankle;
                J[k+3]=foot;
            }
        }

        void AnimalRoll(double u,double angle,float weight)
        {
            if(weight<=0) return;
            Array.Copy(J,animalStart,J.Length);
            float fold=(float)(Smooth(u/.17)*Smooth((1-u)/.17));
            AnimalLocomotion(animalRest,0,0,0);
            FoldAnimal(fold,0,AnimalPulse(u*2)*fold);
            bool small=breed.Kind==AnimalKind.Hamster;
            for(int leg=0;leg<4;leg++) {
                int k=8+leg*5;
                Joint tuck=new Joint(0,small?6:4,(leg<2?-1:1)*(small?9:13))*fold;
                J[k+1]+=tuck*.45f; J[k+2]+=tuck; J[k+3]+=tuck;
            }
            TurnAnimalOver(2*Math.PI*Smooth(u),fold);
            AnchorAnimalTail();
            for(int k=0;k<J.Length;k++) {
                Joint v=k<EarStart?Twist(J[k],angle):J[k];
                J[k]=Joint.Mix(animalStart[k],v,weight);
            }
            Open*=1-.84f*fold*weight;
            Attention*=1-weight;
            Run*=1-weight;
        }
    }
}
