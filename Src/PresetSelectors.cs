using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    // Both the airbase preview and the editor have native dropdowns. Change
    // them as a batch, then let the owning screen rebuild once. Never alter
    // the livery, a global default or any other aircraft's selectors.
    internal static class PresetSelectors
    {
        internal static PresetSpec Read(Loadout source,float fuel)
        {
            var kit=Presets.FromLoadout(Plugin.Type,source,fuel);
            if(kit!=null)kit.fuel=Mathf.RoundToInt(fuel*100);
            return kit;
        }
        internal static bool Set(object owner,Slider slider,Sortie kit)
        {
            if(kit.error!=null||!slider||kit.fuel<slider.minValue||kit.fuel>slider.maxValue)return false;
            var selectors=Native.Get<List<WeaponSelector>>(owner,"weaponSelectors");
            if(selectors==null||selectors.Count!=kit.loadout.mounts.Count||selectors.Any(x=>!x))return false;
            var original=selectors.Select(s=>s.GetValue()).ToArray();
            for(int i=0;i<selectors.Count;i++)
            {
                var mount=kit.loadout.mounts[i].WeaponMount;
                selectors[i].SetValue(mount);
                if(selectors[i].GetValue()==mount)continue;
                // A native filter (e.g. an airfield restriction) can remove
                // options even after the catalogue and HQ checks passed.
                for(int j=0;j<=i;j++)selectors[j].SetValue(original[j]);
                return false;
            }
            return true;
        }
    }
}
