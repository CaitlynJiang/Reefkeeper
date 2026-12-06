using UnityEngine;

namespace Reefkeeper
{
    public sealed class ReefScooterCargo : MonoBehaviour
    {
        public ReefCargoDock coralDock, fertilizerDock;
        public ReefCoralCapsule Capsule => coralDock && coralDock.HasMountedCapsule ? coralDock.Capsule :
            fertilizerDock && fertilizerDock.HasMountedCapsule ? fertilizerDock.Capsule : null;
        public bool CanDisplay => DisplayDock();

        ReefCargoDock DisplayDock()
        {
            // A new inventory selection can replace its capsule. A physical shop item owns its hook until taken.
            if (coralDock && coralDock.isActiveAndEnabled && coralDock.HasMountedCapsule) return coralDock;
            if (fertilizerDock && fertilizerDock.isActiveAndEnabled && fertilizerDock.HasMountedCapsule) return fertilizerDock;
            if (coralDock && coralDock.IsFree) return coralDock;
            return fertilizerDock && fertilizerDock.IsFree ? fertilizerDock : null;
        }

        public bool DisplayMature(ShipwreckHabitat habitat, int species)
        {
            var dock = DisplayDock();
            if (!dock || !habitat || habitat.Data == null || habitat.Count(species) < 1) return false;
            var capsule = ReefCoralCapsule.Create(habitat, species, dock);
            if (!capsule) return false;
            dock.Capsule = capsule;
            if (dock.sparkle) dock.sparkle.Play(true);
            return true;
        }

        ShipwreckHabitat watched;
        void OnEnable()
        {
            watched = ShipwreckHabitat.Instance ? ShipwreckHabitat.Instance : FindFirstObjectByType<ShipwreckHabitat>();
            if (!watched) return;
            watched.SaveLoaded += RestoreSavedCapsule;
            RestoreSavedCapsule();
        }
        void OnDisable()
        {
            if (watched) watched.SaveLoaded -= RestoreSavedCapsule;
            watched = null;
        }
        // Put back the mature coral this save slot had clipped to the scooter.
        void RestoreSavedCapsule()
        {
            if (!watched || watched.Data == null || Capsule) return;
            int species = watched.ScooterCapsule;
            if (species >= 0 && ReefCoralCapsule.CanIssue(watched)) DisplayMature(watched, species);
        }
    }
}
