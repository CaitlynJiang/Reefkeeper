using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Reefkeeper;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using Reefkeeper.Photos;
public static class InspectFertilizerInteraction
{
    public static string Main()
    {
        var s = Object.FindFirstObjectByType<ReefFeedRefill>(FindObjectsInactive.Include);
        var f = s.dispenser; var p = f.workshop.GetComponent<ReefCoralPickup>();
        var b = new StringBuilder();
        b.AppendLine($"scene={SceneManager.GetActiveScene().path} dirty={SceneManager.GetActiveScene().isDirty} play={Application.isPlaying} available={s.GiftAvailable} claimed={s.GiftClaimed} required={s.requireCatPhotoGift} album={ReefPhotoAlbum.Has(LuckyCatProgress.CatSpecies)}");
        b.AppendLine($"active={f.gameObject.activeInHierarchy} enabled={f.enabled} held={f.Held} remaining={f.PelletsRemaining} layer={f.gameObject.layer} mask={f.interactionLayers.value} manager={f.interactionManager} menu={ReefToolMenu.BlocksWorldInput} center={p.CenterAimMode} cursor={Cursor.lockState} hands={ReefInput.HandsMode} focus={Application.isFocused}");
        b.AppendLine($"box={f.transform.position:F4} rot={f.transform.eulerAngles:F2} scale={f.transform.lossyScale:F3} nozzle={f.nozzle.position:F4} dir={f.nozzle.forward:F3} angle={Vector3.Angle(f.nozzle.forward,Vector3.up)}");
        foreach(var c in f.GetComponentsInChildren<Collider>(true)) b.AppendLine($"collider={c.name} enabled={c.enabled} trigger={c.isTrigger} bounds={c.bounds} registered={f.colliders.Contains(c)}");
        foreach(var r in f.visual.GetComponentsInChildren<Renderer>(true)) b.AppendLine($"renderer={r.name} bounds={r.bounds}");
        foreach(var i in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(i=>i is NearFarInteractor || i is ReefFeedDesktopInteractor))
            b.AppendLine($"interactor={i.name} active={i.isActiveAndEnabled} layers={i.interactionLayers.value} selected={i.hasSelection} canSelect={(Application.isPlaying ? f.IsSelectableBy((IXRSelectInteractor)i) : false)}");
        var view=p.View;
        if(view) {
            b.AppendLine($"view={view.name} pos={view.transform.position:F3} forward={view.transform.forward:F3} distance={Vector3.Distance(view.transform.position,f.transform.position)}");
            foreach(var h in Physics.RaycastAll(view.transform.position,view.transform.forward,4,~0,QueryTriggerInteraction.Collide).OrderBy(h=>h.distance))
                b.AppendLine($"aimHit={h.collider.name} distance={h.distance} trigger={h.collider.isTrigger}");
        }
        return b.ToString();
    }
}
