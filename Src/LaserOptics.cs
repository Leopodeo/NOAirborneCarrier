using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Keep the fire-control transform directly under the fixed mounting
    // flange. Only the bearing and fork follow the director's azimuth.
    public sealed class LaserFork:MonoBehaviour
    {
        public Transform axis;
        void LateUpdate()
        {
            if(!axis)return;
            var up=transform.parent.up;
            var forward=Vector3.Cross(axis.right,up);
            if(forward.sqrMagnitude>.001f)
                transform.rotation=Quaternion.LookRotation(forward,up);
        }
    }

    internal static class LaserOptics
    {
        const int Skin=0,Iron=1,Steel=2,Black=3,Window=4,Coating=5,Mark=6;
        static readonly Quaternion Top=Quaternion.Euler(-90,0,0);
        static readonly Quaternion Back=Quaternion.Euler(0,180,0);
        static readonly Quaternion Front=Quaternion.identity;

        internal static void Fit(Transform root,Transform bow,out Transform dorsal,out Transform ventral)
        {
            var top=Seat(root,"Dorsal",new Vector3(0,10.95f,35),false);
            var bottom=Seat(bow,"Ventral",new Vector3(0,-6.07f,47),true);
            dorsal=Director(top);ventral=Director(bottom);
            if(Assets.NoGraphics)return;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader)return;
            Material Finish(string label,Color c,float metal,float smooth,int map=-1)
            {
                var m=new Material(shader){name="AC-91 / HEL "+label};
                m.SetColor("_BaseColor",c);
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Smoothness",smooth);
                if(map>=0)EquipFinish.Apply(m,map);
                return m;
            }
            var surfaces=new[]{
                Finish("shroud",Color.white,.19f,.32f,0),
                Finish("gimbal",Color.white,.28f,.33f,1),
                Finish("retaining rings",Color.white,.57f,.44f,2),
                Finish("light traps",new Color(.024f,.03f,.035f),.08f,.23f),
                Finish("germanium",new Color(.038f,.072f,.079f),.52f,.72f),
                Finish("optical coating",new Color(.072f,.088f,.118f),.49f,.69f),
                Finish("safety lacquer",new Color(.58f,.39f,.17f),.08f,.29f)
            };
            var foot=new Shell();
            foot.Frame(Vector3.zero,Top);
            // The skirt sinks into the crown of the exported pressure hull.
            // The ventral skirt ends ahead of the path of the nose gear.
            foot.Loft(Skin,(2.06f,2.4f,.78f,-.58f),(2.06f,2.4f,.78f,-.19f),
                (1.76f,1.9f,.74f,.154f),(1.72f,1.84f,.72f,.18f));
            foot.Plate(Iron,0,0,.191f,1.69f,1.8f,.014f,.71f);
            foot.Plate(Skin,0,0,.217f,1.655f,1.764f,.018f,.71f);
            foot.Hub(Iron,0,0,.232f,1.51f,.076f,40);
            foot.Hub(Steel,0,0,.304f,1.454f,.037f,40);
            foot.Hub(Black,0,0,.34f,1.36f,.044f,40);
            for(int j=0;j<20;j++)
            {
                float a=j*PI*.1f;
                foot.Rivet(1.569f*Cos(a),1.569f*Sin(a),.235f,.029f);
            }
            foreach(int s in new[]{-1,1})
            {
                foot.Plate(Iron,0,s*1.63f,.238f,.48f,.071f,.007f,.022f);
                for(int k=-6;k<=6;k++)
                    foot.Plate(Steel,.068f*k,s*1.63f,.252f,.011f,.057f,.01f,.005f);
            }
            foot.Install("Laser / pressure flange",surfaces,top,bottom);

            var fork=new Shell();
            fork.Frame(Vector3.zero,Top);
            fork.Hub(Iron,0,0,.38f,1.345f,.115f,40);
            fork.Hub(Steel,0,0,.493f,1.29f,.024f,40);
            fork.Hub(Iron,0,0,.517f,1.26f,.04f,40);
            foreach(int sign in new[]{-1,1})
            {
                // Outboard face of each trunnion. The local X axis is chordwise.
                fork.Frame(new Vector3(0,1.42f,0),Quaternion.Euler(0,sign*90,0));
                fork.Hub(Black,0,0,.83f,.294f,.19f,28);
                fork.Hub(Steel,0,0,.898f,.336f,.05f,28);
                fork.Plate(Iron,0,-.32f,1.09f,.47f,.69f,.138f,.245f,.025f);
                fork.Plate(Skin,0,-.30f,1.165f,.451f,.664f,.105f,.226f,.036f);
                fork.Hub(Iron,0,0,1.264f,.306f,.034f,24);
                fork.Hub(Steel,0,0,1.296f,.266f,.03f,24);
                fork.Hub(Skin,0,0,1.324f,.202f,.023f,12);
                for(int i=0;i<8;i++)fork.Rivet(.231f*Cos(i*PI/4),.231f*Sin(i*PI/4),1.326f,.016f);
                fork.Plate(Iron,0,-.51f,1.272f,.26f,.103f,.009f,.023f);
                for(int i=-3;i<=3;i++)
                    fork.Plate(Steel,i*.066f,-.51f,1.287f,.011f,.09f,.011f,.004f);
                fork.Plate(Mark,0,-.71f,1.274f,.128f,.021f,.005f,.006f);
            }
            fork.Install("Laser / azimuth fork",surfaces,Follower(dorsal),Follower(ventral));

            var head=new Shell();
            head.Frame(Vector3.zero,Front);
            // A polygonal rear cover clears the bearing even at full elevation.
            head.Loft(Skin,(.68f,.324f,.12f,-.695f),(.82f,.47f,.156f,-.478f),
                (.847f,.488f,.164f,.415f),(.80f,.442f,.142f,.585f));
            head.Plate(Iron,0,0,.586f,.793f,.435f,.032f,.139f,.012f);
            head.Plate(Skin,0,0,.639f,.755f,.413f,.032f,.123f,.019f);
            // Recessed black optical bench under the brow. Three independent
            // windows, each protected by a stepped lip and a replaceable mask.
            head.Plate(Iron,0,0,.678f,.681f,.294f,.023f,.069f,.014f);
            head.Plate(Black,0,0,.705f,.65f,.265f,.012f,.056f);
            head.Plate(Skin,0,.335f,.743f,.699f,.043f,.132f,.022f,.016f);
            head.Plate(Iron,0,.29f,.762f,.661f,.009f,.096f,.005f);
            head.Plate(Steel,0,-.31f,.705f,.618f,.018f,.058f,.012f);
            head.Hub(Steel,0,0,.713f,.232f,.031f,8);
            head.Hub(Black,0,0,.742f,.207f,.027f,16);
            head.Hub(Window,0,0,.768f,.145f,.006f,24);
            head.Lip(Iron,0,0,.765f,.208f,.15f,.063f,16);
            head.Lip(Steel,0,0,.823f,.202f,.186f,.009f,16);
            head.Plate(Steel,.44f,.035f,.73f,.155f,.144f,.02f,.026f,.008f);
            head.Plate(Black,.44f,.035f,.756f,.14f,.127f,.013f,.02f);
            head.Plate(Coating,.44f,.035f,.771f,.111f,.092f,.004f,.013f);
            for(int k=0;k<2;k++)
            {
                float x=-.553f+.197f*k;
                head.Hub(Steel,x,.064f,.713f,.088f,.045f,12);
                head.Hub(Black,x,.064f,.757f,.077f,.012f,12);
                head.Hub(k==0?Window:Coating,x,.064f,.768f,.055f,.005f,16);
            }
            head.Plate(Iron,-.454f,-.119f,.73f,.174f,.049f,.018f,.013f);
            head.Plate(Window,-.454f,-.119f,.752f,.14f,.024f,.005f,.007f);
            for(int i=0;i<5;i++)head.Plate(Iron,.342f+i*.052f,-.172f,.729f,.012f,.035f,.014f,.005f);
            foreach(int s in new[]{-1,1})
            {
                for(int i=-1;i<=1;i++)head.Rivet(s*.72f,i*.18f,.671f,.017f);
                head.Rivet(s*.53f,-.365f,.671f,.015f);
                head.Plate(Steel,s*.665f,.262f,.746f,.028f,.06f,.091f,.016f,.008f);
            }
            head.Frame(Vector3.zero,Top);
            head.Plate(Iron,0,.009f,.481f,.61f,.395f,.012f,.065f);
            head.Plate(Skin,0,.009f,.496f,.591f,.377f,.009f,.056f);
            for(int s=-1;s<=1;s+=2)
            {
                head.Plate(Black,s*.34f,.106f,.51f,.18f,.215f,.006f,.028f);
                for(int j=0;j<7;j++)
                    head.Plate(Steel,s*.34f,-.078f+j*.059f,.531f,.165f,.012f,.017f,.008f);
                head.Rivet(s*.533f,.32f,.505f,.017f);
                head.Rivet(s*.533f,-.31f,.505f,.017f);
            }
            head.Plate(Iron,0,-.235f,.508f,.215f,.049f,.004f,.009f);
            head.Plate(Mark,-.144f,-.235f,.513f,.04f,.035f,.003f,.006f);
            head.Frame(Vector3.zero,Back);
            head.Plate(Iron,0,0,.702f,.61f,.264f,.015f,.074f);
            for(int s=-1;s<=1;s+=2)
            {
                head.Plate(Black,s*.289f,0,.721f,.251f,.2f,.009f,.033f);
                for(int j=-3;j<=3;j++)head.Plate(Steel,s*.289f,j*.055f,.736f,.217f,.009f,.011f,.006f);
            }
            head.Install("Laser / stabilized optical bench",surfaces,dorsal,ventral);
        }
        static Transform Seat(Transform parent,string label,Vector3 position,bool inverted)
        {
            var socket=Native.Point(parent,label+" HEL / mounting flange",position);
            socket.rotation=inverted?Quaternion.Euler(0,0,180):Quaternion.identity;
            return socket;
        }
        static Transform Director(Transform socket)
        {
            var head=new GameObject("HEL / optical axis"){layer=socket.gameObject.layer}.transform;
            head.SetParent(socket,false);
            head.localPosition=new Vector3(0,1.42f,0);
            head.localRotation=Quaternion.Euler(-19,0,0);
            return head;
        }
        static Transform Follower(Transform axis)
        {
            var item=new GameObject("HEL / azimuth drive"){layer=axis.gameObject.layer};
            item.transform.SetParent(axis.parent,false);
            item.AddComponent<LaserFork>().axis=axis;
            return item.transform;
        }

        // Separate face vertices give crisp light breaks along the machined
        // edges. Each complete subassembly shares one mesh between stations.
        sealed class Shell
        {
            readonly List<Vector3> vertices=new List<Vector3>();
            readonly List<int>[] triangles=new List<int>[7];
            Quaternion frame;
            Vector3 origin;
            internal void Frame(Vector3 p,Quaternion q){origin=p;frame=q;}
            Vector3 Point(float x,float y,float z)=>origin+frame*new Vector3(x,y,z);
            int Add(int slot,Vector3 p)
            {
                if(triangles[slot]==null)triangles[slot]=new List<int>();
                vertices.Add(p);
                return vertices.Count-1;
            }
            void Quad(int slot,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int i=Add(slot,a);
                vertices.Add(b);vertices.Add(c);vertices.Add(d);
                var t=triangles[slot];
                t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);
            }
            void Cap(int slot,Vector3[] ring,bool reverse)
            {
                int k=Add(slot,ring[0]);
                for(int j=1;j<ring.Length;j++)vertices.Add(ring[j]);
                for(int j=2;j<ring.Length;j++)
                {
                    triangles[slot].Add(k);
                    triangles[slot].Add(k+j-(reverse?0:1));
                    triangles[slot].Add(k+j-(reverse?1:0));
                }
            }
            void Join(int slot,Vector3[] a,Vector3[] b)
            {
                for(int i=0;i<a.Length;i++)
                {
                    int j=(i+1)%a.Length;
                    Quad(slot,a[i],a[j],b[j],b[i]);
                }
            }
            internal void Loft(int slot,params (float w,float h,float cut,float z)[] profile)
            {
                Vector3[] prev=null;
                foreach(var (w,h,c,z) in profile)
                {
                    var r=new[]{Point(-w+c,-h,z),Point(w-c,-h,z),Point(w,-h+c,z),Point(w,h-c,z),
                        Point(w-c,h,z),Point(-w+c,h,z),Point(-w,h-c,z),Point(-w,-h+c,z)};
                    if(prev==null)Cap(slot,r,true);else Join(slot,prev,r);
                    prev=r;
                }
                Cap(slot,prev,false);
            }
            internal void Plate(int slot,float x,float y,float z,float w,float h,float d,float corner,float bevel=0)
            {
                var p=origin;origin=Point(x,y,z);
                if(bevel>0)Loft(slot,(w,h,corner,-d),(w,h,corner,d-bevel),(w-bevel,h-bevel,corner*.82f,d));
                else Loft(slot,(w,h,corner,-d),(w,h,corner,d));
                origin=p;
            }
            Vector3[] Circle(float x,float y,float z,float r,int n)
            {
                var ring=new Vector3[n];
                for(int i=0;i<n;i++)
                {
                    float a=PI*(2*i+1)/n;
                    ring[i]=Point(x+r*Cos(a),y+r*Sin(a),z);
                }
                return ring;
            }
            internal void Hub(int slot,float x,float y,float z,float r,float d,int n)
            {
                var a=Circle(x,y,z,r,n);var b=Circle(x,y,z+d,r,n);
                Join(slot,a,b);Cap(slot,b,false);
            }
            internal void Lip(int slot,float x,float y,float z,float r,float hole,float d,int n)
            {
                var b=Circle(x,y,z+d,r,n);var c=Circle(x,y,z+d,hole,n);
                Join(slot,Circle(x,y,z,r,n),b);Join(slot,b,c);Join(slot,c,Circle(x,y,z,hole,n));
            }
            internal void Rivet(float x,float y,float z,float r)
            {
                Hub(Iron,x,y,z,r*1.28f,.004f,10);
                Hub(Steel,x,y,z+.003f,r,.009f,6);
                Hub(Black,x,y,z+.012f,r*.43f,.002f,6);
            }
            internal void Install(string name,Material[] materials,params Transform[] sockets)
            {
                var mesh=new Mesh{name="AC-91 / "+name};
                mesh.SetVertices(vertices);
                var used=new List<Material>();
                for(int i=0;i<triangles.Length;i++)if(triangles[i]!=null)used.Add(materials[i]);
                mesh.subMeshCount=used.Count;
                int index=0;
                foreach(var tri in triangles)if(tri!=null)mesh.SetTriangles(tri,index++,false);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                EquipFinish.Map(mesh);
                mesh.UploadMeshData(true);
                foreach(var socket in sockets)
                {
                    var item=new GameObject(name){layer=socket.gameObject.layer};
                    item.transform.SetParent(socket,false);
                    item.AddComponent<MeshFilter>().sharedMesh=mesh;
                    item.AddComponent<MeshRenderer>().sharedMaterials=used.ToArray();
                }
            }
        }
    }
}
