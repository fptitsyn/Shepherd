using Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Authoring
{
    public class NavigationGridAuthoring : MonoBehaviour
    {
        [SerializeField] private Vector2 originXZ = new Vector2(-12f, -12f);
        [SerializeField, Min(1)] private int width = 168;
        [SerializeField, Min(1)] private int depth = 108;
        [SerializeField, Min(0.5f)] private float cellSize = 1f;
        [SerializeField, Min(0f)] private float clearance = 1.3f;
        [SerializeField] private BoxCollider[] obstacles;

        private class NavigationGridBaker : Baker<NavigationGridAuthoring>
        {
            public override void Bake(NavigationGridAuthoring authoring)
            {
                SheepNavigationGrid field = new SheepNavigationGrid
                {
                    Origin = (float2)authoring.originXZ,
                    Size = new int2(math.clamp(authoring.width, 1, 512), math.clamp(authoring.depth, 1, 512)),
                    CellSize = math.max(0.5f, authoring.cellSize)
                };

                float3 goal = (float3)GetComponent<Transform>().position;

                if (!field.TryGetIndex(goal.xz, out int goalIndex))
                {
                    Debug.LogError("Target is outside the navigation grid.", authoring);
                    return;
                }

                int count = field.Size.x * field.Size.y;
                using var blocked = new NativeArray<NavigationCell>(count, Allocator.Temp);

                if (authoring.obstacles != null)
                {
                    foreach (BoxCollider obstacle in authoring.obstacles)
                    {
                        if (obstacle == null)
                        {
                            continue;
                        }

                        BoxCollider box = GetComponent<BoxCollider>(obstacle);
                        Transform wall = GetComponent<Transform>(obstacle);

                        if (box.enabled && !box.isTrigger)
                        {
                            float padding = math.max(0f, authoring.clearance);
                            MarkBlocked(field, box, wall, padding, NavigationCell.Clearance, blocked);
                            MarkBlocked(field, box, wall, 0f, NavigationCell.Wall, blocked);
                        }
                    }
                }

                if (blocked[goalIndex] != NavigationCell.Open)
                {
                    Debug.LogError("Target cell is blocked. Move Target farther from the wall.", authoring);
                    return;
                }

                BlobBuilder builder = new BlobBuilder(Allocator.Temp);
                ref NavigationGridBlob root = ref builder.ConstructRoot<NavigationGridBlob>();
                BlobBuilderArray<NavigationCell> cells = builder.Allocate(ref root.Cells, count);

                for (int i = 0; i < count; i++)
                {
                    cells[i] = blocked[i];
                }

                BlobAssetReference<NavigationGridBlob> blob =
                    builder.CreateBlobAssetReference<NavigationGridBlob>(Allocator.Persistent);

                builder.Dispose();
                AddBlobAsset(ref blob, out _);

                field.GoalCell = goalIndex;
                field.Blob = blob;
                AddComponent(GetEntity(TransformUsageFlags.None), field);
            }

            private static void MarkBlocked(SheepNavigationGrid field, BoxCollider box, Transform wall,
                float clearance, NavigationCell cellType, NativeArray<NavigationCell> blocked)
            {
                Vector3 halfSize = box.size * 0.5f;

                float3 axisX = (float3)wall.TransformVector(new Vector3(halfSize.x, 0f, 0f));
                float3 axisY = (float3)wall.TransformVector(new Vector3(0f, halfSize.y, 0f));
                float3 axisZ = (float3)wall.TransformVector(new Vector3(0f, 0f, halfSize.z));

                float2 center = ((float3)wall.TransformPoint(box.center)).xz;
                float2 halfBounds = (math.abs(axisX) + math.abs(axisY) + math.abs(axisZ)).xz;
                halfBounds += new float2(clearance);

                int2 first = (int2)math.floor((center - halfBounds - field.Origin) / field.CellSize);
                int2 last = (int2)math.ceil((center + halfBounds - field.Origin) / field.CellSize) - 1;

                first = math.max(first, int2.zero);
                last = math.min(last, field.Size - new int2(1));

                for (int z = first.y; z <= last.y; z++)
                {
                    for (int x = first.x; x <= last.x; x++)
                    {
                        int index = z * field.Size.x + x;

                        if ((byte)blocked[index] < (byte)cellType)
                        {
                            blocked[index] = cellType;
                        }
                    }
                }
            }
        }
    }
}
