using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper
{
    [DefaultExecutionOrder(1100)]
    public sealed class ReefCargoDock : MonoBehaviour
    {
        public enum Kind { Coral, Fertilizer }
        public Kind kind;
        public float snapRadius=.18f;
        public ParticleSystem sparkle;
        public XRGrabInteractable Occupant { get; private set; }
        static readonly List<ReefCargoDock> docks=new List<ReefCargoDock>();
        readonly ReefScooterContacts contacts=new ReefScooterContacts();
        Rigidbody body;
        Vector3 bottom;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry()=>docks.Clear();
        void OnEnable(){if(!docks.Contains(this))docks.Add(this);}
        void OnDisable(){Release();docks.Remove(this);if(sparkle)sparkle.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
        public bool Accepts(XRGrabInteractable item)=>kind==Kind.Coral?item is ReefCoralFragment:item is ReefFeedDispenser;
        public static bool TryStoreReleased(XRGrabInteractable item)
        {
            if(!item || item.isSelected || !item.isActiveAndEnabled || ReefToolMenu.BlocksWorldInput)return false;
            var point=item.attachTransform?item.attachTransform.position:item.transform.position;
            ReefCargoDock nearest=null;float best=float.PositiveInfinity;
            foreach(var dock in docks)
            {
                if(!dock || dock.Occupant || !dock.Accepts(item))continue;
                float distance=(point-dock.transform.position).sqrMagnitude;
                if(distance<dock.snapRadius*dock.snapRadius && distance<best){nearest=dock;best=distance;}
            }
            return nearest && nearest.Store(item);
        }
        public bool Store(XRGrabInteractable item)
        {
            if(!isActiveAndEnabled || Occupant || !item || !item.isActiveAndEnabled || item.isSelected || !Accepts(item))return false;
            var coral=item as ReefCoralFragment;var feed=item as ReefFeedDispenser;
            if(coral && coral.CargoDock)coral.CargoDock.Release();
            if(feed){if(feed.CargoDock)feed.CargoDock.Release();if(feed.refill)feed.refill.Detach(feed);}
            item.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            body=item.GetComponent<Rigidbody>();if(!body)return false;
            if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
            body.isKinematic=true;
            foreach(var c in item.colliders)if(c)c.isTrigger=false;
            contacts.Capture(item.transform);
            item.transform.rotation=transform.rotation;
            var bounds=new Bounds(item.transform.position,Vector3.zero);bool first=true;
            foreach(var r in item.GetComponentsInChildren<MeshRenderer>())
            {
                if(!r.enabled || r.name.Contains("outline"))continue;
                if(first){bounds=r.bounds;first=false;}else bounds.Encapsulate(r.bounds);
            }
            bottom=item.transform.InverseTransformPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
            Occupant=item;if(coral)coral.CargoDock=this;if(feed)feed.CargoDock=this;
            Follow();if(sparkle)sparkle.Play(true);return true;
        }
        public void Release()
        {
            contacts.Restore();
            if(Occupant is ReefCoralFragment coral)coral.CargoDock=null;
            if(Occupant is ReefFeedDispenser feed)feed.CargoDock=null;
            Occupant=null;body=null;
        }
        void LateUpdate()
        {
            if(!Occupant)return;
            if(!Occupant.isActiveAndEnabled || Occupant.isSelected){Release();return;}
            Follow();
        }
        void Follow()
        {
            var rotation=transform.rotation;
            var position=transform.position-rotation*Vector3.Scale(bottom,Occupant.transform.lossyScale);
            Occupant.transform.SetPositionAndRotation(position,rotation);body.position=position;body.rotation=rotation;
        }
#if UNITY_EDITOR
        void OnDrawGizmosSelected(){Gizmos.color=Color.cyan;Gizmos.DrawWireSphere(transform.position,snapRadius);}
#endif
    }
}
