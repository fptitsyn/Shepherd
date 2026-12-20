using Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    public partial struct DangerDetectionSystem : ISystem
    {
        private EntityQuery _sheepDangerQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepDangerQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, LocalTransform>()
                .WithAllRW<Danger>()
                .Build();

            state.RequireForUpdate(_sheepDangerQuery);
            state.RequireForUpdate<PhysicsWorldSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SheepDangerDetectionJob job = new SheepDangerDetectionJob
            {
                World = SystemAPI.GetSingleton<PhysicsWorldSingleton>(),
                SheepLookup = SystemAPI.GetComponentLookup<Sheep>(true),
                Wolves = SystemAPI.GetComponentLookup<Wolf>(true)
            };

            state.Dependency = job.ScheduleParallel(_sheepDangerQuery, state.Dependency);
        }

        [BurstCompile]
        public partial struct SheepDangerDetectionJob : IJobEntity
        {
            [ReadOnly] public PhysicsWorldSingleton World;
            [ReadOnly] public ComponentLookup<Sheep> SheepLookup;
            [ReadOnly] public ComponentLookup<Wolf> Wolves;

            public void Execute(Entity entity, ref Danger danger, in LocalTransform transform)
            {
                float3 position = transform.Position;

                const float spacing = 1.8f;
                float radius = danger.IsFleeing ? danger.ReleaseRadius : danger.DetectionRadius;
                float nearest = radius;
                float3 escape = float3.zero;
                float3 separation = float3.zero;
                CollisionWorld world = World.CollisionWorld;
                CollisionFilter filter = new CollisionFilter
                {
                    BelongsTo = 1 << 6,
                    CollidesWith = (1 << 6) | (1 << 7)
                };

                var hits = new NativeList<DistanceHit>(Allocator.Temp);
                world.OverlapSphere(position, math.max(radius, spacing), ref hits, filter);

                foreach (DistanceHit hit in hits)
                {
                    if (hit.Entity == entity)
                    {
                        continue;
                    }

                    float3 away = position - world.Bodies[hit.RigidBodyIndex].WorldFromBody.pos;
                    away.y = 0f;
                    float distance = math.length(away);
                    if (Wolves.HasComponent(hit.Entity) && distance < nearest)
                    {
                        nearest = distance;
                        escape = math.normalizesafe(away, new float3(0f, 0f, 1f));
                    }
                    else if (SheepLookup.HasComponent(hit.Entity) && distance < spacing)
                    {
                        separation += math.normalizesafe(away) * (1f - distance / spacing);
                    }
                }

                hits.Dispose();
                danger.Separation = separation / math.max(1f, math.length(separation)) * 0.65f;
                danger.IsFleeing = nearest < radius;
                danger.SteeringTarget = position + escape * danger.ReleaseRadius;
            }
        }
    }
}
