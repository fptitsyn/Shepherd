using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct GoalZone : IComponentData
    {
        public float3 Center;
        public float Radius;
    }

    public struct HerdCommand : IComponentData
    {
        public uint Version;
    }

    public struct HerdStats : IComponentData
    {
        public int Spawned;
        public int Arrived;
    }

    public struct SheepArrival : IComponentData
    {
        public bool HasArrived;
    }
}