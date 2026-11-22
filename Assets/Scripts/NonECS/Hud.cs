using Components;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace NonECS
{
    public class HerdHud : MonoBehaviour
    {
        [SerializeField] private TMP_Text arrivalText;
        [SerializeField] private Button callButton;

        private World _world;
        private EntityQuery _statsQuery;
        private EntityQuery _commandQuery;
        private float _nextRefreshTime;

        private void LateUpdate()
        {
            if (Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + 0.2f;

            if (!TryBindWorld() || !_statsQuery.TryGetSingletonEntity<HerdStats>(out Entity statsEntity))
            {
                callButton.interactable = false;
                arrivalText.text = "Дошли до загона: 0 / 0";
                return;
            }

            HerdStats stats = _world.EntityManager.GetComponentData<HerdStats>(statsEntity);

            arrivalText.text = $"Дошли до загона: {stats.Arrived} / {stats.Spawned}";
            callButton.interactable = stats.Spawned > 0 && stats.Arrived < stats.Spawned;
        }

        public void CallSheep()
        {
            if (!TryBindWorld() || !_commandQuery.TryGetSingletonEntity<HerdCommand>(out Entity commandEntity))
            {
                return;
            }

            EntityManager entityManager = _world.EntityManager;
            HerdCommand command = entityManager.GetComponentData<HerdCommand>(commandEntity);

            command.Version = command.Version == uint.MaxValue ? 1 : command.Version + 1;

            entityManager.SetComponentData(commandEntity, command);
        }

        private bool TryBindWorld()
        {
            World world = World.DefaultGameObjectInjectionWorld;

            if (world == null || !world.IsCreated)
            {
                return false;
            }

            if (_world == world)
            {
                return true;
            }

            ReleaseQueries();

            _world = world;
            _statsQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HerdStats>());
            _commandQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HerdCommand>());

            return true;
        }

        private void OnDestroy()
        {
            ReleaseQueries();
        }

        private void ReleaseQueries()
        {
            if (_world != null && _world.IsCreated)
            {
                _statsQuery.Dispose();
                _commandQuery.Dispose();
            }

            _world = null;
        }
    }
}