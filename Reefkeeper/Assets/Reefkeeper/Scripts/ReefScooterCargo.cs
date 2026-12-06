using UnityEngine;

namespace Reefkeeper
{
    public sealed class ReefScooterCargo : MonoBehaviour
    {
        public ReefCargoDock coralDock, fertilizerDock;
        public Transform basketReturn;
        public float returnRadius=.20f;
        public ParticleSystem returnSparkle;
        public ReefCoralCapsule Capsule => coralDock ? coralDock.Capsule : null;
        public bool CanDisplay => coralDock && coralDock.isActiveAndEnabled &&
            (!coralDock.Occupant || coralDock.Occupant is ReefCoralFragment coral && coral.BasketOwner==this);
        public bool Display(ReefCoralFragment coral)
        {
            if(!CanDisplay || !coral || coral.isSelected)return false;
            if(coralDock.Occupant is ReefCoralFragment old)RetirePrototype(old);
            if(coralDock.HasMountedCapsule)
            {
                var capsule = coralDock.Capsule;
                coralDock.Capsule = null;
                capsule.gameObject.SetActive(false);
                Destroy(capsule.gameObject);
            }
            coral.BasketOwner=this;return coralDock.Store(coral);
        }

        public bool DisplayMature(ShipwreckHabitat habitat, int species)
        {
            if (!CanDisplay || !habitat || habitat.Data == null || habitat.Count(species) < 1) return false;
            var capsule = ReefCoralCapsule.Create(habitat, species, coralDock);
            if (!capsule) return false;
            if (coralDock.Occupant is ReefCoralFragment old) RetirePrototype(old);
            coralDock.Capsule = capsule;
            if (coralDock.sparkle) coralDock.sparkle.Play(true);
            return true;
        }
        public bool TryReturnReleased(ReefCoralFragment coral)
        {
            if(!isActiveAndEnabled || !basketReturn || !coral || coral.BasketOwner!=this || coral.isSelected || ReefToolMenu.BlocksWorldInput)return false;
            var point=coral.attachTransform?coral.attachTransform.position:coral.transform.position;
            if(Vector3.Distance(point,basketReturn.position)>returnRadius)return false;
            RetirePrototype(coral);if(returnSparkle)returnSparkle.Play(true);return true;
        }
        void RetirePrototype(ReefCoralFragment coral)
        {
            // TODO real inventory transaction (pseudocode; no save writes in this mock):
            // reserve(newSpecies, 1); if reservation fails keep old coral unchanged.
            // if old coral is still docked: inventory.return(oldCoral.itemId, 1) ONCE.
            // commit reservation; display new item; atomically save inventory + dock state.
            // On basket return: consume the physical item's unique ID, then return 1.
            // Never return an item already planted, sold, returned or held elsewhere.
            // On canceled selection / scene unload: release reservations without granting items.
            if(coral.CargoDock)coral.CargoDock.Release();
            if(coral.owner)coral.owner.ForgetStored(coral);
            coral.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            coral.gameObject.SetActive(false);Destroy(coral.gameObject);
        }
#if UNITY_EDITOR
        void OnDrawGizmosSelected(){if(basketReturn){Gizmos.color=Color.yellow;Gizmos.DrawWireSphere(basketReturn.position,returnRadius);}}
#endif
    }
}
