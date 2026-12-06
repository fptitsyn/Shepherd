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

        private void Start()
        {
            _world = World.DefaultGameObjectInjectionWorld;
            _statsQuery = _world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HerdStats>());
            _commandQuery = _world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HerdCommand>());
        }

        private void Update()
        {
            if (!_statsQuery.TryGetSingletonEntity<HerdStats>(out Entity statsEntity))
            {
                callButton.interactable = false;
                arrivalText.text = "Дошли до загона: 0 / 0";
                return;
            }

            HerdStats stats = _world.EntityManager.GetComponentData<HerdStats>(statsEntity);

            arrivalText.text = $"Дошли до загона: {stats.Arrived} / {stats.Spawned}";
            bool canCall = _commandQuery.TryGetSingletonEntity<HerdCommand>(out Entity commandEntity)
                && !_world.EntityManager.GetComponentData<HerdCommand>(commandEntity).Called;

            callButton.interactable = canCall && stats.Spawned > 0 && stats.Arrived < stats.Spawned;
        }

        public void CallSheep()
        {
            if (!_commandQuery.TryGetSingletonEntity<HerdCommand>(out Entity commandEntity))
            {
                return;
            }

            EntityManager entityManager = _world.EntityManager;
            HerdCommand command = entityManager.GetComponentData<HerdCommand>(commandEntity);

            if (command.Called)
            {
                return;
            }

            command.Called = true;
            entityManager.SetComponentData(commandEntity, command);
            callButton.interactable = false;
        }
    }
}