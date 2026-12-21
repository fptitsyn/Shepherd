using Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Systems
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(HerdCommandSystem))]
    [UpdateBefore(typeof(MovementSystem))]
    public partial struct FlowFieldSystem : ISystem
    {
        private EntityQuery _wolves;
        private NativeList<int2> _wolfCells;
        private NativeArray<int> _next;
        private SheepNavigationGrid _grid;
        private JobHandle _lastUse;
        private float _timer;

        public void OnCreate(ref SystemState state)
        {
            _wolves = SystemAPI.QueryBuilder().WithAll<Wolf, LocalTransform>().Build();
            _wolfCells = new NativeList<int2>(Allocator.Persistent);
            _next = new NativeArray<int>(0, Allocator.Persistent);
            state.RequireForUpdate<HerdCommand>();
        }

        public void OnDestroy(ref SystemState state)
        {
            _lastUse.Complete();
            _wolfCells.Dispose();
            _next.Dispose();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.GetSingleton<HerdCommand>().Called)
            {
                _grid = default;
                return;
            }

            SystemAPI.TryGetSingleton<SheepNavigationGrid>(out var grid);
            bool changed = !_grid.Blob.Equals(grid.Blob) || _grid.GoalCell != grid.GoalCell
                || !_grid.Origin.Equals(grid.Origin) || !_grid.Size.Equals(grid.Size)
                || !Mathf.Approximately(_grid.CellSize, grid.CellSize);

            JobHandle dependency = JobHandle.CombineDependencies(state.Dependency, _lastUse);
            if (grid.Blob.IsCreated)
            {
                _timer -= SystemAPI.Time.DeltaTime;
                int count = _wolves.CalculateEntityCount();
                if (changed || count != _wolfCells.Length || (_timer <= 0f && count > 0))
                {
                    _timer = 0.25f;
                    var wolves = new NativeArray<float2>(count, Allocator.TempJob);
                    changed |= count != _wolfCells.Length;
                    _wolfCells.Resize(count, NativeArrayOptions.ClearMemory);
                    int i = 0;
                    foreach (var transform in SystemAPI.Query<RefRO<LocalTransform>>().WithAll<Wolf>())
                    {
                        float2 position = transform.ValueRO.Position.xz;
                        int2 cell = (int2)math.floor((position - grid.Origin) / grid.CellSize);
                        changed |= !_wolfCells[i].Equals(cell);
                        _wolfCells[i] = cell;
                        wolves[i++] = position;
                    }

                    if (changed)
                    {
                        dependency = Rebuild(grid, wolves, dependency);
                    }

                    dependency = wolves.Dispose(dependency);
                }
            }

            _grid = grid;

            FollowFieldJob follow = new FollowFieldJob { Grid = grid, Next = _next };
            _lastUse = follow.ScheduleParallel(dependency);
            state.Dependency = _lastUse;
        }

        private JobHandle Rebuild(SheepNavigationGrid grid, NativeArray<float2> wolves, JobHandle dependency)
        {
            int count = grid.Size.x * grid.Size.y;
            if (_next.Length != count)
            {
                dependency = _next.Dispose(dependency);
                _next = new NativeArray<int>(count, Allocator.Persistent);
            }

            var costs = new NativeArray<int>(count, Allocator.TempJob);
            var distance = new NativeArray<float>(count, Allocator.TempJob);
            var costJob = new CostFieldJob
            {
                Grid = grid,
                Wolves = wolves,
                Costs = costs
            };
            var integration = new IntegrationFieldJob 
            { 
                Grid = grid,
                Costs = costs,
                Distance = distance 
            };
            var flow = new FlowFieldJob
            {
                Grid = grid,
                Costs = costs,
                Distance = distance,
                Next = _next
            };

            JobHandle handle = costJob.Schedule(count, 64, dependency);
            handle = integration.Schedule(handle);
            handle = flow.Schedule(count, 64, handle);
            return JobHandle.CombineDependencies(costs.Dispose(handle), distance.Dispose(handle));
        }

        [BurstCompile]
        [WithAll(typeof(Sheep), typeof(GoToPenState))]
        public partial struct FollowFieldJob : IJobEntity
        {
            public SheepNavigationGrid Grid;
            [ReadOnly] public NativeArray<int> Next;

            public void Execute(ref MoveTarget target, in LocalTransform transform)
            {
                float3 position = transform.Position;
                target.Position = position;
                if (!Grid.Blob.IsCreated || !Grid.TryGetIndex(position.xz, out int cell) || Next[cell] < 0)
                {
                    return;
                }

                float2 point = Grid.GetCenter(Next[cell]);
                target.Position = new float3(point.x, position.y, point.y);
            }
        }
    }
}
