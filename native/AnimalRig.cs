using System;
using SkiaSharp;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        double animalStep, animalRest;
        float animalMove;

        void PoseAnimalTail(Joint[] p)
        {
            Joint forward=p[2]-p[0];
            forward.Y=0;
            forward=forward.Length<.01f?new Joint(0,0,1):forward.Unit;
            bool rabbit=breed.Kind==AnimalKind.Rabbit, small=breed.Kind==AnimalKind.Hamster;
            double phaseAngle=animalStep*2*Math.PI;
            // Follow the hindquarters through a roll. A low rump relaxes
            // the tail toward the floor instead of keeping it upright.
            Joint right=(p[18]-p[23]).Unit;
            Joint up=Joint.Cross(forward,right).Unit;
            if(up.Length<.9f) up=new Joint(0,1,0);
            float rest=Math.Max(LifeFx.Y,(float)Smooth((breed.PelvisR+5-p[0].Y)/5));
            Joint side=Joint.Cross(up,forward).Unit;
            // Anchor the root inside the rump even on a stretched spine.
            Joint basePoint=p[28]=p[0]-forward*(breed.PelvisR*(breed.Key=="pug"?.94f:.77f))+up*(breed.PelvisR*.38f);
            for(int i=1;i<=12;i++) {
                float u=i/12f;
                if(breed.Key=="pug") {
                    double a=5.4*(u-.04)+.05;
                    Joint curl=side*(.22f*AnimalPulse(animalRest*5))+up*(float)Math.Sin(a)-forward*(float)Math.Cos(a);
                    p[28+i]=p[27+i]+curl.Unit*(breed.TailLength/12);
                } else if(rabbit || small) {
                    p[28+i]=basePoint+(up-forward).Unit*(u*breed.TailLength);
                } else {
                    float wag=(float)Math.Sin(animalRest*12*Math.PI+.45*animalMove*Math.Sin(phaseAngle)-u);
                    wag+=.8f*LifeFx.X*AnimalPulse(animalRest*12-u*.25);
                    if(petLevel>.05) wag+=(float)(petLevel*(.32+.58*petStage1)*(1-.75*petStage3))*AnimalPulse(petDeepPhase*.5-u*.2);
                    if(musicStage>.05) wag+=(float)(musicStage*(.45+.40*musicBeatPulse)*Math.Sin(musicPhase-u*.35));
                    Joint dir=side*(wag*(.45f+.42f*animalMove)*u)+up*(.15f+.48f*u)-forward;
                    Joint relaxed=new Joint(forward.Z,-.35f,-forward.X)*((1.1f+.09f*wag)*u)-forward*(1-1.45f*u);
                    float effRest=Math.Max(0,rest*(1f-.55f*(float)petStage1));
                    dir=Joint.Mix(dir,relaxed,effRest);
                    if(p[27+i].Y<breed.TailR0+1) dir.Y=Math.Max(0,dir.Y);
                    p[28+i]=p[27+i]+dir.Unit*(breed.TailLength/12);
                }
            }
        }
    }

    sealed partial class Renderer
    {
        void AnimalMouth(SKCanvas g,float amount)
        {
            if(amount<.05f || breed.Kind==AnimalKind.Rabbit || Z(j[7])<.16f) return;
            Joint p=j[4]-j[6]*11+j[7]*(breed.SkullZ+breed.Snout+2);
            float size=breed.Kind==AnimalKind.Hamster?2.1f:4;
            ink.Color=breed.Mouth;
            g.Save();
            g.Translate(p.X,Y(p));
            g.RotateDegrees((float)(Math.Atan2(Y(j[5]),j[5].X)*180/Math.PI));
            g.DrawOval(0,0,size*Z(j[7]),size*amount,ink);
            g.Restore();
        }

        void AnimalHead()
        {
            Joint x=j[5],y=j[6],z=j[7],head=j[4];
            bool dog=breed.Kind==AnimalKind.Dog, rabbit=breed.Kind==AnimalKind.Rabbit;
            for(int e=0;e<2;e++) {
                float sign=e==0?1:-1;
                EarFrame frame=new EarFrame(j,e);
                Joint root=head+x*(sign*breed.SkullX*(dog?.81f:.55f))+y*(dog?8:15);
                Joint axis=dog ? frame.Up*(-1)+frame.Right*(sign*.28f)+frame.Forward*.22f
                               : frame.Up+frame.Right*(sign*.18f);
                Joint middle=root+axis*(breed.EarLength*.48f);
                float width=dog?9:rabbit?6.6f:7;
                float length=breed.EarLength*.6f+(dog||rabbit?2:4);
                Ellipsoid(7,middle,frame.Right*width,axis*length,frame.Forward*(dog?10:5));
                if(!dog) Ellipsoid(8,middle+frame.Forward*2,frame.Right*(width*.61f),
                                   axis*(length*.78f),frame.Forward*3.6f);
            }
            Joint muzzle=head-y*8+z*(breed.SkullZ-2);
            float reach=breed.Snout+5;
            Ellipsoid(9,muzzle,x*(dog?11:9),y*(dog?8:6),z*reach);
            Ellipsoid(10,muzzle+z*(reach-.6f)+y*2,x*(dog?4.6f:2.8f),y*(dog?3.2f:2),z*2.6f);
        }

        // Colour only the frontmost surface of the ears and muzzle.
        void AnimalColors(SKCanvas canvas)
        {
            ink.IsAntialias=false;
            for(int row=0;row<H;row++) {
                int end=(row+1)*W;
                for(int i=row*W;i<end;) {
                    byte id=owner[i];
                    if(id<7) { i++; continue; }
                    int start=i++;
                    while(i<end && owner[i]==id) i++;
                    ink.Color=id==7 ? (breed.Kind==AnimalKind.Dog?breed.Accent:breed.Fur)
                        : id==8 ? breed.Accent : (id==9 || id==11) ? breed.Stripe
                        : breed.Kind==AnimalKind.Dog ? new SKColor(46,32,31) : breed.Accent;
                    canvas.DrawRect(start%W-Ox,row-Oy,i-start,1,ink);
                }
            }
            ink.IsAntialias=true;
        }
    }
}
