using Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    [UpdateAfter(typeof(TriggerSystem))]
    public partial struct ArrivalSystem : ISystem
    {
        private EntityQuery _sheepQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, LocalTransform, Health>()
                .WithAllRW<SheepArrival>()
                .Build();

            state.RequireForUpdate(_sheepQuery);
            state.RequireForUpdate<GoalZone>();
            state.RequireForUpdate<HerdStats>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            GoalZone goal = SystemAPI.GetSingleton<GoalZone>();
            NativeQueue<byte> arrivals = new NativeQueue<byte>(Allocator.TempJob);

            DetectArrivalsJob detectJob = new DetectArrivalsJob
            {
                Center = goal.Center.xz,
                RadiusSquared = goal.Radius * goal.Radius,
                Arrivals = arrivals.AsParallelWriter()
            };

            AddArrivalsJob addJob = new AddArrivalsJob
            {
                Arrivals = arrivals,
                Stats = SystemAPI.GetComponentLookup<HerdStats>(false),
                StatsEntity = SystemAPI.GetSingletonEntity<HerdStats>()
            };

            JobHandle detectHandle = detectJob.ScheduleParallel(_sheepQuery, state.Dependency);
            JobHandle addHandle = addJob.Schedule(detectHandle);
            state.Dependency = arrivals.Dispose(addHandle);
        }

        [BurstCompile]
        public partial struct DetectArrivalsJob : IJobEntity
        {
            public float2 Center;
            public float RadiusSquared;
            public NativeQueue<byte>.ParallelWriter Arrivals;

            public void Execute(ref SheepArrival arrival, in LocalTransform transform, in Health health)
            {
                if (arrival.HasArrived || health.Value <= 0f)
                {
                    return;
                }

                float2 offset = transform.Position.xz - Center;

                if (math.lengthsq(offset) <= RadiusSquared)
                {
                    arrival.HasArrived = true;
                    Arrivals.Enqueue(1);
                }
            }
        }

        [BurstCompile]
        public struct AddArrivalsJob : IJob
        {
            [ReadOnly] public NativeQueue<byte> Arrivals;
            public ComponentLookup<HerdStats> Stats;
            public Entity StatsEntity;

            public void Execute()
            {
                int count = Arrivals.Count;

                if (count == 0)
                {
                    return;
                }

                HerdStats stats = Stats[StatsEntity];
                stats.Arrived += count;
                Stats[StatsEntity] = stats;
            }
        }
    }
}