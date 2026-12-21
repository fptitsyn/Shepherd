using Components;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Authoring
{
    public class GoalZoneAuthoring : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float radius = 8f;

        private class GoalZoneBaker : Baker<GoalZoneAuthoring>
        {
            public override void Bake(GoalZoneAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.None);
                Transform goalTransform = GetComponent<Transform>();

                AddComponent(entity, new GoalZone
                {
                    Center = goalTransform.position,
                    Radius = authoring.radius
                });

                AddComponent(entity, new HerdCommand());
                AddComponent(entity, new HerdStats());
                AddComponent<HerdSoundState>(entity);
                AddBuffer<SoundRequest>(entity);
            }
        }
    }
}