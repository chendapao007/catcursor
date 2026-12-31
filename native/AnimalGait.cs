using System;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        // Distances are model units per complete cycle. Stance and cadence
        // use this same distance so changing leg length does not stretch paws.
        double AnimalStride(double run)
        {
            if(breed.Kind==AnimalKind.Hamster) return 19+25*run;
            if(breed.Kind==AnimalKind.Rabbit) return 38+42*run;
            return (39+48*run)*Math.Sqrt(breed.LegHeight);
        }

        Joint AnimalStand(int leg)
        {
            bool fore=leg<2;
            float width=breed.Kind==AnimalKind.Hamster?8.4f:
                breed.Kind==AnimalKind.Rabbit && !fore?12:10;
            return new Joint(leg%2==0?width:-width,breed.PawR*.87f,
                (fore?14:-15)*breed.BodyLength+(fore?4:breed.Kind==AnimalKind.Rabbit?5:0));
        }

        static float AnimalPulse(double phaseValue)
        {
            return (float)Math.Sin(phaseValue*2*Math.PI);
        }

        void AnimalLocomotion(double rest,double stride,float move,float run)
        {
            bool rabbit=breed.Kind==AnimalKind.Rabbit, hamster=breed.Kind==AnimalKind.Hamster;
            float breath=AnimalPulse(rest*2)*(1-move);
            float beat=AnimalPulse(stride), doubleBeat=AnimalPulse(stride*2);
            float halfLength=14.5f*breed.BodyLength;
            float level=6+21*breed.LegHeight;
            float lift=0, rock=0, sway=0, arch=0;
            if(rabbit) {
                // Hind feet drive off at .28. Forefeet catch the landing at .70.
                double flight=Math.Max(0,Math.Min(1,(stride-Math.Floor(stride)-.28)/.42));
                lift=(float)(4*flight*(1-flight))*(5+9*run)*move;
                rock=beat*move*(2+2*run);
                arch=move*(1+AnimalPulse(stride+.25))*2;
            } else if(hamster) {
                lift=.9f*move*doubleBeat;
                sway=1.55f*beat*move;
                arch=1.8f;
            } else {
                lift=move*((1-run)*1.35f*doubleBeat+run*(2+3.2f*beat));
                rock=move*(.7f*beat+run*2.8f*AnimalPulse(stride+.25));
                sway=move*beat*(breed.Key=="pug"?2.1f:1.1f);
                arch=move*run*2.5f*AnimalPulse(stride-.18);
            }
            float y=level+lift;
            J[0]=new Joint(-sway,y-rock+(rabbit?3:0),-halfLength);
            J[2]=new Joint(sway,y+rock+1+breath*.7f,halfLength);
            J[1]=(J[0]+J[2])*.5f+new Joint(0,arch+1,0);
            float reach=hamster?6:rabbit?8:10;
            float carriage=hamster?10:rabbit?17:14;
            J[4]=J[2]+new Joint(0,carriage+breath*.55f-rock*.4f-run*move*3,reach+move*run*3);
            J[3]=Joint.Mix(J[2],J[4],.42f);
            double pitch=.06+rock*.032+breath*.026+(hamster?.045*AnimalPulse(rest*12):0);
            float c=.8f*(float)Math.Cos(pitch),s=.8f*(float)Math.Sin(pitch);
            J[5]=new Joint(.8f,0,0);
            J[6]=new Joint(0,c,-s);
            J[7]=new Joint(0,s,c);
            for(int e=0;e<2;e++) {
                float lag=AnimalPulse(stride-.08-e*.035);
                float tilt=rabbit ? .11f+move*(.38f+run*.35f+.23f*lag)
                    : hamster ? .06f*lag*move : move*(.14f+.29f*lag);
                J[EarStart+e]=new Joint(tilt,.08f+.07f*AnimalPulse(rest*3+e*.21),0);
            }
            float travel=(float)AnimalStride(run);
            for(int leg=0;leg<4;leg++) {
                bool front=leg<2, left=leg%2==0;
                double offset, stance;
                float clearance;
                if(rabbit) {
                    offset=front?.30:.06;
                    stance=front?.32:.34;
                    clearance=front?7+run*9:9+run*10;
                } else if(hamster) {
                    offset=(left?0:.5)+(front?0:.52);
                    stance=.62-.22*run;
                    clearance=3+run*3;
                } else {
                    // Four-beat walk tightens to a diagonal trot, then a
                    // staggered gallop with the hind legs leading the push.
                    double gallop=Smooth((run-.4)/.6);
                    offset=(left?0:.5-.38*gallop)+(front?0:.63-.13*Smooth(run/.4)-.09*gallop);
                    stance=.61-.32*run;
                    clearance=6+run*8;
                }
                SolveAnimalLeg(leg,stride+offset,stance,travel,clearance,move);
            }
            // Keep the shared transition buffer populated even when a clip
            // overrides the torso. The final tail follows the posed pelvis.
            for(int k=0;k<=12;k++) J[TailBase+k]=J[0]+new Joint(0,4+k*2,-10-k*3);
        }

        // The rump settles onto the ground, the hocks fold forward and
        // the forepaws stay planted. Hamsters hold their paws to the chest.
        public void AnimalSeat(double u)
        {
            Joint oldRoot=J[TailBase];
            bool small=breed.Kind==AnimalKind.Hamster;
            bool rabbit=breed.Kind==AnimalKind.Rabbit;
            float breath=AnimalPulse(u*2);
            float seat=breed.PelvisR*.9f;
            float length=breed.BodyLength*11;
            float height=small?28:8+22*breed.LegHeight;
            J[0]=new Joint(0,seat,-length);
            J[2]=new Joint(0,height+breath*.65f,small?1:length);
            J[1]=Joint.Mix(J[0],J[2],.48f)+new Joint(0,4,-3);
            J[4]=J[2]+new Joint(0,(small?13:18)+.5f*breath,small?5:7);
            J[3]=Joint.Mix(J[2],J[4],.45f);
            for(int leg=0;leg<4;leg++) {
                bool front=leg<2;
                float sign=leg%2==0?1:-1;
                int k=8+5*leg;
                Joint foot=AnimalStand(leg);
                foot.Z=front?length+5:-length+(rabbit?10:6);
                if(front && small) foot=new Joint(sign*4.6f,24+breath,15);
                if(!front) foot.X=sign*(rabbit?15:12);
                J[k]=J[front?2:0]+new Joint(sign*8,-3,0);
                J[k+2]=foot+new Joint(0,1,front?-2:-5);
                J[k+1]=Joint.Mix(J[k],J[k+2],.48f)+
                    new Joint(sign*(front?1:3),front?0:3,front?-3:8);
                J[k+3]=foot;
                J[k+4]=new Joint(sign*.09f,0,1).Unit;
            }
            Joint shift=J[0]+new Joint(0,3,-10)-oldRoot;
            for(int i=TailBase;i<=TailTip;i++) J[i]+=shift;
        }

        void SolveAnimalLeg(int leg,double cycle,double stance,float travel,float clearance,float weight)
        {
            cycle-=Math.Floor(cycle);
            double swing=Math.Max(0,(cycle-stance)/(1-stance));
            // Linear ground travel, then cubic return with matching velocity.
            float z=(float)(travel*(stance*.5-cycle+Smooth(swing)));
            float arc=(float)Math.Sin(Math.PI*swing);
            bool front=leg<2;
            int k=8+5*leg;
            Joint neutral=AnimalStand(leg);
            Joint foot=neutral+new Joint(0,clearance*arc*arc,z)*weight;
            float toe=weight*arc*(float)Math.Cos(Math.PI*swing)*-.52f;
            Joint axis=new Joint(.006f*neutral.X,toe,1);
            bool longFoot=!front && breed.Kind==AnimalKind.Rabbit;
            Joint ankle=foot-axis.Unit*(longFoot?5:2)+new Joint(0,longFoot?2:0,0);
            Joint hip=J[front?2:0]+new Joint(neutral.X*.84f,-4,0);
            Joint span=ankle-hip, unit=span.Unit;
            Joint pole=new Joint(.018f*neutral.X,0,front?-1:1);
            Joint normal=(pole-unit*(float)Dot(pole,unit)).Unit;
            float bone=breed.LegHeight*10.8f+(longFoot?4:1);
            float bend=(float)Math.Sqrt(Math.Max(1,bone*bone-.25*Dot(span,span)));
            J[k]=hip;
            J[k+1]=(hip+ankle)*.5f+normal*bend;
            J[k+2]=ankle;
            J[k+3]=foot;
            J[k+4]=axis.Unit;
        }
    }
}
