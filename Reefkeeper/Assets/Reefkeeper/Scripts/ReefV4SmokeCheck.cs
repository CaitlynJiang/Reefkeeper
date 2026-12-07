#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Reefkeeper.Corals;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Reefkeeper
{
    /// <summary>Opt-in V4 integration checks. Uses a separate save key and restores all input settings.</summary>
    public sealed class ReefV4SmokeCheck : MonoBehaviour
    {
        readonly List<string> checks=new List<string>();
        readonly List<InputDevice> physical=new List<InputDevice>();
        ShipwreckHabitat habitat;InputSettings original,testSettings;Mouse mouse;Keyboard keyboard;
        string originalKey;bool originalPersist;const string TestKey="Reefkeeper.V4.AutomatedCheck";
        string output;
        public static void Run(){new GameObject("V4 integration check").AddComponent<ReefV4SmokeCheck>();}
        IEnumerator Start()
        {
            output=Path.GetFullPath("../artifacts/v4-check");Directory.CreateDirectory(output);
            var routine=Check();Exception failure=null;
            while(true)
            {
                object step=null;bool more=false;
                try{more=routine.MoveNext();if(more)step=routine.Current;}catch(Exception e){failure=e;}
                if(failure!=null||!more)break;yield return step;
            }
            File.WriteAllText(output+"/result.txt",(failure==null?"PASS: "+checks.Count+" checks":"FAIL: "+failure)+"\n"+string.Join("\n",checks));
            if(failure!=null)Debug.LogException(failure);
            EditorApplication.isPlaying=false;
        }
        void Require(bool value,string name){if(!value)throw new Exception(name);checks.Add(name);}
        IEnumerator Check()
        {
            yield return new WaitForSeconds(.5f);
            habitat=ShipwreckHabitat.Instance;Require(habitat&&habitat.deck,"The wreck mesh is available for surface planting");
            originalKey=habitat.saveKey;originalPersist=habitat.persist;habitat.saveKey=TestKey;habitat.persist=true;PlayerPrefs.DeleteKey(TestKey);habitat.ReloadSave();
            original=InputSystem.settings;testSettings=Instantiate(original);InputSystem.settings=testSettings;
            testSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;testSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            foreach(var d in InputSystem.devices.ToArray())if(d.enabled&&(d is Mouse||d is Keyboard)){physical.Add(d);InputSystem.DisableDevice(d);}
            mouse=InputSystem.AddDevice<Mouse>("V4 test mouse");keyboard=InputSystem.AddDevice<Keyboard>("V4 test keyboard");mouse.MakeCurrent();keyboard.MakeCurrent();
            var w=FindFirstObjectByType<ReefWorkshop>();w.xrGroup.SetActive(false);w.desktopPlayer.SetActive(true);
            var motor=w.desktopPlayer.GetComponent<DiveMotor>();motor.Automated=true;
            var card=DiveCardMock.Instance;
            Require(habitat.UnlockedCount==0&&!habitat.Select(1),"New profile is locked and empty items cannot be selected");
            int branch=habitat.Id("BranchCoral"),disc=habitat.Id("DiscCoral"),lemon=habitat.Id("TubeSponge_Lemon");
            habitat.Data.inventory[branch]=2;habitat.Data.inventory[lemon]=2;habitat.Data.inventory[disc]=1;
            card.SetOpen(true);card.SelectTab(1);yield return new WaitForSeconds(.65f);
            Require(!card.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Get TEST KIT"),"The collection has no playtest grant button");
            var choose=card.GetComponentsInChildren<UnityEngine.UI.Text>().First(t=>t.text==habitat.Name(branch)+" x2");
            var choosePosition=choose.transform.position;ClickAt(choosePosition,true);yield return null;yield return null;ClickAt(choosePosition,false);yield return new WaitForSeconds(.6f);
            var issued=FindObjectsByType<ReefCoralCapsule>(FindObjectsSortMode.None).Single(ball=>ball.Species==branch);
            Require(issued&&!card.IsOpen,"Collection selection issues a coral capsule and closes the journal");
            Require(habitat.Data.inventory.Sum()==5,"Selecting reserves no inventory until placement");
            Destroy(issued.gameObject);
            var cam=Camera.main;var first=PlantOnDeck(branch);
            Require(habitat.Count(branch)==1,"One mature coral is consumed at a real deck contact");
            Require(habitat.UnlockedCount==0,"One coral does not unlock a visitor");
            Require(!habitat.TryPlantCapsule(branch,first.collider,first.point,first.normal)&&habitat.Count(branch)==1,"An occupied position rejects overlap without consuming stock");
            PlantOnDeck(branch);Require(habitat.UnlockedCount==0,"Incomplete recipe remains locked");
            var mushroom=PlantOnDeck(disc);
            Require(habitat.Data.unlocked[0]&&!habitat.Data.unlocked[1],"First composition unlocks only its matching visitor");
            yield return null;Require(habitat.GetComponentsInChildren<ReefFishSchool>().Length==1,"Unlocked visitor creates one real animated fish school");
            PlantOnDeck(lemon);PlantOnDeck(lemon);yield return null;
            Require(habitat.UnlockedCount==2,"Distinct second composition unlocks the second visitor");
            Require(habitat.GetComponentsInChildren<ReefFishSchool>().Length==2,"Both unlocked visitor schools are present without duplicates");
            Require(habitat.Data.inventory.Sum()+habitat.Data.plants.Count==5,"Inventory is conserved through placements");
            Require(habitat.Retrieve(2),"Taking back the mushroom returns it to stock");
            Require(habitat.Count(disc)==1&&habitat.UnlockedCount==2,"Discoveries persist after rearranging the habitat");
            Require(habitat.TryPlantCapsule(disc,mushroom.collider,mushroom.point,mushroom.normal),"A retrieved area can be planted again");
            habitat.ReloadSave();yield return null;
            Require(habitat.UnlockedCount==2&&habitat.Data.plants.Count==5,"Local save reload preserves layout, inventory and discoveries");
            Require(habitat.VisitorIcon(0)&&habitat.VisitorIcon(1),"Encyclopedia uses captures of both real visitor models");
            cam.transform.position=new Vector3(2.3f,1.4f,6.4f);cam.transform.rotation=Quaternion.Euler(16,0,0);
            yield return new WaitForEndOfFrame();Save("decorated-wreck.png");card.SetOpen(true);card.SelectTab(2);yield return new WaitForSeconds(.65f);yield return new WaitForEndOfFrame();Save("unlocked-encyclopedia.png");
            card.SetOpen(false);yield return new WaitForSeconds(.6f);
            var planting=FindFirstObjectByType<CoralPlanting>();var pickup=w.GetComponent<ReefCoralPickup>();var shop=FindFirstObjectByType<CoralShop>();
            var socket=FindObjectsByType<RackSocket>(FindObjectsSortMode.None).First(s=>s.moss&&s.moss.surfaceKind==ReefSurfaceKind.Algae&&s.IsFree&&s.grade==RackSocket.Grade.B);
            socket.moss.ApplyStroke(1000);var coral=Instantiate(habitat.species[branch]);coral.name="BranchCoral";
            var fragment=CoralSeating.MakePickable(coral,pickup,shop.outline,pickup.hand.interactionManager);pickup.Give(fragment);yield return null;
            Require(pickup.Held==fragment,"Existing pickup flow holds a nursery coral");
            var nurture=planting.Plant(socket);Require(nurture!=null,"Normal nursery planting still works");
            Require(!habitat.Harvest(nurture),"Immature coral cannot be harvested");
            nurture.secondsPerStage=.01f;nurture.mossReturnSeconds=new Vector2(100,100);
            yield return new WaitForSeconds(.1f);Require(planting.Fertilize(nurture),"First fertilization advances nursery growth");
            yield return new WaitForSeconds(.1f);Require(planting.Fertilize(nurture),"Second fertilization reaches mature stage");
            yield return new WaitForSeconds(.1f);int before=habitat.Count(branch);
            string photoKey=ReefSaveSlots.Key("Reefkeeper.Photos.Taken."+nurture.species);
            bool hadPhotoKey=PlayerPrefs.HasKey(photoKey);int priorPhoto=PlayerPrefs.GetInt(photoKey);
            try
            {
                Photos.ReefPhotoAlbum.RecordPhotographed(nurture.species);
                Require(habitat.Harvest(nurture)&&habitat.Count(branch)==before+1&&socket.IsFree,"Photographed mature harvest adds one collected coral and frees the nursery socket");
            }
            finally
            {
                if(hadPhotoKey)PlayerPrefs.SetInt(photoKey,priorPhoto);else PlayerPrefs.DeleteKey(photoKey);
                PlayerPrefs.Save();
            }
            Require(!habitat.Harvest(nurture)&&habitat.Count(branch)==before+1,"A harvested coral cannot be harvested twice");
            habitat.ResetPrototype();Require(habitat.UnlockedCount==0&&habitat.Data.inventory.Sum()==0&&habitat.Data.plants.Count==0,"Explicit prototype reset clears all habitat progress");
            habitat.ReloadSave();Require(habitat.UnlockedCount==0,"Reset persists to the isolated test profile");
        }
        RaycastHit PlantOnDeck(int species)
        {
            Bounds bounds=habitat.deck.bounds;
            for(float z=bounds.min.z;z<bounds.max.z;z+=.35f)
            for(float x=bounds.min.x;x<bounds.max.x;x+=.35f)
            {
                var ray=new Ray(new Vector3(x,bounds.max.y+.5f,z),Vector3.down);
                if(habitat.deck.Raycast(ray,out var hit,bounds.size.y+1f) &&
                   habitat.TryPlantCapsule(species,hit.collider,hit.point,hit.normal))return hit;
            }
            throw new Exception("Could not find a suitable deck surface for "+habitat.Name(species));
        }
        void ClickAt(Vector3 point,bool down){InputSystem.QueueStateEvent(mouse,new MouseState{position=Camera.main.WorldToScreenPoint(point),buttons=(ushort)(down?1:0)});}
        void Save(string name){var t=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(output+"/"+name,t.EncodeToPNG());Destroy(t);}
        void OnDestroy()
        {
            if(mouse!=null&&mouse.added)InputSystem.RemoveDevice(mouse);if(keyboard!=null&&keyboard.added)InputSystem.RemoveDevice(keyboard);
            foreach(var d in physical)if(d.added)InputSystem.EnableDevice(d);if(original)InputSystem.settings=original;if(testSettings)Destroy(testSettings);
            if(habitat&&originalKey!=null){habitat.saveKey=originalKey;habitat.persist=originalPersist;}
            PlayerPrefs.DeleteKey(TestKey);PlayerPrefs.Save();
        }
    }
}
#endif
