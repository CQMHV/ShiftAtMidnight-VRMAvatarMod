// SPDX-License-Identifier: AGPL-3.0-only
using Fusion;
using UnityEngine;

namespace ShiftAtMidnight.VRMAvatarMod.Rendering;

internal sealed class RatBodyView : IDisposable
{
    private readonly MeshRenderer mesh;
    private readonly SmallRig rig;
    private readonly NetworkObject item;
    private readonly Quaternion heading;
    private bool hidden;
    public string ModelId { get; }

    public RatBodyView(NetworkObject item, MeshRenderer mesh, ModelAssets assets, string id, float height)
    {
        this.item = item;
        this.mesh = mesh;
        ModelId = id;
        // Keep the body on its side even when the spherical pickup rolls.
        heading = Quaternion.Euler(0, item.transform.eulerAngles.y, 0);
        rig = new SmallRig(assets, mesh.gameObject.layer, height);
    }

    public bool Animate(uint id, float dt)
    {
        if (!item || !item.IsValid || item.Id.Raw != id || !mesh || !mesh.enabled ||
            !mesh.gameObject.activeInHierarchy || !rig.Alive || (!hidden && mesh.forceRenderingOff)) return false;
        var bounds = mesh.bounds;
        rig.LieDown(bounds.center - Vector3.up * (bounds.extents.y * .45f), heading, dt);
        mesh.forceRenderingOff = true;
        hidden = true;
        return true;
    }

    public void Dispose()
    {
        try { if (hidden && mesh) mesh.forceRenderingOff = false; }
        finally { rig.Dispose(); }
    }
}
