using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One small sRGB canvas per active instrument. Shared by both crew stations.
    internal sealed class Display
    {
        internal readonly Texture2D texture;
        readonly Color32[] pixels=new Color32[512*360];
        readonly char[] number=new char[16];
        readonly float pixelAspect;
        internal static readonly Color32
            ink=new Color32(2,5,9,255),blue=new Color32(14,47,109,255),
            brown=new Color32(93,39,19,255),line=new Color32(22,79,43,255),
            paper=new Color32(182,195,181,255),green=new Color32(96,189,102,255),
            cyan=new Color32(79,152,90,255),amber=new Color32(195,166,43,255),
            red=new Color32(237,41,33,255),slate=new Color32(6,23,22,255);
        const string letters="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-+./%:<>!?°kmhtsfp";
        static readonly byte[] columns={
            62,81,73,69,62, 0,66,127,64,0, 98,81,73,73,70, 34,65,73,73,54, 24,20,18,127,16,
            39,69,69,69,57, 62,73,73,73,50, 1,113,9,5,3, 54,73,73,73,54, 38,73,73,73,62,
            126,9,9,9,126, 127,73,73,73,54, 62,65,65,65,34, 127,65,65,34,28, 127,73,73,73,65,
            127,9,9,9,1, 62,65,73,73,122, 127,8,8,8,127, 0,65,127,65,0, 32,64,65,63,1,
            127,8,20,34,65, 127,64,64,64,64, 127,2,12,2,127, 127,4,8,16,127, 62,65,65,65,62,
            127,9,9,9,6, 62,65,81,33,94, 127,9,25,41,70, 38,73,73,73,50, 1,1,127,1,1,
            63,64,64,64,63, 31,32,64,32,31, 127,32,24,32,127, 99,20,8,20,99, 3,4,120,4,3, 97,81,73,69,67,
            8,8,8,8,8, 8,8,62,8,8, 0,96,96,0,0, 64,48,8,6,1, 67,51,8,102,97,
            0,54,54,0,0, 8,20,34,65,0, 0,65,34,20,8, 0,0,95,0,0, 2,1,81,9,6,
            6,9,9,6,0, 127,16,40,68,0, 124,4,24,4,120, 127,8,4,4,120, 4,63,68,64,32,
            72,84,84,84,36, 8,126,9,1,2, 124,20,20,20,8};
        internal Display(string name,float aspect=1)
        {
            pixelAspect=aspect;
            texture=new Texture2D(512,360,TextureFormat.RGBA32,false){name="AC-91 "+name,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        }
        internal void Upload(){texture.SetPixelData(pixels,0);texture.Apply(false,false);}
        internal void Clear(){Array.Fill(pixels,ink);}
        internal void PowerOff(){Array.Fill(pixels,new Color32(0,0,0,255));Upload();}
        internal void Fill(int x,int y,int w,int h,Color32 c)
        {
            var end=Min(360,y+h);var right=Min(512,x+w);x=Max(0,x);
            if(right<=x)return;
            for(int j=Max(0,y);j<end;j++)
            {
                int p=(359-j)*512;
                for(int k=x;k<right;k++)pixels[p+k]=c;
            }
        }
        internal void Frame(int x,int y,int w,int h,Color32 c,int d=2)
        {
            Fill(x,y,w,d,c);Fill(x,y+h-d,w,d,c);Fill(x,y,d,h,c);Fill(x+w-d,y,d,h,c);
        }
        internal void Stroke(int x,int y,int x1,int y1,Color32 c,int width=2)
        {
            if(y==y1){Fill(Min(x,x1),y,Abs(x1-x)+width,width,c);return;}
            if(x==x1){Fill(x,Min(y,y1),width,Abs(y1-y)+width,c);return;}
            int n=Max(Abs(x1-x),Abs(y1-y));
            for(int i=0;i<=n;i++)Fill(x+(x1-x)*i/n,y+(y1-y)*i/n,width,width,c);
        }
        // All instruments share one 512 x 360 raster, but the glass on the
        // panel varies from narrow vertical tapes to a wide engine monitor.
        void Glyph(float pen,int y,char symbol,Color32 color,int scale,float unit)
        {
            int i=letters.IndexOf(symbol);
            if(i<0&&symbol>='a'&&symbol<='z')i=symbol-'a'+10;
            if(i<0)return;
            int x=FloorToInt(pen+.5f);
            for(int u=0;u<5;u++)
            {
                int next=FloorToInt(pen+(u+1)*unit+.5f);
                byte bits=columns[i*5+u];
                for(int v=0;bits!=0;v++,bits>>=1)
                    if((bits&1)!=0)Fill(x,y+v*scale,Max(1,next-x),scale,color);
                x=next;
            }
        }
        internal void Text(int x,int y,string text,Color32 color,int scale=2,bool center=true,float aspect=0)
        {
            if(string.IsNullOrEmpty(text))return;
            float unit=scale*(aspect>0?aspect:pixelAspect);
            float pen=center?x-unit*(text.Length*6-1)*.5f:x;
            foreach(char symbol in text)
            {
                Glyph(pen,y,symbol,color,scale,unit);
                pen+=unit*6;
            }
        }
        // Reuse a short digit buffer. The instrument loop has dozens of changing
        // readouts, including padded headings and fractions with a fixed precision.
        internal void Number(int x,int y,float value,Color32 color,int scale=2,string prefix="",string suffix="",int decimals=0,int digits=1,bool signed=false)
        {
            if(float.IsNaN(value)||float.IsInfinity(value)){Text(x,y,"---",color,scale);return;}
            int magnitude=RoundToInt(Abs(value)*(decimals==0?1:decimals==1?10:100));
            int end=number.Length,count=0;
            bool negative=value<0&&magnitude>0,showPlus=signed&&value>0&&magnitude>0;
            do
            {
                if(decimals>0&&count==decimals)number[--end]='.';
                number[--end]=(char)('0'+magnitude%10);
                magnitude/=10;count++;
            }
            while(magnitude>0||count<digits+decimals);
            if(negative||showPlus)number[--end]=negative?'-':'+';
            int size=prefix.Length+number.Length-end+suffix.Length;
            float unit=scale*pixelAspect;
            float pen=x-unit*(size*6-1)*.5f;
            foreach(char c in prefix){Glyph(pen,y,c,color,scale,unit);pen+=unit*6;}
            for(int i=end;i<number.Length;i++){Glyph(pen,y,number[i],color,scale,unit);pen+=unit*6;}
            foreach(char c in suffix){Glyph(pen,y,c,color,scale,unit);pen+=unit*6;}
        }
        internal static Texture2D Legend(string text)
        {
            const int w=128,h=48;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,true){name="AC-91 "+text,wrapMode=TextureWrapMode.Clamp};
            Color32[] mask=new Color32[w*h];
            Array.Fill(mask,new Color32(40,40,40,255));
            int x=(w-text.Length*24+4)/2;
            foreach(char symbol in text)
            {
                int i=letters.IndexOf(symbol);
                for(int u=0;u<5;u++)
                    for(int v=0;v<7;v++)
                        if((columns[i*5+u]&(1<<v))!=0)
                            for(int dx=0;dx<4;dx++)for(int dy=0;dy<4;dy++)
                                mask[(h-11-4*v-dy)*w+x+4*u+dx]=new Color32(255,255,255,255);
                x+=24;
            }
            tex.SetPixels32(mask);tex.Apply(true,true);return tex;
        }
        internal void Circle(int x,int y,int rx,int ry,Color32 tint,int width=1,int start=0,int finish=360)
        {
            if(finish<=start||rx<1||ry<1)return;
            // Keep the arc within a fraction of a pixel using fewer segments for
            // small dials. Rotate a unit vector instead of evaluating every vertex.
            float arc=(finish-start)*Deg2Rad;
            int n=Clamp(CeilToInt(arc*Sqrt(Max(rx,ry))),1,120);
            float ds=Sin(arc/n),dc=Cos(arc/n),s=Sin(start*Deg2Rad),c=Cos(start*Deg2Rad);
            int lastX=x+RoundToInt(c*rx),lastY=y+RoundToInt(s*ry);
            for(int i=0;i<n;i++)
            {
                float next=c*dc-s*ds;
                s=s*dc+c*ds;c=next;
                int dx=x+RoundToInt(c*rx),dy=y+RoundToInt(s*ry);
                if(lastX!=dx||lastY!=dy)Stroke(lastX,lastY,dx,dy,tint,width);
                lastX=dx;lastY=dy;
            }
        }
        static int[][] maps,compactMaps;
        static byte[] structurePick;
        internal static int StructureAt(int x,int y)
        {
            if(structurePick==null||x<0||x>=512||y<0||y>=360)return -1;
            return structurePick[(359-y)*512+x]-1;
        }
        // The engineering inset is centred between the row of tabs and
        // the section selector. Use the same projection for live mounts.
        internal static Vector2Int CompactPoint(Vector3 position)=>new Vector2Int(
            256+RoundToInt(position.x*(256f*1.6f*.66f/281f)),
            180-RoundToInt((position.z-8.3f)*(256f*1.6f*.66f/281f)));
        // Project the same zone masks as the HUD into the central MFD. Store
        // just the covered texels, so there is no readback during flight.
        internal static void MapAirframe(Texture2D atlas)
        {
            var alpha=atlas.GetPixels32();
            maps=new int[Assets.Sections.Count+1][];
            compactMaps=new int[maps.Length][];
            for(int i=0;i<maps.Length;i++)
            {
                bool wire=i==maps.Length-1;
                int u=wire?1024:(i%8)*256,v=wire?0:(i/8)*256;
                var area=new List<int>();
                var inset=new List<int>();
                for(int y=0;y<256;y++)for(int x=0;x<256;x++)
                {
                    if(alpha[(v+y)*atlas.width+u+x].a<(wire?65:120))continue;
                    int sx=256+RoundToInt((x-128)*1.6f),sy=194+RoundToInt((y-128)*1.6f);
                    if(sy>305||sy<75)continue;
                    area.Add(sy*512+sx);
                    int dx=256+RoundToInt((x-128)*1.6f*.66f);
                    int dy=179+RoundToInt((y-128)*1.6f*.66f);
                    inset.Add(dy*512+dx);
                }
                maps[i]=area.ToArray();
                compactMaps[i]=inset.ToArray();
            }
            // Give small sections priority where two projected masks overlap.
            structurePick=new byte[512*360];
            for(int i=0;i<maps.Length-1;i++)
                foreach(var p in maps[i])
                {
                    void Mark(int at)
                    {
                        int old=structurePick[at]-1;
                        if(old<0||maps[old].Length>maps[i].Length)structurePick[at]=(byte)(i+1);
                    }
                    Mark(p);Mark(p+1);Mark(p+512);Mark(p+513);
                }
        }
        internal void CompactSection(int zone,Color32 tint)
        {
            if(compactMaps==null||zone>=compactMaps.Length-1)return;
            foreach(int p in compactMaps[zone<0?compactMaps.Length-1:zone])
                pixels[p]=pixels[p+1]=pixels[p+512]=pixels[p+513]=tint;
        }
        internal void Section(int zone,Color32 tint)
        {
            if(maps==null)return;
            foreach(int p in maps[zone<0?maps.Length-1:zone])
            {
                pixels[p]=pixels[p+1]=pixels[p+512]=pixels[p+513]=tint;
            }
        }
        internal void Ball(float pitch,float roll)
        {
            float s=Sin(roll*Deg2Rad),c=Cos(roll*Deg2Rad);
            for(int y=64;y<=272;y++)
            {
                float v=(y-168)*c-pitch*3.4f;
                int w=RoundToInt(Sqrt(104*104-(y-168)*(y-168))*1.405f);
                int row=(359-y)*512;
                for(int x=-w;x<=w;x++)
                {
                    float d=v-x*.712f*s;
                    pixels[row+256+x]=d<-1?blue:d>1?brown:paper;
                }
            }
            Circle(256,168,146,104,cyan,2);
            for(int k=-60;k<=60;k+=10)
            {
                if(Abs(pitch-k)>23||k==0)continue;
                float a=(pitch-k)*3.4f;
                int x=256-RoundToInt(s*a*1.41f),y=168+RoundToInt(c*a);
                int dx=RoundToInt(c*36),dy=RoundToInt(s*26);
                Stroke(x-dx,y-dy,x+dx,y+dy,paper);
            }
            Stroke(162,167,220,167,paper,4);Stroke(220,167,237,182,paper,4);
            Stroke(237,182,256,166,paper,4);Stroke(256,166,275,182,paper,4);
            Stroke(275,182,292,167,paper,4);Stroke(292,167,350,167,paper,4);
        }
        internal void Banner(string page,string right="",int scale=2)
        {
            Clear();Fill(0,0,512,38,slate);Fill(0,37,512,2,line);
            Fill(12,9,5,20,green);
            int y=(38-7*scale)/2;
            Text(29,y,page,paper,scale,false);
            Text(498-RoundToInt(right.Length*6*scale*pixelAspect),y,right,cyan,scale,false);
            Fill(0,316,512,2,line);
        }
    }
}
