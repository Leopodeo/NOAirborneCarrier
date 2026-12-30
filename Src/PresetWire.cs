using System;
using Mirage.Serialization;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    internal static partial class Presets
    {
        // Family, percent, count, then one byte per station. The ordinal is
        // always from that station's original list, never a filtered UI list.
        // Zero means empty. The host resolves every key again for its own HQ.
        internal static void Write(NetworkWriter w,PresetSpec spec)
        {
            if(spec==null){w.WriteByte(0);return;}
            int family=spec.aircraft==Plugin.Key?Wing.Types.Length:Array.IndexOf(Wing.Types,spec.aircraft);
            var d=family==Wing.Types.Length?Plugin.Type:Wing.Type(family);
            var points=Points(d);
            if(!Shape(d,spec,points.Length))throw new FormatException("Invalid deck loadout");
            w.WriteByte((byte)(family+1));
            w.WriteByte((byte)spec.fuel);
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
            int family=r.ReadByte()-1;
            if(family<0)return null;
            int fuel=r.ReadByte(),count=r.ReadByte();
            if(count>Loadout.MAX_MOUNTS)throw new FormatException("Too many deck stations");
            var d=family==Wing.Types.Length?Plugin.Type:Wing.Type(family);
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
