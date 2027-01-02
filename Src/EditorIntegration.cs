using System;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.MultiSelect;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    internal static partial class EditorIntegration
    {
        static AircraftOptions owner;
        static SavedAircraft aircraft;
        static TMP_Text label;
        static object session;
        static UnitSelection selection;
        static int releasedFrame=-1;
        internal static Button Entry {get;private set;}

        internal static void Install(Harmony h)
        {
            CarrierKits.Install(h);
            Register();
            if(!registered)return;
            void After(Type t,string name,string patch)
                =>h.Patch(AccessTools.Method(t,name),postfix:new HarmonyMethod(typeof(EditorIntegration),patch));
            void Before(Type t,string name,string patch)
                =>h.Patch(AccessTools.Method(t,name),prefix:new HarmonyMethod(typeof(EditorIntegration),patch));
            After(typeof(MissionEditor),nameof(MissionEditor.RegisterNewUnit),nameof(Placed));
            After(typeof(UnitCopyPaste),nameof(UnitCopyPaste.CopyPaste),nameof(Copied));
            After(typeof(Spawner),"AfterSpawn",nameof(Spawned));
            After(typeof(AircraftOptions),nameof(AircraftOptions.OnTargetsChanged),nameof(Selected));
            After(typeof(AircraftOptions),nameof(AircraftOptions.Cleanup),nameof(Cleanup));
            Before(typeof(MissionEditor),"LoadMissionAsync",nameof(LeavingMission));
            Before(typeof(MissionEditor),nameof(MissionEditor.ExitEditor),nameof(LeavingMission));
            Before(typeof(MissionEditorInput),"Update",nameof(Shortcuts));
            Before(typeof(EditorCameraNavigator),"Update",nameof(AllowEditor));
            Before(typeof(CameraFreeState),nameof(CameraFreeState.UpdateState),nameof(AllowEditor));
            Before(typeof(CameraOrbitState),"Inputs",nameof(AllowEditor));
            Before(typeof(EditorTabs),nameof(EditorTabs.ToggleMapTab),nameof(AllowEditor));
        }

        static void LeavingMission()
        {
            if(GameManager.gameState!=GameState.Editor)return;
            ClosePanel();
            // Focus parents the orbit camera to the aircraft. Release it before
            // the editor destroys that hierarchy or the camera is enabled twice.
            var camera=CameraStateManager.i;
            if(camera&&camera.followingUnit is Aircraft a&&Plugin.IsOurs(a))
                camera.SetFollowingUnit(null);
        }

        static SavedAircraft Target(AircraftOptions options)
        {
            if(!options||GameManager.gameState!=GameState.Editor)return null;
            var targets=Native.Get<MultiSelect<SavedUnit>>(options,"targets")?.Targets;
            return targets?.Count==1&&targets[0] is SavedAircraft a&&a.type==Plugin.Key&&
                a.Unit is Aircraft unit&&Plugin.IsOurs(unit)?a:null;
        }

        // Keep all native weapon selectors and the native fuel slider. The
        // hangar action lives in the same slot NO uses for unit inventory.
        static void Selected(AircraftOptions __instance)
        {
            var target=Target(__instance);
            if(target==null){Close();return;}
            if(owner==__instance&&aircraft==target&&Entry){Refresh();return;}
            Close();
            var unit=Native.Get<UnitPanel>(__instance,"unitMenu");
            var source=Native.Get<Button>(unit,"inventoryButton");
            var button=U.Instantiate(source,source.transform.parent,false);
            button.name="AC-91 / Hangar";
            button.transform.SetSiblingIndex(source.transform.GetSiblingIndex()+1);
            button.onClick=new Button.ButtonClickedEvent();
            button.onClick.AddListener(()=>Open(button));
            button.interactable=true;
            owner=__instance;aircraft=target;Entry=button;
            label=button.GetComponentInChildren<TMP_Text>(true);
            if(label)
            {
                label.richText=false;
                label.enableAutoSizing=true;
                label.fontSizeMax=Mathf.Max(label.fontSize,14f);
                label.fontSizeMin=label.fontSizeMax*.75f;
                label.textWrappingMode=TextWrappingModes.NoWrap;
                label.overflowMode=TextOverflowModes.Ellipsis;
            }
            Refresh();
            button.gameObject.SetActive(true);
            FixLayout.RebuildRootEndOfFrame(unit.gameObject);
        }

        static void Refresh()
        {
            if(!label||aircraft==null)return;
            var plan=Read(aircraft)??Manifest.Default();
            label.text="Hangar   "+Manifest.Summary(plan);
        }

        static bool Current()
        {
            if(!Entry||!Entry.isActiveAndEnabled||!owner||aircraft==null||Target(owner)!=aircraft||
                !MissionEditor.i||!UnitSelection.i||MissionManager.CurrentMission?.aircraft.Contains(aircraft)!=true)
                return false;
            // The editor destroys a deselected panel at the end of the frame.
            // Until then its cached targets may already be out of date.
            var current=UnitSelection.i.SelectionDetails;
            return current is UnitSelectionDetails unit&&unit.SavedUnit==aircraft||
                current is AlternativeSpawnPointSelectionDetails alt&&alt.SavedUnit==aircraft;
        }

        static void Open(Button source)
        {
            if(!source||source!=Entry||session!=null||ManifestPanel.Visible||!Current())return;
            var token=session=new object();
            selection=UnitSelection.i;
            UnitSelection.DisallowSelection(token,true);
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
            try
            {
                var plan=Manifest.Decode(Read(aircraft))??Manifest.Standard(Plugin.Port.Value,Plugin.Starboard.Value);
                var equipment=PresetSelectors.Read(((Aircraft)aircraft.Unit).loadout,aircraft.fuel);
                ManifestPanel.OpenPlan(source.transform,plan,null,equipment,
                    (value,fit)=>Finish(token,value,fit),()=>Finish(token,null));
            }
            catch
            {
                ClosePanel();
                throw;
            }
        }

        static void Finish(object token,string value,PresetSpec equipment=null)
        {
            // A stale event from an old panel must never modify the new selection.
            if(token!=session)return;
            Release();
            if(!Current())return;
            if(!string.IsNullOrEmpty(value)&&value.Length<=Limit&&Manifest.Decode(value)!=null)
            {
                if(equipment==null||ApplyKit(equipment))
                {
                    Store(aircraft,value);
                    Refresh();
                }
                else label.text="Kit unavailable. Hangar unchanged.";
            }
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(Entry.gameObject);
        }

        static bool ApplyKit(PresetSpec equipment)
        {
            var kit=new Sortie(Plugin.Type,null,Presets.Custom,equipment);
            var fuel=Native.Get<Slider>(owner,"fuelSlider");
            if(!PresetSelectors.Set(owner,fuel,kit))return false;
            var saved=new SavedLoadout();
            foreach(var m in kit.loadout.mounts)saved.Selected.Add(SavedMount.FromMount(m));
            aircraft.savedLoadout=saved;
            fuel.value=kit.fuel;
            aircraft.fuel=kit.fuel;
            owner.RebuildAircraftLoadout();
            return true;
        }

        static void Release()
        {
            if(selection&&selection==UnitSelection.i)UnitSelection.DisallowSelection(session,false);
            session=null;selection=null;releasedFrame=Time.frameCount;
        }

        // Do not let a close keystroke, the map key or a delete command fall
        // through to the editor while editing a manifest.
        static bool AllowEditor()=>session==null&&releasedFrame!=Time.frameCount;
        static bool Shortcuts()
        {
            if(session==null)return AllowEditor();
            if(!Current()||!ManifestPanel.Visible)ClosePanel();
            else if(MissionEditorInput.IsEscapeDown)Back();
            return false;
        }
        internal static void Back()
        {
            if(session==null||!ManifestPanel.Visible)return;
            var back=ManifestPanel.Get("back");
            if(back&&back.IsInteractable())back.onClick.Invoke();
            else ManifestPanel.Cancel();
        }
        static void ClosePanel()
        {
            if(session==null)return;
            Release();
            ManifestPanel.Close();
        }
        static void Cleanup(AircraftOptions __instance)
        {
            if(owner==__instance)Close();
        }
        internal static void Close()
        {
            ClosePanel();
            if(Entry)
            {
                Entry.gameObject.SetActive(false);
                U.Destroy(Entry.gameObject);
            }
            Entry=null;label=null;owner=null;aircraft=null;
        }
    }
}
