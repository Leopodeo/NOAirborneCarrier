using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using TMPro;
using UnityEngine;

namespace AirborneCarrier
{
    // Only the local Palisade's instantiated panel. The transport's shared HUD
    // prefab and all flight instruments remain under the game's control.
    internal static class HudCleanup
    {
        internal static void Install(Harmony h)
        {
            try
            {
                var screen=typeof(PhysicalLoadingScreen);
                h.Patch(AccessTools.DeclaredMethod(screen,nameof(PhysicalLoadingScreen.Initialize)),
                    postfix:new HarmonyMethod(typeof(HudCleanup),nameof(Standby)));
                h.Patch(AccessTools.DeclaredMethod(screen,nameof(PhysicalLoadingScreen.PlayStartupAnimation)),
                    prefix:new HarmonyMethod(typeof(HudCleanup),nameof(Begin)),
                    postfix:new HarmonyMethod(typeof(HudCleanup),nameof(Observe)));
                h.Patch(AccessTools.DeclaredMethod(typeof(BootHandler),"TryStartHUD"),
                    prefix:new HarmonyMethod(typeof(HudCleanup),nameof(BeforeStart)));
            }
            catch(Exception e){Plugin.InfoLine("AC-91 physical HUD startup hook unavailable. "+e);}
        }

        // On a runway Initialize caches the bar geometry but leaves the sample
        // text and full bar visible. Keep the instance registered for BootHandler
        // even on starts where the pilot never receives a throttle prompt.
        static void Standby(PhysicalLoadingScreen __instance,Aircraft __0,TextMeshPro ___appNameText)
        {
            if(!Plugin.IsOurs(__0)||__instance.IsPlaying)return;
            __instance.SetActive(false);
            if(___appNameText)___appNameText.text=string.Empty;
        }

        // The player can switch HUD modes between the throttle prompt and
        // the first instrument. Release any centres hidden by BootHandler.Start
        // even when the game skips its 3D animation in legacy mode.
        static bool BeforeStart(Aircraft ___aircraft,ref bool ___hudStarted,ref bool ___hudHidden)
        {
            if(___hudStarted||!Plugin.IsOurs(___aircraft))return true;
            var root=PhysicalHUDRoot.i;
            var manager=PhysicalHUDAppManager.i;
            bool current=GameManager.IsLocalAircraft(___aircraft)&&(!manager||manager.Aircraft==___aircraft);
            if(current&&manager&&root&&root.LoadingScreen&&HUDModeManager.i&&HUDModeManager.i.IsPhysical3D)return true;
            if(current&&root&&___hudHidden)
            {
                if(root.HMDCenterController)root.HMDCenterController.gameObject.SetActive(true);
                if(root.HUDCenterController)root.HUDCenterController.gameObject.SetActive(true);
                if(manager)manager.SetVisorDockingAllowed(true);
            }
            ___hudHidden=false;
            ___hudStarted=true;
            return false;
        }

        static void Begin(PhysicalLoadingScreen __instance,ref CancellationToken __0,out Startup __state)
        {
            __state=null;
            var root=PhysicalHUDRoot.i;
            var manager=PhysicalHUDAppManager.i;
            if(!root||root.LoadingScreen!=__instance||!manager||!Plugin.IsOurs(manager.Aircraft))return;
            __instance.SetActive(true);
            manager.SetVisorDockingAllowed(false);
            __state=new Startup(root,manager,__instance,__0);
            __0=__state.Token;
        }

        static void Observe(Startup __state,ref UniTask __result)
        {
            if(__state!=null)__result=__state.Complete(__result);
        }

        // A disabled aircraft loses its own apps, but shares the compass,
        // ladder and overlays with the next aircraft. Native early cancellation
        // exits before those are restored. Take one snapshot per ground start.
        sealed class Startup
        {
            readonly PhysicalHUDRoot root;
            readonly PhysicalHUDAppManager manager;
            readonly PhysicalLoadingScreen screen;
            readonly (Transform item,Vector3 position,Vector3 scale)[] poses;
            readonly CancellationTokenSource lifetime;
            internal CancellationToken Token=>lifetime.Token;

            internal Startup(PhysicalHUDRoot root,PhysicalHUDAppManager manager,PhysicalLoadingScreen screen,CancellationToken owner)
            {
                this.root=root;this.manager=manager;this.screen=screen;
                lifetime=CancellationTokenSource.CreateLinkedTokenSource(owner,screen.destroyCancellationToken);
                var apps=manager.Apps;
                poses=new (Transform,Vector3,Vector3)[apps.Length+3];
                var center=root.HUDCenterController;
                void Save(int index,Component item)
                {
                    if(item)poses[index]=(item.transform,item.transform.localPosition,item.transform.localScale);
                }
                Save(0,center.PitchLadderRenderer);
                Save(1,center.CompassTapeRenderer);
                Save(2,center.CompassInRenderer);
                for(int i=0;i<apps.Length;i++)Save(i+3,apps[i]);
            }

            internal async UniTask Complete(UniTask animation)
            {
                try{await animation;}
                catch(OperationCanceledException) when(Token.IsCancellationRequested){}
                catch(Exception e){Plugin.Fault("AC-91 physical HUD startup interrupted. "+e);}
                finally
                {
                    bool interrupted=Token.IsCancellationRequested||!screen||screen.gameObject.activeSelf;
                    lifetime.Dispose();
                    if(interrupted&&root&&root.gameObject.scene.isLoaded&&(!root.LoadingScreen||root.LoadingScreen==screen))
                    {
                        foreach(var p in poses)
                        {
                            if(!p.item)continue;
                            p.item.localScale=p.scale;
                            p.item.localPosition=p.position;
                        }
                        if(screen)screen.SetActive(false);
                        if(manager)manager.SetVisorDockingAllowed(true);
                        root.SetOverlaysActive(true);
                    }
                }
            }
        }
    }
}
