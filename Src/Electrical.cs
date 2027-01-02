using System.Collections.Generic;
using UnityEngine;
namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        // One generator switch per opposing pair. The battery, draw curve,
        // recharge and auxiliary loads remain on the native power supply.
        bool groundConnected;
        // The native battery otherwise starts at zero on the ground. Give
        // a freshly parked hull one starting charge. No refills on relight,
        // re-entry, equipment isolation or damage.
        void ConnectGroundPower()
        {
            if(groundConnected)return;
            groundConnected=true;
            var supply=plane.GetPowerSupply();
            if(!supply||!plane.IsLanded()||supply.GetCharge()>.001f)return;
            Native.Set(supply,"charge",Native.Get<float>(supply,"maxCharge")*.30f);
            supply.enabled=true;
        }
        internal int isolated;
        internal bool ownerPower=true;
        internal bool Powered
        {
            get
            {
                if(!plane.LocalSim&&DeckLink.Online)return ownerPower;
                var source=plane.GetPowerSupply();
                return source&&source.GetPowerAvailable()>.001f;
            }
        }
        internal bool Connected(int i)=>(isolated&(1<<i))==0;
        internal void SetGenerators(int mask)
        {
            mask&=15;
            if(mask==isolated)return;
            var supply=plane.GetPowerSupply();
            if(!supply)return;
            var sources=new List<IEngine>(8);
            for(int i=0;i<engines.Count;i++)
            {
                var fan=engines[i];
                if(fan&&(mask&(1<<(i%4)))==0)sources.Add(fan);
            }
            Native.Set(supply,"engineInterfaces",sources.ToArray());
            isolated=mask;
            supply.enabled=true;
            nextPage=0;
        }
        string ToggleGenerator(int i)
        {
            if(!plane.LocalSim||!plane.GetPowerSupply())return "NO CONTROL";
            SetGenerators(isolated^(1<<i));
            if(isolated==15)return "ALL GENERATORS OFF    BATTERY ONLY";
            return "GEN "+(i+1)+(Connected(i)?" ONLINE":" ISOLATED")+"    ENGINES "+(i+1)+" / "+(i+5);
        }
    }
}
