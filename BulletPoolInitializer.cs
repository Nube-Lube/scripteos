using UnityEngine;

public class BulletPoolInitializer : MonoBehaviour
{
    public GameObject bulletPrefab; // Assign in inspector
    public int poolSizePerType = 50;
    
    void Start()
    {
        // Create BulletPool GameObject if it doesn't exist
        if (BulletPool.Instance == null)
        {
            GameObject poolObject = new GameObject("BulletPool");
            BulletPool pool = poolObject.AddComponent<BulletPool>();
            
            // Initialize pools for different bullet types (0-7)
            pool.pools = new System.Collections.Generic.List<BulletPool.Pool>();
            
            for (int i = 0; i <= 7; i++) // Assuming bullet types 0-7
            {
                BulletPool.Pool newPool = new BulletPool.Pool();
                newPool.prefab = bulletPrefab; // Use the same prefab for all types
                newPool.size = poolSizePerType;
                newPool.type = i;
                pool.pools.Add(newPool);
            }
            
            DontDestroyOnLoad(poolObject);
        }
    }
}