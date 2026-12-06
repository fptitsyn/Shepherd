using Unity.Entities;
using Unity.Mathematics;

namespace Components
{
    public struct WanderState : IComponentData, IEnableableComponent { }
    public struct GoToPenState : IComponentData, IEnableableComponent { }
    public struct FleeState : IComponentData, IEnableableComponent { }

    public struct SheepPathProgress : IComponentData
    {
        public int LastCell;
        public int LastWalkableCell;
        public float2 ProgressPosition;
        public float TimeWithoutProgress;
        public Entity GridEntity;
    }

    [InternalBufferCapacity(16)]
    public struct SheepPathStep : IBufferElementData
    {
        public int Cell;
    }

    public enum NavigationCell : byte
    {
        Open,
        Clearance,
        Wall
    }

    public struct NavigationGridBlob
    {
        public BlobArray<NavigationCell> Cells;
    }

    public struct SheepNavigationGrid : IComponentData
    {
        public float2 Origin;
        public int2 Size;
        public float CellSize;
        public int GoalCell;
        public BlobAssetReference<NavigationGridBlob> Blob;

        public bool TryGetIndex(float2 position, out int index)
        {
            int2 cell = (int2)math.floor((position - Origin) / CellSize);

            if (math.any(cell < 0) || math.any(cell >= Size))
            {
                index = -1;
                return false;
            }

            index = cell.y * Size.x + cell.x;
            return true;
        }

        public float2 GetCenter(int index)
        {
            int2 cell = new int2(index % Size.x, index / Size.x);
            return Origin + ((float2)cell + 0.5f) * CellSize;
        }
    }
}
