using System;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    // The original five selectors retain their indices. The four VLS banks
    // follow them, in port inner/outer then starboard inner/outer order.
    internal static class CarrierKits
    {
        internal const int FirstBank=5,Stations=9;
        internal static void Install(Harmony h)
        {
            // Both the prefab and editor paths eventually use this overload.
            h.Patch(AccessTools.Method(typeof(SavedLoadout),nameof(SavedLoadout.CreateLoadout),new[]{typeof(WeaponManager)}),
                prefix:new HarmonyMethod(typeof(CarrierKits),nameof(FromMission)));
            h.Patch(AccessTools.Method(typeof(AircraftOptions),nameof(AircraftOptions.CheckSavedLoadoutLength)),
                prefix:new HarmonyMethod(typeof(CarrierKits),nameof(BeforeEditor)));
            h.Patch(AccessTools.Method(typeof(LoadoutSelector),nameof(LoadoutSelector.LoadDefaults)),
                prefix:new HarmonyMethod(typeof(CarrierKits),nameof(BeforeSelector)));
            h.Patch(AccessTools.Method(typeof(WeaponManager),nameof(WeaponManager.SelectAIAircraftWeapons)),
                prefix:new HarmonyMethod(typeof(CarrierKits),nameof(AutoKit)));
        }

        // A mission stores individual choices without a preset ID. Exact
        // command and EW fits inherit their new banks. A custom fit (including
        // an unarmed ferry) keeps its original stores with four empty banks.
        // Never pad short incoming network orders. They must pass normal vetting.
        static Loadout LegacyRole(Func<int,string> key)
        {
            if(key(0)!="Radar_CJ1"||key(1)!=key(3)||key(2)!=key(4))return null;
            int role=key(1)=="AAM3_double"&&key(2)=="AAM1_double"?0:
                key(1)=="ECMPod1"&&key(2)=="JammingPod1"?1:-1;
            var roles=Plugin.Type.aircraftParameters.StandardLoadouts;
            if(role<0||roles==null||role>=roles.Length)return null;
            var kit=roles[role]?.loadout;
            return kit?.mounts.Count==Stations?kit:null;
        }

        static Loadout.Mount Addition(Loadout kit,int i,HardpointSet point,FactionHQ team)
        {
            if(kit==null)return Loadout.Mount.Empty;
            var m=kit.mounts[i].WeaponMount;
            return m&&WeaponChecker.MountAllowedHardpoint(m,point)&&WeaponChecker.MountAllowedHQ(m,team)
                ?kit.mounts[i]:Loadout.Mount.Empty;
        }

        static void Upgrade(SavedLoadout saved,WeaponManager manager)
        {
            if(saved?.Selected?.Count!=FirstBank||!manager||manager.hardpointSets?.Length!=Stations||!Plugin.Type)return;
            var plane=Native.Get<Aircraft>(manager,"aircraft");
            if(!Plugin.IsOurs(plane))return;
            var kit=LegacyRole(i=>(saved.Selected[i] as SavedWeaponMount)?.Key);
            for(int i=FirstBank;i<Stations;i++)
                saved.Selected.Add(SavedMount.FromMount(Addition(kit,i,manager.hardpointSets[i],plane.NetworkHQ)));
        }
        static void FromMission(SavedLoadout __instance,WeaponManager __0)=>Upgrade(__instance,__0);
        static void BeforeEditor(ref SavedLoadout __0,WeaponManager __1)=>Upgrade(__0,__1);

        static void BeforeSelector(Aircraft ___aircraft,FactionHQ ___hq)
        {
            if(!Plugin.IsOurs(___aircraft)||!Plugin.Type||
                !GameManager.aircraftCustomization.TryGetValue(___aircraft.definition,out var saved)||
                saved?.loadout?.mounts.Count!=FirstBank)return;
            var points=___aircraft.weaponManager.hardpointSets;
            if(points?.Length!=Stations)return;
            var copy=saved.loadout.Clone();
            var kit=LegacyRole(i=>copy.mounts[i].WeaponMount?.jsonKey);
            for(int i=FirstBank;i<Stations;i++)copy.mounts.Add(Addition(kit,i,points[i],___hq));
            saved.loadout=copy;
        }

        // Only used when NO requests an automatic fit. Explicit mission,
        // map, or captain loadouts go through the ordinary selection paths.
        static bool AutoKit(Aircraft ___aircraft,Airbase __0,ref Loadout __result)
        {
            if(!Plugin.IsOurs(___aircraft)||!Plugin.Type)return true;
            var team=__0?__0.CurrentHQ:___aircraft.NetworkHQ;
            if(!team)return true;
            var kit=new Sortie(Plugin.Type,team,0);
            if(kit.error!=null)return true;
            __result=kit.loadout;
            return false;
        }
    }
}
