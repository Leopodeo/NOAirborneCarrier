using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Threading.Tasks;

// Authoring only. Project the closed, clean AC-91 in aircraft coordinates.
// Depth, changes in surface normal and component boundaries drive the bright
// technical linework. Each frame can be read independently at any time scale.
namespace AC91
{
    public sealed class BootRaster
    {
        const int W=768,H=384,S=2,X=W*S,Y=H*S,Frames=150;
        struct Vertex { public float x,y,z,nx,ny,nz; }
        struct Point { public float x,y,z,light; }
        struct Triangle { public int a,b,c,id; }
        readonly List<Vertex> model=new List<Vertex>();
        readonly List<Triangle> triangles=new List<Triangle>();
        int surface;
        public void Add(BinaryReader source,int count,bool fracture,float[] center,int[] sizes)
        {
            int offset=model.Count;
            for(int i=0;i<count;i++){
                model.Add(new Vertex {
                    x=source.ReadSingle()+center[0], y=source.ReadSingle()+center[1],
                    z=source.ReadSingle()+center[2], nx=source.ReadSingle(),
                    ny=source.ReadSingle(), nz=source.ReadSingle()
                });
                source.BaseStream.Position+=8;
            }
            if(fracture)source.BaseStream.Position+=count*12;
            foreach(int n in sizes){
                int group=++surface;
                for(int i=0;i<n;i+=3)
                    triangles.Add(new Triangle{a=source.ReadInt32()+offset,b=source.ReadInt32()+offset,c=source.ReadInt32()+offset,id=group});
            }
        }

        sealed class Raster
        {
            public float[] z=new float[X*Y],light=new float[X*Y];
            public int[] ids=new int[X*Y];
            public byte[] pixels=new byte[W*H];
            public Point[] screen;
            public Raster(int count){screen=new Point[count];}
            public void Fill(Point a,Point b,Point c,int id)
            {
                int left=Math.Max(0,(int)Math.Ceiling(Math.Min(a.x,Math.Min(b.x,c.x))));
                int right=Math.Min(X-1,(int)Math.Max(a.x,Math.Max(b.x,c.x)));
                int bottom=Math.Max(0,(int)Math.Ceiling(Math.Min(a.y,Math.Min(b.y,c.y))));
                int top=Math.Min(Y-1,(int)Math.Max(a.y,Math.Max(b.y,c.y)));
                if(right<left||top<bottom)return;
                float ux=b.x-a.x,uy=b.y-a.y,vx=c.x-a.x,vy=c.y-a.y;
                float det=ux*vy-uy*vx;
                if(Math.Abs(det)<.00001f)return;
                float inv=1/det;
                for(int y=bottom;y<=top;y++){
                    for(int x=left;x<=right;x++){
                        float s=((x-a.x)*vy-(y-a.y)*vx)*inv;
                        float t=((y-a.y)*ux-(x-a.x)*uy)*inv;
                        if(s<-.00001f||t<-.00001f||s+t>1.00001f)continue;
                        int k=y*X+x;
                        float depth=a.z+(b.z-a.z)*s+(c.z-a.z)*t;
                        if(depth<=z[k])continue;
                        z[k]=depth;ids[k]=id;
                        light[k]=a.light+(b.light-a.light)*s+(c.light-a.light)*t;
                    }
                }
            }
            float Shade(int k)
            {
                int id=ids[k];
                if(id==0)return 0;
                float v=z[k],l=light[k];
                if(id!=ids[k-2]||id!=ids[k+2]||id!=ids[k-2*X]||id!=ids[k+2*X])return 255;
                float edge=Math.Abs(z[k+2]+z[k-2]-2*v)+Math.Abs(z[k+2*X]+z[k-2*X]-2*v);
                float bevel=Math.Abs(light[k+2]-light[k-2])+Math.Abs(light[k+X*2]-light[k-X*2]);
                return Math.Min(255,60+102*l+155*bevel+100*edge);
            }
            public byte[] Finish()
            {
                for(int y=0;y<H;y++)for(int x=0;x<W;x++){
                    int k=2*y*X+2*x;
                    pixels[y*W+x]=(byte)((Shade(k)+Shade(k+1)+Shade(k+X)+Shade(k+X+1))*.25f+.5f);
                }
                using(var output=new MemoryStream()){
                    using(var deflate=new DeflateStream(output,CompressionLevel.Optimal,true))
                        deflate.Write(pixels,0,pixels.Length);
                    return output.ToArray();
                }
            }
        }
        byte[] Frame(int frame,Raster target)
        {
            float angle=(float)((frame/(double)Frames+.086)*Math.PI*2);
            float a=(float)Math.Sin(angle),b=(float)Math.Cos(angle);
            float elevation=(float)(.398+.083*Math.Cos(2*angle));
            float u=(float)Math.Cos(elevation),v=(float)Math.Sin(elevation);
            float left=1000,right=-1000,lower=1000,upper=-1000;
            var pts=target.screen;
            for(int k=0;k<pts.Length;k++){
                Vertex p=model[k];
                float z=a*p.x+b*p.z;
                float nz=a*p.nx+b*p.nz;
                float x=b*p.x-a*p.z,y=u*p.y-v*z;
                left=Math.Min(x,left);right=Math.Max(x,right);lower=Math.Min(y,lower);upper=Math.Max(y,upper);
                float key=.64f*(u*p.ny-v*nz)-.45f*(b*p.nx-a*p.nz)+.52f*(v*p.ny+u*nz);
                pts[k]=new Point{x=x,y=y,z=u*z+v*p.y,light=Math.Max(0,key)};
            }
            // Keep a constant scale throughout the rotation. Leave the wing
            // tips inside the bezel even when the span is parallel to it.
            float scale=(X-110)/280f;
            for(int k=0;k<pts.Length;k++){
                pts[k].x=(pts[k].x-(left+right)*.5f)*scale+X*.5f;
                pts[k].y=(pts[k].y-(lower+upper)*.5f)*scale+Y*.5f;
            }
            Array.Fill(target.z,-10000f);
            Array.Clear(target.ids,0,target.ids.Length);
            foreach(var t in triangles)target.Fill(pts[t.a],pts[t.b],pts[t.c],t.id);
            return target.Finish();
        }
        public void Write(string file)
        {
            byte[][] frames=new byte[Frames][];
            Parallel.For(0,Frames,new ParallelOptions{MaxDegreeOfParallelism=3},
                ()=>new Raster(model.Count),(i,loop,r)=>{frames[i]=Frame(i,r);return r;},r=>{});
            using(var output=new BinaryWriter(File.Create(file))){
                output.Write(0x314D4350);output.Write(W);output.Write(H);output.Write(Frames);
                foreach(var frame in frames){output.Write(frame.Length);output.Write(frame);}
            }
            Console.WriteLine("Palisade boot film, {0} triangles, {1} frames",triangles.Count,Frames);
        }
    }
}
