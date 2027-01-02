using System;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using NuclearOption.SavedMission;
using Mirage;
using U=UnityEngine.Object;

[assembly: AssemblyVersion("1.6.0.0")]
[assembly: AssemblyTitle("NOAirborneCarrier — AC-91 Palisade")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("PalisadeChecks")]

namespace AirborneCarrier
{
    [BepInPlugin("no.airbornecarrier.palisade","NOAirborneCarrier","1.6.0")]
    public sealed class Plugin:BaseUnityPlugin
    {
        internal const string Key="AC91_Palisade";
        internal const int AircraftHash=0x491BAD1;
        internal static Plugin Instance;
        internal static AircraftDefinition Type;
        internal static Harmony Hooks;
        internal static ConfigEntry<KeyCode> Toggle,Assist;
        internal static ConfigEntry<bool> Private,ReserveCradle;
        internal static ConfigEntry<int> Port,Starboard,TextureLimit;
        internal static ConfigEntry<float> Mechanical,Flight,Signals,Wind,GearVoice;
        internal static bool IsOurs(Aircraft a)=>a && a.definition && a.definition.jsonKey==Key;
        internal static void InfoLine(string message)=>Instance.Logger.LogInfo(message);
        internal static void Fault(object e)=>Instance.Logger.LogError(e);
        void Update(){Wing.Refresh();DeckLink.Tick();Operations.Tick();Hands.Tick();Arrival.Update();}
        void LateUpdate(){MapLaunch.Tick();Arrival.Draw();}
        void OnDestroy(){RunwayManifest.Close();EditorIntegration.Close();ManifestPanel.Close();Arrival.Clear();Hands.Close();MapLaunch.Reset();Operations.Reset();DeckLink.Clear();Mechanics.Clear();}
        private void Awake()
        {
            Instance=this;
            TextureLimit=Config.Bind("Graphics","MaximumTextureSize",4096,new ConfigDescription(
                "Largest map edge for the carrier skin and flight deck. Restart the game to apply.",new AcceptableValueList<int>(4096,2048,1024)));
            Mechanical=Config.Bind("Audio","MechanicalVolume",.75f,"Cockpit controls, gear, damage, service and moving lift level from 0 to 1.");
            Flight=Config.Bind("Audio","FlightVolume",.83f,"Original Palisade engine and cabin layers from 0 to 1. Zero uses the standard flight sounds. Restart to apply.");
            Signals=Config.Bind("Audio","SignalVolume",.64f,"Palisade interlocks, touch keys, approach and service tones from 0 to 1.");
            Wind=Config.Bind("Audio","WindVolume",.22f,new ConfigDescription("Wind inside the Palisade cockpit only. The outside follow camera has no wind.",new AcceptableValueRange<float>(0,1)));
            GearVoice=Config.Bind("Audio","RaiseGearVolume",.36f,new ConfigDescription("Spoken raise gear reminder for this carrier only.",new AcceptableValueRange<float>(0,1)));
            Toggle=Config.Bind("Controls","Operations",KeyCode.End,"Open or hide carrier operations in a mission.");
            const string types="0 = CI-22, 1 = Q-4D, 2 = T/A-30, 3 = FS-20. Each setting fills a bay. Applies to new aircraft.";
            Port=Config.Bind("Hangars","Port",0,types);
            Starboard=Config.Bind("Hangars","Starboard",0,types);
            ReserveCradle=Config.Bind("Hangars","PatrolServiceCradle",true,"Leave the middle starboard berth free on an AI patrol called from the map, so airfield pilots can dock immediately.");
            Assist=Config.Bind("Controls","Couple",KeyCode.Insert,"Approach assist, wave off, cancel a reserved launch, redeploy or disengage the carrier flight director.");
            Private=Config.Bind("Multiplayer","PrivateDeckLink",false,"Experimental. Enable only in private games where the host and all players use the same Palisade build.");
            Hooks=new Harmony("no.airbornecarrier.palisade");
            Practice.Install(Hooks);
            Runways.Install(Hooks);
            RunwayManifest.Install(Hooks);
            MapLaunch.Install(Hooks);
            Hands.Install(Hooks);
            Vls.Install(Hooks);
            MarineGuns.Install(Hooks);
            Palisade.InstallFlaps(Hooks);
            PalisadeAudio.Install(Hooks);
            HudCleanup.Install(Hooks);
            Startup.Install(Hooks);
            EditorIntegration.Install(Hooks);
            Bay.InstallPilot(Hooks);
            Escort.Install(Hooks);
            Hooks.Patch(AccessTools.Method(typeof(CameraOrbitState),"UpdateState"),postfix:new HarmonyMethod(typeof(Operations),nameof(Operations.LiftCamera)));
            Hooks.Patch(AccessTools.Method(typeof(Pilot),"Fire"),prefix:new HarmonyMethod(typeof(Operations),nameof(Operations.Suppress)));
            Hooks.Patch(AccessTools.Method(typeof(Aircraft),"FilterInputs"),postfix:new HarmonyMethod(typeof(Palisade),nameof(Palisade.Steer)));
            var catalogue=AccessTools.DeclaredMethod(typeof(Encyclopedia),"AfterLoad",System.Type.EmptyTypes);
            Hooks.Patch(catalogue,postfix:new HarmonyMethod(typeof(Plugin),nameof(Assemble)){priority=Priority.Last});
            Hooks.Patch(AccessTools.Method(typeof(Aircraft),"SetSimplePhysics"),prefix:new HarmonyMethod(typeof(Bay),nameof(Bay.StillFlying)));
            Hooks.Patch(AccessTools.Method(typeof(Aircraft),"SetComplexPhysics"),prefix:new HarmonyMethod(typeof(Plugin),nameof(KeepCompound)));
            Hooks.Patch(AccessTools.Method(typeof(LiveryBehaviour),"SetKey"),prefix:new HarmonyMethod(typeof(Plugin),nameof(UseCoating)));
            Hooks.Patch(AccessTools.Method(typeof(Aircraft),"SetCockpitRenderers"),postfix:new HarmonyMethod(typeof(Plugin),nameof(View)));
            Hooks.Patch(AccessTools.Method(typeof(Unit),"InitializeUnit"),postfix:new HarmonyMethod(typeof(Plugin),nameof(Ready)));
            Hooks.Patch(AccessTools.Method(typeof(AeroPart),"ApplyDamage"),postfix:new HarmonyMethod(typeof(Plugin),nameof(Damage)));
            Hooks.Patch(AccessTools.Method(typeof(AeroPart),"Break"),prefix:new HarmonyMethod(typeof(Plugin),nameof(Fracture)));
            Hooks.Patch(AccessTools.Method(typeof(StatusDisplay),"Initialize"),prefix:new HarmonyMethod(typeof(Plugin),nameof(Hud)));
            InfoLine("AC-91 Palisade / aircraft registration armed");
        }
        // Keep the native compound mode for the large aircraft. Each section
        // still has its own aerodynamic job, health, hit volume and break event.
        static bool KeepCompound(Aircraft __instance)
        {
            if(!Bay.StillFlying(__instance)||Bay.Suspended.Contains(__instance))return false;
            if(!IsOurs(__instance))return true;
            if(!__instance.simplePhysics)__instance.SetSimplePhysics();
            return false;
        }
        static bool UseCoating(Aircraft ___aircraft)=>!IsOurs(___aircraft);
        static void Ready(Unit __instance)
        {
            if(!(__instance is Aircraft a))return;
            if(IsOurs(a))a.GetComponent<Palisade>().Bind();
            else if(!a.IsServer&&DeckLink.Client&&a.definition&&Wing.Fits(a.definition))
            {
                foreach(var ship in Palisade.Fleet)
                    if(ship&&ship.plane&&ship.plane.NetworkHQ==a.NetworkHQ&&
                       ship.bays.Any(b=>b!=null&&(b.Point-a.transform.position).sqrMagnitude<35*35))
                    {Wing.GuestAudio(a);break;}
            }
        }
        // A nested panel is attached to the next spar. Simple-mode separation
        // consumes a root-relative offset, even for a hit on a child panel.
        static void Fracture(AeroPart __instance,ref Vector3 __1)
        {
            if(__instance.parentUnit is Aircraft a&&IsOurs(a)&&__instance.HasSimplePhysics())
                __1=__instance.transform.position-a.transform.position;
        }
        static void Damage(AeroPart __instance)
        {
            if(__instance.parentUnit is Aircraft a&&IsOurs(a))a.GetComponent<Palisade>()?.Hit(__instance);
        }
        static void Hud(StatusDisplay __instance,Aircraft __0)
        {
            if(!IsOurs(__0))return;
            foreach(var part in Native.Get<List<PartStatusDisplay>>(__instance,"statusDisplays"))
                if(part.partImage.name=="KEEL")part.partImage.name=__0.name;
        }
        static void View(Aircraft __instance,bool __0)
        {
            if(IsOurs(__instance))__instance.GetComponent<Palisade>()?.InternalView(__0);
        }
        static void Assemble(Encyclopedia __instance)
        {
            try
            {
                if(Encyclopedia.Lookup.ContainsKey(Key))return;
                if(Type==null)
                {
                    var existing=__instance.aircraft.First(x=>x.jsonKey=="CargoJet1");
                    var reference=existing.unitPrefab.GetComponent<Aircraft>();
                    Assets.Load(reference);
                    var definition=U.Instantiate(existing);
                    definition.name=definition.jsonKey=Key;
                    definition.unitName=definition.WorkshopTag="AC-91 Palisade";
                    definition.RichPresenceOverride="";
                    definition.code="AC-91";
                    definition.bogeyName="Airborne carrier";
                    definition.roleIdentity=new RoleIdentity{antiAir=1f,antiSurface=1f,antiRadar=1f,antiMissile=1f};
                    definition.description="Twin hangars, dorsal resupply lift, 80 rotary launch cells, automatic laser and four rotary guns. Armored center section. Air start at small fields. Approach a friendly lift from behind and below with gear up. Hold Alt to operate the cockpit.";
                    definition.length=149.53f;definition.width=268;definition.height=31.66f;
                    definition.spawnOffset=new Vector3(0,13.89f,0);definition.restRotation=Vector3.zero;
                    definition.radarSize=134;definition.visibleRange=23000;definition.value=475;
                    definition.captureCapacity=0;definition.manpower=3;
                    definition.armorTier=1.5f;definition.damageTolerance=2.4f;definition.impactTolerance=67;
                    definition.mapIcon=Assets.Symbol;definition.mapIconSize=1.85f;
                    definition.maxEditorHeight=14000;
                    var ap=definition.aircraftParameters=U.Instantiate(existing.aircraftParameters);
                    ap.name=Key+"_Flight";
                    ap.aircraftName=definition.unitName;ap.rankRequired=0;
                    ap.takeoffMusic=null;ap.DefaultFuelLevel=.65f;
                    ap.aircraftGLimit=2.7f;ap.maxSpeed=239;ap.takeoffDistance=1550;ap.takeoffSpeed=83;
                    ap.approachSpeed=92;ap.landingSpeed=79;ap.shortLandingSpeed=76;
                    ap.cornerSpeed=143;ap.minimumRadarAlt=600;ap.turningRadius=5100;
                    ap.groundTurningRadius=72;ap.cruiseThrottle=.67f;ap.PIDReferenceAirspeed=180;
                    ap.liveries=new List<AircraftParameters.Livery>();
                    foreach(var f in __instance.factions)ap.liveries.Add(new AircraftParameters.Livery{name="Service grey",faction=f});
                    // Keep the installed transport HUD instruments for both supported HUD modes.
                    ap.HUDExtras=existing.aircraftParameters.HUDExtras;
                    ap.physicalHUDExtras=existing.aircraftParameters.physicalHUDExtras;
                    var builder=new Airframe(definition,__instance);
                    builder.Build(reference);
                    definition.CacheMass();
                    definition.aircraftInfo=new AircraftInfo{emptyWeight=definition.mass,maxWeight=definition.mass+690000,maxSpeed=ap.maxSpeed*3.6f,stallSpeed=227,maneuverability=2.7f};
                    Type=definition;
                }
                ((INetworkDefinition)Type).LookupIndex=__instance.IndexLookup.Count;
                __instance.IndexLookup.Add(Type);
                __instance.aircraft.Add(Type);
                Encyclopedia.Lookup.Add(Key,Type);
                Native.Set(__instance,"aircraftAndVehiclesCache",null);
                Wing.Refresh(true);
                Practice.Create();
                InfoLine("Registered "+Type.unitName+" at "+((INetworkDefinition)Type).LookupIndex+" empty mass "+Type.mass);
            }
            catch(Exception e){Fault("Registration failed: "+e);}
        }
    }

    internal static class Native
    {
        static readonly Dictionary<(Type,string),FieldInfo> fields=new Dictionary<(Type,string),FieldInfo>();
        internal static FieldInfo Field(object o,string key)
        {
            var id=(o.GetType(),key);
            if(!fields.TryGetValue(id,out var field))
                fields[id]=field=AccessTools.Field(id.Item1,key)??throw new MissingFieldException(id.Item1.Name,key);
            return field;
        }
        internal static T Get<T>(object o,string key)=>(T)Field(o,key).GetValue(o);
        internal static void Set(object o,string key,object value)=>Field(o,key).SetValue(o,value);
        internal static void ClearArray(object o,string name)
        {
            var f=Field(o,name);
            f.SetValue(o,Array.CreateInstance(f.FieldType.GetElementType(),0));
        }
        internal static void CopyFields(object a,object b,params string[] names)
        {
            foreach(var name in names)Set(b,name,Get<object>(a,name));
        }
        internal static Transform Point(Transform parent,string name,Vector3 position)
        {
            var go=new GameObject(name){layer=parent.gameObject.layer};
            go.transform.SetParent(parent,false);go.transform.position=position;
            return go.transform;
        }
    }
}
