using Components;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;

namespace Systems
{
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    public partial struct SheepAnimationSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var job = new AnimateJob
            {
                DeltaTime = SystemAPI.Time.DeltaTime,
                FleeStates = SystemAPI.GetComponentLookup<FleeState>(true),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>()
            };

            state.Dependency = job.ScheduleParallel(state.Dependency);
        }

        [BurstCompile]
        public partial struct AnimateJob : IJobEntity
        {
            private const float MinMovingSpeed = 0.2f;
            private const float TransitionSeconds = 0.2f;
            private const float TurnRate = 12f;
            private const float LegLiftRatio = 0.4f;

            private const float IdleSeconds = 2f;
            private const float WalkSeconds = 0.6f;
            private const float RunSeconds = 0.35f;
            private const int FramesPerCycle = 4;

            public float DeltaTime;
            [ReadOnly] public ComponentLookup<FleeState> FleeStates;

            // Параллельная запись безопасна, пока каждая овца меняет только свои дочерние Entity.
            [NativeDisableParallelForRestriction] public ComponentLookup<LocalTransform> Transforms;

            public void Execute(Entity entity, ref SheepAnimation animation, in PhysicsVelocity velocity,
                in DynamicBuffer<SheepPart> parts)
            {
                float2 horizontalVelocity = velocity.Linear.xz;
                SheepClip nextClip = SheepClip.Idle;

                // Игнорируем мелкие смещения от столкновений. Сравнение квадратов экономит извлечение корня.
                if (math.lengthsq(horizontalVelocity) > MinMovingSpeed * MinMovingSpeed)
                {
                    nextClip = FleeStates.IsComponentEnabled(entity) ? SheepClip.Run : SheepClip.Walk;
                }

                UpdatePose(ref animation, nextClip);
                ApplyPose(parts, animation, horizontalVelocity);
            }

            private void UpdatePose(ref SheepAnimation animation, SheepClip nextClip)
            {
                if (nextClip != animation.Clip)
                {
                    // Если прошлый переход ещё идёт, начинаем новый с видимой сейчас позы.
                    animation.PreviousPose = animation.Pose;
                    animation.Clip = nextClip;
                    animation.Time = 0f;
                    animation.Blend = 0f;
                }

                animation.Time += DeltaTime;
                animation.Blend = math.saturate(animation.Blend + DeltaTime / TransitionSeconds);
                float blendWeight = math.smoothstep(0f, 1f, animation.Blend);
                float3 targetPose = SampleClip(nextClip, animation.Time);
                animation.Pose = math.lerp(animation.PreviousPose, targetPose, blendWeight);
            }

            private void ApplyPose(in DynamicBuffer<SheepPart> parts, in SheepAnimation animation, float2 velocityXZ)
            {
                float bodyLift = animation.Pose.x;
                float headLift = animation.Pose.y;
                float legStride = animation.Pose.z;

                foreach (SheepPart part in parts)
                {
                    LocalTransform transform = Transforms[part.Entity];
                    // Смещения считаются от исходной позы, иначе они накапливались бы каждый кадр.
                    transform.Position = part.RestPosition;
                    if (part.Type == PartType.Model)
                    {
                        transform.Position.y += bodyLift;
                        if (animation.Clip != SheepClip.Idle)
                        {
                            float yaw = math.atan2(velocityXZ.x, velocityXZ.y);
                            float turnWeight = math.saturate(TurnRate * DeltaTime);
                            transform.Rotation = math.slerp(transform.Rotation, quaternion.RotateY(yaw), turnWeight);
                        }
                    }
                    else if (part.Type == PartType.Head)
                    {
                        // Body повёрнут на 90° вокруг X. Локальная ось -Z идёт вверх, +Y идёт вперёд.
                        transform.Position.z -= headLift;
                    }
                    else
                    {
                        // Компенсируем подъём туловища и приподнимаем только вынесенную вперёд ногу.
                        float forwardStep = legStride * part.StrideSign;
                        float legLift = math.max(0f, forwardStep) * LegLiftRatio;
                        transform.Position.y += forwardStep;
                        transform.Position.z += bodyLift - legLift;
                    }

                    Transforms[part.Entity] = transform;
                }
            }

            // Ключевые кадры в метрах. X — подъём тела, Y — подъём головы, Z — вынос ноги.
            private static float3 SampleClip(SheepClip clip, float elapsedSeconds)
            {
                switch (clip)
                {
                    case SheepClip.Walk:
                        return SampleStride(elapsedSeconds / WalkSeconds, stride: 0.18f, bodyLift: 0.04f,
                            headAtStep: 0f, headAtLift: 0.03f);
                    case SheepClip.Run:
                        return SampleStride(elapsedSeconds / RunSeconds, stride: 0.28f, bodyLift: 0.10f,
                            headAtStep: 0.04f, headAtLift: 0.06f);
                    default:
                        float3 midPose = new float3(0.01f, -0.04f, 0f);
                        float3 headDown = new float3(0.02f, -0.12f, 0f);
                        return SampleLoop(elapsedSeconds / IdleSeconds, float3.zero, midPose, headDown, midPose);
                }
            }

            private static float3 SampleStride(float cycles, float stride, float bodyLift,
                float headAtStep, float headAtLift)
            {
                float3 stepForward = new float3(0f, headAtStep, stride);
                float3 lifted = new float3(bodyLift, headAtLift, 0f);
                float3 stepBack = new float3(0f, headAtStep, -stride);
                return SampleLoop(cycles, stepForward, lifted, stepBack, lifted);
            }

            private static float3 SampleLoop(float cycles, float3 first, float3 second, float3 third, float3 fourth)
            {
                // Например, 1.25 цикла означает четверть следующего цикла, то есть начало второго кадра.
                float framePosition = math.frac(cycles) * FramesPerCycle;
                float frameProgress = math.frac(framePosition);
                switch ((int)framePosition)
                {
                    case 0: return math.lerp(first, second, frameProgress);
                    case 1: return math.lerp(second, third, frameProgress);
                    case 2: return math.lerp(third, fourth, frameProgress);
                    default: return math.lerp(fourth, first, frameProgress);
                }
            }
        }
    }
}
