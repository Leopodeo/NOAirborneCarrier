using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace AirborneCarrier
{
    // Keep the game's thresholds, annunciators and original voice. The two
    // indicators send the reminder to the same UI source as unrelated effects.
    // Replace only their raise-gear call, leaving the global mixer untouched.
    internal static class PalisadeAudio
    {
        static readonly FieldInfo channel=AccessTools.Field(typeof(SoundManager),"interfaceSource");

        internal static void Install(Harmony h)
        {
            // Route the actual camera gain assignment. Silencing a source
            // later in the frame alone can leave a noise burst on the DSP.
            try
            {
                var update=AccessTools.DeclaredMethod(typeof(CameraStateManager),"Update");
                if(update!=null)h.Patch(update,transpiler:new HarmonyMethod(typeof(PalisadeAudio),nameof(WindRoute)));
            }
            catch(Exception e){Plugin.InfoLine("AC-91 using late wind control. "+e.Message);}
            foreach(var type in new[]{typeof(GearIndicator),typeof(PhysicalGearIndicator)})
            {
                try
                {
                    var refresh=AccessTools.DeclaredMethod(type,"Refresh");
                    if(refresh!=null)h.Patch(refresh,transpiler:new HarmonyMethod(typeof(PalisadeAudio),nameof(RaiseGear)));
                }
                catch(Exception e)
                {
                    Plugin.InfoLine("AC-91 kept standard "+type.Name+" voice. "+e.Message);
                }
            }
        }

        static IEnumerable<CodeInstruction> WindRoute(IEnumerable<CodeInstruction> instructions)
        {
            var field=AccessTools.Field(typeof(CameraStateManager),nameof(CameraStateManager.windNoiseExternal));
            var setter=AccessTools.PropertySetter(typeof(AudioSource),nameof(AudioSource.volume));
            var assign=AccessTools.Method(typeof(PalisadeAudio),nameof(CameraGain));
            bool target=false,matched=false;
            foreach(var op in instructions)
            {
                if(op.opcode==OpCodes.Ldfld&&Equals(op.operand,field))target=true;
                if((op.opcode==OpCodes.Call||op.opcode==OpCodes.Callvirt)&&Equals(op.operand,setter))
                {
                    if(target)
                    {
                        op.opcode=OpCodes.Call;op.operand=assign;matched=true;
                    }
                    target=false;
                }
                yield return op;
            }
            if(!matched)Plugin.InfoLine("AC-91 using late wind control. No camera wind setter.");
        }
        internal static bool Exterior(CameraStateManager cam)
            =>cam&&cam.currentState!=cam.freeState&&cam.currentState!=cam.cockpitState;
        static void CameraGain(AudioSource source,float value)
        {
            if(!source)return;
            var cam=CameraStateManager.i;
            if(Exterior(cam)&&cam.windNoiseExternal==source&&cam.followingUnit is Aircraft a&&Plugin.IsOurs(a))
                value=0;
            source.volume=value;
        }

        static IEnumerable<CodeInstruction> RaiseGear(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            var hud=__originalMethod.DeclaringType;
            var plane=AccessTools.Field(hud,"aircraft");
            var raise=AccessTools.Field(hud,"raiseGearVoice");
            var native=AccessTools.Method(typeof(SoundManager),nameof(SoundManager.PlayInterfaceOneShot));
            var play=AccessTools.Method(typeof(PalisadeAudio),nameof(PlayReminder));
            bool selected=false,matched=false;
            foreach(var op in instructions)
            {
                if(selected&&op.opcode==OpCodes.Call&&Equals(op.operand,native)&&plane?.FieldType==typeof(Aircraft))
                {
                    // The original clip is already on the stack. Pass the
                    // indicator's own aircraft too, retaining branch labels.
                    op.opcode=OpCodes.Ldarg_0;op.operand=null;
                    yield return op;
                    yield return new CodeInstruction(OpCodes.Ldfld,plane);
                    yield return new CodeInstruction(OpCodes.Call,play);
                    selected=false;matched=true;
                    continue;
                }
                if(op.opcode!=OpCodes.Nop)selected=op.opcode==OpCodes.Ldfld&&Equals(op.operand,raise);
                yield return op;
            }
            if(!matched)Plugin.InfoLine("AC-91 kept standard "+hud.Name+" voice. No matching raise-gear call.");
        }

        static void PlayReminder(AudioClip clip,Aircraft a)
        {
            if(channel==null||!Plugin.IsOurs(a)||!GameManager.IsLocalAircraft(a)||!a.TryGetComponent<Palisade>(out var ship))
            {
                SoundManager.PlayInterfaceOneShot(clip);
                return;
            }
            if(!clip||!SoundManager.i||Time.unscaledTime<ship.repeatGearAt)return;
            var source=channel.GetValue(SoundManager.i) as AudioSource;
            float gain=Mechanics.GearVoice;
            if(!source||gain<=0)return;
            // HUD changes or a brief speed excursion can trigger both indicators.
            // One warning at a time, independently for each piloted carrier.
            ship.repeatGearAt=Time.unscaledTime+Mathf.Max(1.5f,clip.length);
            source.PlayOneShot(clip,gain);
        }
    }

    public sealed partial class Palisade
    {
        internal float repeatGearAt;
    }
}
