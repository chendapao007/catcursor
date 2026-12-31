using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using SkiaSharp;

namespace CatCursorLite
{
    sealed partial class Motion
    {
        double lastLeft=double.NegativeInfinity,meowStart=double.NegativeInfinity;
        double impactStart=double.NegativeInfinity,voiceAge;
        public float Meow,Impact;
        public int BubbleFrame;
        public string BubbleWord="MEOW!";
        readonly string[] replies={"MEOW!","NYA!","MEEP!","PURR~","HEY!","YAY!","PLAY?","HI!","MIAO~","MRRP?"};
        static readonly string[] chat={"MRRP?","PLAY?","MIAO~","HEY!","PURR~"};
        static readonly string[] greetings={"HI!","HEY!","NYA!","PURR~"};
        int replyIndex;
        double wordSince=double.NegativeInfinity;
        public Point ImpactPoint;
        public double ImpactYaw;
        public bool BothPaws;
        public int SoundMeowEvents { get; private set; }
        public int SoundSwatEvents { get; private set; }
        public int SoundTugStartEvents { get; private set; }
        public int SoundTugEndEvents { get; private set; }
        public int SoundPackEvents { get; private set; }
        public int SoundUnpackEvents { get; private set; }
        public int SoundTrillEvents { get; private set; }
        public int SoundChatterEvents { get; private set; }

        void ClearFeedback()
        {
            ClearExcitement();
            lastLeft=meowStart=impactStart=double.NegativeInfinity;
            wordSince=double.NegativeInfinity;
            Meow=Impact=0;
        }

        void IdleWord(string[] pool)
        {
            int last=Array.IndexOf(pool,BubbleWord);
            int i=random.Next(last<0?pool.Length:pool.Length-1);
            BubbleWord=pool[last>=0 && i>=last?i+1:i];
            wordSince=double.NegativeInfinity;
        }

        void NextReply()
        {
            // Shuffle without replacement. Each group starts with a different
            // word from the previous group, even after an idle greeting.
            if(replyIndex==replies.Length || (replyIndex==replies.Length-1 && replies[replyIndex]==BubbleWord))
                replyIndex=0;
            int i=random.Next(replyIndex,replies.Length);
            if(replies[i]==BubbleWord && replyIndex+1<replies.Length)
                i=i+1<replies.Length?i+1:replyIndex;
            BubbleWord=replies[i];
            replies[i]=replies[replyIndex];
            replies[replyIndex++]=BubbleWord;
        }

        void LeftDown(double now)
        {
            // Match the desktop host's non-overlapping double-click pairs.
            if(now-lastLeft>=.320) { lastLeft=now; return; }
            lastLeft=double.NegativeInfinity;
            // Repeated pairs still animate the mouth immediately, but give
            // the current caption enough time to be read before replacing it.
            if(now-wordSince>=.90) {
                NextReply();
                wordSince=now;
            }
            meowStart=now-1.1*(.03+.14*Meow);
            SoundMeowEvents++;
        }

        public void TriggerMeow(double now)
        {
            InterruptLife();
            if(Stunned) return;
            NextReply();
            wordSince=now;
            meowStart=now-1.1*(.03+.14*Meow);
            SoundMeowEvents++;
            NudgeMoodInteraction(.06,.08);
        }

        void Land(double now)
        {
            Hits++;
            SoundSwatEvents++;
            hitTime=impactStart=now;
            Impact=1;
            ImpactPoint=strike.At;
            ImpactYaw=strikeYaw;
            BothPaws=strike.Paw==2;
        }

        void UpdateFeedback(double now)
        {
            voiceAge=now-meowStart;
            double t=voiceAge/1.1;
            Meow=(float)(Smooth((t-.03)/.14)*(1-Smooth((t-.72)/.23)));
            if(Meow>0) BubbleFrame=(int)(voiceAge*7)%3;
            // The paw clip decays over 0.36 clip units after ground contact.
            double remaining=1-(now-impactStart)*2.65/.36;
            Impact=remaining>0?(float)Math.Pow(remaining,1.4):0;
        }
    }

    sealed partial class Renderer
    {
        struct Mark
        {
            public SKPath Path;
            public int Part;
            public string Word;
            public bool Black;
            public float Width;
        }

        readonly SKPaint fx=new SKPaint {IsAntialias=true,StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
        static readonly float[] StageBaseXs={-76f,76f};
        static readonly float[] StageAmps={24f,24f};
        static readonly float[] StagePhs={0f,(float)Math.PI};
        static readonly float[] StageCOffsets={0f,2f};
        static readonly float[] StageSparkX={-54f,56f};
        static readonly float[] StageSparkY={-10f,-16f};
        static readonly float[] StageSparkS={5.2f,4.4f};
        static readonly float[] Stop2={0f,1f};
        static readonly float[] Stop3={0f,.54f,1f};
        static readonly float[] Stop3Half={0f,.5f,1f};
        static readonly float[] Stop4={0f,.30f,.80f,1f};
        static readonly float[] Stop5={0f,.22f,.5f,.78f,1f};
        readonly SKColor[] grad2=new SKColor[2];
        readonly SKColor[] grad3=new SKColor[3];
        readonly SKColor[] grad4=new SKColor[4];
        readonly SKColor[] grad5=new SKColor[5];
        readonly SKPoint[] rollPts=new SKPoint[13];
        readonly float[] rollDepths=new float[13];
        readonly float[] rollNormX=new float[13];
        readonly float[] rollNormY=new float[13];
        readonly float[] rollHalfW=new float[13];
        Mark[][] bubbles;
        SKFont callFont;
        float originX,originY;

        // Only the body field can trigger avoidance. Shadows, impact lines
        // and speech bubbles share the sprite but are not part of the pet.
        public bool OnBody(float x,float y)
        {
            int col=(int)Math.Round((x-originX)/scale+Ox);
            int row=(int)Math.Round((y-originY)/scale+Oy);
            return col>=0 && col<W && row>=0 && row<H && field[row*W+col]>-2.5f;
        }

        static Mark[][] ReadBubbles()
        {
            var frames=new Mark[3][];
            using(var r=new BinaryReader(typeof(Renderer).Assembly.GetManifestResourceStream("feedback")))
            using(var p=new SKPath()) {
                var words=new string[r.ReadByte()];
                for(int k=0;k<words.Length;k++) words[k]=r.ReadString();
                for(int i=0;i<frames.Length;i++) {
                    var marks=new List<Mark>();
                    int op;
                    while((op=(int)r.ReadSingle())!=0) {
                        switch(op) {
                        case 1: p.Rewind(); break;
                        case 2: p.MoveTo(r.ReadSingle(),r.ReadSingle()); break;
                        case 3: p.LineTo(r.ReadSingle(),r.ReadSingle()); break;
                        case 4: p.QuadTo(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()); break;
                        case 5: p.Close(); break;
                        case 6: p.AddCircle(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()); break;
                        case 7:
                            int part=(int)r.ReadSingle();
                            marks.Add(new Mark { Path=new SKPath(p), Part=part, Word=part<3?null:words[part-3],
                                Black=r.ReadSingle()>0, Width=r.ReadSingle() });
                            break;
                        default: throw new InvalidDataException("Unknown bubble path command");
                        }
                    }
                    frames[i]=marks.ToArray();
                }
            }
            return frames;
        }

        void DrawImpact(SKCanvas g,Motion pose)
        {
            float power=pose.Impact;
            if(power<.01f) return;
            float radius=(pose.BothPaws?17:11)+(1-power)*7;
            float length=(3+power*5)*(pose.BothPaws?1.15f:1);
            float x=(float)((pose.ImpactPoint.X-pose.X)/scale);
            float y=(float)((pose.ImpactPoint.Y-pose.Y)/scale);
            // Five projected rays on the floor. Their center is fixed at the
            // clicked desktop point, even if pursuit resumes before fade-out.
            path.Rewind();
            for(int i=-2;i<=2;i++) {
                double a=pose.ImpactYaw+i*.62;
                float dx=(float)Math.Sin(a),dy=(float)Math.Cos(a)*S;
                float end=radius+length*((i&1)==0?1:.6f);
                path.MoveTo(x+radius*dx,y+radius*dy);
                path.LineTo(x+end*dx,y+end*dy);
            }
            byte alpha=(byte)(255*Math.Min(1,power*1.8f));
            fx.Style=SKPaintStyle.Stroke;
            fx.StrokeWidth=4.4f;
            fx.Color=new SKColor(246,246,243,alpha);
            g.DrawPath(path,fx);
            fx.StrokeWidth=2;
            fx.Color=new SKColor(43,43,43,alpha);
            g.DrawPath(path,fx);
        }

        static float Clamp(float n,float lo,float hi) { return Math.Max(lo,Math.Min(hi,n)); }

        float TopEarY()
        {
            return Math.Min(Y(new EarFrame(j,0).Tip),Y(new EarFrame(j,1).Tip))-(breed.Kind==AnimalKind.Rabbit?12f:0f);
        }

        static bool IsCatOnlyWord(string w)
        {
            return w=="PURR~" || w=="NYA!" || w=="MIAO~" || w=="MRRP?" || w=="MEOW!" || w=="MEEP!";
        }

        void DrawBubble(SKCanvas g,Motion pose)
        {
            float amount=Math.Max(Math.Max(pose.Meow,pose.LifeFx.Z),pose.ExtraBubble);
            if(amount<=.05f) return;
            if(bubbles==null) bubbles=ReadBubbles();
            float zoom=.35f+.65f*amount;
            float side=Clamp(j[7].X*1.5f/.8f,-1,1);
            float hx=j[4].X,hy=Y(j[4]);
            var view=g.LocalClipBounds;
            float x=hx+24*side,y=hy-57.5f;
            // Leave room for the two dots below the bubble and the white
            // outline of the higher ear, including during a tilted meow.
            float top=TopEarY();
            y=Math.Min(y,top-6-30*zoom);
            // At the top edge, move to the open side of the head.
            if(y<view.Top+18) {
                float sign=side<0?-1:1;
                if((sign>0?view.Right-hx:hx-view.Left)<100) sign=-sign;
                float t=Clamp((view.Top+18-y)/18,0,1);
                x=Lerp(x,hx+sign*64,t*t*(3-2*t));
                y=view.Top+18;
            }
            x=Clamp(x,view.Left+40,view.Right-40);
            float toward=Clamp(hx+5*side-x,-40,40);
            // If the monitor forces the bubble sideways, keep the dots
            // closer to it instead of trailing them across an ear.
            toward*=1-.55f*Clamp((y+30*zoom-top+6)/16,0,1);
            float fade=Clamp((amount-.05f)/.35f,0,1);
            byte alpha=(byte)(255*fade*fade*(3-2*fade));
            g.Save();
            g.Translate(x,y);
            g.Scale(zoom);
            bool animalCall=breed.Kind!=AnimalKind.Cat &&
                (Math.Max(pose.Meow,pose.LifeFx.Z)>.05f || (pose.ExtraBubble>.05f && IsCatOnlyWord(pose.BubbleWord)));
            foreach(var mark in bubbles[pose.BubbleFrame]) {
                if(animalCall && mark.Word!=null) continue;
                if(mark.Word!=null && mark.Word!=pose.BubbleWord) continue;
                fx.Style=mark.Width==0?SKPaintStyle.Fill:SKPaintStyle.Stroke;
                fx.StrokeWidth=mark.Width;
                fx.Color=mark.Black?new SKColor(5,5,5,alpha):new SKColor(255,255,255,alpha);
                if(mark.Part>=2) g.DrawPath(mark.Path,fx);
                else {
                    g.Save();
                    g.Translate(toward*(mark.Part==0?.68f:.92f),-Math.Abs(toward)*.09f);
                    g.DrawPath(mark.Path,fx);
                    g.Restore();
                }
            }
            if(animalCall) {
                if(callFont==null) {
                    using(var type=SKTypeface.FromFamilyName("Segoe UI",SKFontStyle.Bold))
                        callFont=new SKFont(type,13);
                }
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(30,23,26,alpha);
                g.DrawText(pose.CallWord,0,4,SKTextAlign.Center,callFont,fx);
            }
            g.Restore();
        }

        void DrawIdleMarks(SKCanvas g,Motion pose)
        {
            bool petDoze=pose.PetStage3>.15f;
            bool petDeep=!petDoze && pose.LifeFx.Y<=.01f && pose.PetStage1>.15f;
            bool sleep=pose.LifeFx.Y>.01f;
            float amount=petDoze?Math.Max(pose.PetStage3,pose.HappyFx):(sleep?pose.LifeFx.Y:Math.Max(pose.LifeFx.X,pose.HappyFx));
            if(amount<=.01f) return;
            float sign=j[4].X>0?-1:1;
            int count=petDoze?4:(petDeep?5:3);
            for(int i=0;i<count;i++) {
                bool isZ=petDoze?(i%2==0):sleep;
                float t=(float)((pose.Time*(petDeep?.68:.6)+i/(double)count)%1);
                byte alpha=(byte)(235*Clamp(amount,0,1)*Math.Sin(Math.PI*t));
                float drift=petDeep?(float)(Math.Sin(t*Math.PI*2+i*1.7)*7.0):0f;
                float x=j[4].X+sign*(26+(petDeep?16:10)*t)+drift,y=Y(j[4])-11-(petDeep?38:30)*t;
                float r=(petDeep?(2.6f+(i%3)*.8f):3)+3*t;
                if(isZ && breed.Kind!=AnimalKind.Cat) {
                    x=j[4].X+sign*(5+9*t);
                    y=Math.Min(Y(j[0]),Y(j[4]))-26-25*t;
                }
                path.Rewind();
                if(isZ) {
                    path.MoveTo(x-r,y-r); path.LineTo(x+r,y-r);
                    path.LineTo(x-r,y+r); path.LineTo(x+r,y+r);
                } else {
                    path.MoveTo(x,y+r);
                    path.CubicTo(x-2*r,y-r*.3f,x-r*.6f,y-1.6f*r,x,y-r*.6f);
                    path.CubicTo(x+r*.6f,y-1.6f*r,x+2*r,y-r*.3f,x,y+r);
                    path.Close();
                }
                fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=4;
                fx.Color=new SKColor(255,255,253,alpha); g.DrawPath(path,fx);
                fx.Style=isZ?SKPaintStyle.Stroke:SKPaintStyle.Fill; fx.StrokeWidth=1.8f;
                fx.Color=isZ?new SKColor(55,53,56,alpha):(petDoze?new SKColor(238,114,130,alpha):new SKColor(234,103,112,alpha));
                g.DrawPath(path,fx);
            }
        }

        Joint BrakeDustAnchor(float dx,float dy,out bool sideways)
        {
            Joint bodyFwd=j[2]-j[0];
            float bLen=(float)Math.Sqrt(bodyFwd.X*bodyFwd.X+bodyFwd.Z*bodyFwd.Z);
            float align=bLen>1f?(dx*bodyFwd.X+dy*bodyFwd.Z)/bLen:1f;
            sideways=Math.Abs(align)<.25f && breed.Kind!=AnimalKind.Cat;
            if(sideways) return (j[11]+j[16]+j[21]+j[26])*.25f;
            if(align<-.25f) return (j[21]+j[26])*.5f;
            return (j[11]+j[16])*.5f;
        }

        bool BrakeDustInFront(Motion pose)
        {
            if(pose.BrakeFx<.02f) return true;
            double len=Math.Sqrt(pose.BrakeDirX*pose.BrakeDirX+pose.BrakeDirY*pose.BrakeDirY);
            if(len<.001) return true;
            float dx=(float)(pose.BrakeDirX/len),dy=(float)(pose.BrakeDirY/len);
            bool sideways;
            Joint leadPaws=BrakeDustAnchor(dx,dy,out sideways);
            Joint torso=(j[0]+j[2])*.5f;
            // Whenever the cat brakes upward/away from the camera (or anchor paws sit behind torso),
            // render ground dust strictly behind the cat silhouette so it never clips over the back.
            return dy>-.12f && leadPaws.Z>=torso.Z-4f;
        }

        void DrawBrakeDust(SKCanvas g,Motion pose)
        {
            float power=pose.BrakeFx;
            if(power<.02f) return;
            double len=Math.Sqrt(pose.BrakeDirX*pose.BrakeDirX+pose.BrakeDirY*pose.BrakeDirY);
            if(len<.001) return;
            float dx=(float)(pose.BrakeDirX/len),dy=(float)(pose.BrakeDirY/len);
            float nx=-dy,ny=dx;
            float up=Clamp((-dy-.12f)/.58f,0,1);
            byte alpha=(byte)(225*Clamp(power,0,1));
            path.Rewind();
            bool sideways;
            Joint leadPaws=BrakeDustAnchor(dx,dy,out sideways);
            float push=sideways?15f:11f;
            float cx=leadPaws.X+dx*push,cy=leadPaws.Z*S+dy*5+2+up*5.5f;
            float spread=5.8f+14.0f*up;
            for(int i=-1;i<=1;i++) {
                if(i==0 && up>.45f) continue;
                float ox=cx+nx*(i*spread)+dx*(Math.Abs(i)*-2.5f);
                float oy=cy+ny*(i*3.0f)-Math.Abs(i)*1.2f;
                float seg=5.5f+5.0f*power;
                float flare=1.6f+4.2f*up;
                path.MoveTo(ox,oy);
                path.QuadTo(ox+dx*seg*.55f+nx*(i*flare),oy+dy*seg*.28f-2.2f*power,
                            ox+dx*seg+nx*(i*flare*.95f),oy+dy*seg*.45f-3.2f*power);
            }
            fx.Style=SKPaintStyle.Stroke;
            fx.StrokeWidth=3.8f;
            fx.Color=new SKColor(246,246,243,alpha);
            g.DrawPath(path,fx);
            fx.StrokeWidth=1.7f;
            fx.Color=new SKColor(58,56,60,alpha);
            g.DrawPath(path,fx);
        }

        void DrawAlertMark(SKCanvas g,Motion pose)
        {
            float amount=pose.AlertFx;
            if(amount<.02f) return;
            float side=Clamp(j[7].X*1.5f/.8f,-1,1);
            if(Math.Abs(side)<.25f) side=1;
            // Place '!' on the open side away from an active speech bubble so they never overlap.
            if(Math.Max(Math.Max(pose.Meow,pose.LifeFx.Z),pose.ExtraBubble)>.1f) side=-side;
            float top=TopEarY();
            float x=j[4].X+19*side,y=Math.Min(Y(j[4])-38,top-10);
            var view=g.LocalClipBounds;
            x=Clamp(x,view.Left+16,view.Right-16);
            y=Clamp(y,view.Top+18,view.Bottom-16);
            float zoom=.55f+.45f*amount;
            byte alpha=(byte)(245*Clamp(amount*1.35f,0,1));
            g.Save();
            g.Translate(x,y);
            g.Scale(zoom);
            g.RotateDegrees(side*8);
            path.Rewind();
            path.MoveTo(0,-10);
            path.LineTo(0,-1.5f);
            fx.Style=SKPaintStyle.Stroke;
            fx.StrokeWidth=5.2f;
            fx.Color=new SKColor(255,255,253,alpha);
            g.DrawPath(path,fx);
            g.DrawCircle(0,3.8f,2.6f,fx);
            fx.StrokeWidth=2.4f;
            fx.Color=new SKColor(234,179,48,alpha);
            g.DrawPath(path,fx);
            fx.Style=SKPaintStyle.Fill;
            g.DrawCircle(0,3.8f,1.65f,fx);
            g.Restore();
        }

        void DrawControlMarks(SKCanvas g,Motion pose)
        {
            // 1. Minimalist golden '?' curiosity mark when peeking at a Hyperlink / Tab
            float qAmt=pose.LinkQuestionFx;
            if(qAmt>.02f && pose.AlertFx<.1f) {
                float side=Clamp(j[7].X*1.5f/.8f,-1,1);
                if(Math.Abs(side)<.25f) side=1;
                if(Math.Max(Math.Max(pose.Meow,pose.LifeFx.Z),pose.ExtraBubble)>.1f) side=-side;
                float top=TopEarY();
                float x=j[4].X+20*side, y=Math.Min(Y(j[4])-38,top-10);
                var view=g.LocalClipBounds;
                x=Clamp(x,view.Left+16,view.Right-16);
                y=Clamp(y,view.Top+18,view.Bottom-16);
                float zoom=.55f+.45f*qAmt;
                byte alpha=(byte)(245*Clamp(qAmt*1.35f,0,1));
                g.Save();
                g.Translate(x,y-(float)Math.Sin(pose.Time*4.5)*1.2f);
                g.Scale(zoom);
                g.RotateDegrees(side*7);
                path.Rewind();
                path.MoveTo(-3.2f,-6.8f);
                path.CubicTo(-3.2f,-11.2f,3.8f,-11.2f,3.8f,-6.8f);
                path.CubicTo(3.8f,-3.6f,0f,-3.5f,0f,-.6f);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=4.8f;
                fx.Color=new SKColor(255,255,253,alpha);
                g.DrawPath(path,fx);
                g.DrawCircle(0,3.8f,2.4f,fx);
                fx.StrokeWidth=2.2f;
                fx.Color=new SKColor(234,179,48,alpha);
                g.DrawPath(path,fx);
                fx.Style=SKPaintStyle.Fill;
                g.DrawCircle(0,3.8f,1.5f,fx);
                g.Restore();
            }

            // 2. Subtle pulsing '• • •' typing companion pill while the user types in an Input field
            float tAmt=(pose.ActiveControl==ControlKind.Input || pose.TypingAvoiding)
                ? pose.TypingEnergy*Math.Max(pose.ControlBlend,pose.TypingAvoiding?1f:0f) : 0;
            bool bubbleBusy=Math.Max(Math.Max(pose.Meow,pose.LifeFx.Z),pose.ExtraBubble)>.1f;
            if(tAmt>.08f && !bubbleBusy) {
                float side=Clamp(j[7].X*1.5f/.8f,-1,1);
                if(Math.Abs(side)<.2f) side=1;
                float top=TopEarY();
                float x=j[4].X+21*side, y=Math.Min(Y(j[4])-38,top-11);
                var view=g.LocalClipBounds;
                x=Clamp(x,view.Left+22,view.Right-22);
                y=Clamp(y,view.Top+16,view.Bottom-16);
                float fade=Smooth01((tAmt-.08f)/.30f);
                byte alpha=(byte)(238*fade);
                g.Save();
                g.Translate(x,y);
                g.Scale(.80f+.20f*fade);
                var pill=new SKRect(-13.5f,-6.5f,13.5f,6.5f);
                fx.Style=SKPaintStyle.StrokeAndFill;
                fx.StrokeWidth=3.4f;
                fx.Color=new SKColor(255,255,253,alpha);
                g.DrawRoundRect(pill,6.5f,6.5f,fx);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.45f;
                fx.Color=new SKColor(46,44,50,alpha);
                g.DrawRoundRect(pill,6.5f,6.5f,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(46,44,50,alpha);
                for(int i=0;i<3;i++) {
                    float bob=(float)Math.Sin(pose.TypingDotsPhase*5.2-i*1.15)*1.8f;
                    g.DrawCircle(-6.2f+i*6.2f,-Math.Max(0,bob),1.65f,fx);
                }
                g.Restore();
            }
            DrawMusicNotes(g,pose);
        }

        // True 3D depth-sorted tapered speed ribbons orbiting the rolling plane.
        // Matches RollFxTurnU directly (0->1 forward, 1->0 backward) with zero double-negation,
        // proper yaw orientation across all view angles, front/back occlusion, and ear clearance.
        void DrawRollArcs(SKCanvas g,Motion pose,bool inFront)
        {
            float amt=pose.RollFx;
            if(amt<.08f || pose.Dizzy>.2f) return;
            double u=pose.RollFxTurnU;
            double theta;
            if(breed.Kind==AnimalKind.Cat) {
                double baseTheta=2.0*Math.PI*u;
                double deltaPitch=-2.0*Math.PI*.048*Math.Sin(baseTheta)*pose.RollFxWeight;
                theta=baseTheta+deltaPitch;
            } else {
                double su=u*u*(3.0-2.0*u);
                theta=2.0*Math.PI*su;
            }
            float cyA=(float)Math.Cos(pose.RollFxAngle),syA=(float)Math.Sin(pose.RollFxAngle);
            Joint fwd=new Joint(syA,0f,cyA);
            Joint side=new Joint(cyA,0f,-syA);
            Joint up=new Joint(0f,1f,0f);
            Joint rollFwd=breed.Kind==AnimalKind.Cat?fwd:new Joint(-side.X,0f,-side.Z);
            Joint rollAxis=breed.Kind==AnimalKind.Cat?side:fwd;

            Joint center=(j[0]+j[2]+j[4])*(1f/3f);
            float centerDepth=Z(center);
            float edgeOn=Math.Abs(rollAxis.X);
            float eo=edgeOn*edgeOn*(3f-2f*edgeOn);
            float fade=Clamp((amt-.08f)/.42f,0,1);
            byte haloA=(byte)(215*fade),coreA=(byte)(172*fade);
            int dir=pose.RollFxDir>=0?1:-1;

            const int N=12;
            SKPoint[] pts=rollPts;
            float[] depths=rollDepths;
            float[] normX=rollNormX;
            float[] normY=rollNormY;
            float[] halfW=rollHalfW;

            double phaseGap=Math.PI*(1.0-.48*eo);
            for(int i=0;i<2;i++) {
                float r=i==0?Lerp(39.0f,33.5f,eo):Lerp(44.5f,36.8f,eo);
                float flank=(i==0?1f:-1f)*Lerp(4.0f,26.5f,eo);
                double phiHead=theta+(i==0?0.22*dir:phaseGap+0.22*dir);
                double arcSpan=i==0?Lerp(1.26f,1.48f,eo):Lerp(1.00f,1.24f,eo);
                float depthSum=0f,weightSum=0f,projLen=0f;
                for(int k=0;k<=N;k++) {
                    float s=k/(float)N;
                    double phi=phiHead-dir*arcSpan*s;
                    float bow=(i==0?1f:-1f)*eo*4.5f*(float)Math.Abs(Math.Sin(phi+.384));
                    float flankK=flank+bow;
                    Joint p3=center+rollFwd*(float)(r*Math.Sin(phi))+up*(float)(r*Math.Cos(phi))+rollAxis*flankK;
                    pts[k]=new SKPoint(p3.X,Y(p3));
                    depths[k]=Z(p3);
                    if(k>0) {
                        float sx=pts[k].X-pts[k-1].X,sy=pts[k].Y-pts[k-1].Y;
                        projLen+=(float)Math.Sqrt(sx*sx+sy*sy);
                    }
                    if(s<=.70f) {
                        float dw=1f-s*.5f;
                        depthSum+=depths[k]*dw;
                        weightSum+=dw;
                    }
                }
                float avgDepth=weightSum>0f?depthSum/weightSum:centerDepth;
                bool ribbonFront=edgeOn<.32f || avgDepth>=centerDepth;
                if(ribbonFront!=inFront) continue;

                float chordX=pts[N].X-pts[0].X,chordY=pts[N].Y-pts[0].Y;
                float chordLen=(float)Math.Sqrt(chordX*chordX+chordY*chordY);
                float visSpan=Math.Min(projLen,chordLen);
                float lenFade=Clamp((visSpan-12f)/14f,0f,1f);
                if(lenFade<=.02f) continue;
                byte rHaloA=(byte)(haloA*lenFade),rCoreA=(byte)(coreA*lenFade);

                float maxW=(i==0?1.85f:1.45f)*(.72f+.28f*fade);
                float lastNx=0f,lastNy=-1f;
                for(int k=0;k<=N;k++) {
                    float s=k/(float)N;
                    int p0=Math.Max(0,k-1),p1=Math.Min(N,k+1);
                    float tx=pts[p1].X-pts[p0].X,ty=pts[p1].Y-pts[p0].Y;
                    float tLen=(float)Math.Sqrt(tx*tx+ty*ty);
                    if(tLen>1e-4f) {
                        lastNx=-ty/tLen;
                        lastNy=tx/tLen;
                    } else {
                        float rx=pts[k].X-center.X,ry=pts[k].Y-Y(center);
                        float rLen=(float)Math.Sqrt(rx*rx+ry*ry);
                        if(rLen>1e-4f) { lastNx=rx/rLen; lastNy=ry/rLen; }
                    }
                    normX[k]=lastNx; normY[k]=lastNy;
                    float headNose=s<.14f?(float)Math.Sqrt(Math.Sin((s/.14f)*(Math.PI*.5))):1f;
                    float tailFade=(float)Math.Pow(1f-s,1.35);
                    halfW[k]=maxW*headNose*tailFade;
                }

                path.Rewind();
                path.MoveTo(pts[0].X+normX[0]*halfW[0],pts[0].Y+normY[0]*halfW[0]);
                for(int k=1;k<N;k++) {
                    float dxP=pts[k].X-pts[k-1].X,dyP=pts[k].Y-pts[k-1].Y;
                    if(dxP*dxP+dyP*dyP<1e-6f) continue;
                    path.LineTo(pts[k].X+normX[k]*halfW[k],pts[k].Y+normY[k]*halfW[k]);
                }
                path.LineTo(pts[N].X,pts[N].Y);
                for(int k=N-1;k>=0;k--) {
                    if(k<N-1) {
                        float dxP=pts[k].X-pts[k+1].X,dyP=pts[k].Y-pts[k+1].Y;
                        if(dxP*dxP+dyP*dyP<1e-6f) continue;
                    }
                    path.LineTo(pts[k].X-normX[k]*halfW[k],pts[k].Y-normY[k]*halfW[k]);
                }
                path.Close();

                fx.Style=SKPaintStyle.StrokeAndFill;
                fx.StrokeWidth=2.6f;
                fx.Color=new SKColor(255,255,253,rHaloA);
                g.DrawPath(path,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(68,64,76,rCoreA);
                g.DrawPath(path,fx);
            }
        }

        static SKColor MusicStageColor(BreedSpec b,float shift,float offset,byte alpha)
        {
            SKColor c0,c1,c2;
            string key=b!=null?b.Key:"";
            if(key=="black" || key=="tuxedo") {
                c0=new SKColor(250,194,62); c1=new SKColor(255,222,126); c2=new SKColor(244,142,96);
            } else if(key=="ragdoll" || key=="silver") {
                c0=new SKColor(102,196,250); c1=new SKColor(178,144,248); c2=new SKColor(242,148,186);
            } else if(key=="orange" || key=="calico" || key=="golden" || key=="hamster") {
                c0=new SKColor(250,196,74); c1=new SKColor(246,126,144); c2=new SKColor(88,204,224);
            } else {
                c0=new SKColor(246,198,76); c1=new SKColor(244,128,152); c2=new SKColor(92,198,240);
            }
            float pos=(shift+offset)%3f;
            if(pos<0f) pos+=3f;
            int i0=(int)pos;
            float t=pos-i0;
            SKColor a=i0==0?c0:(i0==1?c1:c2);
            SKColor d=i0==0?c1:(i0==1?c2:c0);
            return new SKColor(
                (byte)Math.Round(a.Red+(d.Red-a.Red)*t),
                (byte)Math.Round(a.Green+(d.Green-a.Green)*t),
                (byte)Math.Round(a.Blue+(d.Blue-a.Blue)*t),
                alpha);
        }

        // Live stage lighting behind the pet during sustained idle music mode:
        // - Floor mode: 3 sweeping spotlight cones + dust motes + 22° perspective light pool + double halo + beat ripples + 16-bar radial EQ.
        // - Window-ledge mode: sweeping cones + flush neon top-border light strip + 14 upward-bouncing mini EQ bars.
        // All geometry stays strictly inside the transparent sprite envelope (zero square edge clipping).
        void DrawMusicStageBack(SKCanvas g,Motion pose)
        {
            if(pose.Pulling || pose.HandoffActive || pose.IconDragging || pose.Stunned) return;
            float energy=pose.MusicEnergy;
            float stage=pose.MusicStage*(1f-pose.Meow*.45f);
            if(energy<.18f && stage<.01f) return;

            bool onLedge=pose.WinPerchStage==WindowPerchStage.Perched;
            float beat=pose.MusicHaloPulse;
            float phase=pose.MusicPhase;
            float shift=pose.MusicBeatCount*.28f+(float)(pose.Time*.22);
            float haloA=Math.Max(Clamp((energy-.18f)/.42f,0,1)*.38f,stage);

            g.Save();
            try {
                // 1. Subtle ground/ledge breathing aura (even in Tier 1 light groove!)
                if(!onLedge) {
                    float rx=66f+beat*12f+stage*4f;
                    SKColor pc0=MusicStageColor(breed,shift,0f,(byte)(92*haloA+beat*56*stage));
                    SKColor pc1=MusicStageColor(breed,shift,1f,(byte)(52*haloA+beat*28*stage));
                    SKColor pc2=MusicStageColor(breed,shift,2f,0);
                    g.Save();
                    g.Translate(0f,1f);
                    g.Scale(1f,S);
                    grad3[0]=pc0; grad3[1]=pc1; grad3[2]=pc2;
                    using(var rShader=SKShader.CreateRadialGradient(new SKPoint(0,0),rx*1.32f,
                        grad3,Stop3,SKShaderTileMode.Clamp)) {
                        fx.Style=SKPaintStyle.Fill;
                        fx.Shader=rShader;
                        g.DrawCircle(0f,0f,rx*1.32f,fx);
                        fx.Shader=null;
                    }
                    g.Restore();
                }

                if(stage<=.02f) return;

                // 2. Two balanced feathered spotlight cones (nested soft outer feather + crisp inner core)
                float topY=-158f, botY=onLedge?2f:8f;
                for(int i=0;i<2;i++) {
                    float swing=(float)Math.Sin(phase*.5f+StagePhs[i])*StageAmps[i];
                    float sx=StageBaseXs[i]*.54f+swing*.28f;
                    float tx=swing*.66f;
                    byte basePeak=(byte)(Clamp(.15f+beat*.13f,0,.34f)*stage*255f);
                    // Nested feathered pass: outer wide soft cone (0.38x) + inner core cone (0.78x)
                    for(int pass=0;pass<2;pass++) {
                        float tw=(pass==0?30f:14f)+beat*(pass==0?10f:5f);
                        float bw=(pass==0?88f:50f)+beat*(pass==0?26f:16f);
                        byte peak=(byte)(basePeak*(pass==0?.38f:.78f));
                        grad4[0]=MusicStageColor(breed,shift,StageCOffsets[i],0);
                        grad4[1]=MusicStageColor(breed,shift,StageCOffsets[i],(byte)(peak*.72f));
                        grad4[2]=MusicStageColor(breed,shift,StageCOffsets[i],peak);
                        grad4[3]=grad4[0];
                        path.Rewind();
                        path.MoveTo(sx-tw*.5f,topY);
                        path.LineTo(sx+tw*.5f,topY);
                        path.LineTo(tx+bw*.5f,botY);
                        path.LineTo(tx-bw*.5f,botY);
                        path.Close();
                        using(var lShader=SKShader.CreateLinearGradient(new SKPoint(sx,topY),new SKPoint(tx,botY),
                            grad4,Stop4,SKShaderTileMode.Clamp)) {
                            fx.Style=SKPaintStyle.Fill;
                            fx.Shader=lShader;
                            g.DrawPath(path,fx);
                            fx.Shader=null;
                        }
                    }
                }

                // 3. Soft glowing dust motes (streamlined to 5 so pet remains the focal hero)
                for(int i=0;i<5;i++) {
                    float u=(float)((pose.Time*(.24+(i%3)*.06)+i*.20)%1.0);
                    float env=(float)Math.Sin(Math.PI*u);
                    float mx=(float)(Math.Sin(i*2.37+pose.Time*.55)*(38+(i%2)*26));
                    float my=-14f-u*120f;
                    float mr=1.4f+(i%2)*.55f+beat*.85f;
                    byte ma=(byte)(env*(130+beat*75)*stage);
                    if(ma<10) continue;
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=MusicStageColor(breed,shift,i*.6f,ma);
                    g.DrawCircle(mx,my,mr,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=.9f;
                    fx.Color=new SKColor(255,255,253,(byte)(ma*.72f));
                    g.DrawCircle(mx,my,mr,fx);
                }

                if(onLedge) {
                    // Window-ledge mode: slim neon top-border light bar + 14 REAL-SPECTRUM mini EQ bars
                    float barW=172f+beat*24f;
                    SKColor lc0=MusicStageColor(breed,shift,0f,(byte)(215*stage));
                    SKColor lc1=MusicStageColor(breed,shift,1f,(byte)(240*stage));
                    SKColor lc2=MusicStageColor(breed,shift,2f,(byte)(215*stage));
                    SKColor lc0z=MusicStageColor(breed,shift,0f,0);
                    SKColor lc2z=MusicStageColor(breed,shift,2f,0);
                    grad2[0]=MusicStageColor(breed,shift,1f,(byte)(96*stage+beat*56*stage));
                    grad2[1]=lc2z;
                    using(var barAura=SKShader.CreateRadialGradient(new SKPoint(0,0),barW*.55f,
                        grad2,Stop2,SKShaderTileMode.Clamp)) {
                        g.Save();
                        g.Scale(1f,.26f);
                        fx.Style=SKPaintStyle.Fill;
                        fx.Shader=barAura;
                        g.DrawCircle(0f,0f,barW*.55f,fx);
                        fx.Shader=null;
                        g.Restore();
                    }
                    grad5[0]=lc0z; grad5[1]=lc0; grad5[2]=lc1; grad5[3]=lc2; grad5[4]=lc2z;
                    using(var barGrad=SKShader.CreateLinearGradient(new SKPoint(-barW*.5f,0),new SKPoint(barW*.5f,0),
                        grad5,Stop5,SKShaderTileMode.Clamp)) {
                        fx.Style=SKPaintStyle.Stroke;
                        fx.StrokeWidth=3.6f+beat*1.9f;
                        fx.Shader=barGrad;
                        g.DrawLine(-barW*.5f,0f,barW*.5f,0f,fx);
                        fx.Shader=null;
                    }
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.2f;
                    fx.Color=new SKColor(255,255,253,(byte)(200*stage));
                    g.DrawLine(-barW*.34f,0f,barW*.34f,0f,fx);

                    const int bars=14;
                    for(int i=0;i<bars;i++) {
                        float u=(i/(float)(bars-1))*2f-1f;
                        float bx=u*82f;
                        float centerMask=Math.Abs(u)<.32f?.32f:1f;
                        // Symmetric bass-in-center -> treble-outward real FFT band mapping
                        int bandIdx=Math.Min(15,(int)Math.Round(Math.Abs(u)*14f));
                        float bVal=pose.GetMusicBand(bandIdx);
                        float bh=(3.5f+21f*bVal+4.5f*beat*(1f-Math.Abs(u)*.4f))*centerMask*stage;
                        fx.StrokeWidth=2.6f;
                        fx.Color=MusicStageColor(breed,shift,i*.3f,(byte)(205*stage*(.58f+.42f*bVal)));
                        g.DrawLine(bx,-2f,bx,-2f-bh,fx);
                    }
                } else {
                    // Floor mode: expanding beat shockwave ripples + double glowing halo + 16 REAL-SPECTRUM radial EQ bars
                    for(int i=0;i<pose.MusicRippleCount;i++) {
                        float age=pose.GetMusicRippleAge(i);
                        if(age<0f) continue;
                        float p=Clamp(age/.72f,0,1);
                        float rrx=46f+p*62f, rry=rrx*S;
                        byte ra=(byte)(Math.Pow(1f-p,1.8)*205*stage);
                        if(ra<8) continue;
                        fx.Style=SKPaintStyle.Stroke;
                        fx.StrokeWidth=2.4f*(1f-p*.52f);
                        fx.Color=MusicStageColor(breed,shift,pose.GetMusicRippleColor(i),ra);
                        g.DrawOval(new SKRect(-rrx,-rry+1f,rrx,rry+1f),fx);
                    }

                    float rx=66f+beat*12f, ry=rx*S;
                    // Outer soft halo
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=8.0f+beat*3.5f;
                    fx.Color=MusicStageColor(breed,shift,1f,(byte)(72*stage+beat*54*stage));
                    g.DrawOval(new SKRect(-rx,-ry+1f,rx,ry+1f),fx);

                    // Vivid main ring
                    grad3[0]=MusicStageColor(breed,shift,0f,(byte)(228*stage));
                    grad3[1]=MusicStageColor(breed,shift,1f,(byte)(242*stage));
                    grad3[2]=MusicStageColor(breed,shift,2f,(byte)(228*stage));
                    using(var ringGrad=SKShader.CreateLinearGradient(new SKPoint(-rx,0),new SKPoint(rx,0),
                        grad3,Stop3Half,SKShaderTileMode.Clamp)) {
                        fx.StrokeWidth=2.8f+beat*1.2f;
                        fx.Shader=ringGrad;
                        g.DrawOval(new SKRect(-rx,-ry+1f,rx,ry+1f),fx);
                        fx.Shader=null;
                    }

                    // Fine warm-white inner highlight for crisp readability on light websites
                    fx.StrokeWidth=1.05f;
                    fx.Color=new SKColor(255,255,253,(byte)(192*stage));
                    g.DrawOval(new SKRect(-(rx-3.5f),-(ry-1.3f)+1f,rx-3.5f,ry-1.3f+1f),fx);

                    // 16 radial mini-equalizer ticks driven directly by real 16-band FFT spectrum (zero off-beat fake sine!)
                    const int ticks=16;
                    for(int i=0;i<ticks;i++) {
                        double ang=(i/(double)ticks)*Math.PI*2.0+pose.Time*.10;
                        float ca=(float)Math.Cos(ang), sa=(float)Math.Sin(ang);
                        int halfIdx=i<8?i:15-i;
                        float bVal=pose.GetMusicBand(halfIdx*2);
                        float len=(4.0f+16.5f*bVal+4.0f*beat)*stage;
                        float x0=ca*(rx+3.5f), y0=sa*(ry+1.3f)+1f;
                        float x1=ca*(rx+3.5f+len), y1=sa*(ry+1.3f+len*S)+1f;
                        fx.StrokeWidth=2.6f;
                        fx.Color=MusicStageColor(breed,shift,i*.25f,(byte)(204*stage*(.55f+.45f*bVal)));
                        g.DrawLine(x0,y0,x1,y1,fx);
                    }
                }
            } finally {
                fx.Shader=null;
                g.Restore();
            }
        }

        // Minimalist floating notes ('♪' & double-beamed '♫') beside the pet's head when vibing to music.
        // Expands from 2 notes (Tier 1) to 4 color-matched notes + 2 crisp beat glints (Tier 2 Live Stage).
        void DrawMusicNotes(SKCanvas g,Motion pose)
        {
            float energy=pose.MusicEnergy;
            if(energy<.28f || pose.Meow>.05f || pose.LifeFx.Z>.05f || pose.ExtraBubble>.05f || pose.AlertFx>.1f) return;
            float side=Clamp(j[7].X*1.5f/.8f,-1,1);
            if(Math.Abs(side)<.25f) side=1;
            float top=TopEarY();
            float baseX=j[4].X, baseY=Math.Min(Y(j[4])-34,top-6);
            var view=g.LocalClipBounds;
            float strength=Clamp((energy-.28f)/.45f,0,1);
            float stage=pose.MusicStage;
            float shift=pose.MusicBeatCount*.28f+(float)(pose.Time*.22);
            float beatPop=pose.MusicHaloPulse*(stage>.25f?.26f:.16f);
            int count=stage>.25f?4:2;
            for(int i=0;i<count;i++) {
                float u=(pose.MusicNotePhase*.48f+i/(float)count)%1f;
                float env=SmoothF(u/.18f)*(1f-SmoothF((u-.62f)/.38f));
                byte alpha=(byte)(238*strength*env);
                if(alpha<14) continue;
                float ns=count==2?side:(i%2==0?1f:-1f);
                float offX=count==2?(20f+i*7f):(24f+(i>1?11f:0f));
                float nx=Clamp(baseX+ns*offX+(float)Math.Sin(u*Math.PI*2.2+i*1.9)*4.2f,view.Left+16,view.Right-16);
                float ny=Clamp(baseY-u*(stage>.25f?26f:18f)-i*3.2f,view.Top+16,view.Bottom-16);
                float sc=(.76f+.24f*env+beatPop)*(i%2==0?1f:.88f);
                bool dbl=stage>.25f && (i%2==1);
                SKColor nc=stage>.15f
                    ? MusicStageColor(breed,shift,i*.8f,alpha)
                    : (i==0?new SKColor(234,179,48,alpha):new SKColor(92,158,236,alpha));
                g.Save();
                g.Translate(nx,ny);
                g.Scale(sc);
                g.RotateDegrees(ns*(6f+5f*(float)Math.Sin(u*Math.PI*2f)));
                path.Rewind();
                if(!dbl) {
                    path.MoveTo(1.6f,2.6f);
                    path.LineTo(1.6f,-7.2f);
                    path.CubicTo(4.6f,-6.4f,6.4f,-3.8f,5.2f,-1.4f);
                    fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=4.2f; fx.Color=new SKColor(255,255,253,alpha);
                    g.DrawPath(path,fx);
                    g.DrawOval(new SKRect(-3.6f,0.4f,2.8f,5.0f),fx);
                    fx.StrokeWidth=1.85f; fx.Color=nc;
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill;
                    g.DrawOval(new SKRect(-3.2f,0.8f,2.4f,4.6f),fx);
                } else {
                    path.MoveTo(-3.6f,3.2f); path.LineTo(-3.6f,-7.2f);
                    path.LineTo(5.2f,-9.0f); path.LineTo(5.2f,1.4f);
                    fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=4.2f; fx.Color=new SKColor(255,255,253,alpha);
                    g.DrawPath(path,fx);
                    g.DrawOval(new SKRect(-7.4f,1.4f,-1.2f,5.8f),fx);
                    g.DrawOval(new SKRect(1.4f,-0.4f,7.6f,4.0f),fx);
                    fx.StrokeWidth=1.85f; fx.Color=nc;
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill;
                    g.DrawOval(new SKRect(-7.0f,1.8f,-1.6f,5.4f),fx);
                    g.DrawOval(new SKRect(1.8f,0.0f,7.2f,3.6f),fx);
                }
                g.Restore();
            }

            // 2 crisp front beat glints pulsing during Live Stage mode
            if(stage>.25f && pose.MusicHaloPulse>.12f) {
                byte sa=(byte)(Clamp(pose.MusicHaloPulse*1.15f,0,1)*stage*235f);
                for(int i=0;i<2;i++) {
                    float sr=StageSparkS[i]*(.55f+pose.MusicHaloPulse*.70f);
                    float gx=StageSparkX[i], gy=StageSparkY[i];
                    path.Rewind();
                    path.MoveTo(gx,gy-sr);
                    path.QuadTo(gx,gy,gx+sr,gy);
                    path.QuadTo(gx,gy,gx,gy+sr);
                    path.QuadTo(gx,gy,gx-sr,gy);
                    path.QuadTo(gx,gy,gx,gy-sr);
                    path.Close();
                    fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=2.4f; fx.Color=new SKColor(255,255,253,sa);
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill; fx.Color=MusicStageColor(breed,shift,i,sa);
                    g.DrawPath(path,fx);
                }
            }
        }

        static float SmoothF(float x)
        {
            if(x<=0f) return 0f;
            if(x>=1f) return 1f;
            return x*x*(3f-2f*x);
        }

        void DrawSweatDrops(SKCanvas g,Motion pose)
        {
            float amount=pose.SweatFx;
            if(amount<.05f) return;
            float side=j[7].X>=0?-1:1;
            var view=g.LocalClipBounds;
            for(int i=0;i<2;i++) {
                float t=(float)((pose.Time*2.1+i*.48)%1);
                byte alpha=(byte)(235*Clamp(amount,0,1)*Math.Sin(Math.PI*t));
                if(alpha<8) continue;
                float x=Clamp(j[4].X+side*(19+13*t+i*4),view.Left+10,view.Right-10);
                float y=Clamp(Y(j[4])-18-7*t+8*t*t+i*7,view.Top+10,view.Bottom-10);
                float r=2.3f+.8f*(1-t);
                path.Rewind();
                path.MoveTo(x,y-r*1.8f);
                path.QuadTo(x+r*1.15f,y,x,y+r);
                path.QuadTo(x-r*1.15f,y,x,y-r*1.8f);
                path.Close();
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=3.2f;
                fx.Color=new SKColor(255,255,253,alpha);
                g.DrawPath(path,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(124,200,248,alpha);
                g.DrawPath(path,fx);
            }
        }

        static float Smooth01(float x) { x=Clamp(x,0,1); return x*x*(3-2*x); }

        static byte ScaleAlpha(byte a,float f) { return (byte)Math.Max(0,Math.Min(255,(int)Math.Round(a*f))); }

        static SKColor WithAlpha(SKColor c,byte a) { return new SKColor(c.Red,c.Green,c.Blue,a); }

        struct ParcelStyle
        {
            public string Key;
            public int Motif;
            public SKColor Body,Bevel,Top,Flap,Cavity,Seam,Outline;
            public SKColor Ribbon,RibbonEdge,Bow,BowKnot;
            public SKColor GlowOuter,GlowInner,SparkleA,SparkleB,Wind;

            public ParcelStyle(string key,int motif,
                uint body,uint bevel,uint top,uint flap,uint cavity,uint seam,uint outline,
                uint ribbon,uint ribbonEdge,uint bow,uint bowKnot,
                uint glowOuter,uint glowInner,uint sparkleA,uint sparkleB,uint wind)
            {
                Key=key; Motif=motif;
                Body=Rgb(body); Bevel=Rgb(bevel); Top=Rgb(top); Flap=Rgb(flap);
                Cavity=Rgb(cavity); Seam=Rgb(seam); Outline=Rgb(outline);
                Ribbon=Rgb(ribbon); RibbonEdge=Rgb(ribbonEdge); Bow=Rgb(bow); BowKnot=Rgb(bowKnot);
                GlowOuter=Rgb(glowOuter); GlowInner=Rgb(glowInner);
                SparkleA=Rgb(sparkleA); SparkleB=Rgb(sparkleB); Wind=Rgb(wind);
            }

            static SKColor Rgb(uint v)
            {
                return new SKColor((byte)((v>>16)&0xFF),(byte)((v>>8)&0xFF),(byte)(v&0xFF));
            }
        }

        static readonly ParcelStyle[] ParcelStyles={
            // 0: Black — classic warm kraft parcel with golden ribbon & shipping label
            new ParcelStyle("black",0,
                0xE8BC7C,0xD19D58,0xF2CD94,0xF0CC94,0x9A6D38,0x9C703C,0x1A171A,
                0xF2BF49,0x2A2118,0xF6C44A,0xFFD662,
                0xFFE88C,0xFFF8D6,0xF6C440,0xEE767E,0x484240),
            // 1: Orange — tangerine wooden fruit crate with citrus-leaf ribbon & orange stamp
            new ParcelStyle("orange",1,
                0xF4A950,0xDC832B,0xFBC175,0xF7B866,0x9E5317,0xB45D18,0x3E1E08,
                0x62BC56,0x244B1E,0x76CE68,0xA4E690,
                0xFFD47A,0xFFF4CE,0xF58A28,0x6BC45E,0x7B4214),
            // 2: British — misty slate-blue tartan gift box with royal amber ribbon & wax seal
            new ParcelStyle("british",2,
                0x8597AD,0x697B92,0x9EB0C5,0x98ABC1,0x46556B,0x55677F,0x232E40,
                0xFFC251,0x3A2D18,0xFFCC63,0xFFE08C,
                0xFFE194,0xFFF6D9,0xFFC251,0x9BB2CD,0x435168),
            // 3: Siamese — caramel-cream royal box with seal-brown corners & ice-blue silk ribbon
            new ParcelStyle("siamese",3,
                0xF2DCBD,0xDEC098,0xFAF0DC,0xF4E2C4,0x6B4C48,0x533B39,0x382524,
                0x6EDBFF,0x2C3F4D,0x85E3FF,0xB8F1FF,
                0xA4E9FF,0xE8FAFF,0x73DDFF,0xF4CA8A,0x58413E),
            // 4: Ragdoll — cloud-ivory patisserie box with scalloped lace, sky-blue ribbon & heart seal
            new ParcelStyle("ragdoll",4,
                0xFAF3EB,0xEADFD3,0xFFFFFF,0xF7EFE5,0x9A8A82,0x9C8A80,0x4B413E,
                0x82DDFF,0x3D5566,0x9AE6FF,0xC6F2FF,
                0xB6EEFF,0xFFF2F6,0x86DFFF,0xF08CA0,0x786B66),
            // 5: Silver — brushed silver travel trunk with charcoal corners & emerald luggage straps
            new ParcelStyle("silver",5,
                0xCDD4DA,0xAEB7C0,0xDFE5EA,0xD7DEE4,0x565F6B,0x697380,0x2C323C,
                0x8DCB5E,0x283D24,0x9CD86D,0xBCEA96,
                0xB8EA94,0xF0FBE8,0x94D264,0xC8D3DC,0x4C5460),
            // 6: Calico — Japanese furoshiki cloth wrap with orange/ink folds, matcha sash & lucky seal
            new ParcelStyle("calico",6,
                0xFFF7E9,0xF0E1C8,0xFFFBF2,0xFFF7E9,0x9B785A,0x957262,0x3A2B24,
                0x87C266,0x2E4224,0x99D179,0xBEE5A4,
                0xFFE0A4,0xFFF8E6,0xE98A38,0x8BC66A,0x6B5246),
            // 7: Tuxedo — black-tie tuxedo box with crisp white shirt-V, waistcoat buttons & golden bowtie
            new ParcelStyle("tuxedo",7,
                0x252332,0x181623,0x353246,0x2E2B3D,0x110F1A,0x5C576F,0x100E16,
                0xFFD667,0x2B2214,0xFFDC78,0xFFEA9E,
                0xFFE58C,0xFFF8DC,0xFFD667,0xFFF7E9,0x4E4A60)
        };

        static ParcelStyle GetParcelStyle(string key)
        {
            for(int i=0;i<ParcelStyles.Length;i++)
                if(ParcelStyles[i].Key==key) return ParcelStyles[i];
            return ParcelStyles[0];
        }

        void DrawParcelMotif(SKCanvas g,ParcelStyle st,SKRect boxRect,float w,float h,float lidY,float alpha,float flapOpen)
        {
            g.Save();
            path.Rewind();
            path.AddRoundRect(boxRect,4.2f,4.2f);
            g.ClipPath(path,SKClipOperation.Intersect,true);

            if(st.Motif==1) {
                // Citrus wooden crate plank grooves + corner nails
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.2f;
                fx.Color=WithAlpha(st.Seam,ScaleAlpha(200,alpha));
                float y1=lidY+(h-lidY)*.34f, y2=lidY+(h-lidY)*.68f;
                g.DrawLine(-w+2,y1,w-2,y1,fx);
                g.DrawLine(-w+2,y2,w-2,y2,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=WithAlpha(st.Outline,ScaleAlpha(185,alpha));
                float nx=w-3.6f;
                g.DrawCircle(-nx,y1-3.2f,1.05f,fx); g.DrawCircle(nx,y1-3.2f,1.05f,fx);
                g.DrawCircle(-nx,h-3.4f,1.05f,fx); g.DrawCircle(nx,h-3.4f,1.05f,fx);
            } else if(st.Motif==2) {
                // Subtle British woven tartan criss-cross lines
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=2.6f;
                fx.Color=new SKColor(92,111,135,ScaleAlpha(115,alpha));
                g.DrawLine(-w*.52f,-h,-w*.52f,h,fx);
                g.DrawLine(w*.52f,-h,w*.52f,h,fx);
                g.DrawLine(-w,lidY+(h-lidY)*.48f,w,lidY+(h-lidY)*.48f,fx);
                fx.StrokeWidth=1.05f;
                fx.Color=new SKColor(196,212,230,ScaleAlpha(135,alpha));
                g.DrawLine(-w*.52f+2.4f,-h,-w*.52f+2.4f,h,fx);
                g.DrawLine(w*.52f-2.4f,-h,w*.52f-2.4f,h,fx);
                g.DrawLine(-w,lidY+(h-lidY)*.48f+2.2f,w,lidY+(h-lidY)*.48f+2.2f,fx);
            } else if(st.Motif==3) {
                // Siamese seal-brown lid band + 4 classic dark corner caps
                byte sA=ScaleAlpha(235,alpha);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(83,59,57,sA);
                if(flapOpen<.45f) {
                    byte topBandA=ScaleAlpha(235,alpha*(1-flapOpen/.45f));
                    fx.Color=new SKColor(83,59,57,topBandA);
                    g.DrawRect(-w,-h,w*2,h*.28f,fx);
                }
                fx.Color=new SKColor(83,59,57,sA);
                float c=Math.Min(w,h)*.34f;
                g.DrawRect(-w,h-c,c,c,fx);
                g.DrawRect(w-c,h-c,c,c,fx);
            } else if(st.Motif==4) {
                // Ragdoll patisserie scalloped taupe lace edge tucked cleanly beneath the ribbon + soft dots
                byte lA=ScaleAlpha(215,alpha);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(152,134,124,lA);
                float laceY=lidY+Math.Max(4.2f,w*.19f*.65f)+1.2f;
                float step=Math.Max(5.2f,w*.30f);
                for(float sx=-w+step*.5f;sx<=w-step*.3f;sx+=step)
                    g.DrawCircle(sx,laceY,step*.38f,fx);
                fx.Color=new SKColor(232,196,206,ScaleAlpha(185,alpha));
                g.DrawCircle(-w*.56f,h*.38f,1.7f,fx);
                g.DrawCircle(-w*.30f,h*.66f,1.5f,fx);
                g.DrawCircle(w*.46f,laceY+6.2f,1.5f,fx);
            } else if(st.Motif==5) {
                // Silver travel trunk brushed grooves + 4 charcoal metal corner guards
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.05f;
                fx.Color=new SKColor(145,156,168,ScaleAlpha(180,alpha));
                g.DrawLine(-w+2,lidY+(h-lidY)*.40f,w-2,lidY+(h-lidY)*.40f,fx);
                g.DrawLine(-w+2,lidY+(h-lidY)*.64f,w-2,lidY+(h-lidY)*.64f,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(81,88,101,ScaleAlpha(245,alpha));
                float cg=Math.Min(w,h)*.34f;
                g.DrawRect(-w,h-cg,cg,cg,fx);
                g.DrawRect(w-cg,h-cg,cg,cg,fx);
                if(flapOpen<.45f) {
                    g.DrawRect(-w,-h,cg,cg,fx);
                    g.DrawRect(w-cg,-h,cg,cg,fx);
                }
            } else if(st.Motif==6) {
                // Calico asymmetric Japanese furoshiki cloth wraps (orange top-right, dark ink bottom-left)
                byte cA=ScaleAlpha(248,alpha);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(233,138,56,cA);
                path.Rewind();
                path.MoveTo(w*.05f,-h);
                path.LineTo(w,-h);
                path.LineTo(w,h*.28f);
                path.Close();
                g.DrawPath(path,fx);
                fx.Color=new SKColor(36,34,49,cA);
                path.Rewind();
                path.MoveTo(-w,lidY+1.5f);
                path.LineTo(-w,h);
                path.LineTo(w*.12f,h);
                path.Close();
                g.DrawPath(path,fx);
            } else if(st.Motif==7) {
                // Tuxedo crisp white shirt-V front + two tiny dark waistcoat buttons
                byte wA=ScaleAlpha(248,alpha);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(255,247,233,wA);
                path.Rewind();
                path.MoveTo(-w*.36f,lidY+1.5f);
                path.LineTo(w*.36f,lidY+1.5f);
                path.LineTo(0,h*.84f);
                path.Close();
                g.DrawPath(path,fx);
                fx.Color=new SKColor(36,34,49,wA);
                g.DrawCircle(0,lidY+(h-lidY)*.42f,1.45f,fx);
                g.DrawCircle(0,lidY+(h-lidY)*.65f,1.45f,fx);
            }

            g.Restore();

            // Breed-specific badge / stamp in bottom-right corner
            var lbl=new SKRect(w*.22f,h*.28f,w*.80f,h*.74f);
            if(st.Motif==0) {
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(255,248,232,ScaleAlpha(245,alpha));
                g.DrawRoundRect(lbl,1.6f,1.6f,fx);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.05f;
                fx.Color=new SKColor(92,72,52,ScaleAlpha(220,alpha));
                g.DrawLine(lbl.Left+2.2f,lbl.Top+3.2f,lbl.Right-2.4f,lbl.Top+3.2f,fx);
                g.DrawLine(lbl.Left+2.2f,lbl.Top+6.2f,lbl.Right-4.4f,lbl.Top+6.2f,fx);
            } else if(st.Motif==1) {
                // Cute miniature tangerine fruit sticker
                float cx=w*.54f, cy=h*.52f, r=Math.Min(w,h)*.22f;
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(255,246,225,ScaleAlpha(248,alpha));
                g.DrawCircle(cx,cy,r+1.6f,fx);
                fx.Color=new SKColor(242,118,28,ScaleAlpha(252,alpha));
                g.DrawCircle(cx,cy+.6f,r,fx);
                fx.Color=new SKColor(90,182,78,ScaleAlpha(252,alpha));
                g.DrawOval(cx+1.2f,cy-r+.2f,2.6f,1.3f,fx);
            } else if(st.Motif==2) {
                // Cream tag + royal amber wax seal
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(252,247,236,ScaleAlpha(246,alpha));
                g.DrawRoundRect(lbl,1.8f,1.8f,fx);
                fx.Color=new SKColor(246,178,56,ScaleAlpha(250,alpha));
                g.DrawCircle(lbl.MidX,lbl.MidY,2.6f,fx);
            } else if(st.Motif==3) {
                // Seal-brown royal stamp with ice-blue diamond emblem
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(83,59,57,ScaleAlpha(246,alpha));
                g.DrawRoundRect(lbl,1.8f,1.8f,fx);
                float cx=lbl.MidX, cy=lbl.MidY;
                path.Rewind();
                path.MoveTo(cx,cy-3.0f); path.LineTo(cx+3.2f,cy);
                path.LineTo(cx,cy+3.0f); path.LineTo(cx-3.2f,cy); path.Close();
                fx.Color=new SKColor(121,222,255,ScaleAlpha(252,alpha));
                g.DrawPath(path,fx);
            } else if(st.Motif==4) {
                // Sweet pastel rose heart seal
                float cx=w*.52f, cy=h*.52f, r=Math.Min(w,h)*.18f;
                path.Rewind();
                path.MoveTo(cx,cy+r*1.1f);
                path.CubicTo(cx-r*2.0f,cy-r*.2f,cx-r*.7f,cy-r*1.6f,cx,cy-r*.5f);
                path.CubicTo(cx+r*.7f,cy-r*1.6f,cx+r*2.0f,cy-r*.2f,cx,cy+r*1.1f);
                path.Close();
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(240,137,157,ScaleAlpha(250,alpha));
                g.DrawPath(path,fx);
            } else if(st.Motif==5) {
                // Striped vintage luggage tag
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(250,252,253,ScaleAlpha(246,alpha));
                g.DrawRoundRect(lbl,1.6f,1.6f,fx);
                fx.Color=new SKColor(141,203,94,ScaleAlpha(245,alpha));
                g.DrawRect(lbl.Left+1.5f,lbl.Top+1.8f,lbl.Width-3f,2.6f,fx);
                fx.Color=new SKColor(81,88,101,ScaleAlpha(235,alpha));
                g.DrawRect(lbl.Left+1.5f,lbl.Top+5.6f,lbl.Width-4.5f,1.8f,fx);
            } else if(st.Motif==6) {
                // Red Japanese lucky stamp seal
                float cx=w*.54f, cy=h*.52f, r=Math.Min(w,h)*.20f;
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(217,82,72,ScaleAlpha(248,alpha));
                g.DrawRoundRect(new SKRect(cx-r,cy-r,cx+r,cy+r),2.2f,2.2f,fx);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.1f;
                fx.Color=new SKColor(255,247,233,ScaleAlpha(240,alpha));
                g.DrawCircle(cx,cy,r*.48f,fx);
            } else if(st.Motif==7) {
                // Crisp folded white pocket square badge
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(255,247,233,ScaleAlpha(246,alpha));
                path.Rewind();
                path.MoveTo(w*.34f,h*.54f);
                path.LineTo(w*.56f,h*.28f);
                path.LineTo(w*.74f,h*.54f);
                path.Close();
                g.DrawPath(path,fx);
            }
        }

        void DrawIconParcel(SKCanvas g,Motion pose)
        {
            int stage=pose.ParcelStage;
            if(stage==0) return;
            float lx=(float)((pose.ParcelX-pose.X)/scale);
            float ly=(float)((pose.ParcelY-pose.Y)/scale);
            float dist=Math.Max(Math.Abs(lx),Math.Abs(ly));
            if(dist>152) return;
            float distFade=1-Smooth01((dist-124)/28f);
            float u=pose.ParcelProgress;
            float w=Math.Max(18,pose.ParcelHalfW);
            float h=Math.Max(16,pose.ParcelHalfH);
            float alpha=distFade;
            float sx=1,sy=1,flapOpen=0,ribbonVis=1,bowScale=1,glow=0;

            if(stage==1) {
                // Pack: immediately full-size & opaque so the real icon never flashes behind
                // the box on fast drags; wraps inward (1.12 -> 1.0) while flaps fold shut and ribbon zips.
                alpha*=Smooth01(u/.08f);
                float settle=Smooth01(u/.42f);
                float sealPop=(float)Math.Sin(Smooth01((u-.40f)/.35f)*Math.PI)*.06f;
                sx=(1.12f-.12f*settle)*(1+sealPop);
                sy=(1.10f-.10f*settle)*(1-sealPop*.7f);
                flapOpen=1-Smooth01(u/.48f);
                ribbonVis=Smooth01((u-.38f)/.42f);
                float bIn=Smooth01((u-.64f)/.32f);
                bowScale=bIn*(1+.26f*(float)Math.Sin(bIn*Math.PI));
            } else if(stage==3) {
                // Unpack: landing squash, ribbon pops off, flaps swing wide open with warm burst, then fade.
                float land=(float)Math.Sin(Math.Min(1,u/.18f)*Math.PI);
                float expand=Smooth01((u-.50f)/.50f);
                sx=(1+.12f*land)*(1+.14f*expand);
                sy=(1-.10f*land)*(1+.10f*expand);
                flapOpen=Smooth01((u-.12f)/.34f)*1.14f;
                ribbonVis=1-Smooth01((u-.08f)/.22f);
                bowScale=ribbonVis;
                glow=Smooth01((u-.14f)/.20f)*(1-Smooth01((u-.46f)/.44f));
                alpha*=1-Smooth01((u-.48f)/.52f);
            }
            if(alpha<.02f) return;

            ParcelStyle st=GetParcelStyle(pose.BreedKey);

            g.Save();
            g.Translate(lx,ly+pose.ParcelBob);
            // Ground drop shadow under the parcel
            byte shA=ScaleAlpha(26,alpha);
            if(shA>2) {
                fx.Style=SKPaintStyle.Fill;
                fx.Color=new SKColor(0,0,0,shA);
                g.DrawOval(2,h+3,w*.95f*sx,h*.28f,fx);
            }

            g.RotateRadians(pose.ParcelTilt);
            g.Scale(sx,sy);

            float lidY=-h*.42f;
            float rx=4.2f;
            var bodyRect=new SKRect(-w,lidY,w,h);
            var fullRect=new SKRect(-w,-h,w,h);

            // Unboxing glow behind the opening flaps (breed-themed warm/cool light)
            if(glow>.02f) {
                fx.Style=SKPaintStyle.Fill;
                fx.Color=WithAlpha(st.GlowOuter,ScaleAlpha(165,glow*distFade));
                g.DrawOval(0,lidY-4,w*(.78f+.55f*glow),h*(.52f+.42f*glow),fx);
                fx.Color=WithAlpha(st.GlowInner,ScaleAlpha(200,glow*distFade));
                g.DrawOval(0,lidY-2,w*.48f,h*.32f,fx);
            }

            // 1. Unified white sticker halo (always covers the full box footprint during pack/carry
            //    so the dragged icon behind the box never peeks through the top while flaps fold).
            SKColor haloColor=pose.ParcelWarn>.08f
                ? new SKColor(246,(byte)(246-110*pose.ParcelWarn),(byte)(243-110*pose.ParcelWarn),ScaleAlpha(255,alpha))
                : new SKColor(246,246,243,ScaleAlpha(255,alpha));
            bool fullBacking=stage!=3 || flapOpen<=.05f;
            fx.Style=SKPaintStyle.StrokeAndFill;
            fx.StrokeWidth=5.6f;
            fx.Color=haloColor;
            path.Rewind();
            path.AddRoundRect(fullBacking?fullRect:bodyRect,rx,rx);
            g.DrawPath(path,fx);

            // 2. Box interior cavity visible while the top flaps fold closed (Pack) or swing open (Unpack)
            if(flapOpen>.04f) {
                if(stage==1) {
                    // Full-width opaque dark interior wall during Pack so the icon is 100% covered from frame 1.
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(st.Cavity,ScaleAlpha(255,alpha));
                    g.DrawRoundRect(fullRect,rx,rx,fx);
                } else {
                    path.Rewind();
                    path.MoveTo(-w+1.5f,lidY+1);
                    path.LineTo(-w*.82f,-h+2);
                    path.LineTo(w*.82f,-h+2);
                    path.LineTo(w-1.5f,lidY+1);
                    path.Close();
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=4.6f;
                    fx.Color=haloColor;
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(st.Cavity,ScaleAlpha(250,alpha));
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.5f;
                    fx.Color=WithAlpha(st.Outline,ScaleAlpha(235,alpha));
                    g.DrawPath(path,fx);
                }
            }

            // 3. Breed-themed box front body + lower bevel shade + top lid highlight + motif & badge
            SKRect activeBox=flapOpen>.05f?bodyRect:fullRect;
            fx.Style=SKPaintStyle.Fill;
            fx.Color=WithAlpha(st.Body,ScaleAlpha(255,alpha));
            path.Rewind();
            path.AddRoundRect(activeBox,rx,rx);
            g.DrawPath(path,fx);

            // Lower depth bevel
            fx.Color=WithAlpha(st.Bevel,ScaleAlpha(235,alpha));
            g.DrawRoundRect(new SKRect(-w+1.2f,h*.38f,w-1.2f,h-1.2f),2.5f,2.5f,fx);

            // Top closed lid highlight strip
            if(flapOpen<.45f) {
                byte topA=ScaleAlpha(245,alpha*(1-flapOpen/.45f));
                fx.Color=WithAlpha(st.Top,topA);
                g.DrawRoundRect(new SKRect(-w+1.2f,-h+1.2f,w-1.2f,lidY+2.5f),3f,3f,fx);
                // Center lid seam
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.2f;
                fx.Color=WithAlpha(st.Seam,topA);
                g.DrawLine(-w+2,lidY+1.5f,w-2,lidY+1.5f,fx);
            }

            DrawParcelMotif(g,st,activeBox,w,h,lidY,alpha,flapOpen);

            // 4. Breed-themed ribbon / straps (zips across during pack, unties during unpack)
            if(ribbonVis>.02f) {
                float rw=Math.Max(3.4f,w*.19f);
                byte rA=ScaleAlpha(252,alpha*ribbonVis);
                byte inkA=ScaleAlpha(235,alpha*ribbonVis);
                float vSpan=(h*2)*ribbonVis;
                float hSpan=(w*2)*ribbonVis;
                if(st.Motif==5) {
                    // Silver travel trunk: twin vertical emerald luggage straps with silver buckles
                    float sw=Math.Max(2.8f,w*.14f);
                    for(int s=-1;s<=1;s+=2) {
                        float sx0=s*w*.46f-sw*.5f;
                        fx.Style=SKPaintStyle.Fill;
                        fx.Color=WithAlpha(st.Ribbon,rA);
                        g.DrawRect(sx0,-h+(h*2-vSpan)*.5f,sw,vSpan,fx);
                        fx.Style=SKPaintStyle.Stroke;
                        fx.StrokeWidth=1.05f;
                        fx.Color=WithAlpha(st.RibbonEdge,inkA);
                        g.DrawRect(sx0,-h+(h*2-vSpan)*.5f,sw,vSpan,fx);
                        // Buckle clasp right at lid seam
                        fx.Style=SKPaintStyle.Fill;
                        fx.Color=new SKColor(236,241,246,rA);
                        g.DrawRect(sx0-.8f,lidY-.4f,sw+1.6f,3.6f,fx);
                        fx.Style=SKPaintStyle.Stroke;
                        fx.Color=WithAlpha(st.Outline,inkA);
                        g.DrawRect(sx0-.8f,lidY-.4f,sw+1.6f,3.6f,fx);
                    }
                } else if(st.Motif==7) {
                    // Tuxedo: slim golden collar trim so the bowtie & white shirt-V stand out boldly
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(st.Ribbon,rA);
                    g.DrawRect(-hSpan*.5f,lidY+1.6f-rw*.24f,hSpan,rw*.48f,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.0f;
                    fx.Color=WithAlpha(st.RibbonEdge,inkA);
                    g.DrawRect(-hSpan*.5f,lidY+1.6f-rw*.24f,hSpan,rw*.48f,fx);
                } else {
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(st.Ribbon,rA);
                    // Vertical ribbon strap
                    g.DrawRect(-rw*.5f,-h+(h*2-vSpan)*.5f,rw,vSpan,fx);
                    // Horizontal ribbon strap
                    g.DrawRect(-hSpan*.5f,lidY+2.5f-rw*.42f,hSpan,rw*.84f,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.1f;
                    fx.Color=WithAlpha(st.RibbonEdge,inkA);
                    g.DrawRect(-rw*.5f,-h+(h*2-vSpan)*.5f,rw,vSpan,fx);
                    g.DrawRect(-hSpan*.5f,lidY+2.5f-rw*.42f,hSpan,rw*.84f,fx);
                }
            }

            // Outer crisp ink outline of the parcel box
            fx.Style=SKPaintStyle.Stroke;
            fx.StrokeWidth=1.75f;
            fx.Color=WithAlpha(st.Outline,ScaleAlpha(245,alpha));
            path.Rewind();
            path.AddRoundRect(fullBacking?fullRect:bodyRect,rx,rx);
            g.DrawPath(path,fx);
            if(stage==1 && flapOpen>.05f) g.DrawLine(-w+1,lidY,w-1,lidY,fx);

            // 5. Animated left & right broad flaps folding closed (Pack) or springing wide open (Unpack)
            if(flapOpen>.03f) {
                float fl=w*.98f;
                float ang=flapOpen*2.15f; // 0 = closed flat across lid, ~2.4 rad = flung wide open
                float depthY=h*.44f;
                for(int side=-1;side<=1;side+=2) {
                    float hx=side*w;
                    float dx=-side*(float)Math.Cos(ang)*fl;
                    float dy=-(float)Math.Sin(ang)*fl*.62f;
                    // Perspective slant gives each lid flap clear broad surface area at every angle.
                    float backX=hx-side*w*.18f;
                    float backY=lidY-depthY;
                    path.Rewind();
                    path.MoveTo(hx,lidY+1);
                    path.LineTo(hx+dx,lidY+1+dy);
                    path.LineTo(backX+dx*.92f,backY+dy*.92f);
                    path.LineTo(backX,backY);
                    path.Close();
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=4.2f;
                    fx.Color=haloColor;
                    g.DrawPath(path,fx);
                    // Calico has signature bicolor flaps (left dark ink, right warm orange) echoing its ears!
                    SKColor flapCol=st.Motif==6
                        ? (side<0 ? new SKColor(36,34,49) : new SKColor(233,138,56))
                        : st.Flap;
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(flapCol,ScaleAlpha(252,alpha));
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.6f;
                    fx.Color=WithAlpha(st.Outline,ScaleAlpha(242,alpha));
                    g.DrawPath(path,fx);
                }
            }

            // 6. Breed-themed ribbon bow (or gentleman's golden bowtie for Tuxedo) on top of the sealed parcel
            if(bowScale>.05f) {
                float by=st.Motif==7?lidY+1.6f:lidY+2.5f;
                float bs=bowScale;
                byte bA=ScaleAlpha(252,alpha*Math.Min(1,bowScale*1.2f));
                byte biA=ScaleAlpha(240,alpha*Math.Min(1,bowScale*1.2f));
                float flutter=(float)Math.Sin(pose.Time*14)*pose.SweatFx*3.2f;
                g.Save();
                g.Translate(0,by);
                g.Scale(bs,bs);
                for(int side=-1;side<=1;side+=2) {
                    path.Rewind();
                    if(st.Motif==7) {
                        // Crisp faceted gentleman's bowtie wings
                        path.MoveTo(0,0);
                        path.LineTo(side*10.2f,-4.8f+flutter*.4f);
                        path.LineTo(side*10.2f,4.8f+flutter*.4f);
                        path.Close();
                    } else {
                        path.MoveTo(0,0);
                        path.CubicTo(side*6.5f,-7.5f+flutter*.4f,side*12.5f,-2.5f+flutter,side*9.5f,2.2f+flutter*.5f);
                        path.CubicTo(side*6.5f,5.2f,side*2.5f,2.5f,0,0);
                        path.Close();
                    }
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=3.6f;
                    fx.Color=haloColor;
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill;
                    fx.Color=WithAlpha(st.Bow,bA);
                    g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=1.45f;
                    fx.Color=WithAlpha(st.RibbonEdge,biA);
                    g.DrawPath(path,fx);
                }
                fx.Style=SKPaintStyle.Fill;
                fx.Color=WithAlpha(st.BowKnot,bA);
                g.DrawCircle(0,0,2.7f,fx);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=1.35f;
                fx.Color=WithAlpha(st.RibbonEdge,biA);
                g.DrawCircle(0,0,2.7f,fx);
                g.Restore();
            }

            // 7. Pack-seal snap ticks when packing finishes
            if(stage==1 && u>.66f) {
                float su=(u-.66f)/.34f;
                byte sA=ScaleAlpha(240,(float)Math.Sin(su*Math.PI)*distFade);
                if(sA>6) {
                    path.Rewind();
                    for(int i=0;i<4;i++) {
                        double a=Math.PI/4+i*Math.PI/2;
                        float r0=Math.Max(w,h)+3+su*4;
                        float r1=r0+5*(1-su*.4f);
                        float dx=(float)Math.Cos(a),dy=(float)Math.Sin(a);
                        path.MoveTo(dx*r0,dy*r0);
                        path.LineTo(dx*r1,dy*r1);
                    }
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=3.6f;
                    fx.Color=new SKColor(255,255,253,sA);
                    g.DrawPath(path,fx);
                    fx.StrokeWidth=1.8f;
                    fx.Color=WithAlpha(st.Ribbon,sA);
                    g.DrawPath(path,fx);
                }
            }
            g.Restore();

            // 8. Crisp motion wind streaks trailing behind the parcel during fast dragging
            if(stage==2 && pose.ParcelSpeed>.22f) {
                float sp=pose.ParcelSpeed;
                byte wA=ScaleAlpha(215,sp*distFade);
                if(wA>8) {
                    float vx=pose.ParcelVelX,vy=pose.ParcelVelY;
                    float nx=-vy,ny=vx;
                    float baseR=Math.Max(w,h)+5;
                    path.Rewind();
                    for(int i=-1;i<=1;i++) {
                        float ox=lx-vx*baseR+nx*(i*h*.42f);
                        float oy=ly+pose.ParcelBob-vy*baseR+ny*(i*h*.42f);
                        float len=(i==0?13:9)*sp;
                        path.MoveTo(ox,oy);
                        path.LineTo(ox-vx*len,oy-vy*len);
                    }
                    fx.Style=SKPaintStyle.Stroke;
                    fx.StrokeWidth=3.4f;
                    fx.Color=new SKColor(255,255,253,wA);
                    g.DrawPath(path,fx);
                    fx.StrokeWidth=1.5f;
                    fx.Color=WithAlpha(st.Wind,wA);
                    g.DrawPath(path,fx);
                }
            }
        }

        void DrawParcelSparkles(SKCanvas g,Motion pose)
        {
            if(pose.ParcelStage!=3) return;
            float u=pose.ParcelProgress;
            if(u<.16f || u>.96f) return;
            float lx=(float)((pose.ParcelX-pose.X)/scale);
            float ly=(float)((pose.ParcelY-pose.Y)/scale);
            float dist=Math.Max(Math.Abs(lx),Math.Abs(ly));
            if(dist>152) return;
            float distFade=1-Smooth01((dist-124)/28f);
            float t=(u-.16f)/.80f;
            float burst=Smooth01(t/.20f)*(1-Smooth01((t-.52f)/.48f));
            byte alpha=ScaleAlpha(245,burst*distFade);
            if(alpha<6) return;

            ParcelStyle st=GetParcelStyle(pose.BreedKey);
            float w=Math.Max(18,pose.ParcelHalfW);
            float h=Math.Max(16,pose.ParcelHalfH);
            float spread=pose.ParcelFlingUnpack?1.25f:1.0f;

            g.Save();
            g.Translate(lx,ly-h*.35f);
            // Two curling breed-ribbon tails flying outward on unwrap
            for(int side=-1;side<=1;side+=2) {
                float ox=side*(w*.55f+16*t*spread);
                float oy=-4-14*t+12*t*t;
                path.Rewind();
                path.MoveTo(ox,oy);
                path.QuadTo(ox+side*7,oy-6,ox+side*11,oy+2);
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=3.4f;
                fx.Color=new SKColor(255,255,253,alpha);
                g.DrawPath(path,fx);
                fx.StrokeWidth=1.7f;
                fx.Color=WithAlpha(st.Ribbon,alpha);
                g.DrawPath(path,fx);
            }
            // Five popping celebration sparkles rising out of the opened parcel
            for(int i=0;i<5;i++) {
                double a=-Math.PI*.88+i*(Math.PI*.76/4.0);
                float r=(10+(i%2==0?24:17)*t)*spread;
                float px=(float)Math.Cos(a)*r;
                float py=(float)Math.Sin(a)*r+7*t*t;
                float sr=(i%2==0?4.2f:3.1f)*(1-.35f*t);
                path.Rewind();
                path.MoveTo(px,py-sr);
                path.QuadTo(px,py,px+sr,py);
                path.QuadTo(px,py,px,py+sr);
                path.QuadTo(px,py,px-sr,py);
                path.QuadTo(px,py,px,py-sr);
                path.Close();
                fx.Style=SKPaintStyle.Stroke;
                fx.StrokeWidth=2.8f;
                fx.Color=new SKColor(255,255,253,alpha);
                g.DrawPath(path,fx);
                fx.Style=SKPaintStyle.Fill;
                fx.Color=WithAlpha(i%2==0?st.SparkleA:st.SparkleB,alpha);
                g.DrawPath(path,fx);
            }
            g.Restore();
        }

        void DrawHandoff(SKCanvas canvas,Motion pose,float x,float y,float size)
        {
            drawingHandoff=true;
            try {
                Motion peer=pose.HandoffPeer;
                if(peer!=null && pose.HandoffOutAlpha>.01f) {
                    float ox=x+pose.HandoffOutX*size, oy=y+pose.HandoffOutY*size;
                    if(pose.HandoffOutAlpha<.99f) {
                        using(var lp=new SKPaint { Color=new SKColor(255,255,255,(byte)Math.Round(Clamp(pose.HandoffOutAlpha,0,1)*255)) }) {
                            canvas.SaveLayer(lp);
                            Draw(canvas,peer,ox,oy,size);
                            canvas.Restore();
                        }
                    } else {
                        Draw(canvas,peer,ox,oy,size);
                    }
                }
                if(pose.HandoffInAlpha>.01f) {
                    float ix=x+pose.HandoffInX*size, iy=y+pose.HandoffInY*size;
                    if(pose.HandoffInAlpha<.99f) {
                        using(var lp=new SKPaint { Color=new SKColor(255,255,255,(byte)Math.Round(Clamp(pose.HandoffInAlpha,0,1)*255)) }) {
                            canvas.SaveLayer(lp);
                            Draw(canvas,pose,ix,iy,size);
                            canvas.Restore();
                        }
                    } else {
                        Draw(canvas,pose,ix,iy,size);
                    }
                }
                if(pose.HandoffClapFx>.01f) DrawHandoffClapFx(canvas,pose,x,y,size);
            } finally {
                drawingHandoff=false;
            }
        }

        void DrawHandoffClapFx(SKCanvas g,Motion pose,float x,float y,float size)
        {
            float amt=Clamp(pose.HandoffClapFx,0,1);
            if(amt<=.01f) return;
            float p=Clamp(pose.HandoffClapProgress,0,1);
            float cx=x+pose.HandoffClapX*size, cy=y+pose.HandoffClapY*size;
            byte alpha=(byte)(245*amt);
            g.Save();
            g.Translate(cx,cy);
            g.Scale(size);

            // Expanding soft pink impact ring
            float ringR=8f+22f*p;
            fx.Style=SKPaintStyle.Stroke;
            fx.StrokeWidth=3.6f*(1f-.45f*p);
            fx.Color=new SKColor(255,244,232,(byte)(alpha*.9f));
            g.DrawCircle(0,0,ringR,fx);
            fx.StrokeWidth=2.0f*(1f-.45f*p);
            fx.Color=new SKColor(246,144,162,(byte)(alpha*.88f));
            g.DrawCircle(0,0,ringR,fx);

            // 8 warm golden-cream starburst rays
            path.Rewind();
            for(int i=0;i<8;i++) {
                double a=i*Math.PI/4.0+.22;
                float r0=5f+10f*p;
                float r1=r0+(i%2==0?13f:8.5f)*(1f-.3f*p);
                path.MoveTo((float)Math.Cos(a)*r0,(float)Math.Sin(a)*r0);
                path.LineTo((float)Math.Cos(a)*r1,(float)Math.Sin(a)*r1);
            }
            fx.StrokeWidth=4.0f;
            fx.Color=new SKColor(255,253,245,alpha);
            g.DrawPath(path,fx);
            fx.StrokeWidth=2.0f;
            fx.Color=new SKColor(252,196,74,alpha);
            g.DrawPath(path,fx);

            // 4 popping tiny hearts / diamond sparkles
            for(int i=0;i<4;i++) {
                double a=-Math.PI*.82+i*(Math.PI*.64/3.0);
                float dist=(10f+21f*p);
                float px=(float)Math.Cos(a)*dist;
                float py=(float)Math.Sin(a)*dist+4f*p*p;
                float sr=3.8f*(1f-.25f*p);
                path.Rewind();
                if(i%2==0) {
                    path.MoveTo(px,py+sr);
                    path.CubicTo(px-1.8f*sr,py-.2f*sr,px-.6f*sr,py-1.5f*sr,px,py-.55f*sr);
                    path.CubicTo(px+.6f*sr,py-1.5f*sr,px+1.8f*sr,py-.2f*sr,px,py+sr);
                    path.Close();
                    fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=2.6f; fx.Color=new SKColor(255,255,253,alpha); g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill; fx.Color=new SKColor(240,108,128,alpha); g.DrawPath(path,fx);
                } else {
                    path.MoveTo(px,py-sr); path.QuadTo(px,py,px+sr,py);
                    path.QuadTo(px,py,px,py+sr); path.QuadTo(px,py,px-sr,py);
                    path.QuadTo(px,py,px,py-sr); path.Close();
                    fx.Style=SKPaintStyle.Stroke; fx.StrokeWidth=2.4f; fx.Color=new SKColor(255,255,253,alpha); g.DrawPath(path,fx);
                    fx.Style=SKPaintStyle.Fill; fx.Color=new SKColor(255,204,76,alpha); g.DrawPath(path,fx);
                }
            }
            g.Restore();
        }

        void DisposeFeedback()
        {
            if(callFont!=null) callFont.Dispose();
            fx.Dispose();
            if(bubbles!=null) foreach(var frame in bubbles) foreach(var mark in frame) mark.Path.Dispose();
        }
    }
}
