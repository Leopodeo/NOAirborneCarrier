using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        const float ServiceReserve=15000;
        internal int engineCuts;
        int confirmCut=-1,lastCellCount;
        float cutUntil,ignitionUntil;
        readonly List<string> alerts=new List<string>();
        readonly HashSet<string> acknowledged=new HashSet<string>();
        readonly List<string> inspectedSections=new List<string>();
        static readonly string[] cellIds={"PLENUM.P","ROOT.P","MID.P","OUT.P","PLENUM.S","ROOT.S","MID.S","OUT.S","KEEL"};
        readonly FuelTank[] cells=new FuelTank[cellIds.Length];
        float nextSurvey,measureAt,lastTank,lastIssue,fuelRate=-1,netPower,lastCharge;
        internal int NewWarnings{get;private set;}
        internal bool Cut(int i)=>(engineCuts&(1<<i))!=0;
        bool MayOperate=>plane&&plane.LocalSim&&Active&&LiveCrew&&GameManager.IsLocalAircraft(plane);
        bool EngineLost(int n)=>n>=engines.Count||!engines[n]||!Native.Get<bool>(engines[n],"operable")||
            gauges!=null&&gauges[n].Failed;
        bool Confirmed(int n)=>confirmCut==n&&Time.time<cutUntil;
        string ConfirmShutdown(int index)
        {
            confirmCut=index;cutUntil=Time.time+4;
            return index==8?"CONFIRM ALL ENGINES OFF":"CONFIRM ENGINE "+(index+1)+" CUTOFF";
        }
        // Inhibit just the fuel request of this TF-91. The native fan still
        // integrates spool, loss of thrust, generator RPM and damage. Do not
        // write operable or condition, both belong to the damage model.
        void SetCut(int n,bool stop)
        {
            if(Cut(n)==stop)return;
            var fan=engines[n];
            if(fan)
            {
                if(stop)Native.Set(fan,"hasFuel",false);
                Native.Set(fan,"lastFuelCheck",stop?float.PositiveInfinity:Time.timeSinceLevelLoad-2);
            }
            engineCuts^=1<<n;
            nextPage=nextSurvey=0;
        }
        internal string EngineValve(int n)
        {
            if(!MayOperate||n<0||n>=engines.Count)return "NO CONTROL";
            if(EngineLost(n))return "ENGINE FAILED";
            bool close=!Cut(n);
            if(close&&!Confirmed(n))return ConfirmShutdown(n);
            confirmCut=-1;
            SetCut(n,close);
            return "ENGINE "+(n+1)+(close?" FUEL OFF":plane.Ignition?" RELIGHT":" FUEL ON");
        }
        internal string MasterIgnition()
        {
            if(!MayOperate)return "NO CONTROL";
            if(Time.time<ignitionUntil)return "WAIT FOR IGNITION";
            if(plane.Ignition&&!Confirmed(8))return ConfirmShutdown(8);
            confirmCut=-1;
            bool start=!plane.Ignition;
            if(start&&plane.GetFuelQuantity()<=0)return "NO FUEL";
            if(start&&engineCuts==255)return "OPEN FUEL VALVES";
            if(plane.IsServer)plane.NetworkIgnition=start;
            else plane.CmdToggleIgnition();
            // Same one-shot notification as the game's engine key. Without
            // it the emergency switch could start the fans but leave the HUD
            // waiting for throttle, which would then shut them off again.
            if(start&&startup!=null&&plane.TryGetPilotPlayerState(out var pilot)&&
               !Native.Get<bool>(pilot,"hasUsedThrottle"))
            {
                var first=Native.Get<Action<bool>>(pilot,"OnFirstThrottleUse");
                if(first!=null)
                {
                    Native.Set(pilot,"hasUsedThrottle",true);
                    first(true);
                }
            }
            ignitionUntil=Time.time+.75f;
            nextPage=nextSurvey=0;
            return start?"MASTER IGNITION ON":"MASTER IGNITION OFF";
        }
        internal string EmergencyPower()
        {
            if(!MayOperate)return "NO CONTROL";
            confirmCut=-1;
            SetGenerators(0);
            bool live=false;
            for(int i=0;i<engines.Count;i++)if(!EngineLost(i))
            {
                live=true;
                SetCut(i,false);
            }
            if(!live)return "NO ENGINE AVAILABLE";
            if(!plane.Ignition)return MasterIgnition();
            if(plane.GetFuelQuantity()<=0)return "NO FUEL";
            return "GEN BUS CONNECTED   FUEL ON";
        }

        static string FuelFault(FuelTank cell)
        {
            if(!cell)return "LOST";
            if(Native.Get<bool>(cell,"onFire"))return "FIRE";
            if(Native.Get<bool>(cell,"ruptured"))return "BURST";
            if(Native.Get<float>(cell,"leakRate")>0)return "LEAK";
            return null;
        }
        FuelTank Cell(int i)
        {
            var c=cells[i];
            return c&&plane.GetFuelTanks().Contains(c)?c:null;
        }
        void CacheStructure()
        {
            if(inspectedSections.Count>0)return;
            inspectedSections.AddRange(parts.Keys);
            inspectedSections.Sort(StringComparer.Ordinal);
            for(int i=0;i<cells.Length;i++)
                if(parts.TryGetValue(cellIds[i],out var p)&&p)cells[i]=p.GetComponent<FuelTank>();
        }
        void Survey()
        {
            CacheStructure();
            alerts.Clear();
            if(!Powered)alerts.Add("BUS OFFLINE");
            if(plane.GetPowerSupply()&&plane.GetPowerSupply().GetCharge()<.3f)alerts.Add("LOW CAPACITOR");
            if(!plane.Ignition&&plane.radarAlt>60)alerts.Add("MASTER IGNITION OFF");
            if(plane.GetFuelLevel()<.1f)alerts.Add("LOW FUEL");
            if(plane.GetFuelQuantity()<=ServiceReserve)alerts.Add("SERVICE RESERVE");
            for(int i=0;i<cells.Length;i++)
            {
                string fault=FuelFault(Cell(i));
                if(fault!=null)alerts.Add(cellIds[i]+" TANK "+fault);
            }
            for(int i=0;i<engines.Count;i++)
            {
                string reason=EngineLost(i)?"FAILED":Cut(i)?"FUEL OFF":
                    gauges!=null&&gauges[i].Damaged?"DAMAGE":
                    plane.Ignition&&engines[i].GetRPM()<engines[i].GetMinRPM()*.9f?"LOW RPM":null;
                if(reason!=null)alerts.Add("ENGINE "+(i+1)+" "+reason);
            }
            for(int i=0;i<4;i++)if(!Connected(i))alerts.Add("GEN "+(i+1)+" ISOLATED");
            if(BayOut(0))alerts.Add("PORT BAY OFFLINE");
            if(BayOut(1))alerts.Add("STBD BAY OFFLINE");
            if(magazine<1)alerts.Add("MAGAZINE EMPTY");
            foreach(string k in inspectedSections)
            {
                float hp=Health(k);
                if(hp<.85f)alerts.Add(k+(hp<=0?" LOST":hp<.35f?" CRITICAL":" DAMAGE"));
            }
            acknowledged.RemoveWhere(s=>!alerts.Contains(s));
            NewWarnings=alerts.Count-acknowledged.Count;
        }
        internal string Acknowledge()
        {
            if(!MayOperate)return "NO CONTROL";
            if(!Powered)return "NO POWER";
            Survey();
            acknowledged.UnionWith(alerts);NewWarnings=0;
            nextPage=0;
            return alerts.Count==0?"NO ACTIVE CAUTIONS":"ACK   "+alerts.Count+" ACTIVE";
        }
        internal bool EngineeringLamp(bool nativeFault)
        {
            if(NewWarnings>0)return Time.time%1<.6f;
            return nativeFault||alerts.Count>0;
        }
        internal void EngineeringTick()
        {
            if(!plane||!bound)return;
            if(!MayOperate)
            {
                // A new aircraft owner must never inherit an invisible local lockout.
                if(engineCuts!=0)
                    for(int i=0;i<engines.Count;i++)SetCut(i,false);
                confirmCut=-1;
                return;
            }
            if(Time.time<nextSurvey)return;
            nextSurvey=Time.time+.25f;
            Survey();
            var source=plane.GetPowerSupply();
            float t=Time.time,kg=plane.GetFuelQuantity(),kj=source?source.GetChargeKJ():0;
            int currentCells=plane.GetFuelTanks().Count;
            float dt=t-measureAt;
            if(measureAt>0&&dt<2)return;
            if(measureAt>0)
            {
                // Measure depletion including leaks. Omit outbound refuelling,
                // structural loss and incoming replenishment from the estimate.
                float burn=(lastTank-kg-(issuedFuel-lastIssue))/dt;
                netPower=(kj-lastCharge)/dt;
                if(burn<0||lastCellCount!=currentCells)fuelRate=-1;
                else fuelRate=fuelRate<0?burn:Lerp(fuelRate,burn,.4f);
            }
            lastCellCount=currentCells;
            measureAt=t;lastTank=kg;lastCharge=kj;lastIssue=issuedFuel;
        }
    }
}
