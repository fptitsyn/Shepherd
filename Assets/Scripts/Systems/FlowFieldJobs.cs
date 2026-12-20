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
        // The nine offsets form a 3x3 square. Skip the center and blocked corners.
        public static int Neighbor(SheepNavigationGrid grid, int cell, int offset, out int length)
        {
            int dx = offset % 3 - 1;
            int dz = offset / 3 - 1;
            int width = grid.Size.x;
            int x = cell % width + dx;
            int z = cell / width + dz;
            bool diagonal = dx != 0 && dz != 0;
            length = diagonal ? 14 : 10;

            if (offset == 4 || x < 0 || z < 0 || x >= width || z >= grid.Size.y)
            {
                return -1;
            }

            int next = z * width + x;
            ref var cells = ref grid.Blob.Value.Cells;
            if (cells[next] == NavigationCell.Wall)
            {
                return -1;
            }

            if (diagonal && (cells[cell] != NavigationCell.Open || cells[next] != NavigationCell.Open
                || cells[cell + dx] != NavigationCell.Open || cells[cell + dz * width] != NavigationCell.Open))
            {
                return -1;
            }

            return next;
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

                for (int i = 0; i < 9; i++)
                {
                    int neighbor = GridSteps.Neighbor(Grid, current.Cell, i, out int length);
                    if (neighbor < 0)
                    {
                        continue;
                    }

                    // Reverse search: the sheep enters current from neighbor.
                    int cost = current.Cost + length * Costs[current.Cell];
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

            for (int i = 0; i < 9; i++)
            {
                int neighbor = GridSteps.Neighbor(Grid, cell, i, out int length);
                if (neighbor >= 0 && Distance[neighbor] < Distance[cell]
                    && Distance[neighbor] + length * Costs[neighbor] == Distance[cell])
                {
                    Next[cell] = neighbor;
                    return;
                }
            }
        }
    }
}
