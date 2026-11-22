using Components;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    public partial struct HerdCommandSystem : ISystem
    {
        private EntityQuery _sheepQuery;
        private uint _lastVersion;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, SheepArrival>()
                .WithAllRW<MoveTarget>()
                .Build();

            state.RequireForUpdate(_sheepQuery);
            state.RequireForUpdate<GoalZone>();
            state.RequireForUpdate<HerdCommand>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            HerdCommand command = SystemAPI.GetSingleton<HerdCommand>();

            if (command.Version == 0 || command.Version == _lastVersion)
            {
                return;
            }

            GoalZone goal = SystemAPI.GetSingleton<GoalZone>();
            AssignGoalJob job = new AssignGoalJob { GoalPosition = goal.Center };

            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
            _lastVersion = command.Version;
        }

        [BurstCompile]
        public partial struct AssignGoalJob : IJobEntity
        {
            public float3 GoalPosition;

            public void Execute(ref MoveTarget target, in SheepArrival arrival)
            {
                if (!arrival.HasArrived)
                {
                    target.Position = GoalPosition;
                }
            }
        }
    }
}