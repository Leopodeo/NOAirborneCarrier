using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class CramBattery
    {
        // All four heads share five original meshes. The inner trunnion and
        // barrel cluster rotate independently about their mechanical centres.
        sealed class Housing
        {
            static readonly Vector3 O=Vector3.zero,X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
            readonly Material[] paint;
            readonly Mesh plate,turntable,pod,drum,flash;

            internal Housing()
            {
                var shader=Shader.Find("Universal Render Pipeline/Lit");
                Material Finish(string name,Color colour,float metal,float smooth)
                {
                    var mat=new Material(shader){name="AC-91 C-RAM / "+name};
                    mat.SetColor("_BaseColor",colour);mat.SetFloat("_Metallic",metal);
                    mat.SetFloat("_Smoothness",smooth);
                    return mat;
                }
                paint=new[]{
                    Finish("Weather shield",new Color(.31f,.365f,.389f),.28f,.41f),
                    Finish("Graphite",new Color(.041f,.052f,.06f),.61f,.48f),
                    Finish("Barrel lands",new Color(.132f,.15f,.161f),.74f,.52f),
                    Finish("Sensor glass",new Color(.014f,.085f,.115f),.38f,.84f),
                    Finish("Bore",new Color(.002f,.002f,.002f),.01f,.03f),
                    Finish("Flash",Color.white,0,0)};
                for(int i=0;i<3;i++)EquipFinish.Apply(paint[i],i);
                paint[5].EnableKeyword("_EMISSION");paint[5].SetColor("_EmissionColor",new Color(15,4.7f,.5f));

                var part=new Shape();
                // The deck skirt, rotating gear race and cover are separate
                // pieces with real steps, fasteners and a witness scale.
                part.Cone(0,-.29f,.117f,1.98f,1.82f,48);
                part.Cone(1,.117f,.136f,1.812f,1.807f,48);
                part.Cone(0,.136f,.19f,1.80f,1.76f,48);
                part.Cone(1,.19f,.32f,1.64f,1.63f,48);
                part.Cone(2,.243f,.278f,1.659f,1.659f,48);
                part.Cone(2,.31f,.42f,1.61f,1.54f,48);
                for(int i=0;i<32;i++)
                {
                    var r=Quaternion.Euler(0,11.25f*i,0);
                    var seat=r*Z*1.693f;
                    part.Disc(1,seat+Y*.193f,Y,.044f,10);
                    part.Cone(2,.194f,.21f,.028f,.025f,6,seat);
                    if((i&3)==0)part.Box(1,r*Z*1.847f+Y*.059f,new Vector3(.012f,.114f,.041f),r*Quaternion.Euler(-21,0,0));
                }
                plate=part.Bake("Seat");

                part.Cone(0,.39f,.551f,1.53f,1.451f,48);
                part.Cone(1,.551f,.566f,1.45f,1.442f,48);
                part.Cone(0,.566f,.661f,1.437f,1.382f,48);
                for(int i=0;i<36;i++)
                {
                    var r=Quaternion.Euler(0,i*10,0);
                    part.Disc(2,r*Z*1.321f+Y*.664f,Y,.019f,8);
                    part.Box(1,r*Z*1.49f+Y*.485f,new Vector3(.015f,i%3==0?.104f:.05f,.015f),r*Quaternion.Euler(-26,0,0));
                }
                foreach(int sign in new[]{-1,1})
                {
                    var outboard=sign*X;
                    var offset=outboard*.843f-Z*.09f;
                    // Chamfered side armour with lid gasket, separate top
                    // inspection cover, hinge strap and captive screw heads.
                    part.Cast(2,offset,.62f,.718f,.45f,.417f,.91f,.86f);
                    part.Cast(0,offset,.718f,1.525f,.417f,.417f,.86f,.86f);
                    part.Cast(1,offset,1.525f,1.54f,.416f,.416f,.857f,.857f);
                    part.Cast(0,offset,1.54f,1.74f,.416f,.31f,.857f,.71f);
                    part.Cast(1,offset,1.74f,1.75f,.273f,.273f,.61f,.61f);
                    part.Cast(0,offset,1.75f,1.759f,.258f,.258f,.595f,.595f);
                    for(int i=0;i<4;i++)
                    {
                        float z=i*.32f-.48f;
                        foreach(int j in new[]{-1,1})
                            part.Disc(2,offset+X*(j*.208f)+Y*1.761f+Z*z,Y,.016f,6);
                    }
                    part.Box(2,offset+Z*.38f+Y*1.768f,new Vector3(.17f,.023f,.057f));
                    // Two deep radiator grilles with individual angled slats.
                    var nose=offset+Z*.868f+Y*1.11f;
                    part.Box(2,nose,new Vector3(.394f,.573f,.022f));
                    part.Box(4,nose+Z*.013f,new Vector3(.348f,.525f,.011f));
                    for(int i=-3;i<=3;i++)
                        part.Box(2,nose+Y*(i*.069f)+Z*.033f,new Vector3(.343f,.029f,.054f),Quaternion.Euler(29,0,0));
                    foreach(int edge in new[]{-1,1})
                    {
                        var loc=offset+outboard*.421f+Z*(edge*.423f)+Y*1.112f;
                        part.Box(1,loc,new Vector3(.012f,.647f,.311f));
                        part.Box(0,loc+outboard*.01f,new Vector3(.018f,.618f,.285f));
                        for(int k=0;k<6;k++)
                            part.Disc(2,loc+outboard*.022f+Z*(k%2==0?-.103f:.103f)+Y*((k/2-1)*.243f),outboard,.014f,6);
                        // Stencilled lifting arrow, two specification lines.
                        var tag=loc+outboard*.023f;
                        part.Box(2,tag+Y*.132f,new Vector3(.004f,.084f,.018f));
                        for(int k=0;k<2;k++)
                            part.Box(2,tag+Y*.154f+Z*(k==0?.019f:-.019f),new Vector3(.004f,.058f,.014f),Quaternion.Euler(k==0?-43:43,0,0));
                        for(int k=0;k<3;k++)part.Box(2,tag-Y*(.039f+k*.031f),new Vector3(.004f,.014f,.168f-k*.032f));
                    }
                    var axis=Y*1.29f;
                    part.Cone(1,1.234f,1.28f,.33f,.328f,28,axis,1,outboard);
                    part.Cone(2,1.28f,1.34f,.304f,.273f,28,axis,1,outboard);
                    part.Cone(0,1.34f,1.35f,.254f,.25f,28,axis,1,outboard);
                    part.Cone(1,1.35f,1.37f,.153f,.144f,24,axis,1,outboard);
                    part.Cone(2,1.37f,1.39f,.126f,.107f,12,axis,1,outboard);
                    for(int j=0;j<10;j++)
                    {
                        var screw=axis+Quaternion.AngleAxis(j*36,X)*Y*.204f;
                        part.Cone(2,1.35f,1.368f,.022f,.019f,6,screw,1,outboard);
                    }
                }
                part.Box(2,Y*.84f-Z*1.07f,new Vector3(1.05f,.52f,.45f));
                for(int i=-3;i<=3;i++)part.Box(1,Y*.84f-Z*1.30f+X*(i*.117f),new Vector3(.053f,.38f,.03f));
                turntable=part.Bake("Traverse");

                part.Cone(0,-.88f,.52f,.504f,.458f,16,O,1,Z);
                part.Cone(1,.52f,.68f,.41f,.39f,24,O,1,Z);
                part.Cone(2,.68f,.79f,.38f,.34f,24,O,1,Z);
                part.Cone(4,.79f,.795f,.296f,.29f,24,O,1,Z);
                for(int i=0;i<12;i++)
                {
                    var screw=Quaternion.AngleAxis(30*i,Z)*Y*.406f;
                    part.Disc(2,screw+Z*.525f,Z,.017f,6);
                }
                // Independent sight pack, recessed behind a glare hood.
                part.Cast(0,-Z*.072f,.372f,.66f,.324f,.324f,.453f,.453f);
                part.Cast(2,-Z*.072f,.66f,.68f,.323f,.318f,.45f,.45f);
                part.Cast(0,-Z*.05f,.68f,.734f,.319f,.265f,.485f,.434f);
                part.Box(1,Y*.537f+Z*.384f,new Vector3(.467f,.237f,.016f));
                foreach(float x in new[]{-.11f,.121f})
                {
                    var lens=Y*.54f+X*x;
                    float r=x<0?.108f:.079f;
                    part.Cone(2,.389f,.419f,r,r*.9f,18,lens,1,Z);
                    part.Cone(4,.419f,.422f,.84f*r,.84f*r,18,lens,1,Z);
                    part.Cone(3,.422f,.426f,.709f*r,.703f*r,18,lens,1,Z);
                }
                pod=part.Bake("Breech");

                for(int i=0;i<6;i++)
                {
                    var offset=Quaternion.Euler(0,0,60*i)*Y*.19f;
                    part.Cone(1,.76f,3.292f,.075f,.058f,16,offset,1,Z);
                    part.Cone(2,3.28f,3.313f,.069f,.071f,16,offset,1,Z);
                    part.Tube(offset,3.313f,3.415f,.066f,.047f,1);
                    part.Tube(offset,3.415f,3.45f,.071f,.047f,2);
                    part.Disc(4,offset+Z*3.314f,Z,.0475f,16);
                }
                foreach(float z in new[]{.81f,1.57f,2.51f,3.116f})
                {
                    part.Cone(2,z,z+.104f,.284f,.284f,32,O,1,Z);
                    part.Cone(1,z+.021f,z+.083f,.292f,.292f,32,O,1,Z);
                    for(int i=0;i<6;i++)
                    {
                        var seat=Quaternion.Euler(0,0,30+60*i)*Y*.18f;
                        part.Disc(4,seat+Z*(z+.107f),Z,.036f,10);
                        part.Disc(2,seat+Z*(z+.11f),Z,.022f,6);
                    }
                }
                part.Cone(1,3.22f,3.245f,.106f,.095f,12,O,1,Z);
                part.Disc(4,Z*3.248f,Z,.074f,12);
                drum=part.Bake("Rotor");
                part.Cone(5,0,.26f,.11f,.36f,7,O,1,Z);
                part.Cone(5,.26f,1.33f,.36f,.012f,7,O,1,Z);
                flash=part.Bake("Blast");
            }

            MeshRenderer Fit(Transform node,Mesh mesh,params int[] indices)
            {
                var materials=new Material[indices.Length];
                for(int i=0;i<indices.Length;i++)materials[i]=paint[indices[i]];
                node.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var surface=node.gameObject.AddComponent<MeshRenderer>();
                surface.sharedMaterials=materials;
                return surface;
            }

            internal void Assemble(Mount m)
            {
                Fit(m.foundation,plate,0,1,2);
                Fit(m.ring,turntable,0,1,2,4);
                Fit(m.cradle,pod,0,1,2,3,4);
                Fit(m.rotor,drum,1,2,4);
                m.flare=Fit(m.muzzle,flash,5);
                m.flare.enabled=false;
                m.flare.shadowCastingMode=ShadowCastingMode.Off;
                m.report=m.cradle.gameObject.AddComponent<AudioSource>();
                m.report.playOnAwake=false;m.report.spatialBlend=1;
                m.report.minDistance=58;m.report.maxDistance=4200;
                m.report.rolloffMode=AudioRolloffMode.Logarithmic;
                m.report.dopplerLevel=.55f;m.report.priority=110;
            }

            sealed class Shape
            {
                readonly List<Vector3> vertices=new List<Vector3>();
                readonly SortedDictionary<int,List<int>> faces=new SortedDictionary<int,List<int>>();
                void Quad(int material,Vector3 a,Vector3 b,Vector3 c,Vector3 d)
                {
                    if(!faces.TryGetValue(material,out var list))faces[material]=list=new List<int>();
                    int i=vertices.Count;
                    vertices.Add(a);vertices.Add(b);vertices.Add(c);vertices.Add(d);
                    list.Add(i);list.Add(i+1);list.Add(i+2);
                    if(c!=d){list.Add(i);list.Add(i+2);list.Add(i+3);}
                }
                internal void Cone(int material,float y0,float y1,float r0,float r1,int sides,
                    Vector3 origin=default,float scale=1,Vector3 axis=default)
                {
                    var rotation=axis==default?Quaternion.identity:Quaternion.FromToRotation(Y,axis);
                    var bottom=origin+rotation*(Y*y0);
                    var top=origin+rotation*(Y*y1);
                    Vector3 Offset(int index)
                    {
                        float angle=index*2*PI/sides;
                        return rotation*(X*Sin(angle)+Z*(Cos(angle)*scale));
                    }
                    for(int i=0;i<sides;i++)
                    {
                        var a=Offset(i);var b=Offset(i+1);
                        Quad(material,bottom+a*r0,bottom+b*r0,top+b*r1,top+a*r1);
                        Quad(material,top,top+a*r1,top+b*r1,top+b*r1);
                        Quad(material,bottom,bottom+b*r0,bottom+a*r0,bottom+a*r0);
                    }
                }
                internal void Disc(int material,Vector3 c,Vector3 n,float radius,int sides)
                {
                    var r=Quaternion.FromToRotation(Z,n);
                    Vector3 At(int j)=>c+r*(radius*(X*Cos(j*2*PI/sides)+Y*Sin(j*2*PI/sides)));
                    for(int i=0;i<sides;i++)Quad(material,c,At(i),At(i+1),At(i+1));
                }
                // Visible metal lip and inner wall. No cap at the muzzle.
                internal void Tube(Vector3 center,float z0,float z1,float outer,float inner,int material)
                {
                    var near=center+Z*z1;var far=center+Z*z0;
                    for(int i=0;i<16;i++)
                    {
                        var a=Quaternion.AngleAxis(22.5f*i,Z)*X;
                        var b=Quaternion.AngleAxis(22.5f*(i+1),Z)*X;
                        Quad(material,far+a*outer,far+b*outer,near+b*outer,near+a*outer);
                        Quad(4,far+b*inner,far+a*inner,near+a*inner,near+b*inner);
                        Quad(material,near+a*outer,near+b*outer,near+b*inner,near+a*inner);
                    }
                }
                internal void Cast(int material,Vector3 offset,float low,float high,float x0,float x1,float z0,float z1)
                {
                    Vector3 At(int i,float x,float z,float y)
                    {
                        float b=Min(x,z)*.35f;
                        i%=8;
                        bool outer=i==1||i==2||i==5||i==6;
                        return offset+new Vector3((i<4?1:-1)*(outer?x:x-b),y,
                            (i<2||i>5?1:-1)*(outer?z-b:z));
                    }
                    for(int i=0;i<8;i++)
                    {
                        var a=At(i,x0,z0,low);var b=At(i+1,x0,z0,low);
                        var c=At(i+1,x1,z1,high);var d=At(i,x1,z1,high);
                        Quad(material,a,b,c,d);
                        Quad(material,offset+Y*high,d,c,c);
                        Quad(material,offset+Y*low,b,a,a);
                    }
                }
                internal void Box(int material,Vector3 centre,Vector3 dimensions,Quaternion rotation=default)
                {
                    if(rotation.Equals(default(Quaternion)))rotation=Quaternion.identity;
                    var x=rotation*X*(dimensions.x*.5f);
                    var y=rotation*Y*(dimensions.y*.5f);
                    var z=rotation*Z*(dimensions.z*.5f);
                    void Pair(Vector3 u,Vector3 v,Vector3 n)
                    {
                        var p=centre+n;
                        Quad(material,p-u-v,p+u-v,p+u+v,p-u+v);
                        p=centre-n;
                        Quad(material,p-u-v,p-u+v,p+u+v,p+u-v);
                    }
                    Pair(x,y,z);Pair(z,x,y);Pair(y,z,x);
                }
                internal Mesh Bake(string name)
                {
                    var result=new Mesh{name="AC-91 / C-RAM "+name};
                    result.SetVertices(vertices);result.subMeshCount=faces.Count;
                    int slot=0;
                    foreach(var list in faces.Values)result.SetTriangles(list,slot++,false);
                    result.RecalculateBounds();result.RecalculateNormals();
                    EquipFinish.Map(result);
                    result.UploadMeshData(true);
                    vertices.Clear();faces.Clear();
                    return result;
                }
            }
        }
    }
}
