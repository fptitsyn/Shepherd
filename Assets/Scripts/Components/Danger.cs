using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct Danger : IComponentData
    {
        public float DetectionRadius;
        public float ReleaseRadius;

        public float3 Separation;
        public bool IsFleeing;
        public float3 SteeringTarget;
    }
}