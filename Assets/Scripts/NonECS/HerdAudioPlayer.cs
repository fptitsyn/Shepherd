using Components;
using Unity.Entities;
using UnityEngine;

namespace NonECS
{
    public class HerdAudioPlayer : MonoBehaviour
    {
        private const int PoolSize = 6;

        [SerializeField] private AudioClip sheepBleat;
        [SerializeField] private AudioClip shepherdCall;
        [SerializeField] private AudioClip alarm;
        [SerializeField] private AudioClip arrival;
        [SerializeField] private AudioClip allHome;

        private readonly AudioSource[] _pool = new AudioSource[PoolSize];
        private World _world;
        private EntityQuery _requests;

        private void Awake()
        {
            // Создаём источники один раз. После завершения клипа источник снова свободен.
            for (int i = 0; i < _pool.Length; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.volume = 0.45f;
                _pool[i] = source;
            }
        }

        private void LateUpdate()
        {
            if (_world == null || !_world.IsCreated)
            {
                _world = World.DefaultGameObjectInjectionWorld;
                if (_world == null || !_world.IsCreated)
                {
                    return;
                }

                _requests = _world.EntityManager.CreateEntityQuery(ComponentType.ReadWrite<SoundRequest>());
            }

            if (!_requests.TryGetSingletonEntity<SoundRequest>(out Entity herd))
            {
                return;
            }

            var requests = _world.EntityManager.GetBuffer<SoundRequest>(herd);
            foreach (SoundRequest request in requests)
            {
                Play(GetClip(request.Sound));
            }

            requests.Clear();
        }

        private AudioClip GetClip(HerdSound sound)
        {
            switch (sound)
            {
                case HerdSound.Spawn: return sheepBleat;
                case HerdSound.Call: return shepherdCall;
                case HerdSound.Alarm: return alarm;
                case HerdSound.Arrival: return arrival;
                case HerdSound.AllHome: return allHome;
                default: return null;
            }
        }

        private void Play(AudioClip clip)
        {
            if (clip == null)
            {
                return;
            }

            foreach (AudioSource source in _pool)
            {
                if (!source.isPlaying)
                {
                    source.clip = clip;
                    source.Play();
                    return;
                }
            }
        }
    }
}
