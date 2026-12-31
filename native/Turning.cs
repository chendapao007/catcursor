using System;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        double yawRate,spineBend,pivotWeight,stepProgress;
        int swingPair;
        readonly Joint[] planted=new Joint[4];

        void Steer(double dt)
        {
            if(rolling>0) {
                yawRate=spineBend=pivotWeight=0;
                return;
            }
            double error=AngleDelta(heading,yaw);
            // Keep the chosen side of a near-180 degree turn across small
            // cursor fluctuations on either side of the rear axis.
            if(Math.Abs(error)>3 && yawRate*error<0 && Math.Abs(yawRate)>1)
                error-=Math.Sign(error)*2*Math.PI;
            double fast=Smooth((speed-75)/240);
            double response=.093-.057*fast;
            response+=(.022-response)*arcBoost;
            double desired=ClampAngle(error/response,9.6+6*fast+15*arcBoost);
            yawRate+=(desired-yawRate)*(1-Math.Exp(-dt/(.026-.012*arcBoost)));
            double turn=ClampAngle(yawRate*dt,Math.Abs(error));
            yaw+=turn;
            yawRate=turn/dt;
            spineBend+=(ClampAngle(.037*yawRate,.35)-spineBend)*(1-Math.Exp(-dt/.046));

            // At running speed the gallop already lifts the paws. For tight,
            // slower turns give the feet their own alternating support cycle.
            double pivot=Smooth((Math.Abs(yawRate)-.55)/2.5)*(1-Smooth((Math.Max(speed,gaitSpeed)-90)/155));
            if(pivotWeight==0 && pivot>0) {
                // The first support pair starts under the hips, without
                // the forward placement of a preceding swing. Step sooner.
                stepProgress=.14;
                swingPair=turn>0?0:1;
                for(int n=0;n<4;n++) planted[n]=J[11+5*n];
            }
            pivotWeight+=(pivot-pivotWeight)*(1-Math.Exp(-dt/(pivot>pivotWeight?.028:.05)));
            if(pivotWeight<.002) pivotWeight=0;
        }

        static Joint Twist(Joint v,double angle)
        {
            return Rotate(v,(float)Math.Cos(angle),(float)Math.Sin(angle));
        }

        void TurnPose(double sx,double sz,double dt)
        {
            if(Math.Abs(spineBend)<.0001 && pivotWeight==0) return;
            // Bend the two halves of the spine about the waist. Carry the
            // skull axes and the entire tail rigidly with their own segment.
            Joint waist=J[1];
            double front=spineBend,back=-.72*spineBend;
            float fc=(float)Math.Cos(front),fs=(float)Math.Sin(front);
            float bc=(float)Math.Cos(back),bs=(float)Math.Sin(back);
            // Lower the shoulders into the turn. Paws stay on the floor.
            float dip=(float)(Math.Abs(spineBend)*6*pivotWeight);
            for(int k=0;k<EarStart;k++) {
                bool fore=k>=2 && k<18;
                bool axis=(k>=5 && k<=7) || (k>=8 && k<28 && (k-8)%5==4);
                Joint v=Rotate(axis?J[k]:J[k]-waist,fore?fc:bc,fore?fs:bs);
                if(!axis) {
                    v+=waist;
                    if(k<8 || k>=28 || (k-8)%5==0) v.Y-=dip*(fore?1:.55f);
                }
                J[k]=v;
            }
            if(pivotWeight==0) return;

            Joint travel=new Joint((float)sx,0,(float)sz);
            double rate=Math.Min(14,5+(20*Math.Abs(yawRate)+travel.Length/dt)/27);
            double old=stepProgress;
            stepProgress+=rate*dt;
            bool exchange=stepProgress>=1;
            if(exchange) { stepProgress-=1; swingPair=1-swingPair; old=0; }
            float advance=(float)((Smooth(stepProgress)-Smooth(old))/Math.Max(.00001,1-Smooth(old)));
            float lift=(float)(7*Math.Pow(Math.Sin(Math.PI*stepProgress),2));
            double lead=.45/rate;
            float mix=(float)pivotWeight;
            for(int n=0;n<4;n++) {
                int k=8+5*n;
                bool swinging=(n==0 || n==3)==(swingPair==0);
                double angle=yaw+(n<2?front:back);
                Joint neutral=Twist(breed.Kind==AnimalKind.Cat?keys[k+3]:AnimalStand(n),angle);
                // A planted foot stays fixed in the ground plane while the
                // root moves. Swing the opposite diagonal into the next stance.
                Joint foot=planted[n]-travel;
                if(swinging || exchange) {
                    double ahead=swinging?lead:lead-stepProgress/rate;
                    Joint next=Twist(neutral,yawRate*ahead)+travel*(float)(ahead/dt);
                    foot=swinging?Joint.Mix(foot,next,advance):next;
                }
                foot.Y=neutral.Y;
                Joint reach=foot-neutral;
                if(reach.Length>13) foot=neutral+reach.Unit*13;
                planted[n]=foot;
                if(swinging) foot.Y+=lift;

                // Solve the elbow / hock in its own bend plane, preserving
                // the paw-to-foot vector and opposite front/rear flexion.
                Joint ankle=foot+(J[k+2]-J[k+3]);
                Joint leg=ankle-J[k],unit=leg.Unit;
                Joint pole=Twist(new Joint(n%2==0?.25f:-.25f,0,n<2?-1:1),angle);
                Joint normal=(pole-unit*(float)Dot(pole,unit)).Unit;
                double bone=(n<2?10.8:11.3)*breed.LegHeight;
                float flex=(float)Math.Sqrt(Math.Max(1,bone*bone-.25*Dot(leg,leg)));
                Joint knee=(J[k]+ankle)*.5f+normal*flex;
                J[k+1]=Joint.Mix(J[k+1],knee,mix);
                J[k+2]=Joint.Mix(J[k+2],ankle,mix);
                J[k+3]=Joint.Mix(J[k+3],foot,mix);
            }
        }
    }
}
