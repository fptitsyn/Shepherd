using Components;
using Unity.Burst;
using Unity.Entities;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(RandomTargetSystem))]
    [UpdateBefore(typeof(FlowFieldSystem))]
    public partial struct HerdCommandSystem : ISystem
    {
        private EntityQuery _sheepQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, Danger>()
                .WithAllRW<WanderState, GoToPenState>()
                .WithAllRW<FleeState>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build();

            state.RequireForUpdate(_sheepQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            UpdateStateJob job = new UpdateStateJob
            {
                Called = SystemAPI.TryGetSingleton<HerdCommand>(out HerdCommand command) && command.Called
            };

            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
        }

        [BurstCompile]
        [WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)]
        public partial struct UpdateStateJob : IJobEntity
        {
            public bool Called;

            public void Execute(in Danger danger, EnabledRefRW<WanderState> wander,
                EnabledRefRW<GoToPenState> goToPen, EnabledRefRW<FleeState> flee)
            {
                bool shouldFlee = danger.IsFleeing;
                bool shouldGoToPen = Called && !shouldFlee;

                wander.ValueRW = !Called && !shouldFlee;
                goToPen.ValueRW = shouldGoToPen;
                flee.ValueRW = shouldFlee;
            }
        }
    }
}
