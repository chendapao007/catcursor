using System;
using SkiaSharp;

namespace CatCursorLite
{
    // Orthographic camera, 22 degrees above the ground. Rasterize overlapping
    // body volumes into a reusable depth/coverage tile, then composite in Skia.
    sealed partial class Renderer : IDisposable
    {
        const float S=.3746066f,C=.92718385f;
        const int W=216,H=174, Ox=108,Oy=112;
        readonly float[] field=new float[W*H],depth=new float[W*H];
        readonly byte[] owner=new byte[W*H];
        readonly int[] links=new int[W*H*2];
        readonly SKPoint[] loop=new SKPoint[W*H];
        readonly SKPath skin=new SKPath();
        readonly SKPaint ink=new SKPaint {IsAntialias=true,Color=new SKColor(5,5,5)};
        readonly SKPaint border=new SKPaint {IsAntialias=true,Style=SKPaintStyle.StrokeAndFill,StrokeJoin=SKStrokeJoin.Round,StrokeWidth=6.2f,Color=new SKColor(246,246,243)};
        readonly SKPaint rim=new SKPaint {IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=.86f,StrokeCap=SKStrokeCap.Round,Color=new SKColor(65,65,65,235)};
        readonly SKPaint eye=new SKPaint { IsAntialias=true,Color=new SKColor(234,183,60),Style=SKPaintStyle.Stroke,StrokeCap=SKStrokeCap.Round };
        readonly SKPaint shade=new SKPaint {IsAntialias=true,Color=new SKColor(0,0,0,6)};
        readonly SKPath path=new SKPath();
        Joint[] j;
        float scale;
        bool drawingHandoff;
        bool bongoUnified;
        float bongoDeskY0, bongoDeskSlope;
        static float Y(Joint p) { return p.Z*S-p.Y*C; }
        static float Z(Joint p) { return p.Z*C+p.Y*S; }
        static float Sq(float a) { return a*a; }
        static float Lerp(float a,float b,float f) { return a+(b-a)*f; }

        void Volume(byte part,Joint p,float xx,float xy,float yy,float height)
        {
            float det=Math.Max(.001f,xx*yy-xy*xy);
            float a=yy/det,b=-2*xy/det,c=xx/det;
            float r=(float)Math.Sqrt((xx+yy)*.5f);
            float x=Ox+p.X,y=Oy+Y(p),z=Z(p);
            int rx=(int)(Math.Sqrt(xx))+5,ry=(int)(Math.Sqrt(yy))+5;
            int left=Math.Max(0,(int)x-rx),right=Math.Min(W,(int)x+rx+1);
            int top=Math.Max(0,(int)y-ry),bottom=Math.Min(H,(int)y+ry+1);
            for(int row=top;row<bottom;row++) {
                float v=row-y, bv=b*v, cv=c*v*v;
                int idx=row*W+left;
                for(int col=left;col<right;col++,idx++) {
                    float u=col-x, q=u*(u*a+bv)+cv;
                    float d=r*(1-(float)Math.Sqrt(Math.Max(0,q)));
                    if(d< -5) continue;
                    float old=field[idx];
                    // Smooth the seam between volumes, but leave space between feet.
                    float k=part==0 ? 3.6f : part==6 ? 2.9f : (bongoUnified && (part==1 || part==2)) ? 2.4f : part>=7 ? 1.1f : 1.25f;
                    float h=Math.Max(k-Math.Abs(old-d),0);
                    field[idx]=Math.Max(old,d)+h*h/(4*k);
                    if(breed.Pattern!=CoatPattern.Solid && q<=1.45f) RecordCoatPixel(idx,col,row,part,z,height,q);
                    if(q>1) continue;
                    float front=z+height*(float)Math.Sqrt(1-q);
                    if(front>depth[idx]) { depth[idx]=front;owner[idx]=part; }
                }
            }
        }

        void Ball(byte part,Joint p,float r)
        {
            float ground=Math.Max(.3f,Math.Min(1,p.Y/r));
            float w=r*(1+.22f*(1-ground));
            Volume(part,p,w*w,0,Sq(S*w)+Sq(C*ground*r),r);
        }

        void Ellipsoid(byte part,Joint p,Joint a,Joint b,Joint c)
        {
            Volume(part,p,Sq(a.X)+Sq(b.X)+Sq(c.X),a.X*Y(a)+b.X*Y(b)+c.X*Y(c),
                Sq(Y(a))+Sq(Y(b))+Sq(Y(c)),(float)Math.Sqrt(Sq(Z(a))+Sq(Z(b))+Sq(Z(c))));
        }

        internal struct EarFrame
        {
            public Joint Root,Tip,Right,Up,Forward;

            public EarFrame(Joint[] pose,int index)
            {
                int sign=index==0?1:-1;
                Joint x=pose[5],y=pose[6],z=pose[7],angles=pose[Motion.EarStart+index];
                // The unposed taper goes from (14.7,16,-1) to (15.5,41,-2.5)
                // in head space. Rotate the entire taper about its fixed root.
                Root=pose[4]+x*(sign*14.7f)+y*16-z;
                float c=(float)Math.Cos(angles.Y),s=sign*(float)Math.Sin(angles.Y);
                Right=x*c-y*s;
                Joint vertical=x*s+y*c;
                float cp=(float)Math.Cos(angles.X),sp=(float)Math.Sin(angles.X);
                Up=vertical*cp-z*sp;
                Forward=vertical*sp+z*cp;
                Tip=Root+Right*(sign*.8f)+Up*25-Forward*1.5f;
            }
        }

        void Body()
        {
            float stretch=(float)Math.Pow(28/Math.Max(8,(j[2]-j[0]).Length),.25);
            stretch=Math.Max(.93f,Math.Min(1.13f,stretch));
            float pelv=breed.PelvisR, chst=breed.ChestR, nck=breed.NeckR, pw=breed.PawR;
            if(bongoUnified) {
                // Stage A: Behind-desk body (spine, tail, skull, ears). Back legs stay occluded behind desk.
                for(int i=0;i<=6;i++) {
                    float t=i/6f;
                    Ball(0,Joint.Curve(j[0],j[1],j[2],t),stretch*(Lerp(pelv,chst,t)-.4f*t*(1-t)));
                }
                for(int i=1;i<=4;i++) {
                    float t=i/4f;
                    Ball(0,Joint.Curve(j[2],j[3],j[4],t),Lerp(chst*stretch,nck,(float)Math.Sqrt(t)));
                }
                float bt0=breed.TailR0, bt1=breed.TailR1;
                if(breed.Kind==AnimalKind.Rabbit) Ball(5,j[40],7);
                else if(breed.Kind!=AnimalKind.Hamster) for(int i=0;i<=24;i++) {
                    int n=28+i/2;
                    float t=i/24f;
                    Ball(5,i%2==0?j[n]:Joint.Mix(j[n],j[n+1],.5f),Lerp(bt0,bt1,t)-.4f*t*(1-t));
                }
                float bsx=breed.SkullX, bsy=breed.SkullY, bsz=breed.SkullZ;
                Ellipsoid(6,j[4],j[5]*bsx,j[6]*bsy,j[7]*bsz);
                if(breed.Kind!=AnimalKind.Cat) AnimalHead();
                else for(int e=0;e<2;e++) {
                    var ear=new EarFrame(j,e);
                    for(int r=1;r<5;r++) {
                        float u=r/5f;
                        Ellipsoid(6,Joint.Mix(j[4],ear.Root,u),j[5]*Lerp(bsx,10.6f,u),
                            j[6]*Lerp(bsy,3,u),j[7]*Lerp(bsz,9,u));
                    }
                    for(int i=0;i<=12;i++) {
                        float t=i/12f, down=25*t;
                        Joint p=Joint.Mix(ear.Tip,ear.Root,t);
                        float r=(float)Math.Pow(1-Math.Pow(1-down/34,1.76),.86);
                        Ellipsoid((byte)(7+e),p,ear.Right*(1+11.5f*r),ear.Up*(1.6f+.045f*down),ear.Forward*(1+9.5f*r));
                    }
                }
                // Stage B: Sub-pixel desk plane occlusion on behind-desk body ONLY before welding front arms.
                bool hasCoat=breed.Pattern!=CoatPattern.Solid;
                for(int row=0;row<H;row++) {
                    float my=row-Oy;
                    int idx=row*W;
                    for(int col=0;col<W;col++,idx++) {
                        float dy=bongoDeskY0+(col-Ox)*bongoDeskSlope;
                        float clip=dy-my;
                        if(field[idx]>clip) field[idx]=clip;
                        if(my>dy+.5f) {
                            depth[idx]=-1000;
                            owner[idx]=0;
                            if(hasCoat) { coatScore[idx]=-1e9f; coatOwner[idx]=255; }
                        }
                    }
                }
                // Stage C: Front arms welded deep into chest above desk and draping cleanly over desk/mouse/keyboard.
                for(byte n=0;n<2;n++) {
                    int k=8+n*5;
                    Joint a=Joint.Mix(j[k],j[2],.30f),paw=j[k+2];
                    Joint b=j[k+1]*1.7f-(j[k]+paw)*.35f;
                    for(int i=0;i<=10;i++) {
                        float t=i/10f;
                        Ball((byte)(n+1),Joint.Curve(a,b,paw,t),Lerp(8.4f,pw*1.14f,t));
                    }
                    Joint d=j[k+4].Unit,side=new Joint(d.Z,0,-d.X).Unit;
                    Joint up=new Joint(-d.X*d.Y,1-d.Y*d.Y,-d.Y*d.Z).Unit;
                    float fp=pw/5.1f*1.16f;
                    byte pawPart=breed.Kind==AnimalKind.Hamster || breed.Kind==AnimalKind.Rabbit
                        ? (byte)11 : (byte)(n+1);
                    Ellipsoid(pawPart,j[k+3],d*(7*fp),side*(5.4f*fp),up*(4.6f*fp));
                }
                return;
            }
            for(int i=0;i<=6;i++) {
                float t=i/6f;
                Ball(0,Joint.Curve(j[0],j[1],j[2],t),stretch*(Lerp(pelv,chst,t)-.4f*t*(1-t)));
            }
            for(int i=1;i<=4;i++) {
                float t=i/4f;
                Ball(0,Joint.Curve(j[2],j[3],j[4],t),Lerp(chst*stretch,nck,(float)Math.Sqrt(t)));
            }
            for(byte n=0;n<4;n++) {
                int k=8+n*5;
                Joint a=Joint.Mix(j[k],n<2?j[2]:j[0],.22f),paw=j[k+2];
                Joint b=j[k+1]*1.7f-(j[k]+paw)*.35f;
                for(int i=0;i<=5;i++) {
                    float t=i/5f;
                    Ball((byte)(n+1),Joint.Curve(a,b,paw,t),Lerp(n<2?7.4f:8.6f,pw,t));
                }
                Joint d=j[k+4].Unit,side=new Joint(d.Z,0,-d.X).Unit;
                Joint up=new Joint(-d.X*d.Y,1-d.Y*d.Y,-d.Y*d.Z).Unit;
                float fp=pw/5.1f;
                if(breed.Kind==AnimalKind.Rabbit && n>=2) {
                    Ball((byte)(n+1),Joint.Mix(a,j[k+1],.47f),10);
                    d=d*1.5f;
                }
                byte pawPart=breed.Kind==AnimalKind.Hamster || breed.Kind==AnimalKind.Rabbit
                    ? (byte)11 : (byte)(n+1);
                Ellipsoid(pawPart,j[k+3],d*(7*fp),side*(5.2f*fp),up*(4.5f*fp));
            }
            float t0=breed.TailR0, t1=breed.TailR1;
            if(breed.Kind==AnimalKind.Rabbit) Ball(5,j[40],7);
            else if(breed.Kind!=AnimalKind.Hamster) for(int i=0;i<=24;i++) {
                int n=28+i/2;
                float t=i/24f;
                Ball(5,i%2==0?j[n]:Joint.Mix(j[n],j[n+1],.5f),Lerp(t0,t1,t)-.4f*t*(1-t));
            }
            float sx=breed.SkullX, sy=breed.SkullY, sz=breed.SkullZ;
            Ellipsoid(6,j[4],j[5]*sx,j[6]*sy,j[7]*sz);
            if(breed.Kind!=AnimalKind.Cat) { AnimalHead(); return; }
            for(int e=0;e<2;e++) {
                var ear=new EarFrame(j,e);
                for(int r=1;r<5;r++) {
                    float u=r/5f;
                    Ellipsoid(6,Joint.Mix(j[4],ear.Root,u),j[5]*Lerp(sx,10.6f,u),
                        j[6]*Lerp(sy,3,u),j[7]*Lerp(sz,9,u));
                }
                for(int i=0;i<=12;i++) {
                    float t=i/12f, down=25*t;
                    Joint p=Joint.Mix(ear.Tip,ear.Root,t);
                    float r=(float)Math.Pow(1-Math.Pow(1-down/34,1.76),.86);
                    Ellipsoid((byte)(7+e),p,ear.Right*(1+11.5f*r),ear.Up*(1.6f+.045f*down),ear.Forward*(1+9.5f*r));
                }
            }
        }

        // A thin internal rim is visible only when two different depths meet.
        bool Edge(int a,int b)
        {
            return owner[a]!=owner[b] && depth[b]>-500 && depth[a]>depth[b]+3 &&
                   (owner[a]!=0 && !(owner[a]>=7 && owner[b]==6));
        }

        // Each lattice edge has an ID (horizontal even, vertical odd).
        // Connect the zero crossings in each cell and walk the closed contours.
        void Contour()
        {
            skin.Rewind();
            for(int i=0;i<field.Length-W-1;i++) {
                int cell=(field[i]>0?1:0)|(field[i+1]>0?2:0)|
                    (field[i+W+1]>0?4:0)|(field[i+W]>0?8:0);
                if(cell==0 || cell==15) continue;
                int top=i*2,left=top+1,right=top+3,bottom=top+W*2;
                switch(cell) {
                    case 1: links[left]=top; break;
                    case 2: links[top]=right; break;
                    case 3: links[left]=right; break;
                    case 4: links[right]=bottom; break;
                    case 5: links[left]=top; links[right]=bottom; break;
                    case 6: links[top]=bottom; break;
                    case 7: links[left]=bottom; break;
                    case 8: links[bottom]=left; break;
                    case 9: links[bottom]=top; break;
                    case 10: links[top]=right; links[bottom]=left; break;
                    case 11: links[bottom]=right; break;
                    case 12: links[right]=left; break;
                    case 13: links[right]=top; break;
                    case 14: links[top]=left; break;
                }
            }
            for(int edge=0;edge<links.Length;edge++) {
                if(links[edge]==0) continue;
                int at=edge,n=0;
                while(links[at]!=0) {
                    int i=at/2;
                    bool vertical=(at&1)!=0;
                    float t=field[i]/(field[i]-field[i+(vertical?W:1)]);
                    loop[n++]=new SKPoint(i%W-Ox+(vertical?0:t),i/W-Oy+(vertical?t:0));
                    int next=links[at];links[at]=0;at=next;
                }
                if(n<6) continue;
                for(int pass=0;pass<8;pass++) {
                    SKPoint first=loop[0],prev=loop[n-1];
                    for(int i=0;i<n;i++) {
                        SKPoint p=loop[i],q=i+1==n?first:loop[i+1];
                        loop[i]=new SKPoint((prev.X+2*p.X+q.X)*.25f,(prev.Y+2*p.Y+q.Y)*.25f);
                        prev=p;
                    }
                }
                skin.MoveTo((loop[n-1].X+loop[0].X)*.5f,(loop[n-1].Y+loop[0].Y)*.5f);
                for(int i=0;i<n;i++) {
                    SKPoint a=loop[i],b=loop[i+1==n?0:i+1];
                    skin.QuadTo(a.X,a.Y,(a.X+b.X)*.5f,(a.Y+b.Y)*.5f);
                }
                skin.Close();
            }
        }

        static readonly int[] Neighbors={1,-1,W,-W,W+1,W-1,-W+1,-W-1};

        int Trace(int i,int direction)
        {
            int n=0;
            while(true) {
                int next=0;
                foreach(int delta in Neighbors) if(links[i+delta]!=0 && owner[i+delta]==owner[i]) {
                    next=i+delta;
                    break;
                }
                if(next==0) return n;
                links[next]=0;
                i=next;
                loop[loop.Length/2+direction*(++n)]=new SKPoint(i%W-Ox,i/W-Oy);
            }
        }

        void DrawSkin(SKCanvas g)
        {
            DrawSkin(g,null);
        }

        void DrawSkin(SKCanvas g,SKPath borderClip)
        {
            for(int i=0;i<field.Length;i++) { field[i]=-10;depth[i]=-1000;owner[i]=0; }
            ResetCoatTile();
            Body();
            Contour();
            ink.Color=breed.Fur;
            rim.Color=breed.Rim;
            if(borderClip!=null) {
                g.Save();
                g.ClipPath(borderClip,SKClipOperation.Intersect,true);
                g.DrawPath(skin,border);
                g.Restore();
            } else {
                g.DrawPath(skin,border);
            }
            g.DrawPath(skin,ink);
            if(breed.Kind!=AnimalKind.Cat) AnimalColors(g);
            else if(breed.Pattern!=CoatPattern.Solid) PaintCoatPattern(g);
            path.Rewind();
            for(int i=W*2;i<W*(H-2);i++) {
                if(field[i]<1.4f || owner[i]==0 || owner[i]>=7) continue;
                if(Edge(i,i-1)||Edge(i,i+1)||Edge(i,i-W)||Edge(i,i+W))
                    links[i]=1;
            }
            // Join visible depth discontinuities into continuous inner outlines.
            for(int i=W*2;i<W*(H-2);i++) {
                if(links[i]==0) continue;
                links[i]=0;
                int mid=loop.Length/2;
                loop[mid]=new SKPoint(i%W-Ox,i/W-Oy);
                int start=mid-Trace(i,-1),end=mid+Trace(i,1);
                if(end-start<4) continue;
                path.MoveTo(loop[start]);
                for(int n=start+1;n<end;n++) {
                    SKPoint p=loop[n],q=loop[n+1];
                    path.QuadTo(p.X,p.Y,(p.X+q.X)*.5f,(p.Y+q.Y)*.5f);
                }
                path.LineTo(loop[end]);
            }
            g.DrawPath(path,rim);
        }

        internal void DrawBongoUnified(SKCanvas canvas,Motion pose,float deskY0,float deskSlope,SKPath borderClip)
        {
            Joint expression;
            bongoUnified=true;
            bongoDeskY0=deskY0;
            bongoDeskSlope=deskSlope;
            try {
                breed=pose.Breed;
                scale=1f;
                j=pose.FacePose(out expression);
                DrawSkin(canvas,borderClip);
                Eye(canvas,1,pose,expression);
                Eye(canvas,-1,pose,expression);
                if(breed.Kind==AnimalKind.Cat) Mouth(canvas,expression.Y);
                else AnimalMouth(canvas,expression.Y);
            } finally {
                bongoUnified=false;
            }
        }

        public void Draw(SKCanvas canvas,Motion pose,float x,float y,float size)
        {
            if(pose.HandoffActive && !drawingHandoff) {
                DrawHandoff(canvas,pose,x,y,size);
                return;
            }
            Joint expression;
            breed=pose.Breed;
            scale=size; j=pose.FacePose(out expression);
            originX=x; originY=y-pose.Lift*size;
            canvas.Save();
            canvas.Translate(x,y);
            canvas.Scale(size);
            DrawMusicStageBack(canvas,pose);
            bool onLedge=pose.WinPerchStage==WindowPerchStage.Perched;
            for(int i=0;i<7 && !pose.Pulling && !onLedge;i++) {
                float radius=15+i*2;
                canvas.DrawOval(6,3,radius+pose.Run*8,radius*.40f,shade);
            }
            for(int k=11;k<28 && !pose.Pulling && pose.Lift<1;k+=5) {
                Joint foot=j[k];
                if(foot.Y>10) continue;
                for(int i=0;i<4;i++) canvas.DrawOval(foot.X+2,foot.Z*S+1,6+i*2,2+i,shade);
            }
            bool front=Math.Cos(pose.ImpactYaw)>.1;
            bool brakeFront=BrakeDustInFront(pose);
            if(!front) DrawImpact(canvas,pose);
            if(!brakeFront) DrawBrakeDust(canvas,pose);
            if(pose.ParcelStage!=0 && !pose.ParcelInFront) DrawIconParcel(canvas,pose);
            canvas.Save();
            canvas.Translate(0,-pose.Lift);
            DrawRollArcs(canvas,pose,false);
            DrawSkin(canvas);
            Eye(canvas,1,pose,expression);
            Eye(canvas,-1,pose,expression);
            if(breed.Kind==AnimalKind.Cat) Mouth(canvas,expression.Y);
            else AnimalMouth(canvas,expression.Y);
            if(pose.Stars>0) {
                eye.Color=new SKColor(247,185,48,(byte)(255*pose.Stars));
                eye.StrokeWidth=1.7f;
                for(int i=0;i<3;i++) {
                    double a=pose.Time*4+i*2*Math.PI/3;
                    float cx=j[4].X+25*(float)Math.Cos(a),cy=Y(j[4])-30+5*(float)Math.Sin(a);
                    path.Rewind();
                    for(int k=0;k<10;k++) {
                        double b=a+Math.PI*k/5;
                        float r=k%2==0?5:2;
                        float px=cx+r*(float)Math.Cos(b),py=cy+r*(float)Math.Sin(b);
                        if(k==0) path.MoveTo(px,py); else path.LineTo(px,py);
                    }
                    path.Close();
                    canvas.DrawPath(path,eye);
                }
            }
            DrawIdleMarks(canvas,pose); DrawRollArcs(canvas,pose,true);
            DrawSweatDrops(canvas,pose);
            DrawAlertMark(canvas,pose);
            DrawControlMarks(canvas,pose);
            DrawBubble(canvas,pose);
            canvas.Restore();
            if(pose.ParcelStage!=0 && pose.ParcelInFront) DrawIconParcel(canvas,pose);
            if(pose.ParcelStage==3) DrawParcelSparkles(canvas,pose);
            if(front) DrawImpact(canvas,pose);
            if(brakeFront) DrawBrakeDust(canvas,pose);
            canvas.Restore();
        }
        public void Dispose() { DisposeBreedResources();DisposeFeedback();path.Dispose();eye.Dispose();shade.Dispose();skin.Dispose();rim.Dispose();ink.Dispose();border.Dispose(); }
    }
}
