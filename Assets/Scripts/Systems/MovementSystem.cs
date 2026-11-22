using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    public partial struct MovementSystem : ISystem
    {
        private EntityQuery _sheepMovementQuery;
        
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepMovementQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, MoveTarget, MoveSpeed, LocalTransform, Danger>()
                .WithAllRW<PhysicsVelocity, PhysicsMass>()
                .Build();

            state.RequireForUpdate(_sheepMovementQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<HerdCommand>(out HerdCommand command) && command.Version == 0)
            {
                return;
            }
            
            MovementJob job = new MovementJob();
            
            state.Dependency = job.ScheduleParallel(_sheepMovementQuery, state.Dependency);
        }

        [BurstCompile]
        public partial struct MovementJob : IJobEntity
        {
            [BurstCompile]
            public void Execute(ref PhysicsVelocity velocity, ref PhysicsMass mass,
                in LocalTransform transform, in MoveTarget target, in MoveSpeed speed, in Danger danger)
            {
                mass.InverseInertia = float3.zero;
                velocity.Angular = float3.zero;

                float3 destination = danger.IsFleeing ? danger.SteeringTarget : target.Position;

                float3 direction = destination - transform.Position;
                direction.y = 0f;

                float distance = math.length(direction);
                float3 horizontalVelocity = float3.zero;

                if (distance > 0.1f)
                {
                    horizontalVelocity = direction / distance * speed.Value;
                }

                velocity.Linear.x = horizontalVelocity.x;
                velocity.Linear.z = horizontalVelocity.z;
            }
        }
    }
}