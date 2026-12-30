using System;
using SkiaSharp;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        double animalStep, animalRest;
        float animalMove;

        // Place feet before contact solving. Retarget the torso on the display
        // copy so that clips which override the resting pose also get its proportions.
        void ApplyAnimalPose(Joint[] p,bool legs)
        {
            Joint forward=p[2]-p[0];
            forward.Y=0;
            forward=forward.Unit;
            Joint side=new Joint(forward.Z,0,-forward.X);
            Joint center=(p[2]+p[0])*.5f;
            bool rabbit=breed.Kind==AnimalKind.Rabbit, small=breed.Kind==AnimalKind.Hamster;
            double phaseAngle=animalStep*2*Math.PI;
            float spring=(float)Math.Max(0,Math.Sin(phaseAngle));
            float hop=rabbit ? animalMove*spring*(4+8*Run) : 0;
            float scurry=small ? animalMove*(float)Math.Sin(phaseAngle*4) : 0;
            for(int i=legs?8:0;i<=(legs?27:28);i++) {
                if(!legs && i>=8 && i<28) continue;
                if((i>=5 && i<=7) || (i>=8 && (i-8)%5==4)) continue;
                Joint v=p[i];
                float along=(float)Dot(v-center,forward);
                v+=forward*(along*(breed.BodyLength-1));
                v.Y+=(breed.LegHeight-1)*Math.Max(0,Math.Min(22,v.Y-5));
                v.Y+=hop;
                if(i<=4) v.Y+=scurry;
                if(i>=8 && i<28) {
                    int leg=(i-8)/5, part=(i-8)%5;
                    if(small && part>=1) v.Y+=Math.Max(0,scurry*(leg==0||leg==3?2:-2));
                    if(rabbit && leg>=2 && part==1) v+=forward*(6+5*spring*animalMove);
                }
                p[i]=v;
            }
            // Couple left/right feet during a bound, retaining their lateral spacing.
            if(legs && rabbit && animalMove>0) {
                for(int pair=9;pair<=19;pair+=10) for(int k=pair;k<pair+3;k++) {
                    Joint delta=p[k+5]-p[k];
                    Joint correction=(delta-side*(float)Dot(delta,side))*(.5f*animalMove);
                    p[k]+=correction;
                    p[k+5]=p[k+5]-correction;
                }
            }
            if(legs) return;
            float beat=(float)Math.Sin(phaseAngle);
            for(int i=0;i<2;i++) {
                p[EarStart+i].X+=animalMove*(rabbit?.45f+.26f*beat:.28f*beat);
                p[EarStart+i].Y+=.08f*(float)Math.Sin(animalRest*4*Math.PI+i);
            }
            Joint up=new Joint(0,1,0);
            // Anchor the root inside the rump even on a stretched spine.
            Joint basePoint=p[28]=p[0]-forward*(breed.PelvisR*.77f)+up*(breed.PelvisR*.38f);
            for(int i=1;i<=12;i++) {
                float u=i/12f;
                if(breed.Key=="pug") {
                    double a=5.4*(u-.04)+.3;
                    Joint curl=up*(float)Math.Sin(a)-forward*(float)Math.Cos(a);
                    p[28+i]=p[27+i]+curl.Unit*(breed.TailLength/12);
                } else if(rabbit || small) {
                    p[28+i]=basePoint+(up-forward).Unit*(u*breed.TailLength);
                } else {
                    float wag=(float)Math.Sin(animalRest*12*Math.PI+phaseAngle*2-u);
                    Joint dir=side*(wag*(.45f+.42f*animalMove)*u)+up*(.15f+.48f*u)-forward;
                    p[28+i]=p[27+i]+dir.Unit*(breed.TailLength/12);
                }
            }
        }
    }

    sealed partial class Renderer
    {
        void AnimalHead()
        {
            Joint x=j[5],y=j[6],z=j[7],head=j[4];
            bool dog=breed.Kind==AnimalKind.Dog, rabbit=breed.Kind==AnimalKind.Rabbit;
            for(int e=0;e<2;e++) {
                float sign=e==0?1:-1;
                EarFrame frame=new EarFrame(j,e);
                Joint root=head+x*(sign*breed.SkullX*(dog?.81f:.55f))+y*(dog?10:15);
                Joint axis=dog ? frame.Up*(-1)+frame.Right*(sign*.28f)+frame.Forward*.22f
                               : frame.Up+frame.Right*(sign*.18f);
                Joint middle=root+axis*(breed.EarLength*.48f);
                float width=dog?9:rabbit?6.6f:7;
                float length=breed.EarLength*.6f+(rabbit?2:4);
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
                        : id==8 ? breed.Accent : id==9 ? breed.Stripe
                        : breed.Kind==AnimalKind.Dog ? new SKColor(46,32,31) : breed.Accent;
                    canvas.DrawRect(start%W-Ox,row-Oy,i-start,1,ink);
                }
            }
            ink.IsAntialias=true;
        }
    }
}
