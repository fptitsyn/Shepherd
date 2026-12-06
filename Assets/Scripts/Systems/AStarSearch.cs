using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Systems
{
    internal static class AStarSearch
    {
        private const int StraightCost = 10;
        private const int DiagonalCost = 14;
        private const int BlockedFirstStepPenalty = 60;

        public static void BuildPath(SheepNavigationGrid grid, int start, DynamicBuffer<SheepPathStep> path,
            int avoidFirstStep)
        {
            // Store the goal first and the next step last, so following the path can pop the last element.
            path.Clear();
            if (start == grid.GoalCell || grid.Blob.Value.Cells[start] == NavigationCell.Wall)
            {
                return;
            }

            int cellCount = grid.Blob.Value.Cells.Length;
            using var costs = new NativeArray<int>(cellCount, Allocator.Temp);
            using var parents = new NativeArray<int>(cellCount, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            using var open = new NativeList<OpenNode>(128, Allocator.Temp);

            // Search backwards for this sheep, using its current cell as the heuristic destination.
            Search search = new Search { Grid = grid, Destination = start, Costs = costs, Parents = parents,
                Open = open, AvoidFirstStep = avoidFirstStep };
            search.Costs[grid.GoalCell] = 1; // Zero means unvisited.
            search.Push(new OpenNode(grid.GoalCell, 1, 1 + search.Estimate(grid.GoalCell)));

            while (search.Open.Length > 0)
            {
                OpenNode current = search.Pop();
                if (search.Costs[current.Cell] != current.Cost)
                {
                    continue;
                }

                if (current.Cell == start)
                {
                    WritePath(start, grid.GoalCell, search.Parents, path);
                    return;
                }

                int width = grid.Size.x;
                int x = current.Cell % width;
                int z = current.Cell / width;

                bool hasLeft = x > 0;
                bool hasRight = x + 1 < width;
                bool hasLower = z > 0;
                bool hasUpper = z + 1 < grid.Size.y;

                if (hasLeft) search.Visit(current, current.Cell - 1, StraightCost);
                if (hasRight) search.Visit(current, current.Cell + 1, StraightCost);
                if (hasLower) search.Visit(current, current.Cell - width, StraightCost);
                if (hasUpper) search.Visit(current, current.Cell + width, StraightCost);

                if (hasLeft && hasLower) search.VisitDiagonal(current, -1, -width);
                if (hasRight && hasLower) search.VisitDiagonal(current, 1, -width);
                if (hasLeft && hasUpper) search.VisitDiagonal(current, -1, width);
                if (hasRight && hasUpper) search.VisitDiagonal(current, 1, width);
            }
        }

        private static void WritePath(int start, int goal, NativeArray<int> parents, DynamicBuffer<SheepPathStep> path)
        {
            int length = 0;
            for (int cell = start; cell != goal; cell = parents[cell])
            {
                length++;
            }

            path.ResizeUninitialized(length);
            int step = start;
            for (int i = length - 1; i >= 0; i--)
            {
                step = parents[step];
                path[i] = new SheepPathStep { Cell = step };
            }
        }

        private struct OpenNode
        {
            public int Cell;
            public int Cost;
            public int Score;
            public int Order;

            public OpenNode(int cell, int cost, int score)
            {
                Cell = cell;
                Cost = cost;
                Score = score;
                Order = 0;
            }

            public bool ComesBefore(OpenNode other)
            {
                if (Score != other.Score)
                {
                    return Score < other.Score;
                }

                // Prefer earlier bends on the goal side for equal routes to keep the spawn lanes spread.
                return Cost != other.Cost ? Cost < other.Cost : Order < other.Order;
            }
        }

        private struct Search
        {
            public SheepNavigationGrid Grid;
            public int Destination;
            public int AvoidFirstStep;
            public NativeArray<int> Costs;
            public NativeArray<int> Parents;
            public NativeList<OpenNode> Open;
            private int _nextOrder;

            public int Estimate(int cell)
            {
                int width = Grid.Size.x;
                int dx = math.abs(cell % width - Destination % width);
                int dz = math.abs(cell / width - Destination / width);
                int diagonalSteps = math.min(dx, dz);
                int straightSteps = math.max(dx, dz) - diagonalSteps;
                return diagonalSteps * DiagonalCost + straightSteps * StraightCost;
            }

            public void VisitDiagonal(OpenNode current, int xOffset, int zOffset)
            {
                ref BlobArray<NavigationCell> cells = ref Grid.Blob.Value.Cells;
                int neighbor = current.Cell + xOffset + zOffset;

                // Both side cells must be safe, so a diagonal cannot cut across a corner.
                if (cells[current.Cell] == NavigationCell.Open && cells[neighbor] == NavigationCell.Open
                    && cells[current.Cell + xOffset] == NavigationCell.Open
                    && cells[current.Cell + zOffset] == NavigationCell.Open)
                {
                    Visit(current, neighbor, DiagonalCost);
                }
            }

            public void Visit(OpenNode current, int neighbor, int stepCost)
            {
                NavigationCell predecessor = Grid.Blob.Value.Cells[neighbor];
                if (predecessor == NavigationCell.Wall)
                {
                    return;
                }

                // Evaluate the forward move from the neighbor to this cell, since the search runs backwards.
                NavigationCell type = Grid.Blob.Value.Cells[current.Cell];
                if (type == NavigationCell.Clearance && predecessor == NavigationCell.Open)
                {
                    return;
                }

                int cost = current.Cost + (type == NavigationCell.Clearance ? 4 * stepCost : stepCost);
                if (neighbor == Destination && current.Cell == AvoidFirstStep)
                {
                    cost += BlockedFirstStepPenalty;
                }

                int best = Costs[neighbor];
                if (best != 0 && best <= cost)
                {
                    return;
                }

                Costs[neighbor] = cost;
                Parents[neighbor] = current.Cell;
                Push(new OpenNode(neighbor, cost, cost + Estimate(neighbor)));
            }

            public void Push(OpenNode node)
            {
                node.Order = _nextOrder++;
                int index = Open.Length;
                Open.Add(node);

                while (index > 0)
                {
                    int parent = (index - 1) / 2;
                    OpenNode parentNode = Open[parent];
                    if (!node.ComesBefore(parentNode))
                    {
                        break;
                    }

                    Open[index] = parentNode;
                    index = parent;
                }

                Open[index] = node;
            }

            public OpenNode Pop()
            {
                OpenNode first = Open[0];
                int count = Open.Length - 1;
                OpenNode end = Open[count];
                Open.ResizeUninitialized(count);

                if (count == 0)
                {
                    return first;
                }

                int index = 0;
                while (index * 2 + 1 < count)
                {
                    int child = index * 2 + 1;
                    if (child + 1 < count && Open[child + 1].ComesBefore(Open[child]))
                    {
                        child++;
                    }

                    if (!Open[child].ComesBefore(end))
                    {
                        break;
                    }

                    Open[index] = Open[child];
                    index = child;
                }

                Open[index] = end;
                return first;
            }
        }
    }
}
