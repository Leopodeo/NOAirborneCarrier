using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // One installation on the centre spine. The two lower bays begin at |x|=5.3.
    // The panels here are made from the carrier's original upper skin triangles.
    public sealed partial class SupplyLiftArt : MonoBehaviour
    {
        const float HalfX=4.02f, Aft=6.32f, Bow=8.52f, Throat=2.36f, Receiver=18.40f;
        internal const float Lower=5.75f, Upper=9.55f;
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;

        [SerializeField] Transform forward,aft,well,table,stems,pallet;
        [SerializeField] MeshRenderer indicators,workLights;
        MaterialPropertyBlock block;
        int previous=-1;
        float lastDoor=-1,lastHigh=-1;
        internal Transform Table=>table;
        internal bool Carrying=>(pallet&&pallet.gameObject.activeSelf)||(parcel&&parcel.gameObject.activeSelf);

        internal static void Build(AeroPart keel)
        {
            if(Assets.NoGraphics||!keel||keel.GetComponent<SupplyLiftArt>())return;
            var body=Assets.Shapes.FirstOrDefault(s=>s.part=="KEEL"&&s.group=="01"&&!s.hull);
            if(body==null||!body.regular||!body.regular.isReadable)return;
            int slot=Array.FindIndex(body.materials,m=>m&&m.name=="AC-91 Crown");
            if(slot<0)return;
            var roof=new Crown(body,slot);
            var paint=new Finish(body.materials[slot]);
            var rim=new Part();
            var recess=new Part();
            var windows=new Part();
            var light=new Part();
            var lids=new[]{new Part(),new Part(),new Part(),new Part()};
            roof.Cut(lids);
            Frame(roof,rim,windows);
            Chamber(roof,recess,light);
            for(int i=0;i<2;i++)Shutter(roof,lids[i],i==0?-1:1);
            var plate=new Part();
            var rods=new Part();
            var stores=new Part();
            Platform(plate,rods);
            Freight(stores);

            // Template creation is the only point that edits the readable crown.
            // Every aircraft instance shares the result, with its own transforms.
            var art=keel.gameObject.AddComponent<SupplyLiftArt>();
            var mount=Node(keel.transform,"Supply lift / receiving station");
            art.FitReceiver(roof,mount,rim,windows,lids,paint);
            rim.Fit(mount,"Pressure frame",paint);
            art.indicators=windows.Fit(mount,"Approach signals",paint);
            art.aft=lids[0].Fit(mount,"Aft shutter",paint).transform;
            art.forward=lids[1].Fit(mount,"Forward shutter",paint).transform;
            art.well=recess.Fit(mount,"Lift well",paint).transform;
            art.workLights=light.Fit(art.well,"Work strips",paint);
            art.stems=rods.Fit(art.well,"Hydraulic columns",paint).transform;
            art.table=plate.Fit(art.well,"Receiving table",paint).transform;
            art.pallet=stores.Fit(art.table,"Secured supplies",paint).transform;
            art.FitRestraints(paint);
            art.Pose(0,0,0);
            roof.Commit();
        }

        static Transform Node(Transform parent,string label)
        {
            var obj=new GameObject(label){layer=parent.gameObject.layer};
            obj.transform.SetParent(parent,false);
            return obj.transform;
        }

        // Game logic supplies the progress and acceptance state. No independent
        // animation clock, local inventory, scene lights, collision or physics.
        internal void Pose(float doors,float raised,int signal,bool cargo=false)
        {
            if(!table)return;
            float clear=Clamp01(doors);
            float high=clear>.999f?Clamp01(raised):0;
            if(lastDoor!=clear||lastHigh!=high)
            {
                lastDoor=clear;lastHigh=high;
                float unlock=Clamp01(clear/.14f);
                float slide=Clamp01((clear-.14f)/.86f);
                // Open both leaves into the bow pocket. The aft leaf travels on
                // a lower set of rails, leaving the store chute unobstructed.
                forward.localPosition=Z*((Bow+.08f)*slide)+Y*(.16f*slide-.20f*unlock);
                aft.localPosition=Z*((Bow+Aft+.08f)*slide)-Y*(.53f*unlock);
                table.localPosition=Y*Lerp(Lower,Upper,high);
                stems.localPosition=Y*5.31f;
                stems.localScale=new Vector3(1,.21f+(Upper-Lower)*high,1);
                bool open=clear>.0001f;
                if(well.gameObject.activeSelf!=open)well.gameObject.SetActive(open);
                if(high<.999f&&docked)Landing(0,0,false,false);
            }
            if(pallet.gameObject.activeSelf!=cargo)pallet.gameObject.SetActive(cargo);
            if(previous==signal)return;
            previous=signal;
            if(block==null)block=new MaterialPropertyBlock();
            block.SetColor("_EmissionColor",signal==1?new Color(3.2f,.031f,.009f):
                signal==2?new Color(3.25f,1.12f,.034f):signal==3?new Color(.095f,2.52f,.47f):Color.black);
            indicators.SetPropertyBlock(block);
            block.SetColor("_EmissionColor",signal==0?Color.black:new Color(2.06f,2.45f,2.70f));
            workLights.SetPropertyBlock(block);
        }

        // Split a convex polygon by a vertical plane, collecting both halves.
        // Clipped corners retain interpolated service UVs and tangent handedness.
        sealed class Crown
        {
            readonly Mesh mesh;
            readonly int slot;
            readonly Vector3 center;
            readonly List<Vector3> pos,norm;
            readonly List<Vector2> uv;
            readonly List<Vector4> tangents;
            readonly int[] input;
            readonly List<int> output,near=new List<int>();
            internal Crown(Assets.Shape skin,int material)
            {
                mesh=skin.regular;slot=material;center=skin.center;
                input=mesh.GetTriangles(slot);
                pos=new List<Vector3>(mesh.vertices);
                norm=new List<Vector3>(mesh.normals);
                uv=new List<Vector2>(mesh.uv);
                tangents=new List<Vector4>(mesh.tangents);
                output=new List<int>(input.Length+800);
                for(int i=0;i<input.Length;i+=3)
                {
                    var a=Point(input[i]);var b=Point(input[i+1]);var c=Point(input[i+2]);
                    if(Max(a.x,Max(b.x,c.x))< -4.7f||Min(a.x,Min(b.x,c.x))>4.7f||
                       Max(a.z,Max(b.z,c.z))< -Receiver-.6f||Min(a.z,Min(b.z,c.z))>Bow+.6f||
                       Min(a.y,Min(b.y,c.y))<5.5f)continue;
                    near.Add(i);
                }
            }
            Vector3 Point(int i)=>pos[i]+center;
            internal float Top(float x,float z)
            {
                foreach(int i in near)
                {
                    var a=Point(input[i]);var b=Point(input[i+1])-a;var c=Point(input[i+2])-a;
                    float det=b.x*c.z-b.z*c.x;
                    if(Abs(det)<1e-8f)continue;
                    float u=((x-a.x)*c.z-(z-a.z)*c.x)/det;
                    float v=((z-a.z)*b.x-(x-a.x)*b.z)/det;
                    if(u>=-.00001f&&v>=-.00001f&&u+v<=1.00001f)return a.y+u*b.y+v*c.y;
                }
                throw new InvalidOperationException("AC-91 missing upper lift surface at "+x+", "+z);
            }
            int Intersect(int i,int j,float f)
            {
                int n=pos.Count;
                pos.Add(Vector3.Lerp(pos[i],pos[j],f));
                norm.Add(Vector3.Lerp(norm[i],norm[j],f).normalized);
                uv.Add(Vector2.Lerp(uv[i],uv[j],f));
                tangents.Add(Vector4.Lerp(tangents[i],tangents[j],f));
                return n;
            }
            void Divide(List<int> polygon,List<int> within,List<int> beyond,int axis,float side,float bound)
            {
                within.Clear();beyond.Clear();
                int a=polygon[polygon.Count-1];
                float da=bound-side*Point(a)[axis];
                foreach(int b in polygon)
                {
                    float db=bound-side*Point(b)[axis];
                    if(da*db<0)
                    {
                        int n=Intersect(a,b,da/(da-db));
                        within.Add(n);beyond.Add(n);
                    }
                    if(db>=0)within.Add(b);
                    if(db<=0)beyond.Add(b);
                    a=b;da=db;
                }
            }
            void Emit(List<int> p,Part lid)
            {
                for(int i=2;i<p.Count;i++)
                {
                    int a=p[0],b=p[i-1],c=p[i];
                    if(Vector3.Cross(pos[b]-pos[a],pos[c]-pos[a]).sqrMagnitude<1e-15f)continue;
                    if(lid==null)
                    {
                        output.Add(a);output.Add(b);output.Add(c);
                    }
                    else
                    {
                        void Keep(int k)=>lid.Skin(Point(k),norm[k],uv[k],tangents[k]);
                        Keep(a);Keep(b);Keep(c);
                    }
                }
            }
            internal void Cut(Part[] lids)
            {
                var polygon=new List<int>(10);
                var within=new List<int>(10);
                var beyond=new List<int>(10);
                var south=new List<int>(10);
                int local=0;
                for(int i=0;i<input.Length;i+=3)
                {
                    int a=input[i],b=input[i+1],c=input[i+2];
                    if(local==near.Count||i!=near[local])
                    {
                        output.Add(a);output.Add(b);output.Add(c);continue;
                    }
                    local++;
                    var p=Point(a);var q=Point(b);var r=Point(c);
                    if(Min(p.x,Min(q.x,r.x))>=HalfX||Max(p.x,Max(q.x,r.x))<=-HalfX||
                       Min(p.z,Min(q.z,r.z))>=Bow||Max(p.z,Max(q.z,r.z))<=-Receiver)
                    {
                        output.Add(a);output.Add(b);output.Add(c);continue;
                    }
                    polygon.Clear();polygon.Add(a);polygon.Add(b);polygon.Add(c);
                    for(int k=0;k<4&&polygon.Count>=3;k++)
                    {
                        Divide(polygon,within,beyond,k<2?0:2,k%2==0?1:-1,k<2?HalfX:k==2?Bow:Receiver);
                        Emit(beyond,null);
                        var swap=polygon;polygon=within;within=swap;
                    }
                    if(polygon.Count<3)continue;
                    // A narrower opening aft of the flight platform receives
                    // freight through independent laterally retracting covers.
                    Divide(polygon,within,beyond,2,1,-Aft);
                    if(beyond.Count>=3)
                    {
                        Divide(beyond,south,polygon,2,1,0);
                        Emit(south,lids[0]);Emit(polygon,lids[1]);
                    }
                    if(within.Count<3)continue;
                    Divide(within,polygon,beyond,0,1,Throat);
                    Emit(beyond,null);
                    if(polygon.Count<3)continue;
                    Divide(polygon,within,beyond,0,-1,Throat);
                    Emit(beyond,null);
                    if(within.Count<3)continue;
                    Divide(within,polygon,beyond,0,1,0);
                    Emit(polygon,lids[2]);Emit(beyond,lids[3]);
                }
            }
            internal void Commit()
            {
                mesh.SetVertices(pos);mesh.SetNormals(norm);mesh.SetUVs(0,uv);mesh.SetTangents(tangents);
                mesh.SetTriangles(output,slot);mesh.RecalculateBounds();
            }
        }

        const int N=1024,Coat=0,Steel=1,Original=2,Lens=3;
        readonly struct Tile
        {
            readonly int left,top,w,h;
            internal Tile(int x,int y,int width,int height){left=x;top=y;w=width;h=height;}
            internal Vector2 UV(float u,float v)=>new Vector2((left+3+u*(w-6))/N,1-(top+3+v*(h-6))/N);
        }
        static Tile Chip(int i)=>new Tile(624+48*(i%8),48*(i/8),48,48);
        static readonly Tile seal=Chip(0),shadow=Chip(1),slate=Chip(2),rail=Chip(3),silver=Chip(4),
            white=Chip(5),bronze=Chip(6),amber=Chip(7),rubber=Chip(8),edge=Chip(9),olive=Chip(10),
            trim=Chip(11),strap=Chip(12),strapLock=Chip(13),chassis=Chip(14),caseEdge=Chip(15),
            deck=new Tile(0,0,608,1000),panel=new Tile(624,112,384,200),band=new Tile(624,320,384,64),
            keep=new Tile(624,392,384,60),hatch=new Tile(624,460,384,68),grille=new Tile(624,536,384,88),
            crate=new Tile(624,632,384,176),label=new Tile(624,816,384,80),track=new Tile(624,904,384,104);

        sealed class Part
        {
            readonly List<Vector3> pos=new List<Vector3>(),norm=new List<Vector3>();
            readonly List<Vector2> uv=new List<Vector2>();
            readonly List<Vector4> tangents=new List<Vector4>();
            readonly List<int>[] index={new List<int>(),new List<int>(),new List<int>(),new List<int>()};

            void Vertex(Vector3 p,Vector3 n,Vector2 tex,Vector4 tangent)
            {
                pos.Add(p);norm.Add(n);uv.Add(tex);tangents.Add(tangent);
            }
            internal void Skin(Vector3 p,Vector3 n,Vector2 tex,Vector4 tangent)
            {
                index[Original].Add(pos.Count);
                Vertex(p,n,tex,tangent);
            }
            internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Tile t,int group=Coat,
                               float u0=0,float v0=0,float u1=1,float v1=1)
            {
                int k=pos.Count;
                var r=(d-a).normalized;
                var n=Vector3.Cross(b-a,d-a).normalized;
                var tan=new Vector4(r.x,r.y,r.z,-1);
                Vertex(a,n,t.UV(u0,v1),tan);Vertex(b,n,t.UV(u0,v0),tan);
                Vertex(c,n,t.UV(u1,v0),tan);Vertex(d,n,t.UV(u1,v1),tan);
                var list=index[group];
                list.Add(k);list.Add(k+1);list.Add(k+2);
                list.Add(k);list.Add(k+2);list.Add(k+3);
            }
            internal void Face(Vector3 p,Vector3 r,Vector3 up,Tile t,int group=Coat)
            {
                r*=.5f;up*=.5f;
                Quad(p-r-up,p-r+up,p+r+up,p+r-up,t,group);
            }
            internal void Box(float x,float y,float z,float w,float h,float d,Tile t,int group=Coat)
            {
                Vector3 p=new Vector3(x,y,z);
                Face(p-Z*(.5f*d),X*w,Y*h,t,group);
                Face(p+Z*(.5f*d),-X*w,Y*h,t,group);
                Face(p-X*(.5f*w),-Z*d,Y*h,t,group);
                Face(p+X*(.5f*w),Z*d,Y*h,t,group);
                Face(p-Y*(.5f*h),X*w,-Z*d,t,group);
                Face(p+Y*(.5f*h),X*w,Z*d,t,group);
            }
            internal void Tube(Vector3 a,Vector3 b,float radius,Tile t)
            {
                var dir=b-a;
                var u=Vector3.Cross(dir,Abs(dir.y)>.9f*dir.magnitude?Z:Y).normalized;
                var v=Vector3.Cross(u,dir).normalized;
                var p=u*radius;
                for(int i=1;i<=12;i++)
                {
                    float f=i*PI/6;
                    var q=(u*Cos(f)+v*Sin(f))*radius;
                    Quad(a+p,b+p,b+q,a+q,t,Steel);
                    p=q;
                }
            }
            // Clipped corners for the conveyor table and the pallet chassis.
            internal void Slab(float half,float length,float chamfer,float bottom,float top,Tile face,Tile side)
            {
                var r=new[]{new Vector3(-half,0,chamfer-length),new Vector3(-half,0,length-chamfer),
                    new Vector3(chamfer-half,0,length),new Vector3(half-chamfer,0,length),
                    new Vector3(half,0,length-chamfer),new Vector3(half,0,chamfer-length),
                    new Vector3(half-chamfer,0,-length),new Vector3(chamfer-half,0,-length)};
                int k=pos.Count;
                foreach(var pt in r)
                    Vertex(pt+Y*top,Y,face.UV(.5f+pt.x/(2*half),.5f-pt.z/(2*length)),new Vector4(1,0,0,-1));
                for(int j=2;j<8;j++){index[Coat].Add(k);index[Coat].Add(k+j-1);index[Coat].Add(k+j);}
                for(int i=0;i<8;i++)
                {
                    var a=r[i];var b=r[(i+1)%8];
                    Quad(b+Y*bottom,b+Y*top,a+Y*top,a+Y*bottom,side);
                }
                k=pos.Count;
                foreach(var pt in r)
                    Vertex(pt+Y*bottom,-Y,shadow.UV(.5f+pt.x/(2*half),.5f-pt.z/(2*length)),new Vector4(1,0,0,1));
                for(int j=2;j<8;j++){index[Coat].Add(k);index[Coat].Add(k+j);index[Coat].Add(k+j-1);}
            }
            internal void Roof(Crown roof,float x0,float x1,float z0,float z1,float h,Tile t,
                               int nx=1,int nz=1,int group=Coat)
            {
                Vector3 P(float u,float v)
                {
                    float x=Lerp(x0,x1,u),z=Lerp(z1,z0,v);
                    return new Vector3(x,roof.Top(x,z)+h,z);
                }
                for(int i=0;i<nx;i++)for(int j=0;j<nz;j++)
                {
                    float a=(float)i/nx,b=(float)(i+1)/nx,c=(float)j/nz,d=(float)(j+1)/nz;
                    Quad(P(a,d),P(a,c),P(b,c),P(b,d),t,group,a,c,b,d);
                }
            }
            internal MeshRenderer Fit(Transform root,string name,Finish paint)
            {
                var obj=Node(root,name).gameObject;
                var mesh=new Mesh{name="AC-91 supply / "+name};
                mesh.SetVertices(pos);mesh.SetNormals(norm);mesh.SetUVs(0,uv);mesh.SetTangents(tangents);
                var slots=new List<Material>();
                for(int i=0;i<index.Length;i++)if(index[i].Count>0)slots.Add(paint.materials[i]);
                mesh.subMeshCount=slots.Count;
                int k=0;
                foreach(var item in index)if(item.Count>0)mesh.SetTriangles(item,k++,false);
                mesh.RecalculateBounds();mesh.UploadMeshData(true);
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=slots.ToArray();
                if(index[Lens].Count>0)
                {
                    renderer.shadowCastingMode=ShadowCastingMode.Off;
                    renderer.lightProbeUsage=LightProbeUsage.Off;
                }
                return renderer;
            }
        }

        static void Frame(Crown roof,Part rim,Part lights)
        {
            // Fixed seal and low-profile approach lamps outside the moving load.
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*(HalfX+.164f),z=s*((s>0?Bow:Aft)+.137f);
                rim.Roof(roof,x-.162f,x+.162f,-6.59f,Bow+.27f,.015f,seal,2,28);
                rim.Roof(roof,x-.139f,x+.139f,-6.55f,Bow+.23f,.028f,rail,2,28);
                rim.Roof(roof,x-.119f,x+.119f,-6.51f,Bow+.19f,.035f,edge,2,28);
                for(int i=-1;i<=1;i+=2)
                {
                    float lo=i<0?-HalfX:s<0?Throat:0,hi=i<0?(s<0?-Throat:0):HalfX;
                    rim.Roof(roof,lo,hi,z-.136f,z+.136f,.014f,seal,13);
                    rim.Roof(roof,lo,hi,z-.109f,z+.109f,.027f,rail,13);
                    rim.Roof(roof,lo,hi,z-.089f,z+.089f,.036f,edge,13);
                }
                for(int j=-4;j<=6;j++)
                {
                    float at=j*1.354f-.18f;
                    rim.Roof(roof,x-.101f,x+.101f,at-.35f,at+.35f,.047f,shadow,2,2);
                    if(j%2==0)
                        lights.Roof(roof,x-.057f,x+.057f,at-.254f,at+.254f,.06f,white,1,2,Lens);
                    else
                        rim.Roof(roof,x-.074f,x+.074f,at-.305f,at+.305f,.056f,grille,1,2);
                    for(int i=-1;i<=1;i+=2)
                    {
                        float k=at+.47f*i;
                        rim.Roof(roof,x-.055f,x+.055f,k-.044f,k+.044f,.043f,slate);
                        rim.Roof(roof,x-.029f,x+.029f,k-.025f,k+.025f,.05f,silver);
                    }
                }
                for(int i=-1;i<=1;i+=2)
                {
                    float k=i*3.48f;
                    rim.Roof(roof,k-.37f,k+.37f,z-.079f,z+.079f,.046f,shadow,3);
                    lights.Roof(roof,k-.292f,k+.292f,z-.042f,z+.042f,.057f,white,3,1,Lens);
                    if(s<0)continue;
                    for(int j=0;j<5;j++)
                    {
                        float u=i*(.20f+j*.537f);
                        rim.Roof(roof,u-.12f,u+.12f,z-.05f,z+.05f,.046f,j==0?amber:trim,2);
                    }
                }
            }
        }

        static void Shutter(Crown roof,Part leaf,int sign)
        {
            float lo=sign<0?-Aft:0,hi=sign<0?0:Bow;
            Vector3 P(float x,float z)=>new Vector3(x,roof.Top(x,z),z);
            void Edge(Vector3 a,Vector3 b,int steps)
            {
                Vector3 p=a;
                for(int i=1;i<=steps;i++)
                {
                    var q=Vector3.Lerp(a,b,(float)i/steps);
                    q.y=roof.Top(q.x,q.z);
                    leaf.Quad(q-Y*.108f,q,p,p-Y*.108f,shadow);
                    p=q;
                }
            }
            Edge(P(-HalfX,lo),P(-HalfX,hi),15);
            Edge(P(-HalfX,hi),P(HalfX,hi),24);
            Edge(P(HalfX,hi),P(HalfX,lo),15);
            Edge(P(HalfX,lo),P(-HalfX,lo),24);
            leaf.Roof(roof,HalfX,-HalfX,lo,hi,-.106f,slate,18,10);
            float seam=sign*.023f;
            leaf.Roof(roof,-HalfX,HalfX,seam-.022f,seam+.022f,.012f,seal,28);
            leaf.Roof(roof,-HalfX,HalfX,sign*.066f-.015f,sign*.066f+.015f,.014f,edge,28);
            float tag=sign*.508f;
            leaf.Roof(roof,-1.15f,1.15f,tag-.187f,tag+.187f,.016f,sign>0?hatch:keep,12,2);
            for(int s=-1;s<=1;s+=2)
            {
                float x=3.959f*s;
                leaf.Roof(roof,x-.042f,x+.042f,lo,hi,.014f,shadow,1,16);
                for(int i=0;i<3;i++)
                {
                    float k=sign*(.39f+i*2.744f),p=3.713f*s;
                    leaf.Roof(roof,p-.126f,p+.126f,k-.197f,k+.197f,.017f,rail,2,2);
                    leaf.Roof(roof,p-.068f,p+.068f,k-.119f,k+.119f,.024f,shadow);
                    leaf.Roof(roof,p-.042f,p+.042f,k-.083f,k+.083f,.028f,edge);
                }
                float u=2.62f*s;
                leaf.Roof(roof,u-.71f,u+.71f,sign*.169f-.064f,sign*.169f+.064f,.017f,band,6);
                float l=sign*((sign<0?Aft:Bow)-.041f);
                leaf.Roof(roof,1.99f*s-1.98f,1.99f*s+1.98f,l-.036f,l+.036f,.013f,rail,14);
            }
        }

        // The two roller guides under the bow accommodate both nested leaves.
        static void Pocket(Crown roof,Part well,float lip)
        {
            const float width=4.026f,reach=17.24f;
            float start=lip-.024f,finish=start;
            Vector3 Outer(float x)=>new Vector3(x,roof.Top(x,Bow)-.024f,Bow);
            Vector3 delta=new Vector3(0,.29f,reach-Bow);
            Vector3 Back(float x)=>new Vector3(x,finish,reach);
            well.Face(new Vector3(0,start,(reach+Bow)*.5f),X*(2*width),Z*(reach-Bow),shadow);
            for(int j=0;j<20;j++)
            {
                var a=Outer(Lerp(-width,width,j*.05f));
                var b=Outer(Lerp(-width,width,(j+1)*.05f));
                well.Quad(a,b,b+delta,a+delta,seal);
                well.Quad(Back(a.x),a+delta,b+delta,Back(b.x),shadow);
            }
            for(int i=-1;i<=1;i+=2)
            {
                var a=Outer(i*width);
                var b=new Vector3(a.x,start,a.z);
                if(i>0)well.Quad(Back(a.x),a+delta,a,b,seal);
                else well.Quad(b,a,a+delta,Back(a.x),seal);
            }
        }

        static void Chamber(Crown roof,Part well,Part lights)
        {
            const float floor=5.305f;
            well.Box(0,5.291f,(Bow-Aft)*.5f,8.05f,.028f,Bow+Aft+.03f,slate);
            // The end slots stay below the travelling underside of each leaf.
            for(int s=-1;s<=1;s+=2)
            {
                float end=s*((s>0?Bow:Aft)-.055f),wall=s*4.026f,limit=7.035f;
                if(s>0)Pocket(roof,well,limit);
                well.Box(0,(floor+limit)*.5f,end,8.04f,limit-floor,.105f,shadow);
                well.Box(0,limit-.054f,end,8.03f,.105f,.186f,rail,Steel);
                for(int j=-2;j<=2;j++)
                {
                    float x=j*1.55f;
                    well.Face(new Vector3(x,6.296f,end-s*.057f),s*X*1.492f,Y*1.45f,panel);
                    well.Face(new Vector3(x,6.798f,end-s*.063f),s*X*1.114f,Y*.211f,j==0?keep:grille);
                }
                for(int j=-6;j<=8;j++)
                {
                    float z=(j+.5f)*(Bow+Aft)/15+6*(Bow+Aft)/15-Aft;
                    Vector3 Slice(float k)=>new Vector3(wall,roof.Top(wall,k)-.012f,k);
                    var a=Slice(z-.495f);var b=Slice(z+.495f);
                    if(s>0){var q=a;a=b;b=q;}
                    well.Quad(new Vector3(wall,floor,a.z),a,b,new Vector3(wall,floor,b.z),panel);
                    float rib=Min(a.y,b.y)-.58f-floor;
                    well.Box(wall-s*.064f,floor+rib*.5f,z-.451f,.111f,rib,.054f,shadow);
                    float y=Min(a.y,b.y)-.68f;
                    well.Box(wall-s*.041f,y,z,.082f,.158f,.837f,shadow);
                    lights.Face(new Vector3(wall-s*.086f,y,z),-s*Z*.728f,Y*.063f,white,Lens);
                }
                for(int j=-1;j<=1;j++)
                {
                    float z=j>0?6.94f:j*4.77f;
                    float h=roof.Top(wall,z)-.64f-floor;
                    well.Box(3.92f*s,floor+h*.5f,z,.105f,h,.421f,shadow);
                    well.Box(3.80f*s,floor+h*.5f,z,.17f,h,.194f,rail,Steel);
                    well.Box(3.726f*s,floor+h*.5f,z,.076f,h,.302f,silver,Steel);
                    for(int k=-1;k<=1;k+=2)
                    {
                        float p=z+k*.336f;
                        well.Tube(new Vector3(3.863f*s,floor,p),new Vector3(3.863f*s,floor+h,p),.042f,
                                  k>0?bronze:rubber);
                        well.Box(3.862f*s,floor+h-.048f,p,.158f,.09f,.16f,amber);
                    }
                }
            }
        }

        static void Platform(Part deckPlate,Part columns)
        {
            deckPlate.Slab(3.65f,6,.265f,-.255f,0,deck,chassis);
            deckPlate.Slab(3.57f,5.91f,.278f,-.354f,-.248f,slate,seal);
            NoseApron(deckPlate);
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=-1;j<=1;j++)
                {
                    float z=j>0?6.94f:j*4.77f;
                    deckPlate.Box(3.63f*s,-.183f,z,.102f,.295f,.467f,rail,Steel);
                    deckPlate.Face(new Vector3(3.684f*s,-.168f,z),s*Z*.374f,Y*.096f,band);
                    if(s>0)deckPlate.Box(0,-.303f,z,6.84f,.12f,.26f,shadow);
                }
                for(int j=-2;j<=2;j++)
                {
                    float z=j*2.12f;
                    deckPlate.Face(new Vector3(s*3.654f,-.132f,z),s*Z*1.85f,Y*.124f,band);
                }
                for(int i=-1;i<=1;i+=2)
                {
                    float x=s*2.97f,z=i>0?6.94f:-4.96f;
                    columns.Tube(new Vector3(x,0,z),new Vector3(x,1,z),.126f,silver);
                    deckPlate.Box(x,-.293f,z,.483f,.205f,.474f,rail,Steel);
                    deckPlate.Tube(new Vector3(x,-.419f,z),new Vector3(x,-.258f,z),.185f,bronze);
                    deckPlate.Face(new Vector3(s*2.51f,-.14f,i*6.004f),-i*X*1.472f,Y*.123f,band);
                }
                deckPlate.Face(new Vector3(0,-.135f,s*6.004f),-s*X*1.136f,Y*.153f,keep);
                for(int i=-5;i<=5;i++)
                {
                    float x=s*2.998f,z=i*.953f;
                    deckPlate.Face(new Vector3(x,.004f,z),X*.25f,Z*.86f,track,Steel);
                    // Recessed lock jaws between the guide rails.
                    deckPlate.Box(s*3.347f,-.016f,z,.135f,.054f,.166f,seal);
                    deckPlate.Box(s*3.347f,.012f,z,.064f,.013f,.115f,rail,Steel);
                }
            }
        }

        static void Freight(Part load)
        {
            // A low roller pallet carrying six reusable transit cases. Retain
            // the side runners and fork apertures beneath the tied-down load.
            load.Slab(2.45f,3.50f,.18f,.008f,.145f,chassis,rail);
            load.Slab(2.40f,3.45f,.154f,.145f,.19f,slate,seal);
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=-1;j<=1;j++)
                {
                    float z=j*2.18f,x=s*1.151f;
                    load.Face(new Vector3(2.454f*s,.083f,z),s*Z*.84f,Y*.083f,seal);
                    load.Box(x,.651f,z,2.184f,.919f,2.081f,olive);
                    load.Box(x,1.077f,z,2.216f,.072f,2.116f,rubber);
                    load.Box(x,1.14f,z,2.215f,.089f,2.114f,caseEdge);
                    load.Face(new Vector3(x,1.188f,z),X*2.023f,Z*1.948f,crate);
                    load.Face(new Vector3(x+s*1.096f,.628f,z),s*Z*1.969f,Y*.749f,crate);
                    load.Face(new Vector3(x,1.194f,z-.567f),X*.696f,Z*.152f,label);
                    for(int i=-1;i<=1;i+=2)
                    {
                        load.Face(new Vector3(x,.625f,z+i*1.045f),-i*X*2.041f,Y*.756f,crate);
                        load.Box(x+s*1.11f,.88f,z+i*.689f,.062f,.279f,.148f,shadow);
                        load.Box(x+s*1.14f,.932f,z+i*.689f,.025f,.154f,.106f,strapLock,Steel);
                        load.Box(x+i*.88f,1.186f,z,.081f,.041f,1.813f,caseEdge);
                        load.Box(x+i*.81f,.581f,z-.978f,.116f,.79f,.133f,caseEdge);
                    }
                    // Transverse cargo web and ratchet, terminating at the side rail.
                    load.Box(x+s*1.14f,.684f,z,.042f,1.064f,.122f,strap);
                    load.Box(x+s*1.154f,.493f,z,.083f,.189f,.167f,strapLock,Steel);
                    load.Box(x+s*1.183f,.496f,z,.048f,.118f,.108f,bronze);
                    if(s>0)load.Box(0,1.211f,z,4.604f,.027f,.124f,strap);
                }
                load.Box(s*1.147f,1.233f,0,.108f,.026f,6.557f,strap);
                for(int j=-1;j<=1;j+=2)
                {
                    load.Box(s*1.147f,.708f,j*3.26f,.108f,1.057f,.038f,strap);
                    load.Box(s*1.147f,.613f,j*3.289f,.153f,.223f,.046f,strapLock,Steel);
                    load.Face(new Vector3(s*1.468f,.652f,j*3.231f),-j*X*.481f,Y*.114f,label);
                    load.Box(2.329f*s,.159f,3.327f*j,.144f,.193f,.143f,bronze);
                    load.Face(new Vector3(s*.864f,.079f,j*3.504f),-j*X*.468f,Y*.081f,seal);
                }
            }
        }

        // All chipped enamel, warning placards, alignment markings and cargo
        // labels share one original sRGB atlas with stable mips at flight range.
        sealed class Finish
        {
            internal readonly Material[] materials;
            readonly Color32[] pixels=new Color32[N*N];
            const int Ink=0x20262A,Line=0x393F44,Trim=0x7E898D,Paper=0xD4D9D5,Gold=0xCA984D;
            internal Finish(Material skin)
            {
                PaintDeck();
                PaintParts();
                uint seed=9138;
                for(int i=0;i<pixels.Length;i++)
                {
                    seed=unchecked(seed*1664525u+1013904223u);
                    var p=pixels[i];
                    int noise=(int)(seed>>28)-7;
                    if(p.r==0)continue;
                    if((seed&511)==0)noise-=9;
                    pixels[i]=new Color32((byte)(p.r+noise),(byte)(p.g+noise),(byte)(p.b+noise),255);
                }
                var atlas=new Texture2D(N,N,TextureFormat.RGBA32,true)
                {
                    name="AC-91 / cargo handling",anisoLevel=5,
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear
                };
                atlas.SetPixels32(pixels);atlas.Apply(true,true);
                Material Surface(string name,float metal,float smooth)
                {
                    var m=new Material(Assets.LitShader){name="AC-91 / "+name};
                    m.SetTexture("_BaseMap",atlas);m.SetColor("_BaseColor",Color.white);
                    m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",smooth);
                    return m;
                }
                var glass=new Material(Assets.LitShader){name="AC-91 / cargo signals"};
                glass.SetColor("_BaseColor",new Color(.038f,.048f,.052f));
                glass.SetFloat("_Smoothness",.68f);
                glass.EnableKeyword("_EMISSION");glass.SetColor("_EmissionColor",Color.black);
                materials=new[]{Surface("lift enamel",.174f,.36f),Surface("roller guides",.58f,.52f),skin,glass};
            }
            static Color32 RGB(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
            void Fill(int x,int y,int w,int h,int color)
            {
                var c=RGB(color);
                for(int v=0;v<h;v++)Array.Fill(pixels,c,(N-1-y-v)*N+x,w);
            }
            void Rim(int x,int y,int w,int h,int d,int color)
            {
                Fill(x,y,w,d,color);Fill(x,y+h-d,w,d,color);
                Fill(x,y+d,d,h-2*d,color);Fill(x+w-d,y+d,d,h-2*d,color);
            }
            void Pin(int x,int y)
            {
                Fill(x-3,y-3,7,7,Line);Fill(x-2,y-2,5,5,0xA6ACAA);Fill(x-2,y,5,1,Line);
            }
            void Hazard(int x,int y,int w,int h,int pitch)
            {
                var a=RGB(Gold);var b=RGB(Ink);
                for(int j=0;j<h;j++)for(int i=0;i<w;i++)
                    pixels[(N-1-y-j)*N+x+i]=(i+j)%pitch<pitch/2?a:b;
            }
            static string Letter(char c)
            {
                switch(c)
                {
                    case 'A':return "699F999";
                    case 'C':return "7888887";
                    case 'E':return "F88E88F";
                    case 'F':return "F88E888";
                    case 'G':return "788B997";
                    case 'I':return "7222227";
                    case 'K':return "99ACAA9";
                    case 'L':return "888888F";
                    case 'O':return "6999996";
                    case 'P':return "E99E888";
                    case 'R':return "E99EA99";
                    case 'S':return "788611E";
                    case 'T':return "F222222";
                    case 'U':return "9999996";
                    case 'Y':return "9952222";
                    case '0':return "69BD996";
                    case '1':return "2622227";
                    case '9':return "6997116";
                    case '-':return "000F000";
                    default:return "0000000";
                }
            }
            void Word(int cx,int cy,string s,int size,int tint)
            {
                int x=cx-(s.Length*6-2)*size/2,y=cy-7*size/2;
                foreach(char ch in s)
                {
                    string glyph=Letter(ch);
                    for(int i=0;i<7;i++)
                    {
                        int mask=glyph[i]>'9'?glyph[i]-'A'+10:glyph[i]-'0';
                        for(int j=0;j<4;j++)if((mask&(8>>j))!=0)Fill(x+j*size,y+i*size,size,size,tint);
                    }
                    x+=6*size;
                }
            }
            void PaintDeck()
            {
                Array.Fill(pixels,RGB(Ink));
                Fill(0,0,608,1000,0x505B61);
                // Replaceable tread plates and restrained edge wear.
                for(int i=0;i<4;i++)for(int j=0;j<8;j++)
                {
                    int x=74+115*i,y=36+116*j;
                    Fill(x,y,115,116,(i+j*3)%5==0?0x5E696E:0x606C71);
                    Rim(x,y,115,116,1,Line);
                    Fill(x+2,y+2,111,1,Trim);
                    for(int k=0;k<8;k++)Fill(x+12+k*13,y+11,1,94,0x596368);
                    for(int a=0;a<2;a++)for(int b=0;b<2;b++)Pin(x+7+a*100,y+7+b*101);
                }
                for(int i=0;i<2;i++)
                {
                    int x=55+498*i;
                    Fill(x-16,31,32,938,Line);Fill(x-10,32,20,936,Ink);
                    Fill(x-13,36,2,928,Trim);Fill(x+11,36,2,928,Trim);
                    Fill(83+438*i,57,4,886,Gold);
                    for(int j=0;j<10;j++)Fill(91+422*i,65+j*95,4,27,Paper);
                    Hazard(38,13+i*964,532,11,26);
                }
                for(int i=0;i<9;i++)Fill(301,42+106*i,6,42,0xA4ADAA);
                // The segmented white ring gives the delivery crew a single
                // visual aiming point. The chevron points towards the bow.
                for(int j=-175;j<=175;j++)for(int i=-175;i<=175;i++)
                {
                    int r=i*i+j*j;
                    if(r>162*162&&r<173*173&&Abs(i)>15&&Abs(j)>15)
                        pixels[(N-1-(j+500))*N+i+304]=RGB(Paper);
                    else if(r>101*101&&r<104*104&&Abs(i)>26&&Abs(j)>26)
                        pixels[(N-1-(j+500))*N+i+304]=RGB(Gold);
                }
                Fill(247,495,114,10,Paper);Fill(299,443,10,114,Paper);
                for(int i=-1;i<=1;i+=2)
                {
                    Fill(304+i*164-21,496,42,8,Paper);Fill(300,500+i*164-21,8,42,Paper);
                    for(int j=0;j<72;j++)Fill(300+i*j,176+j,9,16,Paper);
                }
                Fill(293,704,22,150,0x606C71);
                Word(304,773,"CARGO",9,Paper);
                Word(304,848,"01",6,Gold);
            }

            void PaintParts()
            {
                int[] swatches={0x1C2227,0x343C44,0x515C62,0x69757A,0xADB5B6,0xCFD3D0,0x88755D,0xBE9049,
                    0x282C2C,0xA3AAAC,0x5E655E,0xCED1CD,0xB28A54,0x919999,0x495157,0x4D5550};
                for(int i=0;i<swatches.Length;i++)Fill(624+48*(i%8),48*(i/8),48,48,swatches[i]);
                Fill(624,112,384,200,0x505A60);Rim(629,117,374,190,3,Ink);Rim(632,120,368,184,2,Trim);
                for(int i=0;i<8;i++){Pin(641+i*50,130);Pin(641+i*50,294);}
                for(int i=0;i<3;i++)
                {
                    Fill(650+i*114,145,98,133,Line);
                    Fill(655+i*114,149,88,124,0x454F53);
                }
                Hazard(624,320,384,64,53);
                Fill(624,392,384,60,Gold);Rim(629,397,374,50,2,Ink);
                Word(816,423,"KEEP CLEAR",5,Ink);
                Fill(624,460,384,68,0xD5D8D6);Rim(630,466,372,56,2,Line);
                Word(816,495,"CARGO LIFT",6,Line);
                Fill(624,536,384,88,Line);Rim(628,540,376,80,2,Trim);
                for(int i=0;i<12;i++)
                {
                    Fill(641+i*30,548,19,64,Ink);Fill(641+i*30,548,4,64,0x6E787D);
                }
                Fill(624,632,384,176,0x59625B);Rim(631,639,370,162,5,0x414843);
                Rim(636,644,360,152,2,0x778178);
                for(int i=0;i<7;i++)
                {
                    int x=658+i*48;
                    Fill(x,654,26,129,0x49524C);Fill(x,654,2,129,0x7C8279);
                    Pin(x+11,642);Pin(x+11,799);
                }
                Fill(624,816,384,80,Paper);Rim(629,821,374,70,2,Ink);
                Word(741,856,"SUPPLY",5,Ink);
                for(int i=0;i<35;i++)Fill(835+4*i,835,1+(i*7%5)%3,43,Ink);
                Fill(624,904,384,104,Line);Rim(630,910,372,92,3,Trim);
                for(int i=0;i<8;i++)
                {
                    int y=916+i*10;
                    Fill(645,y,342,8,0x525C60);Fill(645,y+2,342,4,0x949FA1);
                    Fill(645,y+2,342,1,Paper);
                }
            }
        }
    }
}
