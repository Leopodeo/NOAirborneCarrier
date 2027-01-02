using System;
using System.IO;
using Mirage.Serialization;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    internal static partial class Presets
    {
        // A station option and a named recipe both travel as small ordinals.
        // Cover the ordered key lists behind them, including empty stations.
        // No localized labels or Unity object IDs participate in this check.
        internal static bool Describe(BinaryWriter w,AircraftDefinition d)
        {
            if(!d||!d.unitPrefab)return false;
            var points=Points(d);
            if(points==null||points.Length>Loadout.MAX_MOUNTS)return false;
            w.Write(d.jsonKey);w.Write(d.width);w.Write(d.length);w.Write(d.height);
            w.Write(points.Length);
            foreach(var p in points)
            {
                if(p==null||p.hardpoints==null||p.weaponOptions==null||p.weaponOptions.Count>byte.MaxValue)return false;
                w.Write(p.name??"");w.Write(p.hardpoints.Count);
                w.Write(p.precludingHardpointSets?.Count??0);
                if(p.precludingHardpointSets!=null)foreach(byte blocked in p.precludingHardpointSets)w.Write(blocked);
                w.Write(p.weaponOptions.Count);
                foreach(var m in p.weaponOptions)
                {
                    w.Write(m?m.jsonKey??"":"");
                    w.Write(Conventional(m));
                }
            }
            int n=Count(d);
            w.Write(n);
            for(int i=0;i<n;i++)
            {
                var spec=Recipe(d,i);
                if(spec?.mounts==null||spec.mounts.Length!=points.Length)return false;
                w.Write(spec.fuel);
                foreach(var key in spec.mounts)w.Write(key??"");
            }
            return true;
        }

        // Family, percent, count, then one byte per station. The ordinal is
        // always from that station's original list, never a filtered UI list.
        // Zero means empty. Family 255 is reserved for the carrier regardless
        // of how many aircraft mods are installed.
        internal static void Write(NetworkWriter w,PresetSpec spec)
        {
            if(spec==null){w.WriteByte(0);return;}
            bool carrier=spec.aircraft==Plugin.Key;
            int kind=carrier?-1:Array.IndexOf(Wing.Types,spec.aircraft);
            if(!carrier&&kind<0)throw new FormatException("Unknown deck aircraft");
            w.WriteByte(carrier?byte.MaxValue:checked((byte)(Protocol.Catalogue.Encode(kind)+1)));
            w.WriteByte(checked((byte)spec.fuel));
            WriteStations(w,carrier?Plugin.Type:Wing.Type(kind),spec);
        }
        internal static void WriteStations(NetworkWriter w,AircraftDefinition d,PresetSpec spec)
        {
            var points=Points(d);
            if(points.Length>Loadout.MAX_MOUNTS||!Shape(d,spec,points.Length))throw new FormatException("Invalid deck loadout");
            w.WriteByte((byte)points.Length);
            for(int i=0;i<points.Length;i++)
            {
                var key=spec.mounts[i];
                if(key==""){w.WriteByte(0);continue;}
                var m=Resolve(points[i],key);
                int code=m?points[i].weaponOptions.IndexOf(m)+1:0;
                if(code<=0||code>byte.MaxValue)throw new FormatException("Unknown deck store");
                w.WriteByte((byte)code);
            }
        }

        internal static PresetSpec Read(NetworkReader r)
        {
            int code=r.ReadByte();
            if(code==0)return null;
            var d=code==255?Plugin.Type:Wing.Type(Protocol.Catalogue.Decode(code-1));
            return ReadStations(r,d,r.ReadByte());
        }
        internal static PresetSpec ReadStations(NetworkReader r,AircraftDefinition d,int fuel)
        {
            int count=r.ReadByte();
            if(count>Loadout.MAX_MOUNTS)throw new FormatException("Too many deck stations");
            var points=Points(d);
            var spec=new PresetSpec{aircraft=d?d.jsonKey:null,fuel=fuel,mounts=new string[count]};
            for(int i=0;i<count;i++)
            {
                int index=r.ReadByte()-1;
                if(index<0){spec.mounts[i]="";continue;}
                // Leave invalid entries null so Valid and Build reject the
                // request without treating an unknown store as an empty mount.
                if(i>=points.Length||index>=points[i].weaponOptions.Count)continue;
                var m=points[i].weaponOptions[index];
                if(Conventional(m))spec.mounts[i]=m.jsonKey;
            }
            return spec;
        }
    }
}
