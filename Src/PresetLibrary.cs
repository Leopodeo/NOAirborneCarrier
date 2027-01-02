using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace AirborneCarrier
{
    // A personal library is local to this installation. Only the resolved
    // loadout and manifest ever enter a mission or a multiplayer request.
    internal sealed class PresetLibrary
    {
        internal const int NameLimit=40;
        const int ByteLimit=4*1024*1024;
        static readonly string FileName=Path.Combine(BepInEx.Paths.ConfigPath,"NOAirborneCarrier","Presets.json");
        static readonly JsonSerializerSettings Settings=new JsonSerializerSettings{
            TypeNameHandling=TypeNameHandling.None,MetadataPropertyHandling=MetadataPropertyHandling.Ignore,
            MaxDepth=10,MissingMemberHandling=MissingMemberHandling.Error,NullValueHandling=NullValueHandling.Ignore,
            CheckAdditionalContent=true,DateParseHandling=DateParseHandling.None
        };
        sealed class Document
        {
            public int version;
            public List<Entry> presets;
        }
        internal sealed class Entry
        {
            public string name,wing;
            public PresetSpec equipment;
            public int[] profiles;
            // An empty scope denotes the whole hangar. Aircraft keys are
            // stable even when two installed mods register in a new order.
            internal string Scope=>wing==null?equipment?.aircraft:"";

            internal string Capture(WingPlan draft,FactionHQ team)
            {
                var plan=draft.Copy();
                var roles=new List<int>();
                foreach(var berth in plan.port.Concat(plan.starboard))
                {
                    var type=Wing.Type(berth.kind);
                    if(!Wing.Fits(type)||team&&!Wing.Permitted(type,team))return "An aircraft is unavailable in this mission.";
                    var kit=new Sortie(type,team,berth.kit,berth.custom);
                    if(kit.error!=null)return type.code+" / "+kit.error;
                    // Store the exact fuel and station keys even for stock
                    // roles. Their order and defaults can change between builds.
                    roles.Add(berth.kit);
                    berth.custom=kit.spec.Clone();
                    berth.kit=Presets.Custom;
                }
                profiles=roles.ToArray();
                wing=Manifest.Encode(plan);
                return Manifest.Decode(wing)!=null?null:"Check the bay layout and stores. This plan cannot be saved.";
            }

            internal string Resolve(FactionHQ team,out WingPlan plan)
            {
                plan=Manifest.Decode(wing);
                if(plan==null)return "Check installed aircraft, stations and bay space. Draft unchanged.";
                int i=0;
                foreach(var berth in plan.port.Concat(plan.starboard))
                {
                    var type=Wing.Type(berth.kind);
                    if(team&&!Wing.Permitted(type,team))return type.code+" is restricted in this mission.";
                    if(berth.kit!=Presets.Custom)return "Incomplete preset. Draft unchanged.";
                    var kit=new Sortie(type,team,berth.kit,berth.custom);
                    if(kit.error!=null)return type.code+" / "+kit.error;
                    int role=profiles!=null&&i<profiles.Length?profiles[i]:Presets.Custom;
                    i++;
                    // Keep the compact stock role on the wire only when the
                    // current role still resolves to the saved equipment.
                    if(role>=0&&role<Wing.ProfileCount(type)&&role!=Presets.Custom&&
                        Presets.Same(new Sortie(type,team,role).spec,kit.spec))
                    {
                        berth.kit=role;
                        berth.custom=null;
                    }
                }
                return Berths.Valid(plan.port,team)&&Berths.Valid(plan.starboard,team)?null:"This wing does not fit the current mission.";
            }
        }

        string original;
        Document data;
        internal bool Ready=>data!=null;
        internal IEnumerable<Entry> For(string scope)=>data?.presets.Where(p=>p.Scope==scope)??Enumerable.Empty<Entry>();
        static bool ValidName(string name)=>!string.IsNullOrWhiteSpace(name)&&name.Length<=NameLimit&&!name.Any(char.IsControl);
        static string Read()
        {
            if(!File.Exists(FileName))return null;
            if(new FileInfo(FileName).Length>ByteLimit)throw new IOException("Preset file is too large.");
            return File.ReadAllText(FileName);
        }
        internal string Open()
        {
            try
            {
                original=Read();
                var doc=original==null?new Document{version=1,presets=new List<Entry>()}:
                    JsonConvert.DeserializeObject<Document>(original,Settings);
                // Do not discard presets for currently absent aircraft. Validate
                // actual key availability only when that preset is requested.
                if(doc?.version!=1||doc.presets==null||doc.presets.Any(e=>e==null||!ValidName(e.name)||
                    e.Scope==null||e.wing==null&&e.Scope.Length==0||e.wing?.Length>32768||
                    e.equipment!=null&&(e.equipment.mounts==null||e.equipment.mounts.Length>16||
                        e.equipment.mounts.Any(k=>k==null||k.Length>128))))return "Unrecognized Presets.json. File left untouched.";
                data=doc;
                return null;
            }
            catch(Exception e){Plugin.Fault(e);return "Cannot read Presets.json. File left untouched.";}
        }

        internal string Change(Entry before,Entry after)
        {
            if(!Ready)return "Reopen the preset library.";
            if(after!=null&&!ValidName(after.name))return "Enter a name of up to "+NameLimit+" characters.";
            var next=new Document{version=1,presets=new List<Entry>(data.presets)};
            if(before!=null)next.presets.Remove(before);
            if(after!=null)next.presets.Insert(0,after);
            string staged=null;
            try
            {
                var json=JsonConvert.SerializeObject(next,Formatting.Indented,Settings);
                if(Encoding.UTF8.GetByteCount(json)>ByteLimit)return "Library full. Delete an unused preset first.";
                Directory.CreateDirectory(Path.GetDirectoryName(FileName));
                if(Read()!=original)return "Library changed on disk. Reopen presets to refresh.";
                staged=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
                File.WriteAllText(staged,json,new UTF8Encoding(false));
                if(original==null)File.Move(staged,FileName);
                else File.Replace(staged,FileName,FileName+".bak");
                staged=null;
                original=json;
                data=next;
                return null;
            }
            catch(Exception e){Plugin.Fault(e);return "Could not write Presets.json. Your draft is unchanged.";}
            finally{if(staged!=null)try{File.Delete(staged);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
}
