using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace AirborneCarrier
{
    // In-memory singleplayer exercises. No edits to installed missions, saves
    // or the first/default mission. Every load gets a fresh native mission.
    internal static class Practice
    {
        internal const string Return="AC-91 Recovery",Command="AC-91 Command";
        internal const string Ship="Palisade One",Visitor="Kestrel Two";
        const string Team="Primeva";
        static string inbound,captain;
        static Sprite recovery,command;
        internal static void Install(Harmony h)
        {
            var t=typeof(MissionGroup.ResourceGroup);
            h.Patch(AccessTools.DeclaredMethod(t,"GetMissions"),postfix:new HarmonyMethod(typeof(Practice),nameof(List)));
            h.Patch(AccessTools.DeclaredMethod(t,"TryGetJson"),prefix:new HarmonyMethod(typeof(Practice),nameof(Read)));
            h.Patch(AccessTools.DeclaredMethod(t,"GetPreview"),prefix:new HarmonyMethod(typeof(Practice),nameof(Preview)));
        }
        internal static void Create()
        {
            try
            {
                string one=Exercise(true),two=Exercise(false);
                inbound=one;captain=two;
            }
            catch(Exception e){Plugin.Fault("Practice flights unavailable. "+e);}
        }
        static string Exercise(bool recovery)
        {
            var lesson=new Mission(recovery?Return:Command,true);
            var rules=lesson.missionSettings;
            rules.description=recovery?
                $"You are flying a CI-22 Cricket behind Palisade One. Your gun is down to a quarter load and you have used 65 kg of fuel. Join the open port lift from behind and below with gear up. Fly the diamond or press {Plugin.Assist.Value} for approach assist. When service is complete, press Gear to launch again or hold Eject to return to the map.":
                $"You have the controls of Palisade One at 3,100 m. Heading hold is engaged. Look down at the panel and hold Alt in cockpit view. Select PORT for a CI-22 or STBD for a Q-4D, then ARM and the red RELEASE button. Use the BAY key below the display to watch the lift. The lower BAY switch recalls an escort. Press {Plugin.Assist.Value} to hand-fly.";
            rules.playerMode=PlayerMode.Singleplayer;
            rules.allowRespawn=true;rules.playerStartingRank=6;
            rules.Tags.Add(MissionTag.SinglePlayer);rules.Tags.Add(MissionTag.Day);
            lesson.environment.timeOfDay=recovery?10.3f:15.5f;
            lesson.environment.cloudAltitude=1600;
            lesson.environment.cloudRandom=.23f;
            var team=new MissionFaction(Team){startingBalance=5000,playerJoinAllowance=1350,AIAircraftLimit=0};
            foreach(var key in Wing.Types)team.supplies.Add(new UnitCount(key,12));
            team.supplies.Add(new UnitCount(Plugin.Key,2));
            lesson.factions.Add(team);
            lesson.factions.Add(new MissionFaction("Boscali"){preventJoin=true,AIAircraftLimit=0});
            var origin=new Vector3(13000,3100,-17000);
            var rotation=Quaternion.Euler(0,304,0);
            void Add(AircraftDefinition type,string name,bool pilot,Vector3 offset,float fuel,float speed)
            {
                var mounts=new SavedLoadout();
                var kit=type.aircraftParameters.DefaultPlayerLoadout;
                if(kit!=null)foreach(var m in kit.mounts)mounts.Selected.Add(SavedMount.FromMount(m));
                var p=origin+rotation*offset;
                var flight=new SavedAircraft(name){
                    type=type.jsonKey,faction=Team,globalPosition=new GlobalPosition(p.x,p.y,p.z),
                    playerControlled=pilot,rotation=rotation,fuel=fuel,startingSpeed=speed,
                    savedLoadout=mounts,playerControlledPriority=pilot?1:0};
                lesson.aircraft.Add(flight);
            }
            Add(Plugin.Type,Ship,!recovery,Vector3.zero,.65f,recovery?117:145);
            if(recovery)Add(Wing.Type(0),Visitor,true,new Vector3(-39,-78,-380),.8f,128);
            return NewtonsoftHelper.ToJson(lesson);
        }
        static void List(MissionGroup.ResourceGroup __instance,ref IEnumerable<MissionKey> __result)
        {
            if(inbound==null||captain==null||__instance!=MissionGroup.Default)return;
            __result=__result.Concat(new[]{new MissionKey(Return,__instance),new MissionKey(Command,__instance)});
        }
        static bool Read(MissionGroup.ResourceGroup __instance,MissionKey __0,ref string __1,ref bool __result)
        {
            if(__instance!=MissionGroup.Default||__0.Group!=__instance)return true;
            var json=__0.Key==Return?inbound:__0.Key==Command?captain:null;
            if(json==null)return true;
            __1=json;__result=true;
            return false;
        }
        static bool Preview(MissionGroup.ResourceGroup __instance,string __0,ref UniTask<Sprite> __result)
        {
            if(__instance!=MissionGroup.Default||__0!=Return&&__0!=Command||inbound==null||GameManager.IsHeadless)return true;
            try
            {
                bool rec=__0==Return;
                var image=rec?recovery:command;
                if(!image)
                {
                    using var data=typeof(Practice).Assembly.GetManifestResourceStream(rec?"AC91.Lift":"AC91.Wing");
                    if(data==null)return true;
                    using var bytes=new MemoryStream();
                    data.CopyTo(bytes);
                    var texture=new Texture2D(2,2,TextureFormat.RGB24,false){name=__0,hideFlags=HideFlags.HideAndDontSave};
                    if(!texture.LoadImage(bytes.ToArray(),true)){UnityEngine.Object.Destroy(texture);return true;}
                    image=Sprite.Create(texture,new Rect(0,0,texture.width,texture.height),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
                    image.name=__0;image.hideFlags=HideFlags.HideAndDontSave;
                    if(rec)recovery=image;else command=image;
                }
                __result=UniTask.FromResult(image);return false;
            }
            catch(Exception e){Plugin.Fault(e);return true;}
        }
        // Scope the two initial conditions to these exact two authored
        // missions and named flights. Editor maps retain their own setup.
        internal static string Lesson()
        {
            if(GameManager.gameState!=GameState.SinglePlayer)return null;
            var key=MissionManager.CurrentMission?.LoadKey;
            if(!key.HasValue||key.Value.Group!=MissionGroup.Default)return null;
            return key.Value.Key;
        }
    }

    public sealed partial class Palisade
    {
        bool prepared,demonstrating;
        void PracticeStart()
        {
            if(prepared||!Active||bays[0]==null)return;
            var which=Practice.Lesson();
            if(which!=Practice.Return&&which!=Practice.Command){prepared=true;return;}
            if(string.IsNullOrEmpty(plane.NetworkUniqueName))return;
            if(plane.NetworkUniqueName!=Practice.Ship){prepared=true;return;}
            if(!demonstrating)
            {
                Embark(0,1);
                if(which==Practice.Return)
                {
                    bays[0].OpenBerth();
                    targetSpeed=117;
                }
                demonstrating=true;
            }
            if(!GameManager.GetLocalAircraft(out var a)||!a||!a.LocalSim||a.disabled||!a.networked||
                !a.Player||Time.timeScale<=0||!GameplayUI.i||!a.rb)return;
            if(which==Practice.Return)
            {
                if(a.NetworkUniqueName!=Practice.Visitor)return;
                a.UseFuel(65);
                var gun=a.weaponStations.FirstOrDefault(s=>s.FullAmmo>100);
                if(gun!=null)gun.SetAmmoLevel(.25f);
                GameplayUI.i.GameMessage($"Port lift clear. Fly the diamond or press {Plugin.Assist.Value} for assist.");
            }
            else
            {
                if(a!=plane||!LiveCrew||plane.radarAlt<100)return;
                Guide(false);targetSpeed=145;
                GameplayUI.i.GameMessage($"Heading hold   Hold Alt for instruments   {Plugin.Assist.Value} to hand-fly");
            }
            prepared=true;
        }
    }
}
