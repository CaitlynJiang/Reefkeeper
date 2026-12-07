#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Reefkeeper.Corals;
using Reefkeeper.Photos;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    // Opt-in Play-mode regression check. Never changes the player's saved inventory or photos.
    public sealed class ReefHarvestSmokeCheck : MonoBehaviour
    {
        readonly List<string> checks = new List<string>();
        public static void Run() => new GameObject("Harvest flow check").AddComponent<ReefHarvestSmokeCheck>();
        void Require(bool value, string message) { if (!value) throw new Exception(message); checks.Add(message); }
        IEnumerator Start()
        {
            var routine = Check(); Exception failure = null;
            while (true)
            {
                bool more = false; object step = null;
                try { more = routine.MoveNext(); if (more) step = routine.Current; }
                catch (Exception e) { failure = e; }
                if (!more || failure != null) break;
                yield return step;
            }
            (routine as IDisposable)?.Dispose();
            var path = Path.GetFullPath("../artifacts/harvest-flow"); Directory.CreateDirectory(path);
            File.WriteAllText(path + "/result.txt", (failure == null ? "PASS" : "FAIL: " + failure) + "\n" + string.Join("\n", checks));
            if (failure != null) Debug.LogException(failure);
            Destroy(gameObject);
        }

        IEnumerator Check()
        {
            var habitat = ShipwreckHabitat.Instance;
            var nursery = FindFirstObjectByType<CoralPlanting>();
            var lid = FindFirstObjectByType<ReefScooterBasketLid>();
            var cargo = lid ? lid.GetComponent<ReefBasketCoralMenu>().cargo : null;
            Require(habitat && nursery && lid && Camera.main, "Scene dependencies exist");
            Require(!ReefToolMenu.BlocksWorldInput, "Opening and other menus are closed");
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var planted = (List<CoralNurture>)typeof(CoralPlanting).GetField("planted", hidden).GetValue(nursery);
            var unused = ReefPhotoAlbum.PhotoCount;
            var photos = (Dictionary<string, Texture2D>)typeof(ReefPhotoAlbum).GetField("photos", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var oldPhotos = new Dictionary<string, Texture2D>(photos);
            string key = ReefSaveSlots.Key("Reefkeeper.Photos.Taken.BranchCoral");
            bool hadKey = PlayerPrefs.HasKey(key), persist = habitat.persist;
            int keyValue = PlayerPrefs.GetInt(key), id = habitat.Id("BranchCoral"), count = habitat.Count(id), loadout = habitat.Data.scooterCapsule;
            int seedlings = habitat.Seedlings(id);
            ReefCoralFragment seed = null;
            var fixture = new GameObject("Temporary harvest fixture");
            fixture.transform.position = Camera.main.transform.position + Camera.main.transform.forward;
            CoralNurture care = null; ReefCoralCapsule capsule = null;
            try
            {
                habitat.persist = false;
                photos.Clear(); PlayerPrefs.DeleteKey(key);
                var socket = fixture.AddComponent<RackSocket>();
                var growth = Instantiate(habitat.species[id], fixture.transform);
                care = growth.gameObject.AddComponent<CoralNurture>(); care.Begin(socket, growth, "BranchCoral");
                growth.SetStage(growth.StageCount - 1, false);
                typeof(CoralNurture).GetProperty("Progress").SetValue(care, 1f);
                socket.occupant = growth; planted.Add(care);
                Require(!habitat.GrabMatureCoral(care) && planted.Contains(care) && habitat.Count(id) == count,
                    "No photo: pickup rejected without consuming coral");
                ReefPhotoAlbum.RecordPhotographed("BranchCoral");
                Require(habitat.GrabMatureCoral(care), "Photographed mature coral can be picked up");
                capsule = FindObjectsByType<ReefCoralCapsule>(FindObjectsSortMode.None).First(c => c.isActiveAndEnabled && c.IsTransforming);
                Require(capsule.DesktopHeld && habitat.Count(id) == count + 1 && socket.IsFree,
                    "Pickup owns one carried object, credits once and frees nursery socket");
                Require(!habitat.GrabMatureCoral(care) && !ReefCoralCapsule.CanIssue(habitat), "Duplicate harvest / replacement during conversion rejected");
                Require(capsule.GetComponentsInChildren<Collider>().Length == 1 && capsule.GetComponent<Collider>().isTrigger,
                    "Carried mature visual has no solid body or nursery colliders");
                yield return new WaitForSeconds(.25f);
                Require(capsule.IsTransforming && capsule.GetComponentInChildren<ReefCoralHarvestVisual>(), "Mature coral stays visible before one-second delay");
                yield return new WaitForSeconds(2f);
                Require(!capsule.IsTransforming && !capsule.GetComponentInChildren<ReefCoralHarvestVisual>() && capsule.GetComponentInChildren<ReefCoralCapsuleShell>(),
                    "Dissolve completes into sticker capsule");
                Require(capsule.GetComponentsInChildren<MeshRenderer>().Any(r => r.name == "Species sticker"), "Species sticker is present");
                capsule.transform.position = lid.IntakePosition + Vector3.up * 2;
                capsule.ThrowDesktop(Vector3.up);
                Require(!capsule.IsReturning && capsule.IsFlying, "Far release throws normally");
                capsule.GetComponent<ReefUnderwaterThrow>().StopMotion();
                capsule.transform.position = cargo.Mouth.position;
                Require(capsule.TryReturnToBasket(), "Release near basket starts intake");
                Require(!capsule.TryReturnToBasket() && !ReefBasketCoralMenu.BlocksInput && !lid.IsOpen && !lid.IsClosed,
                    "Intake is single-use and opens lid without menu / movement lock");
                Require(!capsule.GetComponent<Collider>().enabled && !capsule.IsFlying, "Intake disables collisions and flight");
                yield return new WaitForSeconds(1.6f);
                Require(!capsule && lid.IsClosed && habitat.Count(id) == count + 1,
                    "Intake closes lid, removes ball and does not double-credit inventory");
                capsule = ReefCoralCapsule.Create(habitat, id, null);
                var handObject = new GameObject("Temporary harvest hand"); handObject.transform.SetParent(fixture.transform);
                var hand = handObject.AddComponent<XRDirectInteractor>();
                hand.StartManualInteraction((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)capsule);
                yield return null;
                Require(capsule.isSelected, "Native XRI selection can own the capsule");
                hand.EndManualInteraction();
                capsule.CancelHarvest();
                yield return null;
                Require(ReefCoralCapsule.CanIssue(habitat), "Cleanup releases capsule registry");
                habitat.StoreSeedling(id);
                var pickup = FindFirstObjectByType<ReefCoralPickup>();
                seed = cargo.SpawnSeedling(habitat, id, pickup);
                Require(seed && !seed.isSelected && habitat.Seedlings(id) == seedlings,
                    "Stored seedling spawns beside basket and consumes exactly one seedling");
                var grip = seed.attachTransform ? seed.attachTransform : seed.transform;
                seed.transform.position += cargo.Mouth.position - grip.position;
                Require(ReefScooterCargo.TryDeposit(seed) && habitat.Seedlings(id) == seedlings + 1,
                    "Seedling return remains compatible with mature intake animation");
                Require(!ReefScooterCargo.TryDeposit(seed) && habitat.Seedlings(id) == seedlings + 1,
                    "Seedling cannot be deposited twice");
            }
            finally
            {
                if (capsule) capsule.CancelHarvest();
                if (seed) Destroy(seed.gameObject);
                if (care) planted.Remove(care);
                habitat.Data.inventory[id] = count; habitat.Data.scooterCapsule = loadout; habitat.persist = persist;
                habitat.Data.seedlings[id] = seedlings;
                photos.Clear(); foreach (var photo in oldPhotos) photos[photo.Key] = photo.Value;
                if (hadKey) PlayerPrefs.SetInt(key, keyValue); else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save(); lid.EndIntake(); Destroy(fixture);
            }
        }
    }
}
#endif
