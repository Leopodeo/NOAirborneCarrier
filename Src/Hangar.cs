using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal sealed partial class Bay
    {
        MeshRenderer lining;
        MaterialPropertyBlock lamps;
        int previousSignal=-1;

        // A single renderable attached to each structural bay. It follows
        // damage and separation without contributing extra mass or contacts.
        void HangarUpdate()
        {
            if(GameManager.IsHeadless)return;
            bool show=Showing;
            if(show)
            {
                var cm=CameraStateManager.i;
                if(cm&&(cm.transform.position-ship.transform.position).sqrMagnitude>500*500)show=false;
            }
            if(!show)
            {
                if(lining&&lining.enabled)lining.enabled=false;
                return;
            }
            if(!lining)
            {
                var part=ship.parts[wall];
                var go=new GameObject(label+" / overhead and service stations"){layer=part.gameObject.layer};
                go.transform.SetParent(part.transform,false);
                go.transform.SetPositionAndRotation(ship.transform.TransformPoint(center),ship.transform.rotation);
                go.AddComponent<MeshFilter>().sharedMesh=Hangar.MeshFor(side);
                for(int i=0;i<capacity;i++)
                    if(lift[i,1])Hangar.FitCarriage(lift[i,1],berths[i].wide);
                // Include the idle template used for any later rack extension.
                for(int i=0;i<installed;i++)Hangar.FitPickup(lift[i,2]);
                lining=go.AddComponent<MeshRenderer>();
                lining.sharedMaterials=Hangar.surfaces;
                lining.shadowCastingMode=ShadowCastingMode.Off;
                lining.lightProbeUsage=LightProbeUsage.Off;
                lamps=new MaterialPropertyBlock();
                previousSignal=-1;
            }
            if(!lining.enabled)lining.enabled=true;
            bool live=!Damaged&&ship.Active&&ship.Powered;
            bool ready=stage==Stage.Inside||stage==Stage.Approach&&depth>=.99f&&message==null;
            int signal=!live?0:stage==Stage.Hold||message!=null&&stage==Stage.Approach?1:ready?3:2;
            if(signal==previousSignal)return;
            previousSignal=signal;
            void Emit(int slot,Color c)
            {
                lamps.SetColor("_EmissionColor",c);
                lining.SetPropertyBlock(lamps,slot);
            }
            Emit(0,live?new Color(.072f,.076f,.084f):Color.black);
            Emit(1,live?new Color(2.4f,2.77f,3.04f):Color.black);
            Emit(2,signal==1?new Color(3.1f,.036f,.009f):signal==2?new Color(3.1f,1.05f,.046f):
                signal==3?new Color(.14f,2.44f,.56f):Color.black);
        }
    }

    // Shared AC-91 ceiling panels, bundled utilities and lift signals.
    // Metres from the middle berth. The wing path is clear to +/-7.35 m,
    // with an unobstructed slot below the crown for the travelling bridge.
    internal sealed class Hangar
    {
        static readonly Mesh[] cache=new Mesh[2];
        static readonly Mesh[] carriages=new Mesh[3];
        static Mesh pickup;
        static Material[] finish;
        internal static Material[] surfaces;
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;

        internal static Mesh MeshFor(int side)
        {
            if(surfaces==null||!surfaces[0])
            {
                var lit=Shader.Find("Universal Render Pipeline/Lit");
                var atlas=new Paint().Finish();
                Material Make(string name,float metal,float smooth)
                {
                    var m=new Material(lit){name="AC-91 "+name};
                    m.SetColor("_BaseColor",new Color(.067f,.074f,.082f));
                    m.SetFloat("_Metallic",metal);
                    m.SetFloat("_Smoothness",smooth);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",Color.black);
                    return m;
                }
                var steel=Make("Service enamel",.22f,.33f);
                steel.SetColor("_BaseColor",Color.white);
                steel.SetTexture("_BaseMap",atlas);
                steel.SetTexture("_EmissionMap",atlas);
                if(Assets.Paint.TryGetValue("Machinery_n",out var normal)&&normal)
                {
                    steel.EnableKeyword("_NORMALMAP");
                    steel.SetTexture("_BumpMap",normal);
                    steel.SetFloat("_BumpScale",.23f);
                }
                steel.enableInstancing=SystemInfo.supportsInstancing;
                finish=new[]{steel};
                surfaces=new[]{steel,Make("Work strips",.08f,.51f),Make("Lift clearance",.08f,.54f)};
            }
            if(cache[side])return cache[side];
            var builder=new Hangar();
            builder.Crown();
            builder.Fittings(side);
            var mesh=builder.Bake((side==0?"port":"starboard")+" gallery");
            return cache[side]=mesh;
        }

        // The beam length changes with track spacing, but the two winches
        // stay over their four cable entries. Share one rigid mesh per width.
        internal static void FitCarriage(MovingPiece item,float width)
        {
            if(GameManager.IsHeadless||!item||!item.filter||!item.surface)return;
            if(finish==null||!finish[0])
            {
                // No atlas allocation before someone can see the hangar.
                item.transform.localScale=new Vector3((width-.08f)/15.82f,1,1);
                return;
            }
            int size=width>Berths.Width*.75f?0:width>Berths.Width*.375f?1:2;
            var mesh=carriages[size];
            if(!mesh)
            {
                var builder=new Hangar(true);
                builder.Bridge(Berths.Width/(1<<size));
                mesh=carriages[size]=builder.Bake("lift bridge / "+(1<<size)+" across");
            }
            if(item.filter.sharedMesh==mesh)return;
            item.transform.localScale=Vector3.one;
            item.filter.sharedMesh=mesh;
            item.surface.sharedMaterials=finish;
        }

        internal static void FitPickup(MovingPiece item)
        {
            if(!item||!item.filter||!item.surface)return;
            if(!pickup)
            {
                var builder=new Hangar(true);
                builder.Saddle();
                pickup=builder.Bake("four-point pickup");
            }
            item.filter.sharedMesh=pickup;
            item.surface.sharedMaterials=finish;
        }

        // Offsets from the lift datum. The Cricket bears on the saddle
        // between its shoulders. The flatter backs land on the two shoes.
        internal static float Contact(int kind)
            =>kind==0?.323f:kind==1?.203f:kind==2?.646f:kind==3?.435f:Mathf.Clamp(Wing.Type(kind).height*.12f,.18f,.86f);

        // All enamel colours and placards share a single mipmapped atlas.
        // Coordinates in this file use the top left of the sheet as origin.
        const int N=1024;
        readonly struct Tile
        {
            internal readonly int x,y,w,h;
            internal Tile(int x,int y,int w,int h){this.x=x;this.y=y;this.w=w;this.h=h;}
        }
        static readonly Tile panel=new Tile(0,0,512,384),locker=new Tile(512,0,256,384),
            louvre=new Tile(768,0,256,256),bands=new Tile(768,256,256,64),warning=new Tile(768,320,256,64),
            fuel=new Tile(0,768,256,128),power=new Tile(256,768,256,128),
            access=new Tile(512,768,256,128),exit=new Tile(768,768,256,128),
            caution=new Tile(0,896,512,64),keepClear=new Tile(512,896,512,64);
        static Tile Lane(int side)=>new Tile(512*side,384,512,128);
        static Tile End(int k)=>new Tile(512*k,512,512,128);
        static Tile Number(int k)=>new Tile(160*k,640,160,128);
        static Tile Chip(int i)=>new Tile(i*64+8,968,48,48);
        static readonly Tile black=Chip(0),shadow=Chip(1),slate=Chip(2),rail=Chip(3),silver=Chip(4),
            white=Chip(5),bronze=Chip(6),amber=Chip(7),red=Chip(8),hose=Chip(9),edge=Chip(10);

        sealed class Paint
        {
            readonly Color32[] pixels=new Color32[N*N];
            const int ink=0x20262A,trim=0x434D53,ivory=0xDAE0D9,yellow=0xD19A46;
            static Color32 RGB(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
            void Fill(int x,int y,int w,int h,int c)
            {
                var q=RGB(c);
                for(int v=0;v<h;v++)
                    Array.Fill(pixels,q,(N-1-y-v)*N+x,w);
            }
            void Box(Tile t,int c,int d=0)=>Fill(t.x+d,t.y+d,t.w-2*d,t.h-2*d,c);
            void Bolt(int x,int y)
            {
                Fill(x-3,y-3,7,7,0x353B3F);Fill(x-2,y-2,5,5,0xACB1AE);Fill(x-2,y,5,1,0x44484B);
            }
            void Stripes(int x,int y,int w,int h)
            {
                var a=RGB(yellow);var b=RGB(ink);
                for(int v=0;v<h;v++)
                    for(int u=0;u<w;u++)pixels[(N-1-y-v)*N+x+u]=((u+v)%54)<24?a:b;
            }
            // Single-line signwriter's alphabet drawn on a 4 x 6 grid.
            static string Letter(char c)
            {
                switch(c)
                {
                    case '0':return "011030414536160501";
                    case '1':return "022026.0646";
                    case '2':return "01103041420646";
                    case '3':return "01103041423313.334445361605";
                    case '4':return "3630.200444";
                    case '5':return "400003334445361605";
                    case 'A':return "060210304246.0343";
                    case 'B':return "06003041423303.3344453606";
                    case 'C':return "4130100105163645";
                    case 'D':return "06003041453606";
                    case 'E':return "40000646.0333";
                    case 'F':return "060040.0333";
                    case 'G':return "41301001051636454323";
                    case 'H':return "0006.4046.0343";
                    case 'I':return "0040.2026.0646";
                    case 'K':return "0006.4004.1346";
                    case 'L':return "000646";
                    case 'M':return "0600244046";
                    case 'N':return "06004640";
                    case 'O':return "011030414536160501";
                    case 'P':return "06003041423303";
                    case 'R':return "06003041423303.1346";
                    case 'S':return "413010010213334445361605";
                    case 'T':return "0040.2026";
                    case 'U':return "000516364540";
                    case 'V':return "0002264240";
                    case 'W':return "0006234640";
                    case 'X':return "0046.4006";
                    case 'Y':return "002340.2326";
                    case '/':return "0640";
                    case '-':return "0343";
                    default:return "";
                }
            }
            void Text(int cx,int cy,string s,int size,int c)
            {
                int radius=Max(1,RoundToInt(size*.41f)),x=cx-(s.Length*3-1)*size;
                foreach(char ch in s)
                {
                    var path=Letter(ch);
                    int a=-1,b=0;
                    for(int i=0;i<path.Length;)
                    {
                        if(path[i]=='.'){a=-1;i++;continue;}
                        int u=x+(path[i++]-'0')*size,v=cy+(path[i++]-'3')*size;
                        if(a>=0)
                        {
                            int steps=Max(1,Max(Abs(u-a),Abs(v-b)));
                            for(int k=0;k<=steps;k++)
                                Fill(a+k*(u-a)/steps-radius,b+k*(v-b)/steps-radius,2*radius+1,2*radius+1,c);
                        }
                        a=u;b=v;
                    }
                    x+=6*size;
                }
            }
            void Label(Tile t,string s,int size,int bg,int fg)
            {
                Box(t,ink);Box(t,fg,5);Box(t,bg,8);
                Text(t.x+t.w/2,t.y+t.h/2,s,size,fg);
            }
            internal Texture2D Finish()
            {
                Array.Fill(pixels,RGB(ink));
                Box(panel,0x343B40);Box(panel,0x939B99,6);Box(panel,0x717B80,8);
                Box(panel,0x4C575C,20);Box(panel,0xADB1AE,24);Box(panel,0x959F9E,27);
                for(int i=0;i<8;i++)
                {
                    Bolt(40+61*i,13);Bolt(40+61*i,370);
                    if(i>=6)continue;
                    Bolt(13,40+61*i);Bolt(498,40+61*i);
                }
                for(int i=0;i<4;i++)
                {
                    int x=58+i*106;
                    Fill(x,93,76,244,0xB2B7B6);Fill(x,96,76,243,0x657173);
                    Fill(x+5,101,66,231,0x818D8C);
                }
                Fill(62,43,110,30,trim);Text(117,58,"AC / 04",2,ivory);
                for(int i=0;i<14;i++)Fill(382+5*i,47,2,14+(i%3)*3,0x737C7B);
                Box(locker,trim);Box(locker,0xA7AEAE,5);Box(locker,0x758289,9);
                for(int j=0;j<2;j++)
                {
                    int x=523,y=15+181*j;
                    Fill(x,y,234,170,ink);Fill(x+3,y+3,228,164,0xA8B1B0);
                    Fill(x+3,y+6,228,161,0x899093);
                    Fill(x+20,y+20,89,20,trim);Text(x+64,y+30,j==0?"240 V":"115 V",2,ivory);
                    Fill(x+191,y+45,23,71,ink);Fill(x+195,y+47,15,53,0xB5B8B8);
                    for(int i=0;i<7;i++)Fill(x+25,y+88+i*9,108,5,trim);
                    Bolt(x+11,y+12);Bolt(x+222,y+12);Bolt(x+11,y+157);Bolt(x+222,y+157);
                }
                Box(louvre,0x434D53);Box(louvre,0xA2A8A5,5);Box(louvre,0x2B3337,10);
                for(int i=0;i<14;i++)
                {
                    Fill(786,20+i*16,220,10,0x566064);
                    Fill(786,26+i*16,220,3,0x949E9B);
                }
                Stripes(bands.x,bands.y,bands.w,bands.h);
                Label(warning,"CAUTION",5,ink,yellow);
                Label(Lane(0),"PORT  01",10,ink,ivory);Label(Lane(1),"STBD  02",10,ink,ivory);
                Label(End(0),"FWD",12,trim,ivory);Label(End(1),"AFT",12,trim,ivory);
                for(int i=0;i<5;i++)Label(Number(i),"0"+(i+1),12,i==2?yellow:trim,i==2?ink:ivory);
                Label(fuel,"FUEL",8,0x784034,ivory);Label(power,"POWER",7,trim,ivory);
                Label(access,"ACCESS",6,trim,ivory);Label(exit,"EXIT",8,0x31534C,ivory);
                Label(caution,"LIFT AREA",6,ink,yellow);Label(keepClear,"KEEP CLEAR",6,yellow,ink);
                int[] swatches={0x1C2227,0x343C44,0x515C62,0x69757A,0xA6ACAA,0xC8CECC,
                    0x8B7055,0xC59247,0x904A3C,0x30302C,0x828B8B};
                for(int i=0;i<swatches.Length;i++)Fill(i*64,960,64,64,swatches[i]);
                uint seed=2743;
                for(int i=0;i<pixels.Length;i++)
                {
                    seed=unchecked(seed*1664525u+1013904223u);
                    int amount=(int)(seed>>28)-8;
                    var p=pixels[i];
                    pixels[i]=new Color32((byte)(p.r+amount),(byte)(p.g+amount),(byte)(p.b+amount),255);
                }
                var tex=new Texture2D(N,N,TextureFormat.RGBA32,true){name="AC-91 Service stencils",
                    wrapMode=TextureWrapMode.Clamp,anisoLevel=5,filterMode=FilterMode.Trilinear};
                tex.SetPixels32(pixels);tex.Apply(true,true);return tex;
            }
        }

        readonly List<Vector3> v;
        readonly List<Vector2> uv;
        readonly List<int>[] groups;
        Hangar(bool bridge=false)
        {
            int count=bridge?1600:27000;
            v=new List<Vector3>(count);
            uv=new List<Vector2>(count);
            groups=bridge?new[]{new List<int>(2500)}:
                new[]{new List<int>(39000),new List<int>(800),new List<int>(1300)};
        }

        // Coordinates are seen from in front of the sign. Clockwise winding
        // puts the reverse of right x up towards the observer.
        void Face(Vector3 at,Vector3 right,Vector3 up,Tile t,int group=0)
        {
            right*=.5f;up*=.5f;
            int k=v.Count;
            v.Add(at-right-up);v.Add(at-right+up);v.Add(at+right+up);v.Add(at+right-up);
            float l=(t.x+3f)/N,r=(t.x+t.w-3f)/N,b=1-(t.y+t.h-3f)/N,u=1-(t.y+3f)/N;
            uv.Add(new Vector2(l,b));uv.Add(new Vector2(l,u));uv.Add(new Vector2(r,u));uv.Add(new Vector2(r,b));
            var tri=groups[group];
            tri.Add(k);tri.Add(k+1);tri.Add(k+2);
            tri.Add(k+2);tri.Add(k+3);tri.Add(k);
        }
        void Box(float x,float y,float z,float w,float h,float d,Tile t,int group=0)
        {
            var a=new Vector3(x,y,z);
            Face(a-Z*(.5f*d),X*w,Y*h,t,group);Face(a+Z*(.5f*d),-X*w,Y*h,t,group);
            Face(a-X*(.5f*w),-Z*d,Y*h,t,group);Face(a+X*(.5f*w),Z*d,Y*h,t,group);
            Face(a+Y*(.5f*h),X*w,Z*d,t,group);Face(a-Y*(.5f*h),X*w,-Z*d,t,group);
        }
        // Open ends terminate inside a coupling or bulkhead.
        void Tube(Vector3 a,Vector3 b,float radius,Tile tint)
        {
            var d=b-a;
            var u=Vector3.Cross(d,Abs(d.y)>.9f*d.magnitude?Z:Y).normalized;
            var w=Vector3.Cross(u,d).normalized;
            var p=u*radius;
            for(int i=1;i<=8;i++)
            {
                float phase=i*.78539816f;
                var q=radius*(u*Cos(phase)+w*Sin(phase));
                Face((a+b+p+q)*.5f,q-p,d,tint);
                p=q;
            }
        }
        void Run(float x,float y,float r,Tile tint,float half=31.05f)
            =>Tube(new Vector3(x,y,-half),new Vector3(x,y,half),r,tint);
        Mesh Bake(string name)
        {
            var mesh=new Mesh{name="AC-91 "+name,
                indexFormat=v.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.subMeshCount=groups.Length;
            for(int i=0;i<groups.Length;i++)mesh.SetTriangles(groups[i],i,false);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Chamfered sheet enclosure with a separate cover on each end.
        void Housing(float x,float y,float w,float h,float d,float c,Tile skin,Tile cover)
        {
            var a=new Vector3(x,y,0);
            float f=d*.5f,u=h*.5f;
            Vector3 P(float yy,float z)=>new Vector3(0,yy,z);
            var p=new[]{P(c-u,-f),P(u-c,-f),P(u,c-f),P(u,f-c),
                P(u-c,f),P(c-u,f),P(-u,f-c),P(-u,c-f)};
            for(int i=0;i<8;i++)
            {
                var b=p[i];var e=p[(i+1)%8];
                Face(a+(b+e)*.5f,X*w,e-b,skin);
            }
            for(int s=-1;s<=1;s+=2)
            {
                int k=v.Count;
                for(int i=0;i<8;i++)
                {
                    var q=p[s>0?i:7-i];
                    v.Add(a+q+X*(s*w*.5f));
                    uv.Add(new Vector2((cover.x+cover.w*(.5f+s*.85f*q.z/d))/N,
                        1-(cover.y+cover.h*(.5f-.85f*q.y/h))/N));
                    if(i<2)continue;
                    groups[0].Add(k);groups[0].Add(k+i-1);groups[0].Add(k+i);
                }
            }
        }

        // Bridge origin is 2.58 m above the berth, 0.43 m aft. The shoes ride
        // the inboard faces of the boundary tracks. Neighbouring shoes keep
        // 118 mm separation even when two carriages travel side by side.
        const float Inset=.23f;
        void Bridge(float width)
        {
            float end=width*.5f-Inset;
            Box(0,-.041f,0,end*2,.294f,.129f,shadow);
            Box(0,.115f,0,end*2,.072f,.317f,rail);
            Box(0,-.19f,0,end*2,.065f,.253f,edge);
            Tube(new Vector3(-end,-.051f,.1f),new Vector3(end,-.051f,.1f),.027f,bronze);
            for(int s=-1;s<=1;s+=2)
            {
                float x=end*s;
                for(float dx=1.02f;dx<end-.25f;dx+=1.17f)
                    Box(dx*s,-.039f,0,.043f,.257f,.27f,slate);
                Housing(x,-.022f,.342f,.36f,1.76f,.084f,slate,rail);
                Box(x,.164f,0,.25f,.076f,1.49f,silver);
                Face(new Vector3(x,-.205f,0),X*.297f,-Z*1.436f,shadow);
                Face(new Vector3(x,-.208f,0),X*.25f,-Z*1.22f,bands);
                for(int a=-1;a<=1;a+=2)
                {
                    Face(new Vector3(x+.174f*a,-.025f,0),a*Z*1.425f,Y*.176f,black);
                    Box(x,-.014f,.883f*a,.214f,.132f,.052f,black);
                }
                // Independent hydraulic motors and four recessed fairleads.
                x=.447f*s;
                Housing(x,-.036f,.598f,.414f,1.14f,.073f,bronze,slate);
                Face(new Vector3(x,-.246f,0),X*.416f,-Z*.37f,louvre);
                for(int a=-1;a<=1;a+=2)
                {
                    Box(x,-.27f,a*.37f,.386f,.071f,.239f,shadow);
                    Box(x,-.3f,a*.37f,.17f,.023f,.162f,black);
                    Face(new Vector3(x,-.036f,a*.574f),-a*X*.472f,Y*.131f,warning);
                    Face(new Vector3(x+s*.302f,-.044f,a*.371f),s*Z*.195f,Y*.177f,louvre);
                }
            }
        }

        // A replaceable pair of rubber shoes straddle the dorsal spine.
        // Keep the original pickup pivot, lower contact and fairlead centres.
        void Saddle()
        {
            Housing(0,.043f,1.226f,.156f,.95f,.032f,slate,rail);
            Face(new Vector3(0,.124f,0),X*.617f,Z*.818f,panel);
            Face(new Vector3(0,.127f,0),X*.51f,Z*.12f,warning);
            Face(new Vector3(0,-.036f,0),X*.552f,-Z*.644f,shadow);
            for(int s=-1;s<=1;s+=2)
            {
                float x=.447f*s;
                Housing(x,-.041f,.204f,.206f,1.097f,.037f,bronze,rail);
                Box(x,-.151f,0,.19f,.032f,.979f,hose);
                Face(new Vector3(.616f*s,.043f,0),s*Z*.81f,Y*.079f,bands);
                Face(new Vector3(0,.041f,.478f*s),-s*X*.579f,Y*.079f,keepClear);
                for(int a=-1;a<=1;a+=2)
                {
                    Box(x,.12f,.37f*a,.188f,.024f,.167f,black);
                    Box(x,.075f,.274f*a,.146f,.101f,.041f,edge);
                    Face(new Vector3(x,-.046f,.551f*a),-a*X*.148f,Y*.081f,amber);
                }
            }
        }

        void Tracks()
        {
            // A common pair of runner channels at each stripe boundary lets
            // wide and narrow aircraft share the same transfer structure.
            const float length=61.08f;
            for(int i=-2;i<=2;i++)
            {
                float x=i*Berths.Width*.25f;
                Box(x,3.407f,0,.834f,.485f,length,shadow);
                Box(x,3.149f,0,.794f,.064f,length,rail);
                for(int s=-1;s<=1;s+=2)
                {
                    if(i*s==2)continue;
                    float t=x+s*Inset;
                    Box(t,2.978f,0,.131f,.293f,length,shadow);
                    Box(t,2.857f,0,.322f,.07f,length,edge);
                    Box(t,2.802f,0,.244f,.042f,length,silver);
                    Box(t+s*.193f,2.912f,0,.047f,.067f,length,bronze);
                    for(int j=-5;j<=5;j++)
                        Box(t+s*.102f,2.981f,6*j,.257f,.174f,.109f,rail);
                    for(int a=-1;a<=1;a+=2)
                    {
                        Box(t,2.97f,30.47f*a,.338f,.414f,.178f,black);
                        Face(new Vector3(t,2.967f,30.375f*a),a*X*.288f,Y*.344f,bands);
                    }
                }
            }
        }

        void Crown()
        {
            // Pressure lids are above the gantry. Concealed flanges, straps,
            // raceways and supply/return pipes cast layered silhouettes.
            for(int j=-10;j<=10;j++)
            {
                float z=j*3f;
                for(int k=0;k<4;k++)
                    Face(new Vector3((k-1.5f)*3.78f,3.765f,z),X*3.76f,-Z*2.96f,panel);
                if(j<10)
                {
                    Box(0,3.614f,z+1.5f,15.2f,.34f,.074f,shadow);
                    Box(0,3.438f,z+1.5f,15.2f,.056f,.192f,rail);
                }
            }
            Tracks();
            foreach(int s in new[]{-1,1})
            {
                Box(1.089f*s,3.52f,0,.112f,.44f,62.4f,rail);
                Box(1.089f*s,3.307f,0,.23f,.058f,62.4f,edge);
                Box(4.485f*s,3.431f,0,.61f,.41f,62.3f,shadow);
                Box(4.485f*s,3.219f,0,.51f,.055f,62.3f,black);
                Run(.631f*s,3.241f,.103f,s<0?bronze:edge);
                Run(.876f*s,3.248f,.077f,hose);
                Run(5.96f*s,3.277f,.129f,slate);
                Run(6.32f*s,3.29f,.07f,silver);
                Run(6.54f*s,3.29f,.055f,bronze);
                for(int j=-10;j<=10;j++)
                {
                    float z=j*3f;
                    Box(4.485f*s,3.176f,z,.332f,.046f,2.38f,rail);
                    for(int i=-1;i<=1;i+=2)
                        Face(new Vector3(4.485f*s+i*.078f,3.15f,z),X*.107f,-Z*2.23f,white,1);
                    Box(6.238f*s,3.41f,z,.903f,.38f,.135f,shadow);
                    Box(6.238f*s,3.16f,z,.918f,.13f,.106f,edge);
                    Box(.742f*s,3.174f,z,.666f,.082f,.11f,slate);
                    Box(.742f*s,3.11f,z,.666f,.074f,.11f,silver);
                    Box(1.075f*s,3.273f,z,.07f,.397f,.11f,silver);
                    if(j%2==0)
                    {
                        Tube(new Vector3(.631f*s,3.241f,z+.14f),new Vector3(.631f*s,3.241f,z+.29f),.116f,s<0?amber:slate);
                        Box(2.33f*s,3.634f,z,1.21f,.31f,1.56f,slate);
                        Face(new Vector3(2.33f*s,3.474f,z),X*1.14f,-Z*1.47f,louvre);
                        Box(5.96f*s,3.276f,z+.21f,.325f,.329f,.14f,black);
                    }
                }
            }
        }

        void Fittings(int side)
        {
            foreach(int s in new[]{-1,1})
            {
                // Railings and kick plates guard the narrow service catwalks.
                Run(7.72f*s,-1.45f,.037f,amber);
                Run(7.72f*s,-1.96f,.028f,rail);
                Box(7.72f*s,-2.36f,0,.07f,.14f,62.21f,shadow);
                Run(8.39f*s,-1.89f,.092f,rail);
                Run(8.39f*s,-2.16f,.068f,bronze);
                for(int j=-10;j<=10;j++)
                {
                    float z=3*j;
                    Box(7.72f*s,-1.943f,z,.065f,1.014f,.073f,rail);
                    Box(7.72f*s,-2.39f,z,.1f,.122f,.199f,black);
                    Box(8.44f*s,-1.976f,z,.272f,.597f,.11f,shadow);
                    if(j%4==0)
                    {
                        int number=2-j/4;
                        Box(8.28f*s,.024f,z,.602f,.943f,1.021f,shadow);
                        Face(new Vector3(7.97f*s,.024f,z),-s*Z*.987f,Y*.859f,Number(number));
                        Box(8.03f*s,.529f,z,.367f,.097f,1.074f,black);
                        Face(new Vector3(7.927f*s,.475f,z),X*.119f,-Z*.989f,white,1);
                    }
                    if(j<10&&j%2==0&&Abs(z+1.5f)<17)
                    {
                        float q=z+1.5f;
                        bool refuel=j%4==0;
                        Box(8.31f*s,-.467f,q,.63f,2.31f,1.57f,slate);
                        Face(new Vector3(7.99f*s,-.467f,q),-s*Z*1.52f,Y*2.258f,locker);
                        Face(new Vector3(7.981f*s,.306f,q),-s*Z*.84f,Y*.344f,refuel?fuel:power);
                        for(int k=0;k<2;k++)
                        {
                            float zz=q+(k==0?-.878f:.878f);
                            Box(8.236f*s,-.395f,zz,.29f,2.12f,.164f,shadow);
                            Box(8.113f*s,.216f,zz,.116f,.484f,.208f,silver);
                            Box(8.092f*s,.206f,zz,.161f,.176f,.233f,refuel?red:amber);
                        }
                        // A paired flexible umbilical loops back into its dock.
                        var a=new Vector3(8.02f*s,.174f,q-.881f);
                        for(int n=0;n<=8;n++)
                        {
                            float f=n*PI/8;
                            var b=new Vector3(7.897f*s,-.72f-.621f*Sin(f),q-.881f*Cos(f));
                            Tube(a,b,.052f,hose);
                            a=b;
                        }
                        Tube(a,new Vector3(8.02f*s,.174f,q+.881f),.052f,hose);
                    }
                }
                // Signal towers face the centre berth without narrowing it.
                float x=8.167f*s;
                foreach(float z in new[]{-8.76f,8.76f})
                {
                    Box(x,.32f,z,.39f,1.698f,.31f,black);
                    for(int row=0;row<5;row++)
                    {
                        float h=.32f+(row-2)*.288f;
                        Box(x,h,z,.424f,.227f,.336f,shadow);
                        Box(x,h,z,.441f,.173f,.353f,black,2);
                    }
                }
                // End galleries and deep threshold trim, visible from below.
                Box(0,2.846f,30.763f*s,4.76f,1.24f,.276f,shadow);
                Face(new Vector3(0,2.846f,30.615f*s),s*X*4.54f,Y*1.125f,End(s>0?0:1));
                Face(new Vector3(0,1.29f,30.64f*s),s*X*1.45f,Y*.684f,exit);
                for(int j=-1;j<=1;j+=2)
                {
                    Box(j*4.875f,2.902f,30.765f*s,3.61f,.89f,.276f,slate);
                    Face(new Vector3(j*4.875f,2.902f,30.613f*s),s*X*3.5f,Y*.785f,Lane(side));
                    Box(j*7.44f,-.163f,30.68f*s,1.24f,3.81f,.46f,rail);
                    Face(new Vector3(j*7.44f,-.163f,30.439f*s),s*X*1.132f,Y*1.927f,locker);
                    Face(new Vector3(j*7.44f,1.264f,30.439f*s),s*X*1.133f,Y*.514f,access);
                    Face(new Vector3(j*7.44f,-1.416f,30.439f*s),s*X*1.101f,Y*.292f,warning);
                }
                Box(0,-4.517f,18.05f*s,17.4f,1.087f,.294f,shadow);
                Face(new Vector3(0,-4.517f,17.895f*s),s*X*3.792f,Y*.959f,Lane(side));
                for(int j=-1;j<=1;j+=2)
                {
                    Face(new Vector3(4.3f*j,-4.483f,17.895f*s),s*X*3.98f,Y*.56f,j>0?caution:keepClear);
                    Face(new Vector3(7.43f*j,-4.483f,17.895f*s),s*X*1.925f,Y*.557f,bands);
                    Box(2.09f*j,-4.517f,17.859f*s,.177f,.874f,.087f,black,2);
                }
                // Signs flank the pressure lines, above the travelling bridge.
                for(int j=-1;j<=1;j+=2)
                {
                    float signX=2.18f*j;
                    Box(signX,3.282f,10.14f*s,1.991f,.69f,.562f,shadow);
                    var plate=j==s?End(s>0?0:1):Lane(side);
                    Face(new Vector3(signX,3.282f,9.852f*s),X*1.755f*s,Y*.529f,plate);
                    Box(j*1.259f,3.282f,9.813f*s,.077f,.502f,.115f,black,2);
                    Box(j*3.101f,3.282f,9.813f*s,.077f,.502f,.115f,black,2);
                }
            }
        }
    }
}
