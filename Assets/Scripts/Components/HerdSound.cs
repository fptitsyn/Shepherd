using Unity.Entities;

namespace Components
{
    public enum HerdSound : byte { Spawn, Call, Alarm, Arrival, AllHome }

    public struct SoundRequest : IBufferElementData
    {
        public HerdSound Sound;
    }

    // Запоминаем прошлое состояние стада, чтобы звук срабатывал один раз при изменении.
    public struct HerdSoundState : IComponentData
    {
        public bool Spawned;
        public bool Called;
        public bool Fleeing;
        public int Arrived;
        public float ArrivalCooldown;
    }
}
