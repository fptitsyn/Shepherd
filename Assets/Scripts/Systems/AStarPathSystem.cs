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
    public partial struct AStarPathSystem : ISystem
    {
        private EntityQuery _sheepQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            _sheepQuery = SystemAPI.QueryBuilder()
                .WithAll<Sheep, GoToPenState, LocalTransform>()
                .WithAllRW<SheepPathProgress, SheepPathStep>()
                .WithAllRW<MoveTarget>()
                .Build();

            state.RequireForUpdate(_sheepQuery);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            SystemAPI.TryGetSingleton<SheepNavigationGrid>(out SheepNavigationGrid grid);
            SystemAPI.TryGetSingletonEntity<SheepNavigationGrid>(out Entity gridEntity);

            FollowPathJob job = new FollowPathJob
            {
                Grid = grid,
                GridEntity = gridEntity,
                DeltaTime = SystemAPI.Time.DeltaTime
            };
            state.Dependency = job.ScheduleParallel(_sheepQuery, state.Dependency);
        }

        [BurstCompile]
        public partial struct FollowPathJob : IJobEntity
        {
            private const float StallSeconds = 1.5f;
            private const float ProgressDistanceSquared = 0.01f;

            public SheepNavigationGrid Grid;
            public Entity GridEntity;
            public float DeltaTime;

            public void Execute(Entity entity, ref MoveTarget target, ref SheepPathProgress progress,
                DynamicBuffer<SheepPathStep> path, in LocalTransform transform)
            {
                float3 position = transform.Position;

                if (!Grid.Blob.IsCreated || !Grid.TryGetIndex(position.xz, out int currentCell))
                {
                    target.Position = position;
                    path.Clear();
                    progress.LastCell = -1;
                    progress.LastWalkableCell = -1;
                    return;
                }

                bool gridChanged = progress.GridEntity != GridEntity;
                if (gridChanged)
                {
                    progress.LastWalkableCell = -1;
                }

                if (Grid.Blob.Value.Cells[currentCell] == NavigationCell.Wall)
                {
                    // A collision can push a sheep into a cell marked as wall by the conservative rasterization.
                    int retreat = progress.LastWalkableCell;
                    bool canRetreat = IsNeighbor(currentCell, retreat, Grid.Size.x)
                        && Grid.Blob.Value.Cells[retreat] != NavigationCell.Wall;
                    target.Position = canRetreat ? WorldTarget(retreat, position.y) : position;
                    path.Clear();
                    progress.LastCell = -1;
                    return;
                }

                progress.LastWalkableCell = currentCell;
                int nextCell = path.Length > 0 ? path[path.Length - 1].Cell : -1;
                bool reachedNextCell = currentCell == nextCell;
                bool leftRoute = currentCell != progress.LastCell && !reachedNextCell
                    && !IsDiagonalSideCell(progress.LastCell, nextCell, currentCell, Grid.Size.x);

                bool needsPath = gridChanged || progress.LastCell < 0 || leftRoute;
                bool stalled = !needsPath && !reachedNextCell && currentCell != Grid.GoalCell
                    && CheckStall(ref progress, position.xz);

                if (needsPath || stalled)
                {
                    AStarSearch.BuildPath(Grid, currentCell, path, stalled ? nextCell : -1);
                    progress.GridEntity = GridEntity;
                    progress.LastCell = currentCell;
                    ResetProgress(ref progress, position.xz);
                }
                else if (reachedNextCell)
                {
                    path.ResizeUninitialized(path.Length - 1);
                    progress.LastCell = currentCell;
                    ResetProgress(ref progress, position.xz);
                }

                if (path.Length == 0 && currentCell != Grid.GoalCell)
                {
                    target.Position = position;
                    return;
                }

                int targetCell = path.Length > 0 ? path[path.Length - 1].Cell : Grid.GoalCell;
                float2 point = Grid.GetCenter(targetCell);

                // Keep different sheep on slightly different lines without leaving the safe cell.
                uint hash = math.hash(new uint2((uint)entity.Index, (uint)entity.Version));
                float2 offset = new float2(hash & 0xFFFFu, hash >> 16) / 65535f - 0.5f;
                point += offset * (Grid.CellSize * 0.7f);

                target.Position = new float3(point.x, position.y, point.y);
            }

            private float3 WorldTarget(int cell, float height)
            {
                float2 point = Grid.GetCenter(cell);
                return new float3(point.x, height, point.y);
            }

            private bool CheckStall(ref SheepPathProgress progress, float2 position)
            {
                if (math.distancesq(position, progress.ProgressPosition) >= ProgressDistanceSquared)
                {
                    ResetProgress(ref progress, position);
                    return false;
                }

                progress.TimeWithoutProgress += DeltaTime;
                return progress.TimeWithoutProgress >= StallSeconds;
            }

            private static void ResetProgress(ref SheepPathProgress progress, float2 position)
            {
                progress.ProgressPosition = position;
                progress.TimeWithoutProgress = 0f;
            }

            private static bool IsNeighbor(int cell, int neighbor, int width)
            {
                return neighbor >= 0 && math.abs(cell % width - neighbor % width) <= 1
                    && math.abs(cell / width - neighbor / width) <= 1;
            }

            private static bool IsDiagonalSideCell(int from, int to, int current, int width)
            {
                if (from < 0 || to < 0)
                {
                    return false;
                }

                int fromX = from % width;
                int fromZ = from / width;
                int toX = to % width;
                int toZ = to / width;
                if (math.abs(fromX - toX) != 1 || math.abs(fromZ - toZ) != 1)
                {
                    return false;
                }

                // The path can briefly enter either side cell before reaching the diagonal destination.
                return current == fromZ * width + toX || current == toZ * width + fromX;
            }
        }
    }
}
