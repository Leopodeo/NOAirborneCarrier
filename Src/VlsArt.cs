using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One static well mesh and one shared lid mesh for the entire 64-cell battery.
    // The flight mesh and weapon rail transforms both use +Z forward, in metres.
    public sealed class VlsArt:MonoBehaviour
    {
        // The printed access covers forward of the hangar end at z=40.75.
        // Stagger the outer pair inboard of the second cooling grille (|x|=20.5).
        // Use the same rectangular pitch for sockets, lids and crown apertures.
        const float Pitch=1.55f,RowPitch=1.32f,Aspect=RowPitch/Pitch;
        const int Cells=64;
        static readonly Vector3[] muzzles=new Vector3[Cells];
        static readonly Hinge[] hinges=new Hinge[Cells];
        static readonly Vector2[] banks={new Vector2(-10.74f,37.96f),new Vector2(-17.16f,39.15f),
                                         new Vector2(10.74f,37.96f),new Vector2(17.16f,39.15f)};
        static Vector3[] closed,closedNormals;
        static Skin skin;
        static bool mapped;
        [SerializeField] MeshFilter lids;

        // Sample actual upper-skin triangles once, before the flight geometry is uploaded.
        // On a headless server the missile datums must still be identical.
        internal static Vector3 Cell(int bank,int slot)
        {
            if(!mapped)
            {
                skin=new Skin(Assets.Shapes.First(s=>s.part=="KEEL"&&s.group=="01"));
                for(int n=0;n<Cells;n++)
                {
                    var c=banks[n/16];
                    float x=c.x+Sign(c.x)*(n%4-1.5f)*Pitch;
                    float z=c.y+(1.5f-n/4%4)*RowPitch;
                    muzzles[n]=new Vector3(x,skin.Top(x,z)+.13f,z);
                }
                mapped=true;
            }
            return muzzles[bank*16+slot];
        }

        internal static void Build(AeroPart keel)
        {
            Cell(0,0);
            if(Assets.NoGraphics||skin==null){skin=null;return;}
            var frame=new Geometry();
            var leaves=new Geometry();
            for(int i=0;i<Cells;i++)Module(i,frame,leaves);
            var shader=Assets.LitShader;
            var metal=new Material(shader){name="AC-91 / magazine topcoat"};
            metal.SetTexture("_BaseMap",Stencils());
            metal.SetFloat("_Metallic",.12f);
            metal.SetFloat("_Smoothness",.28f);
            closed=leaves.vertices.ToArray();
            closedNormals=leaves.normals.ToArray();
            frame.Mount(keel,"VLS / cofferdams",metal);
            var controller=keel.gameObject.AddComponent<VlsArt>();
            controller.lids=leaves.Mount(keel,"VLS / hatches",metal);
            controller.enabled=false;
            skin.OpenWells();
            skin=null;
        }

        struct Hinge
        {
            internal int start,end;
            internal Vector3 pivot,axis;
            internal float angle;
        }

        // Eight sides with clipped corners. The well walls are vertical, while the
        // bezel and the recessed leaves follow the changing camber of the crown.
        static void Module(int n,Geometry frame,Geometry leaves)
        {
            Vector3 center=muzzles[n];
            float height=center.y-skin.Top(center.x,center.z);
            Vector3 Point(float x,float z,float lift)
            {
                float a=center.x+x,b=center.z+z*Aspect;
                return new Vector3(a,skin.Top(a,b)+height+lift,b);
            }
            Vector3[] Ring(float r,float corner,float y)
            {
                float d=r-corner;
                return new[]{Point(-d,r,y),Point(d,r,y),Point(r,d,y),Point(r,-d,y),
                    Point(d,-r,y),Point(-d,-r,y),Point(-r,-d,y),Point(-r,d,y)};
            }

            var tile=Ring(Pitch*.5f,.001f,-.062f);
            var lip=Ring(.752f,.094f,-.026f);
            var seat=Ring(.726f,.1f,-.026f);
            var well=Ring(.676f,.11f,-.121f);
            var tube=Ring(.644f,.13f,-.28f);
            var foot=tube.Select(p=>new Vector3(p.x,-2.62f,p.z)).ToArray();
            frame.Join(tile,lip,4);
            frame.Join(lip,seat,6);
            frame.Join(seat,well,1);
            frame.Join(well,tube,3);
            frame.Join(tube,foot,1);
            frame.Cap(foot,new Vector3(center.x,-2.62f,center.z),0);

            var bot=Ring(.68f,.117f,-.085f);
            var side=Ring(.68f,.117f,-.033f);
            var top=Ring(.647f,.114f,0);
            int start=leaves.vertices.Count;
            leaves.Join(bot,side,2);
            leaves.Join(side,top,5);
            leaves.Cap(top,center,0,n);
            Array.Reverse(bot);
            leaves.Cap(bot,center-Vector3.up*.085f,3);
            float sign=Sign(center.x);
            var a=Point(-sign*.685f,-.52f,.008f);
            var b=Point(-sign*.685f,.52f,.008f);
            Vector3 pivot=(a+b)*.5f;
            hinges[n]=new Hinge{start=start,end=leaves.vertices.Count,pivot=pivot,
                axis=(b-a).normalized,angle=sign*(92+Atan2(pivot.y-center.y,.685f)*Rad2Deg)};
            // A pair of hinge knuckles on the inboard edge of each leaf.
            foreach(float z in new[]{-.365f,.365f})
            {
                var p=Point(-sign*.7f,z-.097f,-.035f);
                var q=Point(-sign*.7f,z+.097f,-.035f);
                var axis=(q-p).normalized;
                var up=Vector3.Cross(axis,Vector3.right);
                Vector3 V(int i)=>.049f*(Cos(PI*i/4)*Vector3.right+Sin(PI*i/4)*up);
                for(int i=0;i<8;i++)
                {
                    Vector3 u=V(i),v=V(i+1);
                    frame.Quad(p+u,p+v,q+v,q+u,3);
                    frame.Tri(q,q+u,q+v,5);
                    frame.Tri(p,p+v,p+u,5);
                }
            }
        }

        sealed class Geometry
        {
            internal readonly List<Vector3> vertices=new List<Vector3>(),normals=new List<Vector3>();
            readonly List<Vector2> uv=new List<Vector2>();
            readonly List<int> indices=new List<int>();
            internal void Tri(Vector3 a,Vector3 b,Vector3 c,int tint,int stencil=-1)
            {
                var normal=Vector3.Cross(b-a,c-a).normalized;
                void Vertex(Vector3 p)
                {
                    indices.Add(vertices.Count);
                    vertices.Add(p);normals.Add(normal);
                    if(stencil<0)uv.Add(new Vector2(32+tint*64,32)/1024f);
                    else
                    {
                        Vector3 d=p-muzzles[stencil];
                        uv.Add(new Vector2(64+128*(stencil%8)+d.x*75,126+116*(stencil/8)+d.z*(75/Aspect))/1024f);
                    }
                }
                Vertex(a);Vertex(b);Vertex(c);
            }
            internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int tint)
            {
                Tri(a,b,c,tint);Tri(a,c,d,tint);
            }
            internal void Cap(Vector3[] rim,Vector3 center,int tint,int stencil=-1)
            {
                for(int i=0;i<8;i++)Tri(center,rim[i],rim[(i+1)%8],tint,stencil);
            }
            internal void Join(Vector3[] outside,Vector3[] inside,int tint)
            {
                for(int i=0;i<8;i++)
                {
                    int j=(i+1)%8;
                    Quad(outside[i],outside[j],inside[j],inside[i],tint);
                }
            }
            internal MeshFilter Mount(AeroPart parent,string label,Material surface)
            {
                var node=Native.Point(parent.transform,label,Vector3.zero);
                node.rotation=Quaternion.identity;
                var filter=node.gameObject.AddComponent<MeshFilter>();
                var mesh=new Mesh{name=label};
                mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
                filter.sharedMesh=mesh;
                node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=surface;
                return filter;
            }
        }

        // Instance data exists only after the first shot. No per-frame work or
        // per-cell GameObjects when closed. Multiple rounds may overlap.
        Mesh animated;
        Vector3[] positions,normal;
        float[] motion;
        internal static void Release(Aircraft a,int bank,int slot)
        {
            if(!a||(uint)bank>=4||(uint)slot>=16||!a.TryGetComponent<VlsArt>(out var unit)||!unit.lids)return;
            if(!unit.animated)
            {
                unit.animated=Instantiate(unit.lids.sharedMesh);
                unit.animated.MarkDynamic();
                unit.lids.sharedMesh=unit.animated;
                unit.positions=(Vector3[])closed.Clone();
                unit.normal=(Vector3[])closedNormals.Clone();
                unit.motion=new float[Cells];
            }
            unit.motion[16*bank+slot]=.0001f;
            unit.enabled=true;
        }

        void LateUpdate()
        {
            if(!animated){enabled=false;return;}
            bool running=false,dirty=false;
            for(int i=0;i<Cells;i++)
            {
                float prior=motion[i];
                if(prior<=0)continue;
                float age=prior+Time.deltaTime;
                motion[i]=age>=1.55f?0:age;
                running|=motion[i]>0;
                if(prior>=.21f&&age<1.04f)continue;
                dirty=true;
                float amount=Min(Clamp01(age/.21f),Clamp01((1.55f-age)/.51f));
                var h=hinges[i];
                var turn=Quaternion.AngleAxis(h.angle*SmoothStep(0,1,amount),h.axis);
                for(int j=h.start;j<h.end;j++)
                {
                    positions[j]=h.pivot+turn*(closed[j]-h.pivot);
                    normal[j]=turn*closedNormals[j];
                }
            }
            if(dirty)
            {
                animated.vertices=positions;
                animated.normals=normal;
                animated.RecalculateBounds();
            }
            enabled=running;
        }
        void OnDestroy(){if(animated)Destroy(animated);}

        // Color and wear map with a separate UV tile for each hatch. The paint,
        // inspection marks and safety stencils are in the map rather than decals.
        static Texture2D Stencils()
        {
            var image=new Texture2D(1024,1024,TextureFormat.RGBA32,true)
                {name="AC-91 magazine / 01-64",wrapMode=TextureWrapMode.Clamp,anisoLevel=4};
            var px=new Color32[1024*1024];
            var swatch=new[]{0x080B0E,0x151A1D,0x22282C,0x3B4349,0x505B61,0x6E787D,0x7A8387};
            Color32 ColorAt(int rgb)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            for(int y=0;y<68;y++)for(int x=0;x<1024;x++)
                px[y*1024+x]=ColorAt(swatch[Min(x/64,swatch.Length-1)]);

            string[] digits={"75557","26227","71747","71717","55711","74717","74757","71111","75757","75717"};
            var random=new System.Random(91);
            for(int n=0;n<Cells;n++)
            {
                int offset=64+128*(n%8)+1024*(126+116*(n/8));
                void Rect(int x,int y,int w,int h,int color)
                {
                    Color32 c=ColorAt(color);
                    for(int j=y;j<y+h;j++)for(int i=x;i<x+w;i++)px[offset+1024*j+i]=c;
                }
                int variation=random.Next(-4,5);
                for(int y=-58;y<58;y++)
                {
                    int streak=random.Next(-1,2);
                    for(int x=-64;x<64;x++)
                    {
                        int edge=Max(Abs(x),Abs(y));
                        int gray=113+variation+random.Next(-4,5)+streak-Clamp(edge-40,0,9)*4;
                        gray-=RoundToInt(9*PerlinNoise(.078f*x+n,.075f*y));
                        px[offset+1024*y+x]=new Color32((byte)gray,(byte)(gray+5),(byte)(gray+8),255);
                    }
                }
                int dark=0x394147;
                for(int i=0;i<2;i++)
                {
                    var digit=digits[i==0?(n+1)/10:(n+1)%10];
                    for(int row=0;row<5;row++)for(int b=0;b<3;b++)
                        if(((digit[row]-'0')&(4>>b))!=0)Rect(-14+i*16+4*b,9-4*row,4,4,dark);
                }
                foreach(int dir in new[]{-1,1})
                {
                    Rect(-29,dir*37,59,1,0x58636D);
                    Rect(-29,dir*37-1,59,1,0xA9B2B4);
                    Rect(37*dir,-28,1,56,0x58636D);
                    foreach(int edge in new[]{-1,1})
                    {
                        int x=dir*36,y=edge*36;
                        Rect(x-2,y-2,5,5,0x5C686F);
                        Rect(x-1,y-1,3,3,0xACB2B4);
                        Rect(x-1,y,3,1,dark);
                    }
                }
                Rect(-19,-29,38,7,dark);
                for(int y=0;y<7;y++)for(int x=0;x<38;x++)
                    if((x+y)%11<5)Rect(x-19,y-29,1,1,0xC19E5A);
                for(int i=0;i<4;i++)Rect(-10+5*i,27,3,4,0x4C565C);
                Rect(-17,20,34,2,0x626D76);
                Rect(-24,-15,48,1,0x6B737C);
            }
            image.SetPixels32(px);image.Apply(true,true);
            return image;
        }

        // Preserve the original material, normals, UVs and tangent basis at the
        // four cut edges. The convex damage volumes are separate and unchanged.
        sealed class Skin
        {
            internal readonly Assets.Shape shape;
            readonly int slot;
            readonly List<Vector3> pos,norm;
            readonly List<Vector2> uv;
            readonly List<Vector4> tangents;
            readonly List<int> roof=new List<int>();
            List<int> faces;
            internal Skin(Assets.Shape crown)
            {
                shape=crown;
                var mesh=shape.regular;
                slot=Array.FindIndex(shape.materials,m=>m.name=="AC-91 Crown");
                faces=new List<int>(mesh.GetTriangles(slot));
                pos=new List<Vector3>(mesh.vertices);
                norm=new List<Vector3>(mesh.normals);
                uv=new List<Vector2>(mesh.uv);
                tangents=new List<Vector4>(mesh.tangents);
                for(int i=0;i<faces.Count;i+=3)
                {
                    Vector3 a=pos[faces[i]],b=pos[faces[i+1]],c=pos[faces[i+2]];
                    if(Max(a.z,Max(b.z,c.z))<35||Min(a.z,Min(b.z,c.z))>43)continue;
                    roof.Add(i);
                }
            }

            internal float Top(float x,float z)
            {
                x-=shape.center.x;z-=shape.center.z;
                foreach(int i in roof)
                {
                    Vector3 a=pos[faces[i]],b=pos[faces[i+1]],c=pos[faces[i+2]];
                    float det=(b.z-c.z)*(a.x-c.x)+(c.x-b.x)*(a.z-c.z);
                    if(Abs(det)<1e-8f)continue;
                    float u=((b.z-c.z)*(x-c.x)+(c.x-b.x)*(z-c.z))/det;
                    float v=((c.z-a.z)*(x-c.x)+(a.x-c.x)*(z-c.z))/det;
                    if(u>=-.00001f&&v>=-.00001f&&u+v<=1.00001f)
                        return shape.center.y+a.y*u+b.y*v+c.y*(1-u-v);
                }
                throw new InvalidOperationException("VLS cell outside the AC-91 crown");
            }
            int Split(int a,int b,float t)
            {
                if(t<=0)return a;
                if(t>=1)return b;
                int index=pos.Count;
                pos.Add(Vector3.Lerp(pos[a],pos[b],t));
                norm.Add(Vector3.Lerp(norm[a],norm[b],t).normalized);
                uv.Add(Vector2.Lerp(uv[a],uv[b],t));
                tangents.Add(Vector4.Lerp(tangents[a],tangents[b],t));
                return index;
            }
            internal void OpenWells()
            {
                const float half=Pitch*2-.037f,halfZ=RowPitch*2-.037f;
                var polygon=new List<int>(10);
                var inside=new List<int>(10);
                var outside=new List<int>(10);
                foreach(var bank in banks)
                {
                    var trimmed=new List<int>(faces.Count+1200);
                    var center=new Vector3(bank.x,0,bank.y)-shape.center;
                    for(int i=0;i<faces.Count;i+=3)
                    {
                        int a=faces[i],b=faces[i+1],c=faces[i+2];
                        var p=pos[a]-center;var q=pos[b]-center;var r=pos[c]-center;
                        if(Max(p.z,Max(q.z,r.z))<=-halfZ||Min(p.z,Min(q.z,r.z))>=halfZ||
                           Max(p.x,Max(q.x,r.x))<=-half||Min(p.x,Min(q.x,r.x))>=half)
                        {
                            trimmed.Add(a);trimmed.Add(b);trimmed.Add(c);
                            continue;
                        }
                        polygon.Clear();polygon.Add(a);polygon.Add(b);polygon.Add(c);
                        // Clip against the rectangle one plane at a time. Emit
                        // the outside polygon immediately, keep clipping the rest.
                        for(int edge=0;edge<4&&polygon.Count>=3;edge++)
                        {
                            int axis=edge<2?0:2;
                            float side=edge%2==0?1:-1;
                            float Distance(int k)=>(axis==0?half:halfZ)-(pos[k][axis]-center[axis])*side;
                            inside.Clear();outside.Clear();
                            int prev=polygon[polygon.Count-1];
                            float d=Distance(prev);
                            foreach(int current in polygon)
                            {
                                float next=Distance(current);
                                if(d*next<0)
                                {
                                    int idx=Split(prev,current,d/(d-next));
                                    inside.Add(idx);outside.Add(idx);
                                }
                                if(next>=0)inside.Add(current);
                                if(next<=0)outside.Add(current);
                                prev=current;d=next;
                            }
                            for(int k=2;k<outside.Count;k++)
                            {
                                trimmed.Add(outside[0]);trimmed.Add(outside[k-1]);trimmed.Add(outside[k]);
                            }
                            var tmp=polygon;polygon=inside;inside=tmp;
                        }
                    }
                    faces=trimmed;
                }
                var mesh=shape.regular;
                mesh.SetVertices(pos);mesh.SetNormals(norm);mesh.SetUVs(0,uv);mesh.SetTangents(tangents);
                mesh.SetTriangles(faces,slot);mesh.RecalculateBounds();
            }
        }
    }
}
