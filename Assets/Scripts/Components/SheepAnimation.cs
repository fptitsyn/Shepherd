using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public enum SheepClip : byte { Idle, Walk, Run }

    public struct SheepAnimation : IComponentData
    {
        public SheepClip Clip;
        public float Time;
        public float Blend;
        public float3 PreviousPose;
        public float3 Pose;
    }

    public enum PartType : byte { Model, Head, Leg }

    [InternalBufferCapacity(6)]
    public struct SheepPart : IBufferElementData
    {
        public Entity Entity;
        public PartType Type;
        public float3 RestPosition;
        public float StrideSign;
    }
}
