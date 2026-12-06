using UnityEngine;
namespace Reefkeeper
{
    // Authoring references only: the workshop's serialized homes are authoritative.
    // Never swap to a different pair only in Play Mode; Editor and Reset must agree.
    public sealed class ReefDeskTrial : MonoBehaviour
    {
        public ReefWorkshop workshop;
        public Transform brushHome, scraperHome;
        void Start()
        {
            if (workshop && workshop.brushHome == brushHome && workshop.scraperHome == scraperHome)
                workshop.ReturnBrush();
        }
    }
}
