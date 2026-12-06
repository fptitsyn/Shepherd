using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(HerdCommandSystem))]
    [UpdateBefore(typeof(MovementSystem))]
    public partial struct RandomTargetSystem : ISystem
    {
        private EntityQuery _sheepQuery;
        private float _timer;
        private Random _random;

        public void OnCreate(ref SystemState state)
        {
            _random = new Random((uint)UnityEngine.Random.Range(1, 100000));

            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, WanderState, LocalTransform>()
                .WithAllRW<MoveTarget>()
                .Build();

            state.RequireForUpdate(_sheepQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            _timer += SystemAPI.Time.DeltaTime;

            if (_timer < 3f)
            {
                return;
            }

            _timer -= 3f;

            RandomTargetJob job = new RandomTargetJob { Seed = _random.NextUInt() };
            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
        }

        [BurstCompile]
        public partial struct RandomTargetJob : IJobEntity
        {
            public uint Seed;

            public void Execute(Entity entity, ref MoveTarget target, in LocalTransform transform)
            {
                uint seed = math.hash(new uint3(Seed, (uint)entity.Index, (uint)entity.Version));
                Random random = new Random(math.max(1u, seed));

                if (random.NextFloat() >= 0.1f)
                {
                    return;
                }

                float x = random.NextFloat(-3f, 3f);
                float z = random.NextFloat(-3f, 3f);
                target.Position = transform.Position + new float3(x, 0f, z);
            }
        }
    }
}
