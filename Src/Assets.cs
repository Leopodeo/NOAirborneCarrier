using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Newtonsoft.Json.Linq;
using Object=UnityEngine.Object;

namespace AirborneCarrier
{
    // Geometry is in metres, with +Z toward the nose. Animation samples are in
    // aircraft coordinates, relative to the cruise pose of each local mesh.
    internal static partial class Assets
    {
        internal sealed class Section
        {
            public string key,parent,role;
            public Vector3 pivot;
        }
        internal sealed class Shape
        {
            public string name,part,group,follows;
            public Vector3 center,axis;
            public float radius;
            public Mesh regular,torn;
            public Material[] materials;
            public bool hull,coating;
            public Pose[] keys;
        }
        internal static readonly Dictionary<string,Vector3> Anchors=new Dictionary<string,Vector3>();
        internal static readonly List<Section> Sections=new List<Section>();
        internal static readonly List<Shape> Shapes=new List<Shape>();
        internal static readonly Dictionary<string,Texture2D> Paint=new Dictionary<string,Texture2D>();
        internal static Sprite Symbol;
        // Unity's null device keeps the shader names and material slots
        // but drops shader properties. This can precede GameManager startup.
        internal static bool NoGraphics=>SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null;
        internal static Material SkinSample;
        internal static string DirectoryPath=>Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        static BinaryReader Open(string file,string tag)
        {
            var stream=new BinaryReader(File.OpenRead(Path.Combine(DirectoryPath,file)));
            if(Encoding.ASCII.GetString(stream.ReadBytes(8))!=tag)
            {stream.Dispose();throw new InvalidDataException("Incorrect format for "+file);}
            return stream;
        }
        static string ReadName(BinaryReader br,int limit)
        {
            int length=br.ReadInt32();
            if(length<0||length>limit)throw new InvalidDataException("Invalid header length");
            return Encoding.UTF8.GetString(br.ReadBytes(length));
        }
        internal static Vector3 Vec(JToken a)=>new Vector3((float)a[0],(float)a[1],(float)a[2]);
        static Pose ReadPose(JToken j)=>new Pose(Vec(j),new Quaternion((float)j[3],(float)j[4],(float)j[5],(float)j[6]));
        static Vector3 Read3(BinaryReader br)=>new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());
        internal static long mapBytes;
        static void LoadMaps(string path="Palisade.paint",int expected=48,HashSet<string> required=null)
        {
            using(var br=Open(path,"AC91BC01"))
            {
                int count=br.ReadInt32();
                if(count!=expected)throw new InvalidDataException("Incomplete Palisade maps");
                var block=new byte[32768];
                for(int i=0;i<count;i++)
                {
                    string name=ReadName(br,128);
                    int width=br.ReadInt32(),height=br.ReadInt32();
                    bool normal=br.ReadInt32()!=0,linear=br.ReadInt32()!=0;
                    int size=br.ReadInt32(),zip=br.ReadInt32();
                    if(width<1||height<1||width>4096||height>4096||size<1||size>24000000||zip<1||zip>24000000)throw new InvalidDataException(name);
                    if(required!=null&&!required.Contains(name)){br.BaseStream.Position+=zip;continue;}
                    if(NoGraphics){br.BaseStream.Position+=zip;Paint[name]=null;continue;}
                    // BC5 and BC7 both use 16 bytes per 4 x 4 block. Drop
                    // complete high-resolution levels while inflating so the
                    // unused levels never require a CPU or GPU texture.
                    int skip=0;
                    while(Math.Max(width,height)>Plugin.TextureLimit.Value)
                    {
                        skip+=(width+3)/4*((height+3)/4)*16;
                        width=Math.Max(width/2,1);height=Math.Max(height/2,1);
                    }
                    var texture=new Texture2D(width,height,normal?TextureFormat.BC5:TextureFormat.BC7,true,linear);
                    texture.name="AC91 "+name;
                    texture.filterMode=FilterMode.Trilinear;
                    texture.anisoLevel=6;
                    texture.wrapMode=name.StartsWith("Lining")||name.StartsWith("Machinery")?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                    var dest=texture.GetRawTextureData<byte>();
                    if(dest.Length+skip!=size)throw new InvalidDataException("Unexpected mip size of "+name);
                    long end=br.BaseStream.Position+zip;
                    using(var inflater=new DeflateStream(br.BaseStream,CompressionMode.Decompress,true))
                    {
                        int n=0;
                        while(n<size)
                        {
                            int read=inflater.Read(block,0,Math.Min(block.Length,size-n));
                            if(read==0)throw new EndOfStreamException(name);
                            int from=Math.Max(skip-n,0);
                            if(from<read)Unity.Collections.NativeArray<byte>.Copy(block,from,dest,Math.Max(0,n-skip),read-from);
                            n+=read;
                        }
                    }
                    br.BaseStream.Position=end;
                    mapBytes+=dest.Length;
                    texture.Apply(false,true);
                    Paint.Add(name,texture);
                }
            }
        }
        static Material BuildMaterial(JToken j,Shader lit)
        {
            string skin=(string)j["skin"];
            string name=(string)j["name"];
            // Preserve slot identity, shape names and skin classification for
            // damage and simulation. The rendered path still validates every map.
            if(NoGraphics)return string.IsNullOrEmpty(skin)
                ?new Material(lit){name="AC-91 "+name}
                :new Material(SkinSample.shader){name="AC-91 "+skin};
            if(!string.IsNullOrEmpty(skin))
            {
                // Use the installed shader interface. Replace every aircraft image.
                var m=new Material(SkinSample.shader){name="AC-91 "+skin};
                foreach(string id in new[]{"_MetallicMultiplier","_DetailScale","_Glossiness","_NormalStrength","_Cutoff","_Smoothness"})
                    if(m.HasProperty(id))m.SetFloat(id,SkinSample.GetFloat(id));
                void Connect(string slot,string suffix)
                {
                    if(!m.HasProperty(slot))throw new MissingFieldException("Aircraft skin shader missing "+slot);
                    m.SetTexture(slot,Paint[skin+suffix]);
                }
                Connect("_Basecolor","_b");Connect("_Livery","_b");
                Connect("_Normal","_n");Connect("_Metallic","_m");
                Connect("_AO","_ao");Connect("_BasecolorDmg","_dmg_b");Connect("_NormalDmg","_dmg_n");
                if(m.HasProperty("_HitPoints"))m.SetFloat("_HitPoints",100f);
                return m;
            }
            var mat=new Material(lit){name="AC-91 "+name};
            var rgb=Vec(j["rgb"]);float emissive=(float)j["emit"];
            Color value=new Color(rgb.x,rgb.y,rgb.z);
            string image=j["images"].Any()?(string)j["images"][0]:null;
            bool print=image!=null && image!="Lining_b" && image!="Machinery_b";
            if(image!=null)
            {
                mat.SetTexture("_BaseMap",Paint[image]);
                if(print)value=Color.white;
                string normal=image.Replace("_b","_n");
                if(normal!=image&&Paint.TryGetValue(normal,out var detail))
                {
                    mat.EnableKeyword("_NORMALMAP");
                    mat.SetTexture("_BumpMap",detail);
                    mat.SetFloat("_BumpScale",image=="Machinery_b"?.38f:.84f);
                }
            }
            mat.SetColor("_BaseColor",value.gamma);
            mat.SetFloat("_Metallic",(float)j["metal"]);
            mat.SetFloat("_Smoothness",1f-(float)j["rough"]);
            if(emissive>0)
            {
                mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",value*emissive);
                if(print)mat.SetTexture("_EmissionMap",Paint[image]);
            }
            return mat;
        }
        static Shape ReadShape(JToken j,BinaryReader reader,Material[] table,long start)
        {
            var sh=new Shape{name=(string)j["name"],part=(string)j["id"],group=(string)j["col"],
                follows=(string)j["follows"],center=Vec(j["center"]),axis=Vec(j["axis"]),
                radius=(float)j["radius"],keys=j["poses"].Select(ReadPose).ToArray()};
            sh.hull=sh.group=="90";
            int n=(int)j["vertices"];
            if(n<=0||n>250000)throw new InvalidDataException(sh.name);
            var vertices=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];
            reader.BaseStream.Position=start+(int)j["offset"];
            for(int i=0;i<n;i++)
            {
                vertices[i]=Read3(reader);
                if(sh.hull)continue;
                normals[i]=Read3(reader);uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
            }
            Vector3[] fracture=null;
            if((bool)j["fracture"]){fracture=new Vector3[n];for(int i=0;i<n;i++)fracture[i]=Read3(reader);}
            int index=0;
            var mesh=new Mesh{name=sh.name,indexFormat=n>=65535?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.vertices=vertices;
            if(!sh.hull){mesh.normals=normals;mesh.uv=uv;}
            mesh.subMeshCount=j["faces"].Count();
            sh.materials=new Material[mesh.subMeshCount];
            foreach(var face in j["faces"])
            {
                int slot=(int)face["material"],count=(int)face["count"];
                if(count>1500000||count<3||count%3!=0)throw new InvalidDataException(sh.name);
                var triangles=new int[count];
                Buffer.BlockCopy(reader.ReadBytes(count*4),0,triangles,0,count*4);
                mesh.SetTriangles(triangles,index,false);
                if(!sh.hull)
                {
                    sh.materials[index]=table[slot];
                    sh.coating|=table[slot].shader==SkinSample.shader;
                }
                index++;
            }
            mesh.RecalculateBounds();
            if(!sh.hull)mesh.RecalculateTangents();
            sh.regular=mesh;
            if(fracture!=null)
            {
                sh.torn=Object.Instantiate(mesh);sh.torn.name=mesh.name+" fracture";
                sh.torn.vertices=fracture;sh.torn.RecalculateBounds();sh.torn.RecalculateTangents();
            }
            if(reader.BaseStream.Position-start!=(int)j["offset"]+(int)j["size"])throw new InvalidDataException(sh.name);
            return sh;
        }
        static Mesh Mirror(Mesh source,Mesh uvSource)
        {
            Mesh mesh=Object.Instantiate(source);
            var verts=mesh.vertices;var normal=mesh.normals;
            for(int i=0;i<verts.Length;i++){verts[i].x*=-1;normal[i].x*=-1;}
            mesh.vertices=verts;mesh.normals=normal;
            for(int i=0;i<mesh.subMeshCount;i++)
            {
                var t=mesh.GetTriangles(i);
                for(int k=0;k<t.Length;k+=3){int a=t[k];t[k]=t[k+2];t[k+2]=a;}
                mesh.SetTriangles(t,i,false);
            }
            // The opposite chart is independently unwrapped. Match vertices by geometric position.
            if(uvSource!=null)mesh.uv=uvSource.uv;
            mesh.RecalculateBounds();mesh.RecalculateTangents();return mesh;
        }
        static void MirrorBreaks()
        {
            foreach(var tag in new[]{"MID","OUT"})
            {
                var insert=Shapes.First(x=>x.part==tag+".S"&&x.group=="22");
                var mirrored=new Shape{name=insert.name.Replace(".S",".P"),group="22",part=tag+".P",materials=insert.materials,
                    center=Vector3.Scale(insert.center,new Vector3(-1,1,1)),keys=new Pose[0],regular=Mirror(insert.regular,null)};
                Shapes.Add(mirrored);
                var right=Shapes.First(x=>x.part==tag+".S"&&x.torn!=null);
                var left=Shapes.First(x=>x.part==tag+".P"&&x.group=="01");
                // Transfer offsets instead of vertex indices so split normals and UV seams remain intact.
                Vector3[] natural=right.regular.vertices,folded=right.torn.vertices,vertices=left.regular.vertices;
                var deltas=new Dictionary<Vector3Int,Vector3>();
                for(int i=0;i<natural.Length;i++)
                {
                    var dx=folded[i]-natural[i];if(dx.sqrMagnitude<1e-8f)continue;
                    var pos=natural[i]+right.center;pos.x*=-1;dx.x*=-1;
                    deltas[Vector3Int.RoundToInt(pos*200)]=dx;
                }
                int hits=0;
                for(int i=0;i<vertices.Length;i++)
                    if(deltas.TryGetValue(Vector3Int.RoundToInt((vertices[i]+left.center)*200),out var delta)){vertices[i]+=delta;hits++;}
                left.torn=Object.Instantiate(left.regular);left.torn.vertices=vertices;
                left.torn.RecalculateBounds();left.torn.RecalculateTangents();
                Plugin.InfoLine("Mirrored "+tag+" fracture across "+hits+" vertices");
            }
        }
        static void Cabin(Shader lit,Material glass)
        {
            LoadMaps("Palisade.cabin",3);
            Material Create(string name)
            {
                if(NoGraphics)return name=="@Glass"
                    ?new Material(glass.shader){name="AC-91 canopy interior"}
                    :new Material(lit){name="AC-91 "+name};
                if(name=="@Glass")
                {
                    var pane=new Material(glass){name="AC-91 canopy interior"};
                    const int n=512;
                    var image=new Texture2D(n,n,TextureFormat.RGBA32,true){name="AC-91 laminated glass",wrapMode=TextureWrapMode.Clamp};
                    var pixels=new Color32[n*n];
                    var rng=new System.Random(91);
                    for(int y=0;y<n;y++)for(int x=0;x<n;x++)
                    {
                        float margin=Mathf.Min(Mathf.Min(x,n-1-x),Mathf.Min(y,n-1-y));
                        float haze=Mathf.Exp(-margin/8f);
                        int v=rng.Next(3);
                        pixels[y*n+x]=new Color32((byte)(29+v),(byte)(39+v),(byte)(42+v),(byte)(5+53*haze));
                    }
                    image.SetPixels32(pixels);image.Apply(true,true);
                    pane.SetTexture("Texture2D_15033af04b7f42909945f09cd1b851a9",image);
                    return pane;
                }
                var mat=new Material(lit){name="AC-91 "+name};
                if(name=="cabin")
                {
                    mat.SetTexture("_BaseMap",Paint["Bridge_b"]);
                    mat.EnableKeyword("_NORMALMAP");mat.SetTexture("_BumpMap",Paint["Bridge_n"]);
                    mat.SetFloat("_BumpScale",.8f);mat.SetFloat("_Smoothness",.9f);
                    mat.EnableKeyword("_METALLICSPECGLOSSMAP");mat.SetTexture("_MetallicGlossMap",Paint["Bridge_m"]);
                    mat.SetFloat("_Metallic",1);
                }
                else
                {
                    mat.SetColor("_BaseColor",new Color(.035f,.055f,.074f));
                    mat.SetFloat("_Smoothness",.46f);mat.SetFloat("_Metallic",.23f);
                    mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",Color.black);
                }
                return mat;
            }
            using(var br=Open("Palisade.bridge","AC91BR01"))
            {
                var h=JObject.Parse(ReadName(br,1500000));long start=br.BaseStream.Position;
                var table=h["materials"].Select(x=>Create((string)x)).ToArray();
                foreach(var j in h["objects"])Shapes.Add(ReadShape(j,br,table,start));
            }
            Anchors["Camera.Pilot"]=new Vector3(-.805f,5.345f,66.024f);
            Anchors["Camera.Copilot"]=new Vector3(.805f,5.345f,66.024f);
        }
        internal static Shader LitShader{get;private set;}
        public static void Load(Aircraft native)
        {
            if(Shapes.Count>0)return;
            if(NoGraphics)Plugin.InfoLine("AC-91 null graphics device / material slots only");
            var materials=native.GetComponentsInChildren<MeshRenderer>(true).SelectMany(x=>x.sharedMaterials).Where(m=>m).Distinct().ToArray();
            SkinSample=materials.First(m=>m.shader.name=="Shader Graphs/AircraftSkin");
            var lit=LitShader=materials.First(m=>m.shader.name=="Universal Render Pipeline/Lit").shader;
            using(var br=Open("Palisade.airframe","AC91AF01"))
            {
                var header=JObject.Parse(ReadName(br,1500000));long start=br.BaseStream.Position;
                // The old Blender cockpit is replaced by the bridge export.
                // Keep its six meshes and their unique images off the GPU.
                var objects=header["objects"].Where(j=>(string)j["col"]!="10").ToArray();
                var used=new HashSet<int>(objects.Where(j=>(string)j["col"]!="90").SelectMany(j=>j["faces"]).Select(f=>(int)f["material"]));
                var names=new HashSet<string>(header["materials"].Where((j,i)=>used.Contains(i)).SelectMany(j=>j["images"]).Select(x=>(string)x));
                LoadMaps(required:names);
                var table=header["materials"].Select((j,i)=>used.Contains(i)?BuildMaterial(j,lit):null).ToArray();
                foreach(JProperty prop in header["anchors"])Anchors.Add(prop.Name,Vec(prop.Value));
                foreach(var j in header["sections"])Sections.Add(new Section{key=(string)j["id"],parent=(string)j["parent"],role=(string)j["role"],pivot=Vec(j["pivot"])});
                foreach(var j in objects)if(!ReplacedEngineShape(j))Shapes.Add(ReadShape(j,br,table,start));
                LoadEngineSurfaces(table);
            }
            MirrorBreaks();
            Cabin(lit,materials.First(m=>m.shader.name=="Shader Graphs/canopy_int"));
            var icon=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!icon.LoadImage(File.ReadAllBytes(Path.Combine(DirectoryPath,"Palisade.png"))))throw new InvalidDataException("Invalid aircraft icon");
            Symbol=Sprite.Create(icon,new Rect(0,0,icon.width,icon.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
            Symbol.name="AC-91 planform";
            Plugin.InfoLine("Loaded "+Sections.Count+" sections / "+Shapes.Count(s=>s.hull)+" volumes / "+Paint.Count+" maps / "+(mapBytes/1048576f).ToString("F2")+" MiB of BC mip data");
        }
    }
}
