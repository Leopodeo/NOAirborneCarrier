using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    internal static partial class Presets
    {
        sealed class Profile
        {
            internal string label;
            internal PresetSpec spec;
        }
        sealed class Catalogue
        {
            internal readonly List<Profile> rows=new List<Profile>();
            internal readonly float capacity;

            internal Catalogue(AircraftDefinition d)
            {
                capacity=d.unitPrefab.GetComponentsInChildren<FuelTank>(true).Sum(t=>t.GetCapacity());
                var ap=d.aircraftParameters;
                var points=Points(d);
                var standard=FromLoadout(d,ap.DefaultPlayerLoadout,d==Plugin.Type?.65f:.8f);
                rows.Add(new Profile{label="Standard",spec=standard});

                // Never append to the stock parameters. Retain the game's own
                // names, station order and fuel settings ahead of added roles.
                foreach(var p in ap.StandardLoadouts??Array.Empty<StandardLoadout>())
                {
                    if(rows.Count>=Custom||p==null||p.disabled||p.loadout?.mounts==null||p.loadout.mounts.Count!=points.Length||
                        p.loadout.mounts.Any(m=>m.WeaponMount&&!Conventional(m.WeaponMount)))continue;
                    var spec=FromLoadout(d,p.loadout,p.FuelRatio);
                    // In 0.35.4 the Cricket's AGM Light recipe asks for double
                    // rails on both inboard pairs. Only the tips accept them.
                    // The legal 3+1 racks preserve four AGM-48s per side.
                    if(d.jsonKey=="COIN"&&points.Length==6&&(spec.mounts[2]==""||spec.mounts[3]=="")&&
                        p.loadout.mounts[2].WeaponMount?.jsonKey=="AGM1_double"&&p.loadout.mounts[3].WeaponMount?.jsonKey=="AGM1_double")
                    {
                        spec.mounts[2]="AGM1_triple";
                        spec.mounts[3]="AGM1_single";
                    }
                    if(p.loadout.mounts.Where((m,i)=>m.WeaponMount&&spec.mounts[i]=="").Any())continue;
                    if(Valid(d,null,spec))rows.Add(new Profile{label=p.Name,spec=spec});
                }
                // Keys come from the aircraft's own hardpoint options. Skip an
                // entire role if a game update removes a store or changes its fit.
                void Add(string name,int fuel,params string[] slots)
                {
                    if(slots.Length!=points.Length||rows.Count>=Custom)return;
                    var spec=new PresetSpec{aircraft=d.jsonKey,fuel=fuel,mounts=slots};
                    if(!Valid(d,null,spec)||rows.Any(p=>p.spec.mounts.SequenceEqual(slots)))return;
                    rows.Add(new Profile{label=name,spec=spec});
                }
                const string Empty="";
                switch(d.jsonKey)
                {
                    case "COIN":
                        // The first four entries are paired or central. The
                        // Cricket's port and starboard tips are separate sets.
                        void Cricket(string name,int fuel,string body,string wing,string tip,bool turret=false)
                            =>Add(name,fuel,"12.7mm_internal",turret?"turret_20mm_rotary":Empty,body,wing,tip,tip);
                        Cricket("Air patrol",90,"AAM3_single","AAM3_single","AAM3_double");
                        Cricket("Armed scout",100,Empty,"AGM1_single","AGM_scanner1_double_compact",true);
                        Cricket("ECM patrol",95,Empty,"AAM3_single","ECMPod1",true);
                        Cricket("Gunship",70,"gunpod_20mm","Gunpod12.7mm","Gunpod12.7mm");
                        Cricket("Fire support",75,"gunpod_20mm","RocketPod1_single","AGM1_double");
                        Cricket("Heavy rockets",70,"Rocket2_4Pod","Rocket2_4Pod","RocketPod1_single");
                        Cricket("Anti-armor",70,"AGM_heavy_single","AGM1_triple","AGM1_double");
                        Cricket("Scout + AGM",85,"AGM_heavy_single","AGM1_triple","AGM_scanner1_double_compact");
                        Cricket("Light attack",85,Empty,"RocketPod1_single","AGM1_single",true);
                        Cricket("PAB-125",75,"bomb_125_double","bomb_125_double","bomb_125_single");
                        Cricket("PAB-250",80,"bomb_250_single","bomb_250_single","AAM3_single");
                        Cricket("Armed escort",90,"AAM3_single","AGM_heavy_single","ECMPod1");
                        Cricket("Gunnery",60,Empty,Empty,Empty,true);
                        break;
                    case "UCAV1":
                        // Both bays have exactly two native packages. Cover all
                        // mixed and single-bay combinations including the default.
                        const string scythe="AAM2_single_internal",irm="AAM3_single_internal";
                        const string pair="AGM1_double_internal_inline",single="AGM1_single_internal";
                        Add("Air patrol",100,scythe,irm);
                        Add("Ground attack",90,pair,single);
                        Add("Strike + IRM",85,pair,irm);
                        Add("Scythe + AGM",90,scythe,single);
                        Add("Scythe picket",100,scythe,Empty);
                        Add("IRM picket",95,Empty,irm);
                        Add("Light strike",100,pair,Empty);
                        Add("Armed scout",100,Empty,single);
                        break;
                    case "trainer":
                        void Compass(string name,int fuel,string bay,string inner=Empty,string mid=Empty,string outer=Empty,bool hook=false)
                            =>Add(name,fuel,bay,inner,mid,outer,hook?"TailHook_Trainer":Empty);
                        Compass("Gunnery",55,"gunpod_25mm_trainer");
                        Compass("Carrier patrol",85,"AAM3_triple_internal_flat","AAM2_single",Empty,"AAM1_single",true);
                        Compass("Intercept",70,"AAM1_double_internal","AAM1_double","AAM2_single","AAM1_single");
                        Compass("Light escort",100,"AAM3_triple_internal_flat","AAM1_single");
                        Compass("Cannon support",65,"gunpod_25mm_trainer","gunpod_20mm","RocketPod1_single","AGM1_single");
                        Compass("Heavy rockets",70,"gunpod_25mm_trainer","Rocket2_4Pod","Rocket2_4Pod","AAM1_single");
                        Compass("Anti-armor",80,"AGM_heavy_internalx2","AGM_heavy_single","AGM1_triple","AGM1_single");
                        Compass("AGM patrol",90,"AGM_heavy_internalx2","AGM1_double","AGM1_double","AAM1_single");
                        Compass("PAB-125",75,"bomb_125_internalx4","bomb_125_triple","bomb_125_double","bomb_125_double");
                        Compass("PAB-125HD",70,"gunpod_25mm_trainer","bomb_125HD_triple","bomb_125HD_triple","AAM1_single");
                        Compass("PAB-250",75,"bomb_250_internalx2","bomb_250_triple","bomb_250_single","bomb_250_single");
                        Compass("GPO-500",70,"bomb_500_internal","bomb_500_single","bomb_500_single","AAM1_single");
                        Compass("PAB-80LR",90,"bomb_glide1_quad_inernal","bomb_glide1_triple","bomb_glide1_double","bomb_glide1_double");
                        Compass("PAB-250LR",90,"bomb_250_glide_internalx2","bomb_250_glide_double","bomb_250_glide_single","bomb_250_glide_single");
                        Compass("CBO-400",75,"bomb_cluster1_dual_internal","bomb_cluster1_single","bomb_cluster1_single","AAM1_single");
                        break;
                    case "SmallFighter1":
                        void Vortex(string name,int fuel,string bay,string side,string inner=Empty,string outer=Empty)
                            =>Add(name,fuel,"gun_20mm_internal_500",bay,side,inner,outer);
                        Vortex("Scimitar patrol",100,"AAM4_single_internal","AAM4_single_internal");
                        Vortex("Scythe patrol",95,"AAM2_single_internal","AAM3_single_internal");
                        Vortex("Close escort",80,"AAM3_triple_internal_compact","AAM1_single_internal");
                        Vortex("Air superiority",85,"AAM1_double_internal","AAM3_single_internal","AAM4_double","AAM2_single");
                        Vortex("Interception",75,"AAM2_single_internal","AAM4_single_internal","AAM2_double","AAM1_single");
                        Vortex("Internal AGM",95,"AGM_heavy_internal","AAM3_single_internal");
                        Vortex("Internal PAB",95,"bomb_250_internalx2","bomb_125_internalx2_line");
                        Vortex("Internal glide",100,"bomb_glide1_quad_inernal","bomb_glide1_double_inernal");
                        Vortex("Internal ship",95,"AShM2_internal_single","AAM4_single_internal");
                        Vortex("Radar strike",90,"AAM4_single_internal","AAM3_single_internal","ARM1_single","ARM1_single");
                        Vortex("Maritime",90,"AShM2_internal_single","AAM2_single_internal","AShM2_double","AShM2_single");
                        Vortex("Tusko-B",85,"AAM1_double_internal","AAM3_single_internal","AShM3_single","AShM3_single");
                        Vortex("Anti-armor",80,"AGM_heavy_internal","AAM1_single_internal","AGM_heavyx2","AGM_heavy_single");
                        Vortex("Rocket support",70,"bomb_125_internalx4","AAM3_single_internal","Rocket2_4Pod","Rocket2_4Pod");
                        Vortex("GPO-500",70,"bomb_500_internal","AAM3_single_internal","bomb_500_double","bomb_500_single");
                        Vortex("Auger",85,"bomb_500_internal","AAM4_single_internal","bomb_penetrator1_mount");
                        Vortex("CBO-400",80,"bomb_cluster1_single_internal","AAM3_single_internal","bomb_cluster1_single","bomb_cluster1_single");
                        Vortex("PAB-250LR",85,"bomb_250_glide_internalx2","bomb_glide1_double_inernal","bomb_250_glide_double","bomb_250_glide_single");
                        Vortex("GBM-500LR",85,"AAM4_single_internal","AAM3_single_internal","bomb_500_glide_single","bomb_500_glide_single");
                        break;
                    default:if(d==Plugin.Type)return;break;
                }
                Add("Ferry",100,Enumerable.Repeat(Empty,points.Length).ToArray());
            }
        }

        static readonly ConditionalWeakTable<AircraftDefinition,Catalogue> tables=new ConditionalWeakTable<AircraftDefinition,Catalogue>();
        static Catalogue Table(AircraftDefinition d)=>tables.GetValue(d,BuildCatalogue);
        static Catalogue BuildCatalogue(AircraftDefinition d)=>new Catalogue(d);
        internal static float Capacity(AircraftDefinition d)=>Table(d).capacity;
        internal static int Count(AircraftDefinition d)=>d?Table(d).rows.Count:0;
        internal static string Name(AircraftDefinition d,int profile)
            =>profile==Custom?"Custom":profile>=0&&profile<Count(d)?Table(d).rows[profile].label:"Unavailable";
        internal static PresetSpec Recipe(AircraftDefinition d,int profile)
            =>profile>=0&&profile<Count(d)?Table(d).rows[profile].spec.Clone():null;
    }
}
