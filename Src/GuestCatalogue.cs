using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.SavedMission;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class Wing
    {
        // Only these four positions are fixed. Files use jsonKey, never a
        // machine's transient mod index. New registrations append, so a late
        // Blueprinter bundle cannot change a seat in a live flight.
        internal const int Stock=4, Limit=254;
        static readonly HashSet<string> otherStock=new HashSet<string>(StringComparer.Ordinal)
        {
            Plugin.Key,"CargoJet1","QuadVTOL1","UtilityHelo1","AttackHelo1","Fighter1","Multirole1",
            "FastBomber1","Darkreach","EW1","CAS1","UFO","VTOLTrainer1"
        };
        static int known=-1;
        static float nextCheck;
        static object source;
        static readonly HashSet<AircraftDefinition> accepted=new HashSet<AircraftDefinition>();
        internal static void Refresh(bool force=false)
        {
            var lookup=Encyclopedia.Lookup;
            if(lookup==null||!Plugin.Type||!force&&Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+1;
            if(!force&&ReferenceEquals(source,lookup)&&lookup.Count==known)return;
            source=lookup;known=lookup.Count;
            var keys=new List<string>(Types);
            foreach(var d in lookup.Values.OfType<AircraftDefinition>().Where(d=>d).OrderBy(d=>d.jsonKey,StringComparer.Ordinal))
            {
                if(keys.Count==Limit)break;
                var key=d.jsonKey;
                if(string.IsNullOrWhiteSpace(key)||key.Length>128||otherStock.Contains(key)||
                   Array.IndexOf(Types,key,0,Stock)>=0||accepted.Contains(d)||!lookup.TryGetValue(key,out var entry)||d!=entry)continue;
                try
                {
                    string reason=Check(d);
                    if(reason!=null){Plugin.InfoLine("Hangar / "+key+" skipped / "+reason);continue;}
                    if(!keys.Contains(key))keys.Add(key);
                    accepted.Add(d);
                    Plugin.InfoLine($"Hangar / {key} / {d.width:0.0} × {d.length:0.0} m / {FloorToInt(Berths.Length/Pitch(d))} per bay / {Presets.Count(d)} fits");
                }
                catch(Exception e){Plugin.InfoLine("Hangar / "+key+" skipped / "+e.Message);}
            }
            if(keys.Count!=Types.Length)Types=keys.ToArray();
        }
        // Third party aircraft have no known fold joints. Allocate a whole
        // rail width with a gap between noses and tails. No hidden scaling.
        internal static float Pitch(AircraftDefinition d)=>d?Max(4,d.length+.55f):Berths.Length+1;
        internal static float MinSpeed(AircraftDefinition d)
        {
            if(!d)return 94;
            if(d.jsonKey=="COIN")return 80;
            if(d.jsonKey=="SmallFighter1")return 115;
            if(d.jsonKey=="UCAV1"||d.jsonKey=="trainer")return 94;
            var p=d.aircraftParameters;
            return Max(94,p.approachSpeed*1.14f,p.takeoffSpeed*1.08f);
        }
        internal static float MaxSpeed(AircraftDefinition d)
        {
            if(!d)return 184;
            if(d.jsonKey=="COIN")return 166;
            if(!accepted.Contains(d))return 184;
            return Min(184,d.aircraftParameters.maxSpeed*.96f);
        }
        // The middle track is clear to 7.35 m either side. Use its extra
        // width only on the middle track, leaving 5 cm per tip at full span.
        // Narrower folded stock aircraft keep their original lane spacing.
        static string Check(AircraftDefinition d)
        {
            var p=d.aircraftParameters;
            var a=d.unitPrefab?d.unitPrefab.GetComponent<Aircraft>():null;
            if(!a||!p||!a.weaponManager||a.definition!=d)return "missing flight prefab or definition";
            if(!(d.length>0&&Pitch(d)<=Berths.Hatch*2&&d.width>0&&d.width<=14.60f&&
                 d.height>0&&d.height<=6.5f))return "outside lift envelope";
            if(!(MinSpeed(d)<=Min(184,p.maxSpeed*.96f)))return "no shared flight speed";
            if(!(d.mass>0||d.aircraftInfo.emptyWeight>0))return "missing empty weight";
            var sets=a.weaponManager.hardpointSets;
            if(sets==null||sets.Length>Loadout.MAX_MOUNTS||sets.Any(s=>s==null||s.hardpoints==null||
                s.weaponOptions==null||s.weaponOptions.Count>byte.MaxValue||s.precludingHardpointSets==null))return "invalid hardpoint sets";
            if(Presets.Count(d)==0||!Presets.Valid(d,null,Presets.Recipe(d,0)))return "invalid flight loadout";
            return null;
        }
        // Some earlier Blueprinter jets omit audio references which the
        // current game dereferences every physics tick. Only supply missing
        // channels on the launched instance. Leave prefabs and valid audio alone.
        internal static void GuestAudio(Aircraft a)
        {
            if(!a||!accepted.Contains(a.definition))return;
            try{CompleteChannels(a);}
            catch(Exception e){Plugin.InfoLine("Guest sound references / "+e.Message);}
        }
        static void CompleteChannels(Aircraft a)
        {
            var donor=Type(3)?.unitPrefab.GetComponent<Aircraft>();
            int fixedCount=0;
            void Channel(object target,string name,object original,string clipName=null,Transform emitter=null)
            {
                if(Native.Get<AudioSource>(target,name))return;
                var source=Mechanics.Source(a,"Guest / "+name,true,12,1200);
                source.transform.position=emitter?emitter.position:((Component)target).transform.position;
                var reference=original!=null?Native.Get<AudioSource>(original,name):null;
                if(!reference&&name=="distantAudio"&&donor)reference=Native.Get<AudioSource>(donor,"exhaustAirDistantAudio");
                if(reference)
                {
                    source.clip=reference.clip;
                    source.minDistance=reference.minDistance;source.maxDistance=reference.maxDistance;
                    source.rolloffMode=reference.rolloffMode;source.outputAudioMixerGroup=reference.outputAudioMixerGroup;
                }
                if(clipName!=null)
                {
                    var clip=Native.Get<AudioClip>(target,clipName);
                    if(clip)source.clip=clip;
                }
                source.loop=true;source.playOnAwake=source.clip;source.volume=0;
                Native.Set(target,name,source);a.RegisterDopplerSound(source);
                if(source.clip&&source.isActiveAndEnabled)source.Play();
                fixedCount++;
            }
            if(Native.Get<bool>(a,"useDirectionalAudio"))
            {
                foreach(string id in new[]{"turbineAirAudio","intakeAirAudio","intakeAirDistantAudio",
                    "exhaustAirMinAudio","exhaustAirMaxAudio","exhaustAirDistantAudio"})Channel(a,id,donor);
            }
            else Channel(a,"distantAudio",donor);
            Component engine=donor?donor.GetComponentInChildren<Turbojet>(true):null;
            if(!engine&&donor)engine=donor.GetComponentInChildren<Turbofan>(true);
            foreach(Component jet in a.GetComponentsInChildren<Turbojet>(true).Cast<Component>()
                .Concat(a.GetComponentsInChildren<Turbofan>(true)))
            {
                Channel(jet,"turbineSpoolAudio",engine,"exteriorSpoolSound");
                Channel(jet,"turbineIntakeAudio",engine);
                var spool=Native.Get<AudioSource>(jet,"turbineSpoolAudio");
                if(!spool.clip)continue;
                foreach(string key in new[]{"interiorSpoolSound","exteriorSpoolSound"})
                    if(!Native.Get<AudioClip>(jet,key))Native.Set(jet,key,spool.clip);
            }
            object burner=null;
            if(donor)
                foreach(var nozzle in donor.GetComponentsInChildren<JetNozzle>(true))
                    if(Native.Get<Array>(nozzle,"afterburners") is Array set&&set.Length>0){burner=set.GetValue(0);break;}
            foreach(var nozzle in a.GetComponentsInChildren<JetNozzle>(true))
            {
                var entries=Native.Get<Array>(nozzle,"afterburners");
                if(entries==null)continue;
                foreach(var entry in entries)if(entry!=null)
                {
                    Channel(entry,"source",burner,"exteriorSound",nozzle.transform);
                    Channel(entry,"distantSource",burner,null,nozzle.transform);
                    var close=Native.Get<AudioSource>(entry,"source");
                    if(!close.clip)continue;
                    foreach(string key in new[]{"interiorSound","exteriorSound"})
                        if(!Native.Get<AudioClip>(entry,key))Native.Set(entry,key,close.clip);
                }
            }
            if(fixedCount>0)Plugin.InfoLine(a.definition.code+" launch / completed "+fixedCount+" missing audio channels");
        }

        internal static bool Fits(AircraftDefinition d)
        {
            if(!d)return false;
            if(Array.IndexOf(Types,d.jsonKey,0,Stock)>=0)return d.width<15&&d.length<=16&&d.height<=4.2f;
            return accepted.Contains(d)&&Encyclopedia.Lookup.TryGetValue(d.jsonKey,out var item)&&item==d;
        }
    }
}
