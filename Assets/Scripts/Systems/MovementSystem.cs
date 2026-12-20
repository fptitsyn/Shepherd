using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct MovementSystem : ISystem
    {
        private EntityQuery _sheepMovementQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepMovementQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, MoveTarget, MoveSpeed, LocalTransform, Danger, FleeState>()
                .WithAllRW<PhysicsVelocity, PhysicsMass>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build();

            state.RequireForUpdate(_sheepMovementQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            MovementJob job = new MovementJob { DeltaTime = SystemAPI.Time.DeltaTime };
            state.Dependency = job.ScheduleParallel(_sheepMovementQuery, state.Dependency);
        }

        [BurstCompile]
        [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
        public partial struct MovementJob : IJobEntity
        {
            public float DeltaTime;

            public void Execute(ref PhysicsVelocity velocity, ref PhysicsMass mass, in LocalTransform transform,
                in MoveTarget target, in MoveSpeed speed, in Danger danger, EnabledRefRO<FleeState> flee)
            {
                mass.InverseInertia = float3.zero;
                velocity.Angular = float3.zero;

                float3 destination = flee.ValueRO ? danger.SteeringTarget : target.Position;
                float3 direction = destination - transform.Position;
                direction.y = 0f;

                float distance = math.length(direction);
                float3 horizontalVelocity = float3.zero;

                float limit = math.max(0f, speed.Value);
                if (distance > 0.1f)
                {
                    float maxSpeed = (distance - 0.1f) / math.max(DeltaTime, 0.0001f);
                    float movementSpeed = math.min(limit, maxSpeed);
                    horizontalVelocity = direction / distance * movementSpeed;
                }

                horizontalVelocity += danger.Separation * limit;
                if (math.lengthsq(horizontalVelocity) > limit * limit)
                {
                    horizontalVelocity = math.normalize(horizontalVelocity) * limit;
                }

                velocity.Linear.x = horizontalVelocity.x;
                velocity.Linear.z = horizontalVelocity.z;
            }
        }
    }
}
