using System.Collections.Generic;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Reefkeeper
{
    /// <summary>One desktop selection, including safe cleanup after external XRI cancellation.</summary>
    public sealed class ReefFeedDesktopInteractor : XRBaseInteractor
    {
        public XRGrabInteractable Requested { get; private set; }
        public bool Holding => Requested && IsSelecting(Requested);
        public override bool isSelectActive => Requested;
        public override bool CanSelect(IXRSelectInteractable target) => ReferenceEquals(target, Requested);
        public override void GetValidTargets(List<IXRInteractable> targets)
        { targets.Clear(); if (Requested) targets.Add(Requested); }
        public void Begin(XRGrabInteractable target)
        {
            End(); Requested = target;
            interactionManager.SelectEnter((IXRSelectInteractor)this, (IXRSelectInteractable)target);
            if (!IsSelecting(target)) Requested = null;
        }
        public void End()
        {
            var target = Requested;
            if (target && IsSelecting(target)) interactionManager.SelectExit((IXRSelectInteractor)this, (IXRSelectInteractable)target);
            Requested = null;
        }
    }
}
