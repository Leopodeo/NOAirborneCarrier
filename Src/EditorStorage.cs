using System;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    internal static partial class EditorIntegration
    {
        // NO's mission writer and reader share this resolver, including auto-saves
        // and Play from editor. Extend only SavedAircraft, without adding a fake
        // weapon station, changing a livery or using a file/name as the identity.
        internal const string FieldName="AC91Manifest";
        const int Limit=32768;
        sealed class Record { internal volatile string value; }
        static readonly ConditionalWeakTable<SavedAircraft,Record> plans=new ConditionalWeakTable<SavedAircraft,Record>();
        static bool registered;

        sealed class PlanProperty:IValueProvider
        {
            public object GetValue(object target)
            {
                var payload=Read(target as SavedAircraft);
                return payload==null?null:new JValue(payload);
            }
            public void SetValue(object target,object value)
            {
                // Read a data token, not a deserializable object. Ignore unknown
                // shapes so older or malformed entries cannot break the mission.
                // JSON field order is arbitrary. 'type' may not have been read yet.
                if(target is SavedAircraft saved)
                    Store(saved,value is JValue v&&v.Type==JTokenType.String?v.Value as string:null);
            }
        }

        static void Register()
        {
            if(registered)return;
            var contract=NewtonsoftHelper.Default.ContractResolver.ResolveContract(typeof(SavedAircraft)) as JsonObjectContract;
            if(contract==null||contract.Properties.GetClosestMatchProperty(FieldName)!=null)
            {
                Plugin.InfoLine("AC-91 editor disabled. Mission aircraft contract already extended or unavailable.");
                return;
            }
            contract.Properties.AddProperty(new JsonProperty
            {
                PropertyName=FieldName,UnderlyingName=FieldName,DeclaringType=typeof(SavedAircraft),
                PropertyType=typeof(JToken),TypeNameHandling=TypeNameHandling.None,
                ObjectCreationHandling=ObjectCreationHandling.Replace,NullValueHandling=NullValueHandling.Ignore,
                Readable=true,Writable=true,ValueProvider=new PlanProperty(),
                ShouldSerialize=target=>Read(target as SavedAircraft)!=null
            });
            registered=true;
        }

        internal static string Read(SavedAircraft saved)
            =>saved?.type==Plugin.Key&&plans.TryGetValue(saved,out var data)?data.value:null;

        static void Store(SavedAircraft saved,string value)
        {
            if(string.IsNullOrEmpty(value)||value.Length>Limit)plans.Remove(saved);
            else plans.GetValue(saved,_=>new Record()).value=value;
        }

        // Bake the current defaults at placement. Legacy missions with no
        // manifest continue to inherit the host's default complement.
        static void Placed(SavedUnit __result)
        {
            if(__result is SavedAircraft saved&&saved.type==Plugin.Key)
                Store(saved,Manifest.Default());
        }

        // The native clipboard and duplication both copy fuel and real hardpoints
        // here. Each aircraft gets its own entry, even after a later rename.
        static void Copied(SavedUnit __1,SavedUnit __3)
        {
            if(__1 is SavedAircraft source&&source.type==Plugin.Key&&
               __3 is SavedAircraft target&&target.type==Plugin.Key)
                Store(target,Read(source));
        }

        // The host links the actual SavedAircraft to the spawned Unit. This is
        // common to AI, player starts and deferred objective spawns. Depending on
        // startup order either the deck or that link may be ready first.
        static void Spawned(SavedUnit __0,Unit __1)
        {
            if(__0?.type!=Plugin.Key||!(__1 is Aircraft a)||!a||!a.IsServer)return;
            var ship=a.GetComponent<Palisade>();
            if(ship&&ship.bound&&ship.bays[0]!=null)Restore(ship);
        }

        internal static bool Restore(Palisade ship)
        {
            if(!ship.plane.IsServer||!(ship.plane.SavedUnit is SavedAircraft saved))return false;
            var plan=Read(saved);
            if(plan==null)return false;
            try
            {
                if(Manifest.Apply(ship,plan))return true;
            }
            catch(Exception e)
            {
                Plugin.InfoLine("AC-91 mission manifest unavailable: "+e.Message);
            }
            Plugin.InfoLine("AC-91 using default complement for "+saved.UniqueName);
            return false;
        }
    }
}
