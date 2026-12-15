using System.Collections.Generic;
using UnityEngine;

namespace ArenaPulse.Core
{
    /// <summary>
    /// Lightweight pool for GameObject prefabs. Pooled instances live under a container
    /// child so the hierarchy stays tidy. Reusable for projectiles, enemies, pickups, particles.
    /// </summary>
    public sealed class GameObjectPool
    {
        private readonly GameObject prefab;
        private readonly Transform container;
        private readonly Queue<GameObject> available = new Queue<GameObject>();
        private readonly HashSet<GameObject> pooled = new HashSet<GameObject>();
        private readonly List<GameObject> created = new List<GameObject>();

        public int AvailableCount => available.Count;
        public int TotalCreated { get; private set; }

        public GameObjectPool(GameObject prefab, Transform parent = null)
        {
            this.prefab = prefab;
            var containerObject = new GameObject(prefab != null ? prefab.name + " Pool" : "Pool");
            container = containerObject.transform;
            if (parent != null)
            {
                container.SetParent(parent, false);
            }
        }

        /// <summary>Instantiates <paramref name="count"/> inactive instances up front.</summary>
        public void Prewarm(int count)
        {
            for (int i = 0; i < count; i++)
            {
                GameObject instance = CreateInstance();
                instance.SetActive(false);
                available.Enqueue(instance);
            }
        }

        /// <summary>Returns an active instance at the pose, creating one if the pool is empty.</summary>
        public GameObject Get(Vector3 position, Quaternion rotation)
        {
            GameObject instance = null;
            while (available.Count > 0 && instance == null)
            {
                instance = available.Dequeue();   // skips instances destroyed externally
            }

            if (instance == null)
            {
                instance = CreateInstance();
            }

            pooled.Remove(instance);
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.SetActive(true);
            return instance;
        }

        /// <summary>Deactivates the instance and queues it for reuse. Null and double-returns are ignored.</summary>
        public void Return(GameObject instance)
        {
            if (instance == null || !pooled.Add(instance))
            {
                return;
            }

            instance.SetActive(false);
            instance.transform.SetParent(container, false);
            available.Enqueue(instance);
        }

        /// <summary>Returns every instance this pool has handed out.</summary>
        public void ReturnAll()
        {
            for (int i = 0; i < created.Count; i++)
            {
                Return(created[i]);   // ignores the ones already pooled or destroyed
            }
        }

        private GameObject CreateInstance()
        {
            GameObject instance = Object.Instantiate(prefab, container);
            created.Add(instance);
            pooled.Add(instance);
            TotalCreated++;
            return instance;
        }
    }
}
