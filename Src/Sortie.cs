using System;
using System.Runtime.CompilerServices;
using NuclearOption;
using UnityEngine;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    // Catalogue order is shared with the deck, mission data and private link.
    internal static partial class Wing
    {
        internal static string[] Types={"COIN","UCAV1","trainer","SmallFighter1"};
        internal static AircraftDefinition Type(int index)
        {
            if(index<0||index>=Types.Length||Encyclopedia.Lookup==null)return null;
            return Encyclopedia.Lookup.TryGetValue(Types[index],out var t)?t as AircraftDefinition:null;
        }
        internal static int Count(AircraftDefinition d)=>Berths.Count(d);
        internal static int ProfileCount(AircraftDefinition d)=>Presets.Count(d);
        internal static string Name(AircraftDefinition d,int profile)=>Presets.Name(d,profile);
        internal static bool Permitted(AircraftDefinition d,FactionHQ hq)
            =>d&&hq&&d.IsAllowed(MissionManager.AllowEventContent)&&!hq.restrictedAircraft.Contains(d.jsonKey);
    }

    // Resolve a recipe or a custom station plan against the local catalogue.
    // The host calculates cost and fuel, and vets the stores again at release.
    internal sealed class Sortie
    {
        internal readonly AircraftDefinition type;
        internal readonly Loadout loadout;
        internal readonly float fuel,cost,dispatchFuel,mass;
        internal readonly int profile;
        internal readonly PresetSpec spec;
        internal readonly string error;
        internal Sortie(AircraftDefinition d,FactionHQ team,int selection,PresetSpec custom=null)
        {
            type=d;
            profile=custom==null?selection:Presets.Custom;
            spec=profile==Presets.Custom?custom?.Clone():
                profile==0?Presets.From(d,team,0):Presets.Recipe(d,profile);
            error=Presets.Build(d,team,spec,out loadout,out cost,out mass);
            if(error!=null)return;
            fuel=spec.fuel/100f;
            dispatchFuel=fuel*Presets.Capacity(d);
        }
        // Guest sorties draw an existing aircraft from the hangar. Keep purchases
        // for the AC-91 air start only. WeaponManager bills the fitted stores.
        internal float Quote(Player pilot)
            =>cost+(type!=Plugin.Type||pilot&&pilot.OwnsAirframe(type,true)?0:type.value);
        static readonly ConditionalWeakTable<Aircraft,object> issued=new ConditionalWeakTable<Aircraft,object>();
        internal static bool ReturnLoan(Player __instance,AircraftDefinition __0)
        {
            var a=__instance.Aircraft;
            // ReturnToInventory also runs for pilots leaving the carrier via the
            // hangar. That vehicle has already been returned to its physical bay.
            if(!a||a.definition!=__0||!Bay.Stored.TryGetValue(a,out _)||!issued.TryGetValue(a,out _))return true;
            __instance.NetworkAirframeInUse=null;
            return false;
        }
        internal string Denied(Player pilot,FactionHQ team)
        {
            if(error!=null)return error;
            if(!Wing.Permitted(type,team))return "Restricted by mission";
            var invalid=Presets.Vet(type,team,loadout);
            if(invalid!=null)return invalid;
            if(!pilot||pilot.HQ!=team)return "Choose a friendly faction";
            if(pilot.Aircraft||pilot.AircraftSpawnPending)return "Already assigned";
            if(pilot.PlayerRank<type.aircraftParameters.rankRequired&&!pilot.OwnsAirframe(type,true))return "Higher rank required";
            if(pilot.Allocation+.0001f<Quote(pilot))return "Insufficient allocation";
            return null;
        }
        internal Aircraft Launch(Player pilot,FactionHQ team,Vector3 position,Quaternion pose,Vector3 velocity,bool fromDeck=false)
        {
            if(error!=null||!Wing.Permitted(type,team)||!Spawner.i||!Spawner.i.IsServer)return null;
            if(!pilot&&Presets.Vet(type,team,loadout)!=null)return null;
            if(pilot)
            {
                if(Denied(pilot,team)!=null)return null;
                if(type==Plugin.Type&&!pilot.OwnsAirframe(type,true))
                {
                    if(!pilot.IsServer||pilot.Allocation<type.value)return null;
                    // Identical purchase at the host for both local and remote crew.
                    pilot.AddAllocation(-type.value);pilot.CreditAirframe(type,1,false);
                }
                pilot.SetSpawnPending(true);
            }
            try
            {
                var spawned=Spawner.i.SpawnAircraft(pilot,type.unitPrefab,loadout.Clone(),fuel,new LiveryKey(0),
                    position.ToGlobalPosition(),pose,velocity,null,team,null,1,.67f);
                if(spawned)Wing.GuestAudio(spawned);
                if(spawned&&pilot)
                {
                    if(type==Plugin.Type)pilot.FlyOwnedAirframe(type);
                    else
                    {
                        // Never take a separately owned aircraft out of inventory.
                        // A return at a ground base can only grant a reserved airframe.
                        pilot.NetworkAirframeInUse=new OwnedAirframe(type,true);
                        if(fromDeck)issued.GetOrCreateValue(spawned);
                    }
                }
                return spawned;
            }
            finally
            {
                if(pilot)pilot.SetSpawnPending(false);
            }
        }
    }
}
