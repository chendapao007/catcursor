using System;
using System.Drawing;
using SkiaSharp;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        // Smile, mouth opening and spiral phase are sampled with each action.
        public Joint Expression;
        public float Attention,GazeX,GazeY,EarTurn;
        const double CameraSin=.3746066,CameraCos=.92718385;
        public const float EyeTravel=.18f;
        double neckYaw,neckPitch;
        internal bool bongoPoseActive;
        const int VoiceChannels=7;
        readonly Joint[] voice;
        readonly Joint[] displayed=new Joint[EarStart+2];

        void LookAt(Point p,double dt,double scale)
        {
            // Invert the same camera projection used by the renderer. A
            // point nearer the camera on the same ray avoids folding the
            // muzzle into the chest when looking at a nearby cursor.
            double x=(p.X-X)/scale,y=(p.Y-Y)/scale+Lift;
            double dy=y-Project(J[4]);
            double floorDepth=CameraCos*(y/CameraSin-J[4].Z)-CameraSin*J[4].Y;
            double oblique=Smooth(-y/25)*Smooth(Math.Abs(x)/Math.Max(32,-y*.55));
            double depth=42+oblique*(.5*dy-floorDepth-42);
            if(activity==Activity.Watch) {
                // A stationary cat cannot use the chase yaw to look upward.
                // Aim farther along the same screen ray to keep the muzzle
                // facing the viewer and the neck within its pitch limits.
                double distanceOnScreen=Length(x-J[4].X,dy);
                depth=1.05*distanceOnScreen+1.95*Math.Max(0,-dy)-floorDepth;
            }
            Joint target=new Joint((float)x,(float)(depth*CameraSin),(float)(y/CameraSin+depth*CameraCos));
            Joint v=target-J[4];
            // The action may already turn or tilt the skull. Aim relative
            // to its current axes, rather than applying the body yaw twice.
            double side=Dot(v,J[5]),up=Dot(v,J[6]),forward=Dot(v,J[7]);
            double az=Math.Atan2(side,forward),el=Math.Atan2(up,Length(side,forward));
            double strength=dodging>0?0:Attention*Smooth(Length(v.X,Project(v))/12);
            // Soften neck pull toward a distant stationary cursor while deeply immersed in music.
            double musicRelax=(musicStage>.25 && Resting && winPerchStage==WindowPerchStage.None)
                ?(1.0-.52*Smooth((musicStage-.25)/.60)):1.0;
            double turn=ClampAngle(.82*az,1.02)*strength*musicRelax;
            double tilt=ClampAngle(.77*el,.56)*strength*musicRelax;
            double gain=1-Math.Exp(-dt/.052);
            neckYaw+=(turn-neckYaw)*gain;
            neckPitch+=(tilt-neckPitch)*gain;
            // Eyes lead a turn and hold the remaining angular correction.
            double lateral=side*Math.Cos(neckYaw)-forward*Math.Sin(neckYaw);
            double ahead=forward*Math.Cos(neckYaw)+side*Math.Sin(neckYaw);
            double vertical=up*Math.Cos(neckPitch)-ahead*Math.Sin(neckPitch);
            double distance=ahead*Math.Cos(neckPitch)+up*Math.Sin(neckPitch);
            double eyeGain=1-Math.Exp(-dt/.023);
            GazeX+=(float)((ClampAngle(Math.Atan2(lateral,distance)/EyeTravel,1)*strength-GazeX)*eyeGain);
            GazeY+=(float)((ClampAngle(Math.Atan2(vertical,distance)/EyeTravel,1)*strength-GazeY)*eyeGain);
            EarTurn+=(float)((GazeX-EarTurn)*(1-Math.Exp(-dt/.085)));
        }

        static double Dot(Joint a,Joint b) { return a.X*b.X+a.Y*b.Y+a.Z*b.Z; }
        static double ClampAngle(double a,double limit) { return Math.Max(-limit,Math.Min(limit,a)); }

        // Compare the visible gaze from the last frame with the latest point.
        // A moving target can change sides while the cat is getting up.
        double GazeError(Point p,double scale)
        {
            Joint expression;
            var head=FacePose(out expression);
            Joint gaze=head[7]+head[5]*(float)Math.Tan(GazeX*EyeTravel)
                              +head[6]*(float)Math.Tan(GazeY*EyeTravel);
            double dx=(p.X-X)/scale-head[4].X,dy=(p.Y-Y)/scale-Project(head[4]);
            return AngleDelta(Math.Atan2(gaze.X,Project(gaze)),Math.Atan2(dx,dy));
        }

        // Modify a presentation copy only. In particular, the next strike
        // cannot accumulate a raised head when it reuses the last contact.
        public Joint[] FacePose(out Joint expression)
        {
            expression=Expression;
            float amount=Meow*Attention,ear=EarTurn*Attention;
            Array.Copy(J,displayed,J.Length);
            if(amount>0 && breed.Kind!=AnimalKind.Cat) AnimalCall(displayed,amount,voiceAge,ref expression);
            else if(amount>0) {
                float frame=amount*20;
                int i=Math.Min(19,(int)frame);
                for(int k=0;k<VoiceChannels;k++) {
                    Joint v=Joint.Mix(voice[VoiceChannels*i+k],voice[VoiceChannels*(i+1)+k],frame-i);
                    if(k==VoiceChannels-1) {
                        expression.X=Math.Max(expression.X,v.X);
                        expression.Y=Math.Max(expression.Y,v.Y*(1+.07f*(float)Math.Sin(voiceAge*41)));
                    } else {
                        displayed[k+2]+=(J[5]*v.X+J[6]*v.Y+J[7]*v.Z)*1.25f;
                    }
                }
                // A slight turn exposes the muzzle in profile without
                // changing the direction of travel or turning a rear view around.
                double turn=-.72*J[7].X/.8*amount;
                float c=(float)Math.Cos(turn),s=(float)Math.Sin(turn);
                for(int k=5;k<=7;k++) displayed[k]=Rotate(displayed[k],c,s);
            }
            // Linear blends of head axes can briefly narrow the skull. Keep
            // its rigid frame at the source rig's 0.8 scale after blending.
            Joint front=displayed[7].Unit;
            Joint right=Joint.Cross(displayed[6],front).Unit;
            if(right.Length>.99f && front.Length>.99f) {
                Joint up=Joint.Cross(front,right);
                float focus=Attention*(1-amount);
                float c=(float)Math.Cos(neckYaw*focus),s=(float)Math.Sin(neckYaw*focus);
                Joint turned=front*c+right*s;
                displayed[5]=(right*c-front*s)*.8f;
                c=(float)Math.Cos(neckPitch*focus); s=(float)Math.Sin(neckPitch*focus);
                displayed[6]=(up*c-turned*s)*.8f;
                displayed[7]=(turned*c+up*s)*.8f;
                float roll=(float)(neckRoll*focus);
                if(Math.Abs(roll)>1e-4f) {
                    float rc=(float)Math.Cos(roll),rs=(float)Math.Sin(roll);
                    Joint r5=displayed[5],r6=displayed[6];
                    displayed[5]=r5*rc+r6*rs;
                    displayed[6]=r6*rc-r5*rs;
                }
            }
            float earGain=Meow>.05f?.07f:.11f;
            displayed[EarStart].Y+=earGain*Math.Max(0,ear);
            displayed[EarStart+1].Y+=earGain*Math.Max(0,-ear);
            if(!bongoPoseActive) {
                ApplyLivelinessPose(ref expression);
                ExcitedPose();
                if(breed.Kind!=AnimalKind.Cat) PoseAnimalTail(displayed);
            }
            return displayed;
        }
    }

    sealed partial class Renderer
    {
        // A small patch tangent to the skull. Each stroke is projected back
        // onto the ellipsoid so it foreshortens and disappears at the cheek.
        struct FacePatch
        {
            public Joint center,right,up;
            public float facing;
        }

        Joint Surface(Joint p)
        {
            return p*(1f/(float)Math.Sqrt(Sq(p.X/breed.SkullX)+Sq(p.Y/breed.SkullY)+Sq(p.Z/breed.SkullZ)));
        }

        Joint HeadVector(Joint v) { return j[5]*v.X+j[6]*v.Y+j[7]*v.Z; }

        Joint Normal(Joint v)
        {
            return new Joint(v.X/(breed.SkullX*breed.SkullX),v.Y/(breed.SkullY*breed.SkullY),v.Z/(breed.SkullZ*breed.SkullZ));
        }

        FacePatch Patch(double az,double elevation)
        {
            float c=(float)Math.Cos(elevation);
            Joint v=Surface(new Joint((float)Math.Sin(az)*c,(float)Math.Sin(elevation),(float)Math.Cos(az)*c));
            Joint normal=Normal(v).Unit;
            Joint right=new Joint(normal.Z,0,-normal.X).Unit;
            Joint up=new Joint(normal.Y*right.Z,normal.Z*right.X-normal.X*right.Z,-normal.Y*right.X);
            return new FacePatch { center=v,right=right,up=up,facing=Z(HeadVector(normal))/.8f };
        }

        bool FacePoint(FacePatch patch,float x,float y,bool connect)
        {
            Joint q=Surface(patch.center+patch.right*x+patch.up*y);
            Joint p=j[4]+HeadVector(q);
            float py=Y(p);
            int col=(int)(Ox+p.X),row=(int)(Oy+py);
            if(col<0 || col>=W || row<0 || row>=H || owner[row*W+col]!=6 ||
               Z(HeadVector(Normal(q)))<.002f) return false;
            if(connect) path.LineTo(p.X,py); else path.MoveTo(p.X,py);
            return true;
        }

        bool FacePointUnclipped(FacePatch patch,float x,float y,bool connect)
        {
            Joint q=Surface(patch.center+patch.right*x+patch.up*y);
            Joint p=j[4]+HeadVector(q);
            float py=Y(p);
            if(Z(HeadVector(Normal(q)))<-.15f) return false;
            if(connect) path.LineTo(p.X,py); else path.MoveTo(p.X,py);
            return true;
        }

        void DrawEyeOval(SKCanvas g,FacePatch patch,float cx,float cy,float rx,float ry,SKColor color)
        {
            path.Rewind();
            bool prev=false;
            int pts=0;
            for(int i=0;i<=16;i++) {
                double a=i*Math.PI/8;
                prev=FacePointUnclipped(patch,cx+(float)Math.Cos(a)*rx,cy+(float)Math.Sin(a)*ry,prev);
                if(prev) pts++;
            }
            if(pts<4) return;
            path.Close();
            fx.Style=SKPaintStyle.Fill;
            fx.Color=color;
            g.DrawPath(path,fx);
        }

        void DrawEyeDot(SKCanvas g,FacePatch patch,float cx,float cy,float rx,float ry,SKColor color)
        {
            path.Rewind();
            bool prev=false;
            int pts=0;
            for(int i=0;i<=12;i++) {
                double a=i*Math.PI/6;
                prev=FacePoint(patch,cx+(float)Math.Cos(a)*rx,cy+(float)Math.Sin(a)*ry,prev);
                if(prev) pts++;
            }
            if(pts<4) return;
            path.Close();
            fx.Style=SKPaintStyle.Fill;
            fx.Color=color;
            g.DrawPath(path,fx);
        }

        void Eye(SKCanvas g,int sign,Motion pose,Joint expression)
        {
            float happy=expression.X,dizzy=pose.Dizzy;
            float baseGaze=pose.Attention*(1-happy)*(1-pose.Meow)*Motion.EyeTravel;
            // Socket tracks modestly while pupil shifts independently inside socket for real living eye contact!
            FacePatch patch=Patch(sign*.485+pose.GazeX*baseGaze*.65f,.115+pose.GazeY*baseGaze*.65f);
            if(patch.facing<.08f) return;
            float thickness=dizzy>.5f?.92f:1+.12f*happy;
            float alphaF=Clamp((patch.facing-.08f)/.18f,0,1);
            byte alpha=(byte)(255*alphaF);
            float open=Clamp(pose.LiveOpen,0,1.25f),lid=Math.Min(1,open);
            float closedMix=Clamp(Math.Max(happy*1.2f,(.24f-lid)/.24f),0,1);
            float top=lid>.12f?Lerp(.3f,1,(lid-.12f)/.88f):Lerp(-.5f,.3f,lid/.12f);
            float bottom=Lerp(-.5f,-1,Math.Min(1,lid/.3f));
            if(open>1) { top=open; bottom=-open; }
            top=Lerp(top,.62f,happy); bottom=Lerp(bottom,.62f,happy);
            float offset=Lerp(1.2f*(1-lid),-2,happy);
            float radius=(breed.Kind==AnimalKind.Hamster?6.05f:6.35f)*(1-.25f*Math.Min(1,2*dizzy));
            float yScale=closedMix<.5f?1.05f:1f;

            // Build outer contour (dizzy spiral / closed smiling arc / open vertical-oval eye).
            path.Rewind();
            bool previous=false;
            int count=dizzy>.5f?44:32;
            int visiblePts=0;
            for(int i=0;i<=count;i++) {
                float t=(float)i/count;
                double a=t*Math.PI*2;
                float x,y;
                if(dizzy>.5f) {
                    a=a*2.15+expression.Z*sign;
                    float r=6.1f*(.06f+.94f*t);
                    x=(float)Math.Cos(a)*r*sign;
                    y=(float)Math.Sin(a)*r;
                } else {
                    float sin=(float)Math.Sin(a);
                    x=(float)Math.Cos(a)*radius*(1+.04f*Math.Max(happy,1-lid));
                    y=offset+radius*yScale*Math.Abs(sin)*(sin>0?top:bottom);
                }
                previous=(dizzy<=.5f && closedMix<.82f)?FacePointUnclipped(patch,x,y,previous):FacePoint(patch,x,y,previous);
                if(previous) visiblePts++;
            }

            if(dizzy<=.5f && closedMix<.82f && visiblePts>5) {
                path.Close();
                float fillF=1-closedMix*.90f;
                byte fillAlpha=(byte)(alpha*fillF);
                float dil=Clamp(pose.PupilDilation,.08f,1f);

                // Species-authentic rich glassy iris & pupil palette (kills flat/staring white dog/hamster/rabbit eyes).
                SKColor irisBase,irisTop,irisGlow,pupilCol;
                float pw,ph;
                if(breed.Kind==AnimalKind.Dog) {
                    irisBase=new SKColor(0x3A,0x24,0x1B);
                    irisTop=new SKColor(0x1C,0x10,0x0C);
                    irisGlow=new SKColor(0xD6,0x91,0x4D);
                    pupilCol=new SKColor(0x12,0x0B,0x09);
                    pw=radius*Lerp(.56f,.72f,dil);
                    ph=radius*Lerp(.62f,.76f,dil);
                } else if(breed.Kind==AnimalKind.Hamster) {
                    irisBase=new SKColor(0x22,0x17,0x16);
                    irisTop=new SKColor(0x0F,0x09,0x09);
                    irisGlow=new SKColor(0x88,0x5F,0x4E);
                    pupilCol=new SKColor(0x0B,0x07,0x08);
                    pw=radius*Lerp(.62f,.74f,dil);
                    ph=radius*Lerp(.64f,.76f,dil);
                } else if(breed.Kind==AnimalKind.Rabbit) {
                    irisBase=new SKColor(0x2A,0x29,0x3D);
                    irisTop=new SKColor(0x14,0x13,0x22);
                    irisGlow=new SKColor(0x9E,0xAE,0xDC);
                    pupilCol=new SKColor(0x10,0x0F,0x1B);
                    pw=radius*Lerp(.58f,.72f,dil);
                    ph=radius*Lerp(.62f,.75f,dil);
                } else {
                    irisBase=breed.Eye;
                    pupilCol=breed.HasPupil?breed.Pupil:new SKColor(12,10,16);
                    irisTop=MixColor(irisBase,pupilCol,.44f);
                    irisGlow=MixColor(irisBase,new SKColor(255,252,238),breed.Key=="black"?.52f:.46f);
                    // Preserve dynamic feline slit <-> boba hunter dilation!
                    pw=radius*Lerp(.24f,.72f,dil);
                    ph=radius*Lerp(.72f,.82f,dil);
                }

                // 1. Base iris fill.
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(irisBase.Red,irisBase.Green,irisBase.Blue,fillAlpha);
                g.DrawPath(path,fx);

                g.Save();
                g.ClipPath(path,SKClipOperation.Intersect,true);

                // 2. Upper-eyelid cast shadow (instant depth!).
                byte topA=(byte)(Math.Min(255,(int)(172*fillF*alphaF)));
                DrawEyeOval(g,patch,0,offset+radius*.58f,radius*1.18f,radius*.70f,
                    new SKColor(irisTop.Red,irisTop.Green,irisTop.Blue,topA));

                // 3. Luminous backlit lower refractive crescent (the watery "glass marble" core!).
                byte glowA=(byte)(Math.Min(255,(int)((breed.Kind==AnimalKind.Hamster?182:212)*fillF*alphaF)));
                DrawEyeOval(g,patch,0,offset-radius*.40f,radius*.78f,radius*.49f,
                    new SKColor(irisGlow.Red,irisGlow.Green,irisGlow.Blue,glowA));

                // 4. Independent gaze-tracking pupil inside eye socket.
                float pShiftX=Clamp(pose.GazeX,-1f,1f)*radius*.20f;
                float pShiftY=Clamp(pose.GazeY,-1f,1f)*radius*.14f;
                DrawEyeOval(g,patch,pShiftX,offset+pShiftY,pw,ph,
                    new SKColor(pupilCol.Red,pupilCol.Green,pupilCol.Blue,fillAlpha));

                // 5. Crisp twin catchlights locked to top-left light source + excitement micro-glint.
                // Stays brightly lit during mild smiles; smoothly fades only on real squint/blink.
                if(happy<.60f && open>.46f) {
                    float spec=Clamp((.60f-happy)/.22f,0,1)*Clamp((open-.46f)/.20f,0,1)*alphaF;
                    byte s1=(byte)(248*spec);
                    byte s2=(byte)(198*spec);
                    // Primary bright top-left highlight (still crisp at 1:1 desktop scale!).
                    DrawEyeOval(g,patch,-radius*.29f,offset+radius*.30f,1.92f,1.76f,new SKColor(255,255,255,s1));
                    // Secondary opposing lower-right caustic bounce.
                    DrawEyeOval(g,patch,radius*.31f,offset-radius*.30f,1.02f,.94f,new SKColor(255,255,255,s2));
                    // Soft warm glint when excited/hunting/petting/high-APM typing.
                    if(dil>.70f) {
                        float gAmt=Clamp((dil-.70f)/.18f,0,1)*spec;
                        DrawEyeOval(g,patch,radius*.25f,offset+radius*.24f,.72f,.72f,
                            new SKColor(255,252,224,(byte)(218*gAmt)));
                    }
                }
                g.Restore();

                // 6. Upper-bold / lower-soft expressive contour (replaces rigid goggles circle).
                SKColor softLimb=breed.Key=="black"
                    ? new SKColor(breed.Eye.Red,breed.Eye.Green,breed.Eye.Blue,(byte)(alpha*.88f))
                    : new SKColor(irisTop.Red,irisTop.Green,irisTop.Blue,(byte)(alpha*.72f));
                eye.Color=softLimb;
                eye.StrokeWidth=Math.Max(.65f/scale,.75f*(.55f+.45f*Math.Min(1,patch.facing*1.15f)));
                path.Rewind();
                previous=false;
                for(int i=0;i<=count;i++) {
                    double a=(float)i/count*Math.PI*2;
                    float sin=(float)Math.Sin(a);
                    float x=(float)Math.Cos(a)*radius*(1+.04f*Math.Max(happy,1-lid));
                    float y=offset+radius*yScale*Math.Abs(sin)*(sin>0?top:bottom);
                    previous=FacePointUnclipped(patch,x,y,previous);
                }
                g.DrawPath(path,eye);

                // Bold expressive upper eyelid lash arc (angles 12..168 deg).
                SKColor lashCol=breed.Key=="black"
                    ? new SKColor(breed.Eye.Red,breed.Eye.Green,breed.Eye.Blue,alpha)
                    : new SKColor(breed.Lid.Red,breed.Lid.Green,breed.Lid.Blue,alpha);
                eye.Color=lashCol;
                eye.StrokeWidth=Math.Max(1.05f/scale,1.65f*thickness*(.55f+.45f*Math.Min(1,patch.facing*1.15f)));
                path.Rewind();
                previous=false;
                for(int i=0;i<=18;i++) {
                    double a=(12.0+i*(156.0/18.0))*Math.PI/180.0;
                    float sin=(float)Math.Sin(a);
                    float x=(float)Math.Cos(a)*radius*(1+.04f*Math.Max(happy,1-lid));
                    float y=offset+radius*yScale*sin*top;
                    previous=FacePointUnclipped(patch,x,y,previous);
                }
                g.DrawPath(path,eye);
                return;
            }

            // Dizzy spirals / smiling ^ ^ arcs / sleeping closed eyelids.
            SKColor ringBase=dizzy>.5f?(breed.LightFace?breed.Lid:breed.Eye):MixColor(breed.Eye,breed.Lid,breed.HasPupil?Clamp(.38f+.62f*closedMix,0,1):closedMix);
            eye.Color=new SKColor(ringBase.Red,ringBase.Green,ringBase.Blue,alpha);
            eye.StrokeWidth=Math.Max(.95f/scale,1.5f*thickness*(.45f+.55f*Math.Min(1,patch.facing*1.15f)));
            g.DrawPath(path,eye);
        }

        static SKColor MixColor(SKColor a,SKColor b,float t)
        {
            return new SKColor(
                (byte)(a.Red+(b.Red-a.Red)*t),
                (byte)(a.Green+(b.Green-a.Green)*t),
                (byte)(a.Blue+(b.Blue-a.Blue)*t));
        }

        void Mouth(SKCanvas g,float open)
        {
            if(open<.03f) return;
            FacePatch patch=Patch(0,-.3);
            if(patch.facing<.06f) return;
            byte alpha=(byte)(255*Clamp((patch.facing-.06f)/.18f,0,1));
            float w=2.8f+5.2f*(float)Math.Sqrt(Math.Min(1,open)),h=12.5f*open;
            fx.Style=SKPaintStyle.Fill;
            for(int part=0;part<2;part++) {
                path.Rewind();
                int points=0;
                for(int k=0;k<36;k++) {
                    double a=k*Math.PI/18;
                    float u=(float)Math.Cos(a),v=(float)Math.Sin(a);
                    float x,y;
                    if(part==0) {
                        x=u*w*(v<0?1-.1f*v*v:1);
                        y=3.2f-1.6f*open+v*(v>0?2.2f*open:h);
                    } else {
                        x=u*w*.62f;
                        y=3.2f-1.6f*open-h*.72f+v*h*(v>0?.26f:.2f);
                    }
                    if(FacePoint(patch,x,y,points!=0)) points++;
                }
                if(points<3) {
                    if(part==0) return;
                    continue;
                }
                path.Close();
                fx.Color=part==0?new SKColor(breed.Mouth.Red,breed.Mouth.Green,breed.Mouth.Blue,alpha):new SKColor(242,135,140,alpha);
                g.DrawPath(path,fx);
                if(part==0) { g.Save(); g.ClipPath(path,SKClipOperation.Intersect,true); }
            }
            if(open>.35f) {
                fx.Color=new SKColor(255,255,255,alpha);
                for(int sign=-1;sign<=1;sign+=2) {
                    path.Rewind();
                    if(!FacePoint(patch,sign*w*.74f,3.2f-.5f*open,false) ||
                       !FacePoint(patch,sign*w*.34f,3.2f+.3f*open,true) ||
                       !FacePoint(patch,sign*w*.52f,3.2f-4.2f*open,true)) continue;
                    path.Close();
                    g.DrawPath(path,fx);
                }
            }
            g.Restore();
        }
    }
}
