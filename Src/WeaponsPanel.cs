using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        static readonly string[] magazineKeys={"VLS.1","VLS.2","VLS.3","VLS.4"};
        static readonly string[] bankNames={"P IN","P OUT","S IN","S OUT"};
        static readonly string[] gunNames={"P TOP","P LOW","S TOP","S LOW"};
        static readonly string[] weaponTabs={"STORES","DRUMS","DEFENCE"};
        readonly WeaponStation[] bankFeeds=new WeaponStation[4];
        readonly int[] magazineStock=new int[4],drumBits=new int[16];
        readonly VlsDrum[] drives=new VlsDrum[16];
        int weaponTab, isolatedGuns, isolatedOptics, isolatedBanks;
        int selectedBank=-1;
        WeaponStation pinnedFeed;
        bool masterSafe, gunSafe, laserSafe, vlsSafe;
        // A pilot's missile interlock leaves automatic point defence running.
        // Transfer to the AI restores automatic routing and its normal safeties.
        internal bool WeaponsArmed=>!masterSafe||!plane.Player;
        internal bool GunsEnabled=>!gunSafe||!plane.Player;
        internal bool LaserEnabled=>!laserSafe||!plane.Player;
        internal bool VlsEnabled=>!vlsSafe||!plane.Player;
        internal bool GunReady(int index)=>GunsEnabled&&(!plane.Player||(isolatedGuns&(1<<index))==0);
        internal bool OpticReady(bool lower)=>Health(lower?"LASER.2":"LASER.1")>.25f&&
            (!plane.Player||(isolatedOptics&(lower?2:1))==0);
        internal bool BankReady(int bank)=>VlsEnabled&&Health(magazineKeys[bank])>.25f&&
            (!plane.Player||(isolatedBanks&(1<<bank))==0);
        internal string ToggleMaster()
        {
            masterSafe=!masterSafe;
            return masterSafe?"MISSILES SAFE / DEFENCE INDEPENDENT":"MASTER ARM ON";
        }
        internal string ToggleGuns()
        {
            if(DeckLink.Client)return "DEFENCE CONTROL AT HOST";
            gunSafe=!gunSafe;
            return gunSafe?"C-RAM INHIBITED":"C-RAM AUTO";
        }
        internal string ToggleLaser()
        {
            if(DeckLink.Client)return "DEFENCE CONTROL AT HOST";
            laserSafe=!laserSafe;
            return laserSafe?"LASER INHIBITED":"LASER AUTO";
        }
        internal string ToggleVls()
        {
            vlsSafe=!vlsSafe;
            if(vlsSafe)ClearFeed();
            return vlsSafe?"VLS SAFE":"VLS ENABLED";
        }

        // Match the native weapon cursor. A pilot can pin one physical bank
        // without discarding other loads grouped into the same weapon station.
        // Private flights replicate only station numbers so keep native order.
        internal int NextRound(WeaponStation station,int from)
        {
            if(from<0)return -1;
            var weapons=station.Weapons;
            bool replica=DeckLink.Online&&!plane.LocalSim;
            bool pinned=pinnedFeed==station&&!DeckLink.Online&&plane.Player;
            for(int i=from;i<weapons.Count;i++)
            {
                var w=weapons[i];
                if(!w)continue;
                if(!(w is MountedMissile))return i;
                if(!w.IsAttached()||w.GetAmmoLoaded()<=0)continue;
                if(replica)return i;
                if(!WeaponsArmed)return -1;
                var cell=w.GetComponentInParent<VlsCell>(true);
                if(!cell){if(!pinned)return i;continue;}
                if(BankReady(cell.bank)&&(!pinned||selectedBank==cell.bank))return i;
                if(DeckLink.Online)return -1;
            }
            return -1;
        }

        internal string ClearFeed()
        {
            selectedBank=-1;pinnedFeed=null;
            return "AUTOMATIC BANK SEQUENCE";
        }
        internal string PickStation(WeaponStation station)
        {
            var wm=plane.weaponManager;
            var list=plane.weaponStations;
            int dest=list.IndexOf(station),current=list.IndexOf(wm.currentWeaponStation);
            if(dest<0||current<0||station==null||!station.WeaponInfo)return "STATION UNAVAILABLE";
            ClearFeed();
            // The game updates the active weapon, HUD and target list together.
            int distance=(dest-current+list.Count)%list.Count;
            if(distance<=list.Count/2)for(int n=0;n<distance;n++)wm.NextWeaponStation();
            else for(int n=distance;n<list.Count;n++)wm.PreviousWeaponStation();
            return wm.currentWeaponStation==station?station.WeaponInfo.shortName:"CHECK STATION";
        }
        internal string SelectBank(int index)
        {
            if(index<0||index>=4)return "CHECK BANK";
            if(index==selectedBank)return ClearFeed();
            ReadMagazines();
            var station=bankFeeds[index];
            if(station==null||magazineStock[index]==0)return "BANK EMPTY";
            if(!BankReady(index))return "BANK OFFLINE";
            string result=PickStation(station);
            if(plane.weaponManager.currentWeaponStation!=station)return result;
            if(DeckLink.Online)return "NETWORK / AUTO FEED ONLY";
            pinnedFeed=station;selectedBank=index;
            return bankNames[index]+" SELECTED / PRESS AGAIN FOR AUTO";
        }
        internal string IsolateBank(int index)
        {
            if(DeckLink.Online)return "NETWORK / AUTO FEED ONLY";
            if(index<0||index>=4)return "CHECK BANK";
            isolatedBanks^=1<<index;
            if(index==selectedBank)ClearFeed();
            return bankNames[index]+((isolatedBanks&(1<<index))!=0?" ISOLATED":" CONNECTED");
        }
        string IsolateDefence(bool optic,int index)
        {
            if(DeckLink.Client)return "DEFENCE CONTROL AT HOST";
            int bit=1<<index;
            int state=optic?(isolatedOptics^=bit):(isolatedGuns^=bit);
            return (optic?(index==0?"UPPER LASER":"LOWER LASER"):gunNames[index]+" C-RAM")+
                ((state&bit)!=0?" ISOLATED":" CONNECTED");
        }

        // Read actual rails, including depleted cells whose missile renderers
        // are inactive. Health and switch positions are separate from stores.
        internal void ReadMagazines()
        {
            Array.Clear(bankFeeds,0,4);Array.Clear(magazineStock,0,4);
            Array.Clear(drives,0,16);Array.Clear(drumBits,0,16);
            foreach(var station in plane.weaponStations)
            {
                if(station==null)continue;
                foreach(var w in station.Weapons)
                {
                    if(!w||!(w is MountedMissile))continue;
                    var cell=w.GetComponentInParent<VlsCell>(true);
                    if(!cell)continue;
                    int bank=cell.bank, drum=4*bank+cell.slot%4;
                    bankFeeds[bank]=station;
                    drives[drum]=cell.drum;
                    if(cell.spent||w.GetAmmoLoaded()<=0||!w.IsAttached())continue;
                    drumBits[drum]|=1<<(cell.slot/4);
                    magazineStock[bank]++;
                }
            }
        }

        string ChangeWeaponTab(int n)
        {
            weaponTab=n;
            return weaponTabs[n];
        }

        internal void WeaponsPage(Mfd m)
        {
            m.Key(6,42,132,34,WeaponsArmed?"ARM ON":"SAFE",ToggleMaster,WeaponsArmed?amber:green);
            for(int i=0;i<3;i++)
            {
                int n=i;
                m.Key(144+i*122,42,118,34,weaponTabs[i],()=>ChangeWeaponTab(n),weaponTab==i?paper:cyan);
            }
            if(weaponTab==2){PointDefencePage(m);return;}
            ReadMagazines();
            if(weaponTab==1){DrumPage(m);return;}
            var selected=plane.weaponManager.currentWeaponStation;
            var stations=plane.weaponStations;
            int first=Max(0,stations.IndexOf(selected))/8*8;
            m.Key(6,82,132,34,VlsEnabled?"VLS ON":"VLS OFF",ToggleVls,VlsEnabled?green:amber);
            string state=selected?.WeaponInfo==null?"NO STORES":selected.Ammo<=0?"EMPTY":
                selected.SafetyIsOn(plane)?"SAFE":selected.Reloading?"LOAD":
                selected.SalvoInProgress?"SALVO":selected.Ready()?"READY":"WAIT";
            m.Text(322,92,(selected?.WeaponInfo?.shortName??"---")+" / "+state,
                state=="READY"?green:amber);
            for(int i=0;i<8;i++)
            {
                int at=first+i;
                int x=6+125*(i%4), y=122+39*(i/4);
                if(at>=stations.Count||stations[at]==null||!stations[at].WeaponInfo)
                {m.d.Frame(x,y,121,35,line);continue;}
                var s=stations[at];
                string readout=s.WeaponInfo.energy?RoundToInt(bus*100)+"%":s.Ammo.ToString();
                m.Key(x,y,121,35,s.WeaponInfo.shortName+" "+readout,()=>PickStation(s),
                    s==selected?paper:s.Ammo>0||s.WeaponInfo.energy?green:amber);
            }
            m.Text(256,204,DeckLink.Online?"BANKS / AUTO FEED":
                selectedBank<0?"AUTO FEED / SELECT BANK":"PINNED "+bankNames[selectedBank]+" / TAP AGAIN FOR AUTO",cyan);
            for(int i=0;i<4;i++)
            {
                int bank=i, x=6+i*125;
                string name=bankFeeds[i]?.WeaponInfo?.shortName;
                bool fault=Health(magazineKeys[i])<=.25f;
                bool on=BankReady(i);
                m.Key(x,226,121,34,bankNames[i]+" "+magazineStock[i],()=>SelectBank(bank),
                    fault?red:!on?amber:i==selectedBank?paper:green);
                m.Text(x+60,266,name??"---",name==null?line:cyan);
                m.Key(x,284,121,32,fault?"FAIL":(isolatedBanks&(1<<i))!=0?"ISOLATED":!VlsEnabled?"SAFE":"ONLINE",
                    fault||DeckLink.Online?null:(Func<string>)(()=>IsolateBank(bank)),fault?red:on?green:amber);
            }
        }

        // Each rotating dot is the actual chamber at its drum's current angle.
        // A blank box is spent. The countdown includes already-queued throws.
        void DrumPage(Mfd m)
        {
            m.Key(6,82,132,32,VlsEnabled?"VLS ON":"VLS OFF",ToggleVls,VlsEnabled?green:amber);
            m.Text(324,91,"DRUM LOCK / SEC",cyan);
            for(int i=0;i<4;i++)
            {
                int bank=i, y=119+i*50;
                bool on=BankReady(i), fault=Health(magazineKeys[i])<=.25f;
                m.Key(6,y+2,132,42,bankNames[i]+" "+magazineStock[i],()=>SelectBank(bank),
                    fault?red:!on?amber:selectedBank==i?paper:green);
                for(int j=0;j<4;j++)
                {
                    int d=4*i+j, x=145+j*91;
                    var drive=drives[d];
                    float angle=drive?drive.IndexAngle:0;
                    float time=Max(drive?drive.TimeToLock:0,nextHatch[i]-Time.time);
                    Color32 tint=!on||time>0?amber:green;
                    m.d.Frame(x,y,88,46,line);
                    for(int n=0;n<VlsDrum.Chambers;n++)
                    {
                        float a=(angle-VlsDrum.Step*n)*Deg2Rad;
                        int cx=x+17+RoundToInt(Sin(a)*13),cy=y+20-RoundToInt(Cos(a)*13);
                        if((drumBits[d]&(1<<n))!=0)m.d.Fill(cx,cy,7,7,tint);
                        else m.d.Frame(cx,cy,7,7,line,1);
                    }
                    if(fault||!on)m.Text(x+61,y+16,fault?"BAD":"OFF",fault?red:amber);
                    else if(time>0)m.d.Number(x+61,y+16,time,amber,2,decimals:1);
                    else m.Text(x+61,y+16,drumBits[d]==0?"---":"RDY",drumBits[d]==0?cyan:green);
                }
            }
        }

        void PointDefencePage(Mfd m)
        {
            var beam=GetComponent<LaserBattery>();
            var guns=GetComponent<CramBattery>();
            var power=plane.GetPowerSupply();
            m.Key(6,82,232,34,DeckLink.Client?"LASER / HOST":LaserEnabled?"LASER AUTO":"LASER OFF",
                beam&&!DeckLink.Client?ToggleLaser:(Func<string>)null,LaserEnabled?green:amber);
            m.Key(248,82,258,34,DeckLink.Client?"C-RAM / HOST":GunsEnabled?"C-RAM AUTO":"C-RAM OFF",
                guns&&!DeckLink.Client?ToggleGuns:(Func<string>)null,GunsEnabled?green:amber);
            m.Text(122,126,LaserBattery.Status(this)+"  "+(power?RoundToInt(power.GetChargeKJ()):0)+" KJ",paper);
            m.Text(377,126,CramBattery.Rounds(this)+" / 6000",paper);
            float heat=beam?beam.Temperature:0;
            m.d.Frame(10,150,224,14,line);
            if(!DeckLink.Client)m.d.Fill(13,153,RoundToInt(218*heat),8,heat>.8f?amber:green);
            m.Text(122,173,DeckLink.Client?"REMOTE":beam&&beam.Cooldown>0?
                "COOL "+beam.Cooldown.ToString("0.0")+" S":"HEAT "+RoundToInt(heat*100)+"%",heat>.8f?amber:cyan);
            for(int i=0;i<2;i++)
            {
                int n=i;
                bool lower=i==1, broken=Health(lower?"LASER.2":"LASER.1")<=.25f;
                bool tracking=beam&&beam.Engaging&&beam.LowerSelected==lower;
                string label=broken?"FAIL":!OpticReady(lower)?"OFF":!LaserEnabled?"SAFE":tracking?"TRACK":"ON";
                m.Key(6,198+i*43,232,38,(lower?"LOWER ":"UPPER ")+label,
                    broken||!beam||DeckLink.Client?null:(Func<string>)(()=>IsolateDefence(true,n)),
                    broken?red:tracking?paper:LaserEnabled&&OpticReady(lower)?green:amber);
            }
            for(int i=0;i<4;i++)
            {
                int n=i,available=0;
                string label="FAIL";
                bool active=guns&&guns.ReadGun(i,out available,out label);
                m.Key(248,150+i*42,258,38,gunNames[i]+"  "+label+(active&&!DeckLink.Client?"  "+available:""),
                    !active||DeckLink.Client?null:(Func<string>)(()=>IsolateDefence(false,n)),
                    !active?red:label=="FIRE"||label=="TRACK"?paper:GunReady(i)&&available>0?green:amber);
            }
            m.Text(122,290,"AUTO / GEAR UP",cyan);
        }
    }
}
