using UnityEngine;
using UnityEngine.XR.Hands;

// XR Hands 1.8.1 checks a Unity Transform from OnAfterDeserialize, which can
// execute on the loading thread. These rigs bind the visual joints at runtime.
// Initialize the base driver's lookup tables before it subscribes to tracking.
public sealed class ShardHandSkeletonDriver : XRHandSkeletonDriver, ISerializationCallbackReceiver
{
    void ISerializationCallbackReceiver.OnBeforeSerialize() { }
    void ISerializationCallbackReceiver.OnAfterDeserialize() { }

    protected override void OnEnable()
    {
        InitializeFromSerializedReferences();
        base.OnEnable();
    }
}
