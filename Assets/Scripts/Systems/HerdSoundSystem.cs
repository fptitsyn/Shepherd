using Components;
using Unity.Burst;
using Unity.Entities;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    public partial struct HerdSoundSystem : ISystem
    {
        private EntityQuery _fleeingSheep;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _fleeingSheep = SystemAPI.QueryBuilder().WithAll<Sheep, FleeState>().Build();
            state.RequireForUpdate<HerdSoundState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var job = new CollectSoundsJob
            {
                AnySheepFleeing = !_fleeingSheep.IsEmpty,
                DeltaTime = SystemAPI.Time.DeltaTime
            };

            // У всего стада один счётчик и один буфер звуков на Entity загона.
            state.Dependency = job.Schedule(state.Dependency);
        }

        [BurstCompile]
        public partial struct CollectSoundsJob : IJobEntity
        {
            private const float ArrivalInterval = 0.6f;
            public bool AnySheepFleeing;
            public float DeltaTime;

            public void Execute(ref HerdSoundState previous, ref DynamicBuffer<SoundRequest> requests,
                in HerdStats stats, in HerdCommand command)
            {
                // Буфер содержит события текущего кадра, их прочитает LateUpdate.
                requests.Clear();
                previous.ArrivalCooldown -= DeltaTime;

                if (stats.Spawned > 0 && !previous.Spawned)
                {
                    requests.Add(new SoundRequest { Sound = HerdSound.Spawn });
                }

                if (command.Called && !previous.Called)
                {
                    requests.Add(new SoundRequest { Sound = HerdSound.Call });
                }

                if (AnySheepFleeing && !previous.Fleeing)
                {
                    requests.Add(new SoundRequest { Sound = HerdSound.Alarm });
                }

                if (stats.Arrived > previous.Arrived)
                {
                    // Финальный сигнал имеет приоритет, даже если недавно прозвучал обычный звонок.
                    if (stats.Arrived == stats.Spawned)
                    {
                        requests.Add(new SoundRequest { Sound = HerdSound.AllHome });
                    }
                    else if (previous.ArrivalCooldown <= 0f)
                    {
                        requests.Add(new SoundRequest { Sound = HerdSound.Arrival });
                        previous.ArrivalCooldown = ArrivalInterval;
                    }
                }

                previous.Spawned = stats.Spawned > 0;
                previous.Called = command.Called;
                previous.Fleeing = AnySheepFleeing;
                previous.Arrived = stats.Arrived;
            }
        }
    }
}
