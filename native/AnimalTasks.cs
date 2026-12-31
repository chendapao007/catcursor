using System;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        // Duration multiplier shared by the body rhythm and the action scheduler.
        double MotionTempo {
            get {
                switch(breed.Key) {
                    case "hamster": return .74;
                    case "rabbit": return .88;
                    case "pug": return 1.16;
                    case "dachshund": return .95;
                    case "golden": return 1.09;
                    default: return 1;
                }
            }
        }

        double ActionSeconds(string name)
        {
            if(breed.Kind==AnimalKind.Cat)
                return name.StartsWith("rub",StringComparison.Ordinal)?2.4:lengths[clips[name]];
            double tempo=MotionTempo;
            if(name.StartsWith("bat",StringComparison.Ordinal)) return .36*tempo;
            if(name.StartsWith("rub",StringComparison.Ordinal)) return 2.55*tempo;
            switch(name) {
                case "sit": return 4*tempo;
                case "loading": return 2.8*tempo;
                case "meow": return 1.25*tempo;
                case "talk": return 2.6*tempo;
                case "purr360": return 2.65*tempo;
                case "sleepSide": case "sleepBack": return 16*tempo;
                case "lieDown": return 1.45*tempo;
                case "wake": return 1.8*tempo;
                case "wash": return 4.1*tempo;
                case "stretch": return 3.6*tempo;
                case "yawn": return 2.9*tempo;
                case "knead": return 3.4*tempo;
                case "chase": return 3.25*tempo;
                case "pounce": return 1.65*tempo;
                case "dream": case "loaf": return 5*tempo;
                case "hunt": return 2.85*tempo;
                case "tilt": return 2.35*tempo;
                default: return 3*tempo;
            }
        }

        void AnimalRub(string name,double u)
        {
            bool low=name.EndsWith("Low",StringComparison.Ordinal);
            float side=name.Contains("Right")?1:-1;
            float lean=(float)(Smooth(u/.24)*Smooth((1-u)/.27));
            float sweep=lean*AnimalPulse(u*2-.2);
            float slide=side*((low?5:9)*lean+2*sweep);
            float dip=(low?10:4)*lean;
            float roll=.26f*sweep, turn=.34f*lean;
            switch(breed.Key) {
                case "hamster":
                    // Short nose twitches and two paws drawn up to the chin.
                    dip-=lean*(3+AnimalPulse(9*u));
                    for(int n=0;n<2;n++) {
                        Joint lift=new Joint(side*5,12+2*AnimalPulse(6*u+n*.5),2)*lean;
                        int k=8+5*n;
                        J[k+1]+=lift*.5f; J[k+2]+=lift; J[k+3]+=lift;
                    }
                    break;
                case "rabbit":
                    dip+=3*sweep;
                    for(int e=0;e<2;e++) J[EarStart+e].X+=lean*(.55f+.26f*AnimalPulse(2*u-e*.17));
                    break;
                case "dachshund":
                    dip+=lean*(3+2*AnimalPulse(5*u));
                    turn+=.24f*sweep;
                    J[4].Z+=lean*5;
                    break;
                case "pug":
                    roll+=.28f*lean*AnimalPulse(3*u);
                    slide+=side*2*sweep;
                    break;
                case "golden":
                    dip+=lean*5-3*sweep;
                    J[2].Z+=4*lean;
                    break;
                default:
                    turn+=.18f*sweep;
                    J[EarStart+(side>0?0:1)].X+=.48f*lean;
                    break;
            }
            Joint shift=new Joint(slide,-dip,2*lean);
            J[1]+=shift*.22f;
            J[2]+=shift*.5f;
            J[4]+=shift;
            J[3]=Joint.Mix(J[2],J[4],.46f);
            for(int k=8;k<=13;k+=5) {
                J[k]+=shift*.5f;
                J[k+1]+=shift*.25f;
            }
            float s=(float)Math.Sin(side*roll),c=(float)Math.Cos(roll);
            Joint right=J[5],up=J[6];
            J[5]=Twist(right*c+up*s,side*turn);
            J[6]=Twist(up*c-right*s,side*turn);
            J[7]=Twist(J[7],side*turn);
            Open*=1-.78f*lean;
        }

        void AnimalWindowJump(double angle,float crouch,double air)
        {
            Pose(clock/4,0,0,0,0);
            bool rabbit=breed.Kind==AnimalKind.Rabbit, small=breed.Kind==AnimalKind.Hamster;
            float arc=(float)Math.Sin(Math.PI*air);
            float launch=(float)(Smooth(air/.2)*Smooth((.62-air)/.4));
            float land=(float)Smooth((air-.54)/.43);
            float height=breed.LegHeight;
            float reach=small?5:rabbit?12:breed.Key=="pug"?6:10;
            Joint hips=new Joint(0,-crouch*height*6+land*3,-crouch*3-arc*2);
            Joint chest=new Joint(0,-crouch*height*8+launch*5-land*4,arc*3);
            J[0]+=hips; J[1]+=(hips+chest)*.5f; J[2]+=chest;
            J[4]+=chest+new Joint(0,-2*crouch,3*arc);
            J[3]=Joint.Mix(J[2],J[4],.44f);
            for(int leg=0;leg<4;leg++) {
                int k=8+5*leg;
                bool front=leg<2;
                float tuck=front?launch:arc;
                Joint step=new Joint(0,tuck*(rabbit?11:small?5:8),
                    reach*(front?arc+land*.6f:-launch+land*.5f));
                Joint root=front?chest:hips;
                J[k]+=root;
                J[k+1]+=(root+step)*.5f+new Joint(0,0,(front?-1:1)*3*(tuck+crouch));
                J[k+2]+=step; J[k+3]+=step;
            }
            for(int e=0;e<2;e++) J[EarStart+e].X+=(rabbit?.9f:.28f)*arc;
            AnchorAnimalTail();
            for(int k=0;k<EarStart;k++) J[k]=Twist(J[k],angle);
            Open=1;
        }

        Joint AnimalBatOffset()
        {
            if(!batClip.EndsWith("_1",StringComparison.Ordinal)) return new Joint();
            return Twist(new Joint(0,18+11*breed.LegHeight,-7),batDirection*1.25);
        }

        Joint BatTarget()
        {
            if(breed.Kind==AnimalKind.Cat) return Channel(clips[batClip],batDirection>0?44:43,1);
            return Twist(AnimalContact(),batDirection*1.25)+AnimalBatOffset();
        }

        void AnimalBat(double u)
        {
            int paw=batDirection>0?1:0;
            double t=Bound(u,0,1);
            AnimalStrike(paw,.4*t,1);
            Joint lift=AnimalBatOffset()*(float)Smooth((t-.2)/.8);
            int k=8+paw*5;
            J[k]+=lift*.26f;
            J[k+1]+=lift*.58f;
            J[k+2]+=lift;
            J[k+3]+=lift;
            J[2]+=lift*.21f;
            J[3]+=lift*.22f;
            J[4]+=lift*.2f;
        }
    }
}
