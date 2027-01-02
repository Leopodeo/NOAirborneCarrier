using HarmonyLib;
using UnityEngine;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    // The stock naval gun roles and 50 m/s vessel speed checks intentionally
    // skip aircraft. Only offer a fresh AC-91 contact to the two heavy mounts.
    // The game still rotates, checks arcs, aims, times and fires the weapons.
    internal static class MarineGuns
    {
        internal static void Install(Harmony hooks)
        {
            hooks.Patch(AccessTools.DeclaredMethod(typeof(CombatAI),nameof(CombatAI.AnalyzeTarget)),
                postfix:new HarmonyMethod(typeof(MarineGuns),nameof(ConsiderCarrier)));
        }

        internal static bool MainBattery(string ship,WeaponInfo info)
        {
            if(!info||!info.gun||info.nuclear)return false;
            if(ship=="Destroyer1")return info.weaponName=="155mm Railgun";
            return ship=="Frigate1"&&info.weaponName=="127mm Cannon";
        }

        static void ConsiderCarrier(WeaponStation __0,Unit __1,TrackingInfo __2,bool __3,
            ref OpportunityThreat __result)
        {
            if(__result.opportunity>0||__3||!(__1 is Ship ship)||!ship||!ship.LocalSim||
                !ship.definition||ship.disabled||!ship.NetworkHQ||__0==null||
                !MainBattery(ship.definition.jsonKey,__0.WeaponInfo)||__0.Ammo<=0||
                __2==null||!__2.Observed()||!__2.TryGetUnit(out var unit)||!(unit is Aircraft carrier)||
                !Plugin.IsOurs(carrier)||carrier.disabled||!carrier.NetworkHQ||carrier.NetworkHQ==ship.NetworkHQ||
                carrier.radarAlt<30||carrier.speed>210f)return;
            var info=__0.WeaponInfo;
            var req=info.targetRequirements;
            var distance=Vector3.Distance(ship.transform.position,carrier.transform.position);
            // Bound lead time on a maneuvering target. Keep the tactical
            // envelope short relative to the stock surface bombardment range.
            float maximum=Mathf.Min(req.maxRange,info.muzzleVelocity*7f);
            if(distance<Mathf.Max(350f,req.minRange)||distance>=maximum||
                carrier.radarAlt>req.maxAltitude||carrier.radarAlt<req.minAltitude*distance/req.maxRange||
                info.armorTierEffectiveness<carrier.definition.armorTier||
                !carrier.LineOfSight(ship.transform.position+Vector3.up*10f,1000f))return;
            // Stock missiles and close-in turrets all increment 'attackers'.
            // They should not entirely suppress the main gun while the AC-91
            // is on top of the ship. Keep distance and saturation penalties.
            float covered=Mathf.Min(4,Mathf.Max(0,(int)__2.attackers)+Mathf.Max(0,(int)__2.missileAttacks));
            float opportunity=3f*(1-distance/maximum)/(1+.20f*covered);
            __result=new OpportunityThreat(opportunity,Mathf.Max(0,__result.threat));
        }
    }
}
