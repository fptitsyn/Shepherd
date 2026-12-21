using Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Systems
{
    [BurstCompile]
    internal struct CostFieldJob : IJobParallelFor
    {
        public SheepNavigationGrid Grid;
        [ReadOnly] public NativeArray<float2> Wolves;
        [WriteOnly] public NativeArray<int> Costs;

        public void Execute(int index)
        {
            NavigationCell cell = Grid.Blob.Value.Cells[index];
            if (cell == NavigationCell.Wall)
            {
                Costs[index] = 0;
                return;
            }

            int cost = cell == NavigationCell.Clearance ? 10 : 1;
            float2 center = Grid.GetCenter(index);
            foreach (float2 wolf in Wolves)
            {
                float danger = math.saturate(1f - math.distance(center, wolf) / 10f);
                cost += (int)math.round(199f * danger * danger);
            }

            Costs[index] = cost;
        }
    }

    internal static class GridSteps
    {
        // Обходим квадрат 3 × 3 слева направо по строкам. В центре — проверяемая клетка.
        private const int Radius = 1;
        private const int Side = Radius * 2 + 1;
        public const int CellCount = Side * Side;
        private const int NoNeighbor = -1;

        // Диагональ квадрата длиннее стороны в √2 раза. Используем целые веса для Дейкстры.
        private const int StraightCost = 10;
        private const int DiagonalCost = 14;

        public static int Neighbor(SheepNavigationGrid grid, int cell, int slot, out int stepCost)
        {
            // Номер позиции в квадрате превращаем в смещение от центра по X и Z.
            int offsetX = slot % Side - Radius;
            int offsetZ = slot / Side - Radius;
            bool isDiagonal = offsetX != 0 && offsetZ != 0;
            stepCost = isDiagonal ? DiagonalCost : StraightCost;

            if (offsetX == 0 && offsetZ == 0)
            {
                return NoNeighbor;
            }

            // Проверяем координаты до перевода в индекс, чтобы не перескочить на соседнюю строку.
            int width = grid.Size.x;
            int neighborX = cell % width + offsetX;
            int neighborZ = cell / width + offsetZ;
            if (neighborX < 0 || neighborZ < 0 || neighborX >= width || neighborZ >= grid.Size.y)
            {
                return NoNeighbor;
            }

            int neighbor = neighborZ * width + neighborX;
            ref var cells = ref grid.Blob.Value.Cells;
            if (cells[neighbor] == NavigationCell.Wall)
            {
                return NoNeighbor;
            }

            // По прямой можно пройти через Clearance. Для диагонали нужен свободный квадрат 2 × 2.
            if (isDiagonal)
            {
                int sideAlongX = cell + offsetX;
                int sideAlongZ = cell + offsetZ * width;
                if (cells[cell] != NavigationCell.Open || cells[neighbor] != NavigationCell.Open
                    || cells[sideAlongX] != NavigationCell.Open || cells[sideAlongZ] != NavigationCell.Open)
                {
                    return NoNeighbor;
                }
            }

            return neighbor;
        }
    }

    [BurstCompile]
    internal struct IntegrationFieldJob : IJob
    {
        public SheepNavigationGrid Grid;
        [ReadOnly] public NativeArray<int> Costs;
        public NativeArray<int> Distance;

        public void Execute()
        {
            var queue = new NativeList<Node>(Allocator.Temp);
            for (int i = 0; i < Distance.Length; i++)
            {
                Distance[i] = int.MaxValue;
            }

            Distance[Grid.GoalCell] = 0;
            Push(ref queue, new Node { Cell = Grid.GoalCell });
            while (queue.Length > 0)
            {
                Node current = Pop(ref queue);
                if (current.Cost != Distance[current.Cell])
                {
                    continue;
                }

                for (int slot = 0; slot < GridSteps.CellCount; slot++)
                {
                    int neighbor = GridSteps.Neighbor(Grid, current.Cell, slot, out int stepCost);
                    if (neighbor < 0)
                    {
                        continue;
                    }

                    // Reverse search: the sheep enters current from neighbor.
                    int cost = current.Cost + stepCost * Costs[current.Cell];
                    if (cost < Distance[neighbor])
                    {
                        Distance[neighbor] = cost;
                        Push(ref queue, new Node { Cell = neighbor, Cost = cost });
                    }
                }
            }

            queue.Dispose();
        }

        private struct Node
        {
            public int Cell;
            public int Cost;

            public bool ComesBefore(Node other) => Cost < other.Cost;
        }

        private static void Push(ref NativeList<Node> queue, Node node)
        {
            int index = queue.Length;
            queue.Add(node);

            while (index > 0)
            {
                int parent = (index - 1) / 2;
                Node parentNode = queue[parent];
                if (!node.ComesBefore(parentNode))
                {
                    break;
                }

                queue[index] = parentNode;
                index = parent;
            }

            queue[index] = node;
        }

        private static Node Pop(ref NativeList<Node> queue)
        {
            Node first = queue[0];
            int count = queue.Length - 1;
            Node end = queue[count];
            queue.ResizeUninitialized(count);

            if (count == 0)
            {
                return first;
            }

            int index = 0;
            while (index * 2 + 1 < count)
            {
                int child = index * 2 + 1;
                if (child + 1 < count && queue[child + 1].ComesBefore(queue[child]))
                {
                    child++;
                }

                if (!queue[child].ComesBefore(end))
                {
                    break;
                }

                queue[index] = queue[child];
                index = child;
            }

            queue[index] = end;
            return first;
        }
    }

    [BurstCompile]
    internal struct FlowFieldJob : IJobParallelFor
    {
        public SheepNavigationGrid Grid;
        [ReadOnly] public NativeArray<int> Costs;
        [ReadOnly] public NativeArray<int> Distance;
        [WriteOnly] public NativeArray<int> Next;

        public void Execute(int cell)
        {
            Next[cell] = -1;
            if (Costs[cell] == 0 || Distance[cell] == int.MaxValue)
            {
                return;
            }

            if (cell == Grid.GoalCell)
            {
                Next[cell] = cell;
                return;
            }

            for (int slot = 0; slot < GridSteps.CellCount; slot++)
            {
                int neighbor = GridSteps.Neighbor(Grid, cell, slot, out int stepCost);
                if (neighbor >= 0 && Distance[neighbor] < Distance[cell]
                    && Distance[neighbor] + stepCost * Costs[neighbor] == Distance[cell])
                {
                    Next[cell] = neighbor;
                    return;
                }
            }
        }
    }
}
