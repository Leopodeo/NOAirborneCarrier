using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Each bank contains four separate indexed magazines. The frame conforms
    // to the crown, but all five chambers on a given wheel share a rigid,
    // horizontal thrust bearing. Their hardpoints and lids use the same pivot.
    public sealed class VlsArt:MonoBehaviour
    {
        const float Pitch=1.55f,RowPitch=1.47f;
        const int Cells=4*VlsDrum.PerBank,Drums=16;
        const float Arc=VlsDrum.Step;
        const int AtlasHeight=1280;
        static Vector2 Tile(float x,float y)=>new Vector2(x/1024f,y/AtlasHeight);
        static readonly Vector3[] muzzles=new Vector3[Cells],pivots=new Vector3[Drums];
        static readonly Hinge[] hinges=new Hinge[Cells];
        // The four cutouts avoid the printed shoulder vents and service covers.
        static readonly Vector2[] banks={new Vector2(-10.74f,37.97f),new Vector2(-17.16f,38.85f),
                                         new Vector2(10.74f,37.97f),new Vector2(17.16f,38.85f)};
        static Skin skin;
        static bool mapped;
        [SerializeField] MeshFilter[] drums;
        Active[] active;

        // Chamber zero is always the forward starboard port of each magazine.
        // Another +72 degrees around Y advances the next loaded chamber there.
        internal static Vector3 Cell(int bank,int slot)
        {
            if(!mapped)
            {
                skin=new Skin(Assets.Shapes.First(s=>s.part=="KEEL"&&s.group=="01"));
                for(int d=0;d<Drums;d++)
                {
                    var c=banks[d/4];
                    float x=c.x+Sign(c.x)*(d%2==0?-Pitch:Pitch);
                    float z=c.y+(d%4<2?RowPitch:-RowPitch);
                    var hub=new Vector3(x,skin.Top(x,z)+.16f,z);
                    pivots[d]=hub;
                    for(int i=0;i<VlsDrum.Chambers;i++)
                        muzzles[d/4*VlsDrum.PerBank+d%4+4*i]=hub+Radial(45-i*Arc)*.837f;
                }
                mapped=true;
            }
            return muzzles[bank*VlsDrum.PerBank+slot];
        }
        internal static Vector3 Pivot(int bank,int drum)
        {
            if(!mapped)Cell(0,0);
            return pivots[bank*4+drum];
        }
        internal static Vector3 Muzzle(int bank,int slot)=>Cell(bank,slot%4);

        internal static void Build(AeroPart keel)
        {
            Cell(0,0);
            if(Assets.NoGraphics||skin==null){skin=null;return;}
            var metal=new Material(Assets.LitShader){name="AC-91 / magazine topcoat"};
            metal.SetTexture("_BaseMap",Stencils());
            metal.SetFloat("_Metallic",.16f);
            metal.SetFloat("_Smoothness",.30f);
            var controller=keel.gameObject.AddComponent<VlsArt>();
            controller.enabled=false;
            controller.drums=new MeshFilter[Drums];
            var frame=new Geometry();
            for(int d=0;d<Drums;d++)
            {
                var rotor=new Geometry();
                var hub=pivots[d];
                Bearing(frame,rotor,hub);
                for(int i=0;i<VlsDrum.Chambers;i++)Chamber(d/4*VlsDrum.PerBank+d%4+4*i,rotor,hub);
                controller.drums[d]=rotor.Mount(keel,"VLS / revolver "+(d+1).ToString("00"),metal,hub);
            }
            frame.Mount(keel,"VLS / cofferdams",metal,Vector3.zero);
            skin.OpenWells();
            skin=null;
        }

        struct Hinge
        {
            internal int start,end,tab;
            internal Vector3 pivot,axis;
        }

        static Vector3 Radial(float degrees)=>new Vector3(Sin(degrees*Deg2Rad),0,Cos(degrees*Deg2Rad));

        // Annular thrust race, fixed index chevron, castellated rim and a
        // witness stripe machined into the rotating hub. The chamfered plinth
        // bridges the curved skin and the level magazine without opening gaps.
        static void Bearing(Geometry frame,Geometry rotor,Vector3 hub)
        {
            const int count=48;
            Vector3[] Ring(float r,float y)
            {
                var points=new Vector3[count];
                for(int i=0;i<count;i++)points[i]=hub+Radial(i*360f/count)*r+Vector3.up*y;
                return points;
            }
            var flange=new Vector3[count];
            for(int i=0;i<count;i++)
            {
                int side=(i+6)/12%4;
                float f=(((i+6)%12)/6f-1);
                Vector3 p=hub+new Vector3(Pitch*(side==0?f:side==1?1:side==2?-f:-1),0,
                    RowPitch*(side==0?1:side==1?-f:side==2?-1:f));
                p.y=skin.Top(p.x,p.z)+.058f;
                flange[i]=p;
            }
            var band=Ring(1.445f,-.044f);
            // Smooth only the swept fairing between the rectangular deck
            // panel and the level bearing. Flat-shaded triangles here used to
            // produce alternating bright and black wedges on the steep side.
            var seam=new Vector3[count];
            for(int i=0;i<count;i++)seam[i]=Vector3.Lerp(flange[i],band[i],.045f);
            frame.Join(flange,seam,2);
            frame.Fairing(seam,band,4);
            frame.Join(band,Ring(1.415f,-.006f),6);
            frame.Join(Ring(1.415f,-.006f),Ring(1.379f,-.006f),3);
            frame.Join(Ring(1.379f,-.006f),Ring(1.365f,-.064f),1);
            frame.Join(Ring(1.365f,-.064f),Ring(1.300f,-.065f),0);
            var axis=Radial(45);
            var tangent=Radial(135);
            Vector3 mark=hub+axis*1.435f;
            frame.Tri(mark+tangent*.125f+Vector3.up*.034f,mark-axis*.07f+Vector3.up*.034f,
                mark-tangent*.125f+Vector3.up*.034f,7);

            rotor.Join(Ring(1.324f,-.072f),Ring(1.352f,-.024f),2);
            rotor.Join(Ring(1.352f,-.024f),Ring(1.330f,-.016f),5);
            // An asymmetric sector and pointer make the turn legible
            // from the chase view even when identification numbers are tiny.
            for(int i=0;i<count;i++)
            {
                var u=Radial(i*7.5f);var v=Radial((i+1)*7.5f);
                var p=hub-Vector3.up*.014f;
                rotor.Quad(p+u*1.351f,p+v*1.351f,p+v*1.311f,p+u*1.311f,
                    i>=3&&i<=8?7:i%3==0?2:6);
            }
            rotor.Join(Ring(.222f,-.015f),Ring(.204f,.032f),2);
            rotor.Join(Ring(.204f,.032f),Ring(.169f,.032f),5);
            rotor.Join(Ring(.169f,.032f),Ring(.145f,.061f),3);
            rotor.Cap(Ring(.145f,.061f),hub+Vector3.up*.061f,2);
            rotor.Tri(hub+axis*.139f+Vector3.up*.064f,
                hub+tangent*.097f-axis*.089f+Vector3.up*.064f,
                hub-tangent*.097f-axis*.089f+Vector3.up*.064f,7);
            for(int i=0;i<8;i++)
            {
                var c=hub+Radial(i*45f)*.187f+Vector3.up*.034f;
                var hex=new Vector3[6];
                for(int k=0;k<6;k++)hex[k]=c+Radial(k*60f)*.016f;
                rotor.Cap(hex,c+Vector3.up*.009f,2);
            }
        }

        // Construct a complete sector from a circular canister out to the
        // rotor circumference. The two radial boundaries meet their neighbours.
        static void Chamber(int n,Geometry rotor,Vector3 hub)
        {
            var center=muzzles[n];
            var axis=(center-hub).normalized;
            var tangent=Vector3.Cross(Vector3.up,axis);
            const int steps=12,count=steps*3;
            var sector=new Vector3[count];
            float heading=45-Arc*.5f-(n%VlsDrum.PerBank/4)*Arc;
            for(int i=0;i<steps;i++)
            {
                float t=i/(float)steps;
                sector[i]=Radial(heading+Arc*t)*1.330f;
                sector[i+steps]=Radial(heading+Arc)*(1.330f*(1-t));
                sector[i+2*steps]=Radial(heading)*(1.330f*t);
            }
            for(int i=0;i<count;i++)sector[i]+=hub-Vector3.up*.024f;
            Vector3[] Ring(float r,float y)
            {
                var points=new Vector3[count];
                for(int i=0;i<count;i++)
                {
                    var dir=sector[i]-center;dir.y=0;
                    points[i]=center+dir.normalized*r+Vector3.up*y;
                }
                return points;
            }
            // The broadest stowed fins extend .453 m from the rail. Leave
            // clearance even at the midpoint of the widest polygon chord.
            const float bore=.462f;
            rotor.Join(sector,Ring(.476f,-.024f),4);
            rotor.Join(Ring(.476f,-.024f),Ring(.472f,-.009f),6);
            rotor.Join(Ring(.472f,-.009f),Ring(.469f,-.009f),2);
            rotor.Join(Ring(.469f,-.009f),Ring(.464f,-.085f),1);
            rotor.Join(Ring(.464f,-.085f),Ring(bore,-.16f),3);
            rotor.Join(Ring(bore,-.16f),Ring(bore,-5.95f),1);
            rotor.Cap(Ring(bore,-5.95f),center-Vector3.up*5.95f,0);

            int start=rotor.vertices.Count;
            var bot=Ring(.466f,-.030f);
            var edge=Ring(.466f,-.014f);
            var top=Ring(.452f,0);
            rotor.Join(bot,edge,2);
            rotor.Join(edge,top,5);
            rotor.Cap(top,center,0,n);
            Array.Reverse(bot);
            rotor.Cap(bot,center-Vector3.up*.030f,3);
            var pivot=center+axis*.477f-Vector3.up*.020f;
            var hinge=new Hinge{start=start,end=rotor.vertices.Count,pivot=pivot-hub,axis=tangent};
            foreach(float offset in new[]{-.058f,.058f})
            {
                var p=pivot+tangent*(offset-.046f);
                var q=pivot+tangent*(offset+.046f);
                Vector3 V(int i)=>.017f*(Cos(PI*i/4)*Vector3.up+Sin(PI*i/4)*axis);
                for(int i=0;i<8;i++)
                {
                    Vector3 u=V(i),v=V(i+1);
                    rotor.Quad(p+u,p+v,q+v,q+u,3);
                    rotor.Tri(q,q+u,q+v,5);
                    rotor.Tri(p,p+v,p+u,5);
                }
            }
            // One mechanical status flag per canister. It follows the chamber
            // through indexing and clears independently during partial rearm.
            hinge.tab=rotor.vertices.Count;
            var mark=hub+Radial(heading+3.7f)*1.10f-Vector3.up*.02f;
            var across=Radial(heading+93.7f)*.032f;
            var along=Radial(heading+3.7f)*.110f;
            rotor.Quad(mark+along-across,mark+along+across,mark-along+across,mark-along-across,8);
            hinges[n]=hinge;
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
                    if(stencil<0)uv.Add(Tile(32+tint*64,32));
                    else
                    {
                        Vector3 d=Quaternion.AngleAxis(Arc*(stencil%VlsDrum.PerBank/4),Vector3.up)*(p-muzzles[stencil]);
                        uv.Add(Tile(64+128*(stencil%8)+d.x*108,126+116*(stencil/8)+d.z*108));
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
                for(int i=0;i<rim.Length;i++)Tri(center,rim[i],rim[(i+1)%rim.Length],tint,stencil);
            }
            internal void Fairing(Vector3[] outside,Vector3[] inside,int tint)
            {
                int count=outside.Length;
                // Calculate a common tangent on each rim. Keep the four
                // rectangular corners crisp and the round bearing continuous.
                Vector3 Normal(int i,bool inner)
                {
                    int prev=(i+count-1)%count,next=(i+1)%count;
                    var tangent=inner?inside[next]-inside[prev]:outside[next]-outside[prev];
                    return Vector3.Cross(tangent,inside[i]-outside[i]).normalized;
                }
                for(int i=0;i<count;i++)
                {
                    int j=(i+1)%count,start=vertices.Count;
                    Quad(outside[i],outside[j],inside[j],inside[i],tint);
                    normals[start]=normals[start+3]=Normal(i,false);
                    normals[start+1]=Normal(j,false);
                    normals[start+2]=normals[start+4]=Normal(j,true);
                    normals[start+5]=Normal(i,true);
                }
            }
            internal void Join(Vector3[] outside,Vector3[] inside,int tint)
            {
                for(int i=0;i<outside.Length;i++)
                {
                    int j=(i+1)%outside.Length;
                    Quad(outside[i],outside[j],inside[j],inside[i],tint);
                }
            }
            internal MeshFilter Mount(AeroPart parent,string label,Material surface,Vector3 pivot)
            {
                var node=Native.Point(parent.transform,label,pivot);
                node.rotation=Quaternion.identity;
                var filter=node.gameObject.AddComponent<MeshFilter>();
                var mesh=new Mesh{name=label};
                if(vertices.Count>65535)mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
                for(int i=0;i<vertices.Count;i++)vertices[i]-=pivot;
                mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
                filter.sharedMesh=mesh;
                node.gameObject.AddComponent<MeshRenderer>().sharedMaterial=surface;
                return filter;
            }
        }

        // Wheel indexing comes from the same clock that rotates the launch rails.
        // Clones share their 16 rigid meshes until a firing lid needs to move.
        // Only that drum then gets an instance, retained through subsequent shots.
        sealed class Active
        {
            readonly int first;
            internal readonly Mesh mesh;
            readonly Vector3[] atRest,baseNormals,vertices,normals;
            readonly Vector2[] uv;
            readonly float[] openedAt=Enumerable.Repeat(-1f,VlsDrum.Chambers).ToArray();
            readonly bool[] spent=new bool[VlsDrum.Chambers];

            internal Active(int d,MeshFilter target)
            {
                first=d/4*VlsDrum.PerBank+d%4;
                mesh=Instantiate(target.sharedMesh);
                mesh.MarkDynamic();target.sharedMesh=mesh;
                atRest=mesh.vertices;baseNormals=mesh.normals;
                vertices=(Vector3[])atRest.Clone();normals=(Vector3[])baseNormals.Clone();
                uv=mesh.uv;
            }
            internal void Open(int chamber)=>openedAt[chamber]=Time.time;
            void Lid(int i,float amount)
            {
                var h=hinges[first+4*i];
                var q=Quaternion.AngleAxis(94*amount,h.axis);
                for(int j=h.start;j<h.end;j++)
                {
                    vertices[j]=h.pivot+q*(atRest[j]-h.pivot);
                    normals[j]=q*baseNormals[j];
                }
            }
            void Flag(int i,bool empty)
            {
                if(spent[i]==empty)return;
                spent[i]=empty;
                var h=hinges[first+4*i];
                var sample=Tile(32+(empty?9:8)*64,32);
                for(int k=h.tab;k<h.tab+6;k++)uv[k]=sample;
                mesh.uv=uv;
            }
            void Apply()
            {
                mesh.vertices=vertices;
                mesh.normals=normals;
                mesh.RecalculateBounds();
            }
            internal void Reset(int i,bool empty)
            {
                if(openedAt[i]>=0){openedAt[i]=-1;Lid(i,0);Apply();}
                Flag(i,empty);
            }
            internal bool Step()
            {
                bool moving=false,dirty=false;
                for(int i=0;i<VlsDrum.Chambers;i++)
                {
                    if(openedAt[i]<0)continue;
                    float age=Time.time-openedAt[i];
                    if(age>=VlsDrum.OpenTime)Flag(i,true);
                    if(age>=VlsDrum.LidClosed)openedAt[i]=-1;
                    else moving=true;
                    float t=Min(Clamp01(age/(VlsDrum.OpenTime-.04f)),Clamp01((VlsDrum.LidClosed-age)/.31f));
                    Lid(i,SmoothStep(0,1,t));
                    dirty=true;
                }
                if(dirty)Apply();
                return moving;
            }
        }

        static Active Find(Aircraft a,int bank,int slot,bool create,out VlsArt unit)
        {
            unit=null;
            if(!a||(uint)bank>=4||(uint)slot>=VlsDrum.PerBank||!a.TryGetComponent(out unit))return null;
            int d=bank*4+slot%4;
            if(!unit.drums[d])return null;
            if(!create)return unit.active?[d];
            if(unit.active==null)unit.active=new Active[Drums];
            return unit.active[d]??(unit.active[d]=new Active(d,unit.drums[d]));
        }
        internal static void Rotate(Aircraft a,int bank,int drum,float angle,float drop)
        {
            if(!a||(uint)bank>=4||(uint)drum>=4||!a.TryGetComponent<VlsArt>(out var unit))return;
            var filter=unit.drums[bank*4+drum];
            if(filter)filter.transform.SetLocalPositionAndRotation(Pivot(bank,drum)-Vector3.up*drop,
                Quaternion.AngleAxis(angle,Vector3.up));
        }
        internal static void Release(Aircraft a,int bank,int slot)
        {
            var wheel=Find(a,bank,slot,true,out var unit);
            if(wheel==null)return;
            wheel.Open(slot/4);
            unit.enabled=true;
        }
        internal static void Restow(Aircraft a,int bank,int slot)
            =>Find(a,bank,slot,false,out _)?.Reset(slot/4,false);
        internal static void Spent(Aircraft a,int bank,int slot)
            =>Find(a,bank,slot,true,out _)?.Reset(slot/4,true);

        void LateUpdate()
        {
            bool running=false;
            if(active!=null)foreach(var rotor in active)if(rotor!=null)running|=rotor.Step();
            enabled=running;
        }
        void OnDestroy()
        {
            if(active!=null)foreach(var rotor in active)
                if(rotor!=null&&rotor.mesh)Destroy(rotor.mesh);
        }

        // Color and wear map with a separate UV tile for each hatch. The paint,
        // inspection marks and safety stencils are in the map rather than decals.
        static Texture2D Stencils()
        {
            var image=new Texture2D(1024,AtlasHeight,TextureFormat.RGBA32,true)
                {name="AC-91 magazine / 01-80",wrapMode=TextureWrapMode.Clamp,anisoLevel=4};
            var px=new Color32[1024*AtlasHeight];
            var swatch=new[]{0x080B0E,0x151A1D,0x22282C,0x3B4349,0x505B61,0x6E787D,0x7A8387,0xC89C43,0x94A486,0xAB452D};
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
                        int edge=RoundToInt(Sqrt(x*x+y*y));
                        int gray=113+variation+random.Next(-4,5)+streak-Clamp(edge-40,0,9)*4;
                        gray-=RoundToInt(9*PerlinNoise(.078f*x+n,.075f*y));
                        px[offset+1024*y+x]=new Color32((byte)gray,(byte)(gray+5),(byte)(gray+8),255);
                    }
                }
                int dark=0x283039;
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
                        int x=dir*29,y=edge*29;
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
                    if(Max(a.z,Max(b.z,c.z))<34||Min(a.z,Min(b.z,c.z))>43)continue;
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
                throw new InvalidOperationException($"VLS cell outside the AC-91 crown at {x}, {z}");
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
