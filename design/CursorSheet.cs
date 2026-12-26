using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

class CursorSheet {
    static Graphics g;
    static Color C(string s){return ColorTranslator.FromHtml("#"+s);}
    static SolidBrush B(string c){return new SolidBrush(C(c));}
    static Pen P(string c,float w){return new Pen(C(c),w){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};}
    const string k="100F12", w="FFFFFF", gold="FFBD39", paper="FAF8F3", muted="706D69", dark="26252C";
    static GraphicsPath Box(float x,float y,float width,float h,float r){
        GraphicsPath p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+width-d,y,d,d,270,90);
        p.AddArc(x+width-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure(); return p;
    }
    static void R(float x,float y,float width,float h,float r,string c){using(var p=Box(x,y,width,h,r))g.FillPath(B(c),p);}
    static void L(float x,float y,float xx,float yy,string c,float t){g.DrawLine(P(c,t),x,y,xx,yy);}
    static void E(float x,float y,float rx,float ry,string c){g.FillEllipse(B(c),x-rx,y-ry,rx*2,ry*2);}
    static void T(string txt,float x,float y,float size,string c,bool bold=false,bool mid=false){
        using(var f=new Font("Microsoft YaHei",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var sf=new StringFormat(){Alignment=mid?StringAlignment.Center:StringAlignment.Near,LineAlignment=StringAlignment.Center})
        g.DrawString(txt,f,B(c),x,y,sf);
    }
    static GraphicsPath head(){
        var p=new GraphicsPath();
        p.AddBezier(-6,-1,-6,-3,-6,-7,-5,-7);
        p.AddBezier(-5,-7,-4,-7,-2,-5,-1.5f,-4.5f);
        p.AddLine(-1.5f,-4.5f,1.5f,-4.5f);
        p.AddBezier(1.5f,-4.5f,2,-5,4,-7,5,-7);
        p.AddBezier(5,-7,6,-7,6,-3,6,-1);
        p.AddBezier(6,-1,7,3,4,5.5f,0,5.5f);
        p.AddBezier(0,5.5f,-4,5.5f,-7,3,-6,-1);
        p.CloseFigure();return p;
    }
    static void Icon(int type,float x,float y,float scale,float angle=0){
        var st=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(scale,scale);
        if(type==0){E(0,0,8,8,w);E(0,0,5,5,k);g.Restore(st);return;}
        var arrows=g.Save();g.RotateTransform(angle);
        for(int d=-1;d<=1;d+=2){
            float space = Math.Abs(angle)==45 ? 1.5f : 0f;
            var pt=new PointF[]{new PointF(d*(10.7f+space),-4.2f),new PointF(d*(14.7f+space),0),new PointF(d*(10.7f+space),4.2f)};
            if(type==3){
                var path=new GraphicsPath();
                path.AddPolygon(new PointF[]{new PointF(10*d,-4),new PointF(16*d,0),new PointF(10*d,4)});
                g.DrawPath(P(w,3.3f),path);g.FillPath(B(k),path);
            }else{
                g.DrawLines(P(w,7.6f),pt);g.DrawLines(P(k,4.7f),pt);g.DrawLines(P(type==1?gold:"FF9994",1.95f),pt);
            }
        }
        g.Restore(arrows);
        if(type==1){
            using(var p=head()){g.DrawPath(P(w,3.6f),p);g.FillPath(B(k),p);}
            E(-2.4f,0,1.06f,1.52f,gold);E(2.4f,0,1.06f,1.52f,gold);
        }else if(type==2){
            for(int layer=0;layer<2;layer++){
                float r=layer==0?1.65f:0;
                string c=layer==0?w:k;
                E(0,1,6.25f+r,5.85f+r,c);
                E(0,-4,2.8f+r,3+r,c);
                E(-4.35f,-2.1f,2.55f+r,2.87f+r,c);E(4.35f,-2.1f,2.55f+r,2.87f+r,c);
            }
            E(0,2.25f,3.4f,2.45f,"FF9994");E(0,1,2.43f,2,"FF9994");
            E(0,-3.9f,1.36f,1.63f,"FF9994");E(-4,-2,1.2f,1.55f,"FF9994");E(4,-2,1.2f,1.55f,"FF9994");
        }else{ E(0,0,7.25f,7.25f,w);E(0,0,5.15f,5.15f,k);E(0,0,1.65f,1.65f,gold); }
        g.Restore(st);
    }
    static void Cat(float x,float y){
        var st=g.Save();g.TranslateTransform(x,y);
        var p=new GraphicsPath();
        p.AddBezier(-39,-91,-43,-109,-37,-143,-32,-144);
        p.AddBezier(-32,-144,-26,-145,-15,-125,-10,-124);
        p.AddBezier(-10,-124,-5,-124,-3,-145,3,-146);
        p.AddBezier(3,-146,13,-146,30,-103,26,-86);
        p.AddBezier(26,-86,23,-75,37,-71,43,-43);
        p.AddBezier(43,-43,48,-25,43,-16,62,-16);
        p.AddBezier(62,-16,94,-16,93,-43,103,-39);
        p.AddBezier(103,-39,120,-33,98,5,53,-1);
        p.AddBezier(53,-1,33,-5,27,4,4,4);
        p.AddBezier(4,4,-19,5,-43,4,-39,-10);
        p.AddBezier(-39,-10,-37,-20,-29,-49,-26,-62);
        p.AddBezier(-26,-62,-24,-69,-38,-74,-39,-91);
        p.CloseFigure();
        g.DrawPath(P(w,9),p);g.FillPath(B("08080A"),p);
        g.DrawEllipse(P(gold,2.3f),-32,-99,11,13);g.DrawEllipse(P(gold,2.3f),-10,-101,12,13);
        g.DrawBezier(P("333237",2),-12,-35,-12,-22,-19,-15,-16,-7);
        g.Restore(st);
    }
    static void Main(string[] args){
        const int W=1200,H=912,S=3;
        using(var img=new Bitmap(W*S,H*S)){
        g=Graphics.FromImage(img);g.ScaleTransform(S,S);g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(C(paper));
        T("CAT CURSOR  /  02",46,36,15,muted,true);
        T("边缘拖动指示",44,84,38,k,true);
        T("指针设计预览     /     未实装",1156-220,80,17,muted);
        R(44,130,1112,242,25,dark);
        T("A    猫耳金瞳",82,183,28,w,true);
        T("靠近可拖动边缘时，黑点长出猫耳。",82,231,19,"EDEAE6");
        T("金色尖角指向可拖动的方向。",82,263,19,"EDEAE6");
        R(82,306,117,34,17,gold);T("首选方案",140,322,16,k,true,true);
        R(560,153,570,196,17,"476176");
        var clip=g.Save();g.SetClip(Box(560,153,570,196,17));
        g.FillRectangle(B("344C61"),560,153,205,196);
        L(765,153,765,349,"A7C0D0",2);
        E(902,324,86,8,"364C5E");
        Cat(862,316);
        Icon(1,765,315,2);
        g.Restore(clip);
        T("分隔条示意   × 2",577,178,14,"D0E1EE");
        string[] titles={"A   猫耳金瞳","B   粉色肉垫","C   金芯黑点"};
        string[] notes={"延续黑猫剪影和金色眼睛","小爪印提示可以抓住拖动","保留圆点，突出中心位置"};
        for(int i=0;i<3;i++){
            int x=44+376*i;
            R(x,398,360,229,20,i==0?"FFE6A5":"EAE7E1");
            R(x+2,400,356,225,18,i==0?"FFF5D8":"FFFFFF");
            T(titles[i],x+180,437,22,k,true,true);
            Icon(i+1,x+180,504,4.2f);
            T(notes[i],x+180,581,17,muted,false,true);
        }
        T("方向与尺寸",44,674,24,k,true);
        T("A 方案    /    下方按 1∶1 绘制，预览缩放会影响实际大小",229,676,16,muted);
        string[] dirs={"普通","左右","上下","左上 · 右下","右上 · 左下"};
        int[] angles={0,0,90,45,-45};
        R(44,741,1112,135,18,"FFFFFF");
        var cl=g.Save();g.SetClip(Box(44,741,1112,135,18));
        g.FillRectangle(B(dark),44,809,1112,70);g.Restore(cl);
        for(int i=0;i<5;i++){
            int x=156+i*222;
            T(dirs[i],x,718,16,muted,false,true);
            for(int j=0;j<2;j++){
                int y=775+j*67;
                if(i>0){
                    var st=g.Save();g.TranslateTransform(x,y);g.RotateTransform(angles[i]);
                    L(0,-30,0,30,j==0?"CECDD3":"666371",2);g.Restore(st);
                }
                Icon(i==0?0:1,x,y,1,angles[i]);
            }
        }
        g.Dispose();
        using(var output=new Bitmap(W,H)){
            using(var gr=Graphics.FromImage(output)){
                gr.InterpolationMode=InterpolationMode.HighQualityBicubic;
                gr.PixelOffsetMode=PixelOffsetMode.HighQuality;
                gr.DrawImage(img,new Rectangle(0,0,W,H),0,0,W*S,H*S,GraphicsUnit.Pixel);
            }
            output.Save(args[0], ImageFormat.Png);
        }}
    }
}
