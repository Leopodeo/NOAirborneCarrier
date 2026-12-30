using System;
using NuclearOption.Networking;

namespace AirborneCarrier
{
    internal sealed partial class Bay
    {
        // A batch owns one lift and the airframes aboard when it was ordered.
        // Only the host advances it. The private link mirrors the remaining
        // mask for display, never to drive a second set of reservations.
        uint deployment;
        Player commander;
        int deployRevision;
        bool followUp;
        internal bool Deploying=>deployment!=0;
        internal const float ReadyWindow=5f;

        internal string DeployAll(Player captain)
        {
            if(!ship.CanDirect(captain))return "Carrier command required";
            if(!DeckLink.Allowed||GameManager.gameResolution!=GameResolution.Ongoing)return "Mission unavailable";
            if(Busy)return "Cycle in progress";
            if(DeckLink.Client)return DeckLink.Ask(new DeckRequest(Order.DeployAll,carrier.NetId,side));
            string reason=Reserve(null,requested:Next());
            if(reason!=null)return reason;
            commander=captain;deployRevision=revision;deployment=inventory;
            return null;
        }

        internal string StopDeployment(Player captain)
        {
            if(!ship.CanDirect(captain))return "Carrier command required";
            if(!Deploying)return "No deployment in progress";
            if(DeckLink.Client)return DeckLink.Ask(new DeckRequest(Order.StopDeployment,carrier.NetId,side));
            if(!carrier.IsServer)return "Host authority required";
            StopBatch("Deployment cancelled");
            return null;
        }

        void ClearBatch()
        {
            deployment=0;commander=null;
        }
        void StopBatch(string reason)
        {
            if(stage>=Stage.Traverse&&stage<=Stage.Hold){Cancel(reason);return;}
            ClearBatch();
            // A released aircraft is already in flight. Its empty pickup
            // must still return home before the lift can be used again.
            message=reason;
            if(stage==Stage.Seal)state="SECURING";
            Plugin.InfoLine(label+" / "+reason);
        }
        string CheckBatch()
        {
            if(!DeckLink.Allowed||GameManager.gameResolution!=GameResolution.Ongoing)return "Mission unavailable";
            if(!ship.CanDirect(commander)||!ship.LiveCrew||carrier.NetworkHQ!=faction||
                DeckLink.Online&&!commander.IsHost&&(commander.Owner==null||!commander.Owner.IsConnected))
                return "Carrier command changed";
            if(deployRevision!=revision||deployment!=inventory)return "Manifest changed";
            if(Damaged)return "Hangar damaged";
            return null;
        }
        void ReleasedSlot()
        {
            SetLoaded(slot,false);
            followUp=!Deploying;
            if(!Deploying)return;
            deployment&=~(1u<<slot);
            if(!Deploying)ClearBatch();
        }
        void PickupHome()
        {
            FinishRecoverySpace();
            slot=-1;ChooseNext();
            if(!Deploying&&!followUp)
            {
                stage=Stage.Stowed;state=stock>0?"STOWED":"EMPTY";
                return;
            }
            // A single launch gets five full seconds of usable lift time,
            // excluding both cable retrieval and carriage travel. A batch
            // books its next slot on this same tick with the shutters open.
            stage=Stage.Standby;duration=followUp?ReadyWindow:0;followUp=false;
            if(!Deploying){state="OPEN";message=null;return;}
            string failure;
            try
            {
                // No cockpit overrides. Each rail supplies its own saved kit.
                failure=Reserve(null,requested:Next());
            }
            catch(Exception e)
            {
                Plugin.Fault(e);failure="Launch interrupted";
            }
            if(failure==null)return;
            StopBatch(failure);
            state="CLOSING";
        }
    }
}
