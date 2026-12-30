using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AirborneCarrier
{
    internal static partial class Assets
    {
        internal sealed class FanMeshes
        {
            internal Mesh running,failed;
        }
        internal static readonly Dictionary<string,FanMeshes> FanStages=new Dictionary<string,FanMeshes>(8);

        // Blender batches each forward liner with its rear nozzle. The shared
        // engine data retains the original rear triangles and the intake lips.
        static bool ReplacedEngineShape(JToken entry)
        {
            if((string)entry["col"]!="06")return false;
            string id=(string)entry["id"],name=(string)entry["name"];
            return id.StartsWith("ENGINE.",StringComparison.Ordinal)
                ?name.Contains("/ Rotor")||name.EndsWith("nozzle",StringComparison.Ordinal)
                :id.StartsWith("PLENUM.",StringComparison.Ordinal)&&name.EndsWith("Intake lips",StringComparison.Ordinal);
        }

        static Material FanFinish(JArray maps,BinaryReader reader,long origin,Shader shader)
        {
            var mat=new Material(shader){name="AC-91 TF-91 | Fan alloy"};
            if(maps.Count!=2)throw new InvalidDataException("TF-91 atlas count");
            if(NoGraphics)return mat;
            mat.SetColor("_BaseColor",Color.white);
            mat.SetFloat("_Metallic",1f);
            mat.SetFloat("_Smoothness",1f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            foreach(var map in maps)
            {
                string name=(string)map["name"];
                bool linear=(bool)map["linear"];
                int size=(int)map["size"];
                if(name!=(linear?"TF91_m":"TF91_b")||size<=0||size>8388608)
                    throw new InvalidDataException("TF-91 atlas "+name);
                reader.BaseStream.Position=origin+(int)map["offset"];
                var tex=new Texture2D(2,2,TextureFormat.RGBA32,true,linear) {
                    name=name,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,anisoLevel=4
                };
                if(!tex.LoadImage(reader.ReadBytes(size),true)||tex.width!=1024||tex.height!=1024)
                    throw new InvalidDataException(name);
                mat.SetTexture(linear?"_MetallicGlossMap":"_BaseMap",tex);
            }
            return mat;
        }

        static void LoadEngineSurfaces(Material[] table)
        {
            using(var file=typeof(Plugin).Assembly.GetManifestResourceStream("AC91.Engines"))
            using(var reader=new BinaryReader(file??throw new InvalidDataException("Missing AC91.Engines")))
            {
                if(Encoding.ASCII.GetString(reader.ReadBytes(8))!="AC91TF01")
                    throw new InvalidDataException("TF-91 mesh version");
                var header=JObject.Parse(ReadName(reader,500000));
                long origin=file.Position;
                var all=(JArray)header["materials"];
                if(all.Count!=table.Length+1||(string)all[table.Length]!="TF-91 | Fan alloy")
                    throw new InvalidDataException("TF-91 material table");
                var mapped=new Material[all.Count];
                table.CopyTo(mapped,0);
                mapped[table.Length]=FanFinish((JArray)header["textures"],reader,origin,table[5].shader);
                int shafts=0;
                foreach(var entry in header["objects"])
                {
                    var item=ReadShape(entry,reader,mapped,origin);
                    if(item.follows=="TF91/shaft")
                    {
                        FanStages.Add(item.part,new FanMeshes());
                        shafts++;
                    }
                    Shapes.Add(item);
                }
                // These are replacements on the same renderer. No duplicate
                // renderers, overlapping surfaces or extra colliders in flight.
                foreach(var entry in header["variants"])
                {
                    var item=ReadShape(entry,reader,mapped,origin);
                    var meshes=FanStages[item.part];
                    if(item.follows=="TF91/running")meshes.running=item.regular;
                    else if(item.follows=="TF91/failed")meshes.failed=item.regular;
                    else throw new InvalidDataException(item.name);
                    item.regular.UploadMeshData(true);
                }
                if(shafts!=8)throw new InvalidDataException("TF-91 shaft count");
                foreach(var pair in FanStages)
                    if(!pair.Value.running||!pair.Value.failed)throw new InvalidDataException(pair.Key);
                Plugin.InfoLine("TF-91 loaded 8 shaft-aligned fans, fixed plenums and 16 alternate stages");
            }
        }
    }
}
